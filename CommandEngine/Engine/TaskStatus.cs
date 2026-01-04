namespace RCS.Core.Rcs
{
    /// <summary>
    /// RCS 支持的任务类型。
    /// 目前只有：无任务 / 蛇形任务 / 自动寻路。
    /// 后续如果扩展业务，可以继续在这里加枚举值。
    /// </summary>
    public enum RcsTaskType
    {
        None = 0,
        Serpentine = 1,

        // 新增两种自动寻路任务
        DijkstraPathFinding = 2,
        AStarPathFinding = 3
    }

    /// <summary>
    /// 描述某个机器人当前任务的状态：
    /// - 任务类型
    /// - 本次任务一共多少条指令
    /// - 目前完成了多少条指令
    /// - 任务是否还在执行
    /// </summary>
    public class RcsTaskStatus
    {
        /// <summary>当前任务类型。</summary>
        public RcsTaskType TaskType { get; set; } = RcsTaskType.None;

        /// <summary>
        /// 本次任务总共计划的指令数量。
        /// 蛇形任务中，这个值来自 SerpentinePathPlanner 里实际 enqueue 的命令数量。
        /// </summary>
        public int TotalCommands { get; set; }

        /// <summary>
        /// 已经完成的指令数量。
        /// 在 Rcs.Update 中，每帧根据 RobotTickReport.CompletedCommandsThisTick 进行累加。
        /// </summary>
        public int CompletedCommands { get; set; }

        /// <summary>
        /// 任务是否还在执行。
        /// 当 CompletedCommands >= TotalCommands 时会被设为 false。
        /// </summary>
        public bool IsRunning { get; set; }

        /// <summary>
        /// 任务进度百分比，0~100 之间。
        /// UI 上会用这个值来显示“蛇形任务进度 x%”。
        /// </summary>
        /// 

        public double ProgressPercent =>
            TotalCommands > 0 ? (CompletedCommands * 100.0 / TotalCommands) : 0;
    }
}