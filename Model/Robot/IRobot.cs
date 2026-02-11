using System;

namespace RCS.Core.Robot
{
    /// <summary>
    /// 机器人公共接口：定义机器人的状态查询与命令控制能力。
    /// </summary>
    public interface IRobot
    {
        // 标识
        Guid Id { get; }

        // 运动学参数
        double CurrentSpeed { get; set; }
        double CurrentAcceleration { get; set; }
        double MaxSpeed { get; set; }
        double MaxAcceleration { get; set; }
        double MaxDeceleration { get; set; }

        // 状态查询
        bool IsPaused { get; }
        bool IsRotating { get; }
        bool IsIdleForStreaming { get; }
        RobotCommand CurrentCommand { get; }

        // 暂停/恢复
        void Pause();
        void Resume(double acceleration);

        // 命令控制
        bool TryAcceptCommand(RobotCommand cmd);
        void ForceCommand(RobotCommand cmd);
        void EnqueueCommand(RobotCommand cmd);
        void ClearCommands();

        // 帧推进与报告
        void Update(double dt);
        RobotTickReport GetTickReport();
    }
}
