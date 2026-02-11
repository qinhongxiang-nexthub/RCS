using RCS.Core.Map;
using RCS.Core.PathPlaning;
using RCS.Core.Rcs;
using RCS.Core.Rcs.Messages;
using RCS.UI.Controllers;
using RCS.Universal;
using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace RCS
{
    /// <summary>
    /// MainForm：UI 层的"总控入口"（薄协调层）。
    ///
    /// 三条主线协作：
    /// 【A. 仿真线】RcsSimulationLoop -> _rcs.Update(dt) -> 发布消息到 _bus
    /// 【B. 消息线】_bus.MessagePublished -> UIStateManager 缓存状态 -> 更新画布数据
    /// 【C. UI 渲染线】_renderTimer Tick -> 画布重绘 + 面板刷新
    ///
    /// 具体逻辑委托给三个控制器：
    /// - UIStateManager：共享状态管理（选中机器人、世界快照、显示名）
    /// - CanvasController：画布交互（平移/缩放/障碍/目标选点）
    /// - RobotPanelController：右侧面板（机器人列表、状态面板、标签）
    /// </summary>
    public partial class MainForm : Form
    {
        // ============================================================
        // 0. 核心对象与控制器
        // ============================================================

        private Map _map;
        private Rcs _rcs;
        private IRcsMessageBus _bus;
        private RcsSimulationLoop _simLoop;
        private RcsConfig _config;
        private CoordinateTransformer _transformer;
        private System.Windows.Forms.Timer _renderTimer;

        // 控制器
        private UIStateManager _state;
        private CanvasController _canvasCtrl;
        private RobotPanelController _panelCtrl;

        // 键盘防重复状态
        private bool _isATransitionDown;
        private bool _isDTransitionDown;

        // ============================================================
        // 1. 工具方法
        // ============================================================

        private static void EnableListViewDoubleBuffering(ListView listView)
        {
            if (listView == null) return;
            typeof(Control)
                .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(listView, true, null);
        }

        // ============================================================
        // 2. 生命周期：构造、Load、Closing
        // ============================================================

        public MainForm()
        {
            InitializeComponent();
            Text = "RCS-秦鸿翔";

            EnableListViewDoubleBuffering(lvRobotIds);
            EnableListViewDoubleBuffering(lvRobotStatus);

            KeyPreview = true;
            KeyUp += MainForm_KeyUp;

            // 1) 初始化配置和核心对象
            _config = new RcsConfig();
            _map = new Map(_config.DefaultMapRows, _config.DefaultMapCols);
            _bus = new InMemoryRcsMessageBus();
            _rcs = new Rcs(_map, _bus, _config);
            _transformer = new CoordinateTransformer(_config.CellSizeMeters);

            // 2) 初始化状态管理器
            _state = new UIStateManager(_rcs);

            // 3) 画布绑定数据
            skiaCanvas.Map = _map;
            skiaCanvas.Transformer = _transformer;
            skiaCanvas.Robots = _state.LatestRobots;

            // 5) 初始化画布控制器
            _canvasCtrl = new CanvasController(skiaCanvas, _transformer, _map, _state);
            _canvasCtrl.UpdateCanvasTransform();
            _canvasCtrl.BindEvents();

            // 画布目标选点 -> 设置机器人目标
            _canvasCtrl.TargetCellSet += (robotId, target) =>
            {
                _rcs.SetControlMode(robotId, ControlMode.Auto);
                _rcs.Traffic.SetRobotGoal(robotId, target, GetSelectedAlgorithm());
            };

            // 6) 初始化面板控制器（simLoop 在 Load 后创建，先传 null）
            _panelCtrl = new RobotPanelController(
                _state, lvRobotIds, lvRobotStatus,
                lblSelectedRobotId, lblSpeedValue, lblAccValue,
                lblThroughput, rdoManual, rdoAuto, null);
            _panelCtrl.BindEvents();

            // 7) Load 后启动仿真
            Load += MainForm_Load;

            // 8) 初始化标签显示
            _panelCtrl.UpdateSpeedAndAccLabels();
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            _bus.MessagePublished += OnRcsMessage;
            _simLoop = new RcsSimulationLoop(_rcs);
            _panelCtrl.SimLoop = _simLoop;
            StartRenderTimer();

            if (cmbPathAlgo != null && cmbPathAlgo.Items.Count > 0)
                cmbPathAlgo.SelectedIndex = 0;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _simLoop?.Dispose();
            (_bus as IDisposable)?.Dispose();
            base.OnFormClosing(e);
        }

        // ============================================================
        // 3. Render Timer
        // ============================================================

        private void StartRenderTimer()
        {
            _renderTimer = new System.Windows.Forms.Timer { Interval = _config.RenderIntervalMs };
            _renderTimer.Tick += (s, ev) =>
            {
                skiaCanvas.Invalidate();
                _panelCtrl.UpdateSpeedAndAccLabels();
                _panelCtrl.UpdateRightSideRobotPanel();
                _panelCtrl.UpdateRobotIdList();
            };
            _renderTimer.Start();
        }

        // ============================================================
        // 4. RCS 消息回调
        // ============================================================

        private void OnRcsMessage(RcsMessage msg)
        {
            if (msg.Type != RcsMessageType.WorldStateUpdated)
                return;

            BeginInvoke(new Action(() =>
            {
                var snapshot = (WorldStateSnapshotMessage)msg.Payload;

                _state.HandleRcsMessage(snapshot);

                skiaCanvas.Robots = _state.LatestRobots;
                skiaCanvas.PathsByRobot = _rcs.Traffic.ActivePathsByRobot;

                if (_state.PathFindingStarted && _canvasCtrl.PendingTargetCell != null)
                {
                    _state.PathFindingStarted = false;
                    _canvasCtrl.PendingTargetCell = null;
                    skiaCanvas.TargetCell = null;
                }
            }));
        }

        // ============================================================
        // 5. 机器人管理（按钮事件）
        // ============================================================

        private void btnAddRobot_Click(object sender, EventArgs e)
        {
            if (!double.TryParse(txtRobotX.Text, out double x) ||
                !double.TryParse(txtRobotY.Text, out double y))
            {
                MessageBox.Show("请输入合法的 X/Y 坐标（米）");
                return;
            }

            if (!IsInMapRange(x, y))
            {
                MessageBox.Show("坐标超出地图范围");
                return;
            }

            var id = _rcs.AddRobot(new WorldPosition(x, y, 0.0));
            _state.SelectedRobotId = id;
            _state.GetOrCreateRobotDisplayName(id);

            _panelCtrl.UpdateRobotIdList();
            _panelCtrl.UpdateRightSideRobotPanel();
        }

        private void btnBatchAddRobots_Click(object sender, EventArgs e)
        {
            if (!int.TryParse(txtBatchCount.Text, out int total) || total <= 0)
            {
                MessageBox.Show("请输入一个正整数");
                return;
            }

            double cellSize = _config.CellSizeMeters;
            int mapRows = _map.Rows;
            int mapCols = _map.Cols;
            int maxSlots = mapRows * mapCols;

            if (total > maxSlots)
            {
                MessageBox.Show($"地图最多容纳 {maxSlots} 个机器人");
                return;
            }

            // 计算均匀分布的行列数
            int gridCols = (int)Math.Ceiling(Math.Sqrt((double)total * mapCols / mapRows));
            int gridRows = (int)Math.Ceiling((double)total / gridCols);

            double spacingC = (double)mapCols / gridCols;
            double spacingR = (double)mapRows / gridRows;

            Guid lastId = Guid.Empty;
            int count = 0;

            for (int i = 0; i < gridRows && count < total; i++)
            {
                for (int j = 0; j < gridCols && count < total; j++)
                {
                    double col = (j + 0.5) * spacingC;
                    double row = (i + 0.5) * spacingR;

                    double x = col * cellSize;
                    double y = row * cellSize;

                    var id = _rcs.AddRobot(new WorldPosition(x, y, 0.0));
                    _state.GetOrCreateRobotDisplayName(id);
                    lastId = id;
                    count++;
                }
            }

            if (lastId != Guid.Empty)
                _state.SelectedRobotId = lastId;

            _panelCtrl.UpdateRobotIdList();
            _panelCtrl.UpdateRightSideRobotPanel();
            MessageBox.Show($"已添加 {count} 个机器人");
        }

        private void btnRemoveRobot_Click(object sender, EventArgs e)
        {
            if (_state.CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人");
                return;
            }

            var id = _state.CurrentRobotId.Value;
            _rcs.RemoveRobot(id);
            _state.RemoveRobotDisplayName(id);

            var next = _rcs.GetRobotIds().FirstOrDefault();
            _state.SelectedRobotId = next == Guid.Empty ? null : (Guid?)next;

            _panelCtrl.UpdateRobotIdList();
            _panelCtrl.UpdateRightSideRobotPanel();
        }

        private bool IsInMapRange(double x, double y)
        {
            if (_map == null) return false;
            double cellSize = _transformer.CellSizeMeters;
            double maxX = _map.Cols * cellSize;
            double maxY = _map.Rows * cellSize;
            return x >= 0 && x < maxX && y >= 0 && y < maxY;
        }

        // ============================================================
        // 6. 速度/加速度/启动（按钮事件）
        // ============================================================

        private void btnSpeedMinus_Click(object sender, EventArgs e)
        {
            _rcs.SpeedLimit = Math.Max(0.0, _rcs.SpeedLimit - _config.SpeedStep);
            _panelCtrl.UpdateSpeedAndAccLabels();
        }

        private void btnSpeedPlus_Click(object sender, EventArgs e)
        {
            _rcs.SpeedLimit = Math.Min(_config.MaxSpeedCap, _rcs.SpeedLimit + _config.SpeedStep);
            _panelCtrl.UpdateSpeedAndAccLabels();
        }

        private void btnAccMinus_Click(object sender, EventArgs e)
        {
            if (_state.CurrentRobotId is not Guid id) return;
            _rcs.AdjustRobotAcceleration(id, -_config.AccStep);
            _panelCtrl.UpdateSpeedAndAccLabels();
        }

        private void btnAccPlus_Click(object sender, EventArgs e)
        {
            if (_state.CurrentRobotId is not Guid id) return;
            _rcs.AdjustRobotAcceleration(id, _config.AccStep);
            _panelCtrl.UpdateSpeedAndAccLabels();
        }

        private void btnStartAll_Click(object sender, EventArgs e)
        {
            _simLoop?.Resume();
            _rcs.StartAllRobots(_config.DefaultAcceleration);
        }

        // ============================================================
        // 7. 手动控制（按钮事件）
        // ============================================================

        private void btnManualForward_Click(object sender, EventArgs e)
        {
            if (_state.CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人");
                return;
            }

            if (!double.TryParse(txtForwardDistance.Text, out double distance) || distance <= 0)
            {
                MessageBox.Show("请输入合法的前进距离（米）");
                return;
            }

            _rcs.ManualControl(_state.CurrentRobotId.Value,
                new ManualCommandWithParam { Command = ManualCommand.Forward, Value = distance });
        }

        private void btnManualTurnLeft_Click(object sender, EventArgs e)
        {
            if (_state.CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人");
                return;
            }

            if (!double.TryParse(txtTurnAngleDegrees.Text, out double angleDeg) || angleDeg <= 0)
            {
                MessageBox.Show("请输入合法的转向角度（度）");
                return;
            }

            _rcs.ManualControl(_state.CurrentRobotId.Value,
                new ManualCommandWithParam { Command = ManualCommand.TurnLeft, Value = angleDeg * Math.PI / 180.0 });
        }

        private void btnManualTurnRight_Click(object sender, EventArgs e)
        {
            if (_state.CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人");
                return;
            }

            if (!double.TryParse(txtTurnAngleDegrees.Text, out double angleDeg) || angleDeg <= 0)
            {
                MessageBox.Show("请输入合法的转向角度（度）");
                return;
            }

            _rcs.ManualControl(_state.CurrentRobotId.Value,
                new ManualCommandWithParam { Command = ManualCommand.TurnRight, Value = angleDeg * Math.PI / 180.0 });
        }

        // ============================================================
        // 8. 自动任务（按钮事件）
        // ============================================================

        private void btnSerpentine_Click(object sender, EventArgs e)
        {
            if (_state.CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人。");
                return;
            }

            _rcs.SetControlMode(_state.CurrentRobotId.Value, ControlMode.Auto);
            _rcs.SerpentineMove(_state.CurrentRobotId.Value);
        }

        private void btnAStar_Click(object sender, EventArgs e)
        {
            _state.PathFindingStarted = true;

            if (_state.CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人。");
                return;
            }

            if (_canvasCtrl.PendingTargetCell == null)
            {
                MessageBox.Show("请先在地图上右键选择一个目标点。");
                return;
            }

            _rcs.SetPathFindingTarget(_canvasCtrl.PendingTargetCell.Value);
            _rcs.RequestAutoTask(_state.CurrentRobotId.Value, RcsTaskType.AStarPathFinding);
        }

        private void btnDijkstra_Click(object sender, EventArgs e)
        {
            _state.PathFindingStarted = true;

            if (_state.CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人。");
                return;
            }

            if (_canvasCtrl.PendingTargetCell == null)
            {
                MessageBox.Show("请先在地图上右键选择一个目标点。");
                return;
            }

            _rcs.SetPathFindingTarget(_canvasCtrl.PendingTargetCell.Value);
            _rcs.RequestAutoTask(_state.CurrentRobotId.Value, RcsTaskType.DijkstraPathFinding);
        }

        private void btnRandomMove_Click(object sender, EventArgs e)
        {
            _state.PathFindingStarted = true;
            _rcs.StartRandomMoveAll(GetSelectedAlgorithm());
        }

        private PathAlgorithm GetSelectedAlgorithm()
        {
            if (cmbPathAlgo?.SelectedItem is string text &&
                string.Equals(text, "Dijkstra", StringComparison.OrdinalIgnoreCase))
                return PathAlgorithm.Dijkstra;
            return PathAlgorithm.AStar;
        }

        // ============================================================
        // 9. 模式切换（单选按钮事件）
        // ============================================================

        private void rdoManual_CheckedChanged(object sender, EventArgs e)
        {
            if (!rdoManual.Checked) return;
            if (_state.CurrentRobotId is not Guid id) return;
            _rcs.SetControlMode(id, ControlMode.Manual);
        }

        private void rdoAuto_CheckedChanged(object sender, EventArgs e)
        {
            if (!rdoAuto.Checked) return;
            if (_state.CurrentRobotId is not Guid id) return;
            _rcs.SetControlMode(id, ControlMode.Auto);
        }

        // ============================================================
        // 10. 障碍编辑 / 视图重置
        // ============================================================

        private void btnObstacleMode_Click(object sender, EventArgs e)
        {
            bool isOn = _canvasCtrl.ToggleObstacleEditMode();
            btnObstacleMode.Text = isOn ? "设置障碍：开" : "设置障碍：关";
        }

        private void btnReset_Click(object sender, EventArgs e)
        {
            _canvasCtrl.ResetTransform();
        }

        // ============================================================
        // 11. 键盘控制
        // ============================================================

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_state.CurrentRobotId == null)
                return base.ProcessCmdKey(ref msg, keyData);

            var robotId = _state.CurrentRobotId.Value;
            const int WM_KEYDOWN = 0x0100;
            var key = keyData & Keys.KeyCode;

            if (key == Keys.W && msg.Msg == WM_KEYDOWN)
            {
                _rcs.ManualControl(robotId, ManualCommand.Forward);
                return true;
            }

            if (key == Keys.A && msg.Msg == WM_KEYDOWN)
            {
                if (!_isATransitionDown)
                {
                    _isATransitionDown = true;
                    _rcs.ManualControl(robotId, ManualCommand.TurnLeft);
                }
                return true;
            }

            if (key == Keys.D && msg.Msg == WM_KEYDOWN)
            {
                if (!_isDTransitionDown)
                {
                    _isDTransitionDown = true;
                    _rcs.ManualControl(robotId, ManualCommand.TurnRight);
                }
                return true;
            }

            if (key == Keys.Space && msg.Msg == WM_KEYDOWN)
            {
                _rcs.PauseAllRobots();
                _simLoop?.Pause();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void MainForm_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.A) _isATransitionDown = false;
            if (e.KeyCode == Keys.D) _isDTransitionDown = false;
        }
    }
}
