using RCS.Core.Rcs;
using RCS.Core.Rcs.Messages;
using System;
using System.Collections.Generic;

namespace RCS.UI.Controllers
{
    /// <summary>
    /// UI 共享状态管理器：
    /// - 管理当前选中的机器人 ID
    /// - 缓存最新的世界状态快照（来自 Rcs 消息）
    /// - 管理机器人显示名称（robot1、robot2...）
    /// - 提供通用工具方法
    /// </summary>
    public class UIStateManager
    {
        private readonly Rcs _rcs;

        // 第一个机器人 Id（兼容老逻辑）
        private Guid _firstRobotId;

        // 当前 UI 选中的机器人 Id
        private Guid? _selectedRobotId;

        // UI 线程缓存的最新世界状态快照
        private IReadOnlyList<RobotWorldStateDto> _latestRobots = Array.Empty<RobotWorldStateDto>();

        // 显示名称映射（Guid -> "robot1" / "robot2" ...）
        private readonly Dictionary<Guid, string> _robotDisplayNames = new();
        private int _nextRobotNumber = 1;

        // 寻路相关 UI 状态
        private bool _pathFindingStarted;

        /// <summary>当世界状态更新时触发（UI 线程）</summary>
        public event Action WorldStateUpdated;

        /// <summary>当选中的机器人改变时触发</summary>
        public event Action SelectedRobotChanged;

        public UIStateManager(Rcs rcs)
        {
            _rcs = rcs;
        }

        /// <summary>Rcs 引用（供控制器访问）</summary>
        public Rcs Rcs => _rcs;

        /// <summary>最新的世界状态快照</summary>
        public IReadOnlyList<RobotWorldStateDto> LatestRobots => _latestRobots;

        /// <summary>是否已发起寻路（收到一次状态后清空目标高亮）</summary>
        public bool PathFindingStarted
        {
            get => _pathFindingStarted;
            set => _pathFindingStarted = value;
        }

        /// <summary>第一个机器人 Id（兼容老逻辑）</summary>
        public Guid FirstRobotId
        {
            get => _firstRobotId;
            set => _firstRobotId = value;
        }

        /// <summary>当前 UI 选中的机器人 Id</summary>
        public Guid? SelectedRobotId
        {
            get => _selectedRobotId;
            set
            {
                if (_selectedRobotId != value)
                {
                    _selectedRobotId = value;
                    SelectedRobotChanged?.Invoke();
                }
            }
        }

        /// <summary>
        /// 当前要控制的机器人 Id：
        /// 1) 优先用 UI 选中的 _selectedRobotId
        /// 2) 若没选中，则回退到第一个机器人
        /// 3) 都不存在返回 null
        /// </summary>
        public Guid? CurrentRobotId
        {
            get
            {
                if (_selectedRobotId.HasValue)
                    return _selectedRobotId.Value;

                if (_firstRobotId != Guid.Empty)
                    return _firstRobotId;

                return null;
            }
        }

        /// <summary>
        /// 注册一个新机器人 Id 的显示名（第一次见到时分配）
        /// </summary>
        public string GetOrCreateRobotDisplayName(Guid robotId)
        {
            if (_robotDisplayNames.TryGetValue(robotId, out var name))
                return name;

            name = "robot" + _nextRobotNumber;
            _nextRobotNumber++;
            _robotDisplayNames[robotId] = name;
            return name;
        }

        /// <summary>
        /// 删除机器人的显示名
        /// </summary>
        public void RemoveRobotDisplayName(Guid robotId)
        {
            _robotDisplayNames.Remove(robotId);
        }

        /// <summary>
        /// 处理 Rcs 发布的消息：缓存世界状态快照并通知 UI 更新
        /// </summary>
        public void HandleRcsMessage(WorldStateSnapshotMessage snapshot)
        {
            _latestRobots = snapshot.Robots;
            WorldStateUpdated?.Invoke();
        }

        /// <summary>
        /// 根据 CurrentRobotId 获取 Robot 执行对象
        /// </summary>
        public bool TryGetSelectedRobot(out Core.Robot.IRobot robot)
        {
            robot = null;
            if (CurrentRobotId is not Guid id)
                return false;
            return _rcs.TryGetRobot(id, out robot);
        }

        /// <summary>角度标准化到 (-π, π)</summary>
        public static double NormalizeAngle(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle < -Math.PI) angle += 2 * Math.PI;
            return angle;
        }

        /// <summary>运行状态枚举转中文显示</summary>
        public static string GetRunStateText(RobotRunState state)
        {
            return state switch
            {
                RobotRunState.Idle => "空闲",
                RobotRunState.Running => "运行中",
                RobotRunState.Paused => "暂停",
                RobotRunState.Error => "错误",
                _ => state.ToString()
            };
        }
    }
}
