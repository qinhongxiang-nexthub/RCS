using RCS.Core.Map;
using RCS.Universal;
using System;
using System.Collections.Generic;

namespace RCS.Core.PathPlaning
{
    /// <summary>
    /// 蛇形路径规划器。
    /// 职责：
    /// 1. 根据地图网格尺寸与起止网格坐标，生成一条“蛇形（S 型）”的网格路径。
    /// </summary>
    public class SerpentinePathPlanner
    {
        /// <summary>地图对象，用来获取行列数（Rows / Cols）。</summary>
        private readonly IMap _map;

        public SerpentinePathPlanner(IMap map)
        {
            _map = map;
        }

        public IReadOnlyList<GridPosition> BuildSerpentineGridPath(
        int startRow, int startCol,
        int endRow, int endCol,
        bool firstRowLeftToRight)
        {
            var path = new List<GridPosition>();

            int rows = _map.Rows;
            int cols = _map.Cols;

            int rowStep = startRow <= endRow ? 1 : -1;
            int row = startRow;
            bool leftToRight = firstRowLeftToRight;

            path.Add(new GridPosition(startRow, startCol));

            while (true)
            {
                bool isEndRow = row == endRow;

                int rowStartCol = row == startRow ? startCol : (leftToRight ? 0 : cols - 1);
                int rowEndCol = isEndRow ? endCol : (leftToRight ? cols - 1 : 0);
                int colStep = rowStartCol <= rowEndCol ? 1 : -1;

                if (!path[path.Count - 1].Equals(new GridPosition(row, rowStartCol)))
                    path.Add(new GridPosition(row, rowStartCol));

                int c = rowStartCol;
                while (c != rowEndCol)
                {
                    c += colStep;
                    path.Add(new GridPosition(row, c));
                }

                if (isEndRow)
                    break;

                int nextRow = row + rowStep;
                nextRow = Math.Max(0, Math.Min(rows - 1, nextRow));
                path.Add(new GridPosition(nextRow, rowEndCol));

                row = nextRow;
                leftToRight = !leftToRight;
            }

            return path;
        }
    }
}