namespace RCS.Core.Rcs
{
    /// <summary>
    /// RCS 全局配置：集中管理所有仿真/物理/UI 参数。
    /// 解决各处硬编码魔法数字(0.55, 1.5, 0.5 等)散布多个文件的不一致风险。
    /// </summary>
    public class RcsConfig
    {
        // ============================================================
        // 网格
        // ============================================================

        /// <summary>每个格子的物理尺寸（米/格）。</summary>
        public double CellSizeMeters { get; set; } = 0.55;

        // ============================================================
        // 地图
        // ============================================================

        /// <summary>默认地图行数。</summary>
        public int DefaultMapRows { get; set; } = 30;

        /// <summary>默认地图列数。</summary>
        public int DefaultMapCols { get; set; } = 30;

        // ============================================================
        // 速度
        // ============================================================

        /// <summary>全局速度上限（m/s），MoveStraight 的 vMax。</summary>
        public double DefaultSpeedLimit { get; set; } = 1.5;

        /// <summary>UI 速度调节步长（m/s）。</summary>
        public double SpeedStep { get; set; } = 0.1;

        /// <summary>UI 允许设置的最大速度上限（m/s）。</summary>
        public double MaxSpeedCap { get; set; } = 10.0;

        // ============================================================
        // 加速度
        // ============================================================

        /// <summary>默认线加速度（m/s²）。</summary>
        public double DefaultAcceleration { get; set; } = 0.5;

        /// <summary>Robot 默认最大加速度（m/s²）。</summary>
        public double MaxAcceleration { get; set; } = 1.0;

        /// <summary>Robot 默认最大减速度（m/s²）。</summary>
        public double MaxDeceleration { get; set; } = 1.5;

        /// <summary>UI 加速度调节步长（m/s²）。</summary>
        public double AccStep { get; set; } = 0.1;

        // ============================================================
        // 机器人物理
        // ============================================================

        /// <summary>机器人半径（米），用于边界裁剪。</summary>
        public double RobotRadiusMeters { get; set; } = 0.22;

        /// <summary>默认旋转角速度（rad/s）。</summary>
        public double DefaultRotateSpeed { get; set; } = System.Math.PI / 2;

        // ============================================================
        // 路径规划
        // ============================================================

        /// <summary>TrafficController 锁窗口前瞻步数。</summary>
        public int Lookahead { get; set; } = 30;

        /// <summary>A* 转弯惩罚权重。</summary>
        public double AStarTurnPenalty { get; set; } = 0.3;

        // ============================================================
        // 定时器 / 仿真
        // ============================================================

        /// <summary>仿真线程 Sleep 间隔（ms），约等于 1000/interval Hz。</summary>
        public int SimulationIntervalMs { get; set; } = 10;

        /// <summary>UI 渲染刷新间隔（ms），33 ≈ 30fps。</summary>
        public int RenderIntervalMs { get; set; } = 33;

        // ============================================================
        // 派生属性（只读）
        // ============================================================

        /// <summary>第一个格子的中心坐标（= CellSize / 2），用于默认机器人起始位置。</summary>
        public double FirstCellCenter => CellSizeMeters / 2.0;
    }
}
