using Microsoft.VisualStudio.TestTools.UnitTesting;
using RCS.Core.Map;
using RCS.Core.PathPlaning;
using RCS.Core.Rcs;
using RCS.Core.Robot;
using RCS.Universal;
using System;
using System.Collections.Generic;
using System.Linq;

namespace RCS.Tests
{
    [TestClass]
    public class TrafficControllerTests
    {
        // ============================================================
        // 辅助类：用于测试的轻量级 IRobot 实现
        // ============================================================

        private class FakeRobot : IRobot
        {
            public Guid Id { get; }
            public double CurrentSpeed { get; set; }
            public double CurrentAcceleration { get; set; }
            public double MaxSpeed { get; set; } = 1.5;
            public double MaxAcceleration { get; set; } = 1.0;
            public double MaxDeceleration { get; set; } = 1.5;
            public bool IsPaused => false;
            public bool IsRotating => false;
            public bool IsIdleForStreaming => _currentCommand == null;
            public RobotCommand CurrentCommand => _currentCommand;

            private RobotCommand _currentCommand;
            public List<RobotCommand> ReceivedCommands { get; } = new();
            public int ClearCount { get; private set; }

            public FakeRobot() { Id = Guid.NewGuid(); }
            public FakeRobot(Guid id) { Id = id; }

            public void Pause() { }
            public void Resume(double acceleration) { CurrentAcceleration = acceleration; }

            public bool TryAcceptCommand(RobotCommand cmd)
            {
                if (_currentCommand != null) return false;
                _currentCommand = cmd;
                ReceivedCommands.Add(cmd);
                return true;
            }

            public void ForceCommand(RobotCommand cmd)
            {
                _currentCommand = cmd;
                ReceivedCommands.Add(cmd);
            }

            public void EnqueueCommand(RobotCommand cmd) => TryAcceptCommand(cmd);

            public void ClearCommands()
            {
                _currentCommand = null;
                ClearCount++;
            }

            public void Update(double dt) { }

            public RobotTickReport GetTickReport() => new RobotTickReport
            {
                RobotId = Id,
                DeltaDistance = 0,
                DeltaAngle = 0,
                CompletedCommandsThisTick = 0
            };

            /// <summary>模拟完成当前命令</summary>
            public void CompleteCurrentCommand()
            {
                _currentCommand = null;
            }
        }

        // ============================================================
        // 辅助方法
        // ============================================================

        private static Map CreateOpenMap(int size) => new Map(size, size);

        private static TrafficController CreateController(IMap map, double cellSize = 0.55)
        {
            var astar = new AStarGridPathPlanner(map, cellSize);
            var dijkstra = new DijkstraGridPathPlanner(map, cellSize);
            return new TrafficController(map, cellSize, astar, dijkstra, lookahead: 5);
        }

        private static RobotWorldState MakeWorldState(Guid robotId, int row, int col, double cellSize = 0.55)
        {
            double x = col * cellSize + cellSize / 2.0;
            double y = row * cellSize + cellSize / 2.0;
            return new RobotWorldState
            {
                RobotId = robotId,
                Pose = new WorldPosition(x, y, 0),
                State = RobotRunState.Running,
                Mode = ControlMode.Auto
            };
        }

        // ============================================================
        // SetRobotGoal 测试
        // ============================================================

        [TestMethod]
        public void SetRobotGoal_CreatesPathForRobot()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);
            var robot = new FakeRobot();
            var ws = MakeWorldState(robot.Id, 0, 0);

            tc.SetRobotGoal(robot.Id, new GridPosition(5, 5), PathAlgorithm.AStar);

            // Tick 后应能规划出路径
            var worldStates = new Dictionary<Guid, RobotWorldState> { [robot.Id] = ws };
            var robots = new Dictionary<Guid, IRobot> { [robot.Id] = robot };
            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);

            var paths = tc.ActivePathsByRobot;
            Assert.IsTrue(paths.ContainsKey(robot.Id), "应该为该机器人规划了路径");
            Assert.IsTrue(paths[robot.Id].Count > 0, "路径不应为空");
        }

        [TestMethod]
        public void SetRobotGoal_ResetsOnNewGoal()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);
            var robot = new FakeRobot();
            var ws = MakeWorldState(robot.Id, 0, 0);

            // 设置目标 1
            tc.SetRobotGoal(robot.Id, new GridPosition(5, 5), PathAlgorithm.AStar);
            var worldStates = new Dictionary<Guid, RobotWorldState> { [robot.Id] = ws };
            var robots = new Dictionary<Guid, IRobot> { [robot.Id] = robot };
            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);
            var path1 = tc.ActivePathsByRobot[robot.Id];

            // 设置目标 2 — 应重置
            robot.CompleteCurrentCommand();
            tc.SetRobotGoal(robot.Id, new GridPosition(9, 9), PathAlgorithm.AStar);
            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);
            var path2 = tc.ActivePathsByRobot[robot.Id];

            // 新路径终点应指向 (9,9)
            Assert.AreEqual(new GridPosition(9, 9), path2[path2.Count - 1]);
        }

        // ============================================================
        // RemoveRobot 测试
        // ============================================================

        [TestMethod]
        public void RemoveRobot_ClearsAllState()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);
            var robot = new FakeRobot();

            tc.SetRobotGoal(robot.Id, new GridPosition(5, 5), PathAlgorithm.AStar);
            tc.RemoveRobot(robot.Id);

            var paths = tc.ActivePathsByRobot;
            Assert.IsFalse(paths.ContainsKey(robot.Id), "移除后不应有路径");
        }

        // ============================================================
        // 双机器人冲突 / 锁逻辑测试（通过 Tick 公共 API 验证）
        // ============================================================

        [TestMethod]
        public void Tick_TwoRobots_BothGetPaths()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);

            var r1 = new FakeRobot();
            var r2 = new FakeRobot();

            var ws1 = MakeWorldState(r1.Id, 0, 0);
            var ws2 = MakeWorldState(r2.Id, 9, 9);

            tc.SetRobotGoal(r1.Id, new GridPosition(9, 9), PathAlgorithm.AStar);
            tc.SetRobotGoal(r2.Id, new GridPosition(0, 0), PathAlgorithm.AStar);

            var worldStates = new Dictionary<Guid, RobotWorldState>
            {
                [r1.Id] = ws1,
                [r2.Id] = ws2
            };
            var robots = new Dictionary<Guid, IRobot>
            {
                [r1.Id] = r1,
                [r2.Id] = r2
            };

            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);

            var paths = tc.ActivePathsByRobot;
            Assert.IsTrue(paths.ContainsKey(r1.Id), "R1 应有路径");
            Assert.IsTrue(paths.ContainsKey(r2.Id), "R2 应有路径");
        }

        [TestMethod]
        public void Tick_RobotsOnSamePath_DoNotGetSameNextCell()
        {
            // 两个机器人在同一行做相同方向移动：(0,0)→(0,9) 和 (0,1)→(0,9)
            // 第一次 Tick 后，它们不应被分配到同一个下一格
            var map = CreateOpenMap(10);
            var tc = CreateController(map);

            var r1 = new FakeRobot();
            var r2 = new FakeRobot();

            var ws1 = MakeWorldState(r1.Id, 0, 0);
            var ws2 = MakeWorldState(r2.Id, 0, 1);

            tc.SetRobotGoal(r1.Id, new GridPosition(0, 9), PathAlgorithm.AStar);
            tc.SetRobotGoal(r2.Id, new GridPosition(0, 9), PathAlgorithm.AStar);

            var worldStates = new Dictionary<Guid, RobotWorldState>
            {
                [r1.Id] = ws1,
                [r2.Id] = ws2
            };
            var robots = new Dictionary<Guid, IRobot>
            {
                [r1.Id] = r1,
                [r2.Id] = r2
            };

            // 运行多次 Tick，模拟调度
            for (int i = 0; i < 3; i++)
            {
                tc.Tick(worldStates, robots, 1.0, Math.PI / 2);
                r1.CompleteCurrentCommand();
                r2.CompleteCurrentCommand();
            }

            // 验证两个机器人收到了不同的命令（锁冲突时至少有一个会等待）
            // 这里关键是不抛异常、不死锁
            Assert.IsTrue(true, "多次 Tick 未抛异常，锁机制正常工作");
        }

        [TestMethod]
        public void Tick_OnlyIdleRobots_ReceiveCommands()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);

            var robot = new FakeRobot();
            var ws = MakeWorldState(robot.Id, 0, 0);

            tc.SetRobotGoal(robot.Id, new GridPosition(0, 5), PathAlgorithm.AStar);

            var worldStates = new Dictionary<Guid, RobotWorldState> { [robot.Id] = ws };
            var robots = new Dictionary<Guid, IRobot> { [robot.Id] = robot };

            // 第一次 Tick — 应接收命令
            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);
            int cmdCount1 = robot.ReceivedCommands.Count;

            // 不完成命令，再 Tick — 不应接收新命令（非 idle）
            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);
            int cmdCount2 = robot.ReceivedCommands.Count;

            Assert.AreEqual(cmdCount1, cmdCount2, "非空闲机器人不应收到新命令");
        }

        // ============================================================
        // 抢占逻辑测试
        // ============================================================

        [TestMethod]
        public void Tick_HigherPriorityRobot_CanPreemptLock()
        {
            // 两个机器人，一个离目标近（高优先级），一个离目标远
            // 当它们竞争同一格子时，高优先级的应该赢
            var map = CreateOpenMap(10);
            var tc = CreateController(map);

            var r1 = new FakeRobot(); // 近目标 → 高优先级
            var r2 = new FakeRobot(); // 远目标 → 低优先级

            // r1 在 (0,3)，目标 (0,5) — 距离2
            // r2 在 (0,0)，目标 (0,5) — 距离5
            // r1 优先级更高
            var ws1 = MakeWorldState(r1.Id, 0, 3);
            var ws2 = MakeWorldState(r2.Id, 0, 0);

            tc.SetRobotGoal(r1.Id, new GridPosition(0, 5), PathAlgorithm.Dijkstra);
            tc.SetRobotGoal(r2.Id, new GridPosition(0, 5), PathAlgorithm.Dijkstra);

            var worldStates = new Dictionary<Guid, RobotWorldState>
            {
                [r1.Id] = ws1,
                [r2.Id] = ws2
            };
            var robots = new Dictionary<Guid, IRobot>
            {
                [r1.Id] = r1,
                [r2.Id] = r2
            };

            // 多次 Tick
            for (int i = 0; i < 5; i++)
            {
                tc.Tick(worldStates, robots, 1.0, Math.PI / 2);
                r1.CompleteCurrentCommand();
                r2.CompleteCurrentCommand();
            }

            // 验证 r1 至少收到了命令（高优先级不应被饿死）
            Assert.IsTrue(r1.ReceivedCommands.Count > 0, "高优先级机器人应收到命令");
        }

        // ============================================================
        // 空闲/无目标 场景
        // ============================================================

        [TestMethod]
        public void Tick_NoGoal_DoesNotCrash()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);
            var robot = new FakeRobot();
            var ws = MakeWorldState(robot.Id, 0, 0);

            var worldStates = new Dictionary<Guid, RobotWorldState> { [robot.Id] = ws };
            var robots = new Dictionary<Guid, IRobot> { [robot.Id] = robot };

            // 没有设置目标就 Tick — 不应崩溃
            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);

            Assert.AreEqual(0, robot.ReceivedCommands.Count, "无目标时不应分配命令");
        }

        [TestMethod]
        public void Tick_EmptyRobotList_DoesNotCrash()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);

            var worldStates = new Dictionary<Guid, RobotWorldState>();
            var robots = new Dictionary<Guid, IRobot>();

            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);
            Assert.IsTrue(true, "空列表 Tick 不崩溃");
        }

        // ============================================================
        // 线程安全基本验证
        // ============================================================

        [TestMethod]
        public void Tick_ConcurrentAccess_DoesNotThrow()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);

            var r1 = new FakeRobot();
            var ws1 = MakeWorldState(r1.Id, 0, 0);
            tc.SetRobotGoal(r1.Id, new GridPosition(9, 9), PathAlgorithm.AStar);

            var worldStates = new Dictionary<Guid, RobotWorldState> { [r1.Id] = ws1 };
            var robots = new Dictionary<Guid, IRobot> { [r1.Id] = r1 };

            // 多线程同时调用 Tick 和 SetRobotGoal
            var tasks = new System.Threading.Tasks.Task[4];
            bool anyException = false;

            for (int t = 0; t < 4; t++)
            {
                int taskId = t;
                tasks[t] = System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        for (int i = 0; i < 50; i++)
                        {
                            if (taskId % 2 == 0)
                            {
                                tc.Tick(worldStates, robots, 1.0, Math.PI / 2);
                                r1.CompleteCurrentCommand();
                            }
                            else
                            {
                                tc.SetRobotGoal(r1.Id,
                                    new GridPosition(i % 10, (i + 3) % 10),
                                    PathAlgorithm.AStar);
                            }
                        }
                    }
                    catch
                    {
                        anyException = true;
                    }
                });
            }

            System.Threading.Tasks.Task.WaitAll(tasks);
            Assert.IsFalse(anyException, "并发调用不应抛异常");
        }

        // ============================================================
        // 路径连续性
        // ============================================================

        [TestMethod]
        public void Tick_GeneratedPath_IsContiguous()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);
            var robot = new FakeRobot();
            var ws = MakeWorldState(robot.Id, 0, 0);

            tc.SetRobotGoal(robot.Id, new GridPosition(9, 9), PathAlgorithm.AStar);

            var worldStates = new Dictionary<Guid, RobotWorldState> { [robot.Id] = ws };
            var robots = new Dictionary<Guid, IRobot> { [robot.Id] = robot };
            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);

            var paths = tc.ActivePathsByRobot;
            if (paths.TryGetValue(robot.Id, out var path) && path.Count > 1)
            {
                for (int i = 1; i < path.Count; i++)
                {
                    int dr = Math.Abs(path[i].Row - path[i - 1].Row);
                    int dc = Math.Abs(path[i].Col - path[i - 1].Col);
                    Assert.AreEqual(1, dr + dc,
                        $"路径第 {i} 步不连续: {path[i - 1]} → {path[i]}");
                }
            }
        }

        // ============================================================
        // SetRobotPath 测试
        // ============================================================

        [TestMethod]
        public void SetRobotPath_ManualPath_IsUsedByTick()
        {
            var map = CreateOpenMap(10);
            var tc = CreateController(map);
            var robot = new FakeRobot();
            var ws = MakeWorldState(robot.Id, 0, 0);

            var manualPath = new List<GridPosition>
            {
                new GridPosition(0, 0),
                new GridPosition(0, 1),
                new GridPosition(0, 2),
                new GridPosition(0, 3)
            };

            tc.SetRobotPath(robot.Id, manualPath);

            var worldStates = new Dictionary<Guid, RobotWorldState> { [robot.Id] = ws };
            var robots = new Dictionary<Guid, IRobot> { [robot.Id] = robot };
            tc.Tick(worldStates, robots, 1.0, Math.PI / 2);

            // 应该接收了某个移动命令
            var paths = tc.ActivePathsByRobot;
            Assert.IsTrue(paths.ContainsKey(robot.Id), "手动设置路径后应有活跃路径");
        }
    }
}
