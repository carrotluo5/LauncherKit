using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        private const int ReleaseMetadataLimit = 2 * 1024 * 1024;
        private const int ChecksumLimit = 512;
        private const long PackageSizeLimit = 256L * 1024 * 1024;

        private readonly string _repository;
        private readonly Version _currentVersion;
        private readonly AppUpdateOptions _options;
        private readonly HttpClient _http;
        private readonly IReadOnlyList<AppUpdateMirrorEndpoint> _mirrors;
        private readonly Func<string> _mirrorModeProvider;
        private readonly Func<(string Id, string Directory)> _stageFactory;
        private readonly TimeSpan _mirrorApiTimeout = TimeSpan.FromSeconds(6);
        private readonly TimeSpan _directApiTimeout = TimeSpan.FromSeconds(10);
        private readonly TimeSpan _mirrorChecksumTimeout = TimeSpan.FromSeconds(10);
        private readonly TimeSpan _directChecksumTimeout = TimeSpan.FromSeconds(15);
        private readonly TimeSpan _assetHeaderTimeout = TimeSpan.FromSeconds(15);
        private readonly TimeSpan _assetIdleTimeout = TimeSpan.FromSeconds(30);
        private readonly SemaphoreSlim _preparation = new(1, 1);
        private PreparedUpdate _prepared;

        public AppUpdateService(
            string repository,
            string currentVersion,
            AppUpdateOptions options,
            Func<string> mirrorModeProvider = null)
            : this(repository, currentVersion, options, CreateHttpClient(options), mirrorModeProvider, stageFactory: null)
        {
        }

        public AppUpdateService(
            string repository,
            string currentVersion,
            AppUpdateOptions options,
            HttpClient httpClient,
            Func<string> mirrorModeProvider = null,
            Func<(string Id, string Directory)> stageFactory = null)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _options.Validate();

            _repository = repository?.Trim() ?? "";
            if (_repository.Length > 0 && !Regex.IsMatch(_repository, @"\A[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_.-]+\z"))
                throw new ArgumentException("GitHub 更新仓库应使用 owner/repository 格式。", nameof(repository));
            _currentVersion = ParseVersion(currentVersion)
                ?? throw new ArgumentException("启动器版本应使用主版本.次版本.修订号格式。", nameof(currentVersion));

            _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _mirrors = _options.Mirrors ?? AppUpdateMirrors.DefaultMirrors;
            _mirrorModeProvider = mirrorModeProvider ?? (() => AppUpdateMirrors.AutoMirrorId);
            _stageFactory = stageFactory ?? CreateStage;
        }

        public Task<AppUpdateInfo> CheckAsync(CancellationToken ct = default) =>
            CheckCoreAsync(modeOverride: null, preferMirrorOverride: null, ct);

        public Task<AppUpdateInfo> CheckAsync(bool preferMirror, CancellationToken ct = default) =>
            CheckCoreAsync(AppUpdateMirrors.LegacyPreferMirrorToMode(preferMirror), preferMirror, ct);

        public Task<AppUpdateInfo> PrepareAsync(CancellationToken ct = default) =>
            PrepareCoreAsync(modeOverride: null, preferMirrorOverride: null, ct);

        public Task<AppUpdateInfo> PrepareAsync(bool preferMirror, CancellationToken ct = default) =>
            PrepareCoreAsync(AppUpdateMirrors.LegacyPreferMirrorToMode(preferMirror), preferMirror, ct);

        private async Task<AppUpdateInfo> CheckCoreAsync(
            string modeOverride,
            bool? preferMirrorOverride,
            CancellationToken ct) =>
            (await GetLatestReleaseAsync(modeOverride, preferMirrorOverride, ct).ConfigureAwait(false)).Info;

        private async Task<AppUpdateInfo> PrepareCoreAsync(
            string modeOverride,
            bool? preferMirrorOverride,
            CancellationToken ct)
        {
            if (!await _preparation.WaitAsync(0, ct).ConfigureAwait(false))
                throw new InvalidOperationException("正在准备更新，请稍候。");
            string directory = null;
            try
            {
                var release = await GetLatestReleaseAsync(modeOverride, preferMirrorOverride, ct).ConfigureAwait(false);
                if (!release.Info.Available)
                {
                    ClearPrepared();
                    return release.Info;
                }

                if (_prepared?.Info.LatestVersion == release.Info.LatestVersion &&
                    File.Exists(Path.Combine(_prepared.Directory, PackageFileName)))
                    return _prepared.Info;

                ClearPrepared();
                var stage = _stageFactory();
                directory = stage.Directory;

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromMinutes(20));
                var checksum = await ReadChecksumAsync(
                    release,
                    modeOverride,
                    preferMirrorOverride,
                    timeout.Token).ConfigureAwait(false);

                if (release.ManifestSha256 != null &&
                    !CryptographicOperations.FixedTimeEquals(checksum.Hash, release.ManifestSha256))
                {
                    throw new InvalidDataException("更新清单中的 SHA-256 与校验文件不一致。");
                }

                var downloadEndpoint = await DownloadPackageAsync(
                    release,
                    directory,
                    checksum.Hash,
                    checksum.MirrorId ?? release.MetadataMirrorId,
                    modeOverride,
                    preferMirrorOverride,
                    timeout.Token).ConfigureAwait(false);

                var preparedInfo = release.Info with
                {
                    SourceName = downloadEndpoint.Name,
                    UsedMirror = downloadEndpoint.IsMirror,
                    MirrorId = downloadEndpoint.IsMirror ? downloadEndpoint.Id : null
                };
                var prepared = new PreparedUpdate(stage.Id, directory, checksum.Hash, preparedInfo);
                _prepared = prepared;
                directory = null;
                return prepared.Info;
            }
            finally
            {
                if (directory != null) TryDeleteStage(directory);
                _preparation.Release();
            }
        }

        private IReadOnlyList<AppUpdateMirrorEndpoint> GetCandidateEndpoints(
            bool forApi,
            string modeOverride,
            bool? preferMirrorOverride,
            string preferredMirrorId = null)
        {
            if (preferMirrorOverride.HasValue)
            {
                var dummyUri = new Uri("https://github.com/");
                return AppUpdateMirrors.BuildCandidateEndpoints(
                        dummyUri,
                        preferMirrorOverride.Value,
                        _mirrors,
                        preferredMirrorId,
                        forApi)
                    .Select(x => x.Endpoint)
                    .ToList();
            }

            var mode = AppUpdateMirrors.NormalizeMirrorMode(
                modeOverride ?? _mirrorModeProvider?.Invoke(),
                _mirrors);
            return AppUpdateMirrors.ResolveEndpoints(mode, forApi, _mirrors, preferredMirrorId);
        }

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

        public static AppUpdateInfo ReadReleaseInfo(
            string json,
            string repository,
            string currentVersion,
            string packageFileNamePrefix)
        {
            using var document = JsonDocument.Parse(json);
            return ParseRelease(
                document.RootElement,
                repository,
                ParseVersion(currentVersion),
                packageFileNamePrefix,
                source: null).Info;
        }

        public static AppUpdateInfo ReadLatestManifestInfo(
            string json,
            string repository,
            string currentVersion,
            string packageFileNamePrefix)
        {
            using var document = JsonDocument.Parse(json);
            return ParseLatestManifest(
                document.RootElement,
                repository,
                ParseVersion(currentVersion),
                packageFileNamePrefix,
                source: null).Info;
        }

        private static Release ParseLatestManifest(
            JsonElement json,
            string repository,
            Version current,
            string packagePrefix,
            AppUpdateMirrorEndpoint source)
        {
            if (json.ValueKind != JsonValueKind.Object ||
                !json.TryGetProperty("schemaVersion", out var schemaProp) ||
                schemaProp.ValueKind != JsonValueKind.Number ||
                !schemaProp.TryGetInt32(out var schemaVersion) ||
                schemaVersion != 1)
                throw new InvalidDataException("latest.json 清单版本无效。");

            var versionStr = json.TryGetProperty("version", out var verProp) && verProp.ValueKind == JsonValueKind.String
                ? verProp.GetString()
                : null;
            var tag = json.TryGetProperty("tag", out var tagProp) && tagProp.ValueKind == JsonValueKind.String
                ? tagProp.GetString()
                : null;
            var version = ParseVersion(versionStr);
            if (version == null || !string.Equals(tag, $"v{version}", StringComparison.Ordinal))
                throw new InvalidDataException("latest.json 版本号或标签格式无效。");

            var publishedAt = json.TryGetProperty("publishedAtUtc", out var tsProp) &&
                              tsProp.ValueKind == JsonValueKind.String &&
                              tsProp.TryGetDateTimeOffset(out var parsedTs)
                ? parsedTs
                : (DateTimeOffset?)null;
            var releaseUrl = $"https://github.com/{repository}/releases/tag/{tag}";
            var sourceName = source?.Name;
            var usedMirror = source?.IsMirror ?? false;
            var mirrorId = usedMirror ? source.Id : null;
            var info = new AppUpdateInfo(
                current.ToString(),
                version.ToString(),
                version > current,
                releaseUrl,
                publishedAt,
                0,
                sourceName,
                usedMirror,
                mirrorId);
            if (!info.Available)
                return new Release(info, null, null, null, null, mirrorId);

            var expectedPackageName = $"{packagePrefix}-{version}-win-x64-update.zip";
            var expectedChecksumName = expectedPackageName + ".sha256";
            var packageName = json.TryGetProperty("packageName", out var pkgProp) ? pkgProp.GetString() : null;
            var checksumName = json.TryGetProperty("checksumName", out var chkProp) ? chkProp.GetString() : null;
            var packageSize = json.TryGetProperty("packageSize", out var sizeProp) && sizeProp.TryGetInt64(out var parsedSize)
                ? parsedSize
                : 0;
            if (!string.Equals(packageName, expectedPackageName, StringComparison.Ordinal) ||
                !string.Equals(checksumName, expectedChecksumName, StringComparison.Ordinal) ||
                packageSize <= 0 || packageSize > PackageSizeLimit)
                throw new InvalidDataException("latest.json 缺少有效的更新包信息。");

            byte[] manifestHash = null;
            if (json.TryGetProperty("packageSha256", out var hashProp) &&
                hashProp.ValueKind == JsonValueKind.String)
            {
                var hashText = hashProp.GetString()?.Trim();
                if (!string.IsNullOrEmpty(hashText))
                {
                    if (hashText.Length != 64 || !hashText.All(Uri.IsHexDigit))
                        throw new InvalidDataException("latest.json 中的 packageSha256 无效。");
                    manifestHash = Convert.FromHexString(hashText);
                }
            }

            var pkgUrl = new Uri($"https://github.com/{repository}/releases/download/{tag}/{expectedPackageName}");
            var chkUrl = new Uri($"https://github.com/{repository}/releases/download/{tag}/{expectedChecksumName}");
            return new Release(
                info with { DownloadBytes = packageSize },
                expectedPackageName,
                pkgUrl,
                chkUrl,
                manifestHash,
                mirrorId);
        }

        private static Release ParseRelease(
            JsonElement json,
            string repository,
            Version current,
            string packagePrefix,
            AppUpdateMirrorEndpoint source)
        {
            var tag = json.GetProperty("tag_name").GetString();
            var version = tag?.StartsWith('v') == true ? ParseVersion(tag[1..]) : null;
            var sourceName = source?.Name;
            var usedMirror = source?.IsMirror ?? false;
            var mirrorId = usedMirror ? source.Id : null;
            if (version == null || json.GetProperty("draft").GetBoolean() || json.GetProperty("prerelease").GetBoolean())
                return new Release(
                    new AppUpdateInfo(current.ToString(), null, false, null, null, 0, sourceName, usedMirror, mirrorId),
                    null,
                    null,
                    null,
                    null,
                    mirrorId);

            var publishedAt = json.TryGetProperty("published_at", out var timestamp) &&
                              timestamp.ValueKind == JsonValueKind.String &&
                              timestamp.TryGetDateTimeOffset(out var parsedTimestamp)
                ? parsedTimestamp
                : (DateTimeOffset?)null;
            var releaseUrl = $"https://github.com/{repository}/releases/tag/{tag}";
            var info = new AppUpdateInfo(
                current.ToString(),
                version.ToString(),
                version > current,
                releaseUrl,
                publishedAt,
                0,
                sourceName,
                usedMirror,
                mirrorId);
            if (!info.Available)
                return new Release(info, null, null, null, null, mirrorId);

            var packageName = $"{packagePrefix}-{version}-win-x64-update.zip";
            var checksumName = packageName + ".sha256";
            var assets = json.GetProperty("assets").EnumerateArray().ToArray();
            var package = FindAsset(assets, repository, tag, packageName, PackageSizeLimit);
            var checksum = FindAsset(assets, repository, tag, checksumName, ChecksumLimit);
            return new Release(
                info with { DownloadBytes = package.Size },
                packageName,
                package.Url,
                checksum.Url,
                null,
                mirrorId);
        }

        private static (Uri Url, long Size) FindAsset(
            JsonElement[] assets,
            string repository,
            string tag,
            string name,
            long limit)
        {
            var matches = assets.Where(asset => asset.GetProperty("name").GetString() == name).ToArray();
            var expectedUrl = $"https://github.com/{repository}/releases/download/{tag}/{name}";
            if (matches.Length != 1 ||
                !string.Equals(matches[0].GetProperty("browser_download_url").GetString(), expectedUrl, StringComparison.OrdinalIgnoreCase) ||
                !matches[0].GetProperty("size").TryGetInt64(out var size) || size <= 0 || size > limit)
                throw new InvalidDataException("GitHub 发行版缺少有效的更新包或 SHA-256 校验文件。");
            return (new Uri(expectedUrl), size);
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

        public static byte[] ParseChecksum(string text, string fileName)
        {
            if (text == null)
                throw new InvalidDataException("更新包的 SHA-256 文件格式无效。");
            var match = Regex.Match(text.Trim(), @"\A([a-fA-F0-9]{64})[ \t]+\*?([^\r\n]+)\z");
            if (!match.Success || !string.Equals(match.Groups[2].Value, fileName, StringComparison.Ordinal))
                throw new InvalidDataException("更新包的 SHA-256 文件格式无效。");
            return Convert.FromHexString(match.Groups[1].Value);
        }

        public static Version ParseVersion(string value) =>
            value != null && Regex.IsMatch(value, @"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z") &&
            Version.TryParse(value, out var version) ? version : null;

        private static HttpClient CreateHttpClient(AppUpdateOptions options)
        {
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            client.Timeout = Timeout.InfiniteTimeSpan;
            var ua = Regex.Replace(options?.AppName ?? "LauncherKit", @"[^A-Za-z0-9._-]", "");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(string.IsNullOrEmpty(ua) ? "LauncherKit" : ua);
            return client;
        }

        private void ClearPrepared()
        {
            if (_prepared == null) return;
            TryDeleteStage(_prepared.Directory);
            _prepared = null;
        }

        private sealed record Release(
            AppUpdateInfo Info,
            string PackageName,
            Uri PackageUrl,
            Uri ChecksumUrl,
            byte[] ManifestSha256,
            string MetadataMirrorId);

        private sealed record PreparedUpdate(
            string Id,
            string Directory,
            byte[] Hash,
            AppUpdateInfo Info);
    }
}
