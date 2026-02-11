using Microsoft.VisualStudio.TestTools.UnitTesting;
using RCS.Core.Map;
using RCS.Core.PathPlaning;
using RCS.Universal;
using System.Linq;

namespace RCS.Tests
{
    [TestClass]
    public class PathPlannerTests
    {
        // ============================================================
        // 辅助方法
        // ============================================================

        private static Map CreateOpenMap(int rows, int cols)
        {
            return new Map(rows, cols);
        }

        private static Map CreateMapWithWall(int rows, int cols, int wallRow, int colStart, int colEnd)
        {
            var map = new Map(rows, cols);
            for (int c = colStart; c <= colEnd; c++)
                map.GetCell(new GridPosition(wallRow, c)).IsObstacle = true;
            return map;
        }

        // ============================================================
        // A* 测试
        // ============================================================

        [TestMethod]
        public void AStar_SameStartAndGoal_ReturnsSingleNode()
        {
            var map = CreateOpenMap(5, 5);
            var planner = new AStarGridPathPlanner(map, 0.55);
            var start = new GridPosition(2, 2);

            var path = planner.FindPath(start, start);

            Assert.AreEqual(1, path.Count);
            Assert.AreEqual(start, path[0]);
        }

        [TestMethod]
        public void AStar_StraightLine_FindsOptimalPath()
        {
            var map = CreateOpenMap(5, 5);
            var planner = new AStarGridPathPlanner(map, 0.55);
            var start = new GridPosition(0, 0);
            var goal = new GridPosition(0, 4);

            var path = planner.FindPath(start, goal);

            Assert.AreEqual(5, path.Count);         // 0,0 → 0,1 → 0,2 → 0,3 → 0,4
            Assert.AreEqual(start, path[0]);
            Assert.AreEqual(goal, path[path.Count - 1]);
        }

        [TestMethod]
        public void AStar_ObstacleBlocking_FindsDetour()
        {
            // 5x5 地图，第 1 行中间三格为墙
            //   0 1 2 3 4
            // 0 . . . . .
            // 1 . X X X .
            // 2 . . . . .
            var map = CreateMapWithWall(5, 5, wallRow: 1, colStart: 1, colEnd: 3);
            var planner = new AStarGridPathPlanner(map, 0.55);
            var start = new GridPosition(0, 2);
            var goal = new GridPosition(2, 2);

            var path = planner.FindPath(start, goal);

            Assert.IsTrue(path.Count > 0, "应该能找到绕行路径");
            Assert.AreEqual(start, path[0]);
            Assert.AreEqual(goal, path[path.Count - 1]);
            // 路径不应穿过障碍
            foreach (var p in path)
                Assert.IsTrue(map.IsWalkable(p), $"路径经过了障碍格 {p}");
        }

        [TestMethod]
        public void AStar_Unreachable_ReturnsEmpty()
        {
            // 完全封死目标（用墙包围）
            var map = CreateOpenMap(5, 5);
            // 在 (2,2) 四周设为障碍
            map.GetCell(new GridPosition(1, 2)).IsObstacle = true;
            map.GetCell(new GridPosition(3, 2)).IsObstacle = true;
            map.GetCell(new GridPosition(2, 1)).IsObstacle = true;
            map.GetCell(new GridPosition(2, 3)).IsObstacle = true;
            var planner = new AStarGridPathPlanner(map, 0.55);

            var path = planner.FindPath(new GridPosition(0, 0), new GridPosition(2, 2));

            Assert.AreEqual(0, path.Count);
        }

        [TestMethod]
        public void AStar_StartOnObstacle_ReturnsEmpty()
        {
            var map = CreateOpenMap(5, 5);
            map.GetCell(new GridPosition(0, 0)).IsObstacle = true;
            var planner = new AStarGridPathPlanner(map, 0.55);

            var path = planner.FindPath(new GridPosition(0, 0), new GridPosition(4, 4));

            Assert.AreEqual(0, path.Count);
        }

        [TestMethod]
        public void AStar_GoalOnObstacle_ReturnsEmpty()
        {
            var map = CreateOpenMap(5, 5);
            map.GetCell(new GridPosition(4, 4)).IsObstacle = true;
            var planner = new AStarGridPathPlanner(map, 0.55);

            var path = planner.FindPath(new GridPosition(0, 0), new GridPosition(4, 4));

            Assert.AreEqual(0, path.Count);
        }

        [TestMethod]
        public void AStar_PathIsContiguous()
        {
            var map = CreateOpenMap(10, 10);
            var planner = new AStarGridPathPlanner(map, 0.55);

            var path = planner.FindPath(new GridPosition(0, 0), new GridPosition(9, 9));

            Assert.IsTrue(path.Count > 0);
            for (int i = 1; i < path.Count; i++)
            {
                int dr = System.Math.Abs(path[i].Row - path[i - 1].Row);
                int dc = System.Math.Abs(path[i].Col - path[i - 1].Col);
                Assert.AreEqual(1, dr + dc, $"路径第 {i} 步不连续: {path[i - 1]} → {path[i]}");
            }
        }

        // ============================================================
        // Dijkstra 测试
        // ============================================================

        [TestMethod]
        public void Dijkstra_SameStartAndGoal_ReturnsSingleNode()
        {
            var map = CreateOpenMap(5, 5);
            var planner = new DijkstraGridPathPlanner(map, 0.55);
            var start = new GridPosition(2, 2);

            var path = planner.FindPath(start, start);

            Assert.AreEqual(1, path.Count);
            Assert.AreEqual(start, path[0]);
        }

        [TestMethod]
        public void Dijkstra_StraightLine_FindsOptimalPath()
        {
            var map = CreateOpenMap(5, 5);
            var planner = new DijkstraGridPathPlanner(map, 0.55);
            var start = new GridPosition(0, 0);
            var goal = new GridPosition(0, 4);

            var path = planner.FindPath(start, goal);

            Assert.AreEqual(5, path.Count);
            Assert.AreEqual(start, path[0]);
            Assert.AreEqual(goal, path[path.Count - 1]);
        }

        [TestMethod]
        public void Dijkstra_ObstacleBlocking_FindsDetour()
        {
            var map = CreateMapWithWall(5, 5, wallRow: 1, colStart: 1, colEnd: 3);
            var planner = new DijkstraGridPathPlanner(map, 0.55);
            var start = new GridPosition(0, 2);
            var goal = new GridPosition(2, 2);

            var path = planner.FindPath(start, goal);

            Assert.IsTrue(path.Count > 0, "应该能找到绕行路径");
            Assert.AreEqual(start, path[0]);
            Assert.AreEqual(goal, path[path.Count - 1]);
            foreach (var p in path)
                Assert.IsTrue(map.IsWalkable(p), $"路径经过了障碍格 {p}");
        }

        [TestMethod]
        public void Dijkstra_Unreachable_ReturnsEmpty()
        {
            var map = CreateOpenMap(5, 5);
            map.GetCell(new GridPosition(1, 2)).IsObstacle = true;
            map.GetCell(new GridPosition(3, 2)).IsObstacle = true;
            map.GetCell(new GridPosition(2, 1)).IsObstacle = true;
            map.GetCell(new GridPosition(2, 3)).IsObstacle = true;
            var planner = new DijkstraGridPathPlanner(map, 0.55);

            var path = planner.FindPath(new GridPosition(0, 0), new GridPosition(2, 2));

            Assert.AreEqual(0, path.Count);
        }

        [TestMethod]
        public void Dijkstra_PathIsContiguous()
        {
            var map = CreateOpenMap(10, 10);
            var planner = new DijkstraGridPathPlanner(map, 0.55);

            var path = planner.FindPath(new GridPosition(0, 0), new GridPosition(9, 9));

            Assert.IsTrue(path.Count > 0);
            for (int i = 1; i < path.Count; i++)
            {
                int dr = System.Math.Abs(path[i].Row - path[i - 1].Row);
                int dc = System.Math.Abs(path[i].Col - path[i - 1].Col);
                Assert.AreEqual(1, dr + dc, $"路径第 {i} 步不连续: {path[i - 1]} → {path[i]}");
            }
        }

        // ============================================================
        // 两种算法一致性
        // ============================================================

        [TestMethod]
        public void BothPlanners_ProduceSameLengthOnOpenMap()
        {
            var map = CreateOpenMap(10, 10);
            var astar = new AStarGridPathPlanner(map, 0.55);
            var dijkstra = new DijkstraGridPathPlanner(map, 0.55);
            var start = new GridPosition(0, 0);
            var goal = new GridPosition(9, 9);

            var pathA = astar.FindPath(start, goal);
            var pathD = dijkstra.FindPath(start, goal);

            // 无障碍时最短路径长度固定 = |dr| + |dc| + 1 = 19
            Assert.AreEqual(19, pathD.Count, "Dijkstra 最短路径长度");
            // A* 有转弯惩罚，路径可能更长或等长，但必须 >= Dijkstra
            Assert.IsTrue(pathA.Count >= pathD.Count,
                $"A* 路径({pathA.Count}) 不应短于 Dijkstra({pathD.Count})");
        }

        // ============================================================
        // 工厂测试
        // ============================================================

        [TestMethod]
        public void Factory_AStar_CreatesCorrectType()
        {
            var map = CreateOpenMap(5, 5);
            var planner = PathPlannerFactory.Create(PathAlgorithm.AStar, map, 0.55);
            Assert.IsInstanceOfType(planner, typeof(AStarGridPathPlanner));
        }

        [TestMethod]
        public void Factory_Dijkstra_CreatesCorrectType()
        {
            var map = CreateOpenMap(5, 5);
            var planner = PathPlannerFactory.Create(PathAlgorithm.Dijkstra, map, 0.55);
            Assert.IsInstanceOfType(planner, typeof(DijkstraGridPathPlanner));
        }

        [TestMethod]
        public void Factory_CreatedPlanner_CanFindPath()
        {
            var map = CreateOpenMap(5, 5);
            var planner = PathPlannerFactory.Create(PathAlgorithm.AStar, map, 0.55);

            var path = planner.FindPath(new GridPosition(0, 0), new GridPosition(4, 4));

            Assert.IsTrue(path.Count > 0);
        }
    }
}
