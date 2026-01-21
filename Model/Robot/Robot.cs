using System;
using System.Collections.Generic;

namespace RCS.Core.Robot
{
    /// <summary>
    /// 代表一个机器人底层执行单元。
    /// 内部维护命令队列，每次 Update(dt) 会推进当前命令一小步，
    /// 并通过 GetTickReport() 返回本帧的位移/转向增量 + 完成的命令数量。
    /// </summary>
    public class Robot
    {
        /// <summary>机器人唯一标识。</summary>
        public Guid Id { get; } = Guid.NewGuid();

        /// <summary>等待执行的命令队列。</summary>
        private readonly Queue<RobotCommand> _queue = new();

        /// <summary>当前正在执行的命令（从队列头取出）。</summary>
        private RobotCommand _current;
        public RobotCommand CurrentCommand => _current;

        /// <summary>上一帧实际走的直线距离（米）。</summary>
        private double _lastDeltaDistance;

        /// <summary>上一帧实际转动的角度（弧度）。</summary>
        private double _lastDeltaAngle;

        /// <summary>
        /// 本帧内完成了多少条命令。
        /// - 每当 _current.IsCompleted 从 false 变为 true 时，这个值 +1。
        /// - 在每帧 Update 开头被清零。
        /// - Rcs.Update 使用这个值来更新任务进度。
        /// </summary>
        private int _completedCommandsThisTick;

        /// <summary>当前线速度（m/s）。用于 MoveStraight + 加速度模型。</summary>
        public double CurrentSpeed { get; set; } = 0.0;

        /// <summary>当前线加速度（m/s^2）。由 Rcs 传入或 UI 调整。</summary>
        public double CurrentAcceleration { get; set; } = 0.0;

        /// <summary>线速度的上限（m/s），防止速度过大。</summary>
        public double MaxSpeed { get; set; } = 10.0;
        public bool IsPaused { get; private set; }
        public int PendingCommandCount => _queue.Count;

        public double? CurrentCommandRemainingDistance
        {
            get
            {
                if (_current == null || _current.Type != RobotCommandType.MoveStraight)
                    return null;

                return Math.Max(0.0, _current.TargetDistance - _current.ExecutedDistance);
            }
        }

        public double? CurrentCommandRemainingAngle
        {
            get
            {
                if (_current == null || _current.Type != RobotCommandType.Rotate)
                    return null;

                return _current.TargetAngle - _current.ExecutedAngle;
            }
        }

        public void Pause()
        {
            IsPaused = true;
            CurrentSpeed = 0.0;
            CurrentAcceleration = 0.0;
        }

        public void Resume(double acceleration)
        {
            IsPaused = false;
            CurrentAcceleration = acceleration;
        }

        /// <summary>
        /// 机器人当前是否在执行旋转命令。
        /// - 主要给 UI 或高层逻辑判断使用。
        /// </summary>
        public bool IsRotating
        {
            get
            {
                return _current != null &&
                       _current.Type == RobotCommandType.Rotate &&
                       !_current.IsCompleted;
            }
        }

        /// <summary>
        /// 向队列追加一条机器人命令。
        /// 命令由 Rcs（手动控制或自动规划）创建并下发。
        /// </summary>
        public void EnqueueCommand(RobotCommand cmd)
        {
            _queue.Enqueue(cmd);
        }

        /// <summary>
        /// 清空命令队列并重置状态。
        /// - 停止当前命令
        /// - 清除上一帧增量和本帧完成命令数
        /// 通常在 StopRobot 或 模式切换时调用。
        /// </summary>
        public void ClearCommands()
        {
            _queue.Clear();
            _current = null;
            _lastDeltaDistance = 0;
            _lastDeltaAngle = 0;
            _completedCommandsThisTick = 0;
        }

        /// <summary>
        /// 推进机器人内部状态 dt 秒：
        /// - 如果没有当前命令，且队列不为空，就取队列头作为当前命令。
        /// - 执行一步命令（ExecuteCommandStep）。
        /// - 若命令完成，则记录本帧完成命令数 +1。
        /// </summary>
        public void Update(double dt)
        {
            _lastDeltaDistance = 0;
            _lastDeltaAngle = 0;
            _completedCommandsThisTick = 0;

            if (IsPaused)
                return;

            if (_current == null)
            {
                if (_queue.Count == 0)
                    return;

                _current = _queue.Dequeue();
            }

            ExecuteCommandStep(_current, dt);

            if (_current.IsCompleted)
            {
                _completedCommandsThisTick++;
                _current = null;
            }
        }

        /// <summary>
        /// 实际执行一小步命令：
        /// - MoveStraight：根据速度/加速度更新 ExecutedDistance 和 _lastDeltaDistance
        /// - Rotate：根据旋转速度更新 ExecutedAngle 和 _lastDeltaAngle
        /// 执行完成时会将 cmd.IsCompleted = true。
        /// </summary>
        private void ExecuteCommandStep(RobotCommand cmd, double dt)
        {
            // 注意：_lastDeltaDistance/_lastDeltaAngle 在 Update() 里已经重置

            if (cmd.Type == RobotCommandType.MoveStraight)
            {
                if (!cmd.UseAcceleration)
                {
                    // 匀速直线运动：距离 = 速度 * 时间
                    double step = cmd.Speed * dt;
                    double remain = cmd.TargetDistance - cmd.ExecutedDistance;
                    double move = Math.Min(step, remain);

                    cmd.ExecutedDistance += move;
                    _lastDeltaDistance += move;

                    if (cmd.ExecutedDistance >= cmd.TargetDistance)
                        cmd.IsCompleted = true;
                }
                else
                {
                    // 考虑加速度的直线运动
                    // 1. 根据加速度更新速度：v = v0 + a * dt，并限制在 [0, MaxSpeed]
                    CurrentSpeed += CurrentAcceleration * dt;
                    if (CurrentSpeed < 0) CurrentSpeed = 0;
                    if (CurrentSpeed > MaxSpeed) CurrentSpeed = MaxSpeed;

                    // 2. 根据当前速度计算本帧移动距离
                    double step = CurrentSpeed * dt;
                    double remain = cmd.TargetDistance - cmd.ExecutedDistance;
                    double move = Math.Min(step, remain);

                    cmd.ExecutedDistance += move;
                    _lastDeltaDistance += move;

                    // 若到达目标距离或已经无法继续移动（move≈0），则认为命令完成
                    if (cmd.ExecutedDistance >= cmd.TargetDistance || move <= 1e-9)
                    {
                        cmd.IsCompleted = true;
                    }
                }
            }
            else if (cmd.Type == RobotCommandType.Rotate)
            {
                // 旋转时不应保留线速度，否则转完会带着上一段直线速度继续跑
                CurrentSpeed = 0;
                // 旋转命令：支持正负角度（顺时针/逆时针）
                double total = cmd.TargetAngle;   // 目标总角度
                double done = cmd.ExecutedAngle;  // 已经转过的角度
                double remain = total - done;     // 剩余角度

                double stepAbs = cmd.Speed * dt;  // 本帧最大可转角度（绝对值）
                double rot;

                // 若剩余角度不足以转满一个 step，就直接转完剩余角度
                if (Math.Abs(remain) <= stepAbs)
                {
                    rot = remain;
                    cmd.IsCompleted = true;
                }
                else
                {
                    // 否则按 stepAbs 大小、remain 的方向转一小步
                    rot = Math.Sign(remain) * stepAbs;
                }

                cmd.ExecutedAngle += rot;
                _lastDeltaAngle += rot;
            }
        }

        /// <summary>
        /// 返回本帧的 tick 报告：
        /// - RobotId：用于上层匹配到对应的世界状态
        /// - DeltaDistance / DeltaAngle：世界坐标更新所需的增量
        /// - CompletedCommandsThisTick：本帧完成的命令数量，给任务进度用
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