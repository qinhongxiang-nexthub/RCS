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
    /// <summary>
    /// MainForm：UI 层的“总控入口”。
    ///
    /// 你可以把它理解成三条主线在协作：
    ///
    /// 【A. 仿真线（后台线程）】
    /// RcsSimulationLoop 在后台循环调用 _rcs.Update(dt)
    ///   -> Rcs 内部推进机器人命令执行（Robot.Update）
    ///   -> Rcs 发布 WorldStateUpdated 消息到 _bus
    ///
    /// 【B. 消息线（状态回传 UI）】
    /// _bus.MessagePublished 触发 OnRcsMessage
    ///   -> 把最新世界状态缓存到 _latestRobots
    ///   -> 更新 skiaCanvas.Robots / PathCells / TargetCell 等数据源
    ///
    /// 【C. UI 渲染线（UI 定时器）】
    /// _renderTimer Tick（大约 30FPS）
    ///   -> skiaCanvas.Invalidate() 触发重绘
    ///   -> UpdateRightSideRobotPanel() 刷新右侧面板
    ///   -> UpdateRobotIdList() 刷新机器人列表
    ///
    /// UI 操作（按钮/键盘/鼠标）则是“任务入口”，会调用 _rcs 的 API：
    /// - 手动命令：_rcs.ManualControl(...)
    /// - 自动任务：_rcs.RequestAutoTask(...) + SetPathFindingTarget(...)
    /// - 模式切换：_rcs.SetControlMode(...)
    /// - 全局暂停：_rcs.PauseAllRobots() + _simLoop.Pause()
    /// </summary>
    public partial class MainForm : Form
    {
        // ============================================================
        // 0. 字段区：核心对象/状态缓存/交互状态
        // ============================================================

        #region Fields - Core (Map / Rcs / Bus / Simulation)

        private Map _map;                    // 地图对象（网格地图，含障碍信息）
        private Rcs _rcs;                    // RCS 核心逻辑（机器人/任务/路径规划/状态发布）
        private IRcsMessageBus _bus;         // 消息总线（Rcs -> UI 通过它发布状态）
        private RcsSimulationLoop _simLoop;  // 仿真循环（后台线程：固定频率调用 _rcs.Update）

        #endregion

        #region Fields - Robots selection

        private Guid _robotId;               // 兼容老逻辑：第一个机器人 Id
        private Guid? _selectedRobotId;      // 当前 UI 选中的机器人 Id

        #endregion

        #region Fields - UI render / coordinate transform

        private CoordinateTransformer _transformer = new(); // 世界坐标<->屏幕坐标转换（缩放/平移/格子换算）
        private System.Windows.Forms.Timer _renderTimer;    // UI 定时刷新器（驱动重绘与面板刷新）

        #endregion

        #region Fields - Canvas interaction (pan / zoom / obstacle / target)

        private bool _isPanning = false;              // 是否正在拖动画布平移
        private System.Drawing.Point _lastMousePoint; // 平移拖拽时，上一次鼠标位置

        private bool _isObstacleEditMode;             // 是否处于“障碍编辑”模式（左键设置障碍）
        private GridPosition? _pendingTargetCell;     // 右键点选的目标格（A*/Dijkstra 终点）
        private bool _pathFindingStarted;             // 用于“发起寻路后，收到一次状态就清空目标高亮”

        #endregion

        #region Fields - Keyboard state (avoid repeat)

        // 用来避免长按 A/D 时重复触发“左转/右转”命令
        private bool _isATransitionDown;
        private bool _isDTransitionDown;

        #endregion

        #region Fields - UI cached snapshot

        // UI 线程缓存的“最新世界状态快照”
        // 注意：真正的数据来自 Rcs 发布的 WorldStateUpdated 消息
        private IReadOnlyList<RobotWorldStateDto> _latestRobots = Array.Empty<RobotWorldStateDto>();

        #endregion

        #region Fields - Robot display names

        // UI 只想显示 robot1/robot2/robot3... 而不是 Guid
        private readonly Dictionary<Guid, string> _robotDisplayNames = new();
        private int _nextRobotNumber = 1;

        #endregion

        #region Constants

        private const double SpeedStep = 0.1; // 速度步进（按钮 +/-）
        private const double AccStep = 0.1;   // 加速度步进（按钮 +/-）

        #endregion


        // ============================================================
        // 1. 属性/工具方法：当前机器人 Id、显示名、通用工具
        // ============================================================

        #region Helpers - Current robot & display name

        /// <summary>
        /// 根据机器人 ID 获取一个易读名称（robot1 / robot2 / ...）
        /// - 第一次见到某个 robotId：分配新名字并缓存
        /// - 后续：直接返回缓存的名字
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
        /// 1) 优先用 UI 选中的 _selectedRobotId
        /// 2) 若没选中，则回退到第一个机器人 _robotId
        /// 3) 都不存在返回 null
        ///
        /// 这个属性会被所有“控制入口”（按钮/键盘/自动任务）使用。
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

        #endregion

        #region Helpers - Common utility

        /// <summary>
        /// ListView 开启双缓冲：减少闪烁（WinForms 常用技巧）
        /// </summary>
        private static void EnableListViewDoubleBuffering(ListView listView)
        {
            if (listView == null)
                return;

            typeof(Control)
                .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(listView, true, null);
        }

        /// <summary>
        /// 将角度标准化到 (-π, π)，便于判断方向显示（向上/向下/向左/向右）。
        /// </summary>
        private double NormalizeAngle(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle < -Math.PI) angle += 2 * Math.PI;
            return angle;
        }

        #endregion


        // ============================================================
        // 2. 生命周期入口：构造、Load、Closing
        // ============================================================

        #region Lifecycle

        public MainForm()
        {
            InitializeComponent();
            Text = "RCS-3.6.3-秦鸿翔";

            // UI 优化：ListView 双缓冲减少闪烁
            EnableListViewDoubleBuffering(lvRobotIds);
            EnableListViewDoubleBuffering(lvRobotStatus);

            // 让窗体优先接收键盘事件（避免 TextBox/ListView 抢焦点）
            KeyPreview = true;
            KeyUp += MainForm_KeyUp;

            // 1) 初始化地图（30x30）
            _map = new Map(30, 30);

            // 2) 初始化消息总线与 RCS
            _bus = new InMemoryRcsMessageBus();
            _rcs = new Rcs(_map, _bus);

            // 3) 默认创建一个机器人（并选中它）
            _robotId = _rcs.AddRobot(new WorldPosition(0.275, 0.275, 0));
            _selectedRobotId = _robotId;
            _ = GetOrCreateRobotDisplayName(_robotId);

            // 4) 画布绑定数据（SkiaCanvas 是“展示层”，它只画 _latestRobots 等数据）
            skiaCanvas.Map = _map;
            skiaCanvas.Transformer = _transformer;
            skiaCanvas.Robots = _latestRobots;

            // 5) 初始缩放适配画布
            UpdateCanvasTransform();
            skiaCanvas.SizeChanged += (s, e) =>
            {
                UpdateCanvasTransform();
                skiaCanvas.Invalidate();
            };

            // 6) 绑定鼠标事件（平移/缩放/设置目标/障碍）
            BindCanvasEvents();

            // 7) Load 后再启动仿真与订阅消息（避免构造阶段起线程）
            Load += MainForm_Load;



            // 8) 机器人列表选中事件：用于切换当前控制对象
            if (lvRobotIds != null)
                lvRobotIds.SelectedIndexChanged += LvRobotIds_SelectedIndexChanged;

            // 9) 初始化速度/加速度显示
            UpdateSpeedAndAccLabels();
        }

        /// <summary>
        /// 窗体 Load：
        /// - 订阅消息总线（接收 Rcs 状态更新）
        /// - 启动后台仿真循环（不断调用 _rcs.Update(dt)）
        /// - 启动 UI 渲染定时器（刷新画面和面板）
        /// </summary>
        private void MainForm_Load(object sender, EventArgs e)
        {
            _bus.MessagePublished += OnRcsMessage;
            _simLoop = new RcsSimulationLoop(_rcs);
            StartRenderTimer();

            if (cmbPathAlgo != null && cmbPathAlgo.Items.Count > 0)
                cmbPathAlgo.SelectedIndex = 0;
        }

        /// <summary>
        /// 关闭窗体时释放资源：
        /// - 停止仿真线程
        /// - 释放消息总线
        /// </summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _simLoop?.Dispose();
            (_bus as IDisposable)?.Dispose();
            base.OnFormClosing(e);
        }

        #endregion


        // ============================================================
        // 3. Render Timer：UI 刷新入口（Tick）
        // ============================================================

        #region UI - Render timer

        /// <summary>
        /// UI 定时器：只负责“刷新 UI”，不负责推进仿真。
        /// 仿真推进在后台 _simLoop 中。
        /// </summary>
        private void StartRenderTimer()
        {
            _renderTimer = new System.Windows.Forms.Timer
            {
                Interval = 33 // ~30 FPS
            };

            _renderTimer.Tick += (s, ev) =>
            {
                // 1) 触发画布重绘（SkiaCanvas 会读取 skiaCanvas.Robots / PathCells 等）
                skiaCanvas.Invalidate();

                // 2) 更新左侧参数显示
                UpdateSpeedAndAccLabels();

                // 3) 更新右侧状态面板（选中机器人的坐标/速度/任务进度等）
                UpdateRightSideRobotPanel();

                // 4) 更新机器人列表（robot1/robot2...）
                UpdateRobotIdList();
            };

            _renderTimer.Start();
        }

        #endregion


        // ============================================================
        // 4. 机器人管理入口：新增/删除
        // ============================================================

        #region Robot management - Add / Remove

        /// <summary>
        /// 【入口】添加机器人按钮：
        /// - UI 读取 x/y
        /// - _rcs.AddRobot(...) 创建执行对象+世界状态
        /// - 选中新机器人
        /// - 刷新列表/面板
        /// </summary>
        private void btnAddRobot_Click(object sender, EventArgs e)
        {
            if (_rcs == null)
                return;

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
            _selectedRobotId = id;
            _ = GetOrCreateRobotDisplayName(id);

            UpdateRobotIdList();
            UpdateRightSideRobotPanel();
        }

        /// <summary>
        /// 【入口】删除机器人按钮：
        /// - 删除当前选中的机器人
        /// - 清理显示名
        /// - 重新选中一个机器人（如果存在）
        /// - 刷新 UI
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

            _rcs.RemoveRobot(id);
            _robotDisplayNames.Remove(id);

            _selectedRobotId = _rcs.Robots.Keys.FirstOrDefault();
            if (_selectedRobotId == Guid.Empty)
                _selectedRobotId = null;

            UpdateRobotIdList();
            UpdateRightSideRobotPanel();
        }

        /// <summary>
        /// 判断世界坐标 (x,y) 是否在地图范围内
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

        #endregion


        // ============================================================
        // 5. 控制入口：速度/加速度、启动
        // ============================================================

        #region Control - Speed / Acc / Start

        /// <summary>【入口】降低 SpeedLimit（影响所有机器人 MaxSpeed）</summary>
        private void btnSpeedMinus_Click(object sender, EventArgs e)
        {
            if (_rcs == null) return;
            _rcs.SpeedLimit = Math.Max(0.0, _rcs.SpeedLimit - SpeedStep);
            UpdateSpeedAndAccLabels();
        }

        /// <summary>【入口】提高 SpeedLimit（影响所有机器人 MaxSpeed）</summary>
        private void btnSpeedPlus_Click(object sender, EventArgs e)
        {
            if (_rcs == null) return;
            _rcs.SpeedLimit = Math.Min(10.0, _rcs.SpeedLimit + SpeedStep);
            UpdateSpeedAndAccLabels();
        }

        /// <summary>【入口】降低当前选中机器人的加速度</summary>
        private void btnAccMinus_Click(object sender, EventArgs e)
        {
            if (!TryGetSelectedRobot(out var robot)) return;
            robot.CurrentAcceleration -= AccStep;
            UpdateSpeedAndAccLabels();
        }

        /// <summary>【入口】提高当前选中机器人的加速度</summary>
        private void btnAccPlus_Click(object sender, EventArgs e)
        {
            if (!TryGetSelectedRobot(out var robot)) return;
            robot.CurrentAcceleration += AccStep;
            UpdateSpeedAndAccLabels();
        }

        /// <summary>
        /// 【入口】启动/恢复：
        /// - 恢复仿真线程（_simLoop.Resume）
        /// - 恢复 RCS 全局暂停（StartAllRobots）
        /// </summary>
        private void btnStartAll_Click(object sender, EventArgs e)
        {
            _simLoop?.Resume();
            _rcs.StartAllRobots(0.5);
        }

        #endregion


        // ============================================================
        // 6. 手动控制入口：按钮（带参数）
        // ============================================================

        #region Manual control - Buttons

        /// <summary>
        /// 【入口】手动前进按钮（带距离参数）：
        /// - 组装 ManualCommandWithParam
        /// - 调 _rcs.ManualControl(...) 进 robot 命令队列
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
                Value = distance
            };

            _rcs.ManualControl(CurrentRobotId.Value, cmd);
        }

        /// <summary>【入口】手动左转按钮（输入角度：度 -> 弧度）</summary>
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

        /// <summary>【入口】手动右转按钮（输入角度：度 -> 弧度）</summary>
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

        #endregion


        // ============================================================
        // 7. 自动任务入口：蛇形 / A* / Dijkstra
        // ============================================================

        #region Auto tasks - Entry buttons

        /// <summary>
        /// 【入口】蛇形任务按钮：
        /// - 只是 RequestAutoTask 入队
        /// - 真正生成命令发生在 _rcs.Update -> ProcessAutoTasks
        /// </summary>
        private void btnSerpentine_Click(object sender, EventArgs e)
        {
            if (CurrentRobotId == null)
            {
                MessageBox.Show("请先选择一个机器人。");
                return;
            }

            _rcs.SetControlMode(CurrentRobotId.Value, ControlMode.Auto);
            _rcs.SerpentineMove(CurrentRobotId.Value);
        }

        /// <summary>
        /// 【入口】A* 寻路按钮：
        /// - 要求先右键点选目标格（_pendingTargetCell）
        /// - SetPathFindingTarget + RequestAutoTask 入队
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

            _rcs.SetPathFindingTarget(_pendingTargetCell.Value);
            _rcs.RequestAutoTask(CurrentRobotId.Value, RcsTaskType.AStarPathFinding);
        }

        /// <summary>
        /// 【入口】Dijkstra 寻路按钮：同 A*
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

            _rcs.SetPathFindingTarget(_pendingTargetCell.Value);
            _rcs.RequestAutoTask(CurrentRobotId.Value, RcsTaskType.DijkstraPathFinding);
        }
        private void btnRandomMove_Click(object sender, EventArgs e)
        {
            if (_rcs == null)
                return;

            foreach (var robotId in _rcs.Robots.Keys.ToList())
                _rcs.SetControlMode(robotId, ControlMode.Auto);

            _pathFindingStarted = true;
            _rcs.Traffic.AssignRandomGoalsToAll(_rcs.Robots.Keys, _rcs.WorldStates, GetSelectedAlgorithm());
        }
        private PathAlgorithm GetSelectedAlgorithm()
        {
            if (cmbPathAlgo?.SelectedItem is string text &&
                string.Equals(text, "Dijkstra", StringComparison.OrdinalIgnoreCase))
            {
                return PathAlgorithm.Dijkstra;
            }

            return PathAlgorithm.AStar;
        }

        #endregion


        // ============================================================
        // 8. 模式切换入口：Manual / Auto
        // ============================================================

        #region Mode - Manual/Auto radio

        /// <summary>【入口】切换为手动模式：会清该机器人自动任务/命令队列（由 Rcs 决定）</summary>
        private void rdoManual_CheckedChanged(object sender, EventArgs e)
        {
            if (!rdoManual.Checked) return;
            if (CurrentRobotId is not Guid id) return;

            _rcs.SetControlMode(id, ControlMode.Manual);
        }

        /// <summary>【入口】切换为自动模式：允许 ProcessAutoTasks 出队并执行</summary>
        private void rdoAuto_CheckedChanged(object sender, EventArgs e)
        {
            if (!rdoAuto.Checked) return;
            if (CurrentRobotId is not Guid id) return;

            _rcs.SetControlMode(id, ControlMode.Auto);
        }

        #endregion


        // ============================================================
        // 9. 障碍编辑入口：按钮
        // ============================================================

        #region Obstacle editing

        /// <summary>
        /// 【入口】障碍编辑开关：
        /// - 开启后：左键点击格子会设置障碍
        /// - 右键点击障碍会取消障碍
        /// </summary>
        private void btnObstacleMode_Click(object sender, EventArgs e)
        {
            _isObstacleEditMode = !_isObstacleEditMode;
            btnObstacleMode.Text = _isObstacleEditMode ? "设置障碍：开" : "设置障碍：关";
            skiaCanvas.Focus();
        }

        #endregion


        // ============================================================
        // 10. 机器人列表入口：选中变化
        // ============================================================

        #region Robot selection list

        /// <summary>
        /// 【入口】点击机器人列表切换当前选中机器人：
        /// - 更新 _selectedRobotId
        /// - 刷新右侧面板
        /// - 同步 UI 单选按钮（Manual/Auto）
        /// </summary>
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

        #endregion


        // ============================================================
        // 11. 消息回调入口：RCS -> UI
        // ============================================================

        #region RCS message callback

        /// <summary>
        /// 【入口】RCS 发布消息后触发：
        /// - 最关注 WorldStateUpdated（世界状态快照）
        /// - 把数据写入 UI 缓存，并更新 skiaCanvas 数据源
        /// </summary>
        private void OnRcsMessage(RcsMessage msg)
        {
            if (msg.Type != RcsMessageType.WorldStateUpdated)
                return;

            BeginInvoke(new Action(() =>
            {
                var snapshot = (WorldStateSnapshotMessage)msg.Payload;

                _latestRobots = snapshot.Robots;

                skiaCanvas.Robots = _latestRobots;
                skiaCanvas.PathsByRobot = _rcs.Traffic.ActivePathsByRobot;

                if (_pathFindingStarted && _pendingTargetCell != null)
                {
                    _pathFindingStarted = false;
                    _pendingTargetCell = null;
                    skiaCanvas.TargetCell = null;
                }
            }));
        }

        #endregion


        // ============================================================
        // 12. 画布交互入口：绑定事件 + 平移/缩放/设置目标/障碍
        // ============================================================

        #region Canvas - Bind & events

        /// <summary>
        /// 把画布需要的鼠标事件集中绑定，便于你快速定位“画布交互入口”。
        /// </summary>
        private void BindCanvasEvents()
        {
            skiaCanvas.MouseDown += SkiaCanvas_MouseDown;
            skiaCanvas.MouseMove += SkiaCanvas_MouseMove;
            skiaCanvas.MouseUp += SkiaCanvas_MouseUp;
            skiaCanvas.MouseWheel += SkiaCanvas_MouseWheel;

            skiaCanvas.Focus();
        }

        /// <summary>
        /// 根据地图尺寸与画布尺寸计算基础缩放 BaseScale 与基础偏移 BaseOffset，
        /// 让地图尽量铺满画布，并留一定边距。
        ///
        /// 注意：这是“基础变换”，平移/滚轮缩放是额外叠加在 transformer 里的。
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
        /// 【入口】画布鼠标按下：
        /// - 左键：
        ///   - 若障碍编辑模式：设置障碍
        ///   - 否则：开始拖动画布（平移）
        /// - 右键：
        ///   - 若点到障碍：取消障碍
        ///   - 否则：设置寻路目标格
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
        /// 【入口】画布鼠标移动：
        /// - 如果处于平移拖拽状态：更新 transformer.PanOffset
        /// </summary>
        private void SkiaCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isPanning)
                return;

            int dx = e.X - _lastMousePoint.X;
            int dy = e.Y - _lastMousePoint.Y;
            _lastMousePoint = e.Location;

            var pan = _transformer.PanOffset;
            _transformer.PanOffset = new Point(pan.X + dx, pan.Y + dy);

            skiaCanvas.Invalidate();
        }

        /// <summary>
        /// 【入口】画布鼠标松开：结束平移
        /// </summary>
        private void SkiaCanvas_MouseUp(object sender, MouseEventArgs e)
        {
            if (_isPanning && e.Button == MouseButtons.Left)
            {
                _isPanning = false;
                skiaCanvas.Cursor = Cursors.Default;
            }
        }

        /// <summary>
        /// 【入口】滚轮缩放：
        /// - 以鼠标当前位置为缩放中心（尽量保持鼠标指向的世界坐标不变）
        /// - 改 transformer.ViewScale，并调整 PanOffset 抵消偏移
        /// </summary>
        private void SkiaCanvas_MouseWheel(object sender, MouseEventArgs e)
        {
            float zoomFactor = 1.1f;

            double oldViewScale = _transformer.ViewScale;
            double newViewScale = oldViewScale;

            if (e.Delta > 0) newViewScale *= zoomFactor;
            else if (e.Delta < 0) newViewScale /= zoomFactor;

            newViewScale = Math.Max(0.2, Math.Min(5.0, newViewScale));

            double oldScale = _transformer.BaseScale * oldViewScale;
            double newScale = _transformer.BaseScale * newViewScale;

            var baseOffset = _transformer.BaseOffset;
            var oldPan = _transformer.PanOffset;

            // 计算“缩放前”鼠标对应的世界坐标
            double worldX = (e.X - (baseOffset.X + oldPan.X)) / oldScale;
            double worldY = (e.Y - (baseOffset.Y + oldPan.Y)) / oldScale;

            // 更新缩放比例
            _transformer.ViewScale = newViewScale;

            // 调整平移：让缩放后鼠标仍然对准 worldX/worldY
            float newPanX = (float)(e.X - baseOffset.X - worldX * newScale);
            float newPanY = (float)(e.Y - baseOffset.Y - worldY * newScale);
            _transformer.PanOffset = new Point(newPanX, newPanY);

            skiaCanvas.Invalidate();
        }

        #endregion

        #region Canvas - Target cell & obstacle helpers

        /// <summary>
        /// 右键设置寻路目标点：
        /// - 屏幕坐标 -> 世界坐标 -> 网格坐标
        /// - 写入 _pendingTargetCell
        /// - 同步给 _rcs.SetPathFindingTarget（让后续寻路任务使用）
        /// - 让 skiaCanvas 高亮目标格
        /// </summary>
        private void SetTargetCellFromMouse(System.Drawing.Point mousePoint)
        {
            _transformer.ScreenToWorld(mousePoint.X, mousePoint.Y, out double worldX, out double worldY);
            var rawGrid = _transformer.WorldToGrid(new WorldPosition(worldX, worldY, 0.0));

            int row = Math.Max(0, Math.Min(_map.Rows - 1, rawGrid.Row));
            int col = Math.Max(0, Math.Min(_map.Cols - 1, rawGrid.Col));

            _pendingTargetCell = new GridPosition(row, col);

            if (CurrentRobotId is Guid id)
            {
                _rcs.SetControlMode(id, ControlMode.Auto);
                _pathFindingStarted = true;
                _rcs.Traffic.SetRobotGoal(id, _pendingTargetCell.Value, GetSelectedAlgorithm());
            }

            skiaCanvas.TargetCell = _pendingTargetCell;
            skiaCanvas.Invalidate();
        }

        /// <summary>
        /// 工具：从鼠标位置得到网格坐标（用于设置/取消障碍）
        /// </summary>
        private GridPosition GetGridFromMouse(System.Drawing.Point mousePoint)
        {
            _transformer.ScreenToWorld(mousePoint.X, mousePoint.Y, out double worldX, out double worldY);
            var rawGrid = _transformer.WorldToGrid(new WorldPosition(worldX, worldY, 0.0));

            int row = Math.Max(0, Math.Min(_map.Rows - 1, rawGrid.Row));
            int col = Math.Max(0, Math.Min(_map.Cols - 1, rawGrid.Col));
            return new GridPosition(row, col);
        }

        /// <summary>
        /// 左键（障碍编辑模式）设置障碍：
        /// - 目标格如果被设成障碍：清除目标格，避免“目标不可达”
        /// - 障碍变化会影响路径：清除当前画线
        /// </summary>
        private void ToggleObstacleFromMouse(System.Drawing.Point mousePoint, bool isSetObstacle)
        {
            if (_map == null)
            {
                return;
            }

            var cellPos = GetGridFromMouse(mousePoint);
            var cell = _map.GetCell(cellPos);

            cell.IsObstacle = isSetObstacle;

            if (_pendingTargetCell.HasValue &&
                _pendingTargetCell.Value.Row == cellPos.Row &&
                _pendingTargetCell.Value.Col == cellPos.Col)
            {
                _pendingTargetCell = null;
                skiaCanvas.TargetCell = null;
            }

            skiaCanvas.PathCells = Array.Empty<GridPosition>();
            skiaCanvas.Invalidate();
        }

        /// <summary>
        /// 右键点到障碍时：取消障碍（返回 true 表示已处理）
        /// </summary>
        private bool TryToggleObstacleFromMouseIfNeeded(System.Drawing.Point mousePoint)
        {
            if (_map == null)
            {
                return false;
            }

            var cellPos = GetGridFromMouse(mousePoint);
            var cell = _map.GetCell(cellPos);

            if (!cell.IsObstacle)
            {
                return false;
            }

            cell.IsObstacle = false;

            skiaCanvas.PathCells = Array.Empty<GridPosition>();
            skiaCanvas.Invalidate();
            return true;
        }

        #endregion


        // ============================================================
        // 13. 键盘入口：W/A/D/Space
        // ============================================================

        #region Keyboard control

        /// <summary>
        /// 【入口】全局按键：
        /// - W：追加 Forward（固定距离的版本）
        /// - A：左转 90°（防长按重复触发）
        /// - D：右转 90°（防长按重复触发）
        /// - Space：全局暂停（Rcs.PauseAllRobots + _simLoop.Pause）
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (CurrentRobotId == null)
                return base.ProcessCmdKey(ref msg, keyData);

            var robotId = CurrentRobotId.Value;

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

        /// <summary>
        /// KeyUp：松开 A/D 时，允许下次再触发一次旋转（实现“单次触发”）
        /// </summary>
        private void MainForm_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.A) _isATransitionDown = false;
            if (e.KeyCode == Keys.D) _isDTransitionDown = false;
        }

        #endregion


        // ============================================================
        // 14. UI 刷新（右侧面板/列表/标签）
        // ============================================================

        #region UI - Right panel & list updates

        /// <summary>
        /// 根据 CurrentRobotId 获取 Robot 执行对象（用于读 acceleration 等执行层字段）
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
        /// 刷新左侧速度/加速度标签：
        /// - Speed：显示 _rcs.SpeedLimit（全局目标速度）
        /// - Acc：显示当前选中机器人 robot.CurrentAcceleration
        /// </summary>
        private void UpdateSpeedAndAccLabels()
        {
            if (_rcs == null)
            {
                lblSpeedValue.Text = "—";
                lblAccValue.Text = "—";
                return;
            }

            lblSpeedValue.Text = $"{_rcs.SpeedLimit:F2} m/s";

            if (!TryGetSelectedRobot(out var robot))
            {
                lblAccValue.Text = "—";
                return;
            }

            lblAccValue.Text = $"{robot.CurrentAcceleration:F2} m/s²";
        }

        /// <summary>
        /// 给右侧面板显示用的“当前命令短文本”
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
                if (total <= 1e-9) return "Move 0.0/0.0m";
                return $"Move {done:F1}/{total:F1}m";
            }

            if (cmd.Type == RCS.Core.Robot.RobotCommandType.Rotate)
            {
                double doneDeg = Math.Abs(cmd.ExecutedAngle) * 180.0 / Math.PI;
                double totalDeg = Math.Abs(cmd.TargetAngle) * 180.0 / Math.PI;
                if (totalDeg <= 1e-9) return "Rotate 0.0/0.0°";
                return $"Rotate {doneDeg:F1}/{totalDeg:F1}°";
            }

            return "无命令";
        }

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

        /// <summary>
        /// 刷新机器人 ID 列表：
        /// - 使用增量更新减少闪烁
        /// - 文本显示 robotN（而非 Guid）
        /// </summary>
        private void UpdateRobotIdList()
        {
            if (lvRobotIds == null)
                return;

            lvRobotIds.BeginUpdate();
            try
            {
                var existingItems = new Dictionary<Guid, ListViewItem>();
                foreach (ListViewItem item in lvRobotIds.Items)
                {
                    if (item.Tag is Guid id)
                        existingItems[id] = item;
                }

                foreach (var r in _latestRobots)
                {
                    var displayName = GetOrCreateRobotDisplayName(r.RobotId);

                    if (!existingItems.TryGetValue(r.RobotId, out var item))
                    {
                        item = new ListViewItem(displayName) { Tag = r.RobotId };
                        lvRobotIds.Items.Add(item);
                    }
                    else
                    {
                        if (item.Text != displayName)
                            item.Text = displayName;

                        existingItems.Remove(r.RobotId);
                    }

                    item.Selected = _selectedRobotId.HasValue && r.RobotId == _selectedRobotId.Value;
                }

                // remaining items are stale (robot removed)
                foreach (var kv in existingItems)
                    lvRobotIds.Items.Remove(kv.Value);
            }
            finally
            {
                lvRobotIds.EndUpdate();
            }
        }

        /// <summary>
        /// 刷新右侧面板（选中机器人）：
        /// - 坐标、朝向、速度
        /// - 当前任务与进度（来自 _rcs.TaskStatuses）
        /// - 当前命令（来自 robot.CurrentCommand）
        /// - 仿真 loop 指标（TickHz/AvgDt/MaxDt）
        /// </summary>
        private void UpdateRightSideRobotPanel()
        {
            if (lblSelectedRobotId == null || lvRobotStatus == null)
                return;

            lvRobotStatus.BeginUpdate();
            try
            {
                if (_latestRobots == null || _latestRobots.Count == 0)
                {
                    lblSelectedRobotId.Text = "无";
                    lvRobotStatus.Items.Clear();
                    return;
                }

                if (!_selectedRobotId.HasValue)
                    _selectedRobotId = _latestRobots[0].RobotId;

                lblSelectedRobotId.Text = GetOrCreateRobotDisplayName(_selectedRobotId.Value);

                var state = _latestRobots.FirstOrDefault(x => x.RobotId == _selectedRobotId.Value);
                if (state == null)
                {
                    lvRobotStatus.Items.Clear();
                    return;
                }

                var pose = state.Pose;

                // 根据 theta 估算朝向文字（只用于 UI 显示）
                string dirText;
                double norm = NormalizeAngle(pose.Theta);
                if (Math.Cos(norm) > 0.707) dirText = "向右";
                else if (Math.Cos(norm) < -0.707) dirText = "向左";
                else if (Math.Sin(norm) < -0.707) dirText = "向下";
                else dirText = "向上";

                string posText = $"({pose.X:F3}, {pose.Y:F3}) m";

                string cmdText = GetCurrentCommandShortText(state.RobotId);

                UpsertRobotStatusRow("坐标", posText);
                UpsertRobotStatusRow("朝向", dirText);
                UpsertRobotStatusRow("当前速度", $"{state.CurrentSpeed:F2} m/s");

                if (_rcs.Robots.TryGetValue(state.RobotId, out var robot))
                    UpsertRobotStatusRow("当前加速度", $"{robot.CurrentAcceleration:F2} m/s²");

                UpsertRobotStatusRow("当前命令", cmdText);
                UpsertRobotStatusRow("状态", GetRunStateText(state.State));

                // 仿真性能指标显示（来自 _simLoop 的统计）
                if (_simLoop != null)
                {
                    UpsertRobotStatusRow("频率 Hz", $"{_simLoop.TickHz:F1} Hz");
                    UpsertRobotStatusRow("平均 dt", $"{_simLoop.AvgDtMs:F2} ms");
                    UpsertRobotStatusRow("最大 dt", $"{_simLoop.MaxDtMs:F2} ms");
                }

                // 自适应第二列宽度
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

        #endregion


        // ============================================================
        // 15. 视图重置入口
        // ============================================================

        #region View reset

        /// <summary>
        /// 重置视图变换（取消缩放/平移）
        /// </summary>
        public void ResetTransform(CoordinateTransformer transformer)
        {
            transformer.ViewScale = 1.0;
            transformer.PanOffset = new Point(0, 0);
        }

        /// <summary>【入口】重置视图按钮</summary>
        private void btnReset_Click(object sender, EventArgs e)
        {
            ResetTransform(_transformer);
        }

        #endregion
    }
}