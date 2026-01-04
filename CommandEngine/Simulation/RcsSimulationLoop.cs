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

                _rcs.Update(dt);

                Thread.Sleep(SimulationIntervalMs);
            }
        }

        public void Dispose()
        {
            _running = false;
            _thread.Join();
        }
    }
}