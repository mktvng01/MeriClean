using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MeriClean
{
    public sealed class ScanDatabaseException : IOException
    {
        public int SqliteCode { get; private set; }
        internal ScanDatabaseException(int code, string detail)
            : base("Không thể ghi/đọc chỉ mục lượt quét (SQLite " + code.ToString(CultureInfo.InvariantCulture) + "). " +
                ((code & 255) == 13 ? "Ổ lưu chỉ mục đã hết chỗ trống. " : "") + detail)
        { SqliteCode = code; }
    }

    public sealed class StoredFile
    {
        public long Id;
        public FileSnapshot Snapshot;
        public bool OldCandidate;
        public bool ProtectedCleanup;
        public bool DuplicateEligible;
        public long? GroupId;
        public bool Keeper;
        public bool Selected;
        public bool Available;
        public string StatusReason;
    }

    public sealed class ScanIssue
    {
        public long Id;
        public string Path;
        public string Category;
        public string Reason;
    }

    public sealed class DatabaseSummary
    {
        public long FileCount;
        public long TotalBytes;
        public long OldCount, UnknownAgeCount;
        public long DuplicateGroups;
        public long DuplicateRows;
        public long ReclaimableBytes, LinkRows, LinkData, UniqueBytes;
        public long IssueCount;
        public long SelectedCount;
        public long SelectedBytes;
        public long DuplicateFiles { get { return DuplicateRows; } }
        public long OldFiles { get { return OldCount; } }
    }

    /// <summary>
    /// One scan's disk-backed metadata and selections. Statements stream rows;
    /// result pages are capped at 1,000 rows and SQLite's page cache at 16 MiB.
    /// A writer owns this object during scanning. Open a separate reader after
    /// Commit when reading it concurrently. Never share a live statement.
    /// </summary>
    public sealed class ScanDatabase : IDisposable
    {
        private IntPtr database;
        private SqliteStatement insertFile;
        private SqliteStatement insertIssue;
        private int pendingWrites;
        private bool inTransaction;
        private bool disposed;
        private bool failed;
        private readonly List<SqliteStatement> statements = new List<SqliteStatement>();
        private const int BatchSize = 2000;
        public string DatabasePath { get; private set; }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int SqlProgress(IntPtr userData);
        private SqlProgress sqlProgress;
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern void sqlite3_progress_handler(IntPtr db, int instructions, SqlProgress callback, IntPtr userData);
        internal void OnSqlProgress(Action report)
        {
            sqlProgress = delegate {
                try { report(); return 0; }
                catch { return 1; } // Never propagate managed exceptions through the SQLite callback.
            };
            sqlite3_progress_handler(database, 100000, sqlProgress, IntPtr.Zero);
        }
        public long LastInsertRowId { get { EnsureOpen(); return Native.sqlite3_last_insert_rowid(database); } }
        public long Changes { get { EnsureOpen(); return Native.sqlite3_changes(database); } }
        public static string NativeVersion { get { return Native.Text(Native.sqlite3_libversion()); } }

        public ScanDatabase(string path) : this(path, true) { }

        public ScanDatabase(string path, bool create)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("Chưa chọn vị trí lưu chỉ mục lượt quét.", "path");
            DatabasePath = Path.GetFullPath(path);
            if (!create && !File.Exists(DatabasePath)) throw new FileNotFoundException("Không tìm thấy chỉ mục lượt quét.", DatabasePath);
            if (create) Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath));
            try
            {
                int result = Native.sqlite3_open_v2(Native.Utf8(DatabasePath), out database,
                    0x00000002 | (create ? 0x00000004 : 0) | 0x00010000 | 0x00040000, IntPtr.Zero);
                if (result != 0) Throw(result);
                Native.sqlite3_extended_result_codes(database, 1);
                Check(Native.sqlite3_busy_timeout(database, 5000));
                Execute("PRAGMA journal_mode=DELETE");
                Execute("PRAGMA synchronous=FULL");
                Execute("PRAGMA cache_size=-16384");
                Execute("PRAGMA temp_store=FILE");
                Execute("PRAGMA foreign_keys=ON");
                if (create) InitializeSchema();
                else if (ScalarLong("PRAGMA user_version") != 1) throw new IOException("Phiên bản chỉ mục lượt quét chưa được hỗ trợ.");
            }
            catch (DllNotFoundException ex) { Dispose(); throw Unsupported(ex); }
            catch (EntryPointNotFoundException ex) { Dispose(); throw Unsupported(ex); }
            catch (BadImageFormatException ex) { Dispose(); throw Unsupported(ex); }
            catch { Dispose(); throw; }
        }

        private static Exception Unsupported(Exception error)
        {
            return new PlatformNotSupportedException("Windows chưa cung cấp SQLite cần cho chỉ mục lớn. Cần Windows 10/11 được cập nhật. Không thể bắt đầu lượt quét đầy đủ.", error);
        }

        private void InitializeSchema()
        {
            long version = ScalarLong("PRAGMA user_version");
            if (version != 0 && version != 1) throw new IOException("Phiên bản chỉ mục lượt quét chưa được hỗ trợ.");
            Execute("CREATE TABLE IF NOT EXISTS files (id INTEGER PRIMARY KEY, path TEXT NOT NULL, path_key TEXT NOT NULL UNIQUE, length INTEGER NOT NULL CHECK(length>=0), modified_utc INTEGER NOT NULL, created_utc INTEGER NOT NULL, identity_key TEXT, link_count INTEGER NOT NULL, hash TEXT, old_candidate INTEGER NOT NULL DEFAULT 0, protected_cleanup INTEGER NOT NULL DEFAULT 0, can_hash INTEGER NOT NULL DEFAULT 1, group_id INTEGER NOT NULL DEFAULT 0, keeper INTEGER NOT NULL DEFAULT 0, selected INTEGER NOT NULL DEFAULT 0, available INTEGER NOT NULL DEFAULT 1, status_reason TEXT NOT NULL DEFAULT '')");
            Execute("CREATE TABLE IF NOT EXISTS groups (id INTEGER PRIMARY KEY, keeper_id INTEGER NOT NULL DEFAULT 0, length INTEGER NOT NULL, member_count INTEGER NOT NULL DEFAULT 0, hash TEXT)");
            Execute("CREATE TABLE IF NOT EXISTS issues (id INTEGER PRIMARY KEY, path TEXT NOT NULL, category TEXT NOT NULL, reason TEXT NOT NULL)");
            Execute("CREATE TABLE IF NOT EXISTS roots (path TEXT PRIMARY KEY)");
            Execute("CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL)");
            Execute("CREATE TABLE IF NOT EXISTS directories (id INTEGER PRIMARY KEY, path TEXT NOT NULL, path_key TEXT NOT NULL UNIQUE, state INTEGER NOT NULL DEFAULT 0, identity_key TEXT UNIQUE)");
            Execute("CREATE INDEX IF NOT EXISTS directories_pending ON directories(state,id)");
            Execute("CREATE INDEX IF NOT EXISTS file_links ON files(identity_key,id) WHERE link_count>1");
            Execute("CREATE INDEX IF NOT EXISTS files_size ON files(can_hash,available,length,id)");
            Execute("CREATE INDEX IF NOT EXISTS files_hash ON files(length,hash,id)");
            Execute("CREATE INDEX IF NOT EXISTS files_group ON files(group_id,available,keeper DESC,modified_utc DESC,id)");
            Execute("CREATE INDEX IF NOT EXISTS files_old ON files(old_candidate,modified_utc,id,available)");
            Execute("CREATE INDEX IF NOT EXISTS files_selected ON files(selected,available,id)");
            Execute("CREATE INDEX IF NOT EXISTS issues_category ON issues(category,id)");
            Execute("PRAGMA user_version=1");
        }

        public SqliteStatement Prepare(string sql)
        {
            EnsureOpen();
            if (String.IsNullOrWhiteSpace(sql)) throw new ArgumentException("SQL statement is empty.", "sql");
            var statement = new SqliteStatement(this, database, sql);
            statements.Add(statement);
            return statement;
        }

        public long Execute(string sql, params object[] parameters)
        {
            using (var statement = Prepare(sql)) { statement.Bind(parameters); statement.Execute(); }
            return Native.sqlite3_changes(database);
        }

        public long ExecuteWrite(string sql, params object[] parameters)
        { BeginBatch(); long changed = Execute(sql, parameters); TrackWrite(); return changed; }

        public void BeginWork() { BeginBatch(); }
        public void NoteWrite() { TrackWrite(); }

        public long ScalarLong(string sql, params object[] parameters)
        {
            using (var statement = Prepare(sql)) { statement.Bind(parameters); return statement.Read() && !statement.IsNull(0) ? statement.GetInt64(0) : 0; }
        }

        public string ScalarText(string sql, params object[] parameters)
        {
            using (var statement = Prepare(sql)) { statement.Bind(parameters); return statement.Read() ? statement.GetString(0) : null; }
        }

        public void AddRoot(string path)
        {
            BeginBatch(); Execute("INSERT OR IGNORE INTO roots(path) VALUES(?)", path); TrackWrite();
        }

        public void SetInfo(string key, string value)
        {
            BeginBatch(); Execute("INSERT OR REPLACE INTO meta(key,value) VALUES(?,?)", key, value ?? ""); TrackWrite();
        }

        public string GetInfo(string key) { return ScalarText("SELECT value FROM meta WHERE key=?", key); }

        public long AppendFile(FileSnapshot file, bool oldCandidate, bool protectedCleanup)
        { return AppendFile(file, oldCandidate, protectedCleanup, true); }

        public long AppendFile(FileSnapshot file, bool oldCandidate, bool protectedCleanup, bool duplicateEligible)
        {
            if (file == null || String.IsNullOrWhiteSpace(file.FullPath)) throw new ArgumentException("File snapshot has no path.", "file");
            if (file.Length < 0) throw new ArgumentException("File length is negative.", "file");
            BeginBatch();
            if (insertFile == null) insertFile = Prepare("INSERT INTO files(path,path_key,length,modified_utc,created_utc,identity_key,link_count,hash,old_candidate,protected_cleanup,can_hash) VALUES(?,?,?,?,?,?,?,?,?,?,?)");
            insertFile.Bind(file.FullPath, file.FullPath, file.Length, file.LastWriteTimeUtc.ToUniversalTime().Ticks,
                file.CreationTimeUtc.ToUniversalTime().Ticks, file.IdentityKey, (long)file.LinkCount, file.Hash, oldCandidate, protectedCleanup, duplicateEligible);
            insertFile.Execute();
            long id = Native.sqlite3_last_insert_rowid(database);
            insertFile.Reset(); TrackWrite(); return id;
        }

        public void AppendIssue(string path, string category, string reason)
        {
            BeginBatch();
            if (insertIssue == null) insertIssue = Prepare("INSERT INTO issues(path,category,reason) VALUES(?,?,?)");
            insertIssue.Bind(path ?? "", category ?? "Unknown", reason ?? ""); insertIssue.Execute(); insertIssue.Reset(); TrackWrite();
        }

        public void SetFileHash(long id, string hash)
        { BeginBatch(); Execute("UPDATE files SET hash=? WHERE id=?", hash, id); TrackWrite(); }

        public long CreateGroup(long size, string hash)
        {
            BeginBatch(); Execute("INSERT INTO groups(length,hash) VALUES(?,?)", size, hash);
            long id = Native.sqlite3_last_insert_rowid(database); TrackWrite(); return id;
        }

        public void AssignGroup(long fileId, long groupId)
        { BeginBatch(); Execute("UPDATE files SET group_id=? WHERE id=?", groupId, fileId); TrackWrite(); }

        public void SetKeeper(long groupId, long fileId)
        {
            BeginBatch();
            Execute("UPDATE files SET keeper=0 WHERE group_id=?", groupId);
            if (Execute("UPDATE files SET keeper=1,selected=0 WHERE id=? AND group_id=? AND available=1", fileId, groupId) != 1)
                throw new InvalidOperationException("Bản giữ lại không thuộc nhóm file đang xét.");
            Execute("UPDATE groups SET keeper_id=? WHERE id=?", fileId, groupId); TrackWrite();
        }

        public void RefreshGroups()
        {
            BeginBatch();
            Execute("UPDATE groups SET member_count=(SELECT COUNT(*) FROM files WHERE files.group_id=groups.id AND files.available=1)");
            TrackWrite();
        }

        public StoredFile ReadFile(long id)
        {
            using (var q = Prepare("SELECT " + FileColumns + " FROM files WHERE id=?"))
            { q.Bind(id); return q.Read() ? ReadStoredFile(q) : null; }
        }

        public StoredFile GetKeeper(long groupId)
        {
            using (var q = Prepare("SELECT " + FileColumns + " FROM files WHERE group_id=? AND keeper=1 AND available=1 LIMIT 1"))
            { q.Bind(groupId); return q.Read() ? ReadStoredFile(q) : null; }
        }

        public List<StoredFile> ReadPage(bool old, long offset, int limit)
        {
            ValidatePage(offset, limit);
            string filter = old ? "old_candidate=1 AND (available=1 OR NOT (" + KnownModification + "))" : "available=1 AND group_id IN (SELECT id FROM groups WHERE member_count>1)";
            string order = old ? "modified_utc,id" : "group_id,keeper DESC,modified_utc DESC,id";
            using (var q = Prepare("SELECT " + FileColumns + " FROM files WHERE " + filter + " ORDER BY " + order + " LIMIT ? OFFSET ?"))
            {
                q.Bind(limit, offset); var rows = new List<StoredFile>(limit);
                while (q.Read()) rows.Add(ReadStoredFile(q)); return rows;
            }
        }

        public List<StoredFile> ReadSelectedPage(long afterId, int limit)
        {
            ValidatePage(0, limit);
            using (var q = Prepare("SELECT " + FileColumns + " FROM files WHERE selected=1 AND available=1 AND keeper=0 AND protected_cleanup=0 AND id>? ORDER BY id LIMIT ?"))
            {
                q.Bind(afterId, limit); var rows = new List<StoredFile>(limit);
                while (q.Read()) rows.Add(ReadStoredFile(q)); return rows;
            }
        }

        public List<StoredFile> ReadInventoryPage(long offset, int limit)
        {
            ValidatePage(offset, limit);
            using (var q = Prepare("SELECT " + FileColumns + " FROM files ORDER BY id LIMIT ? OFFSET ?"))
            {
                q.Bind(limit, offset); var rows = new List<StoredFile>(limit);
                while (q.Read()) rows.Add(ReadStoredFile(q)); return rows;
            }
        }

        public List<ScanIssue> ReadIssuesPage(long offset, int limit)
        {
            ValidatePage(offset, limit);
            using (var q = Prepare("SELECT id,path,category,reason FROM issues ORDER BY id LIMIT ? OFFSET ?"))
            {
                q.Bind(limit, offset); var rows = new List<ScanIssue>(limit);
                while (q.Read()) rows.Add(new ScanIssue { Id = q.GetInt64(0), Path = q.GetString(1), Category = q.GetString(2), Reason = q.GetString(3) });
                return rows;
            }
        }

        private static void ValidatePage(long offset, int limit)
        {
            if (offset < 0) throw new ArgumentOutOfRangeException("offset");
            if (limit < 1 || limit > 1000) throw new ArgumentOutOfRangeException("limit", "Result pages must contain 1 to 1000 rows.");
        }

        public void VerifyOtherLink(StoredFile row)
        {
            using (var q = Prepare("SELECT " + FileColumns + " FROM files WHERE link_count>1 AND identity_key=? AND id<>? AND available=1 AND selected=0"))
            {
                q.Bind(row.Snapshot.IdentityKey, row.Id);
                while (q.Read())
                {
                    var other = ReadStoredFile(q).Snapshot;
                    if (other.LinkCount == row.Snapshot.LinkCount && NativeFileSystem.IsUnchanged(other)) return;
                }
            }
            throw new IOException("Cần giữ một đường dẫn đã xác minh hoặc tìm được bản sao độc lập trước khi dọn.");
        }

        public void SetSelected(long id, bool selected)
        {
            BeginBatch();
            if (selected && ScalarLong("SELECT COUNT(*) FROM files WHERE id=? AND link_count>1 AND group_id=0 AND available=1 AND protected_cleanup=0", id) != 0)
                VerifyOtherLink(ReadFile(id));
            if (selected) Execute("UPDATE files SET selected=1 WHERE id=? AND available=1 AND keeper=0 AND protected_cleanup=0 AND (old_candidate=1 OR link_count>1 OR group_id IN (SELECT id FROM groups WHERE member_count>1))", id);
            else Execute("UPDATE files SET selected=0 WHERE id=?", id);
            TrackWrite();
        }

        // An unknown date permits manual review only, including on the duplicates tab.
        private static readonly string KnownModification = "modified_utc>" + DateTime.FromFileTimeUtc(0).Ticks +
            " AND modified_utc<=" + DateTime.MaxValue.Ticks;

        public void SelectAll(bool old, bool selected)
        {
            BeginBatch(); string filter = old ? "old_candidate=1" : "group_id IN (SELECT id FROM groups WHERE member_count>1)";
            if (selected) Execute("UPDATE files SET selected=1 WHERE " + filter +
                " AND available=1 AND keeper=0 AND protected_cleanup=0 AND link_count<=1 AND (old_candidate=0 OR (" + KnownModification + "))");
            else Execute("UPDATE files SET selected=0 WHERE " + filter);
            TrackWrite();
        }

        public void ClearSelection() { BeginBatch(); Execute("UPDATE files SET selected=0 WHERE selected=1"); TrackWrite(); }

        public void MarkUnavailable(long id)
        {
            BeginBatch();
            long group = ScalarLong("SELECT group_id FROM files WHERE id=?", id);
            Execute("UPDATE files SET available=0,selected=0,old_candidate=0 WHERE id=?", id);
            if (group > 0)
            {
                Execute("UPDATE groups SET member_count=(SELECT COUNT(*) FROM files WHERE files.group_id=groups.id AND files.available=1) WHERE id=?", group);
                if (ScalarLong("SELECT member_count FROM groups WHERE id=?", group) < 2 ||
                    ScalarLong("SELECT COUNT(*) FROM files WHERE group_id=? AND available=1 AND keeper=0", group) == 0)
                {
                    Execute("UPDATE groups SET member_count=0 WHERE id=?", group);
                    Execute("UPDATE files SET group_id=0,keeper=0,selected=0 WHERE group_id=? AND available=1", group);
                    Execute("UPDATE groups SET keeper_id=0 WHERE id=?", group);
                }
            }
            TrackWrite();
        }

        // A name moved to the Recycle Bin still counts as a link until the bin is emptied.
        // Never credit unseen names, previously moved names or protected survivors.
        private long LinkEstimate(string filter)
        {
            return ScalarLong("SELECT COALESCE(SUM(bytes),0) FROM (SELECT MAX(length) bytes FROM files WHERE link_count>1 AND available=1 AND keeper=0 AND protected_cleanup=0 AND " +
                filter + " GROUP BY identity_key HAVING COUNT(*)=MAX(link_count) AND MIN(link_count)=MAX(link_count))");
        }

        public long SelectedLinkBytes(string key)
        {
            return ScalarLong("SELECT CASE WHEN COUNT(*)=MAX(link_count) AND MIN(link_count)=MAX(link_count) THEN MAX(length) ELSE 0 END FROM files WHERE link_count>1 AND identity_key=? AND selected=1 AND available=1", key);
        }

        public List<StoredFile> ReadLinks(long offset, int limit)
        {
            ValidatePage(offset, limit);
            var rows = new List<StoredFile>();
            using (var q = Prepare("SELECT " + FileColumns + " FROM files WHERE link_count>1 AND available=1 ORDER BY identity_key,id LIMIT ? OFFSET ?"))
            {
                q.Bind(limit, offset);
                while (q.Read()) rows.Add(ReadStoredFile(q));
            }
            return rows;
        }

        public DatabaseSummary GetSummary()
        {
            var s = new DatabaseSummary();
            using (var q = Prepare("SELECT COUNT(*),COALESCE(SUM(length),0),COALESCE(SUM(CASE WHEN old_candidate=1 AND (available=1 OR NOT (" + KnownModification + ")) THEN 1 ELSE 0 END),0),COALESCE(SUM(CASE WHEN selected=1 AND available=1 AND keeper=0 AND protected_cleanup=0 THEN 1 ELSE 0 END),0),COALESCE(SUM(CASE WHEN selected=1 AND available=1 AND keeper=0 AND protected_cleanup=0 AND link_count<=1 THEN length ELSE 0 END),0) FROM files"))
            { q.Read(); s.FileCount = q.GetInt64(0); s.TotalBytes = q.GetInt64(1); s.OldCount = q.GetInt64(2); s.SelectedCount = q.GetInt64(3); s.SelectedBytes = q.GetInt64(4); }
            using (var q = Prepare("SELECT COUNT(*),COALESCE(SUM(member_count),0) FROM groups WHERE member_count>1"))
            { q.Read(); s.DuplicateGroups = q.GetInt64(0); s.DuplicateRows = q.GetInt64(1); }
            s.UnknownAgeCount = ScalarLong("SELECT COUNT(*) FROM files WHERE old_candidate=1 AND NOT (" + KnownModification + ")");
            s.LinkRows = ScalarLong("SELECT COUNT(*) FROM files WHERE link_count>1 AND available=1");
            s.LinkData = ScalarLong("SELECT COUNT(DISTINCT identity_key) FROM files WHERE link_count>1 AND available=1");
            s.UniqueBytes = s.TotalBytes - ScalarLong("SELECT COALESCE(SUM(overlap),0) FROM (SELECT SUM(length)-MAX(length) overlap FROM files WHERE link_count>1 AND identity_key IS NOT NULL GROUP BY identity_key)");
            s.SelectedBytes += LinkEstimate("selected=1");
            s.ReclaimableBytes = LinkEstimate("group_id>0") + ScalarLong("SELECT COALESCE(SUM(length),0) FROM files WHERE link_count<=1 AND available=1 AND keeper=0 AND protected_cleanup=0 AND group_id IN (SELECT id FROM groups WHERE member_count>1)");
            s.IssueCount = ScalarLong("SELECT COUNT(*) FROM issues"); return s;
        }

        public const string FileColumns = "id,path,length,modified_utc,created_utc,identity_key,link_count,hash,old_candidate,protected_cleanup,can_hash,group_id,keeper,selected,available,status_reason";
        internal static DateTime ReadDate(long ticks)
        {
            return ticks > 0 && ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks, DateTimeKind.Utc) : DateTime.MinValue;
        }

        public static StoredFile ReadStoredFile(SqliteStatement q)
        {
            return new StoredFile {
                Id = q.GetInt64(0), Snapshot = new FileSnapshot { FullPath = q.GetString(1), Length = q.GetInt64(2),
                    LastWriteTimeUtc = ReadDate(q.GetInt64(3)), CreationTimeUtc = ReadDate(q.GetInt64(4)),
                    IdentityKey = q.GetString(5), LinkCount = checked((uint)q.GetInt64(6)), Hash = q.GetString(7) },
                OldCandidate = q.GetInt64(8) != 0, ProtectedCleanup = q.GetInt64(9) != 0, DuplicateEligible = q.GetInt64(10) != 0,
                GroupId = q.IsNull(11) || q.GetInt64(11) == 0 ? (long?)null : q.GetInt64(11), Keeper = q.GetInt64(12) != 0,
                Selected = q.GetInt64(13) != 0, Available = q.GetInt64(14) != 0, StatusReason = q.GetString(15)
            };
        }

        private void BeginBatch()
        {
            EnsureOpen(); if (failed) throw new IOException("Chỉ mục đã gặp lỗi ghi. Lượt quét không thể tiếp tục an toàn.");
            if (!inTransaction) { Execute("BEGIN IMMEDIATE"); inTransaction = true; }
        }

        private void TrackWrite() { pendingWrites++; if (pendingWrites >= BatchSize) Commit(); }

        public void Commit()
        {
            EnsureOpen();
            if (inTransaction) { Execute("COMMIT"); inTransaction = false; pendingWrites = 0; }
        }

        public void Rollback()
        {
            EnsureOpen();
            if (inTransaction) { Execute("ROLLBACK"); inTransaction = false; pendingWrites = 0; }
        }

        internal void Remove(SqliteStatement statement) { statements.Remove(statement); }
        internal void Check(int result) { if (result != 0) Throw(result); }
        internal void Throw(int result)
        {
            failed = true;
            string detail = database == IntPtr.Zero ? "Không mở được chỉ mục." : Native.Text(Native.sqlite3_errmsg(database));
            throw new ScanDatabaseException(result, detail);
        }

        private void EnsureOpen() { if (disposed || database == IntPtr.Zero) throw new ObjectDisposedException("ScanDatabase"); }

        public void Dispose()
        {
            if (disposed) return;
            // Do not implicitly commit a partly failed scan. A caller explicitly
            // commits completed batches / its final coverage report.
            while (statements.Count > 0) statements[statements.Count - 1].Dispose();
            if (database != IntPtr.Zero)
            {
                if (inTransaction) { IntPtr error; Native.sqlite3_exec(database, Native.Utf8("ROLLBACK"), IntPtr.Zero, IntPtr.Zero, out error); if (error != IntPtr.Zero) Native.sqlite3_free(error); }
                Native.sqlite3_close_v2(database); database = IntPtr.Zero;
            }
            disposed = true;
        }

        internal static class Native
        {
            internal static byte[] Utf8(string value) { return Encoding.UTF8.GetBytes((value ?? "") + "\0"); }
            internal static string Text(IntPtr pointer)
            {
                if (pointer == IntPtr.Zero) return null;
                int length = 0; while (Marshal.ReadByte(pointer, length) != 0) length++;
                byte[] bytes = new byte[length]; Marshal.Copy(pointer, bytes, 0, length); return Encoding.UTF8.GetString(bytes);
            }
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_open_v2(byte[] name, out IntPtr db, int flags, IntPtr vfs);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_close_v2(IntPtr db);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern IntPtr sqlite3_errmsg(IntPtr db);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern IntPtr sqlite3_libversion();
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_extended_result_codes(IntPtr db, int enabled);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_busy_timeout(IntPtr db, int milliseconds);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int count, out IntPtr statement, IntPtr tail);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_step(IntPtr statement);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_finalize(IntPtr statement);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_reset(IntPtr statement);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_clear_bindings(IntPtr statement);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_bind_parameter_count(IntPtr statement);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_bind_int64(IntPtr statement, int index, long value);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_bind_double(IntPtr statement, int index, double value);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_bind_null(IntPtr statement, int index);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_bind_text(IntPtr statement, int index, byte[] value, int length, IntPtr destructor);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_column_type(IntPtr statement, int column);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern long sqlite3_column_int64(IntPtr statement, int column);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_column_bytes(IntPtr statement, int column);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern long sqlite3_last_insert_rowid(IntPtr db);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_changes(IntPtr db);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr callback, IntPtr state, out IntPtr error);
            [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] internal static extern void sqlite3_free(IntPtr pointer);
        }
    }

    public sealed class SqliteStatement : IDisposable
    {
        private ScanDatabase owner;
        private IntPtr statement;
        private bool done;
        private bool row;
        internal SqliteStatement(ScanDatabase owner, IntPtr db, string sql)
        { this.owner = owner; owner.Check(ScanDatabase.Native.sqlite3_prepare_v2(db, ScanDatabase.Native.Utf8(sql), -1, out statement, IntPtr.Zero)); }

        public void Bind(params object[] values)
        {
            EnsureOpen(); Reset(); values = values ?? new object[0];
            if (ScanDatabase.Native.sqlite3_bind_parameter_count(statement) != values.Length) throw new ArgumentException("SQLite parameter count mismatch.");
            for (int i = 0; i < values.Length; i++)
            {
                object value = values[i]; int result;
                if (value == null || value == DBNull.Value) result = ScanDatabase.Native.sqlite3_bind_null(statement, i + 1);
                else if (value is string)
                { byte[] bytes = ScanDatabase.Native.Utf8((string)value); result = ScanDatabase.Native.sqlite3_bind_text(statement, i + 1, bytes, bytes.Length - 1, new IntPtr(-1)); }
                else if (value is bool) result = ScanDatabase.Native.sqlite3_bind_int64(statement, i + 1, (bool)value ? 1 : 0);
                else if (value is double || value is float || value is decimal) result = ScanDatabase.Native.sqlite3_bind_double(statement, i + 1, Convert.ToDouble(value, CultureInfo.InvariantCulture));
                else result = ScanDatabase.Native.sqlite3_bind_int64(statement, i + 1, Convert.ToInt64(value, CultureInfo.InvariantCulture));
                owner.Check(result);
            }
        }

        public bool Step() { return Read(); }
        public bool Read()
        {
            EnsureOpen(); if (done) return false;
            int result = ScanDatabase.Native.sqlite3_step(statement);
            row = result == 100;
            if (result == 101) { done = true; return false; }
            if (!row) owner.Throw(result);
            return true;
        }
        public void Execute() { while (Read()) { } }
        public bool IsNull(int column) { EnsureRow(); return ScanDatabase.Native.sqlite3_column_type(statement, column) == 5; }
        public long GetInt64(int column) { EnsureRow(); return ScanDatabase.Native.sqlite3_column_int64(statement, column); }
        public string GetString(int column)
        {
            EnsureRow(); if (IsNull(column)) return null;
            IntPtr pointer = ScanDatabase.Native.sqlite3_column_text(statement, column); int length = ScanDatabase.Native.sqlite3_column_bytes(statement, column);
            if (length == 0) return ""; if (pointer == IntPtr.Zero) throw new IOException("SQLite did not return a text buffer.");
            byte[] bytes = new byte[length]; Marshal.Copy(pointer, bytes, 0, length); return Encoding.UTF8.GetString(bytes);
        }
        public void Reset()
        {
            EnsureOpen(); int reset = ScanDatabase.Native.sqlite3_reset(statement);
            // sqlite3_reset repeats the last execution error. The original step
            // already raised it; preserve that error without masking it here.
            if (reset != 0 && !done && !row) { }
            owner.Check(ScanDatabase.Native.sqlite3_clear_bindings(statement)); done = false; row = false;
        }
        private void EnsureOpen() { if (statement == IntPtr.Zero) throw new ObjectDisposedException("SqliteStatement"); }
        private void EnsureRow() { EnsureOpen(); if (!row) throw new InvalidOperationException("No SQLite row is active."); }
        public void Dispose()
        {
            if (statement == IntPtr.Zero) return;
            ScanDatabase.Native.sqlite3_finalize(statement); statement = IntPtr.Zero; row = false; done = true;
            owner.Remove(this); owner = null;
        }
    }
}
