namespace LauncherKit.Core.Bilibili
{
    public sealed class BilibiliAccountRow
    {
        public string UidHash { get; init; } = "";
        public string Nickname { get; init; } = "";
        public long LoginTimestampSeconds { get; init; }
        public bool HasAccessKey { get; init; }
        public string GameId { get; init; } = "";
    }
}
