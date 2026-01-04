namespace RCS
{
    partial class Form1
    {
        private System.ComponentModel.IContainer components = null;

        // 左侧控制面板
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
        private System.Windows.Forms.Label lblPose;        // 显示坐标和朝向
        private System.Windows.Forms.Label lblStatus;    //
        private System.Windows.Forms.Button button1;
        // 手动指令参数输入
        private System.Windows.Forms.Label lblForwardDistance;
        private System.Windows.Forms.TextBox txtForwardDistance;
        private System.Windows.Forms.Label lblTurnAngle;
        private System.Windows.Forms.TextBox txtTurnAngleDegrees;
        private System.Windows.Forms.Button btnManualForward;
        private System.Windows.Forms.Button btnManualTurnLeft;
        private System.Windows.Forms.Button btnManualTurnRight;
        // 右侧绘图区域（Skia）
        private RCS.UI.Skia.SkiaCanvasHost skiaCanvas;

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
            this.button1 = new System.Windows.Forms.Button();
            this.lblPanelTitle = new System.Windows.Forms.Label();
            this.lblSpeed = new System.Windows.Forms.Label();
            this.btnSpeedMinus = new System.Windows.Forms.Button();
            this.btnSpeedPlus = new System.Windows.Forms.Button();
            this.lblAcceleration = new System.Windows.Forms.Label();
            this.btnAccMinus = new System.Windows.Forms.Button();
            this.btnAccPlus = new System.Windows.Forms.Button();
            this.btnSerpentine = new System.Windows.Forms.Button();
            this.rdoManual = new System.Windows.Forms.RadioButton();
            this.rdoAuto = new System.Windows.Forms.RadioButton();
            this.lblSpeedValue = new System.Windows.Forms.Label();
            this.lblAccValue = new System.Windows.Forms.Label();
            this.lblPose = new System.Windows.Forms.Label();
            this.lblStatus = new System.Windows.Forms.Label();
            this.lblForwardDistance = new System.Windows.Forms.Label();
            this.txtForwardDistance = new System.Windows.Forms.TextBox();
            this.lblTurnAngle = new System.Windows.Forms.Label();
            this.txtTurnAngleDegrees = new System.Windows.Forms.TextBox();
            this.btnManualForward = new System.Windows.Forms.Button();
            this.btnManualTurnLeft = new System.Windows.Forms.Button();
            this.btnManualTurnRight = new System.Windows.Forms.Button();
            this.skiaCanvas = new RCS.UI.Skia.SkiaCanvasHost();
            this.panelControl.SuspendLayout();
            this.SuspendLayout();
            // 
            // panelControl
            // 
            this.panelControl.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.panelControl.Controls.Add(this.button1);
            this.panelControl.Controls.Add(this.lblPanelTitle);
            this.panelControl.Controls.Add(this.lblSpeed);
            this.panelControl.Controls.Add(this.btnSpeedMinus);
            this.panelControl.Controls.Add(this.btnSpeedPlus);
            this.panelControl.Controls.Add(this.lblAcceleration);
            this.panelControl.Controls.Add(this.btnAccMinus);
            this.panelControl.Controls.Add(this.btnAccPlus);
            this.panelControl.Controls.Add(this.btnSerpentine);
            this.panelControl.Controls.Add(this.rdoManual);
            this.panelControl.Controls.Add(this.rdoAuto);
            this.panelControl.Controls.Add(this.lblSpeedValue);
            this.panelControl.Controls.Add(this.lblAccValue);
            this.panelControl.Controls.Add(this.lblPose);
            this.panelControl.Controls.Add(this.lblStatus);
            this.panelControl.Controls.Add(this.btnManualTurnRight);
            this.panelControl.Controls.Add(this.btnManualTurnLeft);
            this.panelControl.Controls.Add(this.btnManualForward);
            this.panelControl.Controls.Add(this.txtTurnAngleDegrees);
            this.panelControl.Controls.Add(this.lblTurnAngle);
            this.panelControl.Controls.Add(this.txtForwardDistance);
            this.panelControl.Controls.Add(this.lblForwardDistance);
            this.panelControl.Dock = System.Windows.Forms.DockStyle.Left;
            this.panelControl.Location = new System.Drawing.Point(0, 0);
            this.panelControl.Name = "panelControl";
            this.panelControl.Padding = new System.Windows.Forms.Padding(10);
            this.panelControl.Size = new System.Drawing.Size(369, 900);
            this.panelControl.TabIndex = 0;
            // 
            // button1
            // 
            this.button1.Location = new System.Drawing.Point(140, 307);
            this.button1.Name = "button1";
            this.button1.Size = new System.Drawing.Size(86, 32);
            this.button1.TabIndex = 14;
            this.button1.Text = "复位";
            this.button1.UseVisualStyleBackColor = true;
            this.button1.Click += new System.EventHandler(this.btnReset_Click);
            // 
            // lblPanelTitle
            // 
            this.lblPanelTitle.Font = new System.Drawing.Font("微软雅黑", 11F, System.Drawing.FontStyle.Bold);
            this.lblPanelTitle.Location = new System.Drawing.Point(57, 10);
            this.lblPanelTitle.Name = "lblPanelTitle";
            this.lblPanelTitle.Size = new System.Drawing.Size(240, 30);
            this.lblPanelTitle.TabIndex = 0;
            this.lblPanelTitle.Text = "机器人控制面板";
            this.lblPanelTitle.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // lblSpeed
            // 
            this.lblSpeed.AutoSize = true;
            this.lblSpeed.Location = new System.Drawing.Point(20, 94);
            this.lblSpeed.Name = "lblSpeed";
            this.lblSpeed.Size = new System.Drawing.Size(62, 18);
            this.lblSpeed.TabIndex = 1;
            this.lblSpeed.Text = "速度：";
            // 
            // btnSpeedMinus
            // 
            this.btnSpeedMinus.Location = new System.Drawing.Point(172, 94);
            this.btnSpeedMinus.Name = "btnSpeedMinus";
            this.btnSpeedMinus.Size = new System.Drawing.Size(30, 28);
            this.btnSpeedMinus.TabIndex = 2;
            this.btnSpeedMinus.Text = "-";
            this.btnSpeedMinus.UseVisualStyleBackColor = true;
            this.btnSpeedMinus.Click += new System.EventHandler(this.btnSpeedMinus_Click);
            // 
            // btnSpeedPlus
            // 
            this.btnSpeedPlus.Location = new System.Drawing.Point(201, 94);
            this.btnSpeedPlus.Name = "btnSpeedPlus";
            this.btnSpeedPlus.Size = new System.Drawing.Size(30, 28);
            this.btnSpeedPlus.TabIndex = 3;
            this.btnSpeedPlus.Text = "+";
            this.btnSpeedPlus.UseVisualStyleBackColor = true;
            this.btnSpeedPlus.Click += new System.EventHandler(this.btnSpeedPlus_Click);
            // 
            // lblAcceleration
            // 
            this.lblAcceleration.AutoSize = true;
            this.lblAcceleration.Location = new System.Drawing.Point(20, 161);
            this.lblAcceleration.Name = "lblAcceleration";
            this.lblAcceleration.Size = new System.Drawing.Size(80, 18);
            this.lblAcceleration.TabIndex = 4;
            this.lblAcceleration.Text = "加速度：";
            // 
            // btnAccMinus
            // 
            this.btnAccMinus.Location = new System.Drawing.Point(187, 156);
            this.btnAccMinus.Name = "btnAccMinus";
            this.btnAccMinus.Size = new System.Drawing.Size(30, 28);
            this.btnAccMinus.TabIndex = 5;
            this.btnAccMinus.Text = "-";
            this.btnAccMinus.UseVisualStyleBackColor = true;
            this.btnAccMinus.Click += new System.EventHandler(this.btnAccMinus_Click);
            // 
            // btnAccPlus
            // 
            this.btnAccPlus.Location = new System.Drawing.Point(216, 156);
            this.btnAccPlus.Name = "btnAccPlus";
            this.btnAccPlus.Size = new System.Drawing.Size(30, 28);
            this.btnAccPlus.TabIndex = 6;
            this.btnAccPlus.Text = "+";
            this.btnAccPlus.UseVisualStyleBackColor = true;
            this.btnAccPlus.Click += new System.EventHandler(this.btnAccPlus_Click);
            // 
            // btnSerpentine
            // 
            this.btnSerpentine.Location = new System.Drawing.Point(15, 307);
            this.btnSerpentine.Name = "btnSerpentine";
            this.btnSerpentine.Size = new System.Drawing.Size(100, 32);
            this.btnSerpentine.TabIndex = 7;
            this.btnSerpentine.Text = "蛇形移动";
            this.btnSerpentine.UseVisualStyleBackColor = true;
            this.btnSerpentine.Click += new System.EventHandler(this.btnSerpentine_Click);
            // 
            // rdoManual
            // 
            this.rdoManual.Checked = true;
            this.rdoManual.Location = new System.Drawing.Point(15, 374);
            this.rdoManual.Name = "rdoManual";
            this.rdoManual.Size = new System.Drawing.Size(80, 24);
            this.rdoManual.TabIndex = 8;
            this.rdoManual.TabStop = true;
            this.rdoManual.Text = "手动模式";
            this.rdoManual.CheckedChanged += new System.EventHandler(this.rdoManual_CheckedChanged);
            // 
            // rdoAuto
            // 
            this.rdoAuto.Location = new System.Drawing.Point(110, 374);
            this.rdoAuto.Name = "rdoAuto";
            this.rdoAuto.Size = new System.Drawing.Size(80, 24);
            this.rdoAuto.TabIndex = 9;
            this.rdoAuto.Text = "自动模式";
            this.rdoAuto.CheckedChanged += new System.EventHandler(this.rdoAuto_CheckedChanged);
            // 
            // lblSpeedValue
            // 
            this.lblSpeedValue.AutoSize = true;
            this.lblSpeedValue.Location = new System.Drawing.Point(89, 94);
            this.lblSpeedValue.Name = "lblSpeedValue";
            this.lblSpeedValue.Size = new System.Drawing.Size(71, 18);
            this.lblSpeedValue.TabIndex = 10;
            this.lblSpeedValue.Text = "1.5 m/s";
            // 
            // lblAccValue
            // 
            this.lblAccValue.AutoSize = true;
            this.lblAccValue.Location = new System.Drawing.Point(100, 161);
            this.lblAccValue.Name = "lblAccValue";
            this.lblAccValue.Size = new System.Drawing.Size(62, 18);
            this.lblAccValue.TabIndex = 11;
            this.lblAccValue.Text = "0 m/s²";
            // 
            // lblPose
            // 
            this.lblPose.AutoSize = true;
            this.lblPose.Location = new System.Drawing.Point(20, 425);
            this.lblPose.Name = "lblPose";
            this.lblPose.Size = new System.Drawing.Size(251, 18);
            this.lblPose.TabIndex = 12;
            this.lblPose.Text = "坐标：(0.00, 0.00) 朝向：右";
            // 
            // lblStatus
            // 
            this.lblStatus.AutoSize = true;
            this.lblStatus.Location = new System.Drawing.Point(20, 453);
            this.lblStatus.Name = "lblStatus";
            this.lblStatus.Size = new System.Drawing.Size(98, 18);
            this.lblStatus.TabIndex = 13;
            this.lblStatus.Text = "当前无任务";
            // 
            // lblForwardDistance
            // 
            this.lblForwardDistance.AutoSize = true;
            this.lblForwardDistance.Location = new System.Drawing.Point(20, 210);
            this.lblForwardDistance.Name = "lblForwardDistance";
            this.lblForwardDistance.Size = new System.Drawing.Size(107, 18);
            this.lblForwardDistance.TabIndex = 15;
            this.lblForwardDistance.Text = "前进距离(米)：";
            // 
            // txtForwardDistance
            // 
            this.txtForwardDistance.Location = new System.Drawing.Point(140, 207);
            this.txtForwardDistance.Name = "txtForwardDistance";
            this.txtForwardDistance.Size = new System.Drawing.Size(60, 28);
            this.txtForwardDistance.TabIndex = 16;
            this.txtForwardDistance.Text = "1.0"; // 默认 1 米
                                                  // 
                                                  // lblTurnAngle
                                                  // 
            this.lblTurnAngle.AutoSize = true;
            this.lblTurnAngle.Location = new System.Drawing.Point(20, 245);
            this.lblTurnAngle.Name = "lblTurnAngle";
            this.lblTurnAngle.Size = new System.Drawing.Size(116, 18);
            this.lblTurnAngle.TabIndex = 17;
            this.lblTurnAngle.Text = "转向角度(度)：";
            // 
            // txtTurnAngleDegrees
            // 
            this.txtTurnAngleDegrees.Location = new System.Drawing.Point(140, 242);
            this.txtTurnAngleDegrees.Name = "txtTurnAngleDegrees";
            this.txtTurnAngleDegrees.Size = new System.Drawing.Size(60, 28);
            this.txtTurnAngleDegrees.TabIndex = 18;
            this.txtTurnAngleDegrees.Text = "90"; // 默认 90 度
                                                  // 
                                                  // btnManualForward
                                                  // 
            this.btnManualForward.Location = new System.Drawing.Point(220, 205);
            this.btnManualForward.Name = "btnManualForward";
            this.btnManualForward.Size = new System.Drawing.Size(80, 30);
            this.btnManualForward.TabIndex = 19;
            this.btnManualForward.Text = "前进";
            this.btnManualForward.UseVisualStyleBackColor = true;
            this.btnManualForward.Click += new System.EventHandler(this.btnManualForward_Click);
            // 
            // btnManualTurnLeft
            // 
            this.btnManualTurnLeft.Location = new System.Drawing.Point(220, 240);
            this.btnManualTurnLeft.Name = "btnManualTurnLeft";
            this.btnManualTurnLeft.Size = new System.Drawing.Size(40, 30);
            this.btnManualTurnLeft.TabIndex = 20;
            this.btnManualTurnLeft.Text = "左转";
            this.btnManualTurnLeft.UseVisualStyleBackColor = true;
            this.btnManualTurnLeft.Click += new System.EventHandler(this.btnManualTurnLeft_Click);
            // 
            // btnManualTurnRight
            // 
            this.btnManualTurnRight.Location = new System.Drawing.Point(260, 240);
            this.btnManualTurnRight.Name = "btnManualTurnRight";
            this.btnManualTurnRight.Size = new System.Drawing.Size(40, 30);
            this.btnManualTurnRight.TabIndex = 21;
            this.btnManualTurnRight.Text = "右转";
            this.btnManualTurnRight.UseVisualStyleBackColor = true;
            this.btnManualTurnRight.Click += new System.EventHandler(this.btnManualTurnRight_Click);
            // 
            // skiaCanvas
            // 
            this.skiaCanvas.Dock = System.Windows.Forms.DockStyle.Fill;
            this.skiaCanvas.Location = new System.Drawing.Point(369, 0);
            this.skiaCanvas.Map = null;
            this.skiaCanvas.Name = "skiaCanvas";
            this.skiaCanvas.Robots = null;
            this.skiaCanvas.Size = new System.Drawing.Size(1031, 900);
            this.skiaCanvas.TabIndex = 1;
            this.skiaCanvas.Transformer = null;
            // 
            // Form1
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(9F, 18F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(1400, 900);
            this.Controls.Add(this.skiaCanvas);
            this.Controls.Add(this.panelControl);
            this.DoubleBuffered = true;
            this.KeyPreview = true;
            this.Name = "Form1";
            this.Text = "RCS_2.4.2-秦鸿翔";
            this.panelControl.ResumeLayout(false);
            this.panelControl.PerformLayout();
            this.ResumeLayout(false);
        }

        #endregion
    }
}