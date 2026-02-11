using RCS.Core.Rcs;
using RCS.Core.Robot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace RCS.UI.Controllers
{
    /// <summary>
    /// 右侧面板控制器：负责机器人列表和状态面板的刷新
    /// - 机器人 ID 列表（增量更新，避免闪烁）
    /// - 选中机器人的详细状态面板
    /// - 速度/加速度标签刷新
    /// - 仿真指标显示
    /// </summary>
    public class RobotPanelController
    {
        private readonly UIStateManager _state;
        private readonly ListView _lvRobotIds;
        private readonly ListView _lvRobotStatus;
        private readonly Label _lblSelectedRobotId;
        private readonly Label _lblSpeedValue;
        private readonly Label _lblAccValue;
        private readonly Label _lblThroughput;
        private readonly RadioButton _rdoManual;
        private readonly RadioButton _rdoAuto;
        private readonly RcsSimulationLoop _simLoop;

        public RobotPanelController(
            UIStateManager state,
            ListView lvRobotIds,
            ListView lvRobotStatus,
            Label lblSelectedRobotId,
            Label lblSpeedValue,
            Label lblAccValue,
            Label lblThroughput,
            RadioButton rdoManual,
            RadioButton rdoAuto,
            RcsSimulationLoop simLoop)
        {
            _state = state;
            _lvRobotIds = lvRobotIds;
            _lvRobotStatus = lvRobotStatus;
            _lblSelectedRobotId = lblSelectedRobotId;
            _lblSpeedValue = lblSpeedValue;
            _lblAccValue = lblAccValue;
            _lblThroughput = lblThroughput;
            _rdoManual = rdoManual;
            _rdoAuto = rdoAuto;
            _simLoop = simLoop;
        }

        /// <summary>更新仿真循环引用（Load 后才创建）</summary>
        public RcsSimulationLoop SimLoop { set => SetSimLoop(value); }

        private RcsSimulationLoop _simLoopRef;
        private void SetSimLoop(RcsSimulationLoop loop) => _simLoopRef = loop;

        /// <summary>
        /// 绑定机器人列表选中事件
        /// </summary>
        public void BindEvents()
        {
            if (_lvRobotIds != null)
                _lvRobotIds.SelectedIndexChanged += OnRobotListSelectionChanged;
        }

        /// <summary>
        /// 机器人列表选中变化：切换当前控制机器人
        /// </summary>
        private void OnRobotListSelectionChanged(object sender, EventArgs e)
        {
            if (_lvRobotIds.SelectedItems.Count == 0)
                return;

            if (_lvRobotIds.SelectedItems[0].Tag is Guid id)
            {
                _state.SelectedRobotId = id;
                UpdateRightSideRobotPanel();

                if (_state.Rcs.TryGetWorldState(id, out var ws))
                {
                    _rdoManual.Checked = ws.Mode == ControlMode.Manual;
                    _rdoAuto.Checked = ws.Mode == ControlMode.Auto;
                }
            }
        }

        /// <summary>
        /// 刷新速度/加速度标签
        /// </summary>
        public void UpdateSpeedAndAccLabels()
        {
            var rcs = _state.Rcs;

            _lblSpeedValue.Text = $"{rcs.SpeedLimit:F2} m/s";

            if (!_state.TryGetSelectedRobot(out var robot))
            {
                _lblAccValue.Text = "—";
                return;
            }

            _lblAccValue.Text = $"{robot.CurrentAcceleration:F2} m/s²";
        }

        /// <summary>
        /// 增量刷新机器人 ID 列表
        /// </summary>
        public void UpdateRobotIdList()
        {
            if (_lvRobotIds == null) return;

            var traffic = _state.Rcs.Traffic;

            _lvRobotIds.BeginUpdate();
            try
            {
                var existingItems = new Dictionary<Guid, ListViewItem>();
                foreach (ListViewItem item in _lvRobotIds.Items)
                {
                    if (item.Tag is Guid id)
                        existingItems[id] = item;
                }

                foreach (var r in _state.LatestRobots)
                {
                    var displayName = _state.GetOrCreateRobotDisplayName(r.RobotId);
                    var tasksText = traffic.GetCompletedTasks(r.RobotId).ToString();

                    if (!existingItems.TryGetValue(r.RobotId, out var item))
                    {
                        item = new ListViewItem(displayName) { Tag = r.RobotId };
                        item.SubItems.Add(tasksText);
                        _lvRobotIds.Items.Add(item);
                    }
                    else
                    {
                        if (item.Text != displayName)
                            item.Text = displayName;

                        // 更新已完成列
                        if (item.SubItems.Count > 1)
                            item.SubItems[1].Text = tasksText;
                        else
                            item.SubItems.Add(tasksText);

                        existingItems.Remove(r.RobotId);
                    }

                    item.Selected = _state.SelectedRobotId.HasValue && r.RobotId == _state.SelectedRobotId.Value;
                }

                foreach (var kv in existingItems)
                    _lvRobotIds.Items.Remove(kv.Value);
            }
            finally
            {
                _lvRobotIds.EndUpdate();
            }

            UpdateThroughputLabel();
        }

        /// <summary>
        /// 刷新产能统计标签
        /// </summary>
        public void UpdateThroughputLabel()
        {
            if (_lblThroughput == null) return;

            var traffic = _state.Rcs.Traffic;
            int total = traffic.TotalCompletedTasks;
            double perHour = traffic.ThroughputPerHour;
            var elapsed = traffic.StatsElapsed;

            _lblThroughput.Text = $"总产能: {total} 任务 | {perHour:F1} 任务/小时 | 运行 {elapsed.Minutes}分{elapsed.Seconds}秒";
        }

        /// <summary>
        /// 刷新右侧状态面板（选中机器人的坐标/速度/任务/仿真指标）
        /// </summary>
        public void UpdateRightSideRobotPanel()
        {
            if (_lblSelectedRobotId == null || _lvRobotStatus == null)
                return;

            _lvRobotStatus.BeginUpdate();
            try
            {
                var latestRobots = _state.LatestRobots;

                if (latestRobots == null || latestRobots.Count == 0)
                {
                    _lblSelectedRobotId.Text = "无";
                    _lvRobotStatus.Items.Clear();
                    return;
                }

                if (!_state.SelectedRobotId.HasValue)
                    _state.SelectedRobotId = latestRobots[0].RobotId;

                _lblSelectedRobotId.Text = _state.GetOrCreateRobotDisplayName(_state.SelectedRobotId.Value);

                var state = latestRobots.FirstOrDefault(x => x.RobotId == _state.SelectedRobotId.Value);
                if (state == null)
                {
                    _lvRobotStatus.Items.Clear();
                    return;
                }

                var pose = state.Pose;

                string dirText;
                double norm = UIStateManager.NormalizeAngle(pose.Theta);
                if (Math.Cos(norm) > 0.707) dirText = "向右";
                else if (Math.Cos(norm) < -0.707) dirText = "向左";
                else if (Math.Sin(norm) < -0.707) dirText = "向下";
                else dirText = "向上";

                string posText = $"({pose.X:F3}, {pose.Y:F3}) m";
                string cmdText = GetCurrentCommandShortText(state.RobotId);

                UpsertRow("坐标", posText);
                UpsertRow("朝向", dirText);
                UpsertRow("当前速度", $"{state.CurrentSpeed:F2} m/s");

                if (_state.Rcs.TryGetRobot(state.RobotId, out var robot))
                    UpsertRow("当前加速度", $"{robot.CurrentAcceleration:F2} m/s²");

                UpsertRow("当前命令", cmdText);
                UpsertRow("状态", UIStateManager.GetRunStateText(state.State));

                var loop = _simLoopRef ?? _simLoop;
                if (loop != null)
                {
                    UpsertRow("频率 Hz", $"{loop.TickHz:F1} Hz");
                    UpsertRow("平均 dt", $"{loop.AvgDtMs:F2} ms");
                    UpsertRow("最大 dt", $"{loop.MaxDtMs:F2} ms");
                }

                if (_lvRobotStatus.ClientSize.Width > 0)
                {
                    int w = _lvRobotStatus.ClientSize.Width - _lvRobotStatus.Columns[0].Width - 4;
                    if (w > 50)
                        _lvRobotStatus.Columns[1].Width = w;
                }
            }
            finally
            {
                _lvRobotStatus.EndUpdate();
            }
        }

        /// <summary>
        /// 获取当前命令的简短描述文本
        /// </summary>
        private string GetCurrentCommandShortText(Guid robotId)
        {
            if (!_state.Rcs.TryGetRobot(robotId, out var robot))
                return "无命令";

            var cmd = robot.CurrentCommand;
            if (cmd == null)
                return "无命令";

            if (cmd.Type == RobotCommandType.MoveStraight)
            {
                double done = cmd.ExecutedDistance;
                double total = cmd.TargetDistance;
                if (total <= 1e-9) return "Move 0.0/0.0m";
                return $"Move {done:F1}/{total:F1}m";
            }

            if (cmd.Type == RobotCommandType.Rotate)
            {
                double doneDeg = Math.Abs(cmd.ExecutedAngle) * 180.0 / Math.PI;
                double totalDeg = Math.Abs(cmd.TargetAngle) * 180.0 / Math.PI;
                if (totalDeg <= 1e-9) return "Rotate 0.0/0.0°";
                return $"Rotate {doneDeg:F1}/{totalDeg:F1}°";
            }

            return "无命令";
        }

        /// <summary>
        /// 在 lvRobotStatus 中插入或更新一行
        /// </summary>
        private void UpsertRow(string key, string value)
        {
            foreach (ListViewItem item in _lvRobotStatus.Items)
            {
                if (string.Equals(item.Text, key, StringComparison.Ordinal))
                {
                    if (item.SubItems.Count < 2)
                        item.SubItems.Add(value);
                    else
                        item.SubItems[1].Text = value;
                    return;
                }
            }

            var newItem = new ListViewItem(key);
            newItem.SubItems.Add(value);
            _lvRobotStatus.Items.Add(newItem);
        }
    }
}
