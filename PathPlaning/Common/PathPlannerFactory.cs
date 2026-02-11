using RCS.Core.Map;

namespace RCS.Core.PathPlaning
{
    /// <summary>
    /// 路径规划器工厂：根据算法策略创建 IGridPathPlanner 实例。
    /// 将路径规划器的创建逻辑集中管理，避免在业务代码中直接 new 具体实现。
    /// </summary>
    public static class PathPlannerFactory
    {
        /// <summary>
        /// 根据算法枚举创建对应的路径规划器。
        /// </summary>
        /// <param name="algorithm">路径算法选择</param>
        /// <param name="map">地图对象</param>
        /// <param name="cellSizeMeters">格子尺寸（米）</param>
        public static IGridPathPlanner Create(PathAlgorithm algorithm, IMap map, double cellSizeMeters)
        {
            switch (algorithm)
            {
                case PathAlgorithm.Dijkstra:
                    return new DijkstraGridPathPlanner(map, cellSizeMeters);
                case PathAlgorithm.AStar:
                default:
                    return new AStarGridPathPlanner(map, cellSizeMeters);
            }
        }
    }
}
