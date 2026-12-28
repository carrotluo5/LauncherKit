using System;

namespace LauncherKit.Core.Updates
{
    public sealed record AppUpdateInfo(
        string CurrentVersion,
        string LatestVersion,
        bool Available,
        string ReleaseUrl,
        DateTimeOffset? PublishedAtUtc,
        long DownloadBytes,
        string SourceName = null,
        bool UsedMirror = false,
        string MirrorId = null);
}
