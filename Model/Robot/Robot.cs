using System;

namespace RCS.Core.Robot
{
    /// <summary>
    /// Robot：一个“可被流式下发命令”的机器人执行器
    ///
    /// 关键特性：
    /// - 一次只执行一个命令（_current），不会排队（TryAcceptCommand 要求 _current == null）
    /// - 支持两种命令：直线移动 MoveStraight、旋转 Rotate
    /// - MoveStraight 支持“匀速模式”或“带加减速模式”
    /// - Update(dt) 每帧推进执行进度，并记录本帧运动增量（距离/角度）
    /// - 通过 GetTickReport() 上报本帧实际运动结果，用于外部更新世界位姿
    /// </summary>
    public class Robot : IRobot
    {
        /// <summary>机器人唯一ID</summary>
        public Guid Id { get; } = Guid.NewGuid();

        /// <summary>加速度补偿默认值（配置注入）</summary>
        private readonly double _fallbackAcceleration;

        /// <summary>
        /// 构造函数：从配置注入物理参数。
        /// </summary>
        public Robot(
            double maxSpeed = 1.5,
            double defaultAcceleration = 0.5,
            double maxAcceleration = 1.0,
            double maxDeceleration = 1.5)
        {
            MaxSpeed = maxSpeed;
            CurrentAcceleration = defaultAcceleration;
            MaxAcceleration = maxAcceleration;
            MaxDeceleration = maxDeceleration;
            _fallbackAcceleration = defaultAcceleration;
        }

        // =========================
        // 1) 当前命令
        // =========================

        /// <summary>
        /// 当前正在执行的命令（一次只允许有一个）
        /// null 表示空闲，可以接收新的流式指令
        /// </summary>
        private RobotCommand _current;

        /// <summary>对外暴露当前命令（只读引用）</summary>
        public RobotCommand CurrentCommand => _current;

        // =========================
        // 2) 本 tick 的执行增量
        // =========================

        /// <summary>本帧直线位移增量（米），由 Update(dt) 执行命令累加得到</summary>
        private double _lastDeltaDistance;

        /// <summary>本帧旋转角度增量（弧度），由 Update(dt) 执行命令累加得到</summary>
        private double _lastDeltaAngle;

        /// <summary>本帧完成了多少条命令（当前实现最多是1，因为一次只执行一个命令）</summary>
        private int _completedCommandsThisTick;

        // =========================
        // 3) 运动学参数
        // =========================

        /// <summary>当前速度（用于带加速度的 MoveStraight）</summary>
        public double CurrentSpeed { get; set; } = 0.0;

        /// <summary>当前加速度（用于带加速度的 MoveStraight）</summary>
        public double CurrentAcceleration { get; set; } = 0.0;

        /// <summary>允许的最大加速度（m/s^2）</summary>
        public double MaxAcceleration { get; set; }

        /// <summary>允许的最大速度（m/s）</summary>
        public double MaxSpeed { get; set; }

        /// <summary>允许的最大减速度（m/s^2），用于刹车距离估计</summary>
        public double MaxDeceleration { get; set; }

        // =========================
        // 4) 暂停/恢复
        // =========================

        /// <summary>是否暂停：暂停时 Update(dt) 不推进命令，且速度/加速度清零</summary>
        public bool IsPaused { get; private set; }

        /// <summary>暂停机器人：立刻停下（速度、加速度归零）</summary>
        public void Pause()
        {
            IsPaused = true;
            CurrentSpeed = 0.0;
            CurrentAcceleration = 0.0;
        }

        /// <summary>
        /// 恢复机器人：允许继续执行后续 Update(dt)
        /// acceleration：恢复后使用的加速度（外部决定）
        /// </summary>
        public void Resume(double acceleration)
        {
            IsPaused = false;
            CurrentAcceleration = acceleration;
        }

        // =========================
        // 5) 查询状态
        // =========================

        /// <summary>是否正在执行旋转命令（且未完成）</summary>
        public bool IsRotating =>
            _current != null &&
            _current.Type == RobotCommandType.Rotate &&
            !_current.IsCompleted;

        /// <summary>
        /// 是否“空闲可接收流式指令”
        /// 这里定义为：没有当前命令
        /// </summary>
        public bool IsIdleForStreaming => _current == null;

        // =========================
        // 6) 命令接收（流式）
        // =========================

        /// <summary>
        /// 尝试接收新命令（流式模式）：
        /// - 若当前不空闲（_current != null），拒绝
        /// - 若 cmd 为 null，拒绝
        /// - 接收前会补齐 MoveStraight 的加速度参数（如果需要）
        /// </summary>
        public bool TryAcceptCommand(RobotCommand cmd)
        {
            // 一次只允许一个命令：保证“流式单命令模型”
            if (_current != null || cmd == null)
                return false;

            // 如果是带加速度移动，但当前加速度为0，则补一个默认值
            EnsureAccelerationForMove(cmd);

            _current = cmd;
            return true;
        }

        /// <summary>
        /// 强制设置当前命令：
        /// - 不要求 _current 为 null（可打断/覆盖）
        /// - 会清理本帧增量与完成计数
        /// 适用于紧急制动/急转等强制行为
        /// </summary>
        public void ForceCommand(RobotCommand cmd)
        {
            EnsureAccelerationForMove(cmd);

            _current = cmd;
            _lastDeltaDistance = 0;
            _lastDeltaAngle = 0;
            _completedCommandsThisTick = 0;
        }

        /// <summary>
        /// 若命令是 MoveStraight 且 UseAcceleration=true：
        /// - 如果 CurrentAcceleration 太小（接近0），给一个默认加速度
        /// 这样能避免“加速度模式下速度永远起不来，机器人不动”的情况。
        /// </summary>
        private void EnsureAccelerationForMove(RobotCommand cmd)
        {
            if (cmd.Type != RobotCommandType.MoveStraight || !cmd.UseAcceleration)
                return;

            // 已有加速度就不改
            if (CurrentAcceleration > 1e-6)
                return;

            // 默认给配置值（但不超过 MaxAcceleration）
            CurrentAcceleration = Math.Min(_fallbackAcceleration, MaxAcceleration);
        }

        /// <summary>
        /// 兼容旧调用：名字叫 Enqueue，但其实不会排队
        /// 仍然遵循 TryAcceptCommand 的规则：只有空闲才能接收
        /// </summary>
        public void EnqueueCommand(RobotCommand cmd)
        {
            TryAcceptCommand(cmd);
        }

        /// <summary>
        /// 清空当前命令，并清理本帧增量与完成计数
        /// </summary>
        public void ClearCommands()
        {
            _current = null;
            _lastDeltaDistance = 0;
            _lastDeltaAngle = 0;
            _completedCommandsThisTick = 0;
        }

        // =========================
        // 7) 每帧推进
        // =========================

        /// <summary>
        /// 每帧推进机器人执行（dt为本帧时间）
        /// - 如果暂停或没有命令，什么都不做
        /// - 否则执行一步 ExecuteCommandStep
        /// - 若命令完成，则本帧完成计数+1，并将_current置空（变为空闲）
        /// </summary>
        public void Update(double dt)
        {
            // 每帧开始先清零“本帧增量”
            _lastDeltaDistance = 0;
            _lastDeltaAngle = 0;
            _completedCommandsThisTick = 0;

            if (IsPaused || _current == null)
                return;

            // 推进当前命令执行
            ExecuteCommandStep(_current, dt);

            // 若完成则清空当前命令（空闲）
            if (_current.IsCompleted)
            {
                _completedCommandsThisTick++;
                _current = null;
            }
        }

        // =========================
        // 8) 命令执行细节
        // =========================

        /// <summary>
        /// 执行命令的“一个时间步(dt)”：
        /// - MoveStraight:
        ///    a) 匀速：每帧走 speed*dt
        ///    b) 加减速：根据剩余距离估算是否该刹车，决定加速度/减速度
        /// - Rotate:
        ///    匀角速度旋转，每帧旋转 speed*dt（按剩余角度截断）
        /// </summary>
        private void ExecuteCommandStep(RobotCommand cmd, double dt)
        {
            if (cmd.Type == RobotCommandType.MoveStraight)
            {
                // --- 直线移动：不使用加速度（简单匀速） ---
                if (!cmd.UseAcceleration)
                {
                    double step = cmd.Speed * dt;
                    double remain = cmd.TargetDistance - cmd.ExecutedDistance;
                    double move = Math.Min(step, remain);

                    cmd.ExecutedDistance += move;
                    _lastDeltaDistance += move;

                    // ★ 修复：匀速模式下同步更新 CurrentSpeed，供 UI 显示
                    CurrentSpeed = cmd.Speed;

                    if (cmd.ExecutedDistance >= cmd.TargetDistance)
                    {
                        cmd.IsCompleted = true;
                        if (!cmd.KeepSpeedOnComplete)
                            CurrentSpeed = 0;
                    }
                }
                // --- 直线移动：使用加速度（带刹车控制）---
                else
                {
                    double remain = cmd.TargetDistance - cmd.ExecutedDistance;
                    if (remain <= 1e-4)
                    {
                        cmd.IsCompleted = true;
                        if (!cmd.KeepSpeedOnComplete)
                            CurrentSpeed = 0;
                        return;
                    }

                    double aBrake = Math.Max(1e-6, MaxDeceleration);
                    double dBrake = (CurrentSpeed * CurrentSpeed) / (2.0 * aBrake);

                    const double margin = 1e-3;

                    // ★ 如果要保持速度，不触发刹车逻辑
                    bool shouldBrake = !cmd.KeepSpeedOnComplete && (dBrake + margin >= remain);

                    double a;
                    if (shouldBrake && CurrentSpeed <= 1e-6)
                    {
                        double acc = Math.Min(Math.Abs(CurrentAcceleration), MaxAcceleration);
                        a = acc;
                    }
                    else if (shouldBrake)
                    {
                        double aNeed = (CurrentSpeed * CurrentSpeed) / (2.0 * Math.Max(remain, 1e-6));
                        double dec = Math.Min(aNeed, MaxDeceleration);
                        a = -dec;
                    }
                    else
                    {
                        double acc = Math.Min(Math.Abs(CurrentAcceleration), MaxAcceleration);
                        a = acc;
                    }

                    CurrentSpeed += a * dt;
                    if (CurrentSpeed < 0) CurrentSpeed = 0;

                    double vMax = Math.Min(cmd.Speed, MaxSpeed);
                    if (CurrentSpeed > vMax) CurrentSpeed = vMax;

                    double step = CurrentSpeed * dt;
                    double move = Math.Min(step, remain);

                    cmd.ExecutedDistance += move;
                    _lastDeltaDistance += move;

                    if (cmd.ExecutedDistance >= cmd.TargetDistance - 1e-4)
                    {
                        cmd.IsCompleted = true;
                        // ★ 保持速度时不清零，下一段直接衔接
                        if (!cmd.KeepSpeedOnComplete)
                            CurrentSpeed = 0;
                    }
                }
            }
            else if (cmd.Type == RobotCommandType.Rotate)
            {
                CurrentSpeed = 0;

                double total = cmd.TargetAngle;
                double done = cmd.ExecutedAngle;
                double remain = total - done;

                double stepAbs = cmd.Speed * dt;
                double rot = Math.Abs(remain) <= stepAbs ? remain : Math.Sign(remain) * stepAbs;

                cmd.ExecutedAngle += rot;
                _lastDeltaAngle += rot;

                if (Math.Abs(remain) <= stepAbs)
                    cmd.IsCompleted = true;
            }
        }

        // =========================
        // 9) 上报本帧结果
        // =========================

        /// <summary>
        /// 给外部系统一个“本帧运动结果报告”
        /// 外部通常用它来更新机器人位姿：Pose = Pose + DeltaDistance/DeltaAngle
        /// </summary>
        public RobotTickReport GetTickReport()
        {
            return new RobotTickReport
            {
                RobotId = Id,
                DeltaDistance = _lastDeltaDistance,
                DeltaAngle = _lastDeltaAngle,
                CompletedCommandsThisTick = _completedCommandsThisTick
            };
        }
    }
}