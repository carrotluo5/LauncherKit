using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace LauncherKit.Core.Updates
{
    public sealed partial class AppUpdateService
    {
        private const long UpdateLogLimit = 5 * 1024 * 1024;

        public void CompleteSuccessfulStartup()
        {
            try
            {
                var installation = GetInstallationDirectory(_options);
                RecoverCompletedStages(installation, _options);

                if (string.IsNullOrWhiteSpace(_options.LegacyCleanupMarker) ||
                    _options.LegacyCleanupMinVersion == null ||
                    _options.LegacyReleaseFiles == null ||
                    _options.LegacyReleaseFiles.Count == 0 ||
                    _currentVersion <= _options.LegacyCleanupMinVersion)
                    return;

                var marker = Path.Combine(installation, _options.LegacyCleanupMarker);
                EnsureUnlinked(marker);
                if (File.Exists(marker))
                    return;

                var manifest = ReadInstalledManifest(installation, _options);
                if (manifest == null)
                    return;

                var retired = RetireLegacyAssets(
                    installation,
                    manifest,
                    _options.LegacyReleaseFiles,
                    _options,
                    out var retry);
                if (!retry)
                {
                    using var markerStream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write);
                }
                if (retired > 0)
                    WriteUpdateLog(installation, $"已清理 {retired} 个旧发行版中的调试符号或 SDK 文档。", _options);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
            {
                _options.LogError?.Invoke(ex, "AppUpdateStartupMaintenance");
            }
        }

        public static int RetireLegacyAssets(
            string installation,
            IReadOnlyDictionary<string, string> currentManifest,
            IReadOnlyDictionary<string, string> legacyFiles,
            AppUpdateOptions options,
            out bool retry)
        {
            retry = false;
            var retired = 0;
            if (legacyFiles == null || currentManifest == null)
                return 0;

            foreach (var (relative, hash) in legacyFiles)
            {
                if (currentManifest.ContainsKey(relative) || !IsAllowedArchivePath(relative, directory: false, options))
                    continue;

                var path = Path.Combine(installation, relative.Replace('/', Path.DirectorySeparatorChar));
                try
                {
                    if (ChangeMatchingReleaseFile(path, hash, () => File.Delete(path)))
                        retired++;
                }
                catch (InvalidDataException)
                {
                    // A directory link or file link remains outside the migration.
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    retry = true;
                    WriteUpdateLog(installation, $"暂时无法清理旧版文件：{relative}", options, ex);
                }
            }
            return retired;
        }

        private static void RecoverCompletedStages(string installation, AppUpdateOptions options)
        {
            foreach (var stage in Directory.EnumerateDirectories(installation, options.StagePrefix + "*"))
            {
                if (!Guid.TryParseExact(Path.GetFileName(stage)[options.StagePrefix.Length..], "N", out _))
                    continue;
                try
                {
                    var completed = Path.Combine(stage, CompletedMarker);
                    EnsureUnlinked(completed);
                    if (!File.Exists(completed))
                        continue;

                    var legacyLog = Path.Combine(stage, WorkerDirectory, "logs", "app.log");
                    EnsureUnlinked(legacyLog);
                    if (File.Exists(legacyLog) && new FileInfo(legacyLog).Length <= UpdateLogLimit)
                    {
                        if (!WriteUpdateLog(
                            installation,
                            "保留旧版更新程序的诊断日志：" + Environment.NewLine + File.ReadAllText(legacyLog),
                            options))
                            continue;
                        File.Delete(legacyLog);
                    }

                    for (var attempt = 0; attempt < 8 && !TryDeleteStage(stage); attempt++)
                        Thread.Sleep(500);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    WriteUpdateLog(installation, $"暂时无法清理更新暂存目录：{Path.GetFileName(stage)}", options, ex);
                }
            }
        }

        public static bool WriteUpdateLog(
            string installation,
            string message,
            AppUpdateOptions options = null,
            Exception error = null)
        {
            var line = $"[{DateTimeOffset.UtcNow:O}] {message}" + Environment.NewLine;
            if (error != null)
                line += error + Environment.NewLine;

            if (TryWriteUpdateLog(installation, line))
                return true;

            var fallback = options?.FallbackLogDirectory;
            return !string.IsNullOrWhiteSpace(fallback) && TryWriteUpdateLog(fallback, line);
        }

        private static bool TryWriteUpdateLog(string root, string line)
        {
            if (string.IsNullOrWhiteSpace(root))
                return false;
            try
            {
                var directory = Path.Combine(root, "logs");
                var logPath = Path.Combine(directory, "update.log");
                EnsureUnlinked(logPath);
                Directory.CreateDirectory(directory);
                if (File.Exists(logPath) && new FileInfo(logPath).Length + Encoding.UTF8.GetByteCount(line) > UpdateLogLimit)
                {
                    var previous = Path.Combine(directory, "update.previous.log");
                    EnsureUnlinked(previous);
                    File.Move(logPath, previous, overwrite: true);
                }
                File.AppendAllText(logPath, line, Encoding.UTF8);
                return true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
