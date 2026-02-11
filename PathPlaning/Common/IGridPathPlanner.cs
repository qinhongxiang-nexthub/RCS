using RCS.Universal; // 如果你有 GridPosition / Point 等
using System.Collections.Generic;

namespace RCS.Core.PathPlaning
{
    /// <summary>
    /// 网格路径规划接口：给定起点和终点格子(row/col)，返回经过的格子序列。
    /// </summary>
    public interface IGridPathPlanner
    {
        /// <summary>
        /// 规划从起点到终点的一条路径（格子坐标）。
        /// 如果不可达，返回空列表。
        /// </summary>
        IReadOnlyList<GridPosition> FindPath(GridPosition start, GridPosition goal);

        /// <summary>
        /// 带拥堵权重的路径规划。
        /// congestionWeights 中的每个格子会被加上额外通行代价，
        /// 鼓励规划器选择更空闲的路线。不在字典中的格子代价为 0。
        /// </summary>
        IReadOnlyList<GridPosition> FindPath(GridPosition start, GridPosition goal,
            IReadOnlyDictionary<GridPosition, double> congestionWeights);
    }
}