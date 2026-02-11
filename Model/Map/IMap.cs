using RCS.Universal;
using System.Collections.Generic;

namespace RCS.Core.Map
{
    /// <summary>
    /// 网格地图接口：定义地图的只读查询能力。
    /// </summary>
    public interface IMap
    {
        int Rows { get; }
        int Cols { get; }
        MapCell GetCell(GridPosition pos);
        bool IsWalkable(GridPosition pos);
        IEnumerable<GridPosition> GetNeighbors(GridPosition pos);
    }
}
