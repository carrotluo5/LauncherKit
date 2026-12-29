using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LauncherKit.Core.Icons
{
    public sealed partial class WebsiteIconService
    {
        private const int MaxHtmlBytes = 128 * 1024;
        private const int MaxIconBytes = 2 * 1024 * 1024;
        private const int MaxLocalIconBytes = 5 * 1024 * 1024;
        private const int MaxCandidateAttempts = 6;

        private static readonly HttpClient SharedHttp = CreateHttpClient();

        private readonly WebsiteIconOptions _options;
        private readonly HttpClient _http;

        public WebsiteIconService(WebsiteIconOptions options, HttpClient httpClient = null)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            ValidateOptions(_options);
            _http = httpClient ?? SharedHttp;
        }

        public WebsiteIconService(string iconDirectory, string virtualHostUrlPrefix, HttpClient httpClient = null)
            : this(new WebsiteIconOptions(iconDirectory, virtualHostUrlPrefix), httpClient)
        {
        }

        public WebsiteIconOptions Options => _options;

        public Task<WebsiteIconProbeResult> ProbeWebsiteAsync(string rawUrl, CancellationToken ct = default) =>
            ProbeWebsiteAsync(rawUrl, _options, _http, ct);

        public WebsiteIconImportResult ImportLocalIcon(string sourceFilePath) =>
            ImportLocalIcon(sourceFilePath, _options);

        public string BuildIconUrl(string iconPath) =>
            BuildIconUrl(iconPath, _options);

        public bool IsPathInsideIconsDirectory(string filePath) =>
            IsPathInsideDirectory(filePath, _options.IconDirectory);

        public void CleanupUnusedIconFiles(IEnumerable<string> referencedPaths, IEnumerable<string> candidatePaths) =>
            CleanupUnusedIconFiles(_options.IconDirectory, referencedPaths, candidatePaths);

        private static HttpClient CreateHttpClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5
            };
            var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            client.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            return client;
        }

        public static Task<WebsiteIconProbeResult> ProbeWebsiteAsync(
            string rawUrl,
            string iconDirectory,
            string virtualHostUrlPrefix,
            CancellationToken ct = default) =>
            ProbeWebsiteAsync(rawUrl, new WebsiteIconOptions(iconDirectory, virtualHostUrlPrefix), SharedHttp, ct);

        public static Task<WebsiteIconProbeResult> ProbeWebsiteAsync(
            string rawUrl,
            WebsiteIconOptions options,
            CancellationToken ct = default) =>
            ProbeWebsiteAsync(rawUrl, options, SharedHttp, ct);

        public static async Task<WebsiteIconProbeResult> ProbeWebsiteAsync(
            string rawUrl,
            WebsiteIconOptions options,
            HttpClient httpClient,
            CancellationToken ct = default)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            ValidateOptions(options);
            var client = httpClient ?? SharedHttp;

            var normalized = NormalizeHttpUrl(rawUrl);
            var initialUri = new Uri(normalized);
            var defaultName = initialUri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                ? initialUri.Host[4..]
                : initialUri.Host;

            var result = new WebsiteIconProbeResult
            {
                NormalizedUrl = normalized,
                SuggestedName = defaultName,
                IconUrl = "",
                IconPath = "",
                Source = "none"
            };

            string html = "";
            Uri effectiveUri = initialUri;

            try
            {
                using var htmlCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                htmlCts.CancelAfter(TimeSpan.FromSeconds(6));

                using var req = new HttpRequestMessage(HttpMethod.Get, initialUri);
                req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,*/*;q=0.8");
                using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, htmlCts.Token).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                {
                    effectiveUri = resp.RequestMessage?.RequestUri ?? initialUri;
                    var mediaType = resp.Content.Headers.ContentType?.MediaType ?? "";
                    if (string.IsNullOrEmpty(mediaType) ||
                        mediaType.Contains("html", StringComparison.OrdinalIgnoreCase) ||
                        mediaType.Contains("xhtml", StringComparison.OrdinalIgnoreCase))
                    {
                        var bytes = await ReadBoundedBytesAsync(resp.Content, MaxHtmlBytes, htmlCts.Token).ConfigureAwait(false);
                        if (bytes.Length > 0)
                        {
                            html = Encoding.UTF8.GetString(bytes);
                            var title = ExtractTitle(html);
                            if (!string.IsNullOrWhiteSpace(title))
                                result.SuggestedName = title;
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Fall back to root favicon probes.
            }

            var candidates = ExtractIconCandidates(html, effectiveUri);
            foreach (var candidate in candidates.Take(MaxCandidateAttempts))
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    using var iconCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    iconCts.CancelAfter(TimeSpan.FromSeconds(4));

                    using var req = new HttpRequestMessage(HttpMethod.Get, candidate.Uri);
                    req.Headers.TryAddWithoutValidation("Accept", "image/avif,image/webp,image/png,image/svg+xml,image/x-icon,*/*;q=0.8");
                    using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, iconCts.Token).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                        continue;

                    if (resp.Content.Headers.ContentLength is long len && len > MaxIconBytes)
                        continue;

                    var bytes = await ReadBoundedBytesAsync(resp.Content, MaxIconBytes + 1, iconCts.Token).ConfigureAwait(false);
                    if (bytes.Length == 0 || bytes.Length > MaxIconBytes)
                        continue;

                    var ext = DetectImageExtension(bytes);
                    if (string.IsNullOrEmpty(ext))
                        continue;

                    var savedPath = SaveBytesAtomically(options.IconDirectory, BuildWebIconFileName(effectiveUri.Authority, ext), bytes);
                    result.IconPath = savedPath;
                    result.IconUrl = BuildIconUrl(savedPath, options);
                    result.Source = candidate.Source;
                    return result;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    // Try next icon candidate.
                }
            }

            return result;
        }

        public static WebsiteIconImportResult ImportLocalIcon(
            string sourceFilePath,
            string iconDirectory,
            string virtualHostUrlPrefix) =>
            ImportLocalIcon(sourceFilePath, new WebsiteIconOptions(iconDirectory, virtualHostUrlPrefix));

        public static WebsiteIconImportResult ImportLocalIcon(string sourceFilePath, WebsiteIconOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            ValidateOptions(options);

            var trimmed = (sourceFilePath ?? "").Trim();
            if (string.IsNullOrWhiteSpace(trimmed) || !File.Exists(trimmed))
                throw new FileNotFoundException("所选图标文件不存在。", trimmed);

            var info = new FileInfo(trimmed);
            if (info.Length <= 0 || info.Length > MaxLocalIconBytes)
                throw new InvalidOperationException("图标文件大小无效或超过 5 MB 限制。");

            var bytes = File.ReadAllBytes(trimmed);
            var ext = DetectImageExtension(bytes);
            if (string.IsNullOrEmpty(ext))
                throw new InvalidOperationException("不支持的图标格式，仅支持 PNG、ICO、JPG、WebP、GIF 或 SVG。");

            var hash = Convert.ToHexString(SHA256.HashData(bytes))[..12].ToLowerInvariant();
            var savedPath = SaveBytesAtomically(options.IconDirectory, $"local-{hash}{ext}", bytes);
            return new WebsiteIconImportResult
            {
                IconPath = savedPath,
                IconUrl = BuildIconUrl(savedPath, options)
            };
        }

        public static string BuildIconUrl(string iconPath, string iconDirectory, string virtualHostUrlPrefix) =>
            BuildIconUrl(iconPath, new WebsiteIconOptions(iconDirectory, virtualHostUrlPrefix));

        public static string BuildIconUrl(string iconPath, WebsiteIconOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            ValidateOptions(options);

            if (string.IsNullOrWhiteSpace(iconPath))
                return "";

            try
            {
                var full = Path.GetFullPath(iconPath.Trim());
                if (!File.Exists(full))
                    return "";

                if (!IsPathInsideDirectory(full, options.IconDirectory))
                {
                    var imported = ImportLocalIcon(full, options);
                    return imported.IconUrl;
                }

                var ticks = File.GetLastWriteTimeUtc(full).Ticks;
                var prefix = NormalizePrefix(options.VirtualHostUrlPrefix);
                return $"{prefix}{Uri.EscapeDataString(Path.GetFileName(full))}?v={ticks}";
            }
            catch
            {
                return "";
            }
        }

        public static bool IsPathInsideDirectory(string filePath, string directory)
        {
            if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(directory))
                return false;
            try
            {
                var dir = Path.GetFullPath(directory)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                var candidate = Path.GetFullPath(filePath);
                return candidate.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static void CleanupUnusedIconFiles(
            string iconDirectory,
            IEnumerable<string> referencedPaths,
            IEnumerable<string> candidatePaths)
        {
            if (string.IsNullOrWhiteSpace(iconDirectory) || candidatePaths == null)
                return;

            var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (referencedPaths != null)
            {
                foreach (var path in referencedPaths)
                {
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    try
                    {
                        referenced.Add(Path.GetFullPath(path));
                    }
                    catch
                    {
                    }
                }
            }

            foreach (var rawPath in candidatePaths)
            {
                if (string.IsNullOrWhiteSpace(rawPath)) continue;
                try
                {
                    var full = Path.GetFullPath(rawPath);
                    if (!referenced.Contains(full) &&
                        IsPathInsideDirectory(full, iconDirectory) &&
                        File.Exists(full))
                    {
                        File.Delete(full);
                    }
                }
                catch
                {
                }
            }
        }

        private static void ValidateOptions(WebsiteIconOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.IconDirectory))
                throw new ArgumentException("Icon directory is required.", nameof(options));
            if (string.IsNullOrWhiteSpace(options.VirtualHostUrlPrefix))
                throw new ArgumentException("Virtual host URL prefix is required.", nameof(options));
        }

        private static string NormalizePrefix(string prefix)
        {
            var trimmed = (prefix ?? "").Trim();
            return trimmed.EndsWith('/') ? trimmed : trimmed + "/";
        }

        private static string BuildWebIconFileName(string authority, string ext)
        {
            var hash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes((authority ?? "").ToLowerInvariant())))[..12]
                .ToLowerInvariant();
            return $"web-{hash}{ext}";
        }

        private static string SaveBytesAtomically(string iconDirectory, string fileName, byte[] bytes)
        {
            Directory.CreateDirectory(iconDirectory);
            var targetPath = Path.Combine(iconDirectory, fileName);
            var tempPath = targetPath + $".{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(tempPath, bytes);
            File.Move(tempPath, targetPath, overwrite: true);
            return targetPath;
        }

        private static async Task<byte[]> ReadBoundedBytesAsync(HttpContent content, int maxBytes, CancellationToken ct)
        {
            await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var ms = new MemoryStream();
            var buffer = new byte[8192];
            int remaining = maxBytes;
            while (remaining > 0)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining)), ct).ConfigureAwait(false);
                if (read == 0) break;
                ms.Write(buffer, 0, read);
                remaining -= read;
            }
            return ms.ToArray();
        }
    }
}
