using RCS.Core.PathPlaning;
using RCS.Core.Robot;
using RCS.Universal;
using System;
using System.Collections.Generic;
using System.Linq;
using MapModel = RCS.Core.Map.Map;

namespace RCS.Core.Rcs
{
    /// <summary>
    /// 路径规划算法选择
    /// </summary>
    public enum PathAlgorithm
    {
        AStar = 0,
        Dijkstra = 1
    }

    /// <summary>
    /// TrafficController：多机器人交通控制（调度+避碰）核心
    ///
    /// 这个类只做两件大事：
    /// 1) 为每个机器人维护“路径”和“进度索引”，必要时重新规划；
    /// 2) 在每个 Tick 中，基于锁(cell/edge)、优先级、对向会车等规则，
    ///    给“空闲且Auto模式”的机器人下发下一条命令（Rotate 或 MoveStraight）。
    ///
    /// 它不负责更新世界位姿：位姿更新由 Robot.Update(dt)+report 同步到 WorldState 完成。
    /// </summary>
    public sealed class TrafficController
    {
        // -------------------------
        // 同步与基础配置
        // -------------------------

        /// <summary>
        /// 线程同步锁：TrafficController 内部状态（路径、锁、等待计数等）都在该锁下读写
        /// </summary>
        private readonly object _sync = new();

        /// <summary>地图</summary>
        private readonly MapModel _map;

        /// <summary>栅格大小（米/格），用于 WorldToGrid / GridCenter / 到达阈值等</summary>
        private readonly double _cellSizeMeters;

        /// <summary>
        /// Lookahead：预占用窗口长度
        /// 意义：机器人不只锁下一格，而是尝试锁未来 N 步，从而减少死锁/对向冲突
        /// </summary>
        private readonly int _lookahead;

        private readonly Random _rng = new();

        private readonly IGridPathPlanner _aStarPlanner;
        private readonly IGridPathPlanner _dijkstraPlanner;

        // -------------------------
        // 每机器人状态：规划器、目标、路径、进度
        // -------------------------

        /// <summary>每个机器人使用哪个规划器（A* 或 Dijkstra）</summary>
        private readonly Dictionary<Guid, IGridPathPlanner> _plannerByRobot = new();

        /// <summary>每个机器人目标格</summary>
        private readonly Dictionary<Guid, GridPosition> _goalByRobot = new();

        /// <summary>每个机器人完整路径（格子列表）</summary>
        private readonly Dictionary<Guid, List<GridPosition>> _pathByRobot = new();

        /// <summary>每个机器人当前走到路径哪个索引</summary>
        private readonly Dictionary<Guid, int> _pathIndexByRobot = new();

        /// <summary>
        /// pendingMove：用于“先旋转再移动”的两段式发命令
        /// - Tick 发现需要转向：先发 Rotate，记录 pendingMove=目标点+下一索引
        /// - 下一个 Tick 机器人空闲后：发 MoveStraight 去 pendingMove.Target
        /// </summary>
        private readonly Dictionary<Guid, PendingMove> _pendingMoveByRobot = new();

        // -------------------------
        // 锁：cell锁 + edge锁
        // -------------------------

        /// <summary>
        /// cell锁：某个格子当前被哪个机器人占用/预占用
        /// 注意：这里一个 cell 只有一个 owner（不是“哪些机器人”）
        /// </summary>
        private readonly Dictionary<GridPosition, Guid> _cellLocks = new();

        /// <summary>
        /// edge锁：某条有向边(from->to)被哪个机器人锁住，用于避免对向会车穿模/相撞
        /// </summary>
        private readonly Dictionary<EdgeKey, Guid> _edgeLocks = new();

        // -------------------------
        // 等待/让行/重算相关计数
        // -------------------------

        /// <summary>
        /// 等待tick：无法预约时累加；等待久的机器人在排序中可得到一点优势（避免饿死）
        /// </summary>
        private readonly Dictionary<Guid, int> _waitTicks = new();

        /// <summary>
        /// yieldReplanTicks：让行动作完成后，延迟多少tick再执行“ResetForReplan”
        ///
        /// 背景：对向会车时，一方会先侧移到让行格子(yield cell)，
        /// 这时候它原路径通常不再成立，需要重新规划；
        /// 但不能在“刚下发让行动作的同一个tick”就立刻清掉状态，
        /// 因为 pendingMove/命令执行还没完成。
        /// 所以用 yieldReplanTicks 做一个很短的延迟（你这里设为1）。
        /// </summary>
        private readonly Dictionary<Guid, int> _yieldReplanTicks = new();

        // -------------------------
        // 自动随机目标 + 动态障碍（卡住机器人）
        // -------------------------

        /// <summary>自动随机目标模式的机器人集合</summary>
        private readonly HashSet<Guid> _autoRandomRobots = new();

        /// <summary>机器人上一tick所在格，用于判断是否一直没移动</summary>
        private readonly Dictionary<Guid, GridPosition> _lastGridByRobot = new();

        /// <summary>机器人连续静止tick数</summary>
        private readonly Dictionary<Guid, int> _stationaryTicks = new();

        /// <summary>
        /// 动态阻塞格快照：把“长时间静止”的机器人所在格当作临时障碍
        /// - 用于规划绕行
        /// - 用于让行时不把 yield cell 选到这些格子
        /// </summary>
        private readonly HashSet<GridPosition> _blockedCellsSnapshot = new();

        /// <summary>静止阈值：静止超过这个tick数就认为是动态障碍</summary>
        private const int StationaryThresholdTicks = 12;

        private IReadOnlyDictionary<Guid, Robot.Robot> _tickRobots;

        public TrafficController(
            MapModel map,
            double cellSizeMeters,
            IGridPathPlanner aStarPlanner,
            IGridPathPlanner dijkstraPlanner,
            int lookahead = 5)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _cellSizeMeters = cellSizeMeters;
            _lookahead = Math.Max(1, lookahead);

            _aStarPlanner = aStarPlanner;
            _dijkstraPlanner = dijkstraPlanner;
        }

        /// <summary>
        /// 调试可视化：返回每个机器人从“当前索引”开始的剩余路径
        /// </summary>
        public IReadOnlyDictionary<Guid, IReadOnlyList<GridPosition>> ActivePathsByRobot
        {
            get
            {
                lock (_sync)
                {
                    return _pathByRobot.ToDictionary(kv => kv.Key, kv =>
                    {
                        int idx = _pathIndexByRobot.TryGetValue(kv.Key, out var i) ? i : 0;
                        return (IReadOnlyList<GridPosition>)kv.Value.Skip(Math.Max(0, idx)).ToList();
                    });
                }
            }
        }

        /// <summary>
        /// 给机器人设置目标（TrafficController 自己负责规划路径）
        /// - 绑定规划器
        /// - 记录目标
        /// - 清掉旧路径/锁/等待
        /// </summary>
        public void SetRobotGoal(Guid robotId, GridPosition goal, PathAlgorithm algorithm)
        {
            lock (_sync)
            {
                var planner = algorithm == PathAlgorithm.Dijkstra ? _dijkstraPlanner : _aStarPlanner;
                if (planner == null)
                    throw new ArgumentNullException(nameof(planner));

                _plannerByRobot[robotId] = planner;
                _goalByRobot[robotId] = goal;

                // 手动设置目标 => 取消自动随机模式
                _autoRandomRobots.Remove(robotId);

                // 清掉旧状态，保证下一tick会重新规划+重新预约
                _pathByRobot.Remove(robotId);
                _pathIndexByRobot.Remove(robotId);
                _pendingMoveByRobot.Remove(robotId);
                _waitTicks[robotId] = 0;

                ReleaseAllLocks(robotId);
            }
        }

        /// <summary>
        /// 给一组机器人分配随机目标并启用自动随机模式
        /// </summary>
        public void AssignRandomGoalsToAll(IEnumerable<Guid> robotIds, IReadOnlyDictionary<Guid, RobotWorldState> worldStates, PathAlgorithm algorithm)
        {
            lock (_sync)
            {
                var forbidden = new HashSet<GridPosition>();

                // 禁止随机到机器人当前所在格
                foreach (var robotId in robotIds)
                {
                    if (worldStates.TryGetValue(robotId, out var ws))
                        forbidden.Add(WorldToGrid(ws.Pose));
                }

                foreach (var robotId in robotIds)
                {
                    var goal = PickRandomGoal(forbidden);
                    forbidden.Add(goal);

                    SetRobotGoal(robotId, goal, algorithm);
                    _autoRandomRobots.Add(robotId);
                }
            }
        }

        /// <summary>
        /// 移除机器人：清理内部所有状态并释放锁
        /// </summary>
        public void RemoveRobot(Guid robotId)
        {
            lock (_sync)
            {
                _plannerByRobot.Remove(robotId);
                _goalByRobot.Remove(robotId);
                _pathByRobot.Remove(robotId);
                _pathIndexByRobot.Remove(robotId);
                _pendingMoveByRobot.Remove(robotId);
                _waitTicks.Remove(robotId);
                _lastGridByRobot.Remove(robotId);       // ★
                _stationaryTicks.Remove(robotId);        // ★
                _autoRandomRobots.Remove(robotId);       // ★
                _yieldReplanTicks.Remove(robotId);        // ★

                ReleaseAllLocks(robotId);
            }
        }

        // ============================================================
        // Tick：核心调度循环（交通控制规则都在这里串起来）
        // ============================================================

        /// <summary>
        /// Tick：每帧/每周期由上层调用一次
        ///
        /// 输入：
        /// - worldStates：外部维护的机器人世界位姿（本类用它做 WorldToGrid、距离、朝向）
        /// - robots：机器人执行器（用于 TryAcceptCommand 下发 Rotate/MoveStraight）
        /// - moveSpeed/rotateSpeed：命令速度
        ///
        /// 输出：
        /// - 本函数不直接改变 worldStates.Pose（位姿由机器人执行结果报告更新）
        /// - 本函数会向部分机器人下发一条新命令（Rotate 或 MoveStraight）
        ///
        /// Tick 的决策顺序（非常重要）：
        /// 1) 更新动态障碍（卡住检测）
        /// 2) 选候选机器人并排序（优先级）
        /// 3) 逐个机器人处理：
        ///    a) 必须 Auto 且 Idle
        ///    b) 如果在 yieldReplan 延迟期：倒计时，到期则 ResetForReplan
        ///    c) 如果有 pendingMove：继续发 move 完成上一段动作
        ///    d) 确保有路径（必要时规划）
        ///    e) 检测下一格是否可走、是否对向会车（可能触发让行）
        ///    f) 到达末端处理（到达/随机下一个目标/异常重置）
        ///    g) 预约锁窗口（cell+edge，支持抢占）
        ///    h) 下发旋转或移动命令
        /// </summary>
        public void Tick(
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates,
            IReadOnlyDictionary<Guid, Robot.Robot> robots,
            double moveSpeed,
            double rotateSpeed)
        {
            lock (_sync)
            {
                // 1) 卡住检测：哪些机器人长期停着不动，把它们所在格子当成“动态障碍”
                UpdateStationary(worldStates, robots);
                RebuildBlockedCells();

                // 2) 候选机器人：必须存在 worldState 且已经设置 goal
                //    排序：离目标近优先；等得久的也会获得一些倾斜
                var candidates = robots.Keys
                    .Where(id => worldStates.ContainsKey(id) && _goalByRobot.ContainsKey(id))
                    .OrderBy(id => DistanceToGoal(id, worldStates[id].Pose))
                    .ThenByDescending(id => _waitTicks.TryGetValue(id, out var w) ? w : 0)
                    .ToList();

                // 用于锁抢占的“优先级字典”：距离越小优先级越高
                var priorityByRobot = candidates.ToDictionary(
                    id => id,
                    id => DistanceToGoal(id, worldStates[id].Pose));

                // 在 Tick 方法的 lock(_sync) 内部，候选机器人循环之前添加：
                var claimedCellsThisTick = new HashSet<GridPosition>();
                foreach (var kv in worldStates)
                    claimedCellsThisTick.Add(WorldToGrid(kv.Value.Pose));

                // 3) 逐个机器人决策（同一个 tick 中按优先级顺序处理）
                foreach (var robotId in candidates)
                {
                    if (!robots.TryGetValue(robotId, out var robot))
                        continue;

                    if (!worldStates.TryGetValue(robotId, out var ws))
                        continue;

                    // 只调度 Auto 模式的机器人
                    if (ws.Mode != ControlMode.Auto)
                        continue;

                    // Robot 是“流式单命令模型”：只有空闲时才能接收新命令
                    if (!robot.IsIdleForStreaming)
                        continue;

                    // -------------------------
                    // 3.1 yieldReplan 延迟处理
                    // -------------------------
                    // 让行(yield)后，延迟一帧再 ResetForReplan，避免与刚下发的让行命令冲突。
                    if (_yieldReplanTicks.TryGetValue(robotId, out var ticks))
                    {
                        if (ticks > 0)
                        {
                            _yieldReplanTicks[robotId] = ticks - 1;
                            continue; // 本 tick 不再给它下发其它命令
                        }

                        // 倒计时结束：清路径/锁/等待，让其下一tick重新规划並重新抢锁
                        _yieldReplanTicks.Remove(robotId);
                        ResetForReplan(robotId);
                        continue;
                    }

                    // 3.2 pendingMove 分支，在 TryIssueMove 之前增加：
                    if (_pendingMoveByRobot.TryGetValue(robotId, out var pending))
                    {
                        if (Distance(ws.Pose, pending.Target) <= 1e-4)
                        {
                            _pendingMoveByRobot.Remove(robotId);
                            _pathIndexByRobot[robotId] = pending.NextIndex;
                            continue;
                        }

                        // ★ 新增：占用检查
                        var pendingCell = WorldToGrid(pending.Target);
                        if (IsCellOccupiedByOtherRobot(pendingCell, robotId))
                        {
                            _waitTicks[robotId] = (_waitTicks.TryGetValue(robotId, out var pw) ? pw : 0) + 1;
                            if (_waitTicks[robotId] > 30)
                            {
                                ResetForReplan(robotId);
                            }
                            continue;
                        }

                        if (TryIssueMove(robot, ws.Pose, pending.Target, moveSpeed))
                        {
                            _pendingMoveByRobot.Remove(robotId);
                            _pathIndexByRobot[robotId] = pending.NextIndex;
                        }

                        continue;
                    }

                    // -------------------------
                    // 3.3 确保有路径（没有就规划，有就复用）
                    // -------------------------
                    EnsurePath(robotId, ws);

                    if (!_pathByRobot.TryGetValue(robotId, out var path) || path.Count < 2)
                        continue;

                    if (!_pathIndexByRobot.TryGetValue(robotId, out var idx))
                        idx = 0;

                    // 当前所在格
                    var currentCell = WorldToGrid(ws.Pose);

                    // -------------------------
                    // 3.4 提前检查“下一格是否有效/对向会车是否要让行”
                    // -------------------------
                    // 目的：
                    // - 如果下一格突然变成不可走（地图障碍变化），则直接 ResetForReplan
                    // - 如果检测到与别的机器人发生对向会车(head-on)，触发让行策略
                    if (TryGetNextCell(path, idx, out var nextCell))
                    {
                        // 下一格不可走：说明地图状态变化或路径过期，重算
                        if (!_map.IsWalkable(nextCell))
                        {
                            ResetForReplan(robotId);
                            continue;
                        }

                        // 对向会车处理：如果发生 head-on，则让一方侧移到旁边格子
                        // TryBeginYieldForHeadOn 返回 true 表示 robotId 自己已经进入让行流程（已经下发命令）
                        if (TryBeginYieldForHeadOn(robotId, currentCell, nextCell, idx, worldStates, robots, priorityByRobot, moveSpeed, rotateSpeed))
                            continue;
                    }

                    // -------------------------
                    // 3.5 到达路径末端的处理
                    // -------------------------
                    if (idx >= path.Count - 1)
                    {
                        // 自动随机模式：到达目标后换下一个随机目标
                        if (_autoRandomRobots.Contains(robotId) && IsNearGoal(robotId, ws.Pose))
                        {
                            AssignNextRandomGoal(robotId, ws);
                            continue;
                        }

                        // 路径到末端但实际没到目标附近：通常说明路径索引与实际位姿不同步 => 清状态重来
                        if (!IsNearGoal(robotId, ws.Pose))
                        {
                            ReleaseAllLocks(robotId);
                            _pathByRobot.Remove(robotId);
                            _pathIndexByRobot.Remove(robotId);
                            _pendingMoveByRobot.Remove(robotId);
                            _waitTicks[robotId] = 0;
                            continue;
                        }

                        // 正常到达：释放锁、清等待
                        TryLockCell(robotId, currentCell);
                        ReleaseLocksExceptCell(robotId, currentCell);
                        _waitTicks[robotId] = 0;
                        continue;
                    }

                    // -------------------------
                    // 3.6 预约锁窗口（核心避碰规则）
                    // -------------------------
                    // 如果预约失败：说明前方被占用且不可抢占，进入等待逻辑
                    if (!EnsureReservations(robotId, path, idx, ws, priorityByRobot))
                    {
                        _waitTicks[robotId] = (_waitTicks.TryGetValue(robotId, out var w) ? w : 0) + 1;

                        // 等太久：认为可能死锁/路径失效 => 清路径与锁，等待重新规划
                        if (_waitTicks[robotId] > 30)
                        {
                            ReleaseAllLocks(robotId);
                            _pathByRobot.Remove(robotId);
                            _pathIndexByRobot.Remove(robotId);
                            _pendingMoveByRobot.Remove(robotId);
                        }

                        continue;
                    }

                    // 预约成功：清等待计数
                    _waitTicks[robotId] = 0;

                    // -------------------------
                    // 3.7 下发命令：先旋转对齐，再移动到下一格中心
                    // -------------------------
                    var to = path[idx + 1];
                    var toCenter = GridCenter(to);

                    double dx = toCenter.X - ws.Pose.X;
                    double dy = toCenter.Y - ws.Pose.Y;

                    // 这里用 atan2(-dy, dx) 是为了适配你当前坐标系（y方向可能是屏幕向下）
                    double targetTheta = Math.Atan2(-dy, dx);
                    double deltaTheta = NormalizeAngle(targetTheta - ws.Pose.Theta);

                    // 需要转向：先Rotate，成功后记录 pendingMove（下一tick再Move）
                    if (Math.Abs(deltaTheta) > 1e-3)
                    {
                        // 在 3.7 发命令前增加检查：
                        if (claimedCellsThisTick.Contains(to) && !currentCell.Equals(to))
                        {
                            _waitTicks[robotId] = (_waitTicks.TryGetValue(robotId, out var w2) ? w2 : 0) + 1;
                            continue;
                        }

                        // 在 TryIssueRotate 成功后：
                        if (TryIssueRotate(robot, deltaTheta, rotateSpeed))
                        {
                            _pendingMoveByRobot[robotId] = new PendingMove(toCenter, idx + 1);
                            claimedCellsThisTick.Add(to); // ★
                        }

                        continue;
                    }

                    // 已对齐但已经在目标点附近：只更新索引，不发命令
                    double dist = Distance(ws.Pose, toCenter);
                    if (dist <= 1e-4)
                    {
                        _pathIndexByRobot[robotId] = idx + 1;
                        continue;
                    }

                    // 下一格如果是“动态阻塞格”（有人卡住），则清路径重算
                    if (IsStationaryBlockedCell(nextCell, robotId))
                    {
                        ReleaseAllLocks(robotId);
                        _pathByRobot.Remove(robotId);
                        _pathIndexByRobot.Remove(robotId);
                        _pendingMoveByRobot.Remove(robotId);
                        _waitTicks[robotId] = 0;
                        continue;
                    }

                    // 发 MoveStraight 到下一格中心，成功则更新索引
                    if (TryIssueMove(robot, ws.Pose, toCenter, moveSpeed))
                        _pathIndexByRobot[robotId] = idx + 1;
                }
            }
        }
        private void ReleaseLocksExceptCell(Guid robotId, GridPosition keepCell)
        {
            foreach (var cell in _cellLocks.Where(x => x.Value == robotId && !x.Key.Equals(keepCell)).Select(x => x.Key).ToList())
                _cellLocks.Remove(cell);

            foreach (var edge in _edgeLocks.Where(x => x.Value == robotId).Select(x => x.Key).ToList())
                _edgeLocks.Remove(edge);
        }

        // ============================================================
        // 动态障碍：卡住检测
        // ============================================================

        /// <summary>
        /// UpdateStationary：
        /// - 如果机器人连续多tick都在同一个格子，并且它是 idle（说明没有在执行动作），
        ///   则 stationaryTicks++；
        /// - 否则清零。
        /// </summary>
        private void UpdateStationary(
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates,
            IReadOnlyDictionary<Guid, Robot.Robot> robots)
        {
            foreach (var kv in worldStates)
            {
                var robotId = kv.Key;
                var cell = WorldToGrid(kv.Value.Pose);

                bool same = _lastGridByRobot.TryGetValue(robotId, out var last) && last.Equals(cell);
                _lastGridByRobot[robotId] = cell;

                bool idle = robots.TryGetValue(robotId, out var robot) && robot.IsIdleForStreaming;

                if (same && idle)
                    _stationaryTicks[robotId] = (_stationaryTicks.TryGetValue(robotId, out var t) ? t : 0) + 1;
                else
                    _stationaryTicks[robotId] = 0;
            }
        }

        /// <summary>
        /// RebuildBlockedCells：
        /// 把 stationaryTicks >= 阈值 的机器人所在格加入 blocked snapshot。
        /// </summary>
        private void RebuildBlockedCells()
        {
            _blockedCellsSnapshot.Clear();

            foreach (var kv in _stationaryTicks)
            {
                if (kv.Value < StationaryThresholdTicks)
                    continue;

                if (_lastGridByRobot.TryGetValue(kv.Key, out var cell))
                    _blockedCellsSnapshot.Add(cell);
            }
        }

        // ============================================================
        // 动态障碍参与规划：通过临时修改 map 的 IsObstacle 实现
        // ============================================================

        private IReadOnlyList<GridPosition> FindPathWithDynamicBlocks(
            Guid robotId,
            IGridPathPlanner planner,
            GridPosition start,
            GridPosition goal)
        {
            var blocked = GetDynamicBlockedCells(robotId, start, goal);
            if (blocked.Count == 0)
                return planner.FindPath(start, goal);

            // changed：记录我们临时改成 obstacle 的格子，finally 恢复
            var changed = new List<GridPosition>();

            foreach (var cell in blocked)
            {
                var mapCell = _map.GetCell(cell);
                if (!mapCell.IsObstacle)
                {
                    mapCell.IsObstacle = true;
                    changed.Add(cell);
                }
            }

            try
            {
                return planner.FindPath(start, goal);
            }
            finally
            {
                foreach (var cell in changed)
                    _map.GetCell(cell).IsObstacle = false;
            }
        }

        private HashSet<GridPosition> GetDynamicBlockedCells(Guid robotId, GridPosition start, GridPosition goal)
        {
            var blocked = new HashSet<GridPosition>(_blockedCellsSnapshot);

            // start 必须可走（自己脚下不能算障碍）
            blocked.Remove(start);

            // 非自动随机机器人：目标必须允许到达（否则目标被卡住机器人占据会永远到不了）
            if (!_autoRandomRobots.Contains(robotId))
                blocked.Remove(goal);

            return blocked;
        }

        // ============================================================
        // 下发命令：Rotate / Move
        // ============================================================

        private bool TryIssueRotate(Robot.Robot robot, double deltaTheta, double rotateSpeed)
        {
            // TryAcceptCommand：只有 robot 空闲才能接收（你的 Robot 是单命令执行器）
            return robot.TryAcceptCommand(new RobotCommand
            {
                Type = RobotCommandType.Rotate,
                TargetAngle = deltaTheta,
                Speed = rotateSpeed
            });
        }

        private bool TryIssueMove(Robot.Robot robot, WorldPosition currentPose, WorldPosition target, double moveSpeed)
        {
            double dx = target.X - currentPose.X;
            double dy = target.Y - currentPose.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);

            // 距离太小就不发命令，避免抖动
            if (dist <= 1e-4)
                return false;

            return robot.TryAcceptCommand(new RobotCommand
            {
                Type = RobotCommandType.MoveStraight,
                TargetDistance = dist,
                Speed = moveSpeed,
                UseAcceleration = true
            });
        }

        // ============================================================
        // 路径生成/缓存
        // ============================================================

        /// <summary>
        /// EnsurePath：如果当前 robot 没有缓存路径，则进行规划并缓存
        /// 注意：路径一旦存在，就不会重复规划；除非你调用 ResetForReplan/PreemptRobot 等把路径删掉。
        /// </summary>
        private void EnsurePath(Guid robotId, RobotWorldState ws)
        {
            if (_pathByRobot.ContainsKey(robotId))
                return;

            if (!_goalByRobot.TryGetValue(robotId, out var goal))
                return;

            if (!_plannerByRobot.TryGetValue(robotId, out var planner))
                return;

            var start = WorldToGrid(ws.Pose);

            var raw = FindPathWithDynamicBlocks(robotId, planner, start, goal);
            if (raw == null || raw.Count == 0)
            {
                // 自动随机模式：规划不到路就换目标
                if (_autoRandomRobots.Contains(robotId))
                    AssignNextRandomGoal(robotId, ws);

                return;
            }

            var path = raw.ToList();

            // 如果规划器返回 [start] 单点，为了 Tick 中 idx+1 安全，补重复点
            if (path.Count == 1)
                path.Add(path[0]);

            _pathByRobot[robotId] = path;
            _pathIndexByRobot[robotId] = 0;
        }

        // ============================================================
        // 预约窗口（cell+edge）与抢占
        // ============================================================

        /// <summary>
        /// EnsureReservations：尝试锁住当前位置以及未来 lookahead 的一段窗口
        ///
        /// 规则：
        /// 1) 必须锁住当前位置（防止别人抢你脚下）
        /// 2) 往前依次尝试锁 v（cell）与 u->v（edge）
        /// 3) 某一步失败就停止扩展
        /// 4) 只保留成功预约到的那一段窗口锁，窗口外的旧锁会释放
        ///
        /// 返回 false：意味着至少“下一步都无法预约”，此时机器人应等待或重算。
        /// </summary>
        private bool EnsureReservations(Guid robotId, List<GridPosition> path, int idx, RobotWorldState ws, IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            var currentCell = WorldToGrid(ws.Pose);

            var reservedCells = new HashSet<GridPosition> { currentCell };
            var reservedEdges = new HashSet<EdgeKey>();

            // 先锁当前格：可以发生抢占（更高优先级可抢别人）
            if (!TryLockCellWithPriority(robotId, currentCell, priorityByRobot))
                return false;

            int max = Math.Min(path.Count - 1, idx + _lookahead);
            int lastReservedIndex = idx;

            // 逐步扩展未来窗口
            for (int i = idx; i < max; i++)
            {
                var u = path[i];
                var v = path[i + 1];

                // 先锁下一格 v
                if (!TryLockCellWithPriority(robotId, v, priorityByRobot))
                    break;

                // 再锁边 u->v（防对向会车）
                if (!TryLockEdgeWithPriority(robotId, u, v, priorityByRobot))
                {
                    // 边锁失败：回滚刚锁的 v
                    RemoveCellIfOwned(robotId, v);
                    break;
                }

                reservedCells.Add(v);
                reservedEdges.Add(new EdgeKey(u, v));
                lastReservedIndex = i + 1;
            }

            // 释放窗口之外的旧锁，避免锁无限增长
            ReleaseLocksOutsideWindow(robotId, reservedCells, reservedEdges);

            // 如果 lastReservedIndex == idx，说明一步都没预约到（无法前进）
            if (lastReservedIndex == idx)
            {
                // 清锁后至少锁住当前格，避免当前位置丢失
                ReleaseAllLocks(robotId);
                TryLockCell(robotId, currentCell);
                return false;
            }

            return true;
        }

        private void RemoveCellIfOwned(Guid robotId, GridPosition cell)
        {
            if (_cellLocks.TryGetValue(cell, out var owner) && owner == robotId)
                _cellLocks.Remove(cell);
        }

        /// <summary>
        /// TryLockCellWithPriority：带抢占的 cell 锁
        ///
        /// 新增规则（你这版代码特有）：
        /// - 如果 cell 正被“其他机器人实际占着”（通过 _lastGridByRobot 判断），则直接拒绝锁
        ///   这是为了避免出现“抢占了别人脚下的格子”这种不合理情况。
        /// </summary>
        private bool TryLockCellWithPriority(Guid robotId, GridPosition cell, IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            // 规则：如果该格子当前就是别人“实际占着”，不能抢（安全规则）
            if (IsCellOccupiedByOtherRobot(cell, robotId))
                return false;

            if (_cellLocks.TryGetValue(cell, out var owner))
            {
                if (owner == robotId)
                    return true;

                // 距离目标更近 => 更高优先级 => 可以抢占
                if (HasHigherPriority(robotId, owner, priorityByRobot))
                {
                    PreemptRobot(owner);       // 被抢占者：清锁、清路径、等待+1
                    _cellLocks[cell] = robotId;
                    return true;
                }

                return false;
            }

            _cellLocks[cell] = robotId;
            return true;
        }

        /// <summary>
        /// TryLockEdgeWithPriority：带抢占的边锁
        ///
        /// 关键规则：
        /// - 若检测到对向边(backward)已被别人锁住，说明会发生对向会车：
        ///   - 如果我优先级更高 => 抢占对方（对方清锁清路径）
        ///   - 否则我失败（不能锁这条边）
        /// </summary>
        private bool TryLockEdgeWithPriority(Guid robotId, GridPosition from, GridPosition to, IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            var forward = new EdgeKey(from, to);
            var backward = new EdgeKey(to, from);

            // 对向边冲突检查
            if (_edgeLocks.TryGetValue(backward, out var other) && other != robotId)
            {
                if (HasHigherPriority(robotId, other, priorityByRobot))
                {
                    // 抢占对方，让对方重规划
                    PreemptRobot(other);
                }
                else
                {
                    // 对方更优先，我不能走这条边
                    return false;
                }
            }

            // 正向边锁
            if (_edgeLocks.TryGetValue(forward, out var owner))
            {
                if (owner == robotId)
                    return true;

                if (HasHigherPriority(robotId, owner, priorityByRobot))
                {
                    PreemptRobot(owner);
                    _edgeLocks[forward] = robotId;
                    return true;
                }

                return false;
            }

            _edgeLocks[forward] = robotId;
            return true;
        }

        /// <summary>
        /// 优先级比较：priorityByRobot 存的是 DistanceToGoal，越小优先级越高
        /// </summary>
        private static bool HasHigherPriority(Guid currentId, Guid otherId, IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            if (!priorityByRobot.TryGetValue(currentId, out var current))
                return false;

            if (!priorityByRobot.TryGetValue(otherId, out var other))
                return false;

            return current < other;
        }

        /// <summary>
        /// PreemptRobot：抢占某机器人（强制它让路并重算）
        ///
        /// 做的事情：
        /// - 释放它所有锁（cell/edge）
        /// - 清空它的路径与 pending（使其下一轮必须重新规划）
        /// - 增加 waitTicks（给被抢占者一些“补偿”，避免一直被欺负）
        /// </summary>


        // Tick 入口处保存：
        // _tickRobots = robots;  // try 块内
        // _tickRobots = null;    // finally 块

        private void PreemptRobot(Guid robotId)
        {
            ReleaseAllLocks(robotId);
            _pathByRobot.Remove(robotId);
            _pathIndexByRobot.Remove(robotId);
            _pendingMoveByRobot.Remove(robotId);

            // ★ 强制停止 Robot 命令，防止惯性滑行
            if (_tickRobots != null && _tickRobots.TryGetValue(robotId, out var robot))
            {
                robot.ClearCommands();
                robot.CurrentSpeed = 0;
            }

            _waitTicks[robotId] = (_waitTicks.TryGetValue(robotId, out var w) ? w : 0) + 1;
        }

        private void ReleaseLocksOutsideWindow(Guid robotId, HashSet<GridPosition> desiredCells, HashSet<EdgeKey> desiredEdges)
        {
            foreach (var cell in _cellLocks.Where(x => x.Value == robotId && !desiredCells.Contains(x.Key)).Select(x => x.Key).ToList())
                _cellLocks.Remove(cell);

            foreach (var edge in _edgeLocks.Where(x => x.Value == robotId && !desiredEdges.Contains(x.Key)).Select(x => x.Key).ToList())
                _edgeLocks.Remove(edge);
        }

        private void ReleaseAllLocks(Guid robotId)
        {
            foreach (var cell in _cellLocks.Where(x => x.Value == robotId).Select(x => x.Key).ToList())
                _cellLocks.Remove(cell);

            foreach (var edge in _edgeLocks.Where(x => x.Value == robotId).Select(x => x.Key).ToList())
                _edgeLocks.Remove(edge);
        }

        // ============================================================
        // 基础锁（无抢占）：主要用于让行时“锁住当前位置+yield cell”
        // ============================================================

        private bool TryLockCell(Guid robotId, GridPosition cell)
        {
            if (_cellLocks.TryGetValue(cell, out var owner))
                return owner == robotId;

            _cellLocks[cell] = robotId;
            return true;
        }

        private bool TryLockEdge(Guid robotId, GridPosition from, GridPosition to)
        {
            var forward = new EdgeKey(from, to);
            var backward = new EdgeKey(to, from);

            if (_edgeLocks.TryGetValue(backward, out var other) && other != robotId)
                return false;

            if (_edgeLocks.TryGetValue(forward, out var owner))
                return owner == robotId;

            _edgeLocks[forward] = robotId;
            return true;
        }

        // ============================================================
        // 坐标转换与工具
        // ============================================================

        private GridPosition WorldToGrid(WorldPosition pose)
        {
            int row = (int)(pose.Y / _cellSizeMeters);
            int col = (int)(pose.X / _cellSizeMeters);

            row = Math.Max(0, Math.Min(_map.Rows - 1, row));
            col = Math.Max(0, Math.Min(_map.Cols - 1, col));

            return new GridPosition(row, col);
        }

        private WorldPosition GridCenter(GridPosition cell)
        {
            double x = (cell.Col + 0.5) * _cellSizeMeters;
            double y = (cell.Row + 0.5) * _cellSizeMeters;
            return new WorldPosition(x, y, 0.0);
        }

        private double DistanceToGoal(Guid robotId, WorldPosition pose)
        {
            if (!_goalByRobot.TryGetValue(robotId, out var goal))
                return double.MaxValue;

            var goalCenter = GridCenter(goal);

            double dx = goalCenter.X - pose.X;
            double dy = goalCenter.Y - pose.Y;

            return Math.Sqrt(dx * dx + dy * dy);
        }

        private GridPosition PickRandomGoal(HashSet<GridPosition> forbidden)
        {
            int maxTries = _map.Rows * _map.Cols * 2;

            for (int i = 0; i < maxTries; i++)
            {
                int r = _rng.Next(0, _map.Rows);
                int c = _rng.Next(0, _map.Cols);
                var pos = new GridPosition(r, c);

                if (forbidden.Contains(pos))
                    continue;

                if (_map.IsWalkable(pos))
                    return pos;
            }

            return new GridPosition(0, 0);
        }

        private static double NormalizeAngle(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle <= -Math.PI) angle += 2 * Math.PI;
            return angle;
        }

        private static double Distance(WorldPosition a, WorldPosition b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private bool IsNearGoal(Guid robotId, WorldPosition pose)
        {
            if (!_goalByRobot.TryGetValue(robotId, out var goal))
                return true;

            var goalCenter = GridCenter(goal);
            return Distance(pose, goalCenter) <= _cellSizeMeters * 0.15;
        }

        private void AssignNextRandomGoal(Guid robotId, RobotWorldState ws)
        {
            var forbidden = new HashSet<GridPosition>(_goalByRobot.Values)
            {
                WorldToGrid(ws.Pose)
            };

            var algorithm = GetAlgorithmForRobot(robotId);
            var goal = PickRandomGoal(forbidden);

            SetRobotGoal(robotId, goal, algorithm);
            _autoRandomRobots.Add(robotId);
        }

        private PathAlgorithm GetAlgorithmForRobot(Guid robotId)
        {
            if (_plannerByRobot.TryGetValue(robotId, out var planner) && planner == _dijkstraPlanner)
                return PathAlgorithm.Dijkstra;

            return PathAlgorithm.AStar;
        }

        private bool IsStationaryBlockedCell(GridPosition cell, Guid robotId)
        {
            if (!_blockedCellsSnapshot.Contains(cell))
                return false;

            // 如果该格子锁属于自己，不算阻塞（可能是自己卡住那一格）
            if (_cellLocks.TryGetValue(cell, out var owner) && owner == robotId)
                return false;

            return true;
        }

        // ============================================================
        // 结构：边Key、pendingMove
        // ============================================================

        private readonly struct PendingMove
        {
            public PendingMove(WorldPosition target, int nextIndex)
            {
                Target = target;
                NextIndex = nextIndex;
            }

            public WorldPosition Target { get; }
            public int NextIndex { get; }
        }

        private readonly struct EdgeKey : IEquatable<EdgeKey>
        {
            public EdgeKey(GridPosition from, GridPosition to)
            {
                From = from;
                To = to;
            }

            public GridPosition From { get; }
            public GridPosition To { get; }

            public bool Equals(EdgeKey other) => From.Equals(other.From) && To.Equals(other.To);
            public override bool Equals(object obj) => obj is EdgeKey other && Equals(other);
            public override int GetHashCode() => (From.GetHashCode() * 397) ^ To.GetHashCode();
        }

        // ============================================================
        // 外部直接设置路径：用于蛇形等“直接给路径，不走规划器”
        // ============================================================

        public void SetRobotPath(Guid robotId, IReadOnlyList<GridPosition> path)
        {
            if (path == null || path.Count == 0)
                return;

            lock (_sync)
            {
                // 给一个默认 planner（仅用于 GetAlgorithmForRobot / 其它逻辑一致性）
                _plannerByRobot[robotId] = _aStarPlanner ?? _dijkstraPlanner;

                // 目标设置为路径最后一个格
                _goalByRobot[robotId] = path[path.Count - 1];

                _autoRandomRobots.Remove(robotId);

                // 直接使用外部路径，索引从0开始
                _pathByRobot[robotId] = path.ToList();
                _pathIndexByRobot[robotId] = 0;

                _pendingMoveByRobot.Remove(robotId);
                _waitTicks[robotId] = 0;

                // 释放旧锁，让它按新路径重新预约
                ReleaseAllLocks(robotId);
            }
        }

        // ============================================================
        // Reset / 占位判断 / 下一格工具
        // ============================================================

        /// <summary>
        /// ResetForReplan：清空与“继续沿旧路径走”相关的状态，强制下次重新规划/重新预约
        /// </summary>
        private void ResetForReplan(Guid robotId)
        {
            ReleaseAllLocks(robotId);
            _pathByRobot.Remove(robotId);
            _pathIndexByRobot.Remove(robotId);
            _pendingMoveByRobot.Remove(robotId);
            _waitTicks[robotId] = 0;
        }

        /// <summary>
        /// IsCellOccupiedByOtherRobot：
        /// 用 _lastGridByRobot（上一tick记录）判断某格是否被其它机器人“实际占据”
        /// 注意：这里不是看锁，而是看真实位置格。
        /// 用途：避免 TryLockCellWithPriority 抢占别人脚下。
        /// </summary>
        private bool IsCellOccupiedByOtherRobot(GridPosition cell, Guid robotId)
        {
            foreach (var kv in _lastGridByRobot)
            {
                if (kv.Key == robotId)
                    continue;

                if (kv.Value.Equals(cell))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// TryGetNextCell：从路径中取 idx 的下一格（idx+1）
        /// </summary>
        private static bool TryGetNextCell(List<GridPosition> path, int idx, out GridPosition nextCell)
        {
            nextCell = default;

            if (path == null || idx < 0 || idx >= path.Count - 1)
                return false;

            nextCell = path[idx + 1];
            return true;
        }

        // ============================================================
        // 对向会车(head-on)让行逻辑（你这版新增的“交通规则”核心）
        // ============================================================

        /// <summary>
        /// TryBeginYieldForHeadOn：检测并处理“对向会车”
        ///
        /// head-on 定义：
        /// - 我当前格=currentCell，我下一格=nextCell
        /// - 对方当前格=nextCell，对方下一格=currentCell
        /// 即两人要在同一条边上“对穿”
        ///
        /// 处理策略：
        /// - 比较优先级（距离目标更近者优先）
        /// - 低优先级者执行让行：TryBeginYieldMove（侧移到旁边空格）
        ///
        /// 返回值语义（很重要）：
        /// - 返回 true：表示 robotId 已经开始让行并下发了让行命令，本 tick 不应继续后续预约/移动
        /// - 返回 false：表示 robotId 没有进入让行流程（要么让对方让了，要么没检测到 head-on）
        /// </summary>
        private bool TryBeginYieldForHeadOn(
            Guid robotId,
            GridPosition currentCell,
            GridPosition nextCell,
            int idx,
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates,
            IReadOnlyDictionary<Guid, Robot.Robot> robots,
            IReadOnlyDictionary<Guid, double> priorityByRobot,
            double moveSpeed,
            double rotateSpeed)
        {
            // 遍历所有有优先级记录的机器人（即 candidates）
            foreach (var otherId in priorityByRobot.Keys)
            {
                if (otherId == robotId)
                    continue;

                if (!worldStates.TryGetValue(otherId, out var otherWs))
                    continue;

                // 对方必须有路径才能判断它要去哪
                if (!_pathByRobot.TryGetValue(otherId, out var otherPath))
                    continue;

                if (!_pathIndexByRobot.TryGetValue(otherId, out var otherIdx))
                    otherIdx = 0;

                if (!TryGetNextCell(otherPath, otherIdx, out var otherNext))
                    continue;

                var otherCurrent = WorldToGrid(otherWs.Pose);

                // head-on：我想去的格=对方当前格 且 对方想去的格=我当前格
                bool headOn = otherCurrent.Equals(nextCell) && otherNext.Equals(currentCell);
                if (!headOn)
                    continue;

                // 如果对方优先级更高：我让行（返回 true 表示我已让行）
                if (HasHigherPriority(otherId, robotId, priorityByRobot))
                {
                    return TryBeginYieldMove(robotId, currentCell, nextCell, idx, worldStates, robots, moveSpeed, rotateSpeed);
                }

                // 否则：我更优先，让对方去让行（我自己继续走，返回 false）
                TryBeginYieldMove(otherId, otherCurrent, otherNext, otherIdx, worldStates, robots, moveSpeed, rotateSpeed);
                return false;
            }

            // 没检测到 head-on
            return false;
        }

        /// <summary>
        /// TryBeginYieldMove：对某个机器人执行“让行侧移”
        ///
        /// 让行策略（非常具体）：
        /// 1) 在当前格旁边找一个可走且空闲的 yieldCell（垂直于行进方向）
        /// 2) 释放该机器人旧锁
        /// 3) 锁住 currentCell + yieldCell（避免让行时被别人抢位置）
        /// 4) 下发 Rotate（必要时）或 MoveStraight 去 yieldCell 的中心点
        /// 5) 设置 _yieldReplanTicks=1，下一tick触发 ResetForReplan（清路径重规划）
        ///
        /// 为什么要重规划？
        /// - 让行后机器人位置偏离原路径，继续沿旧 path 走可能不合理/不可达
        /// </summary>
        private bool TryBeginYieldMove(
            Guid robotId,
            GridPosition currentCell,
            GridPosition nextCell,
            int idx,
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates,
            IReadOnlyDictionary<Guid, Robot.Robot> robots,
            double moveSpeed,
            double rotateSpeed)
        {
            if (!robots.TryGetValue(robotId, out var robot))
                return false;

            if (!worldStates.TryGetValue(robotId, out var ws))
                return false;

            // 在旁边找一个让行格子（必须满足一堆条件：可走、没被占、没被锁等）
            if (!TryFindYieldCell(robotId, currentCell, nextCell, out var yieldCell))
                return false;

            // 让行开始：释放旧锁（旧预约窗口不再适用）
            ReleaseAllLocks(robotId);

            // 让行过程中强制锁住“当前位置+让行目标格”
            // 这样可以避免：我侧移时别人占了我让行的格子
            if (!TryLockCell(robotId, currentCell) || !TryLockCell(robotId, yieldCell))
                return false;

            // 让行目标点是 yieldCell 的中心（世界坐标）
            var target = GridCenter(yieldCell);

            // 计算转向角度
            double dx = target.X - ws.Pose.X;
            double dy = target.Y - ws.Pose.Y;
            double targetTheta = Math.Atan2(-dy, dx);
            double deltaTheta = NormalizeAngle(targetTheta - ws.Pose.Theta);

            // 先转再走：与主流程保持一致
            if (Math.Abs(deltaTheta) > 1e-3)
            {
                if (!TryIssueRotate(robot, deltaTheta, rotateSpeed))
                    return false;

                // 注意：NextIndex 这里传 idx（不是 idx+1），因为让行不是沿原路径前进一步
                // 之后会触发 ResetForReplan 清路径，所以 NextIndex 实际上只是为了 pendingMove 状态机完整
                _pendingMoveByRobot[robotId] = new PendingMove(target, idx);
            }
            else
            {
                if (!TryIssueMove(robot, ws.Pose, target, moveSpeed))
                    return false;
            }

            // 让行完成后，延迟1tick再 ResetForReplan（下一tick进入 yieldReplanTicks 分支）
            _yieldReplanTicks[robotId] = 1;
            return true;
        }

        /// <summary>
        /// TryFindYieldCell：寻找“让行格子”
        ///
        /// 规则：在“行进方向的垂直方向”找旁边两个候选格
        /// - 如果正在上下走（dr!=0），就尝试左右两个格
        /// - 如果正在左右走（dc!=0），就尝试上下两个格
        ///
        /// 候选格必须满足：
        /// - 地图可走
        /// - 不在动态阻塞格中（避免让去“卡住点”）
        /// - 没有被其他机器人实际占据（用 lastGrid 判断）
        /// - 没有被其他机器人锁住（cellLocks）
        /// </summary>
        private bool TryFindYieldCell(Guid robotId, GridPosition currentCell, GridPosition nextCell, out GridPosition yieldCell)
        {
            yieldCell = default;

            int dr = nextCell.Row - currentCell.Row;
            int dc = nextCell.Col - currentCell.Col;

            var candidates = new List<GridPosition>();

            // 如果沿行方向走（dr!=0），则让行格往左右找
            if (dr != 0)
            {
                candidates.Add(new GridPosition(currentCell.Row, currentCell.Col - 1));
                candidates.Add(new GridPosition(currentCell.Row, currentCell.Col + 1));
            }
            // 如果沿列方向走（dc!=0），则让行格往上下找
            else if (dc != 0)
            {
                candidates.Add(new GridPosition(currentCell.Row - 1, currentCell.Col));
                candidates.Add(new GridPosition(currentCell.Row + 1, currentCell.Col));
            }

            foreach (var cell in candidates)
            {
                // 必须可走（不越界且不是静态障碍）
                if (!_map.IsWalkable(cell))
                    continue;

                // 避开动态阻塞格
                if (_blockedCellsSnapshot.Contains(cell))
                    continue;

                // 避开其他机器人实际所在格（安全）
                if (IsCellOccupiedByOtherRobot(cell, robotId))
                    continue;

                // 避开被别人锁住的格
                if (_cellLocks.TryGetValue(cell, out var owner) && owner != robotId)
                    continue;

                yieldCell = cell;
                return true;
            }

            return false;
        }
    }
}