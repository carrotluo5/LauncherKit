namespace LauncherKit.Core.Bridge
{
    public interface IRpcStructuredException
    {
        string ErrorCode { get; }
        object ErrorData { get; }
    }
}
