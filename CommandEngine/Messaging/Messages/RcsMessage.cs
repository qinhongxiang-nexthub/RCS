using System;

namespace RCS.Core.Rcs.Messages
{
    /// <summary>
    /// RCS 内部使用的“消息”对象。
    ///
    /// 作用：
    /// - 用来在 Rcs 核心、UI、其他模块之间传递事件/数据。
    /// - 例如：Rcs 每帧会发布一条 WorldStateUpdated 消息，
    ///   其中 Payload 就是 WorldStateSnapshotMessage（包含所有机器人世界状态）。
    ///
    /// 关联：
    /// - RcsMessageType：标识消息的种类（目前有 WorldStateUpdated）。
    /// - IRcsMessageBus：消息总线接口，Publish(RcsMessage) 时会把这个对象广播出去。
    /// - InMemoryRcsMessageBus：消息总线的内存实现，通过队列 + 事件分发这些 RcsMessage。
    /// </summary>
    public class RcsMessage
    {
        /// <summary>
        /// 消息类型：
        /// - 比如 WorldStateUpdated，表示“世界状态有更新”。
        /// - 后续可以扩展更多类型（RobotAdded、TaskUpdated、Log 等）。
        /// </summary>
        public RcsMessageType Type { get; set; }

        /// <summary>
        /// 消息产生的时间戳。
        /// 默认在创建对象时用 DateTime.Now 初始化。
        /// </summary>
        public DateTime Timestamp { get; set; } = DateTime.Now;

        /// <summary>
        /// 消息携带的具体内容（负载）。
        ///
        /// - 不同 Type 对应不同的 Payload 类型：
        ///   - 当 Type == WorldStateUpdated 时，Payload 通常是 WorldStateSnapshotMessage。
        ///   - 将来可以是其它 DTO 或简单字符串/数值等。
        ///
        /// - 因为类型是 object，所以在消费方需要根据 Type 做强制转换：
        ///   var snapshot = (WorldStateSnapshotMessage)msg.Payload;
        /// </summary>
        public object Payload { get; set; }

        /// <summary>
        /// 构造函数：指定消息类型和负载。
        /// 时间戳使用默认值（当前时间），也可以在外部手动覆盖 Timestamp。
        /// </summary>
        public RcsMessage(RcsMessageType type, object payload)
        {
            Type = type;
            Payload = payload;
        }
    }
}