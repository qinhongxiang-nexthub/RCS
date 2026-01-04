namespace RCS.Core.Rcs
{
    /// <summary>
    /// 手动控制命令类型
    /// </summary>
    public enum ManualCommand
    {
        Forward,
        TurnLeft,
        TurnRight
    }

    /// <summary>
    /// 带参数的手动命令：
    /// - Forward: Value = 距离（米）
    /// - TurnLeft/TurnRight: Value = 角度（弧度，正数）
    /// </summary>
    public class ManualCommandWithParam
    {
        public ManualCommand Command { get; set; }
        public double Value { get; set; }
    }
}