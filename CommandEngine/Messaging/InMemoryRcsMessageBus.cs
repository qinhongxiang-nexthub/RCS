using RCS.Core.Rcs.Messages;
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace RCS.Core.Rcs
{
    /// <summary>
    /// 一个基于内存的简单消息总线实现。
    /// 使用一个队列和单独的后台线程来分发消息。
    /// </summary>
    public class InMemoryRcsMessageBus : IRcsMessageBus, IDisposable
    {
        /// <summary>
        /// 消息队列，用来暂存待分发的消息。
        /// ConcurrentQueue 是线程安全的，适合多线程读写。
        /// </summary>
        private readonly ConcurrentQueue<RcsMessage> _queue = new();

        /// <summary>
        /// 线程同步事件。当有新消息入队时，唤醒分发线程。
        /// AutoResetEvent(false) 表示初始状态为非信号（阻塞状态）。
        /// </summary>
        private readonly AutoResetEvent _signal = new(false);

        /// <summary>
        /// 消息分发线程。一直运行，等待并分发队列中的消息。
        /// </summary>
        private readonly Thread _dispatcherThread;

        /// <summary>
        /// 控制分发线程的运行标志。
        /// 当被置为 false 时，分发线程的循环将结束。
        /// </summary>
        private bool _running = true;

        /// <summary>
        /// 当有消息被发布并从队列中取出准备分发时触发的事件。
        /// 订阅者可以通过 += 注册回调，以在消息到达时被通知。
        /// </summary>
        public event Action<RcsMessage> MessagePublished;

        /// <summary>
        /// 构造函数：初始化并启动分发线程。
        /// </summary>
        public InMemoryRcsMessageBus()
        {
            // 创建分发线程，指定线程执行的方法为 DispatchLoop
            _dispatcherThread = new Thread(DispatchLoop)
            {
                IsBackground = true,          // 后台线程，进程退出时不会阻止进程结束
                Name = "RcsMessageDispatcher" // 便于调试时识别
            };

            // 启动分发线程
            _dispatcherThread.Start();
        }

        /// <summary>
        /// 发布一条消息：
        /// 1. 把消息放入队列
        /// 2. 通过 _signal 通知分发线程有新消息可用
        /// </summary>
        /// <param name="message">要发布的消息</param>
        public void Publish(RcsMessage message)
        {
            // 将消息入队（线程安全）
            _queue.Enqueue(message);

            // 发出信号，唤醒正在等待的分发线程
            _signal.Set();
        }

        /// <summary>
        /// 分发线程的主循环：
        /// 1. 等待有新消息的信号
        /// 2. 从队列中不停取出所有可用的消息
        /// 3. 对每条消息触发 MessagePublished 事件
        /// 
        /// 该方法在单独的后台线程中执行。
        /// </summary>
        private void DispatchLoop()
        {
            // 当 _running 为 true 时持续循环
            while (_running)
            {
                // 等待信号：
                // - 如果当前没有信号，线程在这里阻塞
                // - 当 Publish 调用 _signal.Set() 后，这里会被唤醒
                _signal.WaitOne();

                // 被唤醒后，从队列中不断取消息，直到队列为空
                while (_queue.TryDequeue(out var msg))
                {
                    // 如果有订阅者，依次调用订阅者的回调，把消息传给它们
                    // ?. 表示如果 MessagePublished 为 null（没有订阅者），则不调用
                    MessagePublished?.Invoke(msg);
                }
            }

            // 循环结束后（_running == false），线程函数返回，线程随之结束
        }

        /// <summary>
        /// 释放资源：
        /// 1. 停止分发线程
        /// 2. 唤醒可能正在等待的线程
        /// 3. 等待分发线程退出
        /// </summary>
        public void Dispose()
        {
            // 告诉分发线程不再继续运行
            _running = false;

            // 设置信号，避免分发线程还在 WaitOne() 里阻塞
            _signal.Set();

            // 等待分发线程结束，确保退出前所有逻辑都执行完
            _dispatcherThread.Join();

            // 这里理论上还可以 _signal.Dispose()，不过当前代码没有写
        }
    }
}