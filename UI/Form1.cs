using RCS.Core.Map;
using RCS.Core.Rcs;
using RCS.Core.Rcs.Messages;
using RCS.Universal;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace RCS
{
    public partial class Form1 : Form
    {
        private Map _map;
        private Rcs _rcs;          // RCS 核心对象
        private Guid _robotId;     // 当前控制的机器人 Id
        private IRcsMessageBus _bus;
        private RcsSimulationLoop _simLoop;
        private CoordinateTransformer _transformer = new();
        private System.Windows.Forms.Timer _renderTimer;
        // 拖动画布相关
        private bool _isPanning = false;
        private System.Drawing.Point _lastMousePoint;

        // UI 线程缓存的最新世界状态
        private IReadOnlyList<RobotWorldStateDto> _latestRobots =
            Array.Empty<RobotWorldStateDto>();

        public Form1()
        {
            InitializeComponent();

            // 先只做数据对象初始化
            _map = new Map(30, 30);
            _bus = new InMemoryRcsMessageBus();
            _rcs = new Rcs(_map, _bus);
            // 添加一个机器人，记录它的 Id 作为当前手动控制对象
            _robotId = _rcs.AddRobot(new WorldPosition(0.275, 0.275, 0));

            skiaCanvas.Map = _map;
            skiaCanvas.Transformer = _transformer;
            skiaCanvas.Robots = _latestRobots;

            UpdateCanvasTransform();
            skiaCanvas.SizeChanged += (s, e) =>
            {
                UpdateCanvasTransform();
                skiaCanvas.Invalidate();
            };

            // 注册 Skia 画布的鼠标事件（平移 + 缩放）
            skiaCanvas.MouseDown += SkiaCanvas_MouseDown;
            skiaCanvas.MouseMove += SkiaCanvas_MouseMove;
            skiaCanvas.MouseUp += SkiaCanvas_MouseUp;
            skiaCanvas.MouseWheel += SkiaCanvas_MouseWheel;

            // 让画布能接收滚轮事件（有时需要点击一下画布获得焦点）
            skiaCanvas.Focus();

            // 注册 Load 事件，在窗体真正加载后再启动仿真
            this.Load += Form1_Load;

            UpdateSpeedAndAccLabels();
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            // 此时窗口句柄已经创建完毕，可以安全 BeginInvoke

            // 订阅消息
            _bus.MessagePublished += OnRcsMessage;

            // 启动后台仿真循环（100Hz）
            _simLoop = new RcsSimulationLoop(_rcs);

            // UI 渲染定时器：≈30FPS
            _renderTimer = new System.Windows.Forms.Timer();
            _renderTimer.Interval = 33;  // ~30 FPS
            _renderTimer.Tick += (s, ev) =>
            {
                skiaCanvas.Invalidate();
                UpdateSpeedAndAccLabels();
                UpdatePoseAndLastMoveLabels();
            };
            _renderTimer.Start();
        }

        // ================== 控制面板按钮事件 ==================

        private void btnSpeedMinus_Click(object sender, EventArgs e)
        {
            if (_rcs == null) return;

            _rcs.DefaultSpeed -= 0.1;
            if (_rcs.DefaultSpeed < 0) _rcs.DefaultSpeed = 0;

            UpdateSpeedAndAccLabels();
        }

        private void btnSpeedPlus_Click(object sender, EventArgs e)
        {
            if (_rcs == null) return;

            _rcs.DefaultSpeed += 0.1;
            UpdateSpeedAndAccLabels();
        }

        private void btnAccMinus_Click(object sender, EventArgs e)
        {
            if (_rcs == null) return;

            _rcs.DefaultAcceleration -= 0.1;
            UpdateSpeedAndAccLabels();
        }

        private void btnAccPlus_Click(object sender, EventArgs e)
        {
            if (_rcs == null) return;

            _rcs.DefaultAcceleration += 0.1;
            UpdateSpeedAndAccLabels();
        }

        // 前进按钮：读取 txtForwardDistance，发 Forward 指令
        private void btnManualForward_Click(object sender, EventArgs e)
        {
            if (!double.TryParse(txtForwardDistance.Text, out double distance) || distance <= 0)
            {
                MessageBox.Show("请输入合法的前进距离（米）");
                return;
            }

            var cmd = new ManualCommandWithParam
            {
                Command = ManualCommand.Forward,
                Value = distance // 米
            };

            _rcs.ManualControl(_robotId, cmd);
        }

        // 左转按钮：读取 txtTurnAngleDegrees，转成弧度，发 TurnLeft 指令
        private void btnManualTurnLeft_Click(object sender, EventArgs e)
        {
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

            _rcs.ManualControl(_robotId, cmd);
        }

        // 右转按钮：同理
        private void btnManualTurnRight_Click(object sender, EventArgs e)
        {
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

            _rcs.ManualControl(_robotId, cmd);
        }



        private void UpdateSpeedAndAccLabels()
        {
            if (_rcs == null) return;

            double currentSpeed = _rcs.GetFirstRobotCurrentSpeed();
            lblSpeedValue.Text = $"{currentSpeed:F2} m/s";              // 当前速度
            lblAccValue.Text = $"{_rcs.DefaultAcceleration:F2} m/s²"; // 当前配置的加速度
        }
        private void UpdatePoseAndLastMoveLabels()
        {
            if (_rcs == null || _latestRobots == null || _latestRobots.Count == 0)
                return;

            // 目前你只管理一个机器人，就取第一个
            var state = _latestRobots[0];
            var pose = state.Pose;

            // 1. 坐标 & 朝向（用角度或中文方向都可以）
            double angleRad = pose.Theta;
            double angleDeg = angleRad * 180.0 / Math.PI;

            string dirText;
            // 粗略根据角度判断方向
            double norm = NormalizeAngle(angleRad); // 你可以在Form1里复制Rcs的NormalizeAngle
            if (Math.Cos(norm) > 0.707) dirText = "向右";
            else if (Math.Cos(norm) < -0.707) dirText = "向左";
            else if (Math.Sin(norm) < -0.707) dirText = "向下"; // 注意你Y向下是负号
            else dirText = "向上";

            lblPose.Text = $"坐标：({pose.X:F3}, {pose.Y:F3}) m   " +
                           $"朝向：{dirText}";

            // 2.不是显示增量，而是显示任务完成情况，就比如果在执行蛇形任务，可以显示“正在执行蛇形任务”，通过完成指令的数量来显示进度等。比如显示完成蛇形位移的百分比。如果后面还有其他任务也是一样的，比如自动寻路任务
            if (_rcs.TaskStatuses.TryGetValue(state.RobotId, out var taskStatus) &&
            taskStatus.TaskType != RcsTaskType.None)
            {
                string taskName = taskStatus.TaskType switch
                {
                    RcsTaskType.Serpentine => "蛇形任务",
                    RcsTaskType.AutoPathFinding => "自动寻路任务",
                    _ => "任务"
                };

                if (taskStatus.IsRunning)
                {
                    lblStatus.Text = $"正在执行{taskName}（进度 {taskStatus.ProgressPercent:F1}%）";
                }
                else
                {
                    lblStatus.Text = $"{taskName}已完成（100%）";
                }
            }
            else
            {
                lblStatus.Text = "当前无任务";
            }
        }

        // 如果你想在 Form1 里用 NormalizeAngle，简单复制一份：
        private double NormalizeAngle(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle < -Math.PI) angle += 2 * Math.PI;
            return angle;
        }
        private void btnSerpentine_Click(object sender, EventArgs e)
        {
            if (_latestRobots == null || _latestRobots.Count == 0)
                return;

            var robotId = _latestRobots[0].RobotId;

            // 只有在自动模式下才真正触发自动任务：
            if (_rcs.Mode == ControlMode.Auto)
            {
                // 直接请求自动任务，Rcs.Update 中会在自动模式下触发 SerpentineMove
                _rcs.RequestAutoTask(robotId, RcsTaskType.Serpentine);
            }
            else
            {
                // 在手动模式下点击蛇形按钮不下发指令，可以给个提示，也可以自动切到自动模式
                MessageBox.Show("请先切换到自动模式再执行蛇形移动。");
            }
        }
        private void rdoManual_CheckedChanged(object sender, EventArgs e)
        {
            if (rdoManual.Checked)
            {
                _rcs.SetControlMode(ControlMode.Manual);
            }
        }

        private void rdoAuto_CheckedChanged(object sender, EventArgs e)
        {
            if (rdoAuto.Checked)
            {
                _rcs.SetControlMode(ControlMode.Auto);
            }
        }

        // ================== RCS 消息回调 ==================

        private void OnRcsMessage(RcsMessage msg)
        {
            if (msg.Type == RcsMessageType.WorldStateUpdated)
            {
                BeginInvoke(new Action(() =>
                {
                    var snapshot = (WorldStateSnapshotMessage)msg.Payload;
                    _latestRobots = snapshot.Robots;

                    skiaCanvas.Robots = _latestRobots;
                }));
            }
        }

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

            // 让世界(0,0) 在左上角 + margin
            _transformer.BaseOffset = new Point(marginPx, marginPx);

        }

        private void SkiaCanvas_MouseDown(object sender, MouseEventArgs e)
        {
            // 使用左键
            if (e.Button == MouseButtons.Left)
            {
                _isPanning = true;
                _lastMousePoint = e.Location;
                skiaCanvas.Cursor = Cursors.Hand;
            }
        }

        private void SkiaCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isPanning)
            {
                int dx = e.X - _lastMousePoint.X;
                int dy = e.Y - _lastMousePoint.Y;
                _lastMousePoint = e.Location;

                // 更新平移偏移量
                var pan = _transformer.PanOffset;
                _transformer.PanOffset = new Point(
                    pan.X + dx,
                    pan.Y + dy);

                skiaCanvas.Invalidate();
            }
        }

        private void SkiaCanvas_MouseUp(object sender, MouseEventArgs e)
        {
            if (_isPanning && (e.Button == MouseButtons.Left))
            {
                _isPanning = false;
                skiaCanvas.Cursor = Cursors.Default;
            }
        }

        private void SkiaCanvas_MouseWheel(object sender, MouseEventArgs e)
        {
            // 每一档滚轮的缩放比
            float zoomFactor = 1.1f;

            double oldViewScale = _transformer.ViewScale;
            double newViewScale = oldViewScale;

            if (e.Delta > 0)
                newViewScale *= zoomFactor;    // 放大
            else if (e.Delta < 0)
                newViewScale /= zoomFactor;    // 缩小

            // 限制缩放范围，防止太大或太小
            newViewScale = Math.Max(0.2, Math.Min(5.0, newViewScale));

            // 当前总缩放 & 偏移
            double oldScale = _transformer.BaseScale * oldViewScale;
            double newScale = _transformer.BaseScale * newViewScale;

            var baseOffset = _transformer.BaseOffset;
            var oldPan = _transformer.PanOffset;

            // 以鼠标位置为缩放中心：
            // 1. 先求出当前鼠标位置对应的世界坐标
            double worldX = (e.X - (baseOffset.X + oldPan.X)) / oldScale;
            double worldY = (e.Y - (baseOffset.Y + oldPan.Y)) / oldScale;

            // 2. 更新视图缩放
            _transformer.ViewScale = newViewScale;

            // 3. 重新计算 PanOffset，使缩放后同一世界点仍落在同一屏幕点
            float newPanX = (float)(e.X - baseOffset.X - worldX * newScale);
            float newPanY = (float)(e.Y - baseOffset.Y - worldY * newScale);

            // 3. 设置新的 PanOffset
            _transformer.PanOffset = new Point(newPanX, newPanY);

            skiaCanvas.Invalidate();
        }

        // ================== 键盘控制：W 前进一格，A 左转，D 右转 ==================

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_latestRobots == null || _latestRobots.Count == 0)
                return base.ProcessCmdKey(ref msg, keyData);

            var robotId = _latestRobots[0].RobotId; // 目前只有一个机器人

            if (keyData == Keys.W)
            {
                _rcs.ManualControl(robotId, ManualCommand.Forward);
                return true;
            }
            if (keyData == Keys.A)
            {
                _rcs.ManualControl(robotId, ManualCommand.TurnLeft);
                return true;
            }
            if (keyData == Keys.D)
            {
                _rcs.ManualControl(robotId, ManualCommand.TurnRight);
                return true;
            }
            if (keyData == Keys.Space)
            {
                // 空格：急停（只停当前车，或用 StopAllRobots 停所有车）
                _rcs.StopRobot(robotId);
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }


        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _simLoop?.Dispose();
            (_bus as IDisposable)?.Dispose();
            base.OnFormClosing(e);
        }

        //实现恢复网格默认的缩放和平移
        public void ResetTransform(CoordinateTransformer transformer)
        {
            transformer.ViewScale = 1.0;
            transformer.PanOffset = new Point(0, 0);
        }

        //按下这个按钮后，网格会恢复到初始状态
        private void btnReset_Click(object sender, EventArgs e)
        {
            ResetTransform(_transformer);
        }
    }
}