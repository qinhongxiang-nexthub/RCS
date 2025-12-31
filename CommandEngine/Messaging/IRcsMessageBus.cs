using RCS.Core.Rcs.Messages;
using System;

namespace RCS.Core.Rcs
{
    /// <summary>
    /// RCS 消息总线接口。
    /// 
    /// 设计意图：
    /// - 提供一个统一的发布/订阅消息的抽象，不关心具体实现（内存、MQ 等）。
    /// - 通过 Publish 发布消息，通过订阅 MessagePublished 接收消息。
    /// 
    /// 使用方式（伪代码）：
    /// 
    /// IRcsMessageBus bus = new InMemoryRcsMessageBus();
    /// 
    /// // 订阅消息
    /// bus.MessagePublished += msg =>
    /// {
    ///     // 收到消息后的处理逻辑
    ///     Console.WriteLine($"收到消息：{msg}");
    /// };
    /// 
    /// // 发布消息
    /// bus.Publish(new RcsMessage { ... });
    /// </summary>
    public interface IRcsMessageBus
    {
        /// <summary>
        /// 发布一条消息到消息总线。
        /// 
        /// 对于当前的 InMemoryRcsMessageBus 实现来说：
        /// - 会把消息放入内部队列；
        /// - 通知后台线程去分发这条消息；
        /// - 最终会触发 MessagePublished 事件，让所有订阅者收到这条消息。
        /// </summary>
        /// <param name="message">要发布的消息对象。</param>
        void Publish(RcsMessage message);

        /// <summary>
        /// 当有消息被从总线上“分发”出来时触发的事件。
        /// 
        /// 使用方式：
        /// - 通过 += 为该事件添加一个回调方法（订阅者）；
        /// - 当消息总线处理完内部逻辑后，会调用这些回调，把 RcsMessage 传入。
        /// 
        /// 例如：
        /// bus.MessagePublished += msg =>
        /// {
        ///     // 在这里处理收到的 msg
        /// };
        /// </summary>
        event Action<RcsMessage> MessagePublished;
    }
}