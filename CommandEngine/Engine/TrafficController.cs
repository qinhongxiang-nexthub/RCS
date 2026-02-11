using RCS.Core.Map;
using RCS.Core.PathPlaning;
using RCS.Core.Robot;
using RCS.Universal;
using System;
using System.Collections.Generic;
using System.Linq;

namespace RCS.Core.Rcs
{
    /// <summary>
    /// TrafficController：多机器人交通控制（调度+避碰）核心
    /// 
    /// 整体工作流程：
    /// 1. 外部通过 SetRobotGoal / AssignRandomGoalsToAll 为机器人设定目标格子
    /// 2. 每帧调用 Tick()，内部执行：
    ///    a. 更新"静止障碍"检测（长时间不动的机器人视为障碍）
    ///    b. 同步路径索引到机器人实际位置
    ///    c. 按"离目标近、等待久"的优先级排序所有候选机器人
    ///    d. 第一遍：为所有有路径的机器人刷新"锁窗口"（提前预约前方格子/边）
    ///    e. 第二遍：为空闲(idle)的机器人下发移动/旋转命令
    /// 3. 通过"格子锁 + 边锁"实现避碰，高优先级可抢占低优先级的锁
    /// 4. 对向会车时，低优先级机器人侧移让行
    /// </summary>
    public sealed class TrafficController
    {
        // ==================== 基础配置 ====================
        private readonly object _sync = new();               // 全局同步锁，所有公共方法都加锁
        private readonly IMap _map;                            // 地图模型（包含网格、障碍信息）
        private readonly double _cellSizeMeters;              // 每个格子的物理尺寸（米）
        private readonly int _lookahead;                      // 锁窗口前瞻步数：提前预约几格
        private readonly Random _rng = new();                 // 随机数生成器（用于随机目标分配）
        private readonly IGridPathPlanner _aStarPlanner;      // A* 路径规划器
        private readonly IGridPathPlanner _dijkstraPlanner;   // Dijkstra 路径规划器

        // ==================== 每个机器人的状态 ====================
        private readonly Dictionary<Guid, IGridPathPlanner> _plannerByRobot = new();      // 每个机器人使用的规划器
        private readonly Dictionary<Guid, GridPosition> _goalByRobot = new();             // 每个机器人的目标格子
        private readonly Dictionary<Guid, List<GridPosition>> _pathByRobot = new();       // 每个机器人的当前路径（格子序列）
        private readonly Dictionary<Guid, int> _pathIndexByRobot = new();                 // 每个机器人在路径上走到了第几步
        private readonly Dictionary<Guid, PendingMove> _pendingMoveByRobot = new();       // 每个机器人正在执行的挂起移动（等待完成）

        // ==================== 锁机制（避碰核心） ====================
        // 格子锁：某个格子被哪个机器人预约占用
        private readonly Dictionary<GridPosition, Guid> _cellLocks = new();
        // 边锁：某条 A→B 的边被哪个机器人预约（防止两车交叉穿越同一条边）
        private readonly Dictionary<EdgeKey, Guid> _edgeLocks = new();

        // ==================== 等待 & 让行 ====================
        private readonly Dictionary<Guid, int> _waitTicks = new();            // 机器人连续等待的 tick 数（超过阈值触发重规划）
        private readonly Dictionary<Guid, int> _yieldReplanTicks = new();     // 让行后延迟重规划的剩余 tick 数

        // ==================== 自动随机巡航 ====================
        private readonly HashSet<Guid> _autoRandomRobots = new();             // 处于"自动随机巡航"模式的机器人集合

        // ==================== 死锁检测 & 重规划限制 ====================
        private readonly Dictionary<Guid, int> _replanCountByRobot = new();        // 每个机器人对同一目标的连续重规划次数
        private const int MaxConsecutiveReplans = 5;                                // 最大连续重规划次数，超过后冷却等待
        private const int FallbackWaitTicks = 10;                                   // 兜底等待上限（非死锁场景的短超时）
        private const int CooldownWaitTicks = 20;                                   // 重规划超限后的冷却 tick 数

        // ==================== 动态障碍检测 ====================
        private readonly Dictionary<Guid, GridPosition> _lastGridByRobot = new();   // 上一帧机器人所在格子
        private readonly Dictionary<Guid, int> _stationaryTicks = new();            // 机器人在同一格子静止的连续 tick 数
        private readonly HashSet<GridPosition> _blockedCellsSnapshot = new();       // 当前帧被判定为"动态障碍"的格子快照
        private const int StationaryThresholdTicks = 12;                            // 静止超过此 tick 数视为障碍

        // ==================== 产能统计 ====================
        private readonly Dictionary<Guid, int> _completedTasksByRobot = new();      // 每个机器人已完成的任务数
        private int _totalCompletedTasks;                                            // 系统总完成任务数
        private readonly DateTime _statsStartTime = DateTime.UtcNow;                 // 统计开始时间

        // ==================== Tick 内临时数据 ====================
        private IReadOnlyDictionary<Guid, IRobot> _tickRobots;                         // 当前 tick 的机器人引用（用于抢占时清除命令）
        private readonly Dictionary<GridPosition, HashSet<Guid>> _robotsByCell = new();     // 当前帧每个格子上有哪些机器人（用于碰撞检测）

        /// <summary>
        /// ★ 两步让行——记录让行目标格，供"回中心"完成后第二步使用。
        /// 让行流程：先回到当前格中心 → 再侧移到让行格。
        /// </summary>
        private readonly Dictionary<Guid, GridPosition> _yieldTargetByRobot = new();

        /// <summary>
        /// ★ 偏离中心阈值：超过此距离认为小车不在格子中心。
        /// 设为格子尺寸的 5%。
        /// </summary>
        private double CenterTolerance => _cellSizeMeters * 0.05;

        // ============================================================
        // 构造函数
        // ============================================================

        public TrafficController(
            IMap map,
            double cellSizeMeters,
            IGridPathPlanner aStarPlanner,
            IGridPathPlanner dijkstraPlanner,
            int lookahead = 30)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _cellSizeMeters = cellSizeMeters;
            _lookahead = Math.Max(1, lookahead);
            _aStarPlanner = aStarPlanner;
            _dijkstraPlanner = dijkstraPlanner;
        }

        // ============================================================
        // 公共属性
        // ============================================================

        /// <summary>
        /// 获取所有机器人当前剩余路径的只读快照。
        /// 键 = 机器人ID，值 = 从当前位置到终点的剩余路径格子列表。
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

        // ============================================================
        // 公共方法：设定目标 / 分配随机目标 / 移除机器人
        // ============================================================

        /// <summary>
        /// 为指定机器人设定目标格子，并选择路径规划算法。
        /// 会清除该机器人的旧路径、挂起动作、锁定等所有状态，下一 Tick 重新规划。
        /// </summary>
        public void SetRobotGoal(Guid robotId, GridPosition goal, PathAlgorithm algorithm)
        {
            lock (_sync)
            {
                // 选择规划器
                var planner = algorithm == PathAlgorithm.Dijkstra ? _dijkstraPlanner : _aStarPlanner;
                if (planner == null)
                    throw new ArgumentNullException(nameof(planner));

                _plannerByRobot[robotId] = planner;
                _goalByRobot[robotId] = goal;
                _autoRandomRobots.Remove(robotId); // 有明确目标 → 退出自动随机模式

                // 清除旧的路径与状态，下一 Tick 重新规划
                _pathByRobot.Remove(robotId);
                _pathIndexByRobot.Remove(robotId);
                _pendingMoveByRobot.Remove(robotId);
                _waitTicks[robotId] = 0;
                _yieldTargetByRobot.Remove(robotId);
                _replanCountByRobot[robotId] = 0;

                // 释放该机器人持有的所有格子锁和边锁
                ReleaseAllLocks(robotId);
            }
        }

        /// <summary>
        /// 为一批机器人各自分配一个随机目标格子，进入自动随机巡航模式。
        /// 分配时避免目标重叠（forbidden 集合保证唯一）。
        /// </summary>
        public void AssignRandomGoalsToAll(IEnumerable<Guid> robotIds, IReadOnlyDictionary<Guid, RobotWorldState> worldStates, PathAlgorithm algorithm)
        {
            lock (_sync)
            {
                // 先把所有机器人当前所在格子加入禁止列表，避免目标与起点重合
                var forbidden = new HashSet<GridPosition>();
                foreach (var robotId in robotIds)
                {
                    if (worldStates.TryGetValue(robotId, out var ws))
                        forbidden.Add(WorldToGrid(ws.Pose));
                }

                // 逐个分配随机目标，每分配一个就加入 forbidden 防止重复
                foreach (var robotId in robotIds)
                {
                    var goal = PickRandomGoal(forbidden);
                    forbidden.Add(goal);

                    SetRobotGoal(robotId, goal, algorithm);
                    _autoRandomRobots.Add(robotId); // 标记为自动随机巡航
                }
            }
        }

        /// <summary>
        /// 从交通控制器中完全移除一个机器人，释放其所有资源和锁定。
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
                _lastGridByRobot.Remove(robotId);
                _stationaryTicks.Remove(robotId);
                _autoRandomRobots.Remove(robotId);
                _yieldReplanTicks.Remove(robotId);
                _yieldTargetByRobot.Remove(robotId);
                _completedTasksByRobot.Remove(robotId);
                _replanCountByRobot.Remove(robotId);

                ReleaseAllLocks(robotId);
            }
        }

        // ============================================================
        // Tick 入口
        // ============================================================

        /// <summary>
        /// 每帧调用一次。这是交通调度的主入口。
        /// 1. 加全局锁，保存当前 robots 引用（供抢占时使用）
        /// 2. 调用 TickCore 执行核心逻辑
        /// 3. finally 中清理引用，确保不泄漏
        /// </summary>
        public void Tick(
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates,
            IReadOnlyDictionary<Guid, IRobot> robots,
            double moveSpeed,
            double rotateSpeed)
        {
            lock (_sync)
            {
                _tickRobots = robots;
                try
                {
                    TickCore(worldStates, robots, moveSpeed, rotateSpeed);
                }
                finally
                {
                    _tickRobots = null;
                }
            }
        }

        /// <summary>
        /// Tick 核心逻辑。流程如下：
        /// 
        /// 阶段 0：更新动态障碍 + 同步路径索引
        ///   - UpdateStationary：统计每个机器人在同一格静止了多少 tick
        ///   - RebuildBlockedCells：静止超过阈值的格子标记为动态障碍
        ///   - SyncPathIndexToActualPosition：根据真实位置推进路径索引
        /// 
        /// 阶段 1：确定候选机器人 + 优先级排序
        ///   - 候选条件：有世界状态 且 有目标
        ///   - 排序规则：离目标越近优先级越高 → 等待越久优先级越高
        /// 
        /// 阶段 2（第一遍循环）：刷新所有有路径机器人的锁窗口
        ///   - 对每个 Auto 模式且有有效路径的机器人，调用 EnsureReservations
        ///   - 提前预约前方 _lookahead 步的格子锁和边锁
        /// 
        /// 阶段 3（第二遍循环）：为空闲机器人下发命令
        ///   - 3.1 让行重规划延迟倒计时
        ///   - 3.2 处理挂起移动（PendingMove）
        ///   - 3.3 确保路径存在；若不在格中心则先回中心
        ///   - 3.4 检测对向会车，触发让行
        ///   - 3.5 到达路径末端的处理（随机模式换目标 / 正常到达 / 偏离重规划）
        ///   - 3.6 再次确认锁窗口，等待超时则重规划
        ///   - 3.7 合并同方向直线段 → 旋转对齐 → 下发移动命令
        /// </summary>
        private void TickCore(
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates,
            IReadOnlyDictionary<Guid, IRobot> robots,
            double moveSpeed,
            double rotateSpeed)
        {
            // ── 阶段 0：更新环境感知 ──
            UpdateStationary(worldStates, robots);    // 统计静止状态，建立 _robotsByCell
            RebuildBlockedCells();                    // 生成动态障碍快照
            SyncPathIndexToActualPosition(worldStates); // 同步路径索引

            // ── 阶段 1：确定候选机器人并排序 ──
            // 条件：有世界状态 + 有目标
            // 排序：离目标近的优先；距离相同时等待久的优先
            var candidates = robots.Keys
                .Where(id => worldStates.ContainsKey(id) && _goalByRobot.ContainsKey(id))
                .OrderBy(id => DistanceToGoal(id, worldStates[id].Pose))
                .ThenByDescending(id => _waitTicks.TryGetValue(id, out var w) ? w : 0)
                .ToList();

            // 优先级值 = 到目标的距离（越小优先级越高）
            var priorityByRobot = candidates.ToDictionary(
                id => id,
                id => DistanceToGoal(id, worldStates[id].Pose));

            // ── 阶段 2（第一遍）：为所有有路径的机器人刷新锁窗口 ──
            // 这样可以尽早锁定前方格子，减少后续冲突
            foreach (var robotId in candidates)
            {
                if (!worldStates.TryGetValue(robotId, out var ws))
                    continue;
                if (ws.Mode != ControlMode.Auto) // 只处理自动模式的机器人
                    continue;
                if (!_pathByRobot.TryGetValue(robotId, out var path) || path.Count < 2)
                    continue; // 没有有效路径，跳过
                if (!_pathIndexByRobot.TryGetValue(robotId, out var idx))
                    continue;

                // 尝试锁定前方 _lookahead 步的格子和边
                EnsureReservations(robotId, path, idx, ws, priorityByRobot);
            }

            // ── 阶段 3（第二遍）：只为空闲(idle)的机器人下发新命令 ──
            foreach (var robotId in candidates)
            {
                if (!robots.TryGetValue(robotId, out var robot))
                    continue;
                if (!worldStates.TryGetValue(robotId, out var ws))
                    continue;
                if (ws.Mode != ControlMode.Auto)
                    continue;
                if (!robot.IsIdleForStreaming) // 机器人正在执行命令，不是空闲状态 → 跳过
                    continue;

                // ── 3.1 让行重规划延迟 ──
                // 让行完成后不立刻重规划，延迟若干 tick 避免频繁切换
                if (_yieldReplanTicks.TryGetValue(robotId, out var ticks))
                {
                    if (ticks > 0)
                    {
                        _yieldReplanTicks[robotId] = ticks - 1; // 倒计时
                        continue;
                    }

                    // 倒计时结束 → 执行重规划
                    _yieldReplanTicks.Remove(robotId);
                    ResetForReplan(robotId);
                    continue;
                }

                // ── 3.2 处理挂起移动（PendingMove） ──
                // PendingMove 表示"已下发但尚未完成的移动"，需要检查是否到位
                if (_pendingMoveByRobot.TryGetValue(robotId, out var pending))
                {
                    // 检查机器人是否已到达挂起移动的目标位置
                    if (Distance(ws.Pose, pending.Target) <= 1e-4)
                    {
                        // 到达目标 → 移除挂起状态
                        _pendingMoveByRobot.Remove(robotId);

                        // NextIndex == -2：回中心完成，准备执行第二步（侧移让行）
                        if (pending.NextIndex == -2)
                        {
                            if (_yieldTargetByRobot.TryGetValue(robotId, out var yieldCell))
                            {
                                _yieldTargetByRobot.Remove(robotId);
                                // 尝试锁定让行目标格
                                if (!TryLockCell(robotId, yieldCell))
                                {
                                    // 锁失败 → 延迟 1 tick 后重规划
                                    _yieldReplanTicks[robotId] = 1;
                                    continue;
                                }
                                // 锁成功 → 下发侧移到让行格的移动命令
                                var yieldTarget = GridCenter(yieldCell);
                                _pendingMoveByRobot[robotId] = new PendingMove(yieldTarget, -1);
                            }
                            else
                            {
                                // 没有记录让行目标（异常情况）→ 重规划
                                _yieldReplanTicks[robotId] = 1;
                            }
                            continue;
                        }

                        // NextIndex == -3：非让行场景的回中心完成 → 什么都不做，下一 tick 正常走路径
                        if (pending.NextIndex == -3)
                            continue;

                        // NextIndex == -1：让行侧移完成 → 触发延迟重规划
                        if (pending.NextIndex < 0)
                            _yieldReplanTicks[robotId] = 1;
                        else
                            // NextIndex >= 0：正常移动完成 → 更新路径索引
                            _pathIndexByRobot[robotId] = pending.NextIndex;

                        continue;
                    }

                    // 尚未到达目标 → 继续执行移动
                    // 先检查朝向是否对齐目标方向
                    double pmDx = pending.Target.X - ws.Pose.X;
                    double pmDy = pending.Target.Y - ws.Pose.Y;
                    double pmTargetTheta = Math.Atan2(-pmDy, pmDx); // 目标朝向角
                    double pmDeltaTheta = NormalizeAngle(pmTargetTheta - ws.Pose.Theta); // 需要旋转的角度

                    if (Math.Abs(pmDeltaTheta) > 1e-3)
                    {
                        // 朝向未对齐 → 先旋转
                        TryIssueRotate(robot, pmDeltaTheta, rotateSpeed);
                        continue;
                    }

                    // 朝向已对齐 → 直线移动
                    TryIssueMove(robot, ws.Pose, pending.Target, moveSpeed);
                    continue;
                }

                // ── 3.3 确保路径存在 ──
                // 如果没有路径，调用规划器计算一条
                EnsurePath(robotId, ws);

                if (!_pathByRobot.TryGetValue(robotId, out var path) || path.Count < 2)
                    continue; // 规划失败或无有效路径
                if (!_pathIndexByRobot.TryGetValue(robotId, out var idx))
                    idx = 0;

                var currentCell = WorldToGrid(ws.Pose);

                // ── 3.3.1 如果小车不在当前格中心，检查是否顺路 ──
                // 如果偏离方向与下一段路径方向一致（在正确方向上），则不需要回中心，直接走
                // 否则先回中心，避免从格子边缘出发导致对角碰撞
                var curCellCenter = GridCenter(currentCell);
                if (Distance(ws.Pose, curCellCenter) > CenterTolerance)
                {
                    bool canSkipReturnToCenter = false;

                    if (TryGetNextCell(path, idx, out var peekNext))
                    {
                        var nextCenter = GridCenter(peekNext);
                        // 机器人当前位置 → 下一格中心的方向
                        double toDx = nextCenter.X - ws.Pose.X;
                        double toDy = nextCenter.Y - ws.Pose.Y;
                        // 路径段方向（当前格中心 → 下一格中心）
                        double pathDx = nextCenter.X - curCellCenter.X;
                        double pathDy = nextCenter.Y - curCellCenter.Y;

                        double pathLen = Math.Sqrt(pathDx * pathDx + pathDy * pathDy);
                        double toLen = Math.Sqrt(toDx * toDx + toDy * toDy);

                        if (pathLen > 1e-6 && toLen > 1e-6)
                        {
                            // 计算两个方向的点积（归一化后）判断是否同向
                            double dot = (toDx * pathDx + toDy * pathDy) / (toLen * pathLen);

                            // 偏离在路径方向的垂直分量（侧向偏移量）
                            double cross = Math.Abs(toDx * pathDy - toDy * pathDx) / pathLen;

                            // 同向（dot > 0.95 ≈ 约18°以内）且侧向偏移小于格子的 20%
                            if (dot > 0.95 && cross < _cellSizeMeters * 0.2)
                                canSkipReturnToCenter = true;
                        }
                    }

                    if (!canSkipReturnToCenter)
                    {
                        TryLockCell(robotId, currentCell);
                        // NextIndex=-3 表示"回中心完成后继续走路径"（非让行场景）
                        _pendingMoveByRobot[robotId] = new PendingMove(curCellCenter, -3);
                        continue;
                    }
                }

                // ── 3.4 下一格检查：对向会车检测 ──
                if (TryGetNextCell(path, idx, out var nextCell))
                {
                    // 下一格不可走 → 重规划
                    if (!_map.IsWalkable(nextCell))
                    {
                        ResetForReplan(robotId);
                        continue;
                    }

                    // 检测是否有对向机器人正面冲突（head-on），如果是则触发让行
                    if (TryBeginYieldForHeadOn(robotId, currentCell, nextCell, idx,
                        worldStates, robots, priorityByRobot, moveSpeed, rotateSpeed))
                        continue; // 已进入让行流程，跳过后续
                }

                // ── 3.5 到达路径末端 ──
                if (idx >= path.Count - 1)
                {
                    if (_autoRandomRobots.Contains(robotId) && IsNearGoal(robotId, ws.Pose))
                    {
                        // 自动随机模式且已到达目标 → 记录完成 + 分配下一个随机目标
                        RecordTaskCompletion(robotId);
                        AssignNextRandomGoal(robotId, ws);
                        continue;
                    }

                    if (!IsNearGoal(robotId, ws.Pose))
                    {
                        // 路径索引到末端但实际未到达目标 → 重规划
                        ResetForReplan(robotId);
                        continue;
                    }

                    // 真正到达目标 → 记录完成，释放所有锁，清零等待计数
                    RecordTaskCompletion(robotId);
                    ReleaseAllLocks(robotId);
                    _waitTicks[robotId] = 0;
                    _replanCountByRobot[robotId] = 0;
                    continue;
                }

                // ── 3.6 再次确认锁窗口 + 主动死锁检测 ──
                // 第一遍已刷新，但可能因为其他机器人的操作导致锁失效
                if (!EnsureReservations(robotId, path, idx, ws, priorityByRobot))
                {
                    // ★ 被阻时主动清零速度，避免恢复运动后速度跳变
                    robot.CurrentSpeed = 0;

                    // ── 主动死锁检测：追踪阻塞链，判断是否形成环路 ──
                    bool shouldReplanNow = false;

                    if (IsDeadlocked(robotId, path, idx, priorityByRobot))
                    {
                        // 检测到环形死锁 → 立即重规划
                        shouldReplanNow = true;
                    }
                    else if (IsBlockerAlsoWaiting(robotId, path, idx))
                    {
                        // 阻塞者也在等待 → 互相等待，大概率死锁，立即重规划
                        shouldReplanNow = true;
                    }

                    if (shouldReplanNow)
                    {
                        // 检查重规划次数限制，防止无限循环
                        int replanCount = _replanCountByRobot.TryGetValue(robotId, out var rc) ? rc : 0;
                        if (replanCount >= MaxConsecutiveReplans)
                        {
                            // 超过重规划上限 → 进入冷却等待，之后重置计数再尝试
                            _waitTicks[robotId] = (_waitTicks.TryGetValue(robotId, out var cw) ? cw : 0) + 1;
                            if (_waitTicks[robotId] > CooldownWaitTicks)
                            {
                                _replanCountByRobot[robotId] = 0;
                                ResetForReplan(robotId);
                            }
                        }
                        else
                        {
                            _replanCountByRobot[robotId] = replanCount + 1;
                            ResetForReplan(robotId);
                        }
                        continue;
                    }

                    // 非死锁场景：短暂等待（兜底超时，比原来的 30 tick 更短）
                    _waitTicks[robotId] = (_waitTicks.TryGetValue(robotId, out var w) ? w : 0) + 1;
                    if (_waitTicks[robotId] > FallbackWaitTicks)
                        ResetForReplan(robotId);

                    continue;
                }

                // 锁成功 → 清零等待计数和重规划计数
                _waitTicks[robotId] = 0;
                _replanCountByRobot[robotId] = 0;

                // ── 3.7 下发命令 ──
                // 合并同方向直线段：找到连续同方向且已锁定的最远格子
                int runEnd = GetStraightRunEnd(robotId, path, idx);
                var toCenter = GridCenter(path[runEnd]); // 目标格中心坐标

                // 计算需要旋转的角度
                double dx = toCenter.X - ws.Pose.X;
                double dy = toCenter.Y - ws.Pose.Y;
                double targetTheta = Math.Atan2(-dy, dx);
                double deltaTheta = NormalizeAngle(targetTheta - ws.Pose.Theta);

                // ★ 判断 runEnd 之后是否还有同方向格子（决定到达时是否刹停）
                bool needStopAtEnd = true;
                bool isFollowing = false; // 是否正在跟车

                if (runEnd < path.Count - 1)
                {
                    // 检查 runEnd 后面的方向是否与当前方向一致
                    int dr = path[idx + 1].Row - path[idx].Row;
                    int dc = path[idx + 1].Col - path[idx].Col;
                    var nextAfterRun = path[runEnd + 1];
                    var runEndCell = path[runEnd];
                    bool sameDir = (nextAfterRun.Row - runEndCell.Row == dr)
                                && (nextAfterRun.Col - runEndCell.Col == dc);
                    // 同方向但锁不够 → 不刹停，下一 tick 锁扩展后继续匀速行驶
                    if (sameDir)
                        needStopAtEnd = false;

                    // ★ 跟车检测：下一格被其他机器人锁定或占据 → 正在跟车
                    if (_cellLocks.TryGetValue(nextAfterRun, out var lockOwner) && lockOwner != robotId)
                        isFollowing = true;
                    else if (IsCellOccupiedByOtherRobot(nextAfterRun, robotId))
                        isFollowing = true;
                }

                // ★ 跟车自适应限速：锁窗口越短速度越低，避免走走停停
                double effectiveSpeed = moveSpeed;
                if (isFollowing)
                {
                    int lockedCells = runEnd - idx;
                    // 计算从 moveSpeed 刹停所需格子数（含安全余量）
                    double brakeDist = (moveSpeed * moveSpeed)
                                     / (2.0 * Math.Max(1e-6, robot.MaxDeceleration));
                    int safeCells = (int)Math.Ceiling(brakeDist / _cellSizeMeters) + 1;
                    // 锁定格数 / 安全格数 → 速度比例（0~1）
                    double ratio = Math.Min(1.0, (double)lockedCells / safeCells);
                    effectiveSpeed = moveSpeed * ratio;
                    // 最低保持 10% 速度，避免爬行过慢
                    effectiveSpeed = Math.Max(effectiveSpeed, moveSpeed * 0.1);
                    // 跟车且同方向 → 不刹停，保持速度衔接
                    needStopAtEnd = false;
                }

                // 先旋转到目标方向
                if (Math.Abs(deltaTheta) > 1e-3)
                {
                    if (TryIssueRotate(robot, deltaTheta, rotateSpeed))
                        // 旋转后挂起一个移动，等旋转完成后自动执行移动
                        _pendingMoveByRobot[robotId] = new PendingMove(toCenter, runEnd);
                    continue;
                }

                // 已经面朝目标方向
                double dist = Distance(ws.Pose, toCenter);
                if (dist <= 1e-4)
                {
                    // 已经在目标位置 → 直接推进索引
                    _pathIndexByRobot[robotId] = runEnd;
                    continue;
                }

                // 下一格被动态障碍阻挡 → 重规划绕路
                if (IsStationaryBlockedCell(nextCell, robotId))
                {
                    ResetForReplan(robotId);
                    continue;
                }

                // 一切就绪 → 下发直线移动命令
                TryIssueMove(robot, ws.Pose, toCenter, effectiveSpeed, needStopAtEnd);
            }
        }

        // ============================================================
        // 路径索引同步
        // ============================================================

        /// <summary>
        /// 根据机器人实际所在格子，实时推进路径索引。
        /// 
        /// 场景：机器人可能因为物理模拟而"超前"了路径索引，
        /// 需要把 idx 推进到与实际位置匹配的路径点。
        /// 
        /// 逻辑：如果当前格等于 path[idx]，则已同步；
        ///        如果当前格等于 path[idx+1]，则 idx++（前进一步）；
        ///        否则停止推进（可能偏离路径）。
        /// </summary>
        private void SyncPathIndexToActualPosition(
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates)
        {
            foreach (var kv in _pathByRobot)
            {
                var robotId = kv.Key;
                var path = kv.Value;

                if (!worldStates.TryGetValue(robotId, out var ws))
                    continue;

                if (!_pathIndexByRobot.TryGetValue(robotId, out var idx))
                    continue;

                var currentCell = WorldToGrid(ws.Pose);

                while (idx < path.Count - 1)
                {
                    if (currentCell.Equals(path[idx]))
                        break; // 当前格就是 idx 指向的格 → 已同步

                    if (currentCell.Equals(path[idx + 1]))
                    {
                        idx++; // 当前格是下一步 → 推进
                        continue;
                    }

                    break; // 既不是当前也不是下一步 → 可能偏离，停止推进
                }

                _pathIndexByRobot[robotId] = idx;
            }
        }

        // ============================================================
        // 合并同方向直线段
        // ============================================================

        /// <summary>
        /// 从 path[idx+1] 开始，沿同一方向找到连续、无阻塞、已锁定的最远格子索引。
        /// 
        /// 目的：将多个同方向格子合并为一次移动命令，减少"走一格停一格"的抖动。
        /// 
        /// 终止条件（任一）：
        ///   - 方向变了（转弯点）
        ///   - 下一格未被自己锁定（超出锁窗口）
        ///   - 下一格被动态障碍阻挡
        /// </summary>
        private int GetStraightRunEnd(Guid robotId, List<GridPosition> path, int idx)
        {
            if (idx + 1 >= path.Count)
                return Math.Min(idx + 1, path.Count - 1);

            // 当前移动方向
            int dr = path[idx + 1].Row - path[idx].Row;
            int dc = path[idx + 1].Col - path[idx].Col;
            int end = idx + 1;

            for (int i = idx + 1; i < path.Count - 1; i++)
            {
                var a = path[i];
                var b = path[i + 1];

                // 方向变了 → 停止合并（前方是转弯点）
                if (b.Row - a.Row != dr || b.Col - a.Col != dc)
                    break;

                // 该格未被自己锁定 → 停止合并（超出锁窗口）
                if (!_cellLocks.TryGetValue(b, out var owner) || owner != robotId)
                    break;

                // 该格被动态障碍阻挡 → 停止合并
                if (IsStationaryBlockedCell(b, robotId))
                    break;

                end = i + 1;
            }

            return end;
        }

        // ============================================================
        // 动态障碍检测
        // ============================================================

        /// <summary>
        /// 更新每个机器人的静止状态。
        /// 
        /// 逻辑：
        /// 1. 重建 _robotsByCell（每个格子上有哪些机器人）
        /// 2. 对每个机器人：如果在同一格子 且 处于 idle 状态 → 静止计数 +1
        ///    否则计数归零
        /// </summary>
        private void UpdateStationary(
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates,
            IReadOnlyDictionary<Guid, IRobot> robots)
        {
            _robotsByCell.Clear();

            foreach (var kv in worldStates)
            {
                var robotId = kv.Key;
                var cell = WorldToGrid(kv.Value.Pose);

                // 建立"格子 → 机器人集合"的映射
                if (!_robotsByCell.TryGetValue(cell, out var set))
                {
                    set = new HashSet<Guid>();
                    _robotsByCell[cell] = set;
                }
                set.Add(robotId);

                // 判断是否在同一格子
                bool same = _lastGridByRobot.TryGetValue(robotId, out var last) && last.Equals(cell);
                _lastGridByRobot[robotId] = cell;

                // 判断是否空闲
                bool idle = robots.TryGetValue(robotId, out var robot) && robot.IsIdleForStreaming;

                if (same && idle)
                    _stationaryTicks[robotId] = (_stationaryTicks.TryGetValue(robotId, out var t) ? t : 0) + 1;
                else
                    _stationaryTicks[robotId] = 0;
            }
        }

        /// <summary>
        /// 根据静止计数生成动态障碍快照。
        /// 静止超过 StationaryThresholdTicks(12) tick 的机器人所在格子被标记为障碍。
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

        /// <summary>
        /// 拥堵感知路径规划常量：
        /// 每有一个机器人的路径经过某格子，该格子额外增加此代价。
        /// 值越大越倾向绕行，但过大会导致路径过长。
        /// 0.5 = 每条重叠路径 ≈ 半个格子的绕路代价，实践中效果平衡。
        /// </summary>
        private const double CongestionCostPerRobot = 0.5;

        /// <summary>
        /// 反向行驶惩罚：如果某格子上有机器人沿反方向行驶，
        /// 额外增加此代价以减少对向会车。
        /// </summary>
        private const double OppositeDirectionPenalty = 1.0;

        /// <summary>
        /// 带动态障碍 + 拥堵感知的路径规划。
        /// 
        /// 原理：
        /// 1. 临时把动态障碍格子标记为地图障碍 → 规划 → 还原
        /// 2. 构建拥堵权重图：统计其他机器人路径经过的格子热力，
        ///    并对反方向行驶的格子施加额外惩罚
        /// 3. 将拥堵权重传给规划器，鼓励选择更空闲的路线
        /// </summary>
        private IReadOnlyList<GridPosition> FindPathWithDynamicBlocks(
            Guid robotId, IGridPathPlanner planner, GridPosition start, GridPosition goal)
        {
            var blocked = GetDynamicBlockedCells(robotId, start, goal);

            // 构建拥堵权重图
            var congestion = BuildCongestionWeights(robotId, start, goal);

            if (blocked.Count == 0)
                return planner.FindPath(start, goal, congestion);

            // 临时设为障碍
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
                return planner.FindPath(start, goal, congestion);
            }
            finally
            {
                // 还原地图
                foreach (var cell in changed)
                    _map.GetCell(cell).IsObstacle = false;
            }
        }

        /// <summary>
        /// 构建拥堵权重图。
        /// 
        /// 统计所有其他机器人的活跃路径（从当前索引到终点的剩余部分），
        /// 对每个格子累加经过该格子的机器人数量 × CongestionCostPerRobot。
        /// 
        /// 额外检测方向冲突：如果自己的大致行进方向与某路径段的方向相反，
        /// 该格子再加 OppositeDirectionPenalty，以减少对向冲突。
        /// </summary>
        private Dictionary<GridPosition, double> BuildCongestionWeights(
            Guid robotId, GridPosition start, GridPosition goal)
        {
            var weights = new Dictionary<GridPosition, double>();

            // 自己的大致行进方向（起点→终点）
            int myDr = Math.Sign(goal.Row - start.Row);
            int myDc = Math.Sign(goal.Col - start.Col);

            foreach (var kv in _pathByRobot)
            {
                if (kv.Key == robotId) continue; // 跳过自己

                var path = kv.Value;
                if (path == null || path.Count < 2) continue;

                int startIdx = _pathIndexByRobot.TryGetValue(kv.Key, out var pi) ? pi : 0;

                // 遍历该机器人的剩余路径
                for (int i = Math.Max(0, startIdx); i < path.Count; i++)
                {
                    var cell = path[i];

                    // 基础拥堵代价
                    if (!weights.TryGetValue(cell, out var existing))
                        existing = 0;
                    weights[cell] = existing + CongestionCostPerRobot;

                    // 方向冲突检测：检查该路径段的行进方向是否与自己相反
                    if (i < path.Count - 1)
                    {
                        int segDr = path[i + 1].Row - path[i].Row;
                        int segDc = path[i + 1].Col - path[i].Col;

                        // 反方向：两个方向向量点积 < 0
                        if (myDr * segDr + myDc * segDc < 0)
                            weights[cell] = weights[cell] + OppositeDirectionPenalty;
                    }
                }
            }

            // 被锁定的格子也增加代价（即使不在任何路径上）
            foreach (var kv in _cellLocks)
            {
                if (kv.Value == robotId) continue;
                if (!weights.TryGetValue(kv.Key, out var existing))
                    existing = 0;
                weights[kv.Key] = existing + CongestionCostPerRobot;
            }

            return weights;
        }

        /// <summary>
        /// 获取对指定机器人有效的动态障碍格子集合。
        /// 排除起点（自己所在格子）和目标格（非自动随机模式时排除）。
        /// </summary>
        private HashSet<GridPosition> GetDynamicBlockedCells(Guid robotId, GridPosition start, GridPosition goal)
        {
            var blocked = new HashSet<GridPosition>(_blockedCellsSnapshot);
            blocked.Remove(start); // 起点不能是障碍
            if (!_autoRandomRobots.Contains(robotId))
                blocked.Remove(goal); // 有明确目标时，目标格不能是障碍
            return blocked;
        }

        // ============================================================
        // 命令下发（旋转 / 移动）
        // ============================================================

        /// <summary>
        /// 向机器人下发旋转命令。
        /// </summary>
        /// <param name="deltaTheta">需要旋转的角度（弧度）</param>
        /// <param name="rotateSpeed">旋转速度</param>
        private bool TryIssueRotate(IRobot robot, double deltaTheta, double rotateSpeed)
        {
            return robot.TryAcceptCommand(new RobotCommand
            {
                Type = RobotCommandType.Rotate,
                TargetAngle = deltaTheta,
                Speed = rotateSpeed
            });
        }

        /// <summary>
        /// 向机器人下发直线移动命令。
        /// </summary>
        /// <param name="currentPose">当前位姿</param>
        /// <param name="target">目标位姿</param>
        /// <param name="moveSpeed">移动速度</param>
        /// <param name="needStopAtEnd">到达后是否刹停（false = 保持速度滑行，用于同方向连续段）</param>
        private bool TryIssueMove(IRobot robot, WorldPosition currentPose, WorldPosition target,
            double moveSpeed, bool needStopAtEnd = true)
        {
            double dx = target.X - currentPose.X;
            double dy = target.Y - currentPose.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);

            if (dist <= 1e-4)
                return false; // 距离太近，不需要移动

            return robot.TryAcceptCommand(new RobotCommand
            {
                Type = RobotCommandType.MoveStraight,
                TargetDistance = dist,
                Speed = moveSpeed,
                UseAcceleration = true,
                // ★ 同方向还有后续格子且只是锁不够 → 保持速度不刹停，实现平滑行驶
                KeepSpeedOnComplete = !needStopAtEnd
            });
        }

        // ============================================================
        // 路径管理
        // ============================================================

        /// <summary>
        /// 确保机器人有路径。如果没有，则调用规划器生成一条。
        /// 
        /// 如果规划失败且是自动随机模式，则自动换一个目标。
        /// 如果路径只有一个点（起点=终点），补成两个点以满足后续逻辑。
        /// </summary>
        private void EnsurePath(Guid robotId, RobotWorldState ws)
        {
            if (_pathByRobot.ContainsKey(robotId))
                return; // 已有路径
            if (!_goalByRobot.TryGetValue(robotId, out var goal))
                return; // 没有目标
            if (!_plannerByRobot.TryGetValue(robotId, out var planner))
                return; // 没有规划器

            var start = WorldToGrid(ws.Pose);
            var raw = FindPathWithDynamicBlocks(robotId, planner, start, goal);

            if (raw == null || raw.Count == 0)
            {
                // 规划失败
                if (_autoRandomRobots.Contains(robotId))
                    AssignNextRandomGoal(robotId, ws); // 随机模式 → 换目标
                return;
            }

            var path = raw.ToList();
            if (path.Count == 1)
                path.Add(path[0]); // 补充：至少两个点才能形成"段"

            _pathByRobot[robotId] = path;
            _pathIndexByRobot[robotId] = 0;
        }

        // ============================================================
        // 预约窗口（锁机制核心）
        // ============================================================

        /// <summary>
        /// 为机器人预约前方 _lookahead 步的格子锁和边锁。
        /// 
        /// 流程：
        /// 1. 先锁定当前格（必须成功）
        /// 2. 从 idx 开始向前遍历路径，逐步锁定 [格子, 边]
        /// 3. 遇到锁失败就停止（部分预约也有效）
        /// 4. 释放窗口之外的旧锁（缩窗口）
        /// 5. 如果一步都没锁到 → 返回 false（完全阻塞）
        /// 
        /// 锁支持优先级抢占：高优先级机器人可以抢低优先级的锁。
        /// </summary>
        private bool EnsureReservations(Guid robotId, List<GridPosition> path, int idx,
            RobotWorldState ws, IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            var currentCell = WorldToGrid(ws.Pose);
            var reservedCells = new HashSet<GridPosition> { currentCell };
            var reservedEdges = new HashSet<EdgeKey>();

            // 必须先锁定当前格
            if (!TryLockCellWithPriority(robotId, currentCell, priorityByRobot))
                return false;

            int max = Math.Min(path.Count - 1, idx + _lookahead);
            int lastReservedIndex = idx;

            // 逐步锁定前方的格子和边
            for (int i = idx; i < max; i++)
            {
                var u = path[i];     // 当前格
                var v = path[i + 1]; // 下一格

                // 尝试锁定下一格
                if (!TryLockCellWithPriority(robotId, v, priorityByRobot))
                    break; // 锁失败 → 停止扩展

                // 尝试锁定 u→v 的边（防止两车在同一边上交叉穿越）
                if (!TryLockEdgeWithPriority(robotId, u, v, priorityByRobot))
                {
                    RemoveCellIfOwned(robotId, v); // 边锁失败 → 回退格子锁
                    break;
                }

                reservedCells.Add(v);
                reservedEdges.Add(new EdgeKey(u, v));
                lastReservedIndex = i + 1;
            }

            // 释放窗口之外的旧锁（机器人前进后，身后的锁不再需要）
            ReleaseLocksOutsideWindow(robotId, reservedCells, reservedEdges);

            if (lastReservedIndex == idx)
            {
                // 一步都没锁到 → 完全阻塞，只保留当前格的锁
                ReleaseAllLocks(robotId);
                TryLockCell(robotId, currentCell);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 如果指定格子被该机器人锁定，则释放锁。
        /// 用于"边锁失败时回退格子锁"的场景。
        /// </summary>
        private void RemoveCellIfOwned(Guid robotId, GridPosition cell)
        {
            if (_cellLocks.TryGetValue(cell, out var owner) && owner == robotId)
                _cellLocks.Remove(cell);
        }

        /// <summary>
        /// 带优先级的格子锁定。
        /// 
        /// 规则：
        /// 1. 如果格子上有其他机器人物理存在 → 直接失败（不能走进别人身体里）
        /// 2. 如果格子已被自己锁定 → 成功
        /// 3. 如果格子被其他机器人锁定：
        ///    a. 自己优先级更高 → 抢占（释放对方所有锁并清除其路径）
        ///    b. 否则 → 失败
        /// 4. 格子无人锁定 → 直接锁定
        /// </summary>
        private bool TryLockCellWithPriority(Guid robotId, GridPosition cell,
            IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            // 格子上有其他机器人的物理存在 → 不能锁
            if (IsCellOccupiedByOtherRobot(cell, robotId))
                return false;

            if (_cellLocks.TryGetValue(cell, out var owner))
            {
                if (owner == robotId)
                    return true; // 自己已锁

                // 检查优先级
                if (HasHigherPriority(robotId, owner, priorityByRobot))
                {
                    PreemptRobot(owner); // 抢占：释放对方所有状态
                    _cellLocks[cell] = robotId;
                    return true;
                }

                return false; // 优先级不够
            }

            _cellLocks[cell] = robotId; // 空锁 → 直接占
            return true;
        }

        /// <summary>
        /// 带优先级的边锁定。
        /// 
        /// 重点：同时检查正向边(from→to)和反向边(to→from)。
        /// 如果反向边被其他机器人持有，说明存在对向穿越的风险 → 需要抢占或让步。
        /// </summary>
        private bool TryLockEdgeWithPriority(Guid robotId, GridPosition from, GridPosition to,
            IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            var forward = new EdgeKey(from, to);
            var backward = new EdgeKey(to, from);

            // 检查反向边：是否有机器人要从 to→from 穿越（对向冲突）
            if (_edgeLocks.TryGetValue(backward, out var other) && other != robotId)
            {
                if (HasHigherPriority(robotId, other, priorityByRobot))
                    PreemptRobot(other); // 抢占对方
                else
                    return false; // 让步
            }

            // 检查正向边
            if (_edgeLocks.TryGetValue(forward, out var owner))
            {
                if (owner == robotId)
                    return true; // 自己已锁

                if (HasHigherPriority(robotId, owner, priorityByRobot))
                {
                    PreemptRobot(owner);
                    _edgeLocks[forward] = robotId;
                    return true;
                }

                return false;
            }

            _edgeLocks[forward] = robotId; // 空锁 → 直接占
            return true;
        }

        /// <summary>
        /// 优先级比较。
        /// 规则：优先级值 = 到目标的距离，越小优先级越高（离目标越近越急迫）。
        /// 距离相同时用 GUID 比较打破平局（保证确定性）。
        /// </summary>
        private static bool HasHigherPriority(Guid currentId, Guid otherId,
            IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            if (!priorityByRobot.TryGetValue(currentId, out var current))
                return false;
            if (!priorityByRobot.TryGetValue(otherId, out var other))
                return false;

            if (Math.Abs(current - other) < 1e-9)
                return currentId.CompareTo(otherId) < 0; // 距离相同 → GUID 小的优先

            return current < other; // 距离小的（离目标近的）优先
        }

        /// <summary>
        /// 抢占一个机器人：释放其所有锁、路径、挂起动作，并立刻停车。
        /// 被抢占的机器人下一 tick 会重新规划路径。
        /// </summary>
        private void PreemptRobot(Guid robotId)
        {
            ReleaseAllLocks(robotId);
            _pathByRobot.Remove(robotId);
            _pathIndexByRobot.Remove(robotId);
            _pendingMoveByRobot.Remove(robotId);
            _yieldTargetByRobot.Remove(robotId);

            // 立刻停车
            if (_tickRobots != null && _tickRobots.TryGetValue(robotId, out var robot))
            {
                robot.ClearCommands();
                robot.CurrentSpeed = 0;
            }

            _waitTicks[robotId] = (_waitTicks.TryGetValue(robotId, out var w) ? w : 0) + 1;
        }

        /// <summary>
        /// 释放不在当前预约窗口内的旧锁。
        /// 随着机器人前进，身后的格子和边不再需要锁定。
        /// </summary>
        private void ReleaseLocksOutsideWindow(Guid robotId,
            HashSet<GridPosition> desiredCells, HashSet<EdgeKey> desiredEdges)
        {
            // 释放不在窗口内的格子锁
            var cellsToRemove = new List<GridPosition>();
            foreach (var kv in _cellLocks)
            {
                if (kv.Value == robotId && !desiredCells.Contains(kv.Key))
                    cellsToRemove.Add(kv.Key);
            }
            foreach (var c in cellsToRemove)
                _cellLocks.Remove(c);

            // 释放不在窗口内的边锁
            var edgesToRemove = new List<EdgeKey>();
            foreach (var kv in _edgeLocks)
            {
                if (kv.Value == robotId && !desiredEdges.Contains(kv.Key))
                    edgesToRemove.Add(kv.Key);
            }
            foreach (var e in edgesToRemove)
                _edgeLocks.Remove(e);
        }

        /// <summary>
        /// 释放指定机器人持有的所有格子锁和边锁。
        /// </summary>
        private void ReleaseAllLocks(Guid robotId)
        {
            var cellsToRemove = new List<GridPosition>();
            foreach (var kv in _cellLocks)
            {
                if (kv.Value == robotId)
                    cellsToRemove.Add(kv.Key);
            }
            foreach (var c in cellsToRemove)
                _cellLocks.Remove(c);

            var edgesToRemove = new List<EdgeKey>();
            foreach (var kv in _edgeLocks)
            {
                if (kv.Value == robotId)
                    edgesToRemove.Add(kv.Key);
            }
            foreach (var e in edgesToRemove)
                _edgeLocks.Remove(e);
        }

        /// <summary>
        /// 简单的格子锁定（无优先级抢占）。
        /// 如果格子已被他人锁定 → 失败；已被自己锁定或空闲 → 成功。
        /// </summary>
        private bool TryLockCell(Guid robotId, GridPosition cell)
        {
            if (_cellLocks.TryGetValue(cell, out var owner))
                return owner == robotId;

            _cellLocks[cell] = robotId;
            return true;
        }

        /// <summary>
        /// 简单的边锁定（无优先级抢占）。
        /// 同时检查反向边以防对向冲突。
        /// </summary>
        private bool TryLockEdge(Guid robotId, GridPosition from, GridPosition to)
        {
            var forward = new EdgeKey(from, to);
            var backward = new EdgeKey(to, from);

            if (_edgeLocks.TryGetValue(backward, out var other) && other != robotId)
                return false; // 反向边被他人持有 → 对向冲突
            if (_edgeLocks.TryGetValue(forward, out var owner))
                return owner == robotId;

            _edgeLocks[forward] = robotId;
            return true;
        }

        // ============================================================
        // 坐标转换工具
        // ============================================================

        /// <summary>
        /// 世界坐标 → 网格坐标。
        /// 通过 Floor(坐标/格子尺寸) 得到行列号，并裁剪到地图范围内。
        /// </summary>
        private GridPosition WorldToGrid(WorldPosition pose)
        {
            int row = (int)Math.Floor(pose.Y / _cellSizeMeters);
            int col = (int)Math.Floor(pose.X / _cellSizeMeters);

            row = Math.Max(0, Math.Min(_map.Rows - 1, row));
            col = Math.Max(0, Math.Min(_map.Cols - 1, col));

            return new GridPosition(row, col);
        }

        /// <summary>
        /// 网格坐标 → 格子中心的世界坐标。
        /// 格子 (row, col) 的中心 = ((col+0.5)*cellSize, (row+0.5)*cellSize)。
        /// </summary>
        private WorldPosition GridCenter(GridPosition cell)
        {
            double x = (cell.Col + 0.5) * _cellSizeMeters;
            double y = (cell.Row + 0.5) * _cellSizeMeters;
            return new WorldPosition(x, y, 0.0);
        }

        /// <summary>
        /// 计算机器人当前位姿到其目标格中心的欧氏距离。
        /// </summary>
        private double DistanceToGoal(Guid robotId, WorldPosition pose)
        {
            if (!_goalByRobot.TryGetValue(robotId, out var goal))
                return double.MaxValue;

            var goalCenter = GridCenter(goal);
            double dx = goalCenter.X - pose.X;
            double dy = goalCenter.Y - pose.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// 在地图上随机选择一个可通行且不在 forbidden 集合中的格子。
        /// 最多尝试 Rows*Cols*2 次。
        /// </summary>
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

            return new GridPosition(0, 0); // 兜底返回原点
        }

        /// <summary>
        /// 将角度归一化到 (-π, π] 范围内。
        /// </summary>
        private static double NormalizeAngle(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle <= -Math.PI) angle += 2 * Math.PI;
            return angle;
        }

        /// <summary>
        /// 计算两个世界坐标之间的欧氏距离。
        /// </summary>
        private static double Distance(WorldPosition a, WorldPosition b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        // ============================================================
        // 产能统计
        // ============================================================

        /// <summary>记录一次任务完成</summary>
        private void RecordTaskCompletion(Guid robotId)
        {
            _completedTasksByRobot[robotId] = (_completedTasksByRobot.TryGetValue(robotId, out var c) ? c : 0) + 1;
            _totalCompletedTasks++;
        }

        /// <summary>获取指定机器人已完成的任务数</summary>
        public int GetCompletedTasks(Guid robotId)
        {
            lock (_sync)
                return _completedTasksByRobot.TryGetValue(robotId, out var c) ? c : 0;
        }

        /// <summary>获取系统总完成任务数</summary>
        public int TotalCompletedTasks
        {
            get { lock (_sync) return _totalCompletedTasks; }
        }

        /// <summary>获取统计运行时长</summary>
        public TimeSpan StatsElapsed => DateTime.UtcNow - _statsStartTime;

        /// <summary>获取系统产能（任务/小时）</summary>
        public double ThroughputPerHour
        {
            get
            {
                lock (_sync)
                {
                    var elapsed = StatsElapsed.TotalHours;
                    return elapsed > 0 ? _totalCompletedTasks / elapsed : 0;
                }
            }
        }

        /// <summary>
        /// 判断机器人是否已接近目标（距离 ≤ 格子尺寸的 15%）。
        /// </summary>
        private bool IsNearGoal(Guid robotId, WorldPosition pose)
        {
            if (!_goalByRobot.TryGetValue(robotId, out var goal))
                return true;

            var goalCenter = GridCenter(goal);
            return Distance(pose, goalCenter) <= _cellSizeMeters * 0.15;
        }

        /// <summary>
        /// 为自动随机巡航的机器人分配下一个随机目标。
        /// 避免与其他机器人的目标和自身当前位置重叠。
        /// </summary>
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

        /// <summary>
        /// 获取机器人当前使用的路径规划算法。
        /// </summary>
        private PathAlgorithm GetAlgorithmForRobot(Guid robotId)
        {
            if (_plannerByRobot.TryGetValue(robotId, out var planner) && planner == _dijkstraPlanner)
                return PathAlgorithm.Dijkstra;
            return PathAlgorithm.AStar;
        }

        /// <summary>
        /// 判断某个格子是否被动态障碍阻挡（静止超时的机器人）。
        /// 如果该格子被自己锁定，则不算阻挡（自己占的不挡自己）。
        /// </summary>
        private bool IsStationaryBlockedCell(GridPosition cell, Guid robotId)
        {
            if (!_blockedCellsSnapshot.Contains(cell))
                return false;
            if (_cellLocks.TryGetValue(cell, out var owner) && owner == robotId)
                return false;
            return true;
        }

        // ============================================================
        // 内部数据结构
        // ============================================================

        /// <summary>
        /// 挂起移动：表示一个"已下发但等待完成"的移动动作。
        /// 机器人完成后根据 NextIndex 决定下一步操作。
        /// </summary>
        private readonly struct PendingMove
        {
            public PendingMove(WorldPosition target, int nextIndex)
            {
                Target = target;
                NextIndex = nextIndex;
            }

            /// <summary>移动目标的世界坐标</summary>
            public WorldPosition Target { get; }

            /// <summary>
            /// 移动完成后的下一步动作：
            ///   正值   = 更新路径索引到此值（正常前进）
            ///   -1     = 让行侧移完成 → 触发延迟重规划
            ///   -2     = 回中心完成 → 执行第二步侧移让行
            ///   -3     = 回中心完成（非让行） → 下一 tick 正常走路径
            /// </summary>
            public int NextIndex { get; }
        }

        /// <summary>
        /// 边的键：由起点格子和终点格子唯一确定一条有向边。
        /// 注意 (A→B) 和 (B→A) 是两条不同的边。
        /// </summary>
        private readonly struct EdgeKey : IEquatable<EdgeKey>
        {
            public EdgeKey(GridPosition from, GridPosition to) { From = from; To = to; }
            public GridPosition From { get; }
            public GridPosition To { get; }

            public bool Equals(EdgeKey other) => From.Equals(other.From) && To.Equals(other.To);
            public override bool Equals(object obj) => obj is EdgeKey other && Equals(other);
            public override int GetHashCode() => (From.GetHashCode() * 397) ^ To.GetHashCode();
        }

        // ============================================================
        // 外部设置路径（绕过规划器，直接指定路径）
        // ============================================================

        /// <summary>
        /// 直接为机器人设置一条完整路径（绕过内部路径规划）。
        /// 用于外部系统已经计算好路径的场景。
        /// </summary>
        public void SetRobotPath(Guid robotId, IReadOnlyList<GridPosition> path)
        {
            if (path == null || path.Count == 0)
                return;

            lock (_sync)
            {
                _plannerByRobot[robotId] = _aStarPlanner ?? _dijkstraPlanner;
                _goalByRobot[robotId] = path[path.Count - 1]; // 路径终点即为目标
                _autoRandomRobots.Remove(robotId);
                _pathByRobot[robotId] = path.ToList();
                _pathIndexByRobot[robotId] = 0;
                _pendingMoveByRobot.Remove(robotId);
                _waitTicks[robotId] = 0;
                _yieldTargetByRobot.Remove(robotId);
                ReleaseAllLocks(robotId);
            }
        }

        // ============================================================
        // 主动死锁检测
        // ============================================================

        /// <summary>
        /// 追踪阻塞链检测环形死锁。
        /// 
        /// 原理：从当前机器人出发，沿"谁挡住了我"的链条向前追踪：
        ///   机器人 A 的下一格被 B 占 → B 的下一格被 C 占 → C 的下一格被 A 占 → 死锁！
        /// 
        /// 如果追踪过程中回到了起点机器人（环路） → 确认死锁。
        /// 仅当前机器人是环中优先级最低的那个时才触发重规划，避免多方同时重规划。
        /// </summary>
        private bool IsDeadlocked(Guid robotId, List<GridPosition> path, int idx,
            IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            if (idx + 1 >= path.Count) return false;

            var visited = new HashSet<Guid> { robotId };
            var chain = new List<Guid> { robotId };
            var nextCell = path[idx + 1];
            var currentBlocker = GetCellBlocker(nextCell, robotId);

            while (currentBlocker.HasValue)
            {
                var blockerId = currentBlocker.Value;

                if (blockerId == robotId)
                {
                    // 环路闭合 → 死锁确认
                    // 只有环中优先级最低（距离最远）的机器人执行重规划
                    return IsLowestPriorityInChain(robotId, chain, priorityByRobot);
                }

                if (visited.Contains(blockerId))
                    break; // 环路但不包含自己 → 不是自己的死锁

                visited.Add(blockerId);
                chain.Add(blockerId);

                // 继续追踪：blocker 的下一格被谁挡了？
                if (!_pathByRobot.TryGetValue(blockerId, out var blockerPath))
                    break; // blocker 没有路径（可能是手动模式/静止）→ 不构成环
                if (!_pathIndexByRobot.TryGetValue(blockerId, out var blockerIdx))
                    break;
                if (blockerIdx + 1 >= blockerPath.Count)
                    break; // blocker 已到路径末端

                var blockerNextCell = blockerPath[blockerIdx + 1];
                currentBlocker = GetCellBlocker(blockerNextCell, blockerId);
            }

            return false;
        }

        /// <summary>
        /// 检查阻塞者是否也处于等待状态（互相等待 → 很可能死锁）。
        /// 
        /// 即使没有形成完整的环路，如果阻塞者也在等且无法前进，
        /// 低优先级方主动让路（重规划）可以更快解除僵局。
        /// </summary>
        private bool IsBlockerAlsoWaiting(Guid robotId, List<GridPosition> path, int idx)
        {
            if (idx + 1 >= path.Count) return false;

            var nextCell = path[idx + 1];
            var blocker = GetCellBlocker(nextCell, robotId);
            if (!blocker.HasValue) return false;

            var blockerId = blocker.Value;

            // 阻塞者是否也在等待（有 waitTicks 计数）
            if (_waitTicks.TryGetValue(blockerId, out var blockerWait) && blockerWait > 0)
                return true;

            // 阻塞者没有路径（可能是空闲/手动模式的机器人堵住了路）
            if (!_pathByRobot.ContainsKey(blockerId))
                return true;

            return false;
        }

        /// <summary>
        /// 获取阻塞指定格子的机器人 ID。
        /// 先查格子锁（逻辑预约），再查物理占据。
        /// </summary>
        private Guid? GetCellBlocker(GridPosition cell, Guid excludeRobot)
        {
            // 格子锁持有者
            if (_cellLocks.TryGetValue(cell, out var lockOwner) && lockOwner != excludeRobot)
                return lockOwner;

            // 物理占据
            if (_robotsByCell.TryGetValue(cell, out var set))
            {
                foreach (var id in set)
                {
                    if (id != excludeRobot) return id;
                }
            }

            return null;
        }

        /// <summary>
        /// 判断指定机器人是否是阻塞链中优先级最低的（距离目标最远）。
        /// 只有最低优先级的机器人执行重规划，避免环中多方同时重规划导致混乱。
        /// </summary>
        private static bool IsLowestPriorityInChain(Guid robotId, List<Guid> chain,
            IReadOnlyDictionary<Guid, double> priorityByRobot)
        {
            if (!priorityByRobot.TryGetValue(robotId, out var myPriority))
                return true; // 无优先级信息，保守地触发重规划

            foreach (var otherId in chain)
            {
                if (otherId == robotId) continue;
                if (priorityByRobot.TryGetValue(otherId, out var otherPriority))
                {
                    // 优先级值 = 到目标距离，越大优先级越低
                    if (otherPriority > myPriority)
                        return false; // 有比我优先级更低的 → 不是我来重规划
                    if (Math.Abs(otherPriority - myPriority) < 1e-9 && otherId.CompareTo(robotId) > 0)
                        return false; // 距离相同时 GUID 大的优先级更低
                }
            }

            return true; // 我是优先级最低的 → 由我重规划
        }

        // ============================================================
        // 重规划控制
        // ============================================================

        /// <summary>
        /// 重置机器人状态以触发重新规划。
        /// 释放锁、清除路径和挂起动作，下一 tick 会重新调用规划器。
        /// </summary>
        private void ResetForReplan(Guid robotId)
        {
            ReleaseAllLocks(robotId);
            _pathByRobot.Remove(robotId);
            _pathIndexByRobot.Remove(robotId);
            _pendingMoveByRobot.Remove(robotId);
            _yieldTargetByRobot.Remove(robotId);
            _waitTicks[robotId] = 0;
        }

        /// <summary>
        /// 判断某个格子是否被其他机器人物理占据。
        /// 通过 _robotsByCell 查询（每 tick 开头由 UpdateStationary 构建）。
        /// </summary>
        private bool IsCellOccupiedByOtherRobot(GridPosition cell, Guid robotId)
        {
            if (!_robotsByCell.TryGetValue(cell, out var set))
                return false;
            if (set.Count == 0)
                return false;
            if (set.Count == 1 && set.Contains(robotId))
                return false; // 只有自己
            return true;
        }

        /// <summary>
        /// 安全地获取路径中的下一个格子。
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
        // 对向会车让行
        // ============================================================

        /// <summary>
        /// 检测并处理对向会车（head-on collision）。
        /// 
        /// 对向会车判定条件：
        ///   机器人 A 在 cellA 想去 cellB，
        ///   机器人 B 在 cellB 想去 cellA —— 正面对冲。
        /// 
        /// 处理策略：优先级低的机器人侧移让行。
        /// 
        /// 返回 true 表示当前机器人已进入让行流程，调用方应跳过后续命令下发。
        /// </summary>
        private bool TryBeginYieldForHeadOn(
            Guid robotId, GridPosition currentCell, GridPosition nextCell, int idx,
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates,
            IReadOnlyDictionary<Guid, IRobot> robots,
            IReadOnlyDictionary<Guid, double> priorityByRobot,
            double moveSpeed, double rotateSpeed)
        {
            // 遍历所有其他机器人，检查是否存在对向冲突
            foreach (var otherId in priorityByRobot.Keys)
            {
                if (otherId == robotId)
                    continue;
                if (!worldStates.TryGetValue(otherId, out var otherWs))
                    continue;
                if (!_pathByRobot.TryGetValue(otherId, out var otherPath))
                    continue;
                if (!_pathIndexByRobot.TryGetValue(otherId, out var otherIdx))
                    otherIdx = 0;
                if (!TryGetNextCell(otherPath, otherIdx, out var otherNext))
                    continue;

                var otherCurrent = WorldToGrid(otherWs.Pose);

                // 对向判定：我要去 nextCell 而对方在 nextCell，对方要去 currentCell 而我在 currentCell
                bool headOn = otherCurrent.Equals(nextCell) && otherNext.Equals(currentCell);
                if (!headOn)
                    continue;

                // 对方优先级更高 → 我让行
                if (HasHigherPriority(otherId, robotId, priorityByRobot))
                    return TryBeginYieldMove(robotId, currentCell, nextCell, worldStates, robots);

                // 我优先级更高 → 让对方让行
                TryBeginYieldMove(otherId, otherCurrent, otherNext, worldStates, robots);
                return false; // 我自己不需要让行，继续正常流程
            }

            return false; // 没有对向冲突
        }

        /// <summary>
        /// ★ 两步让行实现：
        /// 
        /// 第一步：如果不在格中心 → PendingMove(格中心, -2) 先回中心
        ///         回中心完成后（NextIndex=-2），读取 _yieldTargetByRobot 执行第二步。
        /// 
        /// 第二步：PendingMove(让行格中心, -1) 侧移到让行格。
        ///         侧移完成后（NextIndex=-1），触发延迟重规划。
        /// 
        /// 如果已在格中心附近 → 跳过第一步，直接侧移。
        /// 
        /// 让行格选择：在当前行进方向的垂直方向上找一个可通行的相邻格。
        /// </summary>
        private bool TryBeginYieldMove(
            Guid robotId, GridPosition currentCell, GridPosition nextCell,
            IReadOnlyDictionary<Guid, RobotWorldState> worldStates,
            IReadOnlyDictionary<Guid, IRobot> robots)
        {
            if (!robots.TryGetValue(robotId, out var robot))
                return false;
            if (!worldStates.TryGetValue(robotId, out var ws))
                return false;

            // 寻找垂直方向上的可用让行格
            if (!TryFindYieldCell(robotId, currentCell, nextCell, out var yieldCell))
                return false; // 找不到让行格 → 无法让行

            // 释放旧锁，重新锁定当前格和让行格
            ReleaseAllLocks(robotId);
            if (!TryLockCell(robotId, currentCell) || !TryLockCell(robotId, yieldCell))
                return false;

            var cellCenter = GridCenter(currentCell);
            double distToCenter = Distance(ws.Pose, cellCenter);

            if (distToCenter > CenterTolerance)
            {
                // 不在中心 → 第一步：先回格中心，记录让行目标供回中心后使用
                _yieldTargetByRobot[robotId] = yieldCell;
                _pendingMoveByRobot[robotId] = new PendingMove(cellCenter, -2);
            }
            else
            {
                // 已在中心 → 直接侧移到让行格
                var target = GridCenter(yieldCell);
                _pendingMoveByRobot[robotId] = new PendingMove(target, -1);
            }

            return true;
        }

        /// <summary>
        /// 在行进方向的垂直方向上寻找一个可用的让行格子。
        /// 
        /// 例如：如果机器人沿行方向移动（dr≠0），则尝试左右（col±1）的格子。
        ///       如果沿列方向移动（dc≠0），则尝试上下（row±1）的格子。
        /// 
        /// 候选格必须满足：可通行 + 非动态障碍 + 无其他机器人 + 未被他人锁定。
        /// </summary>
        private bool TryFindYieldCell(Guid robotId, GridPosition currentCell, GridPosition nextCell,
            out GridPosition yieldCell)
        {
            yieldCell = default;

            // 计算行进方向
            int dr = nextCell.Row - currentCell.Row;
            int dc = nextCell.Col - currentCell.Col;

            var candidates = new List<GridPosition>();

            if (dr != 0)
            {
                // 沿行方向走 → 尝试左右两侧
                candidates.Add(new GridPosition(currentCell.Row, currentCell.Col - 1));
                candidates.Add(new GridPosition(currentCell.Row, currentCell.Col + 1));
            }
            else if (dc != 0)
            {
                // 沿列方向走 → 尝试上下两侧
                candidates.Add(new GridPosition(currentCell.Row - 1, currentCell.Col));
                candidates.Add(new GridPosition(currentCell.Row + 1, currentCell.Col));
            }

            foreach (var cell in candidates)
            {
                if (!_map.IsWalkable(cell)) continue; // 不可通行
                if (_blockedCellsSnapshot.Contains(cell)) continue; // 动态障碍
                if (IsCellOccupiedByOtherRobot(cell, robotId)) continue; // 有其他机器人
                if (_cellLocks.TryGetValue(cell, out var owner) && owner != robotId)
                    continue; // 被他人锁定

                yieldCell = cell;
                return true;
            }

            return false; // 两侧都不可用
        }
    }
}