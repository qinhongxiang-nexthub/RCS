using RCS.Universal;
using System;

namespace RCS.Core.Rcs
{
    public class RobotWorldState
    {
        public Guid RobotId { get; set; }       // 机器人唯一标识
        public WorldPosition Pose { get; set; }  // 机器人在世界坐标系中的位置和朝向
        public RobotRunState State { get; set; }  // 机器人当前运行状态
        public int CompletedTasksCount { get; set; } // 机器人已完成的任务数量

        public ControlMode Mode { get; set; } = ControlMode.Manual;
    }
}