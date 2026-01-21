using RCS.Core.Map;
using RCS.Core.Rcs;
using RCS.Core.Rcs.Messages;
using RCS.Universal;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace RCS
{
    public partial class MainForm : Form
    {
        // 地图对象
        private Map _map;

        // RCS 核心调度对象
        private Rcs _rcs;

        // 为兼容老逻辑：最开始创建的第一个机器人 Id
        private Guid _robotId;

        // 当前选中的机器人 Id（可能为空）
        private Guid? _selectedRobotId;

        // RCS 消息总线
        private IRcsMessageBus _bus;

        // 仿真循环（后台线程定时调用 Rcs.Step）
        private RcsSimulationLoop _simLoop;

        // 坐标变换（世界坐标 <-> 屏幕坐标）
        private CoordinateTransformer _transformer = new();

        // UI 渲染定时器（30 FPS 左右）
        private System.Windows.Forms.Timer _renderTimer;

        // ========== 画布平移相关 ==========
        // 是否正在拖动画布
        private bool _isPanning = false;
        // 上一次鼠标位置
        private System.Drawing.Point _lastMousePoint;

        // 键盘状态，用于防止 A/D 长按时重复下发转向指令
        private bool _isATransitionDown;
        private bool _isDTransitionDown;

        // 标记是否已触发寻路任务（用于寻路结束后清空目标点显示）
        private bool _pathFindingStarted;

        // UI 线程最新缓存的世界状态（所有机器人）
        private IReadOnlyList<RobotWorldStateDto> _latestRobots =
            Array.Empty<RobotWorldStateDto>();

        // 当前右键点击选中的目标网格位置（用于寻路目标）
        private GridPosition? _pendingTargetCell;

        // ========== 机器人显示名相关（robot1 / robot2 / ...） ==========
        // 记录每个机器人 Guid 对应的易读名称
        private readonly Dictionary<Guid, string> _robotDisplayNames = new();
        // 下一个机器人编号
        private int _nextRobotNumber = 1;

        private const double SpeedStep = 0.1;
        private const double AccStep = 0.1;
        private bool _isObstacleEditMode;

        /// <summary>
        /// 根据机器人 ID 获取一个易读名称（如 robot1 / robot2）。若不存在则新建一个并记录。
        /// </summary>
        private string GetOrCreateRobotDisplayName(Guid robotId)
        {
            if (_robotDisplayNames.TryGetValue(robotId, out var name))
                return name;

            name = "robot" + _nextRobotNumber;
            _nextRobotNumber++;

            _robotDisplayNames[robotId] = name;
            return name;
        }

        /// <summary>
        /// 当前要控制的机器人 Id：
        /// 1. 优先用 _selectedRobotId（UI 选中的机器人）
        /// 2. 若为空，则退回最早创建的 _robotId
        /// 3. 若都没有，则返回 null
        /// </summary>
        private Guid? CurrentRobotId
        {
            get
            {
                if (_selectedRobotId.HasValue)
                    return _selectedRobotId.Value;

                if (_robotId != Guid.Empty)
                    return _robotId;

                return null;
            }
        }

        public MainForm()
        {
            InitializeComponent();
            Text = "RCS-3.6.3-秦鸿翔";

            EnableListViewDoubleBuffering(lvRobotIds);
            EnableListViewDoubleBuffering(lvRobotStatus);

            // 使窗体接收键盘事件（避免子控件抢焦点）
            KeyPreview = true;
            KeyUp += MainForm_KeyUp;

            // 初始化地图（30x30 格）
            _map = new Map(30, 30);

            // 初始化总线和 RCS 核心
            _bus = new InMemoryRcsMessageBus();
            _rcs = new Rcs(_map, _bus);

            // 添加一个默认机器人，并记录其 Id
            _robotId = _rcs.AddRobot(new WorldPosition(0.275, 0.275, 0));
            _selectedRobotId = _robotId;

            // 为第一个机器人生成显示名
            _ = GetOrCreateRobotDisplayName(_robotId);

            // 将地图和变换器绑定到 Skia 画布控件
            skiaCanvas.Map = _map;
            skiaCanvas.Transformer = _transformer;
            skiaCanvas.Robots = _latestRobots;

            // 初始自适应缩放
            UpdateCanvasTransform();
            skiaCanvas.SizeChanged += (s, e) =>
            {
                UpdateCanvasTransform();
                skiaCanvas.Invalidate();
            };

            // 注册 Skia 画布的鼠标事件（用于平移 / 缩放 / 设置寻路目标点）
            skiaCanvas.MouseDown += SkiaCanvas_MouseDown;
            skiaCanvas.MouseMove += SkiaCanvas_MouseMove;
            skiaCanvas.MouseUp += SkiaCanvas_MouseUp;
            skiaCanvas.MouseWheel += SkiaCanvas_MouseWheel;

            // 让画布获得焦点，能接收滚轮等事件
            skiaCanvas.Focus();

            // 在窗体 Load 后再启动仿真（避免构造期启动线程）
            Load += Form1_Load;

            // 机器人列表（左侧或右侧）单击选中事件
            if (lvRobotIds != null)
            {
                lvRobotIds.SelectedIndexChanged += LvRobotIds_SelectedIndexChanged;
            }

            // 初始化速度/加速度标签显示
            UpdateSpeedAndAccLabels();
        }

        /// <summary>
        /// 窗体 Load 事件：订阅消息、启动仿真循环和 UI 渲染定时器
        /// </summary>
        private void Form1_Load(object sender, EventArgs e)
        {
            // 订阅 RCS 消息
            _bus.MessagePublished += OnRcsMessage;

            // 启动后台仿真循环（例如 100Hz）
            _simLoop = new RcsSimulationLoop(_rcs);

            // UI 渲染定时器：约 15 FPS
            _renderTimer = new System.Windows.Forms.Timer
            {
                Interval = 33
            };
            _renderTimer.Tick += (s, ev) =>
            {
                // 触发 Skia 重绘
                skiaCanvas.Invalidate();

                // 更新速度/加速度标签
                UpdateSpeedAndAccLabels();

                // 右侧机器人状态面板刷新
                UpdateRightSideRobotPanel();
                UpdateRobotIdList();
            };
            _renderTimer.Start();
        }

        // ================== 机器人管理（新增/删除） ==================

        /// <summary>
        /// “添加机器人”按钮点击：从文本框读取坐标，在地图中添加一个机器人。
        /// </summary>
        private void btnAddRobot_Click(object sender, EventArgs e)
        {
            if (_rcs == null)
                return;

            // 从文本框中解析 X/Y 坐标（米）
            if (!double.TryParse(txtRobotX.Text, out double x) ||
                !double.TryParse(txtRobotY.Text, out double y))
            {
                MessageBox.Show("请输入合法的 X/Y 坐标（米）");
                return;
            }

            // 检查坐标是否在地图范围内
            if (!IsInMapRange(x, y))
            {
                MessageBox.Show("坐标超出地图范围");
                return;
            }

            // 在指定位置添加机器人
            var id = _rcs.AddRobot(new WorldPosition(x, y, 0.0));
            _selectedRobotId = id;

            // 生成一个易读名称（robotN）
            _ = GetOrCreateRobotDisplayName(id);

            // 刷新左边机器人列表和右侧状态面板
            UpdateRobotIdList();
            UpdateRightSideRobotPanel();
        }

        /// <summary>
        /// “删除机器人”按钮点击：删除当前选中的机器人。
        /// </summary>
        private void btnRemoveRobot_Click(object sender, EventArgs e)
        {
            if (_rcs == null)
                return;

            if (CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人");
                return;
            }

            var id = CurrentRobotId.Value;

            // 从 RCS 中移除该机器人
            _rcs.RemoveRobot(id);

            // 同步移除显示名映射（编号不用回收，避免重复）
            _robotDisplayNames.Remove(id);

            // 尝试选中另一个已有机器人
            _selectedRobotId = _rcs.Robots.Keys.FirstOrDefault();
            if (_selectedRobotId == Guid.Empty)
                _selectedRobotId = null;

            // 刷新列表和右侧状态
            UpdateRobotIdList();
            UpdateRightSideRobotPanel();
        }

        /// <summary>
        /// 判断给定世界坐标 (x, y) 是否在地图范围内
        /// </summary>
        private bool IsInMapRange(double x, double y)
        {
            if (_map == null)
                return false;

            double cellSize = _transformer.CellSizeMeters;
            double maxX = _map.Cols * cellSize;
            double maxY = _map.Rows * cellSize;

            return x >= 0 && x < maxX && y >= 0 && y < maxY;
        }

        // ================== 控制面板按钮事件：速度 / 加速度 ==================

        private void btnSpeedMinus_Click(object sender, EventArgs e)
        {
            if (!TryGetSelectedRobot(out var robot))
                return;

            robot.CurrentSpeed = Math.Max(0.0, robot.CurrentSpeed - SpeedStep);
            UpdateSpeedAndAccLabels();
        }

        private void btnSpeedPlus_Click(object sender, EventArgs e)
        {
            if (!TryGetSelectedRobot(out var robot))
                return;

            robot.CurrentSpeed = Math.Min(robot.MaxSpeed, robot.CurrentSpeed + SpeedStep);
            UpdateSpeedAndAccLabels();
        }

        private void btnAccMinus_Click(object sender, EventArgs e)
        {
            if (!TryGetSelectedRobot(out var robot))
                return;

            robot.CurrentAcceleration -= AccStep;
            UpdateSpeedAndAccLabels();
        }

        private void btnAccPlus_Click(object sender, EventArgs e)
        {
            if (!TryGetSelectedRobot(out var robot))
                return;

            robot.CurrentAcceleration += AccStep;
            UpdateSpeedAndAccLabels();
        }

        /// <summary>
        /// “前进”按钮：读取 txtForwardDistance 距离，发 Manual Forward 指令
        /// </summary>
        private void btnManualForward_Click(object sender, EventArgs e)
        {
            if (CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人");
                return;
            }

            if (!double.TryParse(txtForwardDistance.Text, out double distance) || distance <= 0)
            {
                MessageBox.Show("请输入合法的前进距离（米）");
                return;
            }

            var cmd = new ManualCommandWithParam
            {
                Command = ManualCommand.Forward,
                Value = distance // 单位：米
            };

            _rcs.ManualControl(CurrentRobotId.Value, cmd);
        }

        /// <summary>
        /// “左转”按钮：读取角度（度），转弧度，发 TurnLeft 指令
        /// </summary>
        private void btnManualTurnLeft_Click(object sender, EventArgs e)
        {
            if (CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人");
                return;
            }

            if (!double.TryParse(txtTurnAngleDegrees.Text, out double angleDeg) || angleDeg <= 0)
            {
                MessageBox.Show("请输入合法的转向角度（度）");
                return;
            }

            double angleRad = angleDeg * Math.PI / 180.0;

            var cmd = new ManualCommandWithParam
            {
                Command = ManualCommand.TurnLeft,
                Value = angleRad
            };

            _rcs.ManualControl(CurrentRobotId.Value, cmd);
        }

        /// <summary>
        /// “右转”按钮：同理，发 TurnRight 指令
        /// </summary>
        private void btnManualTurnRight_Click(object sender, EventArgs e)
        {
            if (CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人");
                return;
            }

            if (!double.TryParse(txtTurnAngleDegrees.Text, out double angleDeg) || angleDeg <= 0)
            {
                MessageBox.Show("请输入合法的转向角度（度）");
                return;
            }

            double angleRad = angleDeg * Math.PI / 180.0;

            var cmd = new ManualCommandWithParam
            {
                Command = ManualCommand.TurnRight,
                Value = angleRad
            };

            _rcs.ManualControl(CurrentRobotId.Value, cmd);
        }

        private void btnStartAll_Click(object sender, EventArgs e)
        {
            _simLoop?.Resume();
            _rcs.StartAllRobots(0.5);
        }

        /// <summary>
        /// 刷新右上角的速度 / 加速度显示标签
        /// </summary>
        private bool TryGetSelectedRobot(out RCS.Core.Robot.Robot robot)
        {
            robot = null;

            if (_rcs == null)
                return false;

            if (CurrentRobotId is not Guid id)
                return false;

            return _rcs.Robots.TryGetValue(id, out robot);
        }

        /// <summary>
        /// 刷新左侧“参数”的速度 / 加速度显示标签（跟随当前选中机器人）
        /// </summary>
        private void UpdateSpeedAndAccLabels()
        {
            if (!TryGetSelectedRobot(out var robot))
            {
                lblSpeedValue.Text = "—";
                lblAccValue.Text = "—";
                return;
            }

            lblSpeedValue.Text = $"{robot.CurrentSpeed:F2} m/s";
            lblAccValue.Text = $"{robot.CurrentAcceleration:F2} m/s²";
        }


        /// <summary>
        /// 根据机器人当前执行的命令生成简短文字描述，用在右侧状态栏
        /// </summary>
        private string GetCurrentCommandShortText(Guid robotId)
        {
            if (_rcs == null)
                return "无命令";

            if (!_rcs.Robots.TryGetValue(robotId, out var robot))
                return "无命令";

            var cmd = robot.CurrentCommand;
            if (cmd == null)
                return "无命令";

            if (cmd.Type == RCS.Core.Robot.RobotCommandType.MoveStraight)
            {
                double done = cmd.ExecutedDistance;
                double total = cmd.TargetDistance;

                if (total <= 1e-9)
                    return "Move 0.0/0.0m";

                return $"Move {done:F1}/{total:F1}m";
            }

            if (cmd.Type == RCS.Core.Robot.RobotCommandType.Rotate)
            {
                double doneDeg = Math.Abs(cmd.ExecutedAngle) * 180.0 / Math.PI;
                double totalDeg = Math.Abs(cmd.TargetAngle) * 180.0 / Math.PI;

                if (totalDeg <= 1e-9)
                    return "Rotate 0.0/0.0°";

                return $"Rotate {doneDeg:F1}/{totalDeg:F1}°";
            }

            return "无命令";
        }

        // ================== 右侧机器人列表 + 状态 ==================

        /// <summary>
        /// 左（或右）侧机器人列表选中项改变：更新当前选中机器人 Id，并刷新右侧状态面板。
        /// </summary>
        /// 
        private static string GetRunStateText(RobotRunState state)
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
        private void LvRobotIds_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (lvRobotIds.SelectedItems.Count == 0)
                return;

            if (lvRobotIds.SelectedItems[0].Tag is Guid id)
            {
                _selectedRobotId = id;
                UpdateRightSideRobotPanel();

                if (_rcs.WorldStates.TryGetValue(id, out var ws))
                {
                    rdoManual.Checked = ws.Mode == ControlMode.Manual;
                    rdoAuto.Checked = ws.Mode == ControlMode.Auto;
                }
            }
        }

        /// <summary>
        /// 刷新“机器人列表”控件中的条目。
        /// 为减少闪烁，这里使用“增量更新”而非 Clear 再重建。
        /// </summary>
        private void UpdateRobotIdList()
        {
            if (lvRobotIds == null)
                return;

            lvRobotIds.BeginUpdate();
            try
            {
                // 1. 建立当前已有的 ListViewItem 索引（key: RobotId, value: item）
                var existingItems = new Dictionary<Guid, ListViewItem>();
                foreach (ListViewItem item in lvRobotIds.Items)
                {
                    if (item.Tag is Guid id)
                    {
                        existingItems[id] = item;
                    }
                }

                // 2. 本次状态中出现的机器人 Id 集合
                var latestIds = new HashSet<Guid>(_latestRobots.Select(r => r.RobotId));

                // 3. 处理新增或更新：对每个机器人，如果列表里没有，则新增；如果已有，更新显示名
                foreach (var r in _latestRobots)
                {
                    var displayName = GetOrCreateRobotDisplayName(r.RobotId);

                    if (!existingItems.TryGetValue(r.RobotId, out var item))
                    {
                        // 新增项
                        item = new ListViewItem(displayName)
                        {
                            Tag = r.RobotId
                        };
                        lvRobotIds.Items.Add(item);
                    }
                    else
                    {
                        // 更新已有项的文本（防止后续重命名需求时文本不同步）
                        if (item.Text != displayName)
                            item.Text = displayName;

                        // 从字典中移除，剩下的就是过期的项
                        existingItems.Remove(r.RobotId);
                    }

                    // 设置选中状态（只选中当前 _selectedRobotId）
                    item.Selected = _selectedRobotId.HasValue && r.RobotId == _selectedRobotId.Value;
                }

                // 4. 删除那些在 latest 中消失的旧项（existingItems 里剩下的）
                foreach (var kv in existingItems)
                {
                    lvRobotIds.Items.Remove(kv.Value);
                }
            }
            finally
            {
                lvRobotIds.EndUpdate();
            }
        }

        /// <summary>
        /// 更新右侧“选中机器人”的详细状态信息
        /// </summary>
        private void UpdateRightSideRobotPanel()
        {
            if (lblSelectedRobotId == null || lvRobotStatus == null)
                return;

            // 用 BeginUpdate/EndUpdate 包裹整个更新周期
            lvRobotStatus.BeginUpdate();
            try
            {
                // 如果还没有收到世界状态，就先不画
                if (_latestRobots == null || _latestRobots.Count == 0)
                {
                    lblSelectedRobotId.Text = "无";
                    lvRobotStatus.Items.Clear();
                    return;
                }

                // 没选中时默认选第一个
                if (!_selectedRobotId.HasValue)
                {
                    _selectedRobotId = _latestRobots[0].RobotId;
                }

                // 右侧顶部显示易读 ID
                lblSelectedRobotId.Text = GetOrCreateRobotDisplayName(_selectedRobotId.Value);

                var state = _latestRobots.FirstOrDefault(x => x.RobotId == _selectedRobotId.Value);
                if (state == null)
                {
                    lvRobotStatus.Items.Clear();
                    return;
                }

                var pose = state.Pose;

                string dirText;
                double norm = NormalizeAngle(pose.Theta);
                if (Math.Cos(norm) > 0.707) dirText = "向右";
                else if (Math.Cos(norm) < -0.707) dirText = "向左";
                else if (Math.Sin(norm) < -0.707) dirText = "向下";
                else dirText = "向上";

                string posText = $"({pose.X:F3}, {pose.Y:F3}) m";

                string taskName = "当前无任务";
                string progressText = "—";

                if (_rcs != null &&
                    _rcs.TaskStatuses.TryGetValue(state.RobotId, out var taskStatus) &&
                    taskStatus.TaskType != RcsTaskType.None)
                {
                    taskName = taskStatus.TaskType switch
                    {
                        RcsTaskType.Serpentine => "蛇形任务",
                        RcsTaskType.DijkstraPathFinding => "Dijkstra寻路任务",
                        RcsTaskType.AStarPathFinding => "A*寻路任务",
                        _ => "任务"
                    };

                    progressText = taskStatus.IsRunning
                        ? $"{taskStatus.ProgressPercent:F1}%"
                        : "100%";
                }

                string cmdText = GetCurrentCommandShortText(state.RobotId);

                UpsertRobotStatusRow("坐标", posText);
                UpsertRobotStatusRow("朝向", dirText);
                UpsertRobotStatusRow("任务", taskName);
                UpsertRobotStatusRow("进度", progressText);
                UpsertRobotStatusRow("当前命令", cmdText);
                UpsertRobotStatusRow("状态", GetRunStateText(state.State));
                if (_simLoop != null)
                {
                    UpsertRobotStatusRow("频率 Hz", $"{_simLoop.TickHz:F1} Hz");
                    UpsertRobotStatusRow("平均 dt", $"{_simLoop.AvgDtMs:F2} ms");
                    UpsertRobotStatusRow("最大 dt", $"{_simLoop.MaxDtMs:F2} ms");
                }


                // 自适应列宽
                if (lvRobotStatus.ClientSize.Width > 0)
                {
                    int w = lvRobotStatus.ClientSize.Width - lvRobotStatus.Columns[0].Width - 4;
                    if (w > 50)
                        lvRobotStatus.Columns[1].Width = w;
                }
            }
            finally
            {
                lvRobotStatus.EndUpdate();
            }
        }

        /// <summary>
        /// 在 lvRobotStatus 中插入或更新一行（key 为第一列，value 为第二列）
        /// </summary>
        private void UpsertRobotStatusRow(string key, string value)
        {
            foreach (ListViewItem item in lvRobotStatus.Items)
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
            lvRobotStatus.Items.Add(newItem);
        }

        // ================== 自动任务按钮（作用于选中机器人） ==================

        /// <summary>
        /// “蛇形任务”按钮点击
        /// </summary>
        private void btnSerpentine_Click(object sender, EventArgs e)
        {
            if (CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人。");
                return;
            }

            // 直接为当前机器人请求蛇形任务，不再依赖全局 _rcs.Mode
            _rcs.RequestAutoTask(CurrentRobotId.Value, RcsTaskType.Serpentine);
        }

        /// <summary>
        /// “A* 寻路”按钮点击
        /// </summary>
        private void btnAStar_Click(object sender, EventArgs e)
        {
            _pathFindingStarted = true;

            if (CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人。");
                return;
            }

            if (_pendingTargetCell == null)
            {
                MessageBox.Show("请先在地图上右键选择一个目标点。");
                return;
            }

            // 不再校验 _rcs.Mode，直接派发自动任务
            _rcs.SetPathFindingTarget(_pendingTargetCell.Value);
            _rcs.RequestAutoTask(CurrentRobotId.Value, RcsTaskType.AStarPathFinding);
        }

        /// <summary>
        /// “Dijkstra 寻路”按钮点击
        /// </summary>
        private void btnDijkstra_Click(object sender, EventArgs e)
        {
            _pathFindingStarted = true;

            if (CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人。");
                return;
            }

            if (_pendingTargetCell == null)
            {
                MessageBox.Show("请先在地图上右键选择一个目标点。");
                return;
            }

            // 不再校验 _rcs.Mode
            _rcs.SetPathFindingTarget(_pendingTargetCell.Value);
            _rcs.RequestAutoTask(CurrentRobotId.Value, RcsTaskType.DijkstraPathFinding);
        }
        private void btnObstacleMode_Click(object sender, EventArgs e)
        {
            _isObstacleEditMode = !_isObstacleEditMode;
            btnObstacleMode.Text = _isObstacleEditMode ? "设置障碍：开" : "设置障碍：关";
            skiaCanvas.Focus();
        }

        /// <summary>
        /// 手动模式单选按钮
        /// </summary>
        private void rdoManual_CheckedChanged(object sender, EventArgs e)
        {
            if (!rdoManual.Checked)
                return;

            if (CurrentRobotId is not Guid id)
                return;

            _rcs.SetControlMode(id, ControlMode.Manual);
        }

        /// <summary>
        /// 自动模式单选按钮
        /// </summary>
        private void rdoAuto_CheckedChanged(object sender, EventArgs e)
        {
            if (!rdoAuto.Checked)
                return;

            if (CurrentRobotId is not Guid id)
                return;

            _rcs.SetControlMode(id, ControlMode.Auto);
        }

        // ================== RCS 消息回调 ==================

        /// <summary>
        /// RCS 消息回调：这里主要关心 WorldStateUpdated
        /// </summary>
        private void OnRcsMessage(RcsMessage msg)
        {
            if (msg.Type == RcsMessageType.WorldStateUpdated)
            {
                // 因为回调可能在非 UI 线程，需使用 BeginInvoke 切回 UI 线程
                BeginInvoke(new Action(() =>
                {
                    var snapshot = (WorldStateSnapshotMessage)msg.Payload;
                    _latestRobots = snapshot.Robots;

                    // Skia 用于画机器人
                    skiaCanvas.Robots = _latestRobots;
                    // Skia 用于画路径线（寻路结果）
                    skiaCanvas.PathCells = _rcs.ActivePathCells;

                    // 若已经按下寻路按钮并指定了目标，在收到一次状态更新后清空目标高亮
                    if (_pathFindingStarted && _pendingTargetCell != null)
                    {
                        _pathFindingStarted = false;
                        _pendingTargetCell = null;
                        skiaCanvas.TargetCell = null;
                    }

                }));
            }
        }

        // ================== 画布坐标变换/鼠标事件 ==================

        /// <summary>
        /// 根据地图尺寸和画布尺寸，计算基础缩放和偏移，使整张地图尽可能铺满画布。
        /// </summary>
        private void UpdateCanvasTransform()
        {
            if (_map == null || skiaCanvas.Width <= 0 || skiaCanvas.Height <= 0)
                return;

            double worldWidthMeters = _map.Cols * _transformer.CellSizeMeters;
            double worldHeightMeters = _map.Rows * _transformer.CellSizeMeters;

            int marginPx = 10;
            int drawableWidth = Math.Max(1, skiaCanvas.Width - marginPx * 2);
            int drawableHeight = Math.Max(1, skiaCanvas.Height - marginPx * 2);

            double scaleX = drawableWidth / worldWidthMeters;
            double scaleY = drawableHeight / worldHeightMeters;
            double baseScale = Math.Min(scaleX, scaleY);

            _transformer.BaseScale = baseScale;
            _transformer.BaseOffset = new Point(marginPx, marginPx);
        }

        /// <summary>
        /// 画布鼠标按下：左键开始平移，右键设置寻路目标点
        /// </summary>
        private void SkiaCanvas_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_isObstacleEditMode)
                {
                    ToggleObstacleFromMouse(e.Location, isSetObstacle: true);
                    return;
                }

                _isPanning = true;
                _lastMousePoint = e.Location;
                skiaCanvas.Cursor = Cursors.Hand;
                return;
            }

            if (e.Button == MouseButtons.Right)
            {
                if (TryToggleObstacleFromMouseIfNeeded(e.Location))
                    return;

                SetTargetCellFromMouse(e.Location);
                return;
            }
        }

        /// <summary>
        /// 根据鼠标位置，把屏幕坐标转换为世界坐标，再转换为网格坐标，作为寻路目标。
        /// </summary>
        private void SetTargetCellFromMouse(System.Drawing.Point mousePoint)
        {
            // 屏幕 -> 世界 坐标
            _transformer.ScreenToWorld(mousePoint.X, mousePoint.Y, out double worldX, out double worldY);
            // 世界 -> 网格
            var rawGrid = _transformer.WorldToGrid(new WorldPosition(worldX, worldY, 0.0));

            // 限制在地图范围内
            int row = Math.Max(0, Math.Min(_map.Rows - 1, rawGrid.Row));
            int col = Math.Max(0, Math.Min(_map.Cols - 1, rawGrid.Col));

            _pendingTargetCell = new GridPosition(row, col);

            // 通知 RCS 更新寻路目标
            _rcs.SetPathFindingTarget(_pendingTargetCell.Value);

            // 在画布高亮显示该目标单元格
            skiaCanvas.TargetCell = _pendingTargetCell;

            skiaCanvas.Invalidate();
        }

        private GridPosition GetGridFromMouse(System.Drawing.Point mousePoint)
        {
            _transformer.ScreenToWorld(mousePoint.X, mousePoint.Y, out double worldX, out double worldY);
            var rawGrid = _transformer.WorldToGrid(new WorldPosition(worldX, worldY, 0.0));

            int row = Math.Max(0, Math.Min(_map.Rows - 1, rawGrid.Row));
            int col = Math.Max(0, Math.Min(_map.Cols - 1, rawGrid.Col));
            return new GridPosition(row, col);
        }

        private void ToggleObstacleFromMouse(System.Drawing.Point mousePoint, bool isSetObstacle)
        {
            if (_map == null)
                return;

            var cellPos = GetGridFromMouse(mousePoint);
            var cell = _map.GetCell(cellPos);

            cell.IsObstacle = isSetObstacle;

            // 若目标点刚好被设为障碍，清掉目标点，避免“目标不可达”
            if (_pendingTargetCell.HasValue && _pendingTargetCell.Value.Row == cellPos.Row && _pendingTargetCell.Value.Col == cellPos.Col)
            {
                _pendingTargetCell = null;
                skiaCanvas.TargetCell = null;
            }

            // 障碍变化后，路径可能不再有效，清理已画路径（可选，但体验更好）
            skiaCanvas.PathCells = Array.Empty<GridPosition>();

            skiaCanvas.Invalidate();
        }

        private bool TryToggleObstacleFromMouseIfNeeded(System.Drawing.Point mousePoint)
        {
            if (_map == null)
                return false;

            var cellPos = GetGridFromMouse(mousePoint);
            var cell = _map.GetCell(cellPos);

            if (!cell.IsObstacle)
                return false;

            // 右键点到障碍：取消障碍
            cell.IsObstacle = false;

            skiaCanvas.PathCells = Array.Empty<GridPosition>();
            skiaCanvas.Invalidate();
            return true;
        }

        /// <summary>
        /// 画布鼠标移动：若处于平移模式，则更新 PanOffset
        /// </summary>
        private void SkiaCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isPanning)
            {
                int dx = e.X - _lastMousePoint.X;
                int dy = e.Y - _lastMousePoint.Y;
                _lastMousePoint = e.Location;

                var pan = _transformer.PanOffset;
                _transformer.PanOffset = new Point(
                    pan.X + dx,
                    pan.Y + dy);

                skiaCanvas.Invalidate();
            }
        }

        /// <summary>
        /// 画布鼠标松开：结束平移
        /// </summary>
        private void SkiaCanvas_MouseUp(object sender, MouseEventArgs e)
        {
            if (_isPanning && (e.Button == MouseButtons.Left))
            {
                _isPanning = false;
                skiaCanvas.Cursor = Cursors.Default;
            }
        }

        /// <summary>
        /// 滚轮缩放：在鼠标位置附近进行缩放，保持缩放前后鼠标指向的世界坐标尽量一致。
        /// </summary>
        private void SkiaCanvas_MouseWheel(object sender, MouseEventArgs e)
        {
            float zoomFactor = 1.1f;

            double oldViewScale = _transformer.ViewScale;
            double newViewScale = oldViewScale;

            if (e.Delta > 0)
                newViewScale *= zoomFactor;
            else if (e.Delta < 0)
                newViewScale /= zoomFactor;

            // 限制缩放比例范围
            newViewScale = Math.Max(0.2, Math.Min(5.0, newViewScale));

            double oldScale = _transformer.BaseScale * oldViewScale;
            double newScale = _transformer.BaseScale * newViewScale;

            var baseOffset = _transformer.BaseOffset;
            var oldPan = _transformer.PanOffset;

            // 计算当前鼠标位置对应的世界坐标
            double worldX = (e.X - (baseOffset.X + oldPan.X)) / oldScale;
            double worldY = (e.Y - (baseOffset.Y + oldPan.Y)) / oldScale;

            // 更新缩放比例
            _transformer.ViewScale = newViewScale;

            // 调整平移，使缩放后鼠标位置仍然对准原世界坐标
            float newPanX = (float)(e.X - baseOffset.X - worldX * newScale);
            float newPanY = (float)(e.Y - baseOffset.Y - worldY * newScale);

            _transformer.PanOffset = new Point(newPanX, newPanY);

            skiaCanvas.Invalidate();
        }

        // ================== 键盘控制：W 前进一格，A 左转，D 右转，空格急停 ==================

        /// <summary>
        /// 全局按键处理：W/A/D/Space 控制当前机器人。
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (CurrentRobotId == null)
                return base.ProcessCmdKey(ref msg, keyData);

            var robotId = CurrentRobotId.Value;

            const int WM_KEYDOWN = 0x0100;
            var key = keyData & Keys.KeyCode;

            // W：前进一步
            if (key == Keys.W && msg.Msg == WM_KEYDOWN)
            {
                _rcs.ManualControl(robotId, ManualCommand.Forward);
                return true;
            }

            // A：左转一步（带 _isATransitionDown，避免长按时重复触发）
            if (key == Keys.A && msg.Msg == WM_KEYDOWN)
            {
                if (!_isATransitionDown)
                {
                    _isATransitionDown = true;
                    _rcs.ManualControl(robotId, ManualCommand.TurnLeft);
                }
                return true;
            }

            // D：右转一步
            if (key == Keys.D && msg.Msg == WM_KEYDOWN)
            {
                if (!_isDTransitionDown)
                {
                    _isDTransitionDown = true;
                    _rcs.ManualControl(robotId, ManualCommand.TurnRight);
                }
                return true;
            }

            // Space：急停
            if (key == Keys.Space && msg.Msg == WM_KEYDOWN)
            {
                _rcs.PauseAllRobots();
                _simLoop?.Pause();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// KeyUp 事件：用来重置 A/D 的“单次触发”标记
        /// </summary>
        private void MainForm_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.A)
                _isATransitionDown = false;

            if (e.KeyCode == Keys.D)
                _isDTransitionDown = false;
        }

        /// <summary>
        /// 窗体正在关闭：释放仿真循环和消息总线
        /// </summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _simLoop?.Dispose();
            (_bus as IDisposable)?.Dispose();
            base.OnFormClosing(e);
        }

        /// <summary>
        /// 将变换器重置为默认视图（无缩放 / 无平移）
        /// </summary>
        public void ResetTransform(CoordinateTransformer transformer)
        {
            transformer.ViewScale = 1.0;
            transformer.PanOffset = new Point(0, 0);
        }

        /// <summary>
        /// “重置视图”按钮：调用 ResetTransform
        /// </summary>
        private void btnReset_Click(object sender, EventArgs e)
        {
            ResetTransform(_transformer);
        }

        /// <summary>
        /// 将角度标准化到 (-π, π)
        /// </summary>
        private double NormalizeAngle(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle < -Math.PI) angle += 2 * Math.PI;
            return angle;
        }

        private static void EnableListViewDoubleBuffering(ListView listView)
        {
            if (listView == null)
                return;

            typeof(Control)
                .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(listView, true, null);
        }
    }
}