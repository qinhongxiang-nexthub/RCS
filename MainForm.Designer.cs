namespace RCS
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        private System.Windows.Forms.Panel panelControl;
        private System.Windows.Forms.Label lblPanelTitle;
        private System.Windows.Forms.Label lblSpeed;
        private System.Windows.Forms.Button btnSpeedMinus;
        private System.Windows.Forms.Button btnSpeedPlus;
        private System.Windows.Forms.Label lblAcceleration;
        private System.Windows.Forms.Button btnAccMinus;
        private System.Windows.Forms.Button btnAccPlus;
        private System.Windows.Forms.Button btnSerpentine;
        private System.Windows.Forms.RadioButton rdoManual;
        private System.Windows.Forms.RadioButton rdoAuto;
        private System.Windows.Forms.Label lblSpeedValue;
        private System.Windows.Forms.Label lblAccValue;
        private System.Windows.Forms.Label lblPose;
        private System.Windows.Forms.Label lblStatus;
        private System.Windows.Forms.Button button1;
        private System.Windows.Forms.Label lblCurrentCommand;
        private System.Windows.Forms.Button btnStartAll;

        private System.Windows.Forms.Label lblForwardDistance;
        private System.Windows.Forms.TextBox txtForwardDistance;
        private System.Windows.Forms.Label lblTurnAngle;
        private System.Windows.Forms.TextBox txtTurnAngleDegrees;
        private System.Windows.Forms.Button btnManualForward;
        private System.Windows.Forms.Button btnManualTurnLeft;
        private System.Windows.Forms.Button btnManualTurnRight;
        private System.Windows.Forms.Button btnObstacleMode;

        // ===== 新增：交通控制 UI =====
        private System.Windows.Forms.ComboBox cmbPathAlgo;
        private System.Windows.Forms.Button btnRandomMove;

        // 右侧绘图区域（Skia）
        private RCS.UI.Skia.SkiaCanvasHost skiaCanvas;

        // ===== 布局容器 =====
        private System.Windows.Forms.TableLayoutPanel tlpPanelRoot;
        private System.Windows.Forms.GroupBox grpParams;
        private System.Windows.Forms.TableLayoutPanel tlpParams;
        private System.Windows.Forms.GroupBox grpManual;
        private System.Windows.Forms.TableLayoutPanel tlpManual;
        private System.Windows.Forms.FlowLayoutPanel flpTurnButtons;
        private System.Windows.Forms.GroupBox grpMode;
        private System.Windows.Forms.FlowLayoutPanel flpMode;
        private System.Windows.Forms.GroupBox grpAuto;
        private System.Windows.Forms.TableLayoutPanel tlpAuto;

        // ===== 新增：机器人管理（左侧）=====
        private System.Windows.Forms.GroupBox grpRobots;
        private System.Windows.Forms.TableLayoutPanel tlpRobots;
        private System.Windows.Forms.Label lblRobotX;
        private System.Windows.Forms.TextBox txtRobotX;
        private System.Windows.Forms.Label lblRobotY;
        private System.Windows.Forms.TextBox txtRobotY;
        private System.Windows.Forms.Button btnAddRobot;
        private System.Windows.Forms.Button btnRemoveRobot;
        private System.Windows.Forms.Label lblBatchCount;
        private System.Windows.Forms.TextBox txtBatchCount;
        private System.Windows.Forms.Button btnBatchAddRobots;

        // ===== 新增：右侧 Split + 机器人列表侧栏 =====
        private System.Windows.Forms.SplitContainer splitRight;
        private System.Windows.Forms.GroupBox grpRobotList;
        private System.Windows.Forms.TableLayoutPanel tlpRobotRight;

        private System.Windows.Forms.GroupBox grpSelectedRobot;
        private System.Windows.Forms.Label lblSelectedRobotId;

        private System.Windows.Forms.ListView lvRobotIds;
        private System.Windows.Forms.ColumnHeader colRobotId;
        private System.Windows.Forms.ColumnHeader colCompletedTasks;
        private System.Windows.Forms.Label lblThroughput;

        private System.Windows.Forms.GroupBox grpRobotStatus;
        private System.Windows.Forms.ListView lvRobotStatus;
        private System.Windows.Forms.ColumnHeader colRobotStatusKey;
        private System.Windows.Forms.ColumnHeader colRobotStatusValue;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }

            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            this.panelControl = new System.Windows.Forms.Panel();
            this.tlpPanelRoot = new System.Windows.Forms.TableLayoutPanel();
            this.lblPanelTitle = new System.Windows.Forms.Label();
            this.grpParams = new System.Windows.Forms.GroupBox();
            this.tlpParams = new System.Windows.Forms.TableLayoutPanel();
            this.lblSpeed = new System.Windows.Forms.Label();
            this.lblSpeedValue = new System.Windows.Forms.Label();
            this.btnSpeedMinus = new System.Windows.Forms.Button();
            this.btnSpeedPlus = new System.Windows.Forms.Button();
            this.lblAcceleration = new System.Windows.Forms.Label();
            this.lblAccValue = new System.Windows.Forms.Label();
            this.btnAccMinus = new System.Windows.Forms.Button();
            this.btnAccPlus = new System.Windows.Forms.Button();
            this.grpManual = new System.Windows.Forms.GroupBox();
            this.tlpManual = new System.Windows.Forms.TableLayoutPanel();
            this.lblForwardDistance = new System.Windows.Forms.Label();
            this.txtForwardDistance = new System.Windows.Forms.TextBox();
            this.btnManualForward = new System.Windows.Forms.Button();
            this.lblTurnAngle = new System.Windows.Forms.Label();
            this.txtTurnAngleDegrees = new System.Windows.Forms.TextBox();
            this.flpTurnButtons = new System.Windows.Forms.FlowLayoutPanel();
            this.btnManualTurnLeft = new System.Windows.Forms.Button();
            this.btnManualTurnRight = new System.Windows.Forms.Button();
            this.grpMode = new System.Windows.Forms.GroupBox();
            this.flpMode = new System.Windows.Forms.FlowLayoutPanel();
            this.rdoManual = new System.Windows.Forms.RadioButton();
            this.rdoAuto = new System.Windows.Forms.RadioButton();
            this.button1 = new System.Windows.Forms.Button();
            this.btnStartAll = new System.Windows.Forms.Button();
            this.grpAuto = new System.Windows.Forms.GroupBox();
            this.tlpAuto = new System.Windows.Forms.TableLayoutPanel();
            this.btnSerpentine = new System.Windows.Forms.Button();
            this.cmbPathAlgo = new System.Windows.Forms.ComboBox();
            this.btnRandomMove = new System.Windows.Forms.Button();
            this.btnObstacleMode = new System.Windows.Forms.Button();
            this.grpRobots = new System.Windows.Forms.GroupBox();
            this.tlpRobots = new System.Windows.Forms.TableLayoutPanel();
            this.lblRobotX = new System.Windows.Forms.Label();
            this.txtRobotX = new System.Windows.Forms.TextBox();
            this.lblRobotY = new System.Windows.Forms.Label();
            this.txtRobotY = new System.Windows.Forms.TextBox();
            this.btnAddRobot = new System.Windows.Forms.Button();
            this.lblBatchCount = new System.Windows.Forms.Label();
            this.txtBatchCount = new System.Windows.Forms.TextBox();
            this.btnBatchAddRobots = new System.Windows.Forms.Button();
            this.btnRemoveRobot = new System.Windows.Forms.Button();
            this.lblPose = new System.Windows.Forms.Label();
            this.lblStatus = new System.Windows.Forms.Label();
            this.lblCurrentCommand = new System.Windows.Forms.Label();
            this.splitRight = new System.Windows.Forms.SplitContainer();
            this.skiaCanvas = new RCS.UI.Skia.SkiaCanvasHost();
            this.grpRobotList = new System.Windows.Forms.GroupBox();
            this.tlpRobotRight = new System.Windows.Forms.TableLayoutPanel();
            this.grpSelectedRobot = new System.Windows.Forms.GroupBox();
            this.lblSelectedRobotId = new System.Windows.Forms.Label();
            this.lvRobotIds = new System.Windows.Forms.ListView();
            this.colRobotId = ((System.Windows.Forms.ColumnHeader)(new System.Windows.Forms.ColumnHeader()));
            this.colCompletedTasks = ((System.Windows.Forms.ColumnHeader)(new System.Windows.Forms.ColumnHeader()));
            this.lblThroughput = new System.Windows.Forms.Label();
            this.grpRobotStatus = new System.Windows.Forms.GroupBox();
            this.lvRobotStatus = new System.Windows.Forms.ListView();
            this.colRobotStatusKey = ((System.Windows.Forms.ColumnHeader)(new System.Windows.Forms.ColumnHeader()));
            this.colRobotStatusValue = ((System.Windows.Forms.ColumnHeader)(new System.Windows.Forms.ColumnHeader()));
            this.panelControl.SuspendLayout();
            this.tlpPanelRoot.SuspendLayout();
            this.grpParams.SuspendLayout();
            this.tlpParams.SuspendLayout();
            this.grpManual.SuspendLayout();
            this.tlpManual.SuspendLayout();
            this.flpTurnButtons.SuspendLayout();
            this.grpMode.SuspendLayout();
            this.flpMode.SuspendLayout();
            this.grpAuto.SuspendLayout();
            this.tlpAuto.SuspendLayout();
            this.grpRobots.SuspendLayout();
            this.tlpRobots.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.splitRight)).BeginInit();
            this.splitRight.Panel1.SuspendLayout();
            this.splitRight.Panel2.SuspendLayout();
            this.splitRight.SuspendLayout();
            this.grpRobotList.SuspendLayout();
            this.tlpRobotRight.SuspendLayout();
            this.grpSelectedRobot.SuspendLayout();
            this.grpRobotStatus.SuspendLayout();
            this.SuspendLayout();
            // 
            // panelControl
            // 
            this.panelControl.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.panelControl.Controls.Add(this.tlpPanelRoot);
            this.panelControl.Dock = System.Windows.Forms.DockStyle.Left;
            this.panelControl.Location = new System.Drawing.Point(0, 0);
            this.panelControl.Name = "panelControl";
            this.panelControl.Padding = new System.Windows.Forms.Padding(10);
            this.panelControl.Size = new System.Drawing.Size(380, 900);
            this.panelControl.TabIndex = 0;
            // 
            // tlpPanelRoot
            // 
            this.tlpPanelRoot.ColumnCount = 1;
            this.tlpPanelRoot.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tlpPanelRoot.Controls.Add(this.lblPanelTitle, 0, 0);
            this.tlpPanelRoot.Controls.Add(this.grpParams, 0, 1);
            this.tlpPanelRoot.Controls.Add(this.grpManual, 0, 2);
            this.tlpPanelRoot.Controls.Add(this.grpMode, 0, 3);
            this.tlpPanelRoot.Controls.Add(this.grpAuto, 0, 4);
            this.tlpPanelRoot.Controls.Add(this.grpRobots, 0, 5);
            this.tlpPanelRoot.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tlpPanelRoot.Location = new System.Drawing.Point(10, 10);
            this.tlpPanelRoot.Margin = new System.Windows.Forms.Padding(0);
            this.tlpPanelRoot.Name = "tlpPanelRoot";
            this.tlpPanelRoot.RowCount = 7;
            this.tlpPanelRoot.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 40F));
            this.tlpPanelRoot.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpPanelRoot.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpPanelRoot.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpPanelRoot.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpPanelRoot.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpPanelRoot.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tlpPanelRoot.Size = new System.Drawing.Size(358, 878);
            this.tlpPanelRoot.TabIndex = 0;
            // 
            // lblPanelTitle
            // 
            this.lblPanelTitle.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblPanelTitle.Font = new System.Drawing.Font("微软雅黑", 11F, System.Drawing.FontStyle.Bold);
            this.lblPanelTitle.Location = new System.Drawing.Point(0, 0);
            this.lblPanelTitle.Margin = new System.Windows.Forms.Padding(0, 0, 0, 6);
            this.lblPanelTitle.Name = "lblPanelTitle";
            this.lblPanelTitle.Size = new System.Drawing.Size(358, 34);
            this.lblPanelTitle.TabIndex = 0;
            this.lblPanelTitle.Text = "机器人控制面板";
            this.lblPanelTitle.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // grpParams
            // 
            this.grpParams.AutoSize = true;
            this.grpParams.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
            this.grpParams.Controls.Add(this.tlpParams);
            this.grpParams.Dock = System.Windows.Forms.DockStyle.Top;
            this.grpParams.Location = new System.Drawing.Point(3, 43);
            this.grpParams.Name = "grpParams";
            this.grpParams.Padding = new System.Windows.Forms.Padding(10);
            this.grpParams.Size = new System.Drawing.Size(352, 109);
            this.grpParams.TabIndex = 1;
            this.grpParams.TabStop = false;
            this.grpParams.Text = "参数";
            // 
            // tlpParams
            // 
            this.tlpParams.AutoSize = true;
            this.tlpParams.ColumnCount = 4;
            this.tlpParams.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 70F));
            this.tlpParams.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tlpParams.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tlpParams.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tlpParams.Controls.Add(this.lblSpeed, 0, 0);
            this.tlpParams.Controls.Add(this.lblSpeedValue, 1, 0);
            this.tlpParams.Controls.Add(this.btnSpeedMinus, 2, 0);
            this.tlpParams.Controls.Add(this.btnSpeedPlus, 3, 0);
            this.tlpParams.Controls.Add(this.lblAcceleration, 0, 1);
            this.tlpParams.Controls.Add(this.lblAccValue, 1, 1);
            this.tlpParams.Controls.Add(this.btnAccMinus, 2, 1);
            this.tlpParams.Controls.Add(this.btnAccPlus, 3, 1);
            this.tlpParams.Dock = System.Windows.Forms.DockStyle.Top;
            this.tlpParams.Location = new System.Drawing.Point(10, 31);
            this.tlpParams.Name = "tlpParams";
            this.tlpParams.RowCount = 2;
            this.tlpParams.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpParams.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpParams.Size = new System.Drawing.Size(332, 68);
            this.tlpParams.TabIndex = 0;
            // 
            // lblSpeed
            // 
            this.lblSpeed.AutoSize = true;
            this.lblSpeed.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblSpeed.Location = new System.Drawing.Point(3, 0);
            this.lblSpeed.Name = "lblSpeed";
            this.lblSpeed.Size = new System.Drawing.Size(64, 36);
            this.lblSpeed.TabIndex = 0;
            this.lblSpeed.Text = "目标速度";
            // 
            // lblSpeedValue
            // 
            this.lblSpeedValue.AutoSize = true;
            this.lblSpeedValue.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblSpeedValue.Location = new System.Drawing.Point(73, 0);
            this.lblSpeedValue.Name = "lblSpeedValue";
            this.lblSpeedValue.Size = new System.Drawing.Size(192, 36);
            this.lblSpeedValue.TabIndex = 1;
            this.lblSpeedValue.Text = "1.5 m/s";
            // 
            // btnSpeedMinus
            // 
            this.btnSpeedMinus.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnSpeedMinus.Location = new System.Drawing.Point(271, 3);
            this.btnSpeedMinus.Name = "btnSpeedMinus";
            this.btnSpeedMinus.Size = new System.Drawing.Size(26, 30);
            this.btnSpeedMinus.TabIndex = 2;
            this.btnSpeedMinus.Text = "-";
            this.btnSpeedMinus.UseVisualStyleBackColor = true;
            this.btnSpeedMinus.Click += new System.EventHandler(this.btnSpeedMinus_Click);
            // 
            // btnSpeedPlus
            // 
            this.btnSpeedPlus.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnSpeedPlus.Location = new System.Drawing.Point(303, 3);
            this.btnSpeedPlus.Name = "btnSpeedPlus";
            this.btnSpeedPlus.Size = new System.Drawing.Size(26, 30);
            this.btnSpeedPlus.TabIndex = 3;
            this.btnSpeedPlus.Text = "+";
            this.btnSpeedPlus.UseVisualStyleBackColor = true;
            this.btnSpeedPlus.Click += new System.EventHandler(this.btnSpeedPlus_Click);
            // 
            // lblAcceleration
            // 
            this.lblAcceleration.AutoSize = true;
            this.lblAcceleration.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblAcceleration.Location = new System.Drawing.Point(3, 36);
            this.lblAcceleration.Name = "lblAcceleration";
            this.lblAcceleration.Size = new System.Drawing.Size(64, 32);
            this.lblAcceleration.TabIndex = 4;
            this.lblAcceleration.Text = "加速度";
            // 
            // lblAccValue
            // 
            this.lblAccValue.AutoSize = true;
            this.lblAccValue.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblAccValue.Location = new System.Drawing.Point(73, 36);
            this.lblAccValue.Name = "lblAccValue";
            this.lblAccValue.Size = new System.Drawing.Size(192, 32);
            this.lblAccValue.TabIndex = 5;
            this.lblAccValue.Text = "0 m/s²";
            // 
            // btnAccMinus
            // 
            this.btnAccMinus.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnAccMinus.Location = new System.Drawing.Point(271, 39);
            this.btnAccMinus.Name = "btnAccMinus";
            this.btnAccMinus.Size = new System.Drawing.Size(26, 26);
            this.btnAccMinus.TabIndex = 6;
            this.btnAccMinus.Text = "-";
            this.btnAccMinus.UseVisualStyleBackColor = true;
            this.btnAccMinus.Click += new System.EventHandler(this.btnAccMinus_Click);
            // 
            // btnAccPlus
            // 
            this.btnAccPlus.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnAccPlus.Location = new System.Drawing.Point(303, 39);
            this.btnAccPlus.Name = "btnAccPlus";
            this.btnAccPlus.Size = new System.Drawing.Size(26, 26);
            this.btnAccPlus.TabIndex = 7;
            this.btnAccPlus.Text = "+";
            this.btnAccPlus.UseVisualStyleBackColor = true;
            this.btnAccPlus.Click += new System.EventHandler(this.btnAccPlus_Click);
            // 
            // grpManual
            // 
            this.grpManual.AutoSize = true;
            this.grpManual.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
            this.grpManual.Controls.Add(this.tlpManual);
            this.grpManual.Dock = System.Windows.Forms.DockStyle.Top;
            this.grpManual.Location = new System.Drawing.Point(3, 158);
            this.grpManual.Name = "grpManual";
            this.grpManual.Padding = new System.Windows.Forms.Padding(10);
            this.grpManual.Size = new System.Drawing.Size(352, 118);
            this.grpManual.TabIndex = 2;
            this.grpManual.TabStop = false;
            this.grpManual.Text = "手动指令";
            // 
            // tlpManual
            // 
            this.tlpManual.AutoSize = true;
            this.tlpManual.ColumnCount = 3;
            this.tlpManual.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 110F));
            this.tlpManual.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 70F));
            this.tlpManual.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tlpManual.Controls.Add(this.lblForwardDistance, 0, 0);
            this.tlpManual.Controls.Add(this.txtForwardDistance, 1, 0);
            this.tlpManual.Controls.Add(this.btnManualForward, 2, 0);
            this.tlpManual.Controls.Add(this.lblTurnAngle, 0, 1);
            this.tlpManual.Controls.Add(this.txtTurnAngleDegrees, 1, 1);
            this.tlpManual.Controls.Add(this.flpTurnButtons, 2, 1);
            this.tlpManual.Dock = System.Windows.Forms.DockStyle.Top;
            this.tlpManual.Location = new System.Drawing.Point(10, 31);
            this.tlpManual.Name = "tlpManual";
            this.tlpManual.RowCount = 2;
            this.tlpManual.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpManual.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpManual.Size = new System.Drawing.Size(332, 77);
            this.tlpManual.TabIndex = 0;
            // 
            // lblForwardDistance
            // 
            this.lblForwardDistance.AutoSize = true;
            this.lblForwardDistance.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblForwardDistance.Location = new System.Drawing.Point(3, 0);
            this.lblForwardDistance.Name = "lblForwardDistance";
            this.lblForwardDistance.Size = new System.Drawing.Size(104, 36);
            this.lblForwardDistance.TabIndex = 0;
            this.lblForwardDistance.Text = "前进距离(米)：";
            // 
            // txtForwardDistance
            // 
            this.txtForwardDistance.Location = new System.Drawing.Point(113, 3);
            this.txtForwardDistance.Name = "txtForwardDistance";
            this.txtForwardDistance.Size = new System.Drawing.Size(60, 28);
            this.txtForwardDistance.TabIndex = 1;
            this.txtForwardDistance.Text = "1.0";
            // 
            // btnManualForward
            // 
            this.btnManualForward.Location = new System.Drawing.Point(183, 3);
            this.btnManualForward.Name = "btnManualForward";
            this.btnManualForward.Size = new System.Drawing.Size(90, 28);
            this.btnManualForward.TabIndex = 2;
            this.btnManualForward.Text = "前进";
            this.btnManualForward.UseVisualStyleBackColor = true;
            this.btnManualForward.Click += new System.EventHandler(this.btnManualForward_Click);
            // 
            // lblTurnAngle
            // 
            this.lblTurnAngle.AutoSize = true;
            this.lblTurnAngle.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblTurnAngle.Location = new System.Drawing.Point(3, 36);
            this.lblTurnAngle.Name = "lblTurnAngle";
            this.lblTurnAngle.Size = new System.Drawing.Size(104, 41);
            this.lblTurnAngle.TabIndex = 3;
            this.lblTurnAngle.Text = "转向角度(度)：";
            // 
            // txtTurnAngleDegrees
            // 
            this.txtTurnAngleDegrees.Location = new System.Drawing.Point(113, 39);
            this.txtTurnAngleDegrees.Name = "txtTurnAngleDegrees";
            this.txtTurnAngleDegrees.Size = new System.Drawing.Size(60, 28);
            this.txtTurnAngleDegrees.TabIndex = 4;
            this.txtTurnAngleDegrees.Text = "90";
            // 
            // flpTurnButtons
            // 
            this.flpTurnButtons.AutoSize = true;
            this.flpTurnButtons.Controls.Add(this.btnManualTurnLeft);
            this.flpTurnButtons.Controls.Add(this.btnManualTurnRight);
            this.flpTurnButtons.Dock = System.Windows.Forms.DockStyle.Fill;
            this.flpTurnButtons.Location = new System.Drawing.Point(180, 36);
            this.flpTurnButtons.Margin = new System.Windows.Forms.Padding(0);
            this.flpTurnButtons.Name = "flpTurnButtons";
            this.flpTurnButtons.Size = new System.Drawing.Size(152, 41);
            this.flpTurnButtons.TabIndex = 5;
            this.flpTurnButtons.WrapContents = false;
            // 
            // btnManualTurnLeft
            // 
            this.btnManualTurnLeft.Location = new System.Drawing.Point(3, 3);
            this.btnManualTurnLeft.Name = "btnManualTurnLeft";
            this.btnManualTurnLeft.Size = new System.Drawing.Size(60, 35);
            this.btnManualTurnLeft.TabIndex = 0;
            this.btnManualTurnLeft.Text = "左转";
            this.btnManualTurnLeft.UseVisualStyleBackColor = true;
            this.btnManualTurnLeft.Click += new System.EventHandler(this.btnManualTurnLeft_Click);
            // 
            // btnManualTurnRight
            // 
            this.btnManualTurnRight.Location = new System.Drawing.Point(69, 3);
            this.btnManualTurnRight.Name = "btnManualTurnRight";
            this.btnManualTurnRight.Size = new System.Drawing.Size(60, 35);
            this.btnManualTurnRight.TabIndex = 1;
            this.btnManualTurnRight.Text = "右转";
            this.btnManualTurnRight.UseVisualStyleBackColor = true;
            this.btnManualTurnRight.Click += new System.EventHandler(this.btnManualTurnRight_Click);
            // 
            // grpMode
            // 
            this.grpMode.AutoSize = true;
            this.grpMode.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
            this.grpMode.Controls.Add(this.flpMode);
            this.grpMode.Dock = System.Windows.Forms.DockStyle.Top;
            this.grpMode.Location = new System.Drawing.Point(3, 282);
            this.grpMode.Name = "grpMode";
            this.grpMode.Padding = new System.Windows.Forms.Padding(10);
            this.grpMode.Size = new System.Drawing.Size(352, 79);
            this.grpMode.TabIndex = 3;
            this.grpMode.TabStop = false;
            this.grpMode.Text = "模式";
            // 
            // flpMode
            // 
            this.flpMode.AutoSize = true;
            this.flpMode.Controls.Add(this.rdoManual);
            this.flpMode.Controls.Add(this.rdoAuto);
            this.flpMode.Controls.Add(this.button1);
            this.flpMode.Controls.Add(this.btnStartAll);
            this.flpMode.Dock = System.Windows.Forms.DockStyle.Top;
            this.flpMode.Location = new System.Drawing.Point(10, 31);
            this.flpMode.Name = "flpMode";
            this.flpMode.Size = new System.Drawing.Size(332, 38);
            this.flpMode.TabIndex = 0;
            // 
            // rdoManual
            // 
            this.rdoManual.AutoSize = true;
            this.rdoManual.Checked = true;
            this.rdoManual.Location = new System.Drawing.Point(3, 3);
            this.rdoManual.Name = "rdoManual";
            this.rdoManual.Size = new System.Drawing.Size(69, 22);
            this.rdoManual.TabIndex = 0;
            this.rdoManual.TabStop = true;
            this.rdoManual.Text = "手动";
            this.rdoManual.UseVisualStyleBackColor = true;
            this.rdoManual.CheckedChanged += new System.EventHandler(this.rdoManual_CheckedChanged);
            // 
            // rdoAuto
            // 
            this.rdoAuto.AutoSize = true;
            this.rdoAuto.Location = new System.Drawing.Point(78, 3);
            this.rdoAuto.Name = "rdoAuto";
            this.rdoAuto.Size = new System.Drawing.Size(69, 22);
            this.rdoAuto.TabIndex = 1;
            this.rdoAuto.Text = "自动";
            this.rdoAuto.UseVisualStyleBackColor = true;
            this.rdoAuto.CheckedChanged += new System.EventHandler(this.rdoAuto_CheckedChanged);
            // 
            // button1
            // 
            this.button1.Location = new System.Drawing.Point(153, 3);
            this.button1.Name = "button1";
            this.button1.Size = new System.Drawing.Size(80, 32);
            this.button1.TabIndex = 2;
            this.button1.Text = "复位";
            this.button1.UseVisualStyleBackColor = true;
            this.button1.Click += new System.EventHandler(this.btnReset_Click);
            // 
            // btnStartAll
            // 
            this.btnStartAll.Location = new System.Drawing.Point(239, 3);
            this.btnStartAll.Name = "btnStartAll";
            this.btnStartAll.Size = new System.Drawing.Size(80, 32);
            this.btnStartAll.TabIndex = 3;
            this.btnStartAll.Text = "启动";
            this.btnStartAll.UseVisualStyleBackColor = true;
            this.btnStartAll.Click += new System.EventHandler(this.btnStartAll_Click);
            // 
            // grpAuto
            // 
            this.grpAuto.AutoSize = true;
            this.grpAuto.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
            this.grpAuto.Controls.Add(this.tlpAuto);
            this.grpAuto.Dock = System.Windows.Forms.DockStyle.Top;
            this.grpAuto.Location = new System.Drawing.Point(3, 367);
            this.grpAuto.Name = "grpAuto";
            this.grpAuto.Padding = new System.Windows.Forms.Padding(10);
            this.grpAuto.Size = new System.Drawing.Size(352, 179);
            this.grpAuto.TabIndex = 4;
            this.grpAuto.TabStop = false;
            this.grpAuto.Text = "自动任务";
            // 
            // tlpAuto
            // 
            this.tlpAuto.AutoSize = true;
            this.tlpAuto.ColumnCount = 2;
            this.tlpAuto.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tlpAuto.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tlpAuto.Controls.Add(this.btnSerpentine, 0, 0);
            this.tlpAuto.Controls.Add(this.cmbPathAlgo, 1, 0);
            this.tlpAuto.Controls.Add(this.btnRandomMove, 0, 1);
            this.tlpAuto.Controls.Add(this.btnObstacleMode, 0, 2);
            this.tlpAuto.Dock = System.Windows.Forms.DockStyle.Top;
            this.tlpAuto.Location = new System.Drawing.Point(10, 31);
            this.tlpAuto.Name = "tlpAuto";
            this.tlpAuto.RowCount = 3;
            this.tlpAuto.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpAuto.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpAuto.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpAuto.Size = new System.Drawing.Size(332, 138);
            this.tlpAuto.TabIndex = 0;
            // 
            // btnSerpentine
            // 
            this.btnSerpentine.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnSerpentine.Location = new System.Drawing.Point(3, 3);
            this.btnSerpentine.Name = "btnSerpentine";
            this.btnSerpentine.Size = new System.Drawing.Size(160, 40);
            this.btnSerpentine.TabIndex = 0;
            this.btnSerpentine.Text = "蛇形移动";
            this.btnSerpentine.UseVisualStyleBackColor = true;
            this.btnSerpentine.Click += new System.EventHandler(this.btnSerpentine_Click);
            // 
            // cmbPathAlgo
            // 
            this.cmbPathAlgo.Dock = System.Windows.Forms.DockStyle.Fill;
            this.cmbPathAlgo.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cmbPathAlgo.FormattingEnabled = true;
            this.cmbPathAlgo.Items.AddRange(new object[] {
            "A*",
            "Dijkstra"});
            this.cmbPathAlgo.Location = new System.Drawing.Point(169, 3);
            this.cmbPathAlgo.Name = "cmbPathAlgo";
            this.cmbPathAlgo.Size = new System.Drawing.Size(160, 26);
            this.cmbPathAlgo.TabIndex = 1;
            // 
            // btnRandomMove
            // 
            this.tlpAuto.SetColumnSpan(this.btnRandomMove, 2);
            this.btnRandomMove.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnRandomMove.Location = new System.Drawing.Point(3, 49);
            this.btnRandomMove.Name = "btnRandomMove";
            this.btnRandomMove.Size = new System.Drawing.Size(326, 40);
            this.btnRandomMove.TabIndex = 2;
            this.btnRandomMove.Text = "随机移动";
            this.btnRandomMove.UseVisualStyleBackColor = true;
            this.btnRandomMove.Click += new System.EventHandler(this.btnRandomMove_Click);
            // 
            // btnObstacleMode
            // 
            this.tlpAuto.SetColumnSpan(this.btnObstacleMode, 2);
            this.btnObstacleMode.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnObstacleMode.Location = new System.Drawing.Point(3, 95);
            this.btnObstacleMode.Name = "btnObstacleMode";
            this.btnObstacleMode.Size = new System.Drawing.Size(326, 40);
            this.btnObstacleMode.TabIndex = 3;
            this.btnObstacleMode.Text = "设置障碍：关";
            this.btnObstacleMode.UseVisualStyleBackColor = true;
            this.btnObstacleMode.Click += new System.EventHandler(this.btnObstacleMode_Click);
            // 
            // grpRobots
            // 
            this.grpRobots.AutoSize = true;
            this.grpRobots.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
            this.grpRobots.Controls.Add(this.tlpRobots);
            this.grpRobots.Dock = System.Windows.Forms.DockStyle.Top;
            this.grpRobots.Location = new System.Drawing.Point(3, 552);
            this.grpRobots.Name = "grpRobots";
            this.grpRobots.Padding = new System.Windows.Forms.Padding(10);
            this.grpRobots.Size = new System.Drawing.Size(352, 163);
            this.grpRobots.TabIndex = 5;
            this.grpRobots.TabStop = false;
            this.grpRobots.Text = "机器人管理";
            // 
            // tlpRobots
            // 
            this.tlpRobots.AutoSize = true;
            this.tlpRobots.ColumnCount = 4;
            this.tlpRobots.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 28F));
            this.tlpRobots.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tlpRobots.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 28F));
            this.tlpRobots.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tlpRobots.Controls.Add(this.lblRobotX, 0, 0);
            this.tlpRobots.Controls.Add(this.txtRobotX, 1, 0);
            this.tlpRobots.Controls.Add(this.lblRobotY, 2, 0);
            this.tlpRobots.Controls.Add(this.txtRobotY, 3, 0);
            this.tlpRobots.Controls.Add(this.btnAddRobot, 0, 1);
            this.tlpRobots.Controls.Add(this.btnRemoveRobot, 2, 1);
            this.tlpRobots.Controls.Add(this.lblBatchCount, 0, 2);
            this.tlpRobots.Controls.Add(this.txtBatchCount, 1, 2);
            this.tlpRobots.Controls.Add(this.btnBatchAddRobots, 2, 2);
            this.tlpRobots.Dock = System.Windows.Forms.DockStyle.Top;
            this.tlpRobots.Location = new System.Drawing.Point(10, 31);
            this.tlpRobots.Name = "tlpRobots";
            this.tlpRobots.RowCount = 3;
            this.tlpRobots.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpRobots.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpRobots.RowStyles.Add(new System.Windows.Forms.RowStyle());
            this.tlpRobots.Size = new System.Drawing.Size(332, 122);
            this.tlpRobots.TabIndex = 0;
            // 
            // lblRobotX
            // 
            this.lblRobotX.AutoSize = true;
            this.lblRobotX.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblRobotX.Location = new System.Drawing.Point(3, 0);
            this.lblRobotX.Name = "lblRobotX";
            this.lblRobotX.Size = new System.Drawing.Size(22, 34);
            this.lblRobotX.TabIndex = 0;
            this.lblRobotX.Text = "X";
            // 
            // txtRobotX
            // 
            this.txtRobotX.Dock = System.Windows.Forms.DockStyle.Fill;
            this.txtRobotX.Location = new System.Drawing.Point(31, 3);
            this.txtRobotX.Name = "txtRobotX";
            this.txtRobotX.Size = new System.Drawing.Size(132, 28);
            this.txtRobotX.TabIndex = 1;
            this.txtRobotX.Text = "0.275";
            // 
            // lblRobotY
            // 
            this.lblRobotY.AutoSize = true;
            this.lblRobotY.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblRobotY.Location = new System.Drawing.Point(169, 0);
            this.lblRobotY.Name = "lblRobotY";
            this.lblRobotY.Size = new System.Drawing.Size(22, 34);
            this.lblRobotY.TabIndex = 2;
            this.lblRobotY.Text = "Y";
            // 
            // txtRobotY
            // 
            this.txtRobotY.Dock = System.Windows.Forms.DockStyle.Fill;
            this.txtRobotY.Location = new System.Drawing.Point(197, 3);
            this.txtRobotY.Name = "txtRobotY";
            this.txtRobotY.Size = new System.Drawing.Size(132, 28);
            this.txtRobotY.TabIndex = 3;
            this.txtRobotY.Text = "0.275";
            // 
            // btnAddRobot
            // 
            this.tlpRobots.SetColumnSpan(this.btnAddRobot, 2);
            this.btnAddRobot.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnAddRobot.Location = new System.Drawing.Point(3, 37);
            this.btnAddRobot.Name = "btnAddRobot";
            this.btnAddRobot.Size = new System.Drawing.Size(160, 38);
            this.btnAddRobot.TabIndex = 4;
            this.btnAddRobot.Text = "增加机器人";
            this.btnAddRobot.UseVisualStyleBackColor = true;
            this.btnAddRobot.Click += new System.EventHandler(this.btnAddRobot_Click);
            // 
            // btnRemoveRobot
            // 
            this.tlpRobots.SetColumnSpan(this.btnRemoveRobot, 2);
            this.btnRemoveRobot.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnRemoveRobot.Location = new System.Drawing.Point(169, 37);
            this.btnRemoveRobot.Name = "btnRemoveRobot";
            this.btnRemoveRobot.Size = new System.Drawing.Size(160, 38);
            this.btnRemoveRobot.TabIndex = 5;
            this.btnRemoveRobot.Text = "删除机器人";
            this.btnRemoveRobot.UseVisualStyleBackColor = true;
            this.btnRemoveRobot.Click += new System.EventHandler(this.btnRemoveRobot_Click);
            // 
            // lblBatchCount
            // 
            this.lblBatchCount.AutoSize = true;
            this.lblBatchCount.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblBatchCount.Location = new System.Drawing.Point(3, 78);
            this.lblBatchCount.Name = "lblBatchCount";
            this.lblBatchCount.Size = new System.Drawing.Size(22, 38);
            this.lblBatchCount.TabIndex = 6;
            this.lblBatchCount.Text = "N";
            this.lblBatchCount.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // txtBatchCount
            // 
            this.txtBatchCount.Dock = System.Windows.Forms.DockStyle.Fill;
            this.txtBatchCount.Location = new System.Drawing.Point(31, 81);
            this.txtBatchCount.Name = "txtBatchCount";
            this.txtBatchCount.Size = new System.Drawing.Size(132, 28);
            this.txtBatchCount.TabIndex = 7;
            this.txtBatchCount.Text = "30";
            // 
            // btnBatchAddRobots
            // 
            this.tlpRobots.SetColumnSpan(this.btnBatchAddRobots, 2);
            this.btnBatchAddRobots.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnBatchAddRobots.Location = new System.Drawing.Point(169, 81);
            this.btnBatchAddRobots.Name = "btnBatchAddRobots";
            this.btnBatchAddRobots.Size = new System.Drawing.Size(160, 38);
            this.btnBatchAddRobots.TabIndex = 8;
            this.btnBatchAddRobots.Text = "批量添加";
            this.btnBatchAddRobots.UseVisualStyleBackColor = true;
            this.btnBatchAddRobots.Click += new System.EventHandler(this.btnBatchAddRobots_Click);
            // 
            // lblPose
            // 
            this.lblPose.AutoSize = true;
            this.lblPose.Location = new System.Drawing.Point(3, 0);
            this.lblPose.Name = "lblPose";
            this.lblPose.Size = new System.Drawing.Size(251, 18);
            this.lblPose.TabIndex = 0;
            this.lblPose.Text = "坐标：(0.00, 0.00) 朝向：右";
            // 
            // lblStatus
            // 
            this.lblStatus.AutoSize = true;
            this.lblStatus.Location = new System.Drawing.Point(3, 18);
            this.lblStatus.Name = "lblStatus";
            this.lblStatus.Size = new System.Drawing.Size(98, 18);
            this.lblStatus.TabIndex = 1;
            this.lblStatus.Text = "当前无任务";
            // 
            // lblCurrentCommand
            // 
            this.lblCurrentCommand.Dock = System.Windows.Forms.DockStyle.Top;
            this.lblCurrentCommand.Location = new System.Drawing.Point(3, 36);
            this.lblCurrentCommand.Name = "lblCurrentCommand";
            this.lblCurrentCommand.Size = new System.Drawing.Size(326, 40);
            this.lblCurrentCommand.TabIndex = 2;
            this.lblCurrentCommand.Text = "当前命令：无";
            // 
            // splitRight
            // 
            this.splitRight.Dock = System.Windows.Forms.DockStyle.Fill;
            this.splitRight.Location = new System.Drawing.Point(380, 0);
            this.splitRight.Name = "splitRight";
            // 
            // splitRight.Panel1
            // 
            this.splitRight.Panel1.Controls.Add(this.skiaCanvas);
            // 
            // splitRight.Panel2
            // 
            this.splitRight.Panel2.Controls.Add(this.grpRobotList);
            this.splitRight.Size = new System.Drawing.Size(1020, 900);
            this.splitRight.SplitterDistance = 340;
            this.splitRight.TabIndex = 0;
            // 
            // skiaCanvas
            // 
            this.skiaCanvas.Dock = System.Windows.Forms.DockStyle.Fill;
            this.skiaCanvas.Location = new System.Drawing.Point(0, 0);
            this.skiaCanvas.Map = null;
            this.skiaCanvas.Name = "skiaCanvas";
            this.skiaCanvas.PathCells = null;
            this.skiaCanvas.PathsByRobot = null;
            this.skiaCanvas.Robots = null;
            this.skiaCanvas.Size = new System.Drawing.Size(340, 900);
            this.skiaCanvas.TabIndex = 1;
            this.skiaCanvas.TargetCell = null;
            this.skiaCanvas.Transformer = null;
            // 
            // grpRobotList
            // 
            this.grpRobotList.Controls.Add(this.tlpRobotRight);
            this.grpRobotList.Dock = System.Windows.Forms.DockStyle.Fill;
            this.grpRobotList.Location = new System.Drawing.Point(0, 0);
            this.grpRobotList.Name = "grpRobotList";
            this.grpRobotList.Padding = new System.Windows.Forms.Padding(10);
            this.grpRobotList.Size = new System.Drawing.Size(676, 900);
            this.grpRobotList.TabIndex = 0;
            this.grpRobotList.TabStop = false;
            this.grpRobotList.Text = "机器人列表";
            // 
            // tlpRobotRight
            // 
            this.tlpRobotRight.ColumnCount = 1;
            this.tlpRobotRight.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tlpRobotRight.Controls.Add(this.grpSelectedRobot, 0, 0);
            this.tlpRobotRight.Controls.Add(this.lvRobotIds, 0, 1);
            this.tlpRobotRight.Controls.Add(this.lblThroughput, 0, 2);
            this.tlpRobotRight.Controls.Add(this.grpRobotStatus, 0, 3);
            this.tlpRobotRight.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tlpRobotRight.Location = new System.Drawing.Point(10, 31);
            this.tlpRobotRight.Name = "tlpRobotRight";
            this.tlpRobotRight.RowCount = 4;
            this.tlpRobotRight.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 70F));
            this.tlpRobotRight.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 35F));
            this.tlpRobotRight.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            this.tlpRobotRight.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 65F));
            this.tlpRobotRight.Size = new System.Drawing.Size(656, 859);
            this.tlpRobotRight.TabIndex = 0;
            // 
            // grpSelectedRobot
            // 
            this.grpSelectedRobot.Controls.Add(this.lblSelectedRobotId);
            this.grpSelectedRobot.Dock = System.Windows.Forms.DockStyle.Fill;
            this.grpSelectedRobot.Location = new System.Drawing.Point(3, 3);
            this.grpSelectedRobot.Name = "grpSelectedRobot";
            this.grpSelectedRobot.Padding = new System.Windows.Forms.Padding(10);
            this.grpSelectedRobot.Size = new System.Drawing.Size(650, 64);
            this.grpSelectedRobot.TabIndex = 0;
            this.grpSelectedRobot.TabStop = false;
            this.grpSelectedRobot.Text = "选中机器人ID";
            // 
            // lblSelectedRobotId
            // 
            this.lblSelectedRobotId.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblSelectedRobotId.Location = new System.Drawing.Point(10, 31);
            this.lblSelectedRobotId.Name = "lblSelectedRobotId";
            this.lblSelectedRobotId.Size = new System.Drawing.Size(630, 23);
            this.lblSelectedRobotId.TabIndex = 0;
            this.lblSelectedRobotId.Text = "无";
            this.lblSelectedRobotId.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // lvRobotIds
            // 
            this.lvRobotIds.Columns.AddRange(new System.Windows.Forms.ColumnHeader[] {
            this.colRobotId,
            this.colCompletedTasks});
            this.lvRobotIds.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lvRobotIds.FullRowSelect = true;
            this.lvRobotIds.GridLines = true;
            this.lvRobotIds.HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.Nonclickable;
            this.lvRobotIds.HideSelection = false;
            this.lvRobotIds.Location = new System.Drawing.Point(3, 73);
            this.lvRobotIds.MultiSelect = false;
            this.lvRobotIds.Name = "lvRobotIds";
            this.lvRobotIds.Size = new System.Drawing.Size(650, 270);
            this.lvRobotIds.TabIndex = 1;
            this.lvRobotIds.UseCompatibleStateImageBehavior = false;
            this.lvRobotIds.View = System.Windows.Forms.View.Details;
            // 
            // colRobotId
            // 
            this.colRobotId.Text = "RobotId";
            this.colRobotId.Width = 240;
            // 
            // colCompletedTasks
            // 
            this.colCompletedTasks.Text = "已完成";
            this.colCompletedTasks.Width = 80;
            // 
            // lblThroughput
            // 
            this.lblThroughput.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblThroughput.Font = new System.Drawing.Font("微软雅黑", 10F, System.Drawing.FontStyle.Bold);
            this.lblThroughput.Location = new System.Drawing.Point(3, 340);
            this.lblThroughput.Name = "lblThroughput";
            this.lblThroughput.Size = new System.Drawing.Size(650, 30);
            this.lblThroughput.TabIndex = 3;
            this.lblThroughput.Text = "总产能: 0 任务 | 0.0 任务/小时";
            this.lblThroughput.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // grpRobotStatus
            // 
            this.grpRobotStatus.Controls.Add(this.lvRobotStatus);
            this.grpRobotStatus.Dock = System.Windows.Forms.DockStyle.Fill;
            this.grpRobotStatus.Location = new System.Drawing.Point(3, 349);
            this.grpRobotStatus.Name = "grpRobotStatus";
            this.grpRobotStatus.Padding = new System.Windows.Forms.Padding(10);
            this.grpRobotStatus.Size = new System.Drawing.Size(650, 507);
            this.grpRobotStatus.TabIndex = 2;
            this.grpRobotStatus.TabStop = false;
            this.grpRobotStatus.Text = "状态";
            // 
            // lvRobotStatus
            // 
            this.lvRobotStatus.Columns.AddRange(new System.Windows.Forms.ColumnHeader[] {
            this.colRobotStatusKey,
            this.colRobotStatusValue});
            this.lvRobotStatus.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lvRobotStatus.FullRowSelect = true;
            this.lvRobotStatus.GridLines = true;
            this.lvRobotStatus.HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.Nonclickable;
            this.lvRobotStatus.HideSelection = false;
            this.lvRobotStatus.Location = new System.Drawing.Point(10, 31);
            this.lvRobotStatus.MultiSelect = false;
            this.lvRobotStatus.Name = "lvRobotStatus";
            this.lvRobotStatus.Size = new System.Drawing.Size(630, 466);
            this.lvRobotStatus.TabIndex = 0;
            this.lvRobotStatus.UseCompatibleStateImageBehavior = false;
            this.lvRobotStatus.View = System.Windows.Forms.View.Details;
            // 
            // colRobotStatusKey
            // 
            this.colRobotStatusKey.Text = "项";
            this.colRobotStatusKey.Width = 80;
            // 
            // colRobotStatusValue
            // 
            this.colRobotStatusValue.Text = "值";
            this.colRobotStatusValue.Width = 180;
            // 
            // MainForm
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(9F, 18F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(1400, 900);
            this.Controls.Add(this.splitRight);
            this.Controls.Add(this.panelControl);
            this.DoubleBuffered = true;
            this.KeyPreview = true;
            this.Name = "MainForm";
            this.panelControl.ResumeLayout(false);
            this.tlpPanelRoot.ResumeLayout(false);
            this.tlpPanelRoot.PerformLayout();
            this.grpParams.ResumeLayout(false);
            this.grpParams.PerformLayout();
            this.tlpParams.ResumeLayout(false);
            this.tlpParams.PerformLayout();
            this.grpManual.ResumeLayout(false);
            this.grpManual.PerformLayout();
            this.tlpManual.ResumeLayout(false);
            this.tlpManual.PerformLayout();
            this.flpTurnButtons.ResumeLayout(false);
            this.grpMode.ResumeLayout(false);
            this.grpMode.PerformLayout();
            this.flpMode.ResumeLayout(false);
            this.flpMode.PerformLayout();
            this.grpAuto.ResumeLayout(false);
            this.grpAuto.PerformLayout();
            this.tlpAuto.ResumeLayout(false);
            this.grpRobots.ResumeLayout(false);
            this.grpRobots.PerformLayout();
            this.tlpRobots.ResumeLayout(false);
            this.tlpRobots.PerformLayout();
            this.splitRight.Panel1.ResumeLayout(false);
            this.splitRight.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.splitRight)).EndInit();
            this.splitRight.ResumeLayout(false);
            this.grpRobotList.ResumeLayout(false);
            this.tlpRobotRight.ResumeLayout(false);
            this.grpSelectedRobot.ResumeLayout(false);
            this.grpRobotStatus.ResumeLayout(false);
            this.ResumeLayout(false);

        }

        #endregion
    }
}