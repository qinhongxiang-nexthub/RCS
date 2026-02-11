namespace RCS.Core.Robot
{
    public class RobotCommand
    {
        public RobotCommandType Type { get; set; }

        // 用于 MoveStraight（米）
        public double TargetDistance { get; set; }

        // 用于 Rotate（弧度，正：逆时针 / 负：顺时针，按你约定）
        public double TargetAngle { get; set; }

        // 线速度 m/s 或角速度 rad/s
        public double Speed { get; set; }

        // 是否使用加速度来更新速度
        public bool UseAcceleration { get; set; } = false;

        /// <summary>
        /// 命令完成时是否保持当前速度（不刹停）。
        /// 用于连续直线段衔接：前一段走完不减速，下一段无缝接上。
        /// </summary>
        public bool KeepSpeedOnComplete { get; set; } = false;

        // 执行进度
        public double ExecutedDistance { get; set; }
        public double ExecutedAngle { get; set; }
        public bool IsCompleted { get; set; }
    }
}