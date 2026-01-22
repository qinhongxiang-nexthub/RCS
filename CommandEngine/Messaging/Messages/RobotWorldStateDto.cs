using RCS.Universal;
using System;
namespace RCS.Core.Rcs.Messages
{
    /// <summary>
    /// 用于消息传递/UI 显示的“机器人世界状态”数据传输对象（DTO）。
    ///
    /// 作用：
    /// - Rcs 在 PublishWorldState() 时，会把内部的 RobotWorldState
    ///   转换成 RobotWorldStateDto 列表，打包进 WorldStateSnapshotMessage，
    ///   通过消息总线发给 UI 或其他订阅者。
    ///
    /// 和内部模型的关系：
    /// - RobotWorldState（在 RCS.Core.Rcs 里）是 Rcs 内部使用的完整状态；
    /// - RobotWorldStateDto 是为“跨模块/跨进程传输”简化出来的版本，
    ///   一般只保留 UI 或外部需要的字段。
    /// </summary>
    public class RobotWorldStateDto
    {
        /// <summary>
        /// 机器人唯一标识。
        /// - 与 Robot.Robot.Id / RobotWorldState.RobotId 对应。
        /// - UI 通过这个 Id 把状态和画布上的图标对应起来。
        /// </summary>
        public Guid RobotId { get; set; }

        /// <summary>
        /// 机器人在世界坐标系中的位姿（位置 + 朝向）。
        /// - WorldPosition.X / Y：位置（米）
        /// - WorldPosition.Theta：朝向（弧度）
        /// </summary>
        public WorldPosition Pose { get; set; }

        /// <summary>
        /// 机器人的运行状态。
        /// 常见值：
        /// - Running：正在运行（自动任务或手动控制）
        /// - Idle：空闲
        /// - Stopped / Error 等（视你在 RobotRunState 中的定义）
        /// </summary>
        public RobotRunState State { get; set; }

        /// <summary>
        /// 已完成任务数量（累积完成了多少个任务）。
        /// - 这个字段通常在 Rcs 内部的 RobotWorldState 中维护，
        ///   然后在 PublishWorldState 时复制到 DTO 中。
        /// - UI 可以用它显示“已完成 X 个任务”之类的信息。
        /// </summary>
        public int CompletedTasksCount { get; set; }

        public double CurrentSpeed { get; set; }
    }
}