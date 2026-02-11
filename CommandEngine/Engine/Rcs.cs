using RCS.Core.Map;
using RCS.Core.PathPlaning;
using RCS.Core.Rcs.Messages;
using RCS.Core.Robot;
using RCS.Universal;
using System;
using System.Collections.Generic;
using System.Linq;

namespace RCS.Core.Rcs
{

    /// </summary>
    public class Rcs
    {
        // =========================
        // 1) 基础数据与依赖
        // =========================

        /// <summary>地图对象（行列、尺寸等）。</summary>
        public IMap Map { get; }

        /// <summary>
        /// 场景中所有机器人（底层执行体）。
        /// 这是“控制执行层”：命令队列、速度、加速度、Update(dt) 都在 Robot 内部。
        /// Key: Robot.Id
        /// </summary>
        public Dictionary<Guid, IRobot> Robots { get; } = new();

        /// <summary>
        /// 每个机器人的“世界状态”（给 UI 看的状态与位姿）。
        /// 注意：真正执行命令的是 Robots 里的 robot，
        /// 世界坐标的更新是通过 ApplyRobotReportToWorldState(report) 把 robot 的增量同步过来。
        /// Key: RobotId
        /// </summary>
        public Dictionary<Guid, RobotWorldState> WorldStates { get; } = new();

        /// <summary>
        /// 消息总线：负责把 WorldStateUpdated 等消息发布给 UI 层。
        /// </summary>
        private readonly IRcsMessageBus _bus;

        /// <summary>全局同步锁：所有读写 Robots/WorldStates 等字典的操作必须持有此锁。</summary>
        private readonly object _lock = new object();

        /// <summary>全局配置对象：所有参数集中管理。</summary>
        public RcsConfig Config { get; }

        // =========================
        // 2) 自动任务（per-robot 队列）
        // =========================

        /// <summary>
        /// 每个机器人自己的“自动任务队列”（先进先出 FIFO）。
        ///
        /// UI 调 RequestAutoTask(robotId, taskType) 只是把任务类型放进队列，
        /// 真正“开始执行任务、生成命令”发生在 Update() -> ProcessAutoTasks() 中。
        /// </summary>
        private readonly Dictionary<Guid, Queue<RcsTaskType>> _pendingAutoTasksByRobot = new();

        /// <summary>
        /// 当前任务类型（更偏 UI 显示用）。
        /// 注意：它不是队列；只是记录“当前正在执行哪种任务”。
        /// </summary>
        public Dictionary<Guid, RcsTaskType> CurrentTasks { get; } = new();

        /// <summary>
        /// 每个机器人的任务执行进度信息：
        /// TotalCommands / CompletedCommands / IsRunning 等。
        /// </summary>
        public Dictionary<Guid, RcsTaskStatus> TaskStatuses { get; } = new();

        // =========================
        // 3) 规划器与仿真参数
        // =========================

        /// <summary>机器人半径（米），用于边界裁剪（防止出界）。</summary>
        private readonly double _robotRadiusMeters;

        /// <summary>蛇形路径规划器：用来生成覆盖式清扫路径等。</summary>
        private readonly SerpentinePathPlanner _serpentinePlanner;

        /// <summary>A* 网格路径规划器。</summary>
        private readonly IGridPathPlanner _aStarPlanner;

        /// <summary>Dijkstra 网格路径规划器。</summary>
        private readonly IGridPathPlanner _dijkstraPlanner;

        /// <summary>
        /// UI 右键设置的“寻路目标格”：
        /// A* / Dijkstra 任务执行时会读取它作为 goal。
        /// </summary>
        private GridPosition? _pendingPathFindingTarget;

        /// <summary>默认线加速度（m/s²）。</summary>
        private readonly double _defaultAcceleration;

        private readonly double _cellSizeMeters;

        /// <summary>
        /// 每个机器人最近一帧（tick）的执行报告：增量位移/旋转/完成命令数等。
        /// UI 可以用它显示“这一帧走了多少/转了多少/完成了几条命令”。
        /// </summary>
        public Dictionary<Guid, RobotTickReport> LastTickReports { get; } = new();

        /// <summary>
        /// 目标速度上限（m/s），作为 MoveStraight 的 vMax。
        /// 注意：robot 会做加速过程，但上限不超过这个值。
        /// </summary>
        private double _speedLimit;

        /// <summary>
        /// 修改 SpeedLimit 时，同时把所有 robot.MaxSpeed 更新掉（即时生效）。
        /// </summary>
        public double SpeedLimit
        {
            get => _speedLimit;
            set
            {
                lock (_lock)
                {
                    double newLimit = Math.Max(0, value);
                    _speedLimit = newLimit;

                    foreach (var robot in Robots.Values)
                    {
                        robot.MaxSpeed = newLimit;
                    }
                }
            }
        }

        // =========================
        // 4) UI 可视化：路径线
        // =========================

        /// <summary>
        /// 当前用于 UI 可视化的路径格子序列（A* / Dijkstra 规划出的路径）。
        /// UI 可以根据这个画一条“规划路径线”。
        /// </summary>
        private readonly List<GridPosition> _activePathCells = new();


        /// <summary>
        /// 全局暂停标记：为 true 时 Update(dt) 不推进机器人，只发布当前状态快照。
        /// </summary>
        public bool IsPaused { get; private set; }

        private readonly TrafficController _traffic;

        public TrafficController Traffic => _traffic;

        // =========================
        // 5) 构造与机器人管理
        // =========================

        /// <summary>
        /// 构造 RCS：
        /// - 保存 Map/Bus
        /// - 初始化规划器（蛇形、A*、Dijkstra）
        /// </summary>
        public Rcs(IMap map, IRcsMessageBus bus, RcsConfig config = null)
        {
            Config = config ?? new RcsConfig();
            Map = map;
            _bus = bus;

            _cellSizeMeters = Config.CellSizeMeters;
            _robotRadiusMeters = Config.RobotRadiusMeters;
            _defaultAcceleration = Config.DefaultAcceleration;
            _speedLimit = Config.DefaultSpeedLimit;

            _serpentinePlanner = new SerpentinePathPlanner(map);

            _aStarPlanner = PathPlannerFactory.Create(PathAlgorithm.AStar, map, _cellSizeMeters);
            _dijkstraPlanner = PathPlannerFactory.Create(PathAlgorithm.Dijkstra, map, _cellSizeMeters);

            _traffic = new TrafficController(map, _cellSizeMeters, _aStarPlanner, _dijkstraPlanner, lookahead: Config.Lookahead);
        }

        /// <summary>
        /// 添加一个机器人并初始化数据结构：
        /// - Robots：新增一个 Robot 执行体
        /// - WorldStates：新增一个世界状态（包含初始 pose、模式 Manual）
        /// - _pendingAutoTasksByRobot：给该机器人创建任务队列
        /// </summary>
        public Guid AddRobot(WorldPosition initialPose)
        {
            lock (_lock)
            {
                var robot = new Robot.Robot(
                    Config.DefaultSpeedLimit,
                    _defaultAcceleration,
                    Config.MaxAcceleration,
                    Config.MaxDeceleration
                )
                {
                    CurrentSpeed = 0.0
                };

                Robots.Add(robot.Id, robot);

                WorldStates.Add(robot.Id, new RobotWorldState
                {
                    RobotId = robot.Id,
                    Pose = initialPose,
                    State = RobotRunState.Running,
                    Mode = ControlMode.Manual
                });

                _pendingAutoTasksByRobot[robot.Id] = new Queue<RcsTaskType>();

                return robot.Id;
            }
        }

        /// <summary>
        /// 删除机器人：
        /// - 先 StopRobot() 清命令/清任务/清 pending 队列
        /// - 再从各种字典中移除相关数据
        /// </summary>
        public bool RemoveRobot(Guid robotId)
        {
            lock (_lock)
            {
                StopRobotInternal(robotId);

                _traffic.RemoveRobot(robotId);

                Robots.Remove(robotId);
                WorldStates.Remove(robotId);
                CurrentTasks.Remove(robotId);
                TaskStatuses.Remove(robotId);
                LastTickReports.Remove(robotId);

                _pendingAutoTasksByRobot.Remove(robotId);

                return true;
            }
        }

        // =========================
        // 6) 控制模式（per-robot）
        // =========================

        /// <summary>
        /// 设置某个机器人的模式：Manual/Auto。
        ///
        /// 关键点：
        /// - Manual：清命令、清任务、清 pending auto tasks，通常让机器人回 Idle
        /// - Auto：允许 ProcessAutoTasks 出队任务并执行；可把 Idle 切回 Running
        /// </summary>
        public void SetControlMode(Guid robotId, ControlMode mode)
        {
            lock (_lock)
            {
                SetControlModeInternal(robotId, mode);
            }
        }

        private void SetControlModeInternal(Guid robotId, ControlMode mode)
        {
            if (!WorldStates.TryGetValue(robotId, out var ws))
                return;

            if (ws.Mode == mode)
                return;

            ws.Mode = mode;

            if (mode == ControlMode.Manual)
            {
                // 切回手动：终止“自动控制链路”
                if (Robots.TryGetValue(robotId, out var robot))
                    robot.ClearCommands(); // 停止执行自动下发的命令

                // UI 显示用：当前任务置空
                if (CurrentTasks.ContainsKey(robotId))
                    CurrentTasks[robotId] = RcsTaskType.None;

                // 运行状态切 Idle（按你现有策略）
                if (ws.State == RobotRunState.Running)
                    ws.State = RobotRunState.Idle;
            }
            else if (mode == ControlMode.Auto)
            {
                // 进入自动：允许继续执行队列任务
                if (ws.State == RobotRunState.Idle)
                    ws.State = RobotRunState.Running;
            }
        }

        // =========================
        // 7) 自动任务请求与目标点设置
        // =========================

        /// <summary>
        /// UI 请求给某个机器人添加一个自动任务：
        /// - 这里只是“入队”
        /// - 真正执行发生在 Update() -> ProcessAutoTasks()
        /// </summary>
        public void RequestAutoTask(Guid robotId, RcsTaskType taskType)
        {
            lock (_lock)
            {
                if (taskType == RcsTaskType.None)
                    return;

                if (!_pendingAutoTasksByRobot.TryGetValue(robotId, out var queue))
                {
                    queue = new Queue<RcsTaskType>();
                    _pendingAutoTasksByRobot[robotId] = queue;
                }

                queue.Enqueue(taskType);
            }
        }

        /// <summary>
        /// UI 设置寻路目标格（A*/Dijkstra 任务会读取）。
        /// </summary>
        public void SetPathFindingTarget(GridPosition target)
        {
            lock (_lock)
            {
                _pendingPathFindingTarget = target;
            }
        }

        // =========================
        // 8) 仿真推进：每帧 Update
        // =========================

        /// <summary>
        /// 推进所有机器人执行命令（Update 的第二阶段）：
        ///
        /// 对每个 robot：
        /// 1) robot.Update(dt) 推进命令执行（底层计算：位移/旋转/速度变化等）
        /// 2) robot.GetTickReport() 拿到本 tick 的增量报告 report
        /// 3) 用 report 更新任务进度（CompletedCommands += 本 tick 完成数）
        /// 4) 若任务完成：标记任务结束、清路径线/目标、设置 Idle
        /// 5) 把 report 缓存到 LastTickReports 给 UI
        /// 6) ApplyRobotReportToWorldState(report) 把增量同步到世界 Pose
        /// </summary>
        private void StepAllRobots(double dt)
        {
            foreach (var pair in Robots.ToList())
            {
                var robot = pair.Value;

                // (1) 推进该机器人命令队列
                robot.Update(dt);

                // (2) 获取“这一帧执行结果”：走了多少、转了多少、完成了几条命令等
                var report = robot.GetTickReport();

                // (3) 更新任务进度
                if (TaskStatuses.TryGetValue(report.RobotId, out var status)
                    && status.IsRunning
                    && status.TaskType != RcsTaskType.None)
                {
                    status.CompletedCommands += report.CompletedCommandsThisTick;

                    if (status.CompletedCommands > status.TotalCommands)
                        status.CompletedCommands = status.TotalCommands;

                    // (4) 任务结束判定
                    if (status.CompletedCommands >= status.TotalCommands && status.TotalCommands > 0)
                    {
                        status.IsRunning = false;

                        // 寻路任务结束：清空 UI 路径线 + 清目标
                        if (status.TaskType == RcsTaskType.AStarPathFinding
                            || status.TaskType == RcsTaskType.DijkstraPathFinding)
                        {
                            _activePathCells.Clear();
                            _pendingPathFindingTarget = null;
                        }

                        if (CurrentTasks.ContainsKey(report.RobotId))
                            CurrentTasks[report.RobotId] = RcsTaskType.None;

                        if (WorldStates.TryGetValue(report.RobotId, out var ws))
                            ws.State = RobotRunState.Idle;
                    }
                }

                // (5) 保存 report 给 UI
                LastTickReports[report.RobotId] = report;

                // (6) 把 robot 的增量应用到“世界状态坐标”上
                ApplyRobotReportToWorldState(report);
            }
        }

        /// <summary>
        /// RCS 对外的每帧更新入口（最重要的函数之一）：
        ///
        /// Update(dt) 的顺序：
        /// - 若 IsPaused：不推进，只发布（UI 能继续刷新显示）
        /// - ProcessAutoTasks：根据 pending 队列下发任务命令（只出队 1 个）
        /// - StepAllRobots(dt)：推进执行、更新进度、同步 pose
        /// - PublishWorldState：发世界状态快照给 UI
        /// </summary>
        public void Update(double dt)
        {
            lock (_lock)
            {
                if (IsPaused)
                {
                    PublishWorldState();
                    return;
                }

                _traffic.Tick(WorldStates, Robots, SpeedLimit, rotateSpeed: Config.DefaultRotateSpeed);

                StepAllRobots(dt);
                PublishWorldState();
            }
        }

        // =========================
        // 9) 世界状态更新与发布
        // =========================

        /// <summary>
        /// 把机器人 TickReport 里的“增量”同步到 WorldStates（Pose）里，并做边界裁剪。
        ///
        /// report 内容一般包括：
        /// - DeltaAngle：本帧旋转角度
        /// - DeltaDistance：本帧前进距离（沿朝向）
        ///
        /// 处理逻辑：
        /// 1) 先更新角度 thetaNew
        /// 2) 如果没有平移：只更新 Pose.Theta
        /// 3) 如果有平移：调用 MovementLimiter.ClipDistanceWithRadius
        ///    把移动裁剪到地图边界内（考虑机器人半径）
        /// 4) 如果发生裁剪（说明撞边界）：StopRobot() 清命令并停下
        /// </summary>
        private void ApplyRobotReportToWorldState(RobotTickReport report)
        {
            if (!WorldStates.TryGetValue(report.RobotId, out var ws))
                return;

            var p = ws.Pose;

            // (1) 先更新角度
            double thetaNew = p.Theta + report.DeltaAngle;

            // 地图尺寸（米）
            double cell = _cellSizeMeters;
            double mapWidthMeters = Map.Cols * cell;
            double mapHeightMeters = Map.Rows * cell;

            // (2) 纯旋转：直接写回
            if (Math.Abs(report.DeltaDistance) < 1e-9)
            {
                ws.Pose = new WorldPosition(p.X, p.Y, thetaNew);
                return;
            }

            // (3) 有平移：边界裁剪
            double finalX, finalY;
            double clippedDist = MovementLimiter.ClipDistanceWithRadius(
                p.X, p.Y,
                thetaNew,
                report.DeltaDistance,
                mapWidthMeters,
                mapHeightMeters,
                _robotRadiusMeters,
                out finalX,
                out finalY);

            ws.Pose = new WorldPosition(finalX, finalY, thetaNew);

            // (4) 被裁剪 => 碰到边界 => 停止机器人
            if (Math.Abs(clippedDist - report.DeltaDistance) > 1e-9)
            {
                StopRobot(report.RobotId);
            }
        }

        /// <summary>
        /// 把 WorldStates 组装成 DTO，并通过消息总线发布给 UI。
        ///
        /// 注意：
        /// - WorldStates 里有 Pose/State 等
        /// - robot.CurrentSpeed 在 Robots 里，所以这里会补充到 DTO
        /// </summary>
        private void PublishWorldState()
        {
            var robots = WorldStates.Values
                .Select(s =>
                {
                    double speed = 0;
                    if (Robots.TryGetValue(s.RobotId, out var r))
                        speed = r.CurrentSpeed;

                    return new RobotWorldStateDto
                    {
                        RobotId = s.RobotId,
                        Pose = s.Pose,
                        State = s.State,
                        CompletedTasksCount = s.CompletedTasksCount,
                        CurrentSpeed = speed
                    };
                })
                .ToList()
                .AsReadOnly();

            var payload = new WorldStateSnapshotMessage(robots);
            var msg = new RcsMessage(RcsMessageType.WorldStateUpdated, payload);
            _bus.Publish(msg);
        }

        // =========================
        // 10) 手动控制（per-robot）
        // =========================

        /// <summary>
        /// 手动控制（无参数版本）：
        ///
        /// 前提：该机器人必须处于 Manual 模式，否则忽略。
        ///
        /// 行为：
        /// - Forward：追加一条直行 20m 命令（不会清队列）
        /// - TurnLeft/Right：清空队列后旋转 90°（避免叠加旋转造成意外）
        /// </summary>
        public void ManualControl(Guid robotId, ManualCommand cmd)
        {
            lock (_lock)
            {
                if (!WorldStates.TryGetValue(robotId, out var ws) || ws.Mode != ControlMode.Manual)
                    return;

                if (!Robots.TryGetValue(robotId, out var robot))
                    return;

                double rotateSpeed = Config.DefaultRotateSpeed;

                switch (cmd)
                {
                case ManualCommand.Forward:
                    robot.ForceCommand(new RobotCommand
                    {
                        Type = RobotCommandType.MoveStraight,
                        TargetDistance = 20.0,
                        Speed = SpeedLimit,
                        UseAcceleration = true
                    });
                    break;

                case ManualCommand.TurnLeft:
                    robot.ForceCommand(new RobotCommand
                    {
                        Type = RobotCommandType.Rotate,
                        TargetAngle = +Math.PI / 2,
                        Speed = rotateSpeed
                    });
                    break;

                case ManualCommand.TurnRight:
                    robot.ForceCommand(new RobotCommand
                    {
                        Type = RobotCommandType.Rotate,
                        TargetAngle = -Math.PI / 2,
                        Speed = rotateSpeed
                    });
                    break;
                }
            }
        }


        /// <summary>
        /// 手动控制（带参数版本）：
        /// - Forward：按 cmd.Value 距离前进
        /// - TurnLeft/Right：按 cmd.Value 角度旋转（取绝对值）
        /// - 仅 Manual 模式下生效
        /// </summary>
        public void ManualControl(Guid robotId, ManualCommandWithParam cmd)
        {
            lock (_lock)
            {
                if (!WorldStates.TryGetValue(robotId, out var ws) || ws.Mode != ControlMode.Manual)
                    return;

                if (!Robots.TryGetValue(robotId, out var robot))
                    return;

                double rotateSpeed = Config.DefaultRotateSpeed;

            switch (cmd.Command)
            {
                case ManualCommand.Forward:
                    {
                        double distance = cmd.Value;
                        if (distance <= 0)
                            return;

                        robot.EnqueueCommand(new RobotCommand
                        {
                            Type = RobotCommandType.MoveStraight,
                            TargetDistance = distance,
                            Speed = SpeedLimit,
                            UseAcceleration = true
                        });
                        break;
                    }

                case ManualCommand.TurnLeft:
                    {
                        robot.ClearCommands();

                        double angle = Math.Abs(cmd.Value);
                        if (angle <= 0)
                            return;

                        robot.EnqueueCommand(new RobotCommand
                        {
                            Type = RobotCommandType.Rotate,
                            TargetAngle = +angle,
                            Speed = rotateSpeed
                        });
                        break;
                    }

                case ManualCommand.TurnRight:
                    {
                        robot.ClearCommands();

                        double angle = Math.Abs(cmd.Value);
                        if (angle <= 0)
                            return;

                        robot.EnqueueCommand(new RobotCommand
                        {
                            Type = RobotCommandType.Rotate,
                            TargetAngle = -angle,
                            Speed = rotateSpeed
                        });
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// 立即停止某个机器人（硬停止）：
        /// - 清空 robot 命令队列
        /// - 当前速度清零
        /// - 清空 pending 自动任务
        /// - CurrentTasks 标记为 None
        /// </summary>
        public void StopRobot(Guid robotId)
        {
            lock (_lock)
            {
                StopRobotInternal(robotId);
            }
        }

        private void StopRobotInternal(Guid robotId)
        {
            if (!Robots.TryGetValue(robotId, out var robot))
                return;

            robot.ClearCommands();
            robot.CurrentSpeed = 0.0;

            CurrentTasks[robotId] = RcsTaskType.None;

            _traffic.RemoveRobot(robotId);
        }

        // =========================
        // 11) 全局暂停/恢复（全部机器人）
        // =========================

        /// <summary>
        /// 暂停所有机器人：
        /// - Rcs.IsPaused = true（Update 不再 StepAllRobots）
        /// - robot.Pause()（底层也暂停）
        /// - WorldStates.State 显示为 Paused
        /// </summary>
        public void PauseAllRobots()
        {
            lock (_lock)
            {
                IsPaused = true;
                foreach (var robot in Robots.Values)
                {
                    robot.Pause();
                }

                foreach (var ws in WorldStates.Values)
                {
                    ws.State = RobotRunState.Paused;
                }
            }
        }

        /// <summary>
        /// 恢复所有机器人：
        /// - Rcs.IsPaused = false（Update 恢复推进）
        /// - robot.Resume(acceleration)（底层恢复，并设置加速度）
        /// - WorldStates.State 从 Paused 切回 Running
        /// </summary>
        public void StartAllRobots(double acceleration)
        {
            lock (_lock)
            {
                IsPaused = false;
                foreach (var robot in Robots.Values)
                {
                    robot.Resume(acceleration);
                }

                foreach (var ws in WorldStates.Values)
                {
                    if (ws.State == RobotRunState.Paused)
                        ws.State = RobotRunState.Running;
                }
            }
        }

        public void SerpentineMove(Guid robotId)
        {
            lock (_lock)
            {
                if (!Robots.TryGetValue(robotId, out var robot) ||
                    !WorldStates.TryGetValue(robotId, out var ws))
                    return;

            robot.ClearCommands();

            double cell = _cellSizeMeters;
            int rows = Map.Rows;
            int cols = Map.Cols;

            var pose = ws.Pose;

            int curCol = (int)(pose.X / cell);
            int curRow = (int)(pose.Y / cell);

            curRow = Math.Max(0, Math.Min(rows - 1, curRow));
            curCol = Math.Max(0, Math.Min(cols - 1, curCol));

            int endRow = rows - 1;
            int endCol = cols - 1;

            bool leftToRight = Math.Cos(pose.Theta) >= 0.0;

            var path = _serpentinePlanner.BuildSerpentineGridPath(
                curRow, curCol, endRow, endCol, leftToRight);

            _traffic.SetRobotPath(robotId, path);

                ws.State = RobotRunState.Running;
                CurrentTasks[robotId] = RcsTaskType.Serpentine;
            }
        }

        // =========================
        // 12) 线程安全辅助方法
        // =========================

        /// <summary>返回所有机器人 ID 的快照（线程安全）</summary>
        public List<Guid> GetRobotIds()
        {
            lock (_lock) { return Robots.Keys.ToList(); }
        }

        /// <summary>线程安全地查找机器人</summary>
        public bool TryGetRobot(Guid id, out IRobot robot)
        {
            lock (_lock) { return Robots.TryGetValue(id, out robot); }
        }

        /// <summary>线程安全地查找世界状态</summary>
        public bool TryGetWorldState(Guid id, out RobotWorldState ws)
        {
            lock (_lock) { return WorldStates.TryGetValue(id, out ws); }
        }

        /// <summary>调整机器人加速度（线程安全）</summary>
        public void AdjustRobotAcceleration(Guid id, double delta)
        {
            lock (_lock)
            {
                if (Robots.TryGetValue(id, out var robot))
                    robot.CurrentAcceleration += delta;
            }
        }

        /// <summary>为所有机器人分配随机目标并开始移动（线程安全）</summary>
        public void StartRandomMoveAll(PathAlgorithm algorithm)
        {
            lock (_lock)
            {
                var ids = Robots.Keys.ToList();
                foreach (var robotId in ids)
                    SetControlModeInternal(robotId, ControlMode.Auto);

                _traffic.AssignRandomGoalsToAll(ids, WorldStates, algorithm);
            }
        }
    }
}