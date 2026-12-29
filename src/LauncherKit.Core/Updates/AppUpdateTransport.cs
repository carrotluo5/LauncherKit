using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LauncherKit.Core.Updates
{
    public sealed partial class AppUpdateService
    {
        private async Task<Release> GetLatestReleaseAsync(
            string modeOverride,
            bool? preferMirrorOverride,
            CancellationToken ct)
        {
            if (string.IsNullOrEmpty(_repository))
                throw new InvalidOperationException("此构建尚未配置 GitHub 更新仓库。");

            if (_options.EnableLatestJsonManifest)
            {
                var manifestRelease = await TryGetLatestManifestAsync(modeOverride, preferMirrorOverride, ct)
                    .ConfigureAwait(false);
                if (manifestRelease != null)
                    return manifestRelease;
            }

            return await GetLatestFromApiAsync(modeOverride, preferMirrorOverride, ct).ConfigureAwait(false);
        }

        private async Task<Release> TryGetLatestManifestAsync(
            string modeOverride,
            bool? preferMirrorOverride,
            CancellationToken ct)
        {
            var manifestUri = new Uri($"https://github.com/{_repository}/releases/latest/download/latest.json");
            var endpoints = GetCandidateEndpoints(forApi: false, modeOverride, preferMirrorOverride);
            Exception lastError = null;

            foreach (var endpoint in endpoints)
            {
                using var attemptTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptTimeout.CancelAfter(endpoint.IsMirror ? _mirrorApiTimeout : _directApiTimeout);
                try
                {
                    using var response = await SendWithSafeRedirectsAsync(
                        uri => new HttpRequestMessage(HttpMethod.Get, uri),
                        endpoint.BuildUri(manifestUri),
                        endpoint,
                        isApi: false,
                        attemptTimeout.Token).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                        throw new HttpRequestException($"latest.json 返回 HTTP {(int)response.StatusCode}。", null, response.StatusCode);

                    await using var data = await response.Content.ReadAsStreamAsync(attemptTimeout.Token).ConfigureAwait(false);
                    using var buffer = new MemoryStream();
                    await CopyBoundedAsync(data, buffer, ReleaseMetadataLimit, Timeout.InfiniteTimeSpan, attemptTimeout.Token)
                        .ConfigureAwait(false);
                    var jsonText = Encoding.UTF8.GetString(buffer.ToArray()).TrimStart('\uFEFF');
                    using var json = JsonDocument.Parse(jsonText);
                    var release = ParseLatestManifest(
                        json.RootElement,
                        _repository,
                        _currentVersion,
                        _options.EffectivePackagePrefix,
                        endpoint);
                    _options.LogInfo?.Invoke($"[AppUpdate] 已通过 {endpoint.Name} 获取 latest.json 更新清单。");
                    return release;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex) when (IsFallbackError(ex))
                {
                    lastError = ex;
                    _options.LogInfo?.Invoke($"[AppUpdate] 通过 {endpoint.Name} 获取 latest.json 失败：{ex.Message}");
                }
            }

            _options.LogInfo?.Invoke($"[AppUpdate] 回退至 GitHub Releases API（latest.json 最后错误：{lastError?.Message}）");
            return null;
        }

        private async Task<Release> GetLatestFromApiAsync(
            string modeOverride,
            bool? preferMirrorOverride,
            CancellationToken ct)
        {
            var apiUri = new Uri($"https://api.github.com/repos/{_repository}/releases/latest");
            var endpoints = GetCandidateEndpoints(forApi: true, modeOverride, preferMirrorOverride);
            var triedMirror = false;

            for (var i = 0; i < endpoints.Count; i++)
            {
                var endpoint = endpoints[i];
                var isLast = i == endpoints.Count - 1;
                using var attemptTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptTimeout.CancelAfter(endpoint.IsMirror ? _mirrorApiTimeout : _directApiTimeout);
                try
                {
                    using var response = await SendWithSafeRedirectsAsync(
                        CreateApiRequest,
                        endpoint.BuildUri(apiUri),
                        endpoint,
                        isApi: true,
                        attemptTimeout.Token).ConfigureAwait(false);

                    if (!response.IsSuccessStatusCode)
                    {
                        if (isLast && !endpoint.IsMirror)
                        {
                            if (response.StatusCode == HttpStatusCode.NotFound)
                                throw new InvalidOperationException("GitHub 更新仓库尚无公开发行版，或更新仓库无法访问。");
                            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                                throw new InvalidOperationException("GitHub 更新检查暂时受限，请稍后重试。");
                            response.EnsureSuccessStatusCode();
                        }
                        var label = endpoint.IsMirror ? "镜像" : "GitHub 直连";
                        throw new HttpRequestException($"{label}返回 HTTP {(int)response.StatusCode}。", null, response.StatusCode);
                    }

                    await using var data = await response.Content.ReadAsStreamAsync(attemptTimeout.Token).ConfigureAwait(false);
                    using var buffer = new MemoryStream();
                    await CopyBoundedAsync(data, buffer, ReleaseMetadataLimit, Timeout.InfiniteTimeSpan, attemptTimeout.Token)
                        .ConfigureAwait(false);
                    using var json = JsonDocument.Parse(buffer.ToArray());
                    var release = ParseRelease(
                        json.RootElement,
                        _repository,
                        _currentVersion,
                        _options.EffectivePackagePrefix,
                        endpoint);
                    if (endpoint.IsMirror)
                        _options.LogInfo?.Invoke($"[AppUpdate] 已通过镜像 {endpoint.Name} 获取更新信息。");
                    return release;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && IsFallbackError(ex))
                {
                    if (!isLast)
                    {
                        if (endpoint.IsMirror)
                            triedMirror = true;
                        _options.LogInfo?.Invoke($"[AppUpdate] 通过 {endpoint.Name} 检查更新失败：{ex.Message}，尝试下一个源。");
                        continue;
                    }

                    if (ex is InvalidDataException)
                        throw;
                    throw new InvalidOperationException(
                        triedMirror
                            ? $"所有加速镜像及 GitHub 直连均无法检查更新：{ex.Message}"
                            : $"无法连接 GitHub 检查更新：{ex.Message}",
                        ex);
                }
            }

            throw new InvalidOperationException("没有可用的更新检查源。");
        }

        private static HttpRequestMessage CreateApiRequest(Uri uri)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            return request;
        }

        private async Task<(byte[] Hash, string MirrorId)> ReadChecksumAsync(
            Release release,
            string modeOverride,
            bool? preferMirrorOverride,
            CancellationToken ct)
        {
            var endpoints = GetCandidateEndpoints(
                forApi: false,
                modeOverride,
                preferMirrorOverride,
                release.MetadataMirrorId);
            var triedMirror = false;

            for (var i = 0; i < endpoints.Count; i++)
            {
                var endpoint = endpoints[i];
                var isLast = i == endpoints.Count - 1;
                using var attemptTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptTimeout.CancelAfter(endpoint.IsMirror ? _mirrorChecksumTimeout : _directChecksumTimeout);
                try
                {
                    using var response = await SendWithSafeRedirectsAsync(
                        uri => new HttpRequestMessage(HttpMethod.Get, uri),
                        endpoint.BuildUri(release.ChecksumUrl),
                        endpoint,
                        isApi: false,
                        attemptTimeout.Token).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                        throw new HttpRequestException($"获取校验文件失败（HTTP {(int)response.StatusCode}）。", null, response.StatusCode);

                    using var buffer = new MemoryStream();
                    await using var stream = await response.Content.ReadAsStreamAsync(attemptTimeout.Token).ConfigureAwait(false);
                    await CopyBoundedAsync(stream, buffer, ChecksumLimit, Timeout.InfiniteTimeSpan, attemptTimeout.Token)
                        .ConfigureAwait(false);
                    var text = Encoding.UTF8.GetString(buffer.ToArray()).TrimStart('\uFEFF');
                    var hash = ParseChecksum(text, release.PackageName);
                    if (endpoint.IsMirror)
                        _options.LogInfo?.Invoke($"[AppUpdate] 已通过镜像 {endpoint.Name} 获取 SHA-256 校验文件。");
                    return (hash, endpoint.IsMirror ? endpoint.Id : null);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && IsFallbackError(ex))
                {
                    if (!isLast)
                    {
                        if (endpoint.IsMirror)
                            triedMirror = true;
                        _options.LogInfo?.Invoke($"[AppUpdate] 通过 {endpoint.Name} 获取校验文件失败：{ex.Message}，尝试下一个源。");
                        continue;
                    }

                    if (ex is InvalidDataException)
                        throw;
                    throw new InvalidOperationException(
                        triedMirror
                            ? $"所有加速镜像及 GitHub 直连均无法获取校验文件：{ex.Message}"
                            : $"无法从 GitHub 获取校验文件：{ex.Message}",
                        ex);
                }
            }

            throw new InvalidOperationException("没有可用的校验文件下载源。");
        }

        private async Task<AppUpdateMirrorEndpoint> DownloadPackageAsync(
            Release release,
            string directory,
            byte[] expectedHash,
            string preferredMirrorId,
            string modeOverride,
            bool? preferMirrorOverride,
            CancellationToken ct)
        {
            var endpoints = GetCandidateEndpoints(
                forApi: false,
                modeOverride,
                preferMirrorOverride,
                preferredMirrorId);
            var path = Path.Combine(directory, PackageFileName);
            var triedMirror = false;

            for (var i = 0; i < endpoints.Count; i++)
            {
                var endpoint = endpoints[i];
                var isLast = i == endpoints.Count - 1;
                TryDeleteFile(path);
                using var headerTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                headerTimeout.CancelAfter(_assetHeaderTimeout);
                try
                {
                    using var response = await SendWithSafeRedirectsAsync(
                        uri => new HttpRequestMessage(HttpMethod.Get, uri),
                        endpoint.BuildUri(release.PackageUrl),
                        endpoint,
                        isApi: false,
                        headerTimeout.Token).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                        throw new HttpRequestException($"下载更新包失败（HTTP {(int)response.StatusCode}）。", null, response.StatusCode);

                    if (response.Content.Headers.ContentLength is long contentLength &&
                        contentLength != release.Info.DownloadBytes)
                        throw new InvalidDataException($"更新包大小与发行信息不符（期望 {release.Info.DownloadBytes}，实际 {contentLength}）。");

                    await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    await using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous))
                    {
                        var bytes = await CopyBoundedAsync(source, target, release.Info.DownloadBytes, _assetIdleTimeout, ct)
                            .ConfigureAwait(false);
                        if (bytes != release.Info.DownloadBytes)
                            throw new InvalidDataException("更新包下载不完整。");
                        target.Position = 0;
                        var hash = await SHA256.HashDataAsync(target, ct).ConfigureAwait(false);
                        if (!CryptographicOperations.FixedTimeEquals(hash, expectedHash))
                            throw new InvalidDataException("更新包 SHA-256 校验失败。");
                        target.Position = 0;
                        ValidateArchive(target, _options, verifyManifestHashes: _options.RequireReleaseManifest);
                    }

                    _options.LogInfo?.Invoke($"[AppUpdate] 更新包已通过 {endpoint.Name} 下载并校验完成。");
                    return endpoint;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && IsFallbackError(ex))
                {
                    TryDeleteFile(path);
                    if (!isLast)
                    {
                        if (endpoint.IsMirror)
                            triedMirror = true;
                        _options.LogInfo?.Invoke($"[AppUpdate] 通过 {endpoint.Name} 下载或校验更新包失败：{ex.Message}，尝试下一个源。");
                        continue;
                    }

                    if (ex is InvalidDataException)
                        throw;
                    throw new InvalidOperationException(
                        triedMirror
                            ? $"所有加速镜像及 GitHub 直连均无法下载更新包：{ex.Message}"
                            : $"无法从 GitHub 下载更新包：{ex.Message}",
                        ex);
                }
            }

            throw new InvalidOperationException("没有可用的更新包下载源。");
        }

        private async Task<HttpResponseMessage> SendWithSafeRedirectsAsync(
            Func<Uri, HttpRequestMessage> requestFactory,
            Uri uri,
            AppUpdateMirrorEndpoint endpoint,
            bool isApi,
            CancellationToken ct)
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                using var request = requestFactory(uri);
                var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                    .ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                    return response;
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308))
                    return response;

                using (response)
                {
                    var location = response.Headers.Location;
                    var target = location == null ? null : (location.IsAbsoluteUri ? location : new Uri(uri, location));
                    if (!IsAllowedRedirectTarget(target, endpoint, isApi))
                        throw new HttpRequestException($"更新源 {endpoint.Name} 返回了不受信任的重定向地址。", null, response.StatusCode);
                    uri = target;
                }
            }
            throw new HttpRequestException($"更新源 {endpoint.Name} 重定向次数过多。");
        }

        private static bool IsAllowedRedirectTarget(Uri target, AppUpdateMirrorEndpoint endpoint, bool isApi)
        {
            if (target == null || !target.IsAbsoluteUri || target.Scheme != Uri.UriSchemeHttps ||
                !target.IsDefaultPort || !string.IsNullOrEmpty(target.UserInfo))
                return false;

            if (isApi)
            {
                return endpoint.IsMirror
                    ? string.Equals(target.Host, endpoint.Host, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(target.Host, "api.github.com", StringComparison.OrdinalIgnoreCase);
            }

            if (target.Host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
                target.Host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
                target.Host.Equals("github-releases.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
                return true;

            if (!endpoint.IsMirror && target.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
                return true;

            return endpoint.IsMirror && string.Equals(target.Host, endpoint.Host, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFallbackError(Exception ex) =>
            ex is HttpRequestException or InvalidDataException or JsonException or
                KeyNotFoundException or FormatException or IOException or OperationCanceledException;

        private static async Task<long> CopyBoundedAsync(
            Stream source,
            Stream destination,
            long limit,
            TimeSpan idleTimeout,
            CancellationToken ct)
        {
            var buffer = new byte[81920];
            long total = 0;
            while (true)
            {
                int count;
                if (idleTimeout == Timeout.InfiniteTimeSpan)
                {
                    count = await source.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
                }
                else
                {
                    using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    readTimeout.CancelAfter(idleTimeout);
                    count = await source.ReadAsync(buffer.AsMemory(), readTimeout.Token).ConfigureAwait(false);
                }
                if (count == 0)
                    break;
                if (count > limit - total)
                    throw new InvalidDataException("GitHub 更新响应超过允许的大小。");
                await destination.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
                total += count;
            }
            return total;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        private static HttpClient CreateHttpClient(AppUpdateOptions options)
        {
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            client.Timeout = Timeout.InfiniteTimeSpan;
            var ua = Regex.Replace(options?.AppName ?? "LauncherKit", @"[^A-Za-z0-9._-]", "");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(string.IsNullOrEmpty(ua) ? "LauncherKit" : ua);
            return client;
        }
    }
}
