using RCS.Core.Map;
using RCS.Core.Rcs.Messages;
using RCS.Universal;
using SkiaSharp.Views.Desktop;
using System;
using System.Collections.Generic;

namespace RCS.UI.Skia
{
    public class SkiaCanvasHost : SKControl
    {
        public Map Map { get; set; }
        public IReadOnlyList<RobotWorldStateDto> Robots { get; set; }
        public CoordinateTransformer Transformer { get; set; }

        private readonly ISkiaSceneRenderer _renderer;

        public SkiaCanvasHost()
        {
            // 默认使用 SkiaSceneRenderer，也可以通过构造函数注入
            _renderer = new SkiaSceneRenderer();
        }

        protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
        {
            base.OnPaintSurface(e);

            if (Map == null || Transformer == null)
                return;

            _renderer.Render(
                e.Surface.Canvas,
                e.Info,
                Map,
                Robots ?? Array.Empty<RobotWorldStateDto>(),
                Transformer);
        }
    }
}