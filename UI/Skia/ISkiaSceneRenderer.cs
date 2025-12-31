using RCS.Core.Map;
using RCS.Core.Rcs.Messages;
using RCS.Universal;
using SkiaSharp;
using System.Collections.Generic;

namespace RCS.UI.Skia
{
    /// <summary>
    /// 专门面向 Skia 的渲染接口
    /// </summary>
    public interface ISkiaSceneRenderer
    {
        void Render(SKCanvas canvas, SKImageInfo info,
                    Map map,
                    IReadOnlyList<RobotWorldStateDto> robots,
                    CoordinateTransformer transformer);
    }
}