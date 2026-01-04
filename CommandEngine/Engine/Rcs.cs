using RCS.Core.PathPlaning;
using RCS.Core.Rcs.Messages;
using RCS.Core.Robot;
using RCS.Universal;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RCS.Core.Rcs
{
    /// <summary>
    /// RCS（Robot Control System）核心逻辑中心。
    ///
    /// 主要职责：
    /// 1) 管理地图、机器人集合及其世界状态；
    /// 2) 管理 per-robot 的控制模式（Manual/Auto）；
    /// 3) 接收 UI 的自动任务请求（蛇形 / A* / Dijkstra），放入该机器人的“任务队列”；
    /// 4) 每个 tick 调用 Robot.Update(dt) 推进命令执行；
    /// 5) 更新任务进度 / 世界坐标，并通过消息总线发布世界状态快照给 UI。
    /// </summary>
    public class Rcs
    {
        // =========================
        // 基础数据与依赖
        // =========================

        /// <summary>地图对象（包含行列等信息）。</summary>
        public Map.Map Map { get; }

        /// <summary>
        /// 场景中所有机器人（底层执行对象）。
        /// Key: Robot.Id
        /// </summary>
        public Dictionary<Guid, Robot.Robot> Robots { get; } = new();

        /// <summary>
        /// 每个机器人的世界状态（Pose/运行状态/控制模式等）。
        /// Key: RobotId
        /// </summary>
        public Dictionary<Guid, RobotWorldState> WorldStates { get; } = new();

        /// <summary>消息总线：向 UI 发布 WorldStateUpdated 等消息。</summary>
        private readonly IRcsMessageBus _bus;

        // =========================
        // 自动任务（per-robot 队列）
        // =========================

        /// <summary>
        /// 每个机器人自己的“自动任务队列”（先进先出）。
        /// UI 调用 RequestAutoTask 会把任务塞到队列中，
        /// 在 Update() 的 ProcessAutoTasks 里出队并执行一次（下发命令队列）。
        /// </summary>
        private readonly Dictionary<Guid, Queue<RcsTaskType>> _pendingAutoTasksByRobot = new();

        /// <summary>
        /// 当前任务类型（简化记录），供 UI 快速显示机器人“正在干什么”。
        /// Key: RobotId, Value: TaskType
        /// </summary>
        public Dictionary<Guid, RcsTaskType> CurrentTasks { get; } = new();

        /// <summary>
        /// 任务执行详细状态（进度统计）。
        /// Key: RobotId, Value: status
        /// </summary>
        public Dictionary<Guid, RcsTaskStatus> TaskStatuses { get; } = new();

        // =========================
        // 规划器与仿真参数
        // =========================

        /// <summary>机器人半径（米），用于边界裁剪。</summary>
        private readonly double _robotRadiusMeters = 0.22;

        /// <summary>蛇形路径规划器。</summary>
        private readonly SerpentinePathPlanner _serpentinePlanner;

        /// <summary>A* 网格路径规划器。</summary>
        private readonly IGridPathPlanner _aStarPlanner;

        /// <summary>Dijkstra 网格路径规划器。</summary>
        private readonly IGridPathPlanner _dijkstraPlanner;

        /// <summary>
        /// 当前寻路目标格（通过 UI 右键设置）。
        /// A* / Dijkstra 任务会用到它。
        /// </summary>
        private GridPosition? _pendingPathFindingTarget;

        /// <summary>默认线速度（m/s），用于生成 MoveStraight 命令。</summary>
        private double _defaultSpeed = 1.5;

        /// <summary>默认线加速度（m/s²），用于加速度运动。</summary>
        private double _defaultAcceleration = 0.5;

        /// <summary>
        /// 每个机器人最近一帧的 tick 报告（增量位移/旋转/完成命令数等），供 UI 显示。
        /// </summary>
        public Dictionary<Guid, RobotTickReport> LastTickReports { get; } = new();

        /// <summary>对外暴露默认速度，供 UI 调整。</summary>
        public double DefaultSpeed
        {
            get => _defaultSpeed;
            set => _defaultSpeed = Math.Max(0, value);
        }

        // =========================
        // UI 可视化：路径线
        // =========================

        /// <summary>
        /// 当前用于可视化的路径格子序列（通常来自 A* / Dijkstra）。
        /// UI 会画淡蓝色路径线。
        /// </summary>
        private readonly List<GridPosition> _activePathCells = new();

        /// <summary>只读暴露给 UI。</summary>
        public IReadOnlyList<GridPosition> ActivePathCells => _activePathCells;

        public bool IsPaused { get; private set; }

        // =========================
        // 构造与机器人管理
        // =========================

        /// <summary>
        /// 构造 RCS：初始化地图、消息总线和规划器。
        /// </summary>
        public Rcs(Map.Map map, IRcsMessageBus bus)
        {
            Map = map;
            _bus = bus;

            _serpentinePlanner = new SerpentinePathPlanner(map);

            double cellSize = 0.55;
            _aStarPlanner = new AStarGridPathPlanner(map, cellSize);
            _dijkstraPlanner = new DijkstraGridPathPlanner(map, cellSize);
        }

        /// <summary>
        /// 添加一个机器人并初始化其状态与任务队列。
        /// </summary>
        public Guid AddRobot(WorldPosition initialPose)
        {
            // 新建 Robot（底层执行对象）
            var robot = new Robot.Robot
            {
                MaxSpeed = 10.0,
                CurrentSpeed = _defaultSpeed,
                CurrentAcceleration = _defaultAcceleration
            };

            Robots.Add(robot.Id, robot);

            // 初始化世界状态（含控制模式）
            WorldStates.Add(robot.Id, new RobotWorldState
            {
                RobotId = robot.Id,
                Pose = initialPose,
                State = RobotRunState.Running,
                Mode = ControlMode.Manual
            });

            // 初始化该机器人的自动任务队列
            _pendingAutoTasksByRobot[robot.Id] = new Queue<RcsTaskType>();

            return robot.Id;
        }

        /// <summary>
        /// 删除机器人并清理所有相关缓存。
        /// </summary>
        public bool RemoveRobot(Guid robotId)
        {
            // 停止机器人：清命令/清任务队列等
            StopRobot(robotId);

            Robots.Remove(robotId);
            WorldStates.Remove(robotId);
            CurrentTasks.Remove(robotId);
            TaskStatuses.Remove(robotId);
            LastTickReports.Remove(robotId);

            _pendingAutoTasksByRobot.Remove(robotId);

            return true;
        }

        // =========================
        // 控制模式（per-robot）
        // =========================

        /// <summary>
        /// 设置指定机器人的控制模式（Manual/Auto）。
        /// 注意：这里只影响单个机器人。
        /// </summary>
        public void SetControlMode(Guid robotId, ControlMode mode)
        {
            if (!WorldStates.TryGetValue(robotId, out var ws))
                return;

            if (ws.Mode == mode)
                return;

            ws.Mode = mode;

            if (mode == ControlMode.Manual)
            {
                // 切回手动：清该机器人命令队列、任务状态、挂起任务队列
                if (Robots.TryGetValue(robotId, out var robot))
                    robot.ClearCommands();

                if (CurrentTasks.ContainsKey(robotId))
                    CurrentTasks[robotId] = RcsTaskType.None;

                if (TaskStatuses.TryGetValue(robotId, out var status))
                {
                    status.TaskType = RcsTaskType.None;
                    status.TotalCommands = 0;
                    status.CompletedCommands = 0;
                    status.IsRunning = false;
                }

                ClearPendingAutoTasks(robotId);

                // 状态归 Idle（按你原有策略）
                if (ws.State == RobotRunState.Running)
                    ws.State = RobotRunState.Idle;
            }
            else if (mode == ControlMode.Auto)
            {
                // 进入自动：可把 Idle 的机器人拉回 Running
                if (ws.State == RobotRunState.Idle)
                    ws.State = RobotRunState.Running;
            }
        }

        // =========================
        // 自动任务请求与目标点设置
        // =========================

        /// <summary>
        /// UI 请求：给指定机器人添加一个自动任务（入队），后续在 Update 中出队执行。
        /// </summary>
        public void RequestAutoTask(Guid robotId, RcsTaskType taskType)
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

        /// <summary>
        /// UI 设置寻路目标格（A* / Dijkstra 会用）。
        /// </summary>
        public void SetPathFindingTarget(GridPosition target)
        {
            _pendingPathFindingTarget = target;
        }

        /// <summary>
        /// 清空指定机器人的挂起自动任务队列。
        /// </summary>
        private void ClearPendingAutoTasks(Guid robotId)
        {
            if (_pendingAutoTasksByRobot.TryGetValue(robotId, out var queue))
                queue.Clear();
        }

        /// <summary>
        /// 处理每个机器人的自动任务队列：
        /// - 若队列非空且机器人处于 Auto 模式，则出队一个任务并下发命令队列；
        /// - 若不是 Auto 模式，则清空该机器人的任务队列（按你当前设计）。
        /// </summary>
        private void ProcessAutoTasks()
        {
            foreach (var kv in _pendingAutoTasksByRobot.ToList())
            {
                var robotId = kv.Key;
                var queue = kv.Value;

                if (queue.Count == 0)
                    continue;

                // 如果机器人不存在世界状态，清队列
                if (!WorldStates.TryGetValue(robotId, out var ws))
                {
                    queue.Clear();
                    continue;
                }

                // 非自动模式：清空待执行任务队列（也可以改为保留，视业务需求）
                if (ws.Mode != ControlMode.Auto)
                {
                    queue.Clear();
                    continue;
                }

                // 出队一个任务并执行（生成命令队列）
                var task = queue.Dequeue();

                switch (task)
                {
                    case RcsTaskType.Serpentine:
                        SerpentineMove(robotId);
                        break;

                    case RcsTaskType.AStarPathFinding:
                        if (_pendingPathFindingTarget != null)
                            PathFindingMove(robotId, _aStarPlanner, _pendingPathFindingTarget.Value);
                        break;

                    case RcsTaskType.DijkstraPathFinding:
                        if (_pendingPathFindingTarget != null)
                            PathFindingMove(robotId, _dijkstraPlanner, _pendingPathFindingTarget.Value);
                        break;
                }
            }
        }

        // =========================
        // 仿真推进：每帧 Update
        // =========================

        /// <summary>
        /// 推进所有机器人：
        /// - robot.Update(dt) 执行命令；
        /// - 更新任务进度；
        /// - 记录 LastTickReports；
        /// - 应用增量到 WorldStates（更新 Pose）。
        /// </summary>
        private void StepAllRobots(double dt)
        {
            foreach (var pair in Robots.ToList())
            {
                var robot = pair.Value;

                // 推进机器人底层命令队列
                robot.Update(dt);
                var report = robot.GetTickReport();

                // 任务进度累加：本 tick 完成命令数
                if (TaskStatuses.TryGetValue(report.RobotId, out var status)
                    && status.IsRunning
                    && status.TaskType != RcsTaskType.None)
                {
                    status.CompletedCommands += report.CompletedCommandsThisTick;

                    if (status.CompletedCommands > status.TotalCommands)
                        status.CompletedCommands = status.TotalCommands;

                    // 任务结束
                    if (status.CompletedCommands >= status.TotalCommands && status.TotalCommands > 0)
                    {
                        status.IsRunning = false;

                        // 寻路任务完成：清除路径线与目标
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

                // 记录最近 tick 报告
                LastTickReports[report.RobotId] = report;

                // 把 report 的增量应用到世界坐标
                ApplyRobotReportToWorldState(report);
            }
        }

        /// <summary>
        /// RCS 主循环更新：
        /// 1) 处理自动任务队列（下发命令队列）；
        /// 2) 推进机器人执行；
        /// 3) 发布世界状态给 UI。
        /// </summary>
        public void Update(double dt)
        {
            if (IsPaused)
            {
                PublishWorldState();
                return;
            }
            ProcessAutoTasks();
            StepAllRobots(dt);
            PublishWorldState();
        }

        // =========================
        // 世界状态更新与发布
        // =========================

        /// <summary>
        /// 把机器人增量报告应用到 WorldStates（更新 Pose），同时进行边界裁剪：
        /// - 旋转：更新 theta；
        /// - 平移：根据 MovementLimiter 防止出界；
        /// - 若被裁剪则 StopRobot（清队列并停下）。
        /// </summary>
        private void ApplyRobotReportToWorldState(RobotTickReport report)
        {
            if (!WorldStates.TryGetValue(report.RobotId, out var ws))
                return;

            var p = ws.Pose;
            double thetaNew = p.Theta + report.DeltaAngle;

            double cell = 0.55;
            double mapWidthMeters = Map.Cols * cell;
            double mapHeightMeters = Map.Rows * cell;

            // 无平移（纯旋转）
            if (Math.Abs(report.DeltaDistance) < 1e-9)
            {
                ws.Pose = new WorldPosition(p.X, p.Y, thetaNew);
                return;
            }

            // 有平移：做边界裁剪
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

            // 若被裁剪，说明撞到边界：停止机器人
            if (Math.Abs(clippedDist - report.DeltaDistance) > 1e-9)
            {
                StopRobot(report.RobotId);
            }
        }

        /// <summary>
        /// 打包所有机器人世界状态为 DTO，发布 WorldStateUpdated 消息给 UI。
        /// </summary>
        private void PublishWorldState()
        {
            var robots = WorldStates.Values
                .Select(s => new RobotWorldStateDto
                {
                    RobotId = s.RobotId,
                    Pose = s.Pose,
                    State = s.State,
                    CompletedTasksCount = s.CompletedTasksCount
                })
                .ToList()
                .AsReadOnly();

            var payload = new WorldStateSnapshotMessage(robots);
            var msg = new RcsMessage(RcsMessageType.WorldStateUpdated, payload);
            _bus.Publish(msg);
        }

        // =========================
        // 手动控制（per-robot）
        // =========================

        /// <summary>
        /// 手动控制（枚举版）：
        /// - 仅当该机器人 Mode == Manual 时生效；
        /// - Forward：前进 20m；
        /// - TurnLeft/Right：清空队列后旋转 90°。
        /// </summary>
        public void ManualControl(Guid robotId, ManualCommand cmd)
        {
            if (!WorldStates.TryGetValue(robotId, out var ws) || ws.Mode != ControlMode.Manual)
                return;

            if (!Robots.TryGetValue(robotId, out var robot))
                return;

            double moveSpeed = _defaultSpeed;
            double rotateSpeed = Math.PI / 2;

            robot.CurrentAcceleration = _defaultAcceleration;

            switch (cmd)
            {
                case ManualCommand.Forward:
                    {
                        double longDistance = 20.0;

                        robot.EnqueueCommand(new RobotCommand
                        {
                            Type = RobotCommandType.MoveStraight,
                            TargetDistance = longDistance,
                            Speed = moveSpeed,
                            UseAcceleration = true
                        });
                        break;
                    }

                case ManualCommand.TurnLeft:
                    {
                        robot.ClearCommands();
                        robot.EnqueueCommand(new RobotCommand
                        {
                            Type = RobotCommandType.Rotate,
                            TargetAngle = +Math.PI / 2,
                            Speed = rotateSpeed
                        });
                        break;
                    }

                case ManualCommand.TurnRight:
                    {
                        robot.ClearCommands();
                        robot.EnqueueCommand(new RobotCommand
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
        /// 返回当前机器人正在执行的命令描述（用于 UI 状态显示）。
        /// </summary>
        public string GetCurrentCommandDescription(Guid robotId)
        {
            if (!Robots.TryGetValue(robotId, out var robot))
                return "无机器人";

            var cmd = robot.CurrentCommand;
            if (cmd == null)
                return "当前无命令";

            var culture = CultureInfo.InvariantCulture;

            switch (cmd.Type)
            {
                case RobotCommandType.MoveStraight:
                    {
                        double total = cmd.TargetDistance;
                        double done = cmd.ExecutedDistance;
                        double remain = Math.Max(0, total - done);

                        string doneStr = done.ToString("0.00", culture);
                        string totalStr = total.ToString("0.00", culture);
                        string baseText = $"Move {totalStr} m (已走 {doneStr} m";

                        if (cmd.Speed > 1e-6)
                        {
                            double eta = remain / cmd.Speed;
                            string etaStr = eta.ToString("0.00", culture);
                            return baseText + $", 预计剩余 {etaStr} s)";
                        }

                        return baseText + ")";
                    }

                case RobotCommandType.Rotate:
                    {
                        double total = cmd.TargetAngle;
                        double done = cmd.ExecutedAngle;
                        double remain = total - done;

                        double totalDeg = total * 180.0 / Math.PI;
                        double doneDeg = done * 180.0 / Math.PI;

                        string sign = totalDeg >= 0 ? "+" : "-";
                        string totalAbsStr = Math.Abs(totalDeg).ToString("0.0", culture);
                        string doneAbsStr = Math.Abs(doneDeg).ToString("0.0", culture);

                        string baseText = $"Rotate {sign}{totalAbsStr}° (已转 {doneAbsStr}°";

                        if (cmd.Speed > 1e-6)
                        {
                            double eta = Math.Abs(remain) / cmd.Speed;
                            string etaStr = eta.ToString("0.00", culture);
                            return baseText + $", 预计剩余 {etaStr} s)";
                        }

                        return baseText + ")";
                    }

                default:
                    return "未知命令类型";
            }
        }

        /// <summary>
        /// 手动控制（带参数版）：
        /// - Forward：按距离前进；
        /// - TurnLeft/Right：按角度旋转；
        /// - 仅在 Manual 模式下有效。
        /// </summary>
        public void ManualControl(Guid robotId, ManualCommandWithParam cmd)
        {
            if (!WorldStates.TryGetValue(robotId, out var ws) || ws.Mode != ControlMode.Manual)
                return;

            if (!Robots.TryGetValue(robotId, out var robot))
                return;

            double moveSpeed = _defaultSpeed;
            double rotateSpeed = Math.PI / 2;

            robot.CurrentAcceleration = _defaultAcceleration;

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
                            Speed = moveSpeed,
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

        /// <summary>
        /// 停止指定机器人：
        /// - 清空命令队列；
        /// - 速度置 0；
        /// - 清空挂起自动任务；
        /// - CurrentTasks 置为 None。
        /// </summary>
        public void StopRobot(Guid robotId)
        {
            if (!Robots.TryGetValue(robotId, out var robot))
                return;

            robot.ClearCommands();
            robot.CurrentSpeed = 0.0;

            ClearPendingAutoTasks(robotId);

            CurrentTasks[robotId] = RcsTaskType.None;
        }

        // =========================
        // 全局暂停/恢复（全部机器人）
        // =========================

        /// <summary>
        /// 暂停所有机器人：
        /// - 调用 robot.Pause()；
        /// - WorldState.State 置为 Paused。
        /// </summary>
        public void PauseAllRobots()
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

        /// <summary>
        /// 启动（恢复）所有机器人：
        /// - 调用 robot.Resume(acceleration)；
        /// - WorldState.State 从 Paused 切回 Running。
        /// </summary>
        public void StartAllRobots(double acceleration)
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

        // =========================
        // 自动任务：蛇形 / 寻路
        // =========================

        /// <summary>
        /// 下发蛇形任务命令：
        /// - 清空机器人已有命令队列；
        /// - 根据当前 Pose 计算所在格；
        /// - 规划蛇形路径并入队 Rotate + MoveStraight 命令；
        /// - 初始化任务状态与进度。
        /// </summary>
        public void SerpentineMove(Guid robotId)
        {
            if (!Robots.TryGetValue(robotId, out var robot) ||
                !WorldStates.TryGetValue(robotId, out var ws))
                return;

            robot.ClearCommands();
            robot.CurrentAcceleration = _defaultAcceleration;

            double cell = 0.55;
            int rows = Map.Rows;
            int cols = Map.Cols;

            var pose = ws.Pose;

            int curCol = (int)(pose.X / cell);
            int curRow = (int)(pose.Y / cell);

            curRow = Math.Max(0, Math.Min(rows - 1, curRow));
            curCol = Math.Max(0, Math.Min(cols - 1, curCol));

            int endRow = rows - 1;
            int endCol = cols - 1;

            double moveSpeed = Math.Min(DefaultSpeed, 3.0);
            double rotateSpeed = Math.PI / 2;

            _serpentinePlanner.PlanSerpentineAndEnqueue(
                robot,
                pose,
                curRow, curCol,
                endRow, endCol,
                cell,
                moveSpeed,
                rotateSpeed,
                out int totalCommands);

            ws.State = RobotRunState.Running;
            CurrentTasks[robotId] = RcsTaskType.Serpentine;

            if (!TaskStatuses.TryGetValue(robotId, out var status))
            {
                status = new RcsTaskStatus();
                TaskStatuses[robotId] = status;
            }

            status.TaskType = RcsTaskType.Serpentine;
            status.TotalCommands = totalCommands;
            status.CompletedCommands = 0;
            status.IsRunning = true;
        }

        /// <summary>
        /// 寻路任务入口：使用指定规划器生成从当前格到目标格的路径，
        /// 再把路径转换为 Rotate + MoveStraight 命令队列并入队执行。
        /// </summary>
        private void PathFindingMove(Guid robotId, IGridPathPlanner planner, GridPosition target)
        {
            if (!Robots.TryGetValue(robotId, out var robot) ||
                !WorldStates.TryGetValue(robotId, out var ws))
                return;

            robot.ClearCommands();
            robot.CurrentAcceleration = _defaultAcceleration;

            double cell = 0.55;
            int rows = Map.Rows;
            int cols = Map.Cols;

            var pose = ws.Pose;

            int curCol = (int)(pose.X / cell);
            int curRow = (int)(pose.Y / cell);

            curRow = Math.Max(0, Math.Min(rows - 1, curRow));
            curCol = Math.Max(0, Math.Min(cols - 1, curCol));

            var start = new GridPosition(curRow, curCol);

            if (_pendingPathFindingTarget == null)
                return;

            var goal = target;

            var rawPath = planner.FindPath(start, goal);
            if (rawPath == null || rawPath.Count == 0)
                return;

            // 折线压缩：只保留方向变化点（减少 waypoint / 命令数）
            var path = CompressPath(rawPath);

            _activePathCells.Clear();
            _activePathCells.AddRange(path);

            double moveSpeed = Math.Min(DefaultSpeed, 3.0);
            double rotateSpeed = Math.PI / 2;

            EnqueueCommandsAlongPath(robot, pose, path, cell, moveSpeed, rotateSpeed, out int totalCommands);

            ws.State = RobotRunState.Running;

            var taskType = planner == _aStarPlanner
                ? RcsTaskType.AStarPathFinding
                : RcsTaskType.DijkstraPathFinding;

            CurrentTasks[robotId] = taskType;

            if (!TaskStatuses.TryGetValue(robotId, out var status))
            {
                status = new RcsTaskStatus();
                TaskStatuses[robotId] = status;
            }

            status.TaskType = taskType;
            status.TotalCommands = totalCommands;
            status.CompletedCommands = 0;
            status.IsRunning = true;
        }
        private static IReadOnlyList<GridPosition> CompressPath(IReadOnlyList<GridPosition> path)
        {
            if (path == null || path.Count <= 2)
                return path ?? System.Array.Empty<GridPosition>();

            var result = new List<GridPosition>
    {
        path[0]
    };

            int prevDr = path[1].Row - path[0].Row;
            int prevDc = path[1].Col - path[0].Col;

            for (int i = 2; i < path.Count; i++)
            {
                int dr = path[i].Row - path[i - 1].Row;
                int dc = path[i].Col - path[i - 1].Col;

                if (dr != prevDr || dc != prevDc)
                {
                    // 方向发生变化：保留拐点（即 i-1）
                    result.Add(path[i - 1]);
                    prevDr = dr;
                    prevDc = dc;
                }
            }

            // 终点必保留
            result.Add(path[path.Count - 1]);
            return result;
        }
        /// <summary>
        /// 将格子路径转换为命令队列：
        /// - 每走到一个新格：先旋转到该方向，再前进到该格中心。
        /// </summary>
        private void EnqueueCommandsAlongPath(
            Robot.Robot robot,
            WorldPosition startPose,
            IReadOnlyList<GridPosition> path,
            double cellSize,
            double moveSpeed,
            double rotateSpeed,
            out int totalCommands)
        {
            totalCommands = 0;
            if (path.Count < 2)
                return;

            double currentTheta = startPose.Theta;
            double currentX = startPose.X;
            double currentY = startPose.Y;

            for (int i = 1; i < path.Count; i++)
            {
                var curr = path[i];

                // 目标格中心坐标
                double targetX = (curr.Col + 0.5) * cellSize;
                double targetY = (curr.Row + 0.5) * cellSize;

                double dx = targetX - currentX;
                double dy = targetY - currentY;

                // 注意：这里用 -dy 与坐标系有关（与你现有逻辑一致）
                double targetTheta = Math.Atan2(-dy, dx);

                double deltaTheta = NormalizeAngle(targetTheta - currentTheta);

                // 1) 先旋转到目标方向
                if (Math.Abs(deltaTheta) > 1e-3)
                {
                    robot.EnqueueCommand(new RobotCommand
                    {
                        Type = RobotCommandType.Rotate,
                        TargetAngle = deltaTheta,
                        Speed = rotateSpeed
                    });
                    totalCommands++;
                    currentTheta = targetTheta;
                }

                // 2) 再前进到该格中心
                double distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance > 1e-4)
                {
                    robot.EnqueueCommand(new RobotCommand
                    {
                        Type = RobotCommandType.MoveStraight,
                        TargetDistance = distance,
                        Speed = moveSpeed,
                        UseAcceleration = true
                    });
                    totalCommands++;

                    // 更新“当前点”到该格中心
                    currentX = targetX;
                    currentY = targetY;
                }
            }
        }

        /// <summary>
        /// 将角度归一化到 (-π, π]，避免累计角度过大。
        /// </summary>
        private static double NormalizeAngle(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle <= -Math.PI) angle += 2 * Math.PI;
            return angle;
        }
    }
}