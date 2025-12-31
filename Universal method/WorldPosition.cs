namespace RCS.Universal
{
    /// <summary>
    /// 表示在“世界坐标系”中的一个位置。
    /// 包含二维平面上的坐标 (X, Y) 以及朝向角度 Theta。
    /// </summary>
    public struct WorldPosition
    {
        /// <summary>
        /// 世界坐标系中的 X 坐标。
        /// </summary>
        public double X { get; }

        /// <summary>
        /// 世界坐标系中的 Y 坐标。
        /// </summary>
        public double Y { get; }

        /// <summary>
        /// 世界坐标系中的朝向角度。
        /// 通常需要在文档中约定是弧度(radians)还是角度(degrees)。
        /// </summary>
        public double Theta { get; }

        /// <summary>
        /// 构造函数：根据给定的 X、Y 和 Theta 创建一个 WorldPosition 实例。
        /// 调用时会依次把三个参数赋值给对应的属性。
        /// </summary>
        /// <param name="x">X 坐标</param>
        /// <param name="y">Y 坐标</param>
        /// <param name="theta">朝向角度</param>
        public WorldPosition(double x, double y, double theta)
        {
            // 将传入的参数保存到当前结构体的只读属性中
            X = x;
            Y = y;
            Theta = theta;
        }

        /// <summary>
        /// 基于当前 WorldPosition 创建一个“修改了部分字段的新位置”。
        /// 这个方法不会修改当前实例（结构体是值类型，本身也没有 set），
        /// 而是返回一个新的 WorldPosition。
        ///
        /// 使用方式示例：
        ///     var p1 = new WorldPosition(1, 2, 0.5);
        ///     var p2 = p1.With(y: 10); // 基于 p1，只改变 Y，其它保持不变
        ///
        /// 代码流程：
        /// 1. 如果调用时给了 x 参数，则使用新的 x；否则用当前实例的 X。
        /// 2. 如果调用时给了 y 参数，则使用新的 y；否则用当前实例的 Y。
        /// 3. 如果调用时给了 theta 参数，则使用新的 theta；否则用当前实例的 Theta。
        /// 4. 用这三个最终确定的值构造一个新的 WorldPosition 并返回。
        /// </summary>
        /// <param name="x">可选的新 X 坐标；如果为 null，则使用当前实例的 X</param>
        /// <param name="y">可选的新 Y 坐标；如果为 null，则使用当前实例的 Y</param>
        /// <param name="theta">可选的新朝向角度；如果为 null，则使用当前实例的 Theta</param>
        /// <returns>一个新的 WorldPosition 实例，包含更新后的坐标/角度</returns>
        public WorldPosition With(double? x = null, double? y = null, double? theta = null)
            // 使用空合并运算符 ?? ：如果左边为 null，则用右边的值
            // x ?? X 表示：x 有值就用 x，没有就用当前对象的 X
            => new WorldPosition(x ?? X, y ?? Y, theta ?? Theta);
    }
}