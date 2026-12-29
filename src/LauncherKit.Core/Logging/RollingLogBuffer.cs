using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LauncherKit.Core.Logging
{
    public sealed class RollingLogBuffer
    {
        private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
        private readonly Func<string> _logFilePathProvider;
        private readonly int _maxMemoryEntries;
        private readonly long _maxFileBytes;
        private readonly object _ringLock = new();
        private readonly object _fileLock = new();
        private readonly Queue<string> _entries;

        public event Action Logged;

        public RollingLogBuffer(
            Func<string> logFilePathProvider,
            int maxMemoryEntries = 1000,
            long maxFileBytes = 5L * 1024 * 1024)
        {
            _logFilePathProvider = logFilePathProvider ?? throw new ArgumentNullException(nameof(logFilePathProvider));
            _maxMemoryEntries = Math.Max(1, maxMemoryEntries);
            _maxFileBytes = Math.Max(1024, maxFileBytes);
            _entries = new Queue<string>(_maxMemoryEntries);
        }

        public void Log(string message) => WriteEntry("INFO", message, fullLine: null);

        public void LogWarn(string message) => WriteEntry("WARN", message, fullLine: null);

        public void LogError(Exception ex, string context = null)
        {
            var detail = ex == null ? "null" : ex.Message;
            var header = string.IsNullOrWhiteSpace(context) ? detail : $"{context}: {detail}";
            var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            var summary = $"{timestamp} [ERROR] {header}";
            var diskLine = ex == null ? summary : $"{summary}{Environment.NewLine}{ex}";
            WriteFormatted(summary, diskLine);
        }

        public string GetAll() => GetRecent(_maxMemoryEntries);

        public string GetRecent(int maxLines)
        {
            if (maxLines <= 0) return "";
            maxLines = Math.Min(maxLines, _maxMemoryEntries);

            string[] snapshot;
            lock (_ringLock)
            {
                snapshot = _entries.ToArray();
            }

            if (snapshot.Length > 0)
            {
                var lines = snapshot.TakeLast(maxLines)
                    .SelectMany(entry => entry.Split(["\r\n", "\n"], StringSplitOptions.None));
                return string.Join(Environment.NewLine, lines.TakeLast(maxLines));
            }

            try
            {
                var path = _logFilePathProvider();
                return File.Exists(path)
                    ? string.Join(Environment.NewLine, File.ReadLines(path, Encoding.UTF8).TakeLast(maxLines))
                    : "";
            }
            catch
            {
                return "";
            }
        }

        public void Clear()
        {
            lock (_ringLock)
            {
                _entries.Clear();
            }

            lock (_fileLock)
            {
                try
                {
                    var path = _logFilePathProvider();
                    if (File.Exists(path))
                        File.WriteAllText(path, "", Utf8NoBom);
                }
                catch
                {
                    // Ignore log file lock errors on clear.
                }
            }
        }

        private void WriteEntry(string level, string message, string fullLine)
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";
            WriteFormatted(line, fullLine ?? line);
        }

        private void WriteFormatted(string ringLine, string diskLine)
        {
            lock (_ringLock)
            {
                if (_entries.Count >= _maxMemoryEntries)
                    _entries.Dequeue();
                _entries.Enqueue(ringLine);
            }

            WriteToFile(diskLine);
            NotifyLogged();
        }

        private void WriteToFile(string line)
        {
            try
            {
                lock (_fileLock)
                {
                    var path = _logFilePathProvider();
                    if (string.IsNullOrWhiteSpace(path)) return;
                    var dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);
                    if (File.Exists(path) && new FileInfo(path).Length >= _maxFileBytes)
                    {
                        var backup = path + ".bak";
                        if (File.Exists(backup)) File.Delete(backup);
                        File.Move(path, backup);
                    }
                    File.AppendAllText(path, line + Environment.NewLine, Utf8NoBom);
                }
            }
            catch
            {
                // Logging must never crash launcher operations.
            }
        }

        private void NotifyLogged()
        {
            var handlers = Logged;
            if (handlers == null) return;

            foreach (Action handler in handlers.GetInvocationList())
            {
                try { handler(); }
                catch { }
            }
        }
    }
}
