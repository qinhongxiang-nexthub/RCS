using RCS.Core.Rcs.Messages;
using RCS.Universal;
using SkiaSharp.Views.Desktop;
using System;
using System.Collections.Generic;

namespace RCS.UI.Skia
{
    public class SkiaCanvasHost : SKControl
    {
        public IReadOnlyList<RobotWorldStateDto> Robots { get; set; }
        public CoordinateTransformer Transformer { get; set; }

        private readonly ISkiaSceneRenderer _renderer;

        public SkiaSceneRenderer SceneRenderer { get; } = new SkiaSceneRenderer();

        public RCS.Core.Map.IMap Map { get; set; }

        // 目标格子（Host -> Renderer）
        public GridPosition? TargetCell
        {
            get => SceneRenderer.TargetCell;
            set
            {
                SceneRenderer.TargetCell = value;
                Invalidate();
            }
        }

        public IReadOnlyList<GridPosition> PathCells
        {
            get => SceneRenderer.PathCells;
            set
            {
                SceneRenderer.PathCells = value;
                Invalidate();
            }
        }

        public IReadOnlyDictionary<Guid, IReadOnlyList<GridPosition>> PathsByRobot
        {
            get => SceneRenderer.PathsByRobot;
            set
            {
                SceneRenderer.PathsByRobot = value;
                Invalidate();
            }
        }

        public SkiaCanvasHost()
        {
            // 默认使用 SkiaSceneRenderer，也可以通过构造函数注入
            _renderer = new SkiaSceneRenderer();
        }

        protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
        {
            base.OnPaintSurface(e);

            if (Map == null || Robots == null || Transformer == null)
                return;

            SceneRenderer.Render(e.Surface.Canvas, e.Info, Map, Robots, Transformer);
        }
    }
}