using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LauncherKit.Core.Updates;
using Xunit;

namespace LauncherKit.Core.Tests
{
    public sealed class AppUpdateTests : IDisposable
    {
        private const string Repository = "Owner/SampleLauncher";
        private const string PackagePrefix = "SampleLauncher";
        private const string PackageName = "SampleLauncher-0.2.0-win-x64-update.zip";

        private readonly string _tempRoot;
        private readonly AppUpdateOptions _options;

        public AppUpdateTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "launcherkit-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            _options = new AppUpdateOptions
            {
                AppName = "SampleLauncher",
                ExeName = "SampleLauncher.exe",
                MainAssemblyDllName = "SampleLauncher.dll",
                WorkerFiles =
                [
                    "SampleLauncher.exe",
                    "SampleLauncher.dll",
                    "LauncherKit.Core.dll",
                    "SampleLauncher.deps.json",
                    "SampleLauncher.runtimeconfig.json"
                ],
                WorkerArgument = "--sample-apply-update",
                UpdateMutex = @"Local\SampleLauncher.AppUpdate",
                SingleInstanceMutex = @"Local\SampleLauncher.SingleInstance",
                ReadyEventPrefix = @"Local\SampleLauncher.UpdateReady.",
                StagePrefix = ".sample-update-",
                PackageFileNamePrefix = PackagePrefix,
                ProtectedTopLevelNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "load", "logs" },
                FallbackLogDirectory = Path.Combine(_tempRoot, "fallback")
            };
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }

        [Fact]
        public void Mirrors_NormalizeResolveAndSupportLegacyPreferMirror()
        {
            Assert.Equal("auto", AppUpdateMirrors.LegacyPreferMirrorToMode(true));
            Assert.Equal("direct", AppUpdateMirrors.LegacyPreferMirrorToMode(false));

            var options = AppUpdateMirrors.GetMirrorOptions();
            Assert.Equal("auto", options[0].Id);
            Assert.Equal("direct", options[^1].Id);
            Assert.Contains(options, m => m.Id == "edgeone");
            Assert.Contains(options, m => m.Id == "wget-la");
            Assert.Contains(options, m => m.Id == "ghproxy-net");

            var mirrors = new[]
            {
                new AppUpdateMirrorEndpoint("m1", "M1", "", "https://m1.example/", true, true),
                new AppUpdateMirrorEndpoint("m2", "M2", "", "https://m2.example/", true, true),
                new AppUpdateMirrorEndpoint("m3", "M3", "", "https://m3.example/", false, true),
            };

            Assert.Equal("auto", AppUpdateMirrors.NormalizeMirrorMode("unknown", mirrors));
            Assert.Equal(["m1", "m2", "direct"],
                AppUpdateMirrors.ResolveEndpoints("auto", forApi: true, mirrors).Select(m => m.Id));
            Assert.Equal(["m1", "m2", "m3", "direct"],
                AppUpdateMirrors.ResolveEndpoints("auto", forApi: false, mirrors).Select(m => m.Id));
            Assert.Equal(["m3", "m1", "m2", "direct"],
                AppUpdateMirrors.ResolveEndpoints("m3", forApi: false, mirrors).Select(m => m.Id));
            Assert.Equal(["m1", "m2", "direct"],
                AppUpdateMirrors.ResolveEndpoints("m3", forApi: true, mirrors).Select(m => m.Id));
            Assert.Equal(["direct"],
                AppUpdateMirrors.ResolveEndpoints("direct", forApi: false, mirrors).Select(m => m.Id));

            var uri = new Uri("https://github.com/Owner/SampleLauncher/releases/latest/download/latest.json");
            var mirrorFirst = AppUpdateMirrors.BuildCandidateEndpoints(uri, preferMirror: true, mirrors);
            Assert.Equal(["m1", "m2", "m3", "direct"], mirrorFirst.Select(x => x.Endpoint.Id));
            var directFirst = AppUpdateMirrors.BuildCandidateEndpoints(uri, preferMirror: false, mirrors);
            Assert.Equal(["direct", "m1", "m2", "m3"], directFirst.Select(x => x.Endpoint.Id));
            var reordered = AppUpdateMirrors.BuildCandidateEndpoints(uri, preferMirror: true, mirrors, "m3");
            Assert.Equal("m3", reordered[0].Endpoint.Id);
        }

        [Fact]
        public void ParsesLatestManifestAndReleasesApiWithStrictValidation()
        {
            var sha = new string('A', 64);
            var latestInfo = AppUpdateService.ReadLatestManifestInfo(
                LatestManifestJson("0.2.0", sha), Repository, "0.1.0", PackagePrefix);
            Assert.True(latestInfo.Available);
            Assert.Equal("0.2.0", latestInfo.LatestVersion);
            Assert.Equal(2048, latestInfo.DownloadBytes);
            Assert.False(AppUpdateService.ReadLatestManifestInfo(
                LatestManifestJson("0.2.0", sha), Repository, "0.2.0", PackagePrefix).Available);
            Assert.Throws<InvalidDataException>(() => AppUpdateService.ReadLatestManifestInfo(
                LatestManifestJson("0.2.0", sha, packageName: "Other.zip"), Repository, "0.1.0", PackagePrefix));
            Assert.Throws<InvalidDataException>(() => AppUpdateService.ReadLatestManifestInfo(
                LatestManifestJson("0.2.0", "bad-sha"), Repository, "0.1.0", PackagePrefix));

            var apiInfo = AppUpdateService.ReadReleaseInfo(ReleaseJson("v0.2.0"), Repository, "0.1.0", PackagePrefix);
            Assert.True(apiInfo.Available);
            Assert.Equal("0.2.0", apiInfo.LatestVersion);
            Assert.Equal(1024, apiInfo.DownloadBytes);
            Assert.False(AppUpdateService.ReadReleaseInfo(ReleaseJson("v0.2.0", preRelease: true), Repository, "0.1.0", PackagePrefix).Available);
            Assert.False(AppUpdateService.ReadReleaseInfo(ReleaseJson("v0.2.0-beta.1"), Repository, "0.1.0", PackagePrefix).Available);
            Assert.Throws<InvalidDataException>(() => AppUpdateService.ReadReleaseInfo(
                ReleaseJson("v0.2.0", owner: "WrongOwner"), Repository, "0.1.0", PackagePrefix));
        }

        [Fact]
        public void ParseChecksum_RequiresExactPackageName()
        {
            var hex = new string('B', 64);
            var parsed = AppUpdateService.ParseChecksum($"{hex}  {PackageName}\n", PackageName);
            Assert.Equal(hex, Convert.ToHexString(parsed));
            Assert.Throws<InvalidDataException>(() => AppUpdateService.ParseChecksum($"{hex}  Wrong.zip", PackageName));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void ValidateArchive_ChecksManifestCoverageAndFileHashes(bool missingEntry, bool wrongHash)
        {
            using var archive = CreateArchiveWith("SampleLauncher.pdb");
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Update, leaveOpen: true))
            {
                var entries = zip.Entries
                    .Where(e => !missingEntry || e.FullName != "SampleLauncher.pdb")
                    .Select(e => new
                    {
                        path = e.FullName,
                        sha256 = wrongHash && e.FullName == "SampleLauncher.pdb"
                            ? new string('0', 64)
                            : Convert.ToHexString(SHA256.HashData(new byte[] { 0x42 }))
                    })
                    .ToArray();
                using var manifest = zip.CreateEntry("Resources/ReleaseManifest.json").Open();
                JsonSerializer.Serialize(manifest, new { schemaVersion = 1, files = entries });
            }

            archive.Position = 0;
            if (missingEntry || wrongHash)
                Assert.Throws<InvalidDataException>(() => AppUpdateService.ValidateArchive(archive, _options, verifyManifestHashes: true));
            else
                AppUpdateService.ValidateArchive(archive, _options, verifyManifestHashes: true);
        }

        [Theory]
        [InlineData("wwwroot/../load/settings.json")]
        [InlineData("wwwroot/backslash\\escape")]
        [InlineData("wwwroot/asset.css:alternate")]
        [InlineData("wwwroot/COM1.js")]
        [InlineData("wwwroot/INDEX.HTML")]
        [InlineData("wwwroot/index.html/child")]
        [InlineData("load/config.json")]
        [InlineData("logs/app.log")]
        [InlineData("de/user-data.json")]
        [InlineData("unins000.exe")]
        public void ValidateArchive_RejectsUnsafeAndUserDataPaths(string extraEntry)
        {
            using var archive = CreateArchiveWith(extraEntry);
            Assert.Throws<InvalidDataException>(() => AppUpdateService.ValidateArchive(archive, _options));
        }

        [Fact]
        public void ValidateArchive_AutoRequiresLauncherKitCoreDll()
        {
            var optsWithoutCore = new AppUpdateOptions
            {
                AppName = "SampleLauncher",
                ExeName = "SampleLauncher.exe",
                MainAssemblyDllName = "SampleLauncher.dll",
                WorkerFiles = ["SampleLauncher.exe", "SampleLauncher.dll"],
                WorkerArgument = "--sample-apply-update",
                UpdateMutex = @"Local\SampleLauncher.AppUpdate",
                SingleInstanceMutex = @"Local\SampleLauncher.SingleInstance",
                ReadyEventPrefix = @"Local\SampleLauncher.UpdateReady.",
                StagePrefix = ".sample-update-"
            };

            var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var entryName in new[] { "SampleLauncher.exe", "SampleLauncher.dll", "wwwroot/index.html" })
                {
                    using var entry = zip.CreateEntry(entryName).Open();
                    entry.WriteByte(0x42);
                }
            }
            stream.Position = 0;
            Assert.Throws<InvalidDataException>(() => AppUpdateService.ValidateArchive(stream, optsWithoutCore));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReplaceInstallationFiles_SwapsAtomicallyAndRollsBackOnFailure(bool causeFailure)
        {
            var dir = Path.Combine(_tempRoot, "replace-" + Guid.NewGuid().ToString("N"));
            var root = Directory.CreateDirectory(Path.Combine(dir, "old")).FullName;
            var src = Directory.CreateDirectory(Path.Combine(dir, "new")).FullName;
            var backup = Path.Combine(dir, "backup");

            WriteFile(root, "SampleLauncher.dll", "old code");
            WriteFile(root, "wwwroot/index.html", "old index");
            WriteFile(root, "wwwroot/assets/old.js", "old asset");
            WriteFile(root, "load/resources.dat", "user data");
            WriteFile(root, "logs/app.log", "user log");
            WriteFile(root, "Obsolete.dll", "previous release");
            WriteFile(root, "Modified.pdb", "local edits");
            WriteManifest(root,
                ("SampleLauncher.dll", "old code"),
                ("Obsolete.dll", "previous release"),
                ("Modified.pdb", "original symbols"),
                ("wwwroot/index.html", "old index"));

            WriteFile(src, "SampleLauncher.dll", "new code");
            WriteFile(src, "wwwroot/index.html", "new index");
            WriteManifest(src,
                ("SampleLauncher.dll", "new code"),
                ("wwwroot/index.html", "new index"));

            if (causeFailure)
            {
                Directory.CreateDirectory(Path.Combine(backup, "wwwroot"));
                Assert.ThrowsAny<IOException>(() => AppUpdateService.ReplaceInstallationFiles(root, src, backup, _options));
                Assert.Equal("old code", File.ReadAllText(Path.Combine(root, "SampleLauncher.dll")));
                Assert.Equal("old index", File.ReadAllText(Path.Combine(root, "wwwroot", "index.html")));
                Assert.True(File.Exists(Path.Combine(root, "wwwroot", "assets", "old.js")));
                Assert.Equal("previous release", File.ReadAllText(Path.Combine(root, "Obsolete.dll")));
            }
            else
            {
                Assert.Equal(1, AppUpdateService.ReplaceInstallationFiles(root, src, backup, _options));
                Assert.Equal("new code", File.ReadAllText(Path.Combine(root, "SampleLauncher.dll")));
                Assert.Equal("new index", File.ReadAllText(Path.Combine(root, "wwwroot", "index.html")));
                Assert.False(File.Exists(Path.Combine(root, "wwwroot", "assets", "old.js")));
                Assert.False(File.Exists(Path.Combine(root, "Obsolete.dll")));
                Assert.Equal("previous release", File.ReadAllText(Path.Combine(backup, "Obsolete.dll")));
            }

            Assert.Equal("local edits", File.ReadAllText(Path.Combine(root, "Modified.pdb")));
            Assert.Equal("user data", File.ReadAllText(Path.Combine(root, "load", "resources.dat")));
            Assert.Equal("user log", File.ReadAllText(Path.Combine(root, "logs", "app.log")));
        }

        [Fact]
        public void RetireLegacyAssets_DeletesOnlyUnchangedFilesAbsentFromCurrentManifest()
        {
            var root = Path.Combine(_tempRoot, "legacy");
            WriteFile(root, "SampleLauncher.pdb", "old original");
            WriteFile(root, "Modified.pdb", "local copy");
            WriteFile(root, "Kept.pdb", "still shipped");
            WriteFile(root, "logs/app.log", "user log");

            var current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["kept.pdb"] = Hash("still shipped")
            };
            var legacy = new Dictionary<string, string>
            {
                ["SampleLauncher.pdb"] = Hash("old original"),
                ["Modified.pdb"] = Hash("old original"),
                ["Kept.pdb"] = Hash("still shipped"),
                ["logs/app.log"] = Hash("user log")
            };

            Assert.Equal(1, AppUpdateService.RetireLegacyAssets(root, current, legacy, _options, out var retry));
            Assert.False(retry);
            Assert.False(File.Exists(Path.Combine(root, "SampleLauncher.pdb")));
            Assert.True(File.Exists(Path.Combine(root, "Modified.pdb")));
            Assert.True(File.Exists(Path.Combine(root, "Kept.pdb")));
            Assert.Equal("user log", File.ReadAllText(Path.Combine(root, "logs", "app.log")));
        }

        [Fact]
        public async Task CheckAndPrepare_FallsBackFromLatestJsonToApiAcrossMirrorsAndValidatesPackage()
        {
            var mirrors = new[]
            {
                new AppUpdateMirrorEndpoint("m1", "Mirror 1", "", "https://m1.example/", true, true),
                new AppUpdateMirrorEndpoint("m2", "Mirror 2", "", "https://m2.example/", true, true),
            };
            var opts = new AppUpdateOptions
            {
                AppName = _options.AppName,
                ExeName = _options.ExeName,
                MainAssemblyDllName = _options.MainAssemblyDllName,
                WorkerFiles = _options.WorkerFiles,
                WorkerArgument = _options.WorkerArgument,
                UpdateMutex = _options.UpdateMutex,
                SingleInstanceMutex = _options.SingleInstanceMutex,
                ReadyEventPrefix = _options.ReadyEventPrefix,
                StagePrefix = _options.StagePrefix,
                PackageFileNamePrefix = PackagePrefix,
                ProtectedTopLevelNames = _options.ProtectedTopLevelNames,
                EnableLatestJsonManifest = true,
                Mirrors = mirrors
            };

            using var archive = CreateArchiveWith();
            var validZip = archive.ToArray();
            var corruptZip = Enumerable.Repeat((byte)0x55, validZip.Length).ToArray();
            var validHex = Convert.ToHexString(SHA256.HashData(validZip));
            var checksumBody = $"{validHex}  {PackageName}\n";
            var releaseBody = ReleaseJson("v0.2.0", packageSize: validZip.Length, checksumSize: Encoding.UTF8.GetByteCount(checksumBody));
            var stageRoot = Directory.CreateDirectory(Path.Combine(_tempRoot, "stage1")).FullName;
            var calls = new List<string>();

            using var handler = new StubHandler((req, _) =>
            {
                var uri = req.RequestUri!;
                calls.Add($"{uri.Host}{uri.AbsolutePath}");

                if (uri.AbsolutePath.EndsWith("/latest.json", StringComparison.Ordinal))
                    return Task.FromResult(TextResponse(HttpStatusCode.NotFound, "missing"));
                if (uri.Host == "m1.example" && uri.AbsolutePath.Contains("api.github.com", StringComparison.Ordinal))
                    return Task.FromResult(TextResponse(HttpStatusCode.OK, releaseBody, "application/json"));
                if (uri.Host == "m1.example" && uri.AbsolutePath.EndsWith(".sha256", StringComparison.Ordinal))
                    return Task.FromResult(TextResponse(HttpStatusCode.OK, "<html>rate limit</html>", "text/html"));
                if (uri.Host == "m2.example" && uri.AbsolutePath.EndsWith(".sha256", StringComparison.Ordinal))
                    return Task.FromResult(TextResponse(HttpStatusCode.OK, checksumBody));
                if (uri.Host == "m2.example" && uri.AbsolutePath.EndsWith(".zip", StringComparison.Ordinal))
                    return Task.FromResult(BytesResponse(HttpStatusCode.OK, corruptZip));
                if (uri.Host == "m1.example" && uri.AbsolutePath.EndsWith(".zip", StringComparison.Ordinal))
                    return Task.FromResult(BytesResponse(HttpStatusCode.BadGateway, []));
                if (uri.Host == "github.com" && uri.AbsolutePath.EndsWith(".zip", StringComparison.Ordinal))
                {
                    var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                    redirect.Headers.Location = new Uri($"https://release-assets.githubusercontent.com/{PackageName}");
                    return Task.FromResult(redirect);
                }
                if (uri.Host == "release-assets.githubusercontent.com")
                    return Task.FromResult(BytesResponse(HttpStatusCode.OK, validZip));

                throw new InvalidOperationException($"Unexpected URI: {uri}");
            });
            using var client = new HttpClient(handler);
            var service = new AppUpdateService(Repository, "0.1.0", opts, client, () => "auto", () => ("stage1", stageRoot));

            var info = await service.PrepareAsync();
            Assert.True(info.Available);
            Assert.Equal("0.2.0", info.LatestVersion);
            Assert.False(info.UsedMirror);
            Assert.Equal("GitHub 直连", info.SourceName);
            Assert.Equal(validZip, File.ReadAllBytes(Path.Combine(stageRoot, "update.zip")));
            Assert.Contains(calls, c => c.EndsWith("/latest.json", StringComparison.Ordinal));
            Assert.Contains(calls, c => c.Contains("release-assets.githubusercontent.com", StringComparison.Ordinal));
        }

        [Fact]
        public async Task CheckAsync_UsesLatestJsonManifestDirectlyWhenAvailableAndHandlesDirectMode()
        {
            var mirrors = new[]
            {
                new AppUpdateMirrorEndpoint("m1", "Mirror 1", "", "https://m1.example/", true, true),
            };
            var opts = new AppUpdateOptions
            {
                AppName = _options.AppName,
                ExeName = _options.ExeName,
                MainAssemblyDllName = _options.MainAssemblyDllName,
                WorkerFiles = _options.WorkerFiles,
                WorkerArgument = _options.WorkerArgument,
                UpdateMutex = _options.UpdateMutex,
                SingleInstanceMutex = _options.SingleInstanceMutex,
                ReadyEventPrefix = _options.ReadyEventPrefix,
                StagePrefix = _options.StagePrefix,
                PackageFileNamePrefix = PackagePrefix,
                EnableLatestJsonManifest = true,
                Mirrors = mirrors
            };

            var sha = new string('C', 64);
            var calls = new List<string>();
            using var handler = new StubHandler((req, _) =>
            {
                calls.Add(req.RequestUri!.Host);
                if (req.RequestUri.Host == "github.com" && req.RequestUri.AbsolutePath.EndsWith("/latest.json", StringComparison.Ordinal))
                    return Task.FromResult(TextResponse(HttpStatusCode.OK, LatestManifestJson("0.2.0", sha), "application/json"));
                throw new InvalidOperationException($"Unexpected URI: {req.RequestUri}");
            });
            using var client = new HttpClient(handler);
            var service = new AppUpdateService(Repository, "0.1.0", opts, client, () => "direct");

            var info = await service.CheckAsync();
            Assert.True(info.Available);
            Assert.Equal("0.2.0", info.LatestVersion);
            Assert.False(info.UsedMirror);
            Assert.Equal(["github.com"], calls);
        }

        [Fact]
        public async Task CheckAndPrepare_PreferMirrorFalse_FallsBackFromDirectToMirror()
        {
            var mirrors = new[]
            {
                new AppUpdateMirrorEndpoint("m1", "Mirror 1", "", "https://m1.example/", true, true),
            };
            var opts = new AppUpdateOptions
            {
                AppName = _options.AppName,
                ExeName = _options.ExeName,
                MainAssemblyDllName = _options.MainAssemblyDllName,
                WorkerFiles = _options.WorkerFiles,
                WorkerArgument = _options.WorkerArgument,
                UpdateMutex = _options.UpdateMutex,
                SingleInstanceMutex = _options.SingleInstanceMutex,
                ReadyEventPrefix = _options.ReadyEventPrefix,
                StagePrefix = _options.StagePrefix,
                PackageFileNamePrefix = PackagePrefix,
                ProtectedTopLevelNames = _options.ProtectedTopLevelNames,
                EnableLatestJsonManifest = false,
                Mirrors = mirrors
            };

            using var archive = CreateArchiveWith();
            var validZip = archive.ToArray();
            var validHex = Convert.ToHexString(SHA256.HashData(validZip));
            var checksumBody = $"{validHex}  {PackageName}\n";
            var releaseBody = ReleaseJson("v0.2.0", packageSize: validZip.Length, checksumSize: Encoding.UTF8.GetByteCount(checksumBody));
            var stageRoot = Directory.CreateDirectory(Path.Combine(_tempRoot, "stage-direct-fallback")).FullName;
            var calls = new List<string>();

            using var handler = new StubHandler((req, _) =>
            {
                var uri = req.RequestUri!;
                calls.Add($"{uri.Host}{uri.AbsolutePath}");

                if (uri.Host == "api.github.com")
                    return Task.FromResult(TextResponse(HttpStatusCode.TooManyRequests, "rate limited"));
                if (uri.Host == "m1.example" && uri.AbsolutePath.Contains("api.github.com", StringComparison.Ordinal))
                    return Task.FromResult(TextResponse(HttpStatusCode.OK, releaseBody, "application/json"));
                if (uri.Host == "github.com" && uri.AbsolutePath.EndsWith(".sha256", StringComparison.Ordinal))
                    return Task.FromResult(TextResponse(HttpStatusCode.ServiceUnavailable, "down"));
                if (uri.Host == "m1.example" && uri.AbsolutePath.EndsWith(".sha256", StringComparison.Ordinal))
                    return Task.FromResult(TextResponse(HttpStatusCode.OK, checksumBody));
                if (uri.Host == "github.com" && uri.AbsolutePath.EndsWith(".zip", StringComparison.Ordinal))
                    return Task.FromResult(BytesResponse(HttpStatusCode.BadGateway, []));
                if (uri.Host == "m1.example" && uri.AbsolutePath.EndsWith(".zip", StringComparison.Ordinal))
                    return Task.FromResult(BytesResponse(HttpStatusCode.OK, validZip));

                throw new InvalidOperationException($"Unexpected URI: {uri}");
            });
            using var client = new HttpClient(handler);
            var service = new AppUpdateService(Repository, "0.1.0", opts, client, () => "direct", () => ("stage-df", stageRoot));

            var checkedInfo = await service.CheckAsync(preferMirror: false);
            Assert.True(checkedInfo.Available);
            Assert.True(checkedInfo.UsedMirror);
            Assert.Equal("Mirror 1", checkedInfo.SourceName);
            Assert.StartsWith("api.github.com", calls[0], StringComparison.Ordinal);
            Assert.StartsWith("m1.example", calls[1], StringComparison.Ordinal);

            var preparedInfo = await service.PrepareAsync(preferMirror: false);
            Assert.True(preparedInfo.Available);
            Assert.True(preparedInfo.UsedMirror);
            Assert.Equal("Mirror 1", preparedInfo.SourceName);
            Assert.Equal(validZip, File.ReadAllBytes(Path.Combine(stageRoot, "update.zip")));

            // Verify mirrorMode="direct" (without preferMirror override) stays direct-only and fails immediately.
            calls.Clear();
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.CheckAsync());
            Assert.Single(calls);
            Assert.StartsWith("api.github.com", calls[0], StringComparison.Ordinal);
        }

        [Fact]
        public void TryRunWorker_IgnoresUnrelatedArgsAndHandlesInvalidInvocation()
        {
            Assert.False(AppUpdateService.TryRunWorker([], _options));
            Assert.False(AppUpdateService.TryRunWorker(["--other"], _options));
            Assert.True(AppUpdateService.TryRunWorker([_options.WorkerArgument, "bad"], _options));
            Assert.False(AppUpdateService.IsUpdating(_options));
        }

        private static MemoryStream CreateArchiveWith(string extraEntry = null)
        {
            var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var name in new[]
                {
                    "SampleLauncher.exe",
                    "SampleLauncher.dll",
                    "LauncherKit.Core.dll",
                    "SampleLauncher.deps.json",
                    "SampleLauncher.runtimeconfig.json",
                    "wwwroot/index.html",
                    extraEntry
                })
                {
                    if (name == null) continue;
                    using var entry = zip.CreateEntry(name).Open();
                    entry.WriteByte(0x42);
                }
            }
            stream.Position = 0;
            return stream;
        }

        private static string LatestManifestJson(string version, string sha, string packageName = null) =>
            JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                version,
                tag = $"v{version}",
                publishedAtUtc = "2026-12-26T00:00:00Z",
                packageName = packageName ?? $"{PackagePrefix}-{version}-win-x64-update.zip",
                packageSize = 2048,
                packageSha256 = sha,
                checksumName = $"{PackagePrefix}-{version}-win-x64-update.zip.sha256"
            });

        private static string ReleaseJson(
            string tag,
            bool preRelease = false,
            string owner = "Owner",
            long packageSize = 1024,
            long checksumSize = 106) =>
            JsonSerializer.Serialize(new
            {
                tag_name = tag,
                draft = false,
                prerelease = preRelease,
                published_at = "2026-12-26T00:00:00Z",
                assets = new[]
                {
                    new { name = PackageName, browser_download_url = $"https://github.com/{owner}/{PackagePrefix}/releases/download/{tag}/{PackageName}", size = packageSize },
                    new { name = PackageName + ".sha256", browser_download_url = $"https://github.com/{owner}/{PackagePrefix}/releases/download/{tag}/{PackageName}.sha256", size = checksumSize }
                }
            });

        private static HttpResponseMessage TextResponse(HttpStatusCode status, string body, string mediaType = "text/plain") =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

        private static HttpResponseMessage BytesResponse(HttpStatusCode status, byte[] bytes)
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentLength = bytes.Length;
            return new HttpResponseMessage(status) { Content = content };
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

            public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
            {
                _handler = handler;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                _handler(request, cancellationToken);
        }

        private static void WriteFile(string root, string relative, string value)
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, value);
        }

        private static void WriteManifest(string root, params (string Path, string Content)[] files) =>
            WriteFile(root, "Resources/ReleaseManifest.json", JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                files = files.Select(file => new { path = file.Path, sha256 = Hash(file.Content) })
            }));

        private static string Hash(string value) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }
}
