using Microsoft.VisualStudio.TestTools.UnitTesting;
using RCS.Universal;
using System;

namespace RCS.Tests
{
    [TestClass]
    public class MovementLimiterTests
    {
        private const double Tolerance = 1e-6;

        // ============================================================
        // 不越界场景
        // ============================================================

        [TestMethod]
        public void ClipDistance_NoBoundaryViolation_ReturnsFullDistance()
        {
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 5.0, y: 5.0,
                thetaNew: 0,            // 朝右
                deltaDistance: 1.0,
                mapWidth: 20.0, mapHeight: 20.0,
                radius: 0.5,
                out double fx, out double fy);

            Assert.AreEqual(1.0, result, Tolerance);
            Assert.AreEqual(6.0, fx, Tolerance);
            Assert.AreEqual(5.0, fy, Tolerance);
        }

        [TestMethod]
        public void ClipDistance_MovingUp_NoBoundary()
        {
            // theta = π/2 对应 vy = -sin(π/2)*(-1) = -1（坐标系 Y 向下为正，sin 取反）
            // 实际 vy = sin(π/2) * (-1) = -1，即向上移动
            double theta = Math.PI / 2;
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 5.0, y: 5.0,
                thetaNew: theta,
                deltaDistance: 1.0,
                mapWidth: 20.0, mapHeight: 20.0,
                radius: 0.5,
                out double fx, out double fy);

            Assert.AreEqual(1.0, result, Tolerance);
            // vy = sin(π/2)*(-1) = -1, 所以 fy = 5 + 1*(-1) = 4
            Assert.AreEqual(4.0, fy, Tolerance);
        }

        // ============================================================
        // 越界裁剪场景
        // ============================================================

        [TestMethod]
        public void ClipDistance_HitsRightBoundary_ClipsToEdge()
        {
            // 位于 x=9.0，朝右走 2.0，地图宽 10，半径 0.5
            // 右界 = 10 - 0.5 = 9.5，最多走 0.5
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 9.0, y: 5.0,
                thetaNew: 0,
                deltaDistance: 2.0,
                mapWidth: 10.0, mapHeight: 10.0,
                radius: 0.5,
                out double fx, out double fy);

            Assert.AreEqual(0.5, result, Tolerance);
            Assert.AreEqual(9.5, fx, Tolerance);
            Assert.AreEqual(5.0, fy, Tolerance);
        }

        [TestMethod]
        public void ClipDistance_HitsLeftBoundary_ClipsToEdge()
        {
            // 位于 x=1.0，朝左（theta=π）走 2.0，左界 = 0.5
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 1.0, y: 5.0,
                thetaNew: Math.PI,
                deltaDistance: 2.0,
                mapWidth: 10.0, mapHeight: 10.0,
                radius: 0.5,
                out double fx, out double fy);

            Assert.IsTrue(result < 2.0, "应该被裁剪");
            Assert.IsTrue(fx >= 0.5 - Tolerance, $"fx={fx} 不应低于左界 0.5");
        }

        [TestMethod]
        public void ClipDistance_HitsTopBoundary_ClipsToEdge()
        {
            // theta=π/2 → vy=-1（向上），y=1.0，上界=0.5，最多走 0.5
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 5.0, y: 1.0,
                thetaNew: Math.PI / 2,
                deltaDistance: 2.0,
                mapWidth: 10.0, mapHeight: 10.0,
                radius: 0.5,
                out double fx, out double fy);

            Assert.IsTrue(result < 2.0, "应该被裁剪");
            Assert.IsTrue(fy >= 0.5 - Tolerance, $"fy={fy} 不应低于上界 0.5");
        }

        [TestMethod]
        public void ClipDistance_HitsBottomBoundary_ClipsToEdge()
        {
            // theta=3π/2 → vy=+1（向下），y=9.0，下界=9.5，最多走 0.5
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 5.0, y: 9.0,
                thetaNew: 3 * Math.PI / 2,
                deltaDistance: 2.0,
                mapWidth: 10.0, mapHeight: 10.0,
                radius: 0.5,
                out double fx, out double fy);

            Assert.IsTrue(result < 2.0, "应该被裁剪");
            Assert.IsTrue(fy <= 9.5 + Tolerance, $"fy={fy} 不应超过下界 9.5");
        }

        // ============================================================
        // 对角越界
        // ============================================================

        [TestMethod]
        public void ClipDistance_DiagonalMovement_ClipsToCloserBoundary()
        {
            // 朝右下 45° (theta = -π/4, 即 7π/4)
            // vx=cos(-π/4)≈0.707, vy=sin(-π/4)*(-1)≈0.707（向下）
            // 位于 (9, 9), 地图 10x10, 半径 0.5 → 界 [0.5, 9.5]
            // 到右界距离: (9.5-9)/0.707 ≈ 0.707
            // 到下界距离: (9.5-9)/0.707 ≈ 0.707
            double theta = -Math.PI / 4;
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 9.0, y: 9.0,
                thetaNew: theta,
                deltaDistance: 5.0,
                mapWidth: 10.0, mapHeight: 10.0,
                radius: 0.5,
                out double fx, out double fy);

            Assert.IsTrue(result < 5.0, "应该被裁剪");
            Assert.IsTrue(fx <= 9.5 + Tolerance);
            Assert.IsTrue(fy <= 9.5 + Tolerance);
        }

        // ============================================================
        // 边界条件
        // ============================================================

        [TestMethod]
        public void ClipDistance_ZeroDistance_StaysInPlace()
        {
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 5.0, y: 5.0,
                thetaNew: 0,
                deltaDistance: 0.0,
                mapWidth: 10.0, mapHeight: 10.0,
                radius: 0.5,
                out double fx, out double fy);

            Assert.AreEqual(0.0, result, Tolerance);
            Assert.AreEqual(5.0, fx, Tolerance);
            Assert.AreEqual(5.0, fy, Tolerance);
        }

        [TestMethod]
        public void ClipDistance_AlreadyAtBoundary_CannotMoveForward()
        {
            // 已经在右边界 x=9.5，朝右走
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 9.5, y: 5.0,
                thetaNew: 0,
                deltaDistance: 1.0,
                mapWidth: 10.0, mapHeight: 10.0,
                radius: 0.5,
                out double fx, out double fy);

            Assert.AreEqual(0.0, result, Tolerance);
            Assert.AreEqual(9.5, fx, Tolerance);
        }

        [TestMethod]
        public void ClipDistance_FinalPositionAlwaysInBounds()
        {
            // 对各种极端角度，确保输出始终在有效范围内
            var random = new Random(42);
            double mapW = 10.0, mapH = 10.0, radius = 0.5;
            double minB = radius, maxBx = mapW - radius, maxBy = mapH - radius;

            for (int i = 0; i < 100; i++)
            {
                double x = minB + random.NextDouble() * (maxBx - minB);
                double y = minB + random.NextDouble() * (maxBy - minB);
                double theta = random.NextDouble() * 2 * Math.PI;
                double dist = random.NextDouble() * 20.0;

                MovementLimiter.ClipDistanceWithRadius(
                    x, y, theta, dist, mapW, mapH, radius,
                    out double fx, out double fy);

                Assert.IsTrue(fx >= minB - Tolerance && fx <= maxBx + Tolerance,
                    $"fx={fx} 超出范围 [{minB}, {maxBx}]");
                Assert.IsTrue(fy >= minB - Tolerance && fy <= maxBy + Tolerance,
                    $"fy={fy} 超出范围 [{minB}, {maxBy}]");
            }
        }

        [TestMethod]
        public void ClipDistance_RadiusZero_UsesFullMapBounds()
        {
            // 半径为0时，边界就是地图边界
            double result = MovementLimiter.ClipDistanceWithRadius(
                x: 9.8, y: 5.0,
                thetaNew: 0,
                deltaDistance: 1.0,
                mapWidth: 10.0, mapHeight: 10.0,
                radius: 0.0,
                out double fx, out double fy);

            Assert.AreEqual(0.2, result, Tolerance);
            Assert.AreEqual(10.0, fx, Tolerance);
        }
    }
}
