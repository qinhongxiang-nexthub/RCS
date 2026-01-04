using RCS.Core.Robot;
using RCS.Universal;
using System;
using System.Collections.Generic;

namespace RCS.Core.PathPlaning
{
    /// <summary>
    /// 蛇形路径规划器。
    /// 职责：
    /// 1. 根据地图网格尺寸与起止网格坐标，生成一条“蛇形（S 型）”的网格路径。
    /// 2. 将网格路径转换为世界坐标（每个格子的中心点）。
    /// 3. 根据“当前机器人姿态 + 世界坐标路径”，生成一系列旋转/直线命令并入队到 Robot 的命令队列中。
    ///
    /// 注意：
    /// - 这个类本身不维护世界坐标，只做“路径规划 + 指令拼接”。
    /// - 世界坐标的真实更新由 Rcs.ApplyRobotReportToWorldState 完成。
    /// </summary>
    public class SerpentinePathPlanner
    {
        /// <summary>地图对象，用来获取行列数（Rows / Cols）。</summary>
        private readonly Map.Map _map;

        public SerpentinePathPlanner(Map.Map map)
        {
            _map = map;
        }

        #region 1. 生成蛇形网格路径（Grid 层面）

        /// <summary>
        /// 从起始网格 [startRow, startCol] 到结束网格 [endRow, endCol]
        /// 生成一条“蛇形（S 型）”网格路径。
        ///
        /// 示例（从左上到右下）：
        /// row0: 0 -> 1 -> 2 -> ... -> lastCol
        /// row1: lastCol -> ... -> 2 -> 1 -> 0
        /// row2: 0 -> 1 -> ...
        /// 如此往复。
        ///
        /// 返回值是一个按顺序排列的 GridPosition 列表。
        /// </summary>
        // 逐行段 waypoint 生成（高效）

        private List<WorldPosition> GenerateSerpentineWaypointsByRowSegments(
            int startRow, int startCol,
            int endRow, int endCol,
            double cellSizeMeters,
            bool firstRowLeftToRight)
        {
            var result = new List<WorldPosition>();

            int rows = _map.Rows;
            int cols = _map.Cols;

            int rowStep = startRow <= endRow ? 1 : -1;
            int row = startRow;
            bool leftToRight = firstRowLeftToRight;

            while (true)
            {
                bool isEndRow = row == endRow;

                // 每行要扫到的“行尾列”
                // - 非终止行：扫到边界 0 / cols-1
                // - 终止行：扫到 endCol
                int rowEndCol = isEndRow
                    ? endCol
                    : (leftToRight ? cols - 1 : 0);

                // 起始行：如果当前位置不在该行尾，才加“扫到行尾”
                // （如果已经贴在行尾附近，避免生成无意义短命令）
                if (!(row == startRow && startCol == rowEndCol))
                {
                    result.Add(GridCenterToWorld(row, rowEndCol, cellSizeMeters));
                }

                if (isEndRow)
                    break;

                // 下移 1 行：列保持在 rowEndCol（你要求：碰左右边界，下移 1 格继续扫）
                int nextRow = row + rowStep;
                nextRow = Math.Max(0, Math.Min(rows - 1, nextRow));

                result.Add(GridCenterToWorld(nextRow, rowEndCol, cellSizeMeters));

                // 进入下一行，方向翻转形成蛇形
                row = nextRow;
                leftToRight = !leftToRight;
            }

            return result;
        }

        #endregion

        #region 2. 网格路径 → 世界坐标路径

        /// <summary>
        /// 将网格路径转换为世界坐标路径。
        /// 约定：每个网格中心的世界坐标为：
        ///   X = (Col + 0.5) * cellSizeMeters
        ///   Y = (Row + 0.5) * cellSizeMeters 
        /// </summary>

        private static WorldPosition GridCenterToWorld(int row, int col, double cellSizeMeters)
        {
            double x = (col + 0.5) * cellSizeMeters;
            double y = (row + 0.5) * cellSizeMeters;
            return new WorldPosition(x, y, 0.0);
        }

        #endregion

        #region 3. 世界坐标路径 → 机器人命令队列

        /// <summary>
        /// 将世界坐标路径（waypoints）转换为具体的机器人底层命令：
        /// 对每一个 waypoint：
        ///   1）计算从当前 (xNow, yNow, thetaNow) 指向该点的目标朝向 targetHeading
        ///   2）下发一条 Rotate 命令，使机器人朝向 targetHeading（若角度差足够大）
        ///   3）下发一条 MoveStraight 命令，让机器人直线走到该 waypoint
        ///
        /// 该方法只负责命令的“几何”部分，不直接操作世界坐标更新。
        /// 最终通过 out totalCommands 返回本次一共入队了多少条命令（旋转 + 直线）。
        /// </summary>
        // 命令生成（Rotate + MoveStraight）

        private void EnqueuePathAsCommands(
            Robot.Robot robot,
            WorldPosition startPose,
            List<WorldPosition> waypoints,
            double moveSpeed,
            double rotateSpeed,
            out int totalCommands)
        {
            double xNow = startPose.X;
            double yNow = startPose.Y;
            double thetaNow = NormalizeAngle(startPose.Theta);

            int count = 0;

            for (int i = 0; i < waypoints.Count; i++)
            {
                var wp = waypoints[i];

                double tx = wp.X;
                double ty = wp.Y;

                double dx = tx - xNow;
                double dy = ty - yNow;

                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < 1e-5)
                {
                    xNow = tx;
                    yNow = ty;
                    continue;
                }

                // 注意：世界坐标 Y 向下为正，为了与数学角一致，dy 取反
                double targetHeading = Math.Atan2(-dy, dx);
                double deltaTheta = ShortestAngleDiff(thetaNow, targetHeading);

                if (Math.Abs(deltaTheta) > 1e-3)
                {
                    robot.EnqueueCommand(new RobotCommand
                    {
                        Type = RobotCommandType.Rotate,
                        TargetAngle = deltaTheta,
                        Speed = rotateSpeed
                    });
                    count++;

                    thetaNow = NormalizeAngle(thetaNow + deltaTheta);
                }

                robot.EnqueueCommand(new RobotCommand
                {
                    Type = RobotCommandType.MoveStraight,
                    TargetDistance = dist,
                    Speed = moveSpeed,
                    UseAcceleration = true
                });
                count++;

                xNow = tx;
                yNow = ty;
                thetaNow = targetHeading;
            }

            totalCommands = count;
        }

        #endregion

        #region 4. 对外入口：从当前姿态规划并生成蛇形命令

        /// <summary>
        /// 对外的主入口，供 Rcs 调用：
        /// 给定：
        ///   - robot：要执行蛇形任务的机器人
        ///   - currentPose：机器人当前的世界位置和朝向
        ///   - [startRow, startCol]：当前所在（或起始）网格
        ///   - [endRow, endCol]：蛇形路径的结束网格（通常是右下角）
        ///   - cellSizeMeters：网格边长（米）
        ///   - moveSpeed / rotateSpeed：直线/旋转的目标速度
        ///
        /// 过程：
        ///   1）生成蛇形网格路径
        ///   2）将网格路径转换为世界坐标路径
        ///   3）根据 currentPose 和世界坐标路径，生成 Rotate + MoveStraight 命令并入队
        ///
        /// 输出：
        ///   - totalCommands：本次蛇形任务一共入队了多少条命令（给任务进度用）
        /// </summary>
        public void PlanSerpentineAndEnqueue(
        Robot.Robot robot,
        WorldPosition currentPose,
        int startRow, int startCol,
        int endRow, int endCol,
        double cellSizeMeters,
        double moveSpeed,
        double rotateSpeed,
        out int totalCommands)
        {
            // 第一行方向：由当前朝向决定（面向“右半平面”则先向右扫，否则先向左扫）
            bool leftToRight = IsFacingRightHalfPlane(currentPose.Theta);

            // 生成更少、更长的 waypoints：行尾 + 下移点（下移 1 格）
            var worldPath = GenerateSerpentineWaypointsByRowSegments(
                startRow, startCol,
                endRow, endCol,
                cellSizeMeters,
                leftToRight);

            EnqueuePathAsCommands(robot, currentPose, worldPath, moveSpeed, rotateSpeed, out totalCommands);
        }


        #endregion

        #region 5. 角度工具函数
        /// <summary>
        /// 判定是否面向“右半平面”（即 x 方向分量为正）。
        /// 这样第一行优先向右扫，可减少初始不必要的转向。
        ///
        /// theta=0：向右 -> true
        /// theta=±pi：向左 -> false
        /// </summary>
        private static bool IsFacingRightHalfPlane(double theta)
        {
            // 用 cos(theta) 判断 x 分量即可，避免受你的 Y 方向约定影响
            theta = NormalizeAngle(theta);
            return Math.Cos(theta) >= 0.0;
        }

        /// <summary>
        /// 将任意角度归一化到 [-π, π] 区间，防止角度累积过大。
        /// </summary>
        private static double NormalizeAngle(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle < -Math.PI) angle += 2 * Math.PI;
            return angle;
        }

        /// <summary>
        /// 计算 from 到 to 的最短角度差（结果范围 [-π, π]）。
        /// 例如：
        ///   from=170°, to=-170°，最短差不是 -340°，而是 +20°。
        /// </summary>
        private static double ShortestAngleDiff(double from, double to)
        {
            double diff = NormalizeAngle(to - from);
            return diff;
        }

        #endregion
    }
}