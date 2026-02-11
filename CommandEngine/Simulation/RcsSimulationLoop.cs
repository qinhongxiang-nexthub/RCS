using System;
using System.Threading;

namespace RCS.Core.Rcs
{
    /// <summary>
    /// 机器人控制系统（RCS）的仿真主循环。
    /// 功能：
    /// 1) 在后台线程中以固定时间间隔推进仿真（调用 _rcs.Update(dt)）
    /// 2) 支持 Pause/Resume
    /// 3) 统计并输出循环性能指标（TickHz / AvgDtMs / MaxDtMs）
    /// </summary>
    public class RcsSimulationLoop : IDisposable
    {
        // 被驱动的仿真/控制系统对象（真正的逻辑在 _rcs.Update(dt) 里）
        private readonly Rcs _rcs;

        // 后台线程：专门用来跑仿真循环，避免阻塞主线程/UI线程
        private readonly Thread _thread;

        // 控制循环是否继续运行；Dispose 时置 false 退出 while
        private volatile bool _running = true;

        // 控制是否暂停；Pause/Resume 通过它控制循环是否推进 dt
        private volatile bool _paused;

        // 每次循环末尾 sleep 的毫秒数（模拟固定 tick 间隔/降低CPU占用）
        private readonly int _simulationIntervalMs;

        // 指标数据会在仿真线程写、其他线程读；用锁保护统计窗口内的数据一致性
        private readonly object _metricsLock = new();

        // ====== 下面这组字段用于“1秒窗口”的性能统计 ======

        // 当前统计窗口内累积的 tick 次数
        private int _ticksInWindow;

        // 当前统计窗口开始的时间（UTC，用于避免本地时区/DST影响）
        private DateTime _windowStartUtc = DateTime.UtcNow;

        // 当前窗口内 dt 总和（秒），用于算平均 dt
        private double _dtSumInWindow;

        // 当前窗口内遇到的最大 dt（秒），用于算最大卡顿
        private double _dtMaxInWindow;

        // ====== 对外可读的性能指标（每秒更新一次） ======

        /// <summary>每秒 tick 次数（近似频率）</summary>
        public double TickHz { get; private set; }

        /// <summary>平均每 tick 耗时（毫秒，按 dt 统计）</summary>
        public double AvgDtMs { get; private set; }

        /// <summary>窗口内最大 dt（毫秒，用于观察卡顿峰值）</summary>
        public double MaxDtMs { get; private set; }

        /// <summary>
        /// 构造：保存 rcs 引用，并启动后台线程执行 Run()
        /// </summary>
        public RcsSimulationLoop(Rcs rcs)
        {
            // 记录外部传入的仿真主体
            _rcs = rcs;
            _simulationIntervalMs = rcs.Config.SimulationIntervalMs;

            // 创建线程并指定入口方法 Run
            _thread = new Thread(Run)
            {
                // 后台线程：进程退出时不阻塞退出（适合仿真循环）
                IsBackground = true,

                // 线程命名：方便调试/诊断（例如在调试器线程窗口看到名字）
                Name = "RcsSimulationLoop"
            };

            // 启动线程，开始循环
            _thread.Start();
        }

        /// <summary>
        /// 暂停仿真：循环仍在跑，但不推进 dt，也不调用 _rcs.Update(dt)
        /// </summary>
        public void Pause()
        {
            _paused = true;
        }

        /// <summary>
        /// 恢复仿真：继续推进 dt 并调用 _rcs.Update(dt)
        /// </summary>
        public void Resume()
        {
            _paused = false;
        }

        /// <summary>
        /// 仿真线程主循环：
        /// - 计算 dt（上一帧到这一帧的时间差）
        /// - 更新性能统计
        /// - 调用 _rcs.Update(dt) 推进仿真
        /// - Sleep 控制循环节奏/降低CPU占用
        /// </summary>
        private void Run()
        {
            // last：记录上一 tick 的时间，用来计算 dt
            // 注意这里用 DateTime.Now（本地时间）；用于算 dt 通常没问题，
            // 若担心系统时间跳变，可改用 Stopwatch（更稳定）。
            var last = DateTime.Now;

            // 只要 _running 为 true 就持续循环；Dispose 时会置为 false 退出
            while (_running)
            {
                // 如果暂停：
                // 1) 不推进仿真（不调用 Update）
                // 2) 重置 last，避免暂停期间时间累积导致恢复后 dt 巨大
                if (_paused)
                {
                    last = DateTime.Now;
                    Thread.Sleep(_simulationIntervalMs);
                    continue;
                }

                // 计算 dt：本次 tick 距离上次 tick 的秒数
                var now = DateTime.Now;
                double dt = (now - last).TotalSeconds;
                last = now;

                // 更新统计指标（tick频率/平均dt/最大dt）
                UpdateMetrics(dt);

                // 推进仿真：把 dt 传给 RCS 逻辑，让它按真实时间间隔演进
                try
                {
                    _rcs.Update(dt);
                }
                catch (Exception)
                {
                    // 防止仿真异常导致线程崩溃，循环继续
                }

                // 控制循环节奏：每次 tick 休眠一小段时间
                // 注意：这不是硬实时，实际 dt 会受系统调度影响。
                Thread.Sleep(_simulationIntervalMs);
            }
        }

        /// <summary>
        /// 更新性能指标（按 1 秒滑动窗口/分段窗口统计）：
        /// - 累计 tick 数
        /// - 累计 dt 和
        /// - 记录最大 dt
        /// 当窗口 elapsed >= 1 秒时，计算并刷新对外指标，然后重置窗口
        /// </summary>
        private void UpdateMetrics(double dtSeconds)
        {
            // dt 可能为 0（取决于系统时间粒度/调度），允许按 0 统计
            var nowUtc = DateTime.UtcNow;

            // 统计窗口数据会被循环线程写，
            // TickHz/AvgDtMs/MaxDtMs 可能被其他线程读；
            // 用 lock 保护窗口内的状态更新是原子且一致的
            lock (_metricsLock)
            {
                // 记录一次 tick
                _ticksInWindow++;

                // 叠加 dt 总和，用于之后算平均 dt
                _dtSumInWindow += dtSeconds;

                // 维护窗口内最大 dt，用于观察最大抖动/卡顿
                if (dtSeconds > _dtMaxInWindow)
                    _dtMaxInWindow = dtSeconds;

                // 判断窗口持续了多久
                var elapsed = (nowUtc - _windowStartUtc).TotalSeconds;

                // 每过 1 秒（或超过 1 秒）就结算一次指标
                if (elapsed >= 1.0)
                {
                    // tick频率 = tick次数 / 窗口秒数
                    TickHz = _ticksInWindow / elapsed;

                    // 平均 dt（毫秒）= (dt总和 / tick次数) * 1000
                    AvgDtMs = _ticksInWindow > 0
                        ? (_dtSumInWindow / _ticksInWindow) * 1000.0
                        : 0.0;

                    // 最大 dt（毫秒）
                    MaxDtMs = _dtMaxInWindow * 1000.0;

                    // 重置窗口：从当前时间开始重新统计下一秒
                    _windowStartUtc = nowUtc;
                    _ticksInWindow = 0;
                    _dtSumInWindow = 0.0;
                    _dtMaxInWindow = 0.0;
                }
            }
        }

        /// <summary>
        /// 释放资源：
        /// - 通知线程退出循环
        /// - Join 等待线程结束，确保干净退出
        /// </summary>
        public void Dispose()
        {
            _running = false; // 让 Run() 的 while 退出
            _thread.Join();   // 等待后台线程结束，避免后台仍在跑
        }
    }
}