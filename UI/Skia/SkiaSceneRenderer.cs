using RCS.Core.Rcs.Messages;
using RCS.Universal;
using SkiaSharp;
using System;
using System.Collections.Generic;

namespace RCS.UI.Skia
{
    public class SkiaSceneRenderer : ISkiaSceneRenderer
    {
        /// <summary>选中的目标格子（由外部设置）。</summary>
        public GridPosition? TargetCell { get; set; }

        /// <summary>要显示的路径（格子序列）。</summary>
        public IReadOnlyList<GridPosition> PathCells { get; set; }
        public IReadOnlyDictionary<Guid, IReadOnlyList<GridPosition>> PathsByRobot { get; set; }

        public void Render(SKCanvas canvas, SKImageInfo info,
                           RCS.Core.Map.IMap map,
                           IReadOnlyList<RobotWorldStateDto> robots,
                           CoordinateTransformer transformer)
        {
            canvas.Clear(new SKColor(240, 240, 240));

            DrawGrid(canvas, map, transformer);
            DrawPaths(canvas, transformer);
            DrawRobots(canvas, robots, transformer);
        }

        private void DrawPaths(SKCanvas canvas, CoordinateTransformer transformer)
        {
            if (PathsByRobot != null && PathsByRobot.Count > 0)
            {
                foreach (var kv in PathsByRobot)
                    DrawSinglePath(canvas, transformer, kv.Value, GetPathColor(kv.Key));
                return;
            }

            DrawSinglePath(canvas, transformer, PathCells, new SKColor(135, 206, 250, 180));
        }

        private void DrawSinglePath(SKCanvas canvas, CoordinateTransformer transformer, IReadOnlyList<GridPosition> pathCells, SKColor color)
        {
            if (pathCells == null || pathCells.Count < 2)
                return;

            using var paint = new SKPaint
            {
                Color = color,
                StrokeWidth = 3,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke
            };

            using var path = new SKPath();

            // 折线点取“格子中心”的世界坐标
            var firstWorld = transformer.GridToWorld(pathCells[0]);
            var firstScreen = transformer.WorldToScreen(firstWorld);
            path.MoveTo(firstScreen.X, firstScreen.Y);

            for (int i = 1; i < pathCells.Count; i++)
            {
                var world = transformer.GridToWorld(pathCells[i]);
                var screen = transformer.WorldToScreen(world);
                path.LineTo(screen.X, screen.Y);
            }

            canvas.DrawPath(path, paint);
        }

        private static SKColor GetPathColor(Guid id)
        {
            int hash = id.GetHashCode();
            byte r = (byte)(80 + (hash & 0x7F));
            byte g = (byte)(80 + ((hash >> 8) & 0x7F));
            byte b = (byte)(80 + ((hash >> 16) & 0x7F));
            return new SKColor(r, g, b, 180);
        }

        private void DrawGrid(SKCanvas canvas, RCS.Core.Map.IMap map, CoordinateTransformer transformer)
        {
            double cellSize = transformer.CellSizeMeters;

            // 先画障碍填充
            using (var obstaclePaint = new SKPaint
            {
                Color = new SKColor(120, 120, 120, 180),
                Style = SKPaintStyle.Fill,
                IsAntialias = false
            })
            {
                for (int r = 0; r < map.Rows; r++)
                {
                    for (int c = 0; c < map.Cols; c++)
                    {
                        if (!map.GetCell(new GridPosition(r, c)).IsObstacle)
                            continue;

                        double x1 = c * cellSize;
                        double y1 = r * cellSize;
                        double x2 = (c + 1) * cellSize;
                        double y2 = (r + 1) * cellSize;

                        var topLeft = transformer.WorldToScreen(new WorldPosition(x1, y1, 0));
                        var bottomRight = transformer.WorldToScreen(new WorldPosition(x2, y2, 0));

                        var rect = new SKRect(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
                        canvas.DrawRect(rect, obstaclePaint);
                    }
                }
            }

            using var gridPaint = new SKPaint
            {
                Color = new SKColor(200, 200, 200),
                StrokeWidth = 1,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke
            };

            // 目标格子淡蓝色填充
            if (TargetCell is GridPosition target)
            {
                double x1 = target.Col * cellSize;
                double y1 = target.Row * cellSize;
                double x2 = (target.Col + 1) * cellSize;
                double y2 = (target.Row + 1) * cellSize;

                var topLeft = transformer.WorldToScreen(new WorldPosition(x1, y1, 0));
                var bottomRight = transformer.WorldToScreen(new WorldPosition(x2, y2, 0));

                var rect = new SKRect(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);

                using var fillPaint = new SKPaint
                {
                    Color = new SKColor(135, 206, 250, 120),
                    Style = SKPaintStyle.Fill,
                    IsAntialias = true
                };

                canvas.DrawRect(rect, fillPaint);
            }

            // 横线
            for (int r = 0; r <= map.Rows; r++)
            {
                var p1World = new WorldPosition(0, r * cellSize, 0);
                var p2World = new WorldPosition(map.Cols * cellSize, r * cellSize, 0);

                var p1 = transformer.WorldToScreen(p1World);
                var p2 = transformer.WorldToScreen(p2World);

                canvas.DrawLine(p1.X, p1.Y, p2.X, p2.Y, gridPaint);
            }

            // 竖线
            for (int c = 0; c <= map.Cols; c++)
            {
                var p1World = new WorldPosition(c * cellSize, 0, 0);
                var p2World = new WorldPosition(c * cellSize, map.Rows * cellSize, 0);

                var p1 = transformer.WorldToScreen(p1World);
                var p2 = transformer.WorldToScreen(p2World);

                canvas.DrawLine(p1.X, p1.Y, p2.X, p2.Y, gridPaint);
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
                Color = new SKColor(218, 165, 32),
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

                var rect = new SKRect(
                    center.X - robotRadius,
                    center.Y - robotRadius,
                    center.X + robotRadius,
                    center.Y + robotRadius);

                canvas.DrawOval(rect, bodyFill);
                canvas.DrawOval(rect, bodyStroke);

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