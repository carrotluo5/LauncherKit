using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LauncherKit.Core.IO;

namespace LauncherKit.Core.Bilibili
{
    public static class BilibiliSqliteAccountReader
    {
        public const int MaxSqlitePagesVisited = 1024;
        private static readonly byte[] SqliteMagic = Encoding.ASCII.GetBytes("SQLite format 3\0");

        public static bool TryCountRows(string dbPath, out int rowCount, out bool hasWalPendingData)
        {
            rowCount = 0;
            hasWalPendingData = false;

            if (!TryLoadHeaderAndRoot(dbPath, out var bytes, out var pageSize, out var usableSize, out var pageCount, out var rootPage, out hasWalPendingData))
                return false;

            var visited = new HashSet<int>();
            return TryCountTableRows(bytes, pageSize, pageCount, rootPage, visited, out rowCount);
        }

        public static bool TryReadAccounts(string dbPath, out IReadOnlyList<BilibiliAccountRow> rows, out bool hasWalPendingData)
        {
            var collected = new List<BilibiliAccountRow>();
            rows = collected;
            hasWalPendingData = false;

            if (!TryLoadHeaderAndRoot(dbPath, out var bytes, out var pageSize, out var usableSize, out var pageCount, out var rootPage, out hasWalPendingData))
                return false;

            var visited = new HashSet<int>();
            return TryReadUserInfoRows(bytes, pageSize, usableSize, pageCount, rootPage, visited, collected);
        }

        private static bool TryLoadHeaderAndRoot(
            string dbPath,
            out byte[] bytes,
            out int pageSize,
            out int usableSize,
            out int pageCount,
            out int rootPage,
            out bool hasWalPendingData)
        {
            bytes = null;
            pageSize = 0;
            usableSize = 0;
            pageCount = 0;
            rootPage = 0;
            hasWalPendingData = false;

            if (string.IsNullOrWhiteSpace(dbPath) || !File.Exists(dbPath) || AtomicFileOps.IsReparsePoint(dbPath))
                return false;

            try
            {
                using var stream = new FileStream(dbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length < 512 || stream.Length > BilibiliCacheSafety.MaxDbBytes)
                    return false;
                bytes = new byte[(int)stream.Length];
                stream.ReadExactly(bytes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }

            if (!bytes.AsSpan(0, SqliteMagic.Length).SequenceEqual(SqliteMagic))
                return false;

            var rawPageSize = ReadUInt16BE(bytes, 16);
            pageSize = rawPageSize == 1 ? 65536 : rawPageSize;
            if (pageSize < 512 || pageSize > 65536 || (pageSize & (pageSize - 1)) != 0 || bytes.Length < pageSize)
                return false;

            var walMode = bytes[18] == 2 || bytes[19] == 2;
            var walPath = dbPath + "-wal";
            if (walMode && File.Exists(walPath))
            {
                try { hasWalPendingData = new FileInfo(walPath).Length > 32; }
                catch (IOException) { hasWalPendingData = true; }
            }

            usableSize = pageSize - bytes[20];
            if (usableSize < 480 || usableSize > pageSize)
                usableSize = pageSize;

            pageCount = bytes.Length / pageSize;
            var schemaVisited = new HashSet<int>();
            return TryFindUserInfoRootPage(bytes, pageSize, usableSize, pageCount, pageNumber: 1, schemaVisited, out rootPage);
        }

        private static bool TryFindUserInfoRootPage(
            byte[] bytes,
            int pageSize,
            int usableSize,
            int pageCount,
            int pageNumber,
            HashSet<int> visited,
            out int rootPage)
        {
            rootPage = 0;
            if (pageNumber < 1 || pageNumber > pageCount || visited.Count >= MaxSqlitePagesVisited || !visited.Add(pageNumber))
                return false;

            var pageOffset = (pageNumber - 1) * pageSize;
            var pageEnd = pageOffset + pageSize;
            var hdrOffset = pageNumber == 1 ? 100 : pageOffset;
            if (hdrOffset + 8 > pageEnd)
                return false;

            var pageType = bytes[hdrOffset];
            var cellCount = ReadUInt16BE(bytes, hdrOffset + 3);
            if (pageType == 0x05)
            {
                if (hdrOffset + 12 + 2 * cellCount > pageEnd)
                    return false;
                for (var i = 0; i < cellCount; i++)
                {
                    var cellOffset = pageOffset + ReadUInt16BE(bytes, hdrOffset + 12 + 2 * i);
                    if (cellOffset < pageOffset || cellOffset + 4 > pageEnd)
                        return false;
                    var childPage = (int)ReadUInt32BE(bytes, cellOffset);
                    if (TryFindUserInfoRootPage(bytes, pageSize, usableSize, pageCount, childPage, visited, out rootPage))
                        return true;
                }
                var rightMost = (int)ReadUInt32BE(bytes, hdrOffset + 8);
                return TryFindUserInfoRootPage(bytes, pageSize, usableSize, pageCount, rightMost, visited, out rootPage);
            }

            if (pageType != 0x0D || hdrOffset + 8 + 2 * cellCount > pageEnd)
                return false;

            for (var i = 0; i < cellCount; i++)
            {
                var cellOffset = pageOffset + ReadUInt16BE(bytes, hdrOffset + 8 + 2 * i);
                if (cellOffset < hdrOffset + 8 || cellOffset >= pageEnd)
                    continue;
                var payload = ReadLeafTableCellPayload(bytes, cellOffset, pageSize, usableSize, pageCount, pageEnd);
                if (payload == null)
                    continue;

                var fields = ReadRecordFields(payload, maxColumns: 4);
                if (fields == null || fields.Count < 4)
                    continue;
                var objType = fields[0].Text;
                var objName = fields[1].Text;
                var candidateRoot = (int)fields[3].IntValue;
                if (string.Equals(objType, "table", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(objName, "user_info", StringComparison.OrdinalIgnoreCase) &&
                    candidateRoot >= 2 && candidateRoot <= pageCount)
                {
                    rootPage = candidateRoot;
                    return true;
                }
            }

            return false;
        }

        private static bool TryCountTableRows(
            byte[] bytes,
            int pageSize,
            int pageCount,
            int pageNumber,
            HashSet<int> visited,
            out int count)
        {
            count = 0;
            if (pageNumber < 1 || pageNumber > pageCount || visited.Count >= MaxSqlitePagesVisited || !visited.Add(pageNumber))
                return false;

            var pageOffset = (pageNumber - 1) * pageSize;
            var pageEnd = pageOffset + pageSize;
            if (pageOffset + 8 > pageEnd)
                return false;

            var pageType = bytes[pageOffset];
            var cellCount = ReadUInt16BE(bytes, pageOffset + 3);
            if (pageType == 0x0D)
            {
                if (pageOffset + 8 + 2 * cellCount > pageEnd)
                    return false;
                count = cellCount;
                return true;
            }

            if (pageType != 0x05 || pageOffset + 12 + 2 * cellCount > pageEnd)
                return false;

            var total = 0;
            for (var i = 0; i < cellCount; i++)
            {
                var cellOffset = pageOffset + ReadUInt16BE(bytes, pageOffset + 12 + 2 * i);
                if (cellOffset < pageOffset || cellOffset + 4 > pageEnd)
                    return false;
                var childPage = (int)ReadUInt32BE(bytes, cellOffset);
                if (!TryCountTableRows(bytes, pageSize, pageCount, childPage, visited, out var subCount))
                    return false;
                total += subCount;
            }

            var rightMost = (int)ReadUInt32BE(bytes, pageOffset + 8);
            if (!TryCountTableRows(bytes, pageSize, pageCount, rightMost, visited, out var rightCount))
                return false;

            count = total + rightCount;
            return true;
        }

        private static bool TryReadUserInfoRows(
            byte[] bytes,
            int pageSize,
            int usableSize,
            int pageCount,
            int pageNumber,
            HashSet<int> visited,
            List<BilibiliAccountRow> rows)
        {
            if (pageNumber < 1 || pageNumber > pageCount || visited.Count >= MaxSqlitePagesVisited || !visited.Add(pageNumber))
                return false;

            var pageOffset = (pageNumber - 1) * pageSize;
            var pageEnd = pageOffset + pageSize;
            if (pageOffset + 8 > pageEnd)
                return false;

            var pageType = bytes[pageOffset];
            var cellCount = ReadUInt16BE(bytes, pageOffset + 3);
            if (pageType == 0x0D)
            {
                if (pageOffset + 8 + 2 * cellCount > pageEnd)
                    return false;

                for (var i = 0; i < cellCount; i++)
                {
                    var cellOffset = pageOffset + ReadUInt16BE(bytes, pageOffset + 8 + 2 * i);
                    if (cellOffset < pageOffset + 8 || cellOffset >= pageEnd)
                        continue;
                    var payload = ReadLeafTableCellPayload(bytes, cellOffset, pageSize, usableSize, pageCount, pageEnd);
                    if (payload == null)
                        continue;

                    // Columns: 0:uid, 1:game_open_id, 2:login_timestamp, 3:uname, 4:access_key(presence only), 5:face_url, 6:face_img_path, 7:game_id
                    var fields = ReadRecordFields(payload, maxColumns: 8, skipTextColumnIndex: 4);
                    if (fields == null || fields.Count == 0)
                        continue;

                    var uidStr = fields[0].Text ?? (fields[0].SerialType is >= 1 and <= 6 or 8 or 9
                        ? fields[0].IntValue.ToString()
                        : "");
                    if (string.IsNullOrWhiteSpace(uidStr) || uidStr == "0")
                        continue;

                    var rawTs = fields.Count > 2 ? fields[2].IntValue : 0;
                    var tsSec = rawTs > 10_000_000_000L ? rawTs / 1000L : rawTs;
                    var uname = fields.Count > 3 ? (fields[3].Text ?? "") : "";
                    var hasAccessKey = fields.Count > 4 && fields[4].SerialType >= 12 && (fields[4].SerialType - 12) / 2 > 0;
                    var gameId = fields.Count > 7 ? (fields[7].Text ?? "") : "";

                    rows.Add(new BilibiliAccountRow
                    {
                        UidHash = BilibiliCacheSafety.ComputeUidHash(uidStr),
                        Nickname = uname,
                        LoginTimestampSeconds = tsSec,
                        HasAccessKey = hasAccessKey,
                        GameId = gameId
                    });
                }
                return true;
            }

            if (pageType != 0x05 || pageOffset + 12 + 2 * cellCount > pageEnd)
                return false;

            for (var i = 0; i < cellCount; i++)
            {
                var cellOffset = pageOffset + ReadUInt16BE(bytes, pageOffset + 12 + 2 * i);
                if (cellOffset < pageOffset || cellOffset + 4 > pageEnd)
                    return false;
                var childPage = (int)ReadUInt32BE(bytes, cellOffset);
                if (!TryReadUserInfoRows(bytes, pageSize, usableSize, pageCount, childPage, visited, rows))
                    return false;
            }

            var rightMost = (int)ReadUInt32BE(bytes, pageOffset + 8);
            return TryReadUserInfoRows(bytes, pageSize, usableSize, pageCount, rightMost, visited, rows);
        }

        private readonly record struct SqliteField(long SerialType, string Text, long IntValue);

        private static byte[] ReadLeafTableCellPayload(byte[] bytes, int cellOffset, int pageSize, int usableSize, int pageCount, int pageEnd)
        {
            var pos = cellOffset;
            if (!TryReadVarint(bytes, ref pos, pageEnd, out var payloadSize) || payloadSize < 0 || payloadSize > BilibiliCacheSafety.MaxDbBytes)
                return null;
            if (!TryReadVarint(bytes, ref pos, pageEnd, out _)) // rowid
                return null;

            var total = (int)payloadSize;
            var maxLocal = usableSize - 35;
            if (total <= maxLocal)
            {
                if (pos + total > pageEnd)
                    return null;
                var local = new byte[total];
                Buffer.BlockCopy(bytes, pos, local, 0, total);
                return local;
            }

            var minLocal = (usableSize - 12) * 32 / 255 - 23;
            var k = minLocal + (total - minLocal) % (usableSize - 4);
            var localSize = k <= maxLocal ? k : minLocal;
            if (pos + localSize + 4 > pageEnd)
                return null;

            var buf = new byte[total];
            Buffer.BlockCopy(bytes, pos, buf, 0, localSize);
            var written = localSize;
            var nextPage = (int)ReadUInt32BE(bytes, pos + localSize);
            var overflowSeen = new HashSet<int>();

            while (written < total && nextPage >= 1 && nextPage <= pageCount && overflowSeen.Count < MaxSqlitePagesVisited && overflowSeen.Add(nextPage))
            {
                var ovOff = (nextPage - 1) * pageSize;
                if (ovOff + 4 > bytes.Length)
                    return null;
                var toCopy = Math.Min(usableSize - 4, total - written);
                if (ovOff + 4 + toCopy > bytes.Length)
                    return null;
                Buffer.BlockCopy(bytes, ovOff + 4, buf, written, toCopy);
                written += toCopy;
                nextPage = (int)ReadUInt32BE(bytes, ovOff);
            }

            return written == total ? buf : null;
        }

        private static List<SqliteField> ReadRecordFields(byte[] payload, int maxColumns, int skipTextColumnIndex = -1)
        {
            var hdrPos = 0;
            if (!TryReadVarint(payload, ref hdrPos, payload.Length, out var headerSize) ||
                headerSize <= 0 || headerSize > payload.Length)
                return null;

            var headerEnd = (int)headerSize;
            var serialTypes = new List<long>(maxColumns);
            while (hdrPos < headerEnd && serialTypes.Count < maxColumns)
            {
                if (!TryReadVarint(payload, ref hdrPos, headerEnd, out var st))
                    return null;
                serialTypes.Add(st);
            }

            var dataPos = headerEnd;
            var fields = new List<SqliteField>(serialTypes.Count);
            for (var col = 0; col < serialTypes.Count; col++)
            {
                var st = serialTypes[col];
                if (!TryReadRecordValue(payload, ref dataPos, payload.Length, st, skipText: col == skipTextColumnIndex, out var text, out var intVal))
                    return null;
                fields.Add(new SqliteField(st, text, intVal));
            }
            return fields;
        }

        private static bool TryReadRecordValue(
            byte[] bytes,
            ref int pos,
            int end,
            long serialType,
            bool skipText,
            out string textValue,
            out long intValue)
        {
            textValue = null;
            intValue = 0;
            if (serialType < 0)
                return false;

            switch (serialType)
            {
                case 0:
                    return true;
                case 1:
                    if (pos + 1 > end) return false;
                    intValue = (sbyte)bytes[pos];
                    pos += 1;
                    return true;
                case 2:
                    if (pos + 2 > end) return false;
                    intValue = (short)ReadUInt16BE(bytes, pos);
                    pos += 2;
                    return true;
                case 3:
                    if (pos + 3 > end) return false;
                    var raw24 = (bytes[pos] << 16) | (bytes[pos + 1] << 8) | bytes[pos + 2];
                    intValue = (raw24 & 0x800000) != 0 ? raw24 | unchecked((int)0xFF000000) : raw24;
                    pos += 3;
                    return true;
                case 4:
                    if (pos + 4 > end) return false;
                    intValue = (int)ReadUInt32BE(bytes, pos);
                    pos += 4;
                    return true;
                case 5:
                    if (pos + 6 > end) return false;
                    long raw48 = 0;
                    for (var i = 0; i < 6; i++) raw48 = (raw48 << 8) | bytes[pos + i];
                    intValue = (raw48 & 0x8000_0000_0000L) != 0 ? raw48 | unchecked((long)0xFFFF_0000_0000_0000UL) : raw48;
                    pos += 6;
                    return true;
                case 6:
                    if (pos + 8 > end) return false;
                    long raw64 = 0;
                    for (var i = 0; i < 8; i++) raw64 = (raw64 << 8) | bytes[pos + i];
                    intValue = raw64;
                    pos += 8;
                    return true;
                case 7:
                    if (pos + 8 > end) return false;
                    pos += 8;
                    return true;
                case 8:
                    intValue = 0;
                    return true;
                case 9:
                    intValue = 1;
                    return true;
                case 10:
                case 11:
                    return false;
                default:
                {
                    var len = (serialType - 12) / 2;
                    if (len < 0 || len > end - pos) return false;
                    if (!skipText && (serialType & 1) == 1)
                        textValue = Encoding.UTF8.GetString(bytes, pos, (int)len);
                    pos += (int)len;
                    return true;
                }
            }
        }

        private static bool TryReadVarint(byte[] bytes, ref int pos, int end, out long value)
        {
            value = 0;
            for (var i = 0; i < 8; i++)
            {
                if (pos >= end) return false;
                var b = bytes[pos++];
                value = (value << 7) | (long)(b & 0x7F);
                if ((b & 0x80) == 0)
                    return true;
            }
            if (pos >= end) return false;
            value = (value << 8) | bytes[pos++];
            return true;
        }

        private static int ReadUInt16BE(byte[] bytes, int offset) =>
            (bytes[offset] << 8) | bytes[offset + 1];

        private static uint ReadUInt32BE(byte[] bytes, int offset) =>
            ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) |
            ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
    }
}
