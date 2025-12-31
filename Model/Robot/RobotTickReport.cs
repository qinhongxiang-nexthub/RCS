using System;

namespace RCS.Core.Robot
{
    public class RobotTickReport
    {
        public Guid RobotId { get; set; }
        public double DeltaDistance { get; set; }  // 本时间片内前进的距离（米）
        public double DeltaAngle { get; set; }     // 本时间片内旋转角度（弧度）

        public int CompletedCommandsThisTick { get; set; }     // 本时间片内完成的命令数量
    }
}