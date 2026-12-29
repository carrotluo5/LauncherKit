using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LauncherKit.Core.IO;

namespace LauncherKit.Core.Bilibili
{
    public static class BilibiliCacheSafety
    {
        public const long MaxDbBytes = 4L * 1024 * 1024;
        public const long MaxFileBytes = 4L * 1024 * 1024;

        public static readonly Regex CacheDirRegex = new(
            @"\Agamecache_[0-9]{1,12}\z",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        public static readonly IReadOnlySet<string> ExcludedDirNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "BLWebBrowser",
                "GPUCache",
                "Code Cache",
                "ShaderCache",
                "DawnCache",
                "Crashpad",
                "logs",
                "BiLiSDKLog"
            };

        public static readonly IReadOnlySet<string> AllowedAvatarExtensions =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".ico"
            };

        public static readonly IReadOnlyList<string> IgnoredSuffixes =
        [
            ".db-journal", ".tmp", ".lock", ".log"
        ];

        public static bool IsValidCacheDirName(string name) =>
            !string.IsNullOrEmpty(name) && CacheDirRegex.IsMatch(name);

        public static bool IsIgnoredFile(string fileName) =>
            !string.IsNullOrEmpty(fileName) &&
            IgnoredSuffixes.Any(suffix => fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

        public static bool IsAllowedAvatarFile(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) || IsIgnoredFile(fileName))
                return false;
            return AllowedAvatarExtensions.Contains(Path.GetExtension(fileName));
        }

        public static bool IsSafeRelativePath(string relativePath, long fileLength, int maxSegments = 3)
        {
            if (string.IsNullOrWhiteSpace(relativePath) || fileLength <= 0 || fileLength > MaxFileBytes)
                return false;
            if (Path.IsPathRooted(relativePath))
                return false;

            var normalized = relativePath.Replace('\\', '/').TrimStart('/');
            if (normalized.Length == 0 || normalized.Length > 240)
                return false;

            var segments = normalized.Split('/');
            if (segments.Length == 0 || segments.Length > maxSegments)
                return false;

            for (var i = 0; i < segments.Length; i++)
            {
                var segment = segments[i];
                if (segment.Length == 0 || segment is "." or ".." ||
                    segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return false;
                if (i < segments.Length - 1 && ExcludedDirNames.Contains(segment))
                    return false;
            }

            return !IsIgnoredFile(segments[^1]);
        }

        public static string ComputeUidHash(string rawUid)
        {
            if (string.IsNullOrWhiteSpace(rawUid))
                return "";
            var bytes = Encoding.UTF8.GetBytes(rawUid.Trim());
            var digest = SHA256.HashData(bytes);
            return Convert.ToHexString(digest)[..16];
        }

        public static string ReadIniValue(string path, string targetSection, string targetKey)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || AtomicFileOps.IsReparsePoint(path))
                return "";
            try
            {
                var section = "";
                foreach (var rawLine in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#')) continue;
                    if (line.StartsWith('[') && line.EndsWith(']'))
                    {
                        section = line[1..^1].Trim();
                        continue;
                    }
                    if (!string.Equals(section, targetSection, StringComparison.OrdinalIgnoreCase)) continue;
                    var eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = line[..eq].Trim();
                    if (string.Equals(key, targetKey, StringComparison.OrdinalIgnoreCase))
                        return line[(eq + 1)..].Trim();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
            return "";
        }
    }
}
