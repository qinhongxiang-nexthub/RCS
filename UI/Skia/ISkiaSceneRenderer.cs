using RCS.Core.Rcs.Messages;
using RCS.Universal;
using SkiaSharp;
using System.Collections.Generic;

namespace RCS.UI.Skia
{
    public interface ISkiaSceneRenderer
    {
        void Render(SKCanvas canvas, SKImageInfo info,
                    RCS.Core.Map.IMap map,
                    IReadOnlyList<RobotWorldStateDto> robots,
                    CoordinateTransformer transformer);
    }
}