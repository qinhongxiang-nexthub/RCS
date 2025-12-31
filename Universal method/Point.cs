namespace RCS.Universal
{
    /// <summary>
    /// 通用的二维点类型，使用 float 表示坐标。
    /// 
    /// 使用场景示例：
    /// - 地图上某个位置（X, Y）
    /// - 路径规划结果中的一个路径点
    /// - 机器人在某一帧中的实际物理坐标（单位通常为米）
    /// </summary>
    public struct Point
    {
        /// <summary>
        /// 点的 X 坐标。
        /// 具体含义依你的坐标系约定而定：
        /// - 可能是“向右为正”的水平轴；
        /// - 或者是其他物理/数学坐标。
        /// </summary>
        public float X { get; set; }

        /// <summary>
        /// 点的 Y 坐标。
        /// 具体含义依你的坐标系约定而定：
        /// - 常见约定：屏幕/地图上“向下为正”或数学坐标系中“向上为正”。
        /// </summary>
        public float Y { get; set; }

        /// <summary>
        /// 构造函数：传入 X、Y 值，创建一个点。
        /// 
        /// 使用示例：
        ///     var p = new Point(1.5f, 2.0f);
        /// </summary>
        /// <param name="x">X 坐标</param>
        /// <param name="y">Y 坐标</param>
        public Point(float x, float y)
        {
            X = x;
            Y = y;
        }
    }
}