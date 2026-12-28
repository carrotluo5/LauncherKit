using System;

namespace LauncherKit.Core.Updates
{
    public sealed record AppUpdateMirrorOption(string Id, string Name, string Description);

    public sealed record AppUpdateMirrorEndpoint(
        string Id,
        string Name,
        string Description,
        string Prefix,
        bool SupportsApi,
        bool SupportsAssets)
    {
        public bool IsMirror => !string.IsNullOrEmpty(Prefix);
        public string Host { get; } = string.IsNullOrEmpty(Prefix) ? null : new Uri(Prefix).Host;
        public Uri BuildUri(Uri original) => IsMirror ? new Uri(Prefix + original.AbsoluteUri) : original;
    }
}
