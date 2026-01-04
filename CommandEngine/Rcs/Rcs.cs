using RCS.Core.Rcs.Messages;
using RCS.Core.Robot;
using RCS.Universal;
using System;
using System.Collections.Generic;
using System.Linq;

namespace RCS.Core.Rcs
{
    /// <summary>
    /// RCS 核心控制类（逻辑中心）。
    ///
    /// 主要职责：
    /// 1. 管理地图（Map）、所有机器人（Robots）以及它们的世界状态（WorldStates）。
    /// 2. 维护当前控制模式：手动 / 自动。
    /// 3. 接收 UI 请求的自动任务（蛇形等），在 Update 中触发执行。
    /// 4. 每帧调用各个 Robot.Update(dt)，拿到 RobotTickReport：
    ///    - 更新 RobotWorldState 中的位置 / 朝向
    ///    - 更新任务进度（TaskStatuses）
    /// 5. 将世界状态快照通过消息总线 IRcsMessageBus 发布，UI 或其他模块订阅使用。
    ///
    /// 关联：
    /// - Map.Map：提供 Rows / Cols 等，用于蛇形规划和边界裁剪。
    /// - Robot.Robot：底层执行单元，维护命令队列与物理推进。
    /// - SerpentinePathPlanner：根据地图 + 当前姿态生成蛇形路径和命令。
    /// - IRcsMessageBus：用于向 UI 发送 WorldStateUpdated 消息。
    /// - TaskStatuses：用于记录每个机器人的当前任务及进度，UI 用来展示“任务进度 x%”。
    /// </summary>
    public class Rcs
    {
        /// <summary>当前地图。</summary>
        public Map.Map Map { get; }

        /// <summary>场景中所有机器人（底层执行对象）。Key 为 Robot.Id。</summary>
        public Dictionary<Guid, Robot.Robot> Robots { get; } = new();

        /// <summary>每个机器人的世界状态（位置、朝向、运行状态等）。Key 为 RobotId。</summary>
        public Dictionary<Guid, RobotWorldState> WorldStates { get; } = new();

        /// <summary>消息总线，用于向外发布世界状态等消息。</summary>
        private readonly IRcsMessageBus _bus;

        /// <summary>当前控制模式：手动 / 自动。</summary>
        public ControlMode Mode { get; private set; } = ControlMode.Manual;

        /// <summary>
        /// 挂起的自动任务类型。
        /// - UI 调用 RequestAutoTask 时设置
        /// - 在下一次 Update 中检查并真正调用对应的任务函数（如 SerpentineMove）
        /// - 执行后会清空
        /// </summary>
        private RcsTaskType _pendingAutoTask = RcsTaskType.None;

        /// <summary>挂起任务对应的机器人 ID。</summary>
        private Guid _pendingAutoTaskRobotId = Guid.Empty;

        /// <summary>
        /// 每个机器人当前执行的任务类型（简化记录）。
        /// - 仅存 TaskType，方便快速得知“这个机器人在干什么”。
        /// - 具体进度和状态在 TaskStatuses 中。
        /// </summary>
        public Dictionary<Guid, RcsTaskType> CurrentTasks { get; } = new();

        /// <summary>
        /// 每个机器人当前任务的详细状态：
        /// - TaskType：任务类型
        /// - TotalCommands：任务总命令数
        /// - CompletedCommands：已完成命令数
        /// - IsRunning：任务是否进行中
        /// UI 根据这里的 ProgressPercent 显示任务进度。
        /// </summary>
        public Dictionary<Guid, RcsTaskStatus> TaskStatuses { get; } = new();

        /// <summary>机器人半径（米），用于边界裁剪时预留安全半径。</summary>
        private readonly double _robotRadiusMeters = 0.22;

        /// <summary>蛇形路径规划器：负责从当前姿态和网格范围生成蛇形路径和命令。</summary>
        private readonly SerpentinePathPlanner _serpentinePlanner;

        // ===== 全局默认参数（由 UI 控制面板调节） =====

        private double _defaultSpeed = 1.5;         // 默认线速度 m/s
        private double _defaultAcceleration = 0.0;  // 默认线加速度 m/s^2


        /// <summary>
        /// 记录每个机器人最近一次增量（RobotTickReport），
        /// 主要用于 UI 显示“最近增量：转向 X° 前进 Y m”等信息。
        /// Key 为 RobotId。
        /// </summary>
        public Dictionary<Guid, RobotTickReport> LastTickReports { get; } = new();

        /// <summary>默认速度属性，对外暴露给 UI 调整。</summary>
        public double DefaultSpeed
        {
            get => _defaultSpeed;
            set => _defaultSpeed = Math.Max(0, value); // 不允许负速度
        }

        /// <summary>默认加速度属性，对外暴露给 UI 调整。</summary>
        public double DefaultAcceleration
        {
            get => _defaultAcceleration;
            set => _defaultAcceleration = value;
        }

        /// <summary>
        /// 获取第一个机器人的当前速度（主要用于 UI 显示）。
        /// 若没有机器人则返回 0。
        /// </summary>
        public double GetFirstRobotCurrentSpeed()
        {
            if (Robots.Count == 0) return 0;
            foreach (var r in Robots.Values)
                return r.CurrentSpeed; // 只取第一个
            return 0;
        }

        /// <summary>
        /// 添加一个机器人到场景中，并设置其初始 Pose 与基础运动参数。
        /// 返回新机器人的 Id，UI 可用它进行绑定与控制。
        /// </summary>
        public Guid AddRobot(WorldPosition initialPose)
        {
            var robot = new Robot.Robot
            {
                MaxSpeed = 10.0,              // 最高速度 10m/s
                CurrentSpeed = _defaultSpeed, // 初速度（也可以设为 0）
                CurrentAcceleration = _defaultAcceleration
            };

            Robots.Add(robot.Id, robot);

            WorldStates.Add(robot.Id, new RobotWorldState
            {
                RobotId = robot.Id,
                Pose = initialPose,           // 初始位置和朝向
                State = RobotRunState.Running // 默认认为在“运行”状态
            });

            // 注意：这里没有初始化 CurrentTasks / TaskStatuses，
            // 一般是在真正开始任务（如蛇形）时再填充。

            return robot.Id;
        }

        // 给外部（手动控制、蛇形等）用的辅助方法
        public double GetDefaultSpeed() => _defaultSpeed;
        public double GetDefaultAcceleration() => _defaultAcceleration;

        /// <summary>
        /// 由 UI 调用：请求为某个机器人启动一个自动任务（如蛇形）。
        /// 请求会先暂存为 _pendingAutoTask/_pendingAutoTaskRobotId，
        /// 然后在下一次 Update 中根据 Mode==Auto 决定是否真正触发。
        /// </summary>
        public void RequestAutoTask(Guid robotId, RcsTaskType taskType)
        {
            _pendingAutoTask = taskType;
            _pendingAutoTaskRobotId = robotId;
        }

        public Rcs(Map.Map map, IRcsMessageBus bus)
        {
            Map = map;
            _bus = bus;
            _serpentinePlanner = new SerpentinePathPlanner(map);
        }

        /// <summary>
        /// 每帧调用的核心更新函数：
        /// 1. 若在自动模式且有挂起的自动任务，则触发任务（如蛇形）；
        /// 2. 对每个 Robot 调用 Update(dt)，得到 RobotTickReport：
        ///    - 根据 report.CompletedCommandsThisTick 更新 TaskStatuses 中的进度；
        ///    - 记录 LastTickReports 供 UI 使用；
        ///    - 调用 ApplyRobotReportToWorldState 更新 WorldStates 中的 Pose；
        /// 3. 打包所有 WorldStates，调用 PublishWorldState 通过消息总线分发。
        /// </summary>
        public void Update(double dt)
        {
            // 1. 如果在自动模式中，且有挂起的自动任务，就触发一次（然后清掉 Pending）
            if (Mode == ControlMode.Auto && _pendingAutoTask != RcsTaskType.None)
            {
                if (_pendingAutoTaskRobotId != Guid.Empty)
                {
                    switch (_pendingAutoTask)
                    {
                        case RcsTaskType.Serpentine:
                            SerpentineMove(_pendingAutoTaskRobotId);
                            break;
                            // 以后可以在这里加其它自动任务
                    }
                }

                _pendingAutoTask = RcsTaskType.None;
                _pendingAutoTaskRobotId = Guid.Empty;
            }

            // 2. 推进所有机器人（命令已经由手动控制或自动任务下发到队列中了）
            foreach (var pair in Robots)
            {
                var robot = pair.Value;
                robot.Update(dt);                // 让底层机器人执行一小步
                var report = robot.GetTickReport();

                // 2.1 更新任务进度：根据本帧完成命令数累加
                if (TaskStatuses.TryGetValue(report.RobotId, out var status)
                    && status.IsRunning
                    && status.TaskType != RcsTaskType.None)
                {
                    status.CompletedCommands += report.CompletedCommandsThisTick;

                    // 防止 CompletedCommands 超过 TotalCommands
                    if (status.CompletedCommands > status.TotalCommands)
                        status.CompletedCommands = status.TotalCommands;

                    // 若任务完成，则更新状态
                    if (status.CompletedCommands >= status.TotalCommands && status.TotalCommands > 0)
                    {
                        status.IsRunning = false;

                        // 同步简化版任务记录
                        if (CurrentTasks.ContainsKey(report.RobotId))
                            CurrentTasks[report.RobotId] = RcsTaskType.None;

                        // 更新世界状态为 Idle
                        if (WorldStates.TryGetValue(report.RobotId, out var ws))
                            ws.State = RobotRunState.Idle;
                    }
                }

                // 2.2 记录最近一帧增量
                LastTickReports[report.RobotId] = report;

                // 2.3 把增量应用到世界状态（位置/朝向），同时做边界裁剪
                ApplyRobotReportToWorldState(report);
            }

            // 3. 每帧向外发布世界状态快照（UI 订阅后刷新界面）
            PublishWorldState();
        }

        /// <summary>
        /// 根据 RobotTickReport 更新 RobotWorldState：
        /// - 根据 DeltaAngle 累加角度
        /// - 根据 DeltaDistance 沿新角度前进，考虑地图边界和机器人半径
        /// - 若运动被裁剪（撞到边界），则调用 StopRobot 停止该机器人
        /// </summary>
        private void ApplyRobotReportToWorldState(RobotTickReport report)
        {
            if (!WorldStates.TryGetValue(report.RobotId, out var ws))
                return;

            var p = ws.Pose;

            double thetaNew = p.Theta + report.DeltaAngle;

            double cell = 0.55; // 每个网格对应的世界长度（米）
            double mapWidthMeters = Map.Cols * cell;
            double mapHeightMeters = Map.Rows * cell;

            // 若本帧没有线性位移（纯转向），只更新角度即可
            if (Math.Abs(report.DeltaDistance) < 1e-9)
            {
                ws.Pose = new WorldPosition(p.X, p.Y, thetaNew);
                return;
            }

            // 调用通用的裁剪函数，避免机器人走出地图边界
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

            // 如果发生了裁剪（想走的比能走的多），并且你想“一碰边就停”
            if (Math.Abs(clippedDist - report.DeltaDistance) > 1e-9)
            {
                StopRobot(report.RobotId); // 清空队列，速度清零
            }
        }

        /// <summary>
        /// 打包所有机器人世界状态为 DTO 列表，通过消息总线发布一条 WorldStateUpdated 消息。
        /// UI 订阅该消息后，可以拿到所有机器人的最新 Pose / State 等信息。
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

        /// <summary>
        /// 切换控制模式（手动 / 自动）：
        /// - Manual：清空所有自动命令队列、挂起任务，并将 Running 的机器人置为 Idle。
        /// - Auto：可以将 Idle 状态的机器人切回 Running（具体策略可根据业务调整）。
        /// </summary>
        public void SetControlMode(ControlMode mode)
        {
            // 如果模式没变化，直接返回
            if (Mode == mode)
                return;

            Mode = mode;

            if (mode == ControlMode.Manual)
            {
                // 1. 切回手动模式时，清空所有自动队列
                foreach (var r in Robots.Values)
                {
                    r.ClearCommands();
                }

                // 2. 清掉挂起的自动任务
                _pendingAutoTask = RcsTaskType.None;
                _pendingAutoTaskRobotId = Guid.Empty;

                // 3. 将 Running 状态的机器人置为 Idle，并清空当前任务记录
                foreach (var ws in WorldStates.Values)
                {
                    if (ws.State == RobotRunState.Running)
                        ws.State = RobotRunState.Idle;
                }
                foreach (var id in CurrentTasks.Keys.ToList())
                {
                    CurrentTasks[id] = RcsTaskType.None;
                }
            }
            else if (mode == ControlMode.Auto)
            {
                // 进入自动模式时，可以把 Idle 的机器人设为 Running（表示受自动调度）
                foreach (var ws in WorldStates.Values)
                {
                    if (ws.State == RobotRunState.Idle)
                        ws.State = RobotRunState.Running;
                }
            }
        }

        // ===== 手动控制（键盘 W/A/D） =====

        /// <summary>
        /// 手动控制指定机器人（由 UI 或键盘事件调用）。
        /// 仅在手动模式下有效。
        /// - Forward：向前走一段较长距离
        /// - TurnLeft / TurnRight：清空命令队列后旋转 90°
        /// </summary>
        // ===== 手动控制（枚举版，原有） =====
        public void ManualControl(Guid robotId, ManualCommand cmd)
        {
            if (Mode != ControlMode.Manual)
                return;

            if (!Robots.TryGetValue(robotId, out var robot))
                return;

            double moveSpeed = _defaultSpeed;        // m/s
            double rotateSpeed = Math.PI / 2;          // rad/s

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

        // ===== 手动控制（指令 + 参数版，新加，用于任意角度/距离） =====
        public void ManualControl(Guid robotId, ManualCommandWithParam cmd)
        {
            if (Mode != ControlMode.Manual)
                return;

            if (!Robots.TryGetValue(robotId, out var robot))
                return;

            double moveSpeed = _defaultSpeed;  // m/s
            double rotateSpeed = Math.PI / 2;    // rad/s

            robot.CurrentAcceleration = _defaultAcceleration;

            switch (cmd.Command)
            {
                case ManualCommand.Forward:
                    {
                        double distance = cmd.Value;  // 米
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
                        // 转向优先，打断当前动作
                        robot.ClearCommands();

                        double angle = Math.Abs(cmd.Value); // 弧度
                        if (angle <= 0)
                            return;

                        robot.EnqueueCommand(new RobotCommand
                        {
                            Type = RobotCommandType.Rotate,
                            TargetAngle = +angle,  // 左转为正
                            Speed = rotateSpeed
                        });
                        break;
                    }

                case ManualCommand.TurnRight:
                    {
                        robot.ClearCommands();

                        double angle = Math.Abs(cmd.Value); // 弧度
                        if (angle <= 0)
                            return;

                        robot.EnqueueCommand(new RobotCommand
                        {
                            Type = RobotCommandType.Rotate,
                            TargetAngle = -angle,  // 右转为负
                            Speed = rotateSpeed
                        });
                        break;
                    }
            }
        }


        /// <summary>
        /// 停止指定机器人：
        /// - 清空命令队列；
        /// - 如果有指向此机器人的挂起自动任务，也清掉；
        /// - 将 CurrentTasks 中的任务类型重置为 None。
        /// （RobotWorldState.State 是否置为 Idle 由调用方自行决定）
        /// </summary>
        public void StopRobot(Guid robotId)
        {
            if (!Robots.TryGetValue(robotId, out var robot))
                return;

            robot.ClearCommands();

            // 如果有挂起的自动任务且指向此机器人，也顺便清掉
            if (_pendingAutoTaskRobotId == robotId)
            {
                _pendingAutoTask = RcsTaskType.None;
                _pendingAutoTaskRobotId = Guid.Empty;
            }

            CurrentTasks[robotId] = RcsTaskType.None; // 记录业务状态
        }

        // ===== 蛇形移动 =====

        /// <summary>
        /// 为指定机器人规划并下发蛇形路径命令：
        /// 1. 根据当前世界位置计算所在网格 (curRow, curCol)；
        /// 2. 从该网格到右下角 (endRow, endCol) 生成蛇形路径；
        /// 3. 调用 SerpentinePathPlanner，把路径转为命令并入队；
        /// 4. 初始化/更新该机器人的任务状态（TaskStatuses、CurrentTasks、WorldStates）。
        /// </summary>
        public void SerpentineMove(Guid robotId)
        {
            if (!Robots.TryGetValue(robotId, out var robot) ||
                !WorldStates.TryGetValue(robotId, out var ws))
                return;

            // 清空当前命令队列，确保从“蛇形任务”重新开始
            robot.ClearCommands();

            // 每次开始新任务，都用当前 Rcs 的加速度更新 Robot 的加速度
            robot.CurrentAcceleration = _defaultAcceleration;

            double cell = 0.55;
            int rows = Map.Rows;
            int cols = Map.Cols;

            // 当前世界位置
            var pose = ws.Pose;
            double x = pose.X;
            double y = pose.Y;

            // 当前所在格子（下取整）
            int curCol = (int)(x / cell);
            int curRow = (int)(y / cell);

            // 限制在地图范围内
            curRow = Math.Max(0, Math.Min(rows - 1, curRow));
            curCol = Math.Max(0, Math.Min(cols - 1, curCol));

            // 终点：右下角网格
            int endRow = rows - 1;
            int endCol = cols - 1;

            double moveSpeed = Math.Min(DefaultSpeed, 3.0); // 蛇形限速
            double rotateSpeed = Math.PI / 2;

            // 蛇形规划：生成命令并通过 out 得到命令总数
            _serpentinePlanner.PlanSerpentineAndEnqueue(
                robot,
                pose,
                curRow, curCol,
                endRow, endCol,
                cell,
                moveSpeed,
                rotateSpeed,
                out int totalCommands);

            // 业务状态：标记该机器人正在运行蛇形任务
            ws.State = RobotRunState.Running;
            CurrentTasks[robotId] = RcsTaskType.Serpentine;

            // 初始化/更新任务进度状态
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
    }
}