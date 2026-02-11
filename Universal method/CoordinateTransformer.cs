

namespace RCS.Universal
{
    public class CoordinateTransformer
    {
        public double CellSizeMeters { get; set; }

        public CoordinateTransformer(double cellSizeMeters = 0.55)
        {
            CellSizeMeters = cellSizeMeters;
        }

        /// <summary>基础缩放（由 UpdateCanvasTransform 计算，保证网格能铺满画布）</summary>
        public double BaseScale { get; set; } = 50.0;

        /// <summary>用户交互缩放因子（1.0 为默认，无缩放）</summary>
        public double ViewScale { get; set; } = 1.0;

        /// <summary>用户平移偏移量（像素）</summary>
        public Point PanOffset { get; set; } = new Point(0, 0);

        /// <summary>基础偏移（让世界(0,0)落在画布左上角 + margin）</summary>
        public Point BaseOffset { get; set; } = new Point(50, 50);

        /// <summary>综合缩放：基础缩放 * 视图缩放</summary>
        public double Scale => BaseScale * ViewScale;

        /// <summary>综合偏移：基础偏移 + 平移偏移</summary>
        private Point TotalOffset
            => new Point(BaseOffset.X + PanOffset.X, BaseOffset.Y + PanOffset.Y);

        public Point WorldToScreen(WorldPosition world)
        {
            var offset = TotalOffset;
            float x = (float)(world.X * Scale + offset.X);
            float y = (float)(world.Y * Scale + offset.Y);
            return new Point(x, y);
        }

        public WorldPosition GridToWorld(GridPosition grid, double theta = 0.0)
        {
            double x = (grid.Col + 0.5) * CellSizeMeters;
            double y = (grid.Row + 0.5) * CellSizeMeters;
            return new WorldPosition(x, y, theta);
        }

        public GridPosition WorldToGrid(WorldPosition world)
        {
            int col = (int)(world.X / CellSizeMeters);
            int row = (int)(world.Y / CellSizeMeters);


            return new GridPosition(row, col);
        }

        /// <summary>
        /// 将屏幕坐标转换为世界坐标（米）。
        /// </summary>
        public void ScreenToWorld(double screenX, double screenY, out double worldX, out double worldY)
        {
            double totalScale = BaseScale * ViewScale;
            var offsetX = BaseOffset.X + PanOffset.X;
            var offsetY = BaseOffset.Y + PanOffset.Y;

            worldX = (screenX - offsetX) / totalScale;
            worldY = (screenY - offsetY) / totalScale;
        }
    }
}