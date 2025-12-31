using System;

namespace RCS.Universal
{
    /// <summary>
    /// 通用移动限制工具：
    /// 用于在“矩形地图 + 圆形机器人”的模型下，
    /// 限制机器人圆心的移动距离，保证整个人不会出界。
    /// </summary>
    public static class MovementLimiter
    {
        /// <summary>
        /// 在给定的矩形边界和“机器人半径”约束下，
        /// 根据当前朝向和期望位移，计算“实际允许”的最大位移，
        /// 并返回裁剪后的最终位置（finalX, finalY）。
        /// 
        /// 主要用途：
        /// - 控制机器人运动时，即使要走 deltaDistance 那么远，
        ///   也要保证机器人“整圈”不会超出地图；
        /// - 如果会越界，则自动把距离缩短到刚好贴边。
        /// </summary>
        /// <param name="x">当前圆心 X 坐标</param>
        /// <param name="y">当前圆心 Y 坐标</param>
        /// <param name="thetaNew">机器人当前（或更新后）的朝向角（弧度）</param>
        /// <param name="deltaDistance">本次希望移动的距离（正/负表示前进/后退）</param>
        /// <param name="mapWidth">地图宽度（单位：米）</param>
        /// <param name="mapHeight">地图高度（单位：米）</param>
        /// <param name="radius">机器人半径（单位：米）</param>
        /// <param name="finalX">输出：裁剪后的圆心 X 坐标</param>
        /// <param name="finalY">输出：裁剪后的圆心 Y 坐标</param>
        /// <returns>
        /// 实际允许移动的距离（可能小于 |deltaDistance|，也可能为 0），
        /// 正负号与 deltaDistance 保持一致。
        /// </returns>
        public static double ClipDistanceWithRadius(
            double x, double y,
            double thetaNew,
            double deltaDistance,
            double mapWidth,
            double mapHeight,
            double radius,
            out double finalX,
            out double finalY)
        {
            // 1. 计算在“整圈不出界”的前提下，圆心允许活动的矩形区域
            //    也就是把地图四周缩进一个“半径”的安全边界
            double minX = radius;             // 左边界：圆心不能小于 radius
            double maxX = mapWidth - radius;  // 右边界：圆心不能大于 (宽度 - radius)
            double minY = radius;             // 上边界
            double maxY = mapHeight - radius; // 下边界

            // 2. 原始想走的距离
            double dist = deltaDistance;

            // 3. 根据朝向计算单位方向向量 vx, vy
            //    vx, vy 代表“朝向方向上的单位步长”
            double vx = Math.Cos(thetaNew);
            double vy = Math.Sin(thetaNew) * -1; // 这里乘 -1 是因为：
                                                 // 你的世界坐标系约定 Y 轴向“下”为正方向，
                                                 // 而数学上通常是向“上”为正，所以反过来。

            // 4. 不做任何限制时，“想要到达的目标点”
            double targetX = x + dist * vx;
            double targetY = y + dist * vy;

            // 5. 情况一：完全不越界，直接接受这次位移
            if (targetX >= minX && targetX <= maxX &&
                targetY >= minY && targetY <= maxY)
            {
                // 目标点在“可活动矩形”内，说明整圈不会出界
                finalX = targetX;
                finalY = targetY;
                return dist; // 实际位移就是原始位移
            }

            // 6. 情况二：会越界，需要裁剪位移距离
            //    先使用 |dist| 表示“当前剩余、候选的可用距离”
            double distAbs = Math.Abs(dist);

            // 保留原来前进/后退的方向（正 or 负）
            double sign = Math.Sign(dist);

            // 7. 计算在 X 方向上的最大可走距离（直到刚好贴边）
            if (vx > 1e-9) // 朝“右”走
            {
                // 到右边界 maxX 的最大距离 = (maxX - x) / vx
                double maxDistToRight = (maxX - x) / vx;
                distAbs = Math.Min(distAbs, maxDistToRight);
            }
            else if (vx < -1e-9) // 朝“左”走
            {
                // 到左边界 minX 的最大距离 = (minX - x) / vx (vx 为负值)
                double maxDistToLeft = (minX - x) / vx;
                distAbs = Math.Min(distAbs, maxDistToLeft);
            }

            // 8. 计算在 Y 方向上的最大可走距离（直到刚好贴边）
            if (vy > 1e-9) // 朝“下”走（注意坐标约定）
            {
                double maxDistToBottom = (maxY - y) / vy;
                distAbs = Math.Min(distAbs, maxDistToBottom);
            }
            else if (vy < -1e-9) // 朝“上”走
            {
                double maxDistToTop = (minY - y) / vy;
                distAbs = Math.Min(distAbs, maxDistToTop);
            }

            // 9. 综合 X/Y 两个方向上的限制后，distAbs 变成“在当前方向上能走的最远距离”
            //    再乘上原来的方向符号（前进/后退）
            double clippedDist = sign * Math.Max(0, distAbs);

            // 10. 用裁剪后的距离计算新的圆心坐标
            finalX = x + clippedDist * vx;
            finalY = y + clippedDist * vy;

            // 11. 最后做一次保险：把 finalX/finalY 再 clamp 到允许区域内（防止浮点误差）
            finalX = Math.Max(minX, Math.Min(maxX, finalX));
            finalY = Math.Max(minY, Math.Min(maxY, finalY));

            // 12. 返回最终允许的移动距离
            return clippedDist;
        }
    }
}