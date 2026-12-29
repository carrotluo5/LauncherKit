using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace LauncherKit.Core.IO
{
    public static class AtomicFileOps
    {
        public static bool IsReparsePoint(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return false;
            }
        }

        public static bool IsPathWithinRoot(string rootDir, string candidatePath)
        {
            if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(candidatePath))
                return false;
            try
            {
                var root = Path.GetFullPath(rootDir)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                var candidate = Path.GetFullPath(candidatePath);
                return candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static string ComputeSha256(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        public static void CopyFileShared(
            string source,
            string destination,
            long? maxBytes = null,
            bool writeThrough = false)
        {
            if (string.IsNullOrWhiteSpace(source))
                throw new ArgumentException("Source path is required.", nameof(source));
            if (string.IsNullOrWhiteSpace(destination))
                throw new ArgumentException("Destination path is required.", nameof(destination));
            if (IsReparsePoint(source))
                throw new InvalidDataException($"Refusing to copy reparse point: {source}");

            var options = writeThrough ? FileOptions.WriteThrough : FileOptions.None;
            using var inStream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (maxBytes.HasValue && inStream.Length > maxBytes.Value)
                throw new InvalidDataException($"File exceeds maximum allowed size ({maxBytes.Value} bytes): {source}");

            var parentDir = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(parentDir))
                Directory.CreateDirectory(parentDir);

            using var outStream = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 8192, options);
            var buffer = new byte[8192];
            long total = 0;
            int read;
            while ((read = inStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (maxBytes.HasValue && read > maxBytes.Value - total)
                    throw new InvalidDataException($"File grew beyond maximum allowed size ({maxBytes.Value} bytes): {source}");
                outStream.Write(buffer, 0, read);
                total += read;
            }
            if (writeThrough)
                outStream.Flush(flushToDisk: true);
        }

        public static void ReplaceDirectoryAtomic(string stagingDir, string destinationDir)
        {
            var rollback = destinationDir + ".previous-" + Guid.NewGuid().ToString("N");
            var existed = Directory.Exists(destinationDir);
            var preserveBackup = false;
            if (existed)
                Directory.Move(destinationDir, rollback);
            try
            {
                Directory.Move(stagingDir, destinationDir);
            }
            catch
            {
                if (existed && Directory.Exists(rollback) && !Directory.Exists(destinationDir))
                {
                    try
                    {
                        Directory.Move(rollback, destinationDir);
                    }
                    catch
                    {
                        preserveBackup = true;
                    }
                }
                else if (existed && Directory.Exists(rollback))
                {
                    preserveBackup = true;
                }
                throw;
            }
            if (existed && !preserveBackup)
                TryDeleteDirectory(rollback);
        }

        public static void TryDeleteDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        public static List<string> EnumerateSafeFiles(
            string rootDir,
            int maxDepth,
            IReadOnlySet<string> excludedDirNames,
            Func<string, long, bool> includePredicate)
        {
            var files = new List<string>();
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir) || includePredicate == null)
                return files;

            Walk(rootDir, 0);
            return files;

            void Walk(string currentDir, int depth)
            {
                if (depth > maxDepth || IsReparsePoint(currentDir))
                    return;

                foreach (var file in Directory.EnumerateFiles(currentDir))
                {
                    if (IsReparsePoint(file)) continue;
                    long length;
                    try { length = new FileInfo(file).Length; }
                    catch (IOException) { continue; }
                    var relative = Path.GetRelativePath(rootDir, file).Replace('\\', '/');
                    if (includePredicate(relative, length))
                        files.Add(relative);
                }

                if (depth == maxDepth) return;
                foreach (var child in Directory.EnumerateDirectories(currentDir))
                {
                    var name = Path.GetFileName(child);
                    if ((excludedDirNames != null && excludedDirNames.Contains(name)) || IsReparsePoint(child))
                        continue;
                    Walk(child, depth + 1);
                }
            }
        }
    }
}
