using System;
using System.Collections.Generic;
using System.Linq;

namespace LauncherKit.Core.Updates
{
    public sealed class AppUpdateOptions
    {
        public string AppName { get; init; } = "";
        public string ExeName { get; init; } = "";
        public string MainAssemblyDllName { get; init; } = "";
        public IReadOnlyList<string> WorkerFiles { get; init; } = Array.Empty<string>();
        public string WorkerArgument { get; init; } = "";
        public string UpdateMutex { get; init; } = "";
        public string SingleInstanceMutex { get; init; } = "";
        public string ReadyEventPrefix { get; init; } = "";
        public string StagePrefix { get; init; } = "";
        public string PackageFileNamePrefix { get; init; } = "";
        public IReadOnlySet<string> ProtectedTopLevelNames { get; init; } =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public IReadOnlySet<string> AllowedTopLevelDirectories { get; init; } =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Lib", "Resources", "runtimes", "wwwroot" };
        public bool EnableLatestJsonManifest { get; init; } = true;
        public bool RequireReleaseManifest { get; init; }
        public string LegacyCleanupMarker { get; init; }
        public Version LegacyCleanupMinVersion { get; init; }
        public IReadOnlyDictionary<string, string> LegacyReleaseFiles { get; init; }
        public string FallbackLogDirectory { get; init; }
        public Action<string> LogInfo { get; init; }
        public Action<Exception, string> LogError { get; init; }
        public IReadOnlyList<AppUpdateMirrorEndpoint> Mirrors { get; init; }

        public string EffectivePackagePrefix =>
            string.IsNullOrWhiteSpace(PackageFileNamePrefix) ? AppName : PackageFileNamePrefix.Trim();

        public IReadOnlyList<string> GetEffectiveWorkerFiles()
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string name)
            {
                if (!string.IsNullOrWhiteSpace(name) && seen.Add(name.Trim()))
                    list.Add(name.Trim());
            }

            Add(ExeName);
            Add(MainAssemblyDllName);
            if (WorkerFiles != null)
            {
                foreach (var file in WorkerFiles)
                    Add(file);
            }
            Add("LauncherKit.Core.dll");
            return list;
        }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(AppName))
                throw new ArgumentException("AppName is required.", nameof(AppName));
            if (string.IsNullOrWhiteSpace(ExeName))
                throw new ArgumentException("ExeName is required.", nameof(ExeName));
            if (string.IsNullOrWhiteSpace(MainAssemblyDllName))
                throw new ArgumentException("MainAssemblyDllName is required.", nameof(MainAssemblyDllName));
            if (string.IsNullOrWhiteSpace(WorkerArgument))
                throw new ArgumentException("WorkerArgument is required.", nameof(WorkerArgument));
            if (string.IsNullOrWhiteSpace(UpdateMutex))
                throw new ArgumentException("UpdateMutex is required.", nameof(UpdateMutex));
            if (string.IsNullOrWhiteSpace(SingleInstanceMutex))
                throw new ArgumentException("SingleInstanceMutex is required.", nameof(SingleInstanceMutex));
            if (string.IsNullOrWhiteSpace(ReadyEventPrefix))
                throw new ArgumentException("ReadyEventPrefix is required.", nameof(ReadyEventPrefix));
            if (string.IsNullOrWhiteSpace(StagePrefix))
                throw new ArgumentException("StagePrefix is required.", nameof(StagePrefix));
            if (GetEffectiveWorkerFiles().Count == 0)
                throw new ArgumentException("WorkerFiles must not be empty.", nameof(WorkerFiles));
        }
    }
}
