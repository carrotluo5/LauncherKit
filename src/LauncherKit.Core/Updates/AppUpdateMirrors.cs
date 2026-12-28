using System;
using System.Collections.Generic;
using System.Linq;

namespace LauncherKit.Core.Updates
{
    public static class AppUpdateMirrors
    {
        public const string AutoMirrorId = "auto";
        public const string DirectMirrorId = "direct";

        public static readonly AppUpdateMirrorEndpoint DirectEndpoint = new(
            DirectMirrorId,
            "GitHub 直连",
            "跳过加速镜像，直接连接 GitHub 官方源",
            Prefix: null,
            SupportsApi: true,
            SupportsAssets: true);

        public static readonly IReadOnlyList<AppUpdateMirrorEndpoint> DefaultMirrors =
        [
            new("edgeone", "gh-proxy (EdgeOne)", "默认首选，支持更新检查与下载加速", "https://edgeone.gh-proxy.org/", SupportsApi: true, SupportsAssets: true),
            new("wget-la", "wget.la", "独立节点，支持更新检查与下载加速", "https://wget.la/", SupportsApi: true, SupportsAssets: true),
            new("hk", "gh-proxy (香港)", "香港节点，支持更新检查与下载加速", "https://hk.gh-proxy.org/", SupportsApi: true, SupportsAssets: true),
            new("gh-proxy", "gh-proxy (主站)", "主站节点，支持更新检查与下载加速", "https://gh-proxy.org/", SupportsApi: true, SupportsAssets: true),
            new("ghproxy-net", "ghproxy.net", "备用下载镜像（检查更新仍走支持 API 的源或直连）", "https://ghproxy.net/", SupportsApi: false, SupportsAssets: true),
            new("ghproxy-vip", "ghproxy.vip", "备用下载镜像（检查更新仍走支持 API 的源或直连）", "https://ghproxy.vip/", SupportsApi: false, SupportsAssets: true),
        ];

        public static string LegacyPreferMirrorToMode(bool preferMirror) =>
            preferMirror ? AutoMirrorId : DirectMirrorId;

        public static string NormalizeMirrorMode(
            string value,
            IReadOnlyList<AppUpdateMirrorEndpoint> mirrors = null)
        {
            var list = mirrors ?? DefaultMirrors;
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed) ||
                string.Equals(trimmed, AutoMirrorId, StringComparison.OrdinalIgnoreCase))
                return AutoMirrorId;
            if (string.Equals(trimmed, DirectMirrorId, StringComparison.OrdinalIgnoreCase))
                return DirectMirrorId;

            var match = list.FirstOrDefault(m => string.Equals(m.Id, trimmed, StringComparison.OrdinalIgnoreCase));
            return match != null ? match.Id : AutoMirrorId;
        }

        public static List<AppUpdateMirrorOption> GetMirrorOptions(
            IReadOnlyList<AppUpdateMirrorEndpoint> mirrors = null)
        {
            var list = mirrors ?? DefaultMirrors;
            var options = new List<AppUpdateMirrorOption>(list.Count + 2)
            {
                new(
                    AutoMirrorId,
                    "自动优选（推荐）",
                    "默认优先使用内置加速镜像，失败时自动切换并以 GitHub 直连兜底")
            };

            foreach (var mirror in list)
            {
                options.Add(new AppUpdateMirrorOption(mirror.Id, mirror.Name, mirror.Description));
            }

            options.Add(new AppUpdateMirrorOption(
                DirectMirrorId,
                "仅 GitHub 直连",
                DirectEndpoint.Description));

            return options;
        }

        public static IReadOnlyList<AppUpdateMirrorEndpoint> ResolveEndpoints(
            string mode,
            bool forApi,
            IReadOnlyList<AppUpdateMirrorEndpoint> mirrors = null,
            string preferredMirrorId = null)
        {
            var list = mirrors ?? DefaultMirrors;
            var normalized = NormalizeMirrorMode(mode, list);
            if (normalized == DirectMirrorId)
                return [DirectEndpoint];

            var capable = list.Where(m => forApi ? m.SupportsApi : m.SupportsAssets).ToList();
            var ordered = new List<AppUpdateMirrorEndpoint>(capable.Count + 1);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void Add(AppUpdateMirrorEndpoint endpoint)
            {
                if (endpoint != null && seen.Add(endpoint.Id))
                    ordered.Add(endpoint);
            }

            if (normalized != AutoMirrorId)
                Add(capable.FirstOrDefault(m => string.Equals(m.Id, normalized, StringComparison.OrdinalIgnoreCase)));

            if (!string.IsNullOrWhiteSpace(preferredMirrorId))
                Add(capable.FirstOrDefault(m => string.Equals(m.Id, preferredMirrorId, StringComparison.OrdinalIgnoreCase)));

            foreach (var mirror in capable)
                Add(mirror);

            ordered.Add(DirectEndpoint);
            return ordered;
        }

        public static IReadOnlyList<(Uri Uri, AppUpdateMirrorEndpoint Endpoint)> BuildCandidateEndpoints(
            Uri githubUri,
            bool preferMirror,
            IReadOnlyList<AppUpdateMirrorEndpoint> mirrors = null,
            string preferredMirrorId = null,
            bool forApi = false)
        {
            if (githubUri == null) throw new ArgumentNullException(nameof(githubUri));

            var list = mirrors ?? DefaultMirrors;
            var capable = list.Where(m => forApi ? m.SupportsApi : m.SupportsAssets).ToList();
            var ordered = new List<AppUpdateMirrorEndpoint>(capable.Count + 1);

            if (preferMirror)
            {
                ordered.AddRange(capable);
                ordered.Add(DirectEndpoint);
            }
            else
            {
                ordered.Add(DirectEndpoint);
                ordered.AddRange(capable);
            }

            if (!string.IsNullOrWhiteSpace(preferredMirrorId))
            {
                var idx = ordered.FindIndex(e =>
                    string.Equals(e.Id, preferredMirrorId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(e.Name, preferredMirrorId, StringComparison.Ordinal));
                if (idx > 0)
                {
                    var match = ordered[idx];
                    ordered.RemoveAt(idx);
                    ordered.Insert(0, match);
                }
            }

            return ordered.Select(e => (e.BuildUri(githubUri), e)).ToList();
        }
    }
}
