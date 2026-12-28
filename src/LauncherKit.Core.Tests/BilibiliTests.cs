using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using LauncherKit.Core.Bilibili;
using Xunit;

namespace LauncherKit.Core.Tests
{
    public sealed class BilibiliTests : IDisposable
    {
        private readonly string _tempRoot;

        public BilibiliTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "launcherkit-bili-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }

        [Fact]
        public void CacheSafety_ValidatesDirNamesFilesAndPathContainment()
        {
            Assert.True(BilibiliCacheSafety.IsValidCacheDirName("gamecache_7668"));
            Assert.True(BilibiliCacheSafety.IsValidCacheDirName("gamecache_123456789012"));
            Assert.False(BilibiliCacheSafety.IsValidCacheDirName("gamecache_"));
            Assert.False(BilibiliCacheSafety.IsValidCacheDirName("gamecache_1234567890123"));
            Assert.False(BilibiliCacheSafety.IsValidCacheDirName("../gamecache_12"));

            Assert.True(BilibiliCacheSafety.IsAllowedAvatarFile("avatar.png"));
            Assert.True(BilibiliCacheSafety.IsAllowedAvatarFile("icon.WEBP"));
            Assert.False(BilibiliCacheSafety.IsAllowedAvatarFile("notes.txt"));
            Assert.False(BilibiliCacheSafety.IsAllowedAvatarFile("avatar.png.tmp"));
            Assert.True(BilibiliCacheSafety.IsIgnoredFile("account.db-journal"));
            Assert.True(BilibiliCacheSafety.IsIgnoredFile("debug.log"));

            Assert.True(BilibiliCacheSafety.IsSafeRelativePath("cache/HeadIcon/avatar.jpg", 128));
            Assert.False(BilibiliCacheSafety.IsSafeRelativePath("../account.db", 128));
            Assert.False(BilibiliCacheSafety.IsSafeRelativePath("cache/BLWebBrowser/cookies", 128));
            Assert.False(BilibiliCacheSafety.IsSafeRelativePath("a/b/c/d.png", 128));
            Assert.False(BilibiliCacheSafety.IsSafeRelativePath("account.db", BilibiliCacheSafety.MaxFileBytes + 1));

            var sub = Path.Combine(_tempRoot, "sub", "file.txt");
            var outside = Path.Combine(_tempRoot, "..", "other", "file.txt");
            Assert.True(BilibiliCacheSafety.IsPathWithinRoot(_tempRoot, sub));
            Assert.False(BilibiliCacheSafety.IsPathWithinRoot(_tempRoot, outside));
            Assert.False(BilibiliCacheSafety.IsReparsePoint(_tempRoot));

            var ini = Path.Combine(_tempRoot, "Config.ini");
            File.WriteAllText(ini, "[AGREEMENT]\nlastuid=12345\n[OTHER]\nflag=true\n", Encoding.UTF8);
            Assert.Equal("12345", BilibiliCacheSafety.ReadIniValue(ini, "agreement", "lastuid"));
            Assert.Equal("", BilibiliCacheSafety.ReadIniValue(ini, "agreement", "missing"));
        }

        [Fact]
        public void SqliteAccountReader_CountsAndReadsRedactedRowsWithoutLeakingSecretsOrRawUids()
        {
            var dbPath = Path.Combine(_tempRoot, "account.db");
            File.WriteAllBytes(dbPath, BuildSyntheticAccountDb(
                (123456789L, 1798443953678L, "UserAlpha", "SUPER_SECRET_KEY_A", "1001"),
                (987654321L, 1798440000L, "UserBeta", "", "1001")));

            Assert.True(BilibiliSqliteAccountReader.TryCountRows(dbPath, out var count, out var hasWal));
            Assert.Equal(2, count);
            Assert.False(hasWal);

            Assert.True(BilibiliSqliteAccountReader.TryReadAccounts(dbPath, out var rows, out var hasWal2));
            Assert.False(hasWal2);
            Assert.Equal(2, rows.Count);

            Assert.Equal(BilibiliCacheSafety.ComputeUidHash("123456789"), rows[0].UidHash);
            Assert.Equal("UserAlpha", rows[0].Nickname);
            Assert.Equal(1798443953L, rows[0].LoginTimestampSeconds);
            Assert.True(rows[0].HasAccessKey);
            Assert.Equal("1001", rows[0].GameId);

            Assert.Equal(BilibiliCacheSafety.ComputeUidHash("987654321"), rows[1].UidHash);
            Assert.Equal("UserBeta", rows[1].Nickname);
            Assert.Equal(1798440000L, rows[1].LoginTimestampSeconds);
            Assert.False(rows[1].HasAccessKey);

            var serialized = JsonSerializer.Serialize(rows);
            Assert.DoesNotContain("SUPER_SECRET_KEY_A", serialized);
            Assert.DoesNotContain("123456789", serialized);
            Assert.DoesNotContain("987654321", serialized);
        }

        [Fact]
        public void SqliteAccountReader_HandlesInteriorPagesWalOverflowAndCorruptFiles()
        {
            var interiorPath = Path.Combine(_tempRoot, "interior.db");
            File.WriteAllBytes(interiorPath, CreateUserInfoInteriorDb(leftRows: 2, rightRows: 3));
            Assert.True(BilibiliSqliteAccountReader.TryCountRows(interiorPath, out var interiorCount, out _));
            Assert.Equal(5, interiorCount);

            var walPath = Path.Combine(_tempRoot, "wal.db");
            File.WriteAllBytes(walPath, BuildSyntheticAccountDb(walMode: true));
            File.WriteAllBytes(walPath + "-wal", new byte[64]);
            Assert.True(BilibiliSqliteAccountReader.TryCountRows(walPath, out var walCount, out var hasWal));
            Assert.Equal(0, walCount);
            Assert.True(hasWal);

            // Overflow page test: long access_key pushes payload across overflow page chain.
            var overflowPath = Path.Combine(_tempRoot, "overflow.db");
            var longSecret = new string('S', 5000);
            File.WriteAllBytes(overflowPath, BuildSyntheticAccountDbWithOverflow(555666L, 1700000000L, "OverflowUser", longSecret, "2002"));
            Assert.True(BilibiliSqliteAccountReader.TryReadAccounts(overflowPath, out var overflowRows, out _));
            var row = Assert.Single(overflowRows);
            Assert.Equal(BilibiliCacheSafety.ComputeUidHash("555666"), row.UidHash);
            Assert.Equal("OverflowUser", row.Nickname);
            Assert.True(row.HasAccessKey);
            Assert.Equal("2002", row.GameId);
            Assert.DoesNotContain("SSSS", JsonSerializer.Serialize(row));

            var corruptPath = Path.Combine(_tempRoot, "corrupt.db");
            File.WriteAllBytes(corruptPath, Enumerable.Repeat((byte)0xAB, 4096).ToArray());
            Assert.False(BilibiliSqliteAccountReader.TryCountRows(corruptPath, out _, out _));
            Assert.False(BilibiliSqliteAccountReader.TryReadAccounts(corruptPath, out _, out _));
        }

        [Fact]
        public void CacheSafety_CopiesAndReplacesDirectoriesAtomically()
        {
            var srcDir = Path.Combine(_tempRoot, "src");
            var stageDir = Path.Combine(_tempRoot, "stage");
            var destDir = Path.Combine(_tempRoot, "dest");
            Directory.CreateDirectory(srcDir);
            Directory.CreateDirectory(stageDir);
            Directory.CreateDirectory(destDir);

            var srcFile = Path.Combine(srcDir, "a.bin");
            var copiedFile = Path.Combine(stageDir, "a.bin");
            File.WriteAllText(srcFile, "hello");
            File.WriteAllText(Path.Combine(destDir, "old.txt"), "old");

            BilibiliCacheSafety.CopyFileShared(srcFile, copiedFile, writeThrough: true);
            Assert.Equal(BilibiliCacheSafety.ComputeSha256(srcFile), BilibiliCacheSafety.ComputeSha256(copiedFile));

            BilibiliCacheSafety.ReplaceDirectoryAtomic(stageDir, destDir);
            Assert.True(File.Exists(Path.Combine(destDir, "a.bin")));
            Assert.False(File.Exists(Path.Combine(destDir, "old.txt")));
            Assert.False(Directory.Exists(stageDir));
        }

        private static byte[] EncodeVarint(long value)
        {
            var buf = new List<byte>();
            var v = (ulong)value;
            buf.Add((byte)(v & 0x7F));
            v >>= 7;
            while (v > 0)
            {
                buf.Add((byte)((v & 0x7F) | 0x80));
                v >>= 7;
            }
            buf.Reverse();
            return buf.ToArray();
        }

        private static byte[] BuildRecord(params object[] values)
        {
            var header = new List<byte>();
            var body = new List<byte>();
            foreach (var v in values)
            {
                switch (v)
                {
                    case null:
                        header.AddRange(EncodeVarint(0));
                        break;
                    case int i:
                        header.AddRange(EncodeVarint(4));
                        body.Add((byte)((i >> 24) & 0xFF));
                        body.Add((byte)((i >> 16) & 0xFF));
                        body.Add((byte)((i >> 8) & 0xFF));
                        body.Add((byte)(i & 0xFF));
                        break;
                    case long l:
                        header.AddRange(EncodeVarint(6));
                        for (var shift = 56; shift >= 0; shift -= 8)
                            body.Add((byte)((l >> shift) & 0xFF));
                        break;
                    case string s:
                        var utf8 = Encoding.UTF8.GetBytes(s);
                        header.AddRange(EncodeVarint(13 + 2L * utf8.Length));
                        body.AddRange(utf8);
                        break;
                    default:
                        throw new NotSupportedException(v.GetType().Name);
                }
            }

            var headerSize = header.Count + 1;
            if (headerSize + 1 > 127)
                headerSize = header.Count + EncodeVarint(header.Count + 2).Length;

            var result = new List<byte>();
            result.AddRange(EncodeVarint(headerSize));
            result.AddRange(header);
            result.AddRange(body);
            return result.ToArray();
        }

        private static byte[] BuildSyntheticAccountDb(params (long Uid, long Ts, string Uname, string AccessKey, string GameId)[] accounts) =>
            BuildSyntheticAccountDb(walMode: false, accounts);

        private static byte[] BuildSyntheticAccountDb(
            bool walMode,
            params (long Uid, long Ts, string Uname, string AccessKey, string GameId)[] accounts)
        {
            const int pageSize = 4096;
            var schemaCell = BuildRecord("table", "user_info", "user_info", 2, "CREATE TABLE user_info (...)");
            var page1 = BuildLeafTablePage(1, pageSize, new[] { (1L, schemaCell) });
            WriteSqliteHeader(page1, pageSize, pageCount: 2, walMode);

            var cells = accounts
                .Select((a, idx) => ((long)(idx + 1), BuildRecord(a.Uid, "", a.Ts, a.Uname, a.AccessKey, "", "", a.GameId)))
                .ToList();
            var page2 = BuildLeafTablePage(2, pageSize, cells);

            var db = new byte[pageSize * 2];
            Buffer.BlockCopy(page1, 0, db, 0, pageSize);
            Buffer.BlockCopy(page2, 0, db, pageSize, pageSize);
            return db;
        }

        private static byte[] BuildSyntheticAccountDbWithOverflow(long uid, long ts, string uname, string accessKey, string gameId)
        {
            const int pageSize = 4096;
            var payload = BuildRecord(uid, "", ts, uname, accessKey, "", "", gameId);
            var usableSize = pageSize;
            var maxLocal = usableSize - 35;
            var minLocal = (usableSize - 12) * 32 / 255 - 23;
            var k = minLocal + (payload.Length - minLocal) % (usableSize - 4);
            var localSize = k <= maxLocal ? k : minLocal;

            var page1 = BuildLeafTablePage(1, pageSize, new[] { (1L, BuildRecord("table", "user_info", "user_info", 2, "CREATE TABLE user_info (...)")) });
            WriteSqliteHeader(page1, pageSize, pageCount: 3, walMode: false);

            var page2 = new byte[pageSize];
            page2[0] = 0x0D;
            var pLen = EncodeVarint(payload.Length);
            var rId = EncodeVarint(1);
            var cellSize = pLen.Length + rId.Length + localSize + 4;
            var cellOffset = pageSize - cellSize;
            var w = cellOffset;
            Buffer.BlockCopy(pLen, 0, page2, w, pLen.Length); w += pLen.Length;
            Buffer.BlockCopy(rId, 0, page2, w, rId.Length); w += rId.Length;
            Buffer.BlockCopy(payload, 0, page2, w, localSize); w += localSize;
            WriteUInt32BE(page2, w, 3); // overflow page 3
            WriteUInt16BE(page2, 3, 1);
            WriteUInt16BE(page2, 5, cellOffset);
            WriteUInt16BE(page2, 8, cellOffset);

            var page3 = new byte[pageSize];
            WriteUInt32BE(page3, 0, 0); // end of overflow chain
            Buffer.BlockCopy(payload, localSize, page3, 4, payload.Length - localSize);

            var db = new byte[pageSize * 3];
            Buffer.BlockCopy(page1, 0, db, 0, pageSize);
            Buffer.BlockCopy(page2, 0, db, pageSize, pageSize);
            Buffer.BlockCopy(page3, 0, db, pageSize * 2, pageSize);
            return db;
        }

        private static byte[] CreateUserInfoInteriorDb(int leftRows, int rightRows)
        {
            const int pageSize = 4096;
            var db = new byte[pageSize * 4];
            var page1 = BuildLeafTablePage(1, pageSize, new[] { (1L, BuildRecord("table", "user_info", "user_info", 2, "CREATE TABLE user_info (...)")) });
            WriteSqliteHeader(page1, pageSize, pageCount: 4, walMode: false);
            Buffer.BlockCopy(page1, 0, db, 0, pageSize);

            var p2 = pageSize;
            db[p2] = 0x05;
            WriteUInt16BE(db, p2 + 3, 1);
            WriteUInt32BE(db, p2 + 8, 4);
            var cellOffset = p2 + 4000;
            WriteUInt16BE(db, p2 + 12, cellOffset - p2);
            WriteUInt32BE(db, cellOffset, 3);
            db[cellOffset + 4] = 10;

            WriteMinimalLeafPage(db, pageSize * 2, leftRows);
            WriteMinimalLeafPage(db, pageSize * 3, rightRows);
            return db;
        }

        private static void WriteMinimalLeafPage(byte[] db, int pageOffset, int rowCount)
        {
            db[pageOffset] = 0x0D;
            WriteUInt16BE(db, pageOffset + 3, rowCount);
            var writePos = pageOffset + 4096;
            for (var i = 0; i < rowCount; i++)
            {
                byte[] cell = [2, (byte)(i + 1), 2, 0];
                writePos -= cell.Length;
                cell.CopyTo(db, writePos);
                WriteUInt16BE(db, pageOffset + 8 + 2 * i, writePos - pageOffset);
            }
        }

        private static byte[] BuildLeafTablePage(int pageNumber, int pageSize, IReadOnlyList<(long RowId, byte[] Payload)> cells)
        {
            var page = new byte[pageSize];
            var hdrOffset = pageNumber == 1 ? 100 : 0;
            page[hdrOffset] = 0x0D;
            var contentPtr = pageSize;
            var pointers = new List<int>(cells.Count);

            foreach (var (rowId, payload) in cells)
            {
                var pLen = EncodeVarint(payload.Length);
                var rId = EncodeVarint(rowId);
                contentPtr -= pLen.Length + rId.Length + payload.Length;
                var w = contentPtr;
                Buffer.BlockCopy(pLen, 0, page, w, pLen.Length); w += pLen.Length;
                Buffer.BlockCopy(rId, 0, page, w, rId.Length); w += rId.Length;
                Buffer.BlockCopy(payload, 0, page, w, payload.Length);
                pointers.Add(contentPtr);
            }

            WriteUInt16BE(page, hdrOffset + 3, cells.Count);
            WriteUInt16BE(page, hdrOffset + 5, contentPtr);
            for (var i = 0; i < pointers.Count; i++)
                WriteUInt16BE(page, hdrOffset + 8 + 2 * i, pointers[i]);
            return page;
        }

        private static void WriteSqliteHeader(byte[] db, int pageSize, int pageCount, bool walMode)
        {
            Encoding.ASCII.GetBytes("SQLite format 3\0").CopyTo(db, 0);
            WriteUInt16BE(db, 16, pageSize);
            db[18] = walMode ? (byte)2 : (byte)1;
            db[19] = walMode ? (byte)2 : (byte)1;
            WriteUInt32BE(db, 28, (uint)pageCount);
        }

        private static void WriteUInt16BE(byte[] buf, int offset, int value)
        {
            buf[offset] = (byte)((value >> 8) & 0xFF);
            buf[offset + 1] = (byte)(value & 0xFF);
        }

        private static void WriteUInt32BE(byte[] buf, int offset, uint value)
        {
            buf[offset] = (byte)((value >> 24) & 0xFF);
            buf[offset + 1] = (byte)((value >> 16) & 0xFF);
            buf[offset + 2] = (byte)((value >> 8) & 0xFF);
            buf[offset + 3] = (byte)(value & 0xFF);
        }
    }
}
