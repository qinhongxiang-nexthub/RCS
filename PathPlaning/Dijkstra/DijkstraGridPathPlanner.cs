using RCS.Universal;
using System.Collections.Generic;

namespace RCS.Core.PathPlaning
{
    public class DijkstraGridPathPlanner : IGridPathPlanner
    {
        private readonly Map.Map _map;
        private readonly double _cellSizeMeters;

        public DijkstraGridPathPlanner(Map.Map map, double cellSizeMeters)
        {
            _map = map;
            _cellSizeMeters = cellSizeMeters;
        }

        public IReadOnlyList<GridPosition> FindPath(GridPosition start, GridPosition goal)
        {
            if (!_map.IsWalkable(start) || !_map.IsWalkable(goal))
                return System.Array.Empty<GridPosition>();

            if (start.Equals(goal))
                return new List<GridPosition> { start };

            var cameFrom = new Dictionary<GridPosition, GridPosition>();
            var gScore = new Dictionary<GridPosition, double>
            {
                [start] = 0
            };

            var open = new MinPriorityQueue<GridPosition>(EqualityComparer<GridPosition>.Default);
            open.Enqueue(start, 0);

            while (open.Count > 0)
            {
                var (current, priority) = open.Dequeue();

                // 关键：因为我们允许重复入队，所以这里要做“过期条目”过滤
                if (!gScore.TryGetValue(current, out var currentG) || priority > currentG)
                    continue;

                if (current.Equals(goal))
                    return ReconstructPath(cameFrom, start, goal);

                foreach (var neighbor in _map.GetNeighbors(current))
                {
                    // 四连通，每步代价=1（也可扩展成地图成本）
                    double tentativeG = currentG + 1;

                    if (!gScore.TryGetValue(neighbor, out var neighborG) || tentativeG < neighborG)
                    {
                        cameFrom[neighbor] = current;
                        gScore[neighbor] = tentativeG;
                        open.Enqueue(neighbor, tentativeG);
                    }
                }
            }

            return System.Array.Empty<GridPosition>();
        }

        private static IReadOnlyList<GridPosition> ReconstructPath(
            Dictionary<GridPosition, GridPosition> cameFrom,
            GridPosition start,
            GridPosition goal)
        {
            var path = new List<GridPosition>();
            var current = goal;

            path.Add(current);

            while (!current.Equals(start))
            {
                if (!cameFrom.TryGetValue(current, out var prev))
                    return System.Array.Empty<GridPosition>();

                current = prev;
                path.Add(current);
            }

            path.Reverse();
            return path;
        }
    }
}