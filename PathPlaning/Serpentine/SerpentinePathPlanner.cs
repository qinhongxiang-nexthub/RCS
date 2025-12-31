using RCS.Core.Robot;
using RCS.Universal;
using System;
using System.Collections.Generic;

namespace RCS.Core.Rcs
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
        private List<GridPosition> GenerateSerpentineGridPath(
            int startRow, int startCol,
            int endRow, int endCol)
        {
            var path = new List<GridPosition>();

            int cols = _map.Cols;                  // 地图总列数，用于扫描整行
            int rowStep = startRow <= endRow ? 1 : -1; // 行的前进方向：从上到下（+1）或从下到上（-1）
            int row = startRow;                    // 当前处理的行

            // 标记当前行是“从左往右扫”还是“从右往左扫”
            bool leftToRight = startCol <= endCol;

            while (true)
            {
                if (leftToRight)
                {
                    // 当前行从左往右：
                    // - 如果是起始行，则从 startCol 开始
                    // - 如果是终止行，则只到 endCol 为止
                    // - 其它中间行，从 0 扫到 cols-1
                    int cStart = (row == startRow) ? startCol : 0;
                    int cEnd = (row == endRow) ? endCol : (cols - 1);

                    for (int c = cStart; c <= cEnd; c++)
                        path.Add(new GridPosition(row, c));
                }
                else
                {
                    // 当前行从右往左：
                    int cStart = (row == startRow) ? startCol : (cols - 1);
                    int cEnd = (row == endRow) ? endCol : 0;

                    for (int c = cStart; c >= cEnd; c--)
                        path.Add(new GridPosition(row, c));
                }

                // 如果已经到达终止行，则结束循环
                if (row == endRow) break;

                // 前进到下一行，并翻转扫描方向（实现“折返蛇形”）
                row += rowStep;
                leftToRight = !leftToRight;
            }

            return path;
        }

        #endregion

        #region 2. 网格路径 → 世界坐标路径

        /// <summary>
        /// 将网格路径转换为世界坐标路径。
        /// 约定：每个网格中心的世界坐标为：
        ///   X = (Col + 0.5) * cellSizeMeters
        ///   Y = (Row + 0.5) * cellSizeMeters
        ///
        /// 这里的 theta 先不考虑方向，统一设为 0，由后续指令生成阶段决定具体朝向。
        /// </summary>
        private List<WorldPosition> GridPathToWorldPath(List<GridPosition> gridPath, double cellSizeMeters)
        {
            var result = new List<WorldPosition>(gridPath.Count);

            foreach (var g in gridPath)
            {
                double x = (g.Col + 0.5) * cellSizeMeters;
                double y = (g.Row + 0.5) * cellSizeMeters;
                result.Add(new WorldPosition(x, y, 0.0)); // theta 先设 0
            }

            return result;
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
        private void EnqueuePathAsCommands(
            Robot.Robot robot,
            WorldPosition startPose,
            List<WorldPosition> waypoints,
            double moveSpeed,
            double rotateSpeed,
            out int totalCommands)
        {
            // 从当前 Pose 出发（这是 Rcs 传进来的实际世界姿态）
            var pose = startPose;
            double xNow = pose.X;
            double yNow = pose.Y;
            double thetaNow = NormalizeAngle(pose.Theta); // 归一化角度到 [-PI, PI]

            int count = 0; // 统计本次生成的命令数量

            foreach (var wp in waypoints)
            {
                double tx = wp.X;
                double ty = wp.Y;

                // 从当前点指向目标点的向量
                double dx = tx - xNow;
                double dy = ty - yNow;

                // 到目标点的直线距离
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < 1e-5)
                {
                    // 如果距离非常小，认为已经在该点附近，直接跳过
                    xNow = tx;
                    yNow = ty;
                    continue;
                }

                // 目标朝向（数学坐标系：右为 0，逆时针为正）
                // 注意：这里使用 Atan2(-dy, dx)，是因为世界坐标中 Y 轴是“向下为正”，
                // 为了与数学坐标（向上为正）对齐，需要做个符号翻转。
                double targetHeading = Math.Atan2(-dy, dx);

                // 从当前朝向到目标朝向的最短角度差（[-PI, PI]）
                double deltaTheta = ShortestAngleDiff(thetaNow, targetHeading);

                // 1. 转向到目标朝向（如果角度差足够大）
                if (Math.Abs(deltaTheta) > 1e-3) // 阈值避免无意义的小抖动
                {
                    robot.EnqueueCommand(new RobotCommand
                    {
                        Type = RobotCommandType.Rotate,
                        TargetAngle = deltaTheta,  // 旋转 deltaTheta 弧度（正逆时针、负顺时针）
                        Speed = rotateSpeed
                    });
                    count++;   // 记录一条旋转命令

                    // 更新当前朝向
                    thetaNow = NormalizeAngle(thetaNow + deltaTheta);
                }

                // 2. 沿当前朝向直线前进 dist 距离，直到到达 waypoint
                robot.EnqueueCommand(new RobotCommand
                {
                    Type = RobotCommandType.MoveStraight,
                    TargetDistance = dist,
                    Speed = moveSpeed,
                    UseAcceleration = true   // 是否用加速度：可根据业务需要调整
                });
                count++;       // 记录一条直线命令

                // 更新“当前位置”和“当前朝向”，为下一次迭代做准备
                xNow = tx;
                yNow = ty;
                thetaNow = targetHeading;
            }

            // 将本次生成的命令总数通过 out 返回给调用者（Rcs 用来设置 TotalCommands）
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
            // 1. 根据网格范围生成蛇形网格路径（GridPosition 列表）
            var gridPath = GenerateSerpentineGridPath(startRow, startCol, endRow, endCol);

            // 2. 将网格路径转换为世界坐标路径（Waypoints）
            var worldPath = GridPathToWorldPath(gridPath, cellSizeMeters);

            // 3. 从 currentPose 出发，逐段生成转向 + 直线命令，并统计总命令数
            EnqueuePathAsCommands(robot, currentPose, worldPath, moveSpeed, rotateSpeed, out totalCommands);
        }

        #endregion

        #region 5. 角度工具函数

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