using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Threading;

namespace MeriClean
{
    public sealed class CatalogScanResult
    {
        public string DatabasePath;
        public long FilesDiscovered, BytesDiscovered, DirectoriesVisited, HashedFiles, BytesRead, IssueCount;
        public bool Cancelled, Failed, TraversalFinished, DuplicatePhaseFinished, CoverageComplete;
        public string FailureMessage;
        public DateTime CutoffUtc, StartedUtc, FinishedUtc;
        public bool CanClean { get { return TraversalFinished && DuplicatePhaseFinished && !Cancelled && !Failed; } }

        public static CatalogScanResult Load(string path)
        {
            using (var db = new ScanDatabase(path, false))
            {
                var r = new CatalogScanResult { DatabasePath = db.DatabasePath };
                r.FilesDiscovered = ReadLong(db, "files_discovered"); r.BytesDiscovered = ReadLong(db, "bytes_discovered");
                r.DirectoriesVisited = ReadLong(db, "dirs_visited"); r.HashedFiles = ReadLong(db, "hashed_files");
                r.BytesRead = ReadLong(db, "bytes_read"); r.IssueCount = db.ScalarLong("SELECT COUNT(*) FROM issues");
                r.TraversalFinished = db.GetInfo("traversal_finished") == "1";
                r.DuplicatePhaseFinished = db.GetInfo("duplicates_finished") == "1";
                string status = db.GetInfo("status"); r.Cancelled = status == "cancelled";
                r.Failed = status == "failed" || status == "running" || String.IsNullOrEmpty(status);
                r.FailureMessage = r.Failed && status == "running" ? "Lượt quét trước đã bị gián đoạn; kết quả chưa đầy đủ." : db.GetInfo("failure_message");
                r.CoverageComplete = r.CanClean && r.IssueCount == 0;
                r.CutoffUtc = ReadDate(db, "cutoff_utc"); r.StartedUtc = ReadDate(db, "started_utc"); r.FinishedUtc = ReadDate(db, "finished_utc");
                return r;
            }
        }
        private static long ReadLong(ScanDatabase db, string key) { long n; return Int64.TryParse(db.GetInfo(key), out n) ? n : 0; }
        private static DateTime ReadDate(ScanDatabase db, string key) { long n = ReadLong(db, key); return n > 0 && n <= DateTime.MaxValue.Ticks ? new DateTime(n, DateTimeKind.Utc) : DateTime.MinValue; }
    }

    /// <summary>Read-only file traversal with bounded pages; metadata, queues and results stay on disk.</summary>
    public sealed class CatalogScanner
    {
        private const int PageSize = 256;
        private const int BufferSize = 1024 * 1024;
        private ScanDatabase db;
        private CatalogScanResult result;
        private CancellationToken token;
        private Action<ScanProgress> progress;
        private DateTime nextProgress;
        private string previousStage;
        private string cacheDirectory;
        private readonly byte[] left = new byte[BufferSize];

        public CatalogScanResult Scan(ScanOptions options, string databasePath, CancellationToken cancellationToken, Action<ScanProgress> onProgress)
        {
            if (options == null) throw new ArgumentNullException("options");
            if (options.Roots == null || options.Roots.Count == 0) throw new ArgumentException("Hãy chọn ổ đĩa hoặc thư mục cần quét.");
            if (options.SourceAgeYears < 1 || options.SourceAgeYears > 100) throw new ArgumentException("Mốc tuổi file không hợp lệ.");
            token = cancellationToken; progress = onProgress; nextProgress = DateTime.MinValue;
            result = new CatalogScanResult { DatabasePath = Path.GetFullPath(databasePath), StartedUtc = DateTime.UtcNow };
            result.CutoffUtc = (options.NowUtc ?? DateTime.UtcNow).ToUniversalTime().AddYears(-options.SourceAgeYears);
            cacheDirectory = NativeFileSystem.NormalizePath(Path.GetDirectoryName(result.DatabasePath));
            EnsureCatalogSpace(result.DatabasePath);
            using (db = new ScanDatabase(result.DatabasePath, true))
            {
                db.OnSqlProgress(() => Report("Indexing", "Đang xử lý danh mục trên ổ đĩa", false));
                if (db.ScalarLong("SELECT COUNT(*) FROM files") != 0 || !String.IsNullOrEmpty(db.GetInfo("status")))
                    throw new IOException("Mỗi lượt quét phải dùng một chỉ mục mới để tránh trộn dữ liệu cũ.");
                Persist("running");
                try
                {
                    var extensions = NormalizeExtensions(options.SourceExtensions);
                    if (options.FindOldSources && extensions.Count == 0) throw new ArgumentException("Chưa chọn đuôi video / ảnh cần tìm.");
                    foreach (string input in options.Roots)
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            string root = NativeFileSystem.NormalizePath(input);
                            db.AddRoot(root);
                            if (!NativeFileSystem.DirectoryExists(root)) { Issue(root, "RootUnavailable", "Ổ/thư mục không tồn tại hoặc không truy cập được. Chưa biết số file bên trong."); continue; }
                            QueueDirectory(root);
                        }
                        catch (Exception ex) { if (!IsFileError(ex)) throw; Issue(input, "RootUnavailable", ex.Message); }
                    }
                    db.SetInfo("hardlinks", "1");
                    EnumerateAll(options, extensions);
                    result.TraversalFinished = true;
                    db.Commit(); Persist("running");
                    if (options.FindDuplicates) { HashCandidates(); GroupCandidates(); }
                    result.DuplicatePhaseFinished = true;
                    db.SetInfo("analysis", options.FindDuplicates ? "1" : "0");
                    result.CoverageComplete = result.IssueCount == 0;
                }
                catch (OperationCanceledException) { result.Cancelled = true; }
                catch (Exception ex)
                {
                    result.Failed = true; result.FailureMessage = ex.Message;
                    try { Issue(result.DatabasePath, "Fatal", ex.Message); } catch { }
                }
                finally
                {
                    result.FinishedUtc = DateTime.UtcNow;
                    result.CoverageComplete = result.CanClean && result.IssueCount == 0;
                    try { Persist(result.Cancelled ? "cancelled" : result.Failed ? "failed" : result.CoverageComplete ? "complete" : "partial"); }
                    catch (Exception ex) { result.Failed = true; result.CoverageComplete = false; result.FailureMessage = "Chưa lưu được báo cáo cuối lượt quét: " + ex.Message; }
                    Report(result.Cancelled ? "Cancelled" : result.Failed ? "Failed" : "Done", "", true);
                }
            }
            return result;
        }

        private void EnumerateAll(ScanOptions options, HashSet<string> extensions)
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                long directoryId = 0; string directory = null;
                using (var q = db.Prepare("SELECT id,path FROM directories WHERE state=0 ORDER BY id LIMIT 1"))
                    if (q.Read()) { directoryId = q.GetInt64(0); directory = q.GetString(1); }
                if (directory == null) break;
                db.ExecuteWrite("UPDATE directories SET state=1 WHERE id=?", directoryId);
                if (IsWithin(directory, cacheDirectory))
                {
                    Issue(directory, "ActiveCatalog", "Loại duy nhất thư mục dữ liệu kỹ thuật của chính lượt quét đang ghi, tránh tự quét dữ liệu tăng liên tục.");
                    db.ExecuteWrite("UPDATE directories SET state=4 WHERE id=?", directoryId); continue;
                }
                try
                {
                    if (NativeFileSystem.HasReparseAncestor(directory))
                    {
                        Issue(directory, "DirectoryReference", "Thư mục liên kết/reparse: đã ghi nhận đường dẫn, không đi theo để tránh vòng lặp hoặc ra ngoài ổ đã chọn. Số file đích chưa được xác minh.");
                        db.ExecuteWrite("UPDATE directories SET state=4 WHERE id=?", directoryId); continue;
                    }
                    string identity = null;
                    try { identity = NativeFileSystem.GetDirectoryIdentity(directory); }
                    catch (Exception ex) {
                        if (!IsFileError(ex)) throw;
                        Issue(directory, "DirectoryIdentity", ex.Message);
                    }
                    if (!String.IsNullOrEmpty(identity))
                    {
                        identity = VolumeNamespace(directory) + "|" + identity;
                        if (db.ScalarLong("SELECT COUNT(*) FROM directories WHERE identity_key=? AND id<>?", identity, directoryId) != 0)
                        { db.ExecuteWrite("UPDATE directories SET state=2 WHERE id=?", directoryId); continue; }
                        db.ExecuteWrite("UPDATE directories SET identity_key=? WHERE id=?", identity, directoryId);
                    }
                    result.DirectoriesVisited++;
                    foreach (var entry in NativeFileSystem.EnumerateEntries(directory))
                    {
                        token.ThrowIfCancellationRequested();
                        if (entry.IsDirectory) { QueueDirectory(entry.FullPath); Report("Listing", entry.FullPath, false); continue; }
                        
                        var snapshot = new FileSnapshot { FullPath = entry.FullPath, Length = entry.Length,
                            LastWriteTimeUtc = entry.LastWriteTimeUtc, CreationTimeUtc = entry.CreationTimeUtc };
                        bool available = false, canHash = false; string reason = null;
                        try
                        {
                            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                            { reason = "File liên kết/cloud/reparse: đã ghi nhận metadata; không tự tải dữ liệu hoặc đi theo liên kết."; Issue(entry.FullPath, "FileReference", reason); }
                            else
                            {
                                snapshot = NativeFileSystem.CaptureSnapshot(entry.FullPath); available = true;
                                canHash = !String.IsNullOrEmpty(snapshot.IdentityKey) && snapshot.LinkCount > 0;
                                if (String.IsNullOrEmpty(snapshot.IdentityKey)) { reason = "Hệ thống file chưa cung cấp danh tính file để xác minh an toàn."; Issue(entry.FullPath, "IdentityUnavailable", reason); }
                                else if (snapshot.LinkCount == 0) { reason = "Không đọc được số liên kết."; Issue(entry.FullPath, "IdentityUnavailable", reason); }
                            }
                        }
                        catch (Exception ex) { if (!IsFileError(ex)) throw; reason = ex.Message; Issue(entry.FullPath, "MetadataUnreadable", reason); }
                        bool old = IsReviewSource(snapshot, options, extensions, result.CutoffUtc, available);
                        bool protect = !available || !canHash || (entry.Attributes & FileAttributes.System) != 0 || snapshot.FullPath.Length > 259 || IsCleanupProtected(snapshot.FullPath);
                        long id = db.AppendFile(snapshot, old, protect, canHash);
                        result.FilesDiscovered++; result.BytesDiscovered = AddSaturated(result.BytesDiscovered, snapshot.Length);
                        if (!available || reason != null)
                            db.ExecuteWrite("UPDATE files SET available=?,status_reason=? WHERE id=?", available, reason ?? "", id);
                        if (result.FilesDiscovered % 8192 == 0) { EnsureCatalogSpace(result.DatabasePath); Persist("running"); }
                        Report("Listing", snapshot.FullPath, false);
                    }
                    db.ExecuteWrite("UPDATE directories SET state=2 WHERE id=?", directoryId);
                }
                catch (Exception ex)
                {
                    if (!IsFileError(ex)) throw;
                    Issue(directory, "DirectoryUnreadable", ex.Message + " Số file chưa thấy trong thư mục này chưa xác định.");
                    db.ExecuteWrite("UPDATE directories SET state=3 WHERE id=?", directoryId);
                }
                Report("Listing", directory, false);
            }
        }

        internal static bool IsReviewSource(FileSnapshot file, ScanOptions options, HashSet<string> extensions, DateTime cutoff, bool available)
        {
            if (!options.FindOldSources || !extensions.Contains(Extension(file.FullPath))) return false;
            return available && KnownDate(file.LastWriteTimeUtc) && file.LastWriteTimeUtc < cutoff;
        }

        internal static bool KnownDate(DateTime value)
        {
            return value.Ticks > DateTime.FromFileTimeUtc(0).Ticks;
        }

        internal void Analyze(string path, CancellationToken cancellation, Action<ScanProgress> callback)
        {
            result = CatalogScanResult.Load(path);
            if (!result.CanClean) throw new IOException("Danh mục chưa quét xong.");
            progress = callback;
            token = cancellation;
            result.DuplicatePhaseFinished = false;
            result.FinishedUtc = DateTime.MinValue;
            using (db = new ScanDatabase(path, false))
            {
                if (db.GetInfo("analysis") != "0") throw new IOException("Hãy chọn danh mục gốc chưa phân tích.");
                db.OnSqlProgress(() => Report("Indexing", "Đang nhóm file trùng", false));
                db.ClearSelection();
                Persist("running");
                HashCandidates();
                GroupCandidates();
                result.DuplicatePhaseFinished = true;
                result.FinishedUtc = DateTime.UtcNow;
                db.SetInfo("analysis", "1");
                Persist(result.IssueCount == 0 ? "complete" : "partial");
            }
        }

        private void HashCandidates()
        {
            long lastId = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var page = ReadFiles("SELECT f.id," + SnapshotColumns("f.") + " FROM files f WHERE f.id>? AND f.available=1 AND f.can_hash=1 AND EXISTS(SELECT 1 FROM files o WHERE o.can_hash=1 AND o.available=1 AND o.length=f.length AND o.id<>f.id AND o.identity_key<>f.identity_key) ORDER BY f.id LIMIT ?", lastId, PageSize);
                if (page.Count == 0) break;
                foreach (var file in page)
                {
                    token.ThrowIfCancellationRequested(); lastId = file.Id;
                    try
                    {
                        if (NativeFileSystem.HasNamedStreams(file.Snapshot.FullPath))
                        {
                            string reason = "File có luồng dữ liệu NTFS bổ sung (ADS); chưa so sánh các luồng này, không kết luận trùng hoặc cho dọn.";
                            Issue(file.Snapshot.FullPath, "NamedStreams", reason);
                            db.ExecuteWrite("UPDATE files SET can_hash=0,protected_cleanup=1,status_reason=? WHERE id=?", reason, file.Id); continue;
                        }
                        var snap = file.Snapshot;
                        string hash = null;
                        if (snap.LinkCount > 1)
                        {
                            if (!NativeFileSystem.IsUnchanged(snap)) throw new IOException("Liên kết đã thay đổi khi kiểm tra.");
                            using (var prior = db.Prepare("SELECT hash FROM files WHERE link_count>1 AND identity_key=? AND length=? AND modified_utc=? AND created_utc=? AND link_count=? AND hash IS NOT NULL AND available=1 LIMIT 1"))
                            {
                                prior.Bind(snap.IdentityKey, snap.Length, snap.LastWriteTimeUtc.Ticks, snap.CreationTimeUtc.Ticks, (long)snap.LinkCount);
                                if (prior.Read()) hash = prior.GetString(0);
                            }
                        }
                        if (hash == null) { hash = Hash(snap); result.HashedFiles++; }
                        db.ExecuteWrite("UPDATE files SET hash=? WHERE id=?", hash, file.Id);
                    }
                    catch (Exception ex) { if (!IsFileError(ex)) throw; Invalidate(file, "ContentUnreadable", ex.Message); }
                    Report("Hashing", file.Snapshot.FullPath, false);
                }
                db.Commit(); Persist("running");
            }
        }

        // Content has already been hashed once per eligible file. Build candidate
        // groups from the catalog. CleanupGuard verifies the bytes before recycling.
        private void GroupCandidates()
        {
            token.ThrowIfCancellationRequested();
            Report("Indexing", "Đang nhóm các kết quả SHA-256 trong danh mục", true);
            db.ExecuteWrite("CREATE INDEX IF NOT EXISTS group_key ON groups(length,hash)");
            db.ExecuteWrite("CREATE INDEX IF NOT EXISTS keeper_order ON files(length,hash,modified_utc DESC,id)");
            db.ExecuteWrite("INSERT INTO groups(length,hash,member_count) SELECT length,hash,COUNT(*) FROM files WHERE available=1 AND hash IS NOT NULL GROUP BY length,hash HAVING COUNT(DISTINCT identity_key)>1");
            token.ThrowIfCancellationRequested();
            db.ExecuteWrite("UPDATE groups SET keeper_id=(SELECT id FROM files WHERE available=1 AND length=groups.length AND hash=groups.hash ORDER BY (link_count>1),modified_utc DESC,id LIMIT 1)");
            db.ExecuteWrite("UPDATE files SET group_id=COALESCE((SELECT id FROM groups WHERE groups.length=files.length AND groups.hash=files.hash),0) WHERE hash IS NOT NULL AND available=1");
            db.ExecuteWrite("UPDATE files SET keeper=1 WHERE id IN (SELECT keeper_id FROM groups)");
            db.ExecuteWrite("UPDATE files SET keeper=1 WHERE link_count>1 AND group_id>0 AND identity_key=(SELECT k.identity_key FROM groups g JOIN files k ON k.id=g.keeper_id WHERE g.id=files.group_id)");
            db.Commit();
        }
        private string Hash(FileSnapshot file)
        {
            token.ThrowIfCancellationRequested();
            if (!NativeFileSystem.IsUnchanged(file)) throw new IOException("File đã thay đổi trước khi đọc nội dung.");
            using (var stream = NativeFileSystem.OpenRead(file.FullPath, FileShare.ReadWrite | FileShare.Delete))
            using (var sha = SHA256.Create())
            {
                if (!NativeFileSystem.MatchesHandle(file, stream.SafeFileHandle)) throw new IOException("Danh tính file thay đổi khi mở.");
                var buffer = left;
                long remaining = file.Length;
                while (remaining > 0)
                {
                    token.ThrowIfCancellationRequested();
                    int count = stream.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                    if (count == 0) throw new IOException("File đã ngắn đi trong khi đọc.");
                    remaining -= count;
                    sha.TransformBlock(buffer, 0, count, buffer, 0);
                    result.BytesRead = AddSaturated(result.BytesRead, count); Report("Hashing", file.FullPath, false);
                }
                token.ThrowIfCancellationRequested(); sha.TransformFinalBlock(new byte[0], 0, 0);
                if (!NativeFileSystem.MatchesHandle(file, stream.SafeFileHandle) || !NativeFileSystem.IsUnchanged(file)) throw new IOException("File thay đổi trong khi đọc nội dung.");
                return BitConverter.ToString(sha.Hash).Replace("-", "");
            }
        }

        private void QueueDirectory(string path)
        { db.ExecuteWrite("INSERT OR IGNORE INTO directories(path,path_key,state) VALUES(?,?,0)", path, path); }
        private void Invalidate(CatalogFile file, string category, string reason)
        { Issue(file.Snapshot.FullPath, category, reason); db.ExecuteWrite("UPDATE files SET available=0,can_hash=0,selected=0,status_reason=? WHERE id=?", reason, file.Id); }
        private void Issue(string path, string category, string reason)
        { db.AppendIssue(path ?? "", category, reason); result.IssueCount++; }

        private void Persist(string status)
        {
            db.SetInfo("status", status); db.SetInfo("cutoff_utc", Number(result.CutoffUtc.Ticks));
            db.SetInfo("started_utc", Number(result.StartedUtc.Ticks)); db.SetInfo("finished_utc", Number(result.FinishedUtc.Ticks));
            db.SetInfo("files_discovered", Number(result.FilesDiscovered)); db.SetInfo("bytes_discovered", Number(result.BytesDiscovered));
            db.SetInfo("dirs_visited", Number(result.DirectoriesVisited)); db.SetInfo("hashed_files", Number(result.HashedFiles)); db.SetInfo("bytes_read", Number(result.BytesRead));
            db.SetInfo("issue_count", Number(result.IssueCount)); db.SetInfo("traversal_finished", result.TraversalFinished ? "1" : "0");
            db.SetInfo("duplicates_finished", result.DuplicatePhaseFinished ? "1" : "0"); db.SetInfo("failure_message", result.FailureMessage ?? ""); db.Commit();
        }
        private static string Number(long n) { return n.ToString(CultureInfo.InvariantCulture); }
        private void Report(string stage, string path, bool force)
        {
            if (progress == null) return; DateTime now = DateTime.UtcNow;
            if (!force && stage == previousStage && now < nextProgress) return;
            previousStage = stage; nextProgress = now.AddMilliseconds(200);
            progress(new ScanProgress { Stage = stage, CurrentPath = path, FilesScanned = result.FilesDiscovered,
                BytesScanned = result.BytesDiscovered, FilesHashed = result.HashedFiles, ContentBytesRead = result.BytesRead });
        }
        private static long AddSaturated(long a, long b) { return b > 0 && a > Int64.MaxValue - b ? Int64.MaxValue : a + Math.Max(0, b); }
        private static HashSet<string> NormalizeExtensions(IEnumerable<string> values)
        { var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase); if (values != null) foreach (var e in values) if (!String.IsNullOrWhiteSpace(e)) r.Add(e.Trim().StartsWith(".") ? e.Trim() : "." + e.Trim()); return r; }
        private static string Extension(string path)
        { int slash = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/')); int dot = path.LastIndexOf('.'); return dot > slash ? path.Substring(dot) : ""; }
        private static string VolumeNamespace(string path)
        {
            if (!path.StartsWith(@"\\", StringComparison.Ordinal)) return path.Substring(0, 2).ToUpperInvariant();
            int serverEnd = path.IndexOf('\\', 2);
            int shareEnd = serverEnd < 0 ? -1 : path.IndexOf('\\', serverEnd + 1);
            return (shareEnd < 0 ? path : path.Substring(0, shareEnd)).ToUpperInvariant();
        }
        private static bool IsWithin(string path, string parent)
        { return String.Equals(path, parent, StringComparison.OrdinalIgnoreCase) || path.StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        private static bool IsCleanupProtected(string path)
        {
            try { return ScanEngine.IsProtectedPath(path); }
            catch (PathTooLongException) { return true; }
            catch (ArgumentException) { return true; }
        }
        private static bool IsFileError(Exception ex)
        { return !(ex is ScanDatabaseException) && (ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException || ex is ArgumentException || ex is NotSupportedException || ex is System.ComponentModel.Win32Exception); }
        private static void EnsureCatalogSpace(string path)
        {
            string root = Path.GetPathRoot(path);
            if (!String.IsNullOrEmpty(root) && !root.StartsWith("\\") && new DriveInfo(root).AvailableFreeSpace < 128L * 1024 * 1024)
                throw new InvalidOperationException("Ổ lưu danh mục còn dưới 128 MB trống. Cần giải phóng dung lượng trước khi quét lại.");
        }
        private sealed class CatalogFile { public long Id; public FileSnapshot Snapshot; }
        private static string SnapshotColumns(string prefix)
        { return String.Join(",", new[] { "path", "length", "modified_utc", "created_utc", "identity_key", "link_count", "hash" }.Select(c => prefix + c).ToArray()); }
        private List<CatalogFile> ReadFiles(string sql, params object[] parameters)
        {
            var rows = new List<CatalogFile>();
            using (var q = db.Prepare(sql))
            {
                q.Bind(parameters);
                while (q.Read()) rows.Add(new CatalogFile { Id = q.GetInt64(0), Snapshot = new FileSnapshot {
                    FullPath = q.GetString(1), Length = q.GetInt64(2), LastWriteTimeUtc = new DateTime(q.GetInt64(3), DateTimeKind.Utc),
                    CreationTimeUtc = new DateTime(q.GetInt64(4), DateTimeKind.Utc), IdentityKey = q.GetString(5), LinkCount = (uint)q.GetInt64(6), Hash = q.GetString(7) } });
            }
            return rows;
        }
    }
}
