using System;
using System.Threading;

namespace RCS.Core.Rcs
{
    public class RcsSimulationLoop : IDisposable
    {
        private readonly Rcs _rcs;
        private readonly Thread _thread;
        private bool _running = true;

        // 目标仿真周期：10ms ≈ 100Hz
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

        private void Run()
        {
            var last = DateTime.Now;
            while (_running)
            {
                var now = DateTime.Now;
                double dt = (now - last).TotalSeconds;
                last = now;

                _rcs.Update(dt);              // 推进仿真 dt 秒

                // 睡眠一小会儿，目标约 100 次/秒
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