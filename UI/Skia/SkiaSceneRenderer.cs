using RCS.Core.Map;
using RCS.Core.Rcs.Messages;
using RCS.Universal;
using SkiaSharp;
using System;
using System.Collections.Generic;

namespace RCS.UI.Skia
{
    public class SkiaSceneRenderer : ISkiaSceneRenderer
    {
        public void Render(SKCanvas canvas, SKImageInfo info,
                           Map map,
                           IReadOnlyList<RobotWorldStateDto> robots,
                           CoordinateTransformer transformer)
        {
            // 清屏背景
            canvas.Clear(new SKColor(240, 240, 240));

            DrawGrid(canvas, map, transformer);
            DrawRobots(canvas, robots, transformer);
        }

        private void DrawGrid(SKCanvas canvas, Map map, CoordinateTransformer transformer)
        {
            using var paint = new SKPaint
            {
                Color = new SKColor(200, 200, 200),
                StrokeWidth = 1,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke
            };

            double cellSize = transformer.CellSizeMeters;

            // 横线
            for (int r = 0; r <= map.Rows; r++)
            {
                var p1World = new WorldPosition(0, r * cellSize, 0);
                var p2World = new WorldPosition(map.Cols * cellSize, r * cellSize, 0);

                var p1 = transformer.WorldToScreen(p1World);
                var p2 = transformer.WorldToScreen(p2World);

                canvas.DrawLine(p1.X, p1.Y, p2.X, p2.Y, paint);
            }

            // 竖线
            for (int c = 0; c <= map.Cols; c++)
            {
                var p1World = new WorldPosition(c * cellSize, 0, 0);
                var p2World = new WorldPosition(c * cellSize, map.Rows * cellSize, 0);

                var p1 = transformer.WorldToScreen(p1World);
                var p2 = transformer.WorldToScreen(p2World);

                canvas.DrawLine(p1.X, p1.Y, p2.X, p2.Y, paint);
            }
        }

        private void DrawRobots(SKCanvas canvas,
                                IReadOnlyList<RobotWorldStateDto> robots,
                                CoordinateTransformer transformer)
        {
            if (robots == null) return;

            float cellSizePx = (float)(transformer.CellSizeMeters * transformer.Scale);
            float robotDiameter = cellSizePx * 0.8f;
            float robotRadius = robotDiameter / 2f;

            using var bodyFill = new SKPaint
            {
                Color = SKColors.Yellow,
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };
            using var bodyStroke = new SKPaint
            {
                Color = new SKColor(218, 165, 32), // Goldenrod
                StrokeWidth = 2f,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke
            };
            using var dirPaint = new SKPaint
            {
                Color = SKColors.Black,
                StrokeWidth = 2f,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke
            };

            foreach (var r in robots)
            {
                var pose = r.Pose;
                var center = transformer.WorldToScreen(pose);

                // 机器人圆
                var rect = new SKRect(
                    center.X - robotRadius,
                    center.Y - robotRadius,
                    center.X + robotRadius,
                    center.Y + robotRadius);

                canvas.DrawOval(rect, bodyFill);
                canvas.DrawOval(rect, bodyStroke);

                // 方向标
                float dirLen = robotRadius * 0.9f;
                float dx = (float)(Math.Cos(pose.Theta) * dirLen);
                float dy = (float)(Math.Sin(pose.Theta) * dirLen * -1);

                canvas.DrawLine(center.X, center.Y,
                                center.X + dx, center.Y + dy,
                                dirPaint);
            }
        }


    }
}