using RCS.Core.Map;
using RCS.Universal;
using System.Collections.Generic;

namespace RCS.Core.PathPlaning
{
    public class AStarGridPathPlanner : IGridPathPlanner
    {
        private readonly IMap _map;
        private readonly double _cellSizeMeters;

        // 转弯惩罚：越大越倾向走"少转弯"的路径（但可能略变长）
        private const double TurnPenalty = 0.3;

        public AStarGridPathPlanner(IMap map, double cellSizeMeters)
        {
            _map = map;
            _cellSizeMeters = cellSizeMeters;
        }

        public IReadOnlyList<GridPosition> FindPath(GridPosition start, GridPosition goal)
        {
            return FindPathInternal(start, goal, null);
        }

        public IReadOnlyList<GridPosition> FindPath(GridPosition start, GridPosition goal,
            IReadOnlyDictionary<GridPosition, double> congestionWeights)
        {
            return FindPathInternal(start, goal, congestionWeights);
        }

        private IReadOnlyList<GridPosition> FindPathInternal(GridPosition start, GridPosition goal,
            IReadOnlyDictionary<GridPosition, double> congestionWeights)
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
            open.Enqueue(start, Heuristic(start, goal));

            while (open.Count > 0)
            {
                var (current, priority) = open.Dequeue();

                if (!gScore.TryGetValue(current, out var currentG))
                    continue;

                double currentF = currentG + Heuristic(current, goal);
                if (priority > currentF)
                    continue;

                if (current.Equals(goal))
                    return ReconstructPath(cameFrom, start, goal);

                foreach (var neighbor in _map.GetNeighbors(current))
                {
                    double turnCost = GetTurnCost(cameFrom, current, neighbor);

                    // 拥堵代价：经过拥堵格子要付出额外成本，鼓励绕行
                    double congestionCost = 0;
                    if (congestionWeights != null &&
                        congestionWeights.TryGetValue(neighbor, out var cw))
                        congestionCost = cw;

                    double tentativeG = currentG + 1 + turnCost + congestionCost;

                    if (!gScore.TryGetValue(neighbor, out var neighborG) || tentativeG < neighborG)
                    {
                        cameFrom[neighbor] = current;
                        gScore[neighbor] = tentativeG;

                        double f = tentativeG + Heuristic(neighbor, goal);
                        open.Enqueue(neighbor, f);
                    }
                }
            }

            return System.Array.Empty<GridPosition>();
        }

        private static double GetTurnCost(
            Dictionary<GridPosition, GridPosition> cameFrom,
            GridPosition current,
            GridPosition neighbor)
        {
            // 起点或尚无前驱：不加转弯代价
            if (!cameFrom.TryGetValue(current, out var prev))
                return 0;

            var dir1 = GetStepDirection(prev, current);
            var dir2 = GetStepDirection(current, neighbor);

            return dir1 == dir2 ? 0 : TurnPenalty;
        }

        private static (int dr, int dc) GetStepDirection(GridPosition from, GridPosition to)
        {
            int dr = to.Row - from.Row;
            int dc = to.Col - from.Col;
            return (dr, dc);
        }

        private static double Heuristic(GridPosition a, GridPosition b)
        {
            int dr = System.Math.Abs(a.Row - b.Row);
            int dc = System.Math.Abs(a.Col - b.Col);
            return dr + dc;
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