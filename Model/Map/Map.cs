using RCS.Universal;
using System.Collections.Generic;

namespace RCS.Core.Map
{
    /// <summary>
    /// 网格地图（Grid Map）。
    /// 
    /// 职责：
    /// - 用二维数组 _cells 表示整张地图，每个单元格是一个 MapCell。
    /// - 提供基础查询：
    ///   - 地图行列数（Rows / Cols）
    ///   - 访问指定格子（GetCell）
    ///   - 判断某格子是否可通行（IsWalkable）
    ///   - 获取某格子的 4 邻接可通行格子（GetNeighbors）
    /// 
    /// 与其他模块的关系：
    /// - SerpentinePathPlanner：
    ///   - 使用 Map.Rows / Map.Cols 决定蛇形路径覆盖的行列范围。
    ///   - 可以扩展使用 IsWalkable / GetNeighbors 做更智能的路径规划（比如避障）。
    /// - Rcs：
    ///   - 使用 Map.Rows / Map.Cols 计算世界坐标边界（mapWidthMeters / mapHeightMeters）。
    ///   - 使用 cellSize（例如 0.55m）把 GridPosition 映射到 WorldPosition。
    /// - UI（Skia 绘制）：
    ///   - 根据 Rows / Cols 画出网格背景。
    ///   - 根据 MapCell 是否障碍绘制不同颜色。
    /// </summary>
    public class Map : IMap
    {
        /// <summary>
        /// 地图总行数。
        /// 行号从 0 到 Rows-1，通常 Row 方向对应世界坐标的 Y 方向。
        /// </summary>
        public int Rows { get; }

        /// <summary>
        /// 地图总列数。
        /// 列号从 0 到 Cols-1，通常 Col 方向对应世界坐标的 X 方向。
        /// </summary>
        public int Cols { get; }

        /// <summary>
        /// 实际存储地图数据的二维数组：
        /// _cells[row, col] 表示位置 (row, col) 的 MapCell。
        /// MapCell 一般包含：
        /// - IsObstacle：是否为障碍
        /// - 其他属性（高度、成本等，可扩展）
        /// </summary>
        private readonly MapCell[,] _cells;

        /// <summary>
        /// 创建一张 rows x cols 的网格地图，并为每个格子初始化一个 MapCell。
        /// 初始时默认所有格子都是“非障碍”，后续可以再标记。
        /// </summary>
        public Map(int rows, int cols)
        {
            Rows = rows;
            Cols = cols;

            _cells = new MapCell[rows, cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    _cells[r, c] = new MapCell();
        }

        /// <summary>
        /// 根据网格坐标（GridPosition）获取对应的 MapCell 引用。
        /// 注意：这里不做越界检查，调用前应该保证 pos 在合法范围内。
        /// </summary>
        public MapCell GetCell(GridPosition pos) => _cells[pos.Row, pos.Col];

        /// <summary>
        /// 判断一个网格是否可通行（walkable）。
        /// 规则：
        /// - 若位置越界（row/col 超出 0~Rows-1 / 0~Cols-1），则不可通行。
        /// - 若该格子被标记为障碍（IsObstacle == true），则不可通行。
        /// - 否则可通行。
        /// 
        /// 用途：
        /// - SerpentinePathPlanner 或将来的自动寻路（A* 等）在构造路径时，可用它过滤无效节点。
        /// - UI 也可以根据 IsObstacle 状态把障碍格子画成深色。
        /// </summary>
        public bool IsWalkable(GridPosition pos)
        {
            // 1. 越界检查
            if (pos.Row < 0 || pos.Row >= Rows || pos.Col < 0 || pos.Col >= Cols)
                return false;

            // 2. 未越界时，根据 MapCell.IsObstacle 判定可通行性
            return !_cells[pos.Row, pos.Col].IsObstacle;
        }

        /// <summary>
        /// 获取某个网格的 4 邻接可通行格子：
        /// - 上： (row-1, col)
        /// - 下： (row+1, col)
        /// - 左： (row, col-1)
        /// - 右： (row, col+1)
        ///
        /// 仅返回 IsWalkable == true 的邻居（即在地图范围内且非障碍）。
        ///
        /// 用途：
        /// - A*、BFS 等寻路算法中，用它来拓展邻居节点。
        /// - 也可以在需要时作为“相邻可走格”的通用工具函数。
        /// </summary>
        public IEnumerable<GridPosition> GetNeighbors(GridPosition pos)
        {
            // 四连通方向（上、下、左、右）
            var deltas = new[] { (-1, 0), (1, 0), (0, -1), (0, 1) };

            foreach (var (dr, dc) in deltas)
            {
                var n = new GridPosition(pos.Row + dr, pos.Col + dc);
                if (IsWalkable(n))
                    yield return n;
            }
        }
    }
}