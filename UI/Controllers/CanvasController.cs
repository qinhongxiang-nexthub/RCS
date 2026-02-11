using RCS.Core.Map;
using RCS.Core.Rcs;
using RCS.UI.Skia;
using RCS.Universal;
using System;
using System.Windows.Forms;

namespace RCS.UI.Controllers
{
    /// <summary>
    /// 画布控制器：负责画布交互逻辑
    /// - 鼠标平移（拖拽画布）
    /// - 滚轮缩放（以鼠标为中心）
    /// - 障碍编辑（左键设置/右键取消障碍）
    /// - 目标选点（右键点选寻路目标格）
    /// - 画布变换适配（地图铺满画布）
    /// </summary>
    public class CanvasController
    {
        private readonly SkiaCanvasHost _canvas;
        private readonly CoordinateTransformer _transformer;
        private readonly IMap _map;
        private readonly UIStateManager _state;

        // 平移拖拽状态
        private bool _isPanning;
        private System.Drawing.Point _lastMousePoint;

        // 障碍编辑模式
        private bool _isObstacleEditMode;

        // 右键点选的目标格
        private GridPosition? _pendingTargetCell;

        /// <summary>当目标格被设置时触发（robotId, targetCell）</summary>
        public event Action<Guid, GridPosition> TargetCellSet;

        public CanvasController(
            SkiaCanvasHost canvas,
            CoordinateTransformer transformer,
            IMap map,
            UIStateManager state)
        {
            _canvas = canvas;
            _transformer = transformer;
            _map = map;
            _state = state;
        }

        /// <summary>是否处于障碍编辑模式</summary>
        public bool IsObstacleEditMode => _isObstacleEditMode;

        /// <summary>当前待确认的目标格（A*/Dijkstra 终点）</summary>
        public GridPosition? PendingTargetCell
        {
            get => _pendingTargetCell;
            set => _pendingTargetCell = value;
        }

        /// <summary>
        /// 绑定所有画布鼠标事件
        /// </summary>
        public void BindEvents()
        {
            _canvas.MouseDown += OnMouseDown;
            _canvas.MouseMove += OnMouseMove;
            _canvas.MouseUp += OnMouseUp;
            _canvas.MouseWheel += OnMouseWheel;

            _canvas.SizeChanged += (s, e) =>
            {
                UpdateCanvasTransform();
                _canvas.Invalidate();
            };

            _canvas.Focus();
        }

        /// <summary>
        /// 根据地图尺寸与画布尺寸计算基础缩放与偏移，让地图尽量铺满画布
        /// </summary>
        public void UpdateCanvasTransform()
        {
            if (_map == null || _canvas.Width <= 0 || _canvas.Height <= 0)
                return;

            double worldWidthMeters = _map.Cols * _transformer.CellSizeMeters;
            double worldHeightMeters = _map.Rows * _transformer.CellSizeMeters;

            int marginPx = 10;
            int drawableWidth = Math.Max(1, _canvas.Width - marginPx * 2);
            int drawableHeight = Math.Max(1, _canvas.Height - marginPx * 2);

            double scaleX = drawableWidth / worldWidthMeters;
            double scaleY = drawableHeight / worldHeightMeters;
            double baseScale = Math.Min(scaleX, scaleY);

            _transformer.BaseScale = baseScale;
            _transformer.BaseOffset = new Point(marginPx, marginPx);
        }

        /// <summary>障碍编辑模式开关</summary>
        public bool ToggleObstacleEditMode()
        {
            _isObstacleEditMode = !_isObstacleEditMode;
            _canvas.Focus();
            return _isObstacleEditMode;
        }

        /// <summary>重置视图变换（取消缩放/平移）</summary>
        public void ResetTransform()
        {
            _transformer.ViewScale = 1.0;
            _transformer.PanOffset = new Point(0, 0);
        }

        // ============================================================
        // 鼠标事件处理
        // ============================================================

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_isObstacleEditMode)
                {
                    ToggleObstacleFromMouse(e.Location, isSetObstacle: true);
                    return;
                }

                _isPanning = true;
                _lastMousePoint = e.Location;
                _canvas.Cursor = Cursors.Hand;
                return;
            }

            if (e.Button == MouseButtons.Right)
            {
                if (TryRemoveObstacleFromMouse(e.Location))
                    return;

                SetTargetCellFromMouse(e.Location);
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isPanning)
                return;

            int dx = e.X - _lastMousePoint.X;
            int dy = e.Y - _lastMousePoint.Y;
            _lastMousePoint = e.Location;

            var pan = _transformer.PanOffset;
            _transformer.PanOffset = new Point(pan.X + dx, pan.Y + dy);

            _canvas.Invalidate();
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            if (_isPanning && e.Button == MouseButtons.Left)
            {
                _isPanning = false;
                _canvas.Cursor = Cursors.Default;
            }
        }

        private void OnMouseWheel(object sender, MouseEventArgs e)
        {
            float zoomFactor = 1.1f;

            double oldViewScale = _transformer.ViewScale;
            double newViewScale = oldViewScale;

            if (e.Delta > 0) newViewScale *= zoomFactor;
            else if (e.Delta < 0) newViewScale /= zoomFactor;

            newViewScale = Math.Max(0.2, Math.Min(5.0, newViewScale));

            double oldScale = _transformer.BaseScale * oldViewScale;
            double newScale = _transformer.BaseScale * newViewScale;

            var baseOffset = _transformer.BaseOffset;
            var oldPan = _transformer.PanOffset;

            double worldX = (e.X - (baseOffset.X + oldPan.X)) / oldScale;
            double worldY = (e.Y - (baseOffset.Y + oldPan.Y)) / oldScale;

            _transformer.ViewScale = newViewScale;

            float newPanX = (float)(e.X - baseOffset.X - worldX * newScale);
            float newPanY = (float)(e.Y - baseOffset.Y - worldY * newScale);
            _transformer.PanOffset = new Point(newPanX, newPanY);

            _canvas.Invalidate();
        }

        // ============================================================
        // 目标格与障碍编辑辅助方法
        // ============================================================

        private void SetTargetCellFromMouse(System.Drawing.Point mousePoint)
        {
            _transformer.ScreenToWorld(mousePoint.X, mousePoint.Y, out double worldX, out double worldY);
            var rawGrid = _transformer.WorldToGrid(new WorldPosition(worldX, worldY, 0.0));

            int row = Math.Max(0, Math.Min(_map.Rows - 1, rawGrid.Row));
            int col = Math.Max(0, Math.Min(_map.Cols - 1, rawGrid.Col));

            _pendingTargetCell = new GridPosition(row, col);

            if (_state.CurrentRobotId is Guid id)
            {
                _state.PathFindingStarted = true;
                TargetCellSet?.Invoke(id, _pendingTargetCell.Value);
            }

            _canvas.TargetCell = _pendingTargetCell;
            _canvas.Invalidate();
        }

        private GridPosition GetGridFromMouse(System.Drawing.Point mousePoint)
        {
            _transformer.ScreenToWorld(mousePoint.X, mousePoint.Y, out double worldX, out double worldY);
            var rawGrid = _transformer.WorldToGrid(new WorldPosition(worldX, worldY, 0.0));

            int row = Math.Max(0, Math.Min(_map.Rows - 1, rawGrid.Row));
            int col = Math.Max(0, Math.Min(_map.Cols - 1, rawGrid.Col));
            return new GridPosition(row, col);
        }

        private void ToggleObstacleFromMouse(System.Drawing.Point mousePoint, bool isSetObstacle)
        {
            if (_map == null) return;

            var cellPos = GetGridFromMouse(mousePoint);
            var cell = _map.GetCell(cellPos);
            cell.IsObstacle = isSetObstacle;

            if (_pendingTargetCell.HasValue &&
                _pendingTargetCell.Value.Row == cellPos.Row &&
                _pendingTargetCell.Value.Col == cellPos.Col)
            {
                _pendingTargetCell = null;
                _canvas.TargetCell = null;
            }

            _canvas.PathCells = Array.Empty<GridPosition>();
            _canvas.Invalidate();
        }

        private bool TryRemoveObstacleFromMouse(System.Drawing.Point mousePoint)
        {
            if (_map == null) return false;

            var cellPos = GetGridFromMouse(mousePoint);
            var cell = _map.GetCell(cellPos);

            if (!cell.IsObstacle) return false;

            cell.IsObstacle = false;
            _canvas.PathCells = Array.Empty<GridPosition>();
            _canvas.Invalidate();
            return true;
        }
    }
}
