using System;
using System.Threading;

namespace RCS.Core.Rcs
{
    /// <summary>
    /// 机器人控制系统（RCS）的仿真主循环。
    /// </summary>
    public class RcsSimulationLoop : IDisposable
    {
        private readonly Rcs _rcs;
        private readonly Thread _thread;

        private volatile bool _running = true;
        private volatile bool _paused;

        private const int SimulationIntervalMs = 10;
        private readonly object _metricsLock = new();

        private int _ticksInWindow;
        private DateTime _windowStartUtc = DateTime.UtcNow;
        private double _dtSumInWindow;
        private double _dtMaxInWindow;

        public double TickHz { get; private set; }
        public double AvgDtMs { get; private set; }
        public double MaxDtMs { get; private set; }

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

        public void Pause()
        {
            _paused = true;
        }

        public void Resume()
        {
            _paused = false;
        }

        private void Run()
        {
            var last = DateTime.Now;

            while (_running)
            {
                if (_paused)
                {
                    // 暂停时不推进仿真时间；重置 last，避免恢复后 dt 暴涨
                    last = DateTime.Now;
                    Thread.Sleep(SimulationIntervalMs);
                    continue;
                }

                var now = DateTime.Now;
                double dt = (now - last).TotalSeconds;
                last = now;

                UpdateMetrics(dt);

                _rcs.Update(dt);

                Thread.Sleep(SimulationIntervalMs);
            }
        }
        private void UpdateMetrics(double dtSeconds)
        {
            // dt 可能为 0（系统调度粒度），按 0 统计即可
            var nowUtc = DateTime.UtcNow;

            lock (_metricsLock)
            {
                _ticksInWindow++;
                _dtSumInWindow += dtSeconds;

                if (dtSeconds > _dtMaxInWindow)
                    _dtMaxInWindow = dtSeconds;

                var elapsed = (nowUtc - _windowStartUtc).TotalSeconds;
                if (elapsed >= 1.0)
                {
                    TickHz = _ticksInWindow / elapsed;
                    AvgDtMs = _ticksInWindow > 0 ? (_dtSumInWindow / _ticksInWindow) * 1000.0 : 0.0;
                    MaxDtMs = _dtMaxInWindow * 1000.0;

                    _windowStartUtc = nowUtc;
                    _ticksInWindow = 0;
                    _dtSumInWindow = 0.0;
                    _dtMaxInWindow = 0.0;
                }
            }
        }

        public void Dispose()
        {
            _running = false;
            _thread.Join();
        }
    }
}