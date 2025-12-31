using System.Collections.Generic;

namespace RCS.Core.Rcs.Messages
{
    /// <summary>
    /// 一帧“世界状态快照”消息的负载对象。
    ///
    /// 作用：
    /// - Rcs 在每次 Update() 结束时，会收集所有机器人的 RobotWorldState，
    ///   转换成 RobotWorldStateDto 列表，然后构造 WorldStateSnapshotMessage，
    ///   作为 RcsMessage.Payload 发送出去（Type = WorldStateUpdated）。
    ///
    /// - UI 或其他订阅者在收到 RcsMessage 后：
    ///     var msg = (WorldStateSnapshotMessage)rcsMessage.Payload;
    ///     遍历 msg.Robots，即可拿到当前所有机器人的 Pose/State 等信息，
    ///     用于绘制画面或更新文本。
    ///
    /// 关联：
    /// - 与 Rcs.PublishWorldState() 紧密配合使用。
    /// - 与 RobotWorldStateDto 一起构成“对外暴露的世界状态数据结构”。
    /// </summary>
    public class WorldStateSnapshotMessage
    {
        /// <summary>
        /// 当前这一帧中，所有机器人的世界状态列表（只读）。
        /// 每个元素是一个 RobotWorldStateDto。
        /// </summary>
        public IReadOnlyList<RobotWorldStateDto> Robots { get; set; }

        /// <summary>
        /// 用指定的机器人状态列表构造一个世界状态快照。
        /// 通常由 Rcs.PublishWorldState() 调用。
        /// </summary>
        public WorldStateSnapshotMessage(IReadOnlyList<RobotWorldStateDto> robots)
        {
            Robots = robots;
        }
    }
}