using System;
using System.Threading;

namespace RCS.Core.Rcs
{
    /// <summary>
    /// 机器人控制系统（RCS）的仿真主循环。
    /// 作用：
    /// 1. 在独立线程中持续调用 Rcs.Update(dt)，推进仿真时间。
    /// 2. 尝试以固定周期（大约 10ms，即 100Hz）运行。
    /// 3. 实现 IDisposable，用于安全停止循环线程。
    /// </summary>
    public class RcsSimulationLoop : IDisposable
    {
        /// <summary>
        /// 需要被周期性更新的 Rcs 实例。
        /// </summary>
        private readonly Rcs _rcs;

        /// <summary>
        /// 负责运行仿真循环的后台线程。
        /// </summary>
        private readonly Thread _thread;

        /// <summary>
        /// 控制循环是否继续运行的标志位。
        /// true：循环继续；false：请求退出循环。
        /// </summary>
        private bool _running = true;

        /// <summary>
        /// 目标仿真周期：10ms ≈ 100Hz。
        /// 即每 10ms 调用一次 Update。
        /// </summary>
        private const int SimulationIntervalMs = 10;

        /// <summary>
        /// 构造函数：创建仿真循环，并立刻启动后台线程。
        ///
        /// 流程：
        /// 1. 保存传入的 Rcs 实例到字段 _rcs。
        /// 2. 创建一个新的 Thread，线程入口函数为 Run。
        /// 3. 设置线程为后台线程（IsBackground = true），
        ///    这样进程退出时，不会因为这个线程阻塞整个进程。
        /// 4. 给线程命名，方便调试。
        /// 5. 调用 Start() 启动线程，线程开始执行 Run() 方法。
        /// </summary>
        /// <param name="rcs">要进行仿真更新的 Rcs 对象</param>
        public RcsSimulationLoop(Rcs rcs)
        {
            _rcs = rcs;
            _thread = new Thread(Run)
            {
                IsBackground = true,
                Name = "RcsSimulationLoop"
            };
            _thread.Start();
        }

        /// <summary>
        /// 仿真主循环，在独立线程中运行。
        ///
        /// 运行逻辑：
        /// 1. 记录当前时间为 last。
        /// 2. 进入 while(_running) 循环，只要 _running 为 true 就持续循环。
        /// 3. 每次循环：
        ///    a) 记录当前时间 now。
        ///    b) 计算 dt = (now - last).TotalSeconds，表示距离上次循环过去了多少秒。
        ///    c) 更新 last = now，为下一次循环准备。
        ///    d) 调用 _rcs.Update(dt)，将仿真向前推进 dt 秒。
        ///    e) 调用 Thread.Sleep(SimulationIntervalMs)，
        ///       暂停当前线程约 10ms，从而控制循环频率大约为 100Hz。
        ///
        /// 注意：
        /// - dt 是以实际时间差计算的，不是固定 0.01 秒，
        ///   这样即使某次循环处理时间长一些，仿真时间也能与真实时间大致同步。
        /// - Sleep 并不精确，实际循环频率只会接近 100Hz，而不是严格 100Hz。
        /// </summary>
        private void Run()
        {
            var last = DateTime.Now; // 上一次循环的时间戳
            while (_running)
            {
                var now = DateTime.Now;                     // 当前时间
                double dt = (now - last).TotalSeconds;     // 与上一次的时间差（秒）
                last = now;                                // 更新 last

                _rcs.Update(dt);                           // 推进仿真 dt 秒

                // 线程睡眠一小会，目标约 100 次/秒
                Thread.Sleep(SimulationIntervalMs);
            }
        }

        /// <summary>
        /// 实现 IDisposable，用于在外部显式停止仿真循环线程。
        ///
        /// 调用流程：
        /// 1. 将 _running 设置为 false，通知 Run() 中的 while 循环在下一次判断时退出。
        /// 2. 调用 _thread.Join() 等待线程执行完毕（即循环完全退出）。
        ///
        /// 使用示例：
        /// using (var loop = new RcsSimulationLoop(rcs))
        /// {
        ///     // 在这里使用 rcs 进行仿真
        /// }
        /// // 离开 using 作用域时自动调用 Dispose()，停止循环并回收线程。
        /// </summary>
        public void Dispose()
        {
            _running = false;   // 请求退出循环
            _thread.Join();     // 阻塞当前线程，直到后台线程结束
        }
    }
}