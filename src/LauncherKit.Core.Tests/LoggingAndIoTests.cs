using System;
using System.Collections.Generic;
using System.IO;
using LauncherKit.Core.IO;
using LauncherKit.Core.Logging;
using Xunit;

namespace LauncherKit.Core.Tests
{
    public sealed class LoggingAndIoTests : IDisposable
    {
        private readonly string _tempRoot;

        public LoggingAndIoTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "launcherkit-io-log-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        public void Dispose()
        {
            AtomicFileOps.TryDeleteDirectory(_tempRoot);
        }

        [Fact]
        public void RollingLogBuffer_HandlesRingCapMultilineTailErrorStackClearAndBakRotation()
        {
            var logPath = Path.Combine(_tempRoot, "logs", "app.log");
            var events = 0;
            var buffer = new RollingLogBuffer(() => logPath, maxMemoryEntries: 10, maxFileBytes: 1024);
            buffer.Logged += () => events++;

            for (var i = 0; i <= 12; i++)
                buffer.Log($"entry-{i}");

            var all = buffer.GetAll().Split(Environment.NewLine);
            Assert.Equal(10, all.Length);
            Assert.EndsWith("[INFO] entry-3", all[0]);
            Assert.EndsWith("[INFO] entry-12", all[^1]);
            Assert.Equal(13, events);

            buffer.LogWarn("warn-msg");
            buffer.LogError(new InvalidOperationException("boom"), "Ctx");
            var recent = buffer.GetRecent(2);
            Assert.Contains("[WARN] warn-msg", recent);
            Assert.Contains("[ERROR] Ctx: boom", recent);
            Assert.DoesNotContain("InvalidOperationException", recent);
            Assert.Contains("InvalidOperationException", File.ReadAllText(logPath));

            buffer.Log("header\r\nline1\nline2");
            Assert.Equal("line1" + Environment.NewLine + "line2", buffer.GetRecent(2));
            Assert.Equal("", buffer.GetRecent(0));

            for (var i = 0; i < 40; i++)
                buffer.Log(new string('X', 80));
            Assert.True(File.Exists(logPath + ".bak"));

            buffer.Clear();
            Assert.Equal("", buffer.GetAll());
            Assert.Equal("", File.ReadAllText(logPath));
        }

        [Fact]
        public void AtomicFileOps_EnforcesOptionalMaxBytesAndEnumeratesSafely()
        {
            var srcDir = Path.Combine(_tempRoot, "src");
            var skipDir = Path.Combine(srcDir, "SkipMe");
            var nestedDir = Path.Combine(srcDir, "a", "b");
            var tooDeepDir = Path.Combine(nestedDir, "c");
            Directory.CreateDirectory(skipDir);
            Directory.CreateDirectory(tooDeepDir);

            var rootFile = Path.Combine(srcDir, "keep.txt");
            var skipFile = Path.Combine(skipDir, "ignored.txt");
            var nestedFile = Path.Combine(nestedDir, "ok.png");
            var deepFile = Path.Combine(tooDeepDir, "deep.png");
            File.WriteAllText(rootFile, "1234567890");
            File.WriteAllText(skipFile, "skip");
            File.WriteAllText(nestedFile, "ok");
            File.WriteAllText(deepFile, "deep");

            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SkipMe" };
            var listed = AtomicFileOps.EnumerateSafeFiles(srcDir, maxDepth: 2, excluded, (rel, len) => len > 0);
            Assert.Contains("keep.txt", listed);
            Assert.Contains("a/b/ok.png", listed);
            Assert.DoesNotContain("SkipMe/ignored.txt", listed);
            Assert.DoesNotContain("a/b/c/deep.png", listed);

            var destUnlimited = Path.Combine(_tempRoot, "copy", "unlimited.txt");
            AtomicFileOps.CopyFileShared(rootFile, destUnlimited);
            Assert.Equal("1234567890", File.ReadAllText(destUnlimited));

            var destLimited = Path.Combine(_tempRoot, "copy", "limited.txt");
            Assert.Throws<InvalidDataException>(() => AtomicFileOps.CopyFileShared(rootFile, destLimited, maxBytes: 5));
        }
    }
}
