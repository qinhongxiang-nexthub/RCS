namespace RCS.Universal
{
    /// <summary>
    /// 表示“网格”中的一个格子坐标（行、列）。
    /// 
    /// 使用场景示例：
    /// - 地图是一个二维数组或矩阵，每个格子都有行号、列号；
    /// - 机器人在地图上的位置，用 (Row, Col) 表示；
    /// - 路径规划算法（比如 A*）中，每个节点的坐标。
    /// </summary>
    public struct GridPosition
    {
        /// <summary>
        /// 行号（Row），通常对应“第几行”，从 0 或 1 开始取决于你的约定。
        /// 比如：Row = 0 表示第一行。
        /// </summary>
        public int Row { get; }

        /// <summary>
        /// 列号（Col），通常对应“第几列”，从 0 或 1 开始取决于你的约定。
        /// 比如：Col = 0 表示第一列。
        /// </summary>
        public int Col { get; }

        /// <summary>
        /// 构造函数：用指定的行、列创建一个网格坐标。
        /// 
        /// 使用示例：
        ///     var pos = new GridPosition(2, 3);
        ///     // 表示第 2 行，第 3 列（具体从 0 还是从 1 算看你的地图实现）
        /// </summary>
        /// <param name="row">行号</param>
        /// <param name="col">列号</param>
        public GridPosition(int row, int col)
        {
            Row = row;
            Col = col;
        }

        /// <summary>
        /// 把坐标转换成字符串，方便调试或日志输出。
        /// 例如：Row=2, Col=3 时，ToString() 返回 "(2,3)"。
        /// </summary>
        public override string ToString() => $"({Row},{Col})";
    }
}