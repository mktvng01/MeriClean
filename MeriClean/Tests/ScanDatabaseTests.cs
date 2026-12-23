using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MeriClean;

internal static class ScanDatabaseTests
{
    private static int checks;
    private static readonly DateTime Stamp = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static void Check(bool condition, string message)
    { checks++; if (!condition) throw new Exception("FAIL: " + message); }

    private static FileSnapshot Snapshot(string path, long size)
    {
        return new FileSnapshot { FullPath = path, Length = size, LastWriteTimeUtc = Stamp,
            CreationTimeUtc = Stamp.AddYears(-1), IdentityKey = "TEST:" + path, LinkCount = 1 };
    }

    private static int Main()
    {
        string fixtureParent = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "fixtures"));
        string fixture = Path.Combine(fixtureParent, "database-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        try
        {
            TestRoundTrip(Path.Combine(fixture, "roundtrip.sqlite"));
            TestUnknown(Path.Combine(fixture, "dates.sqlite"));
            TestPagingAndBatches(Path.Combine(fixture, "bulk.sqlite"));
            TestDiskFull(Path.Combine(fixture, "full.sqlite"));
            Console.WriteLine("PASS: " + checks + " scan-database assertions; native SQLite " + ScanDatabase.NativeVersion + ".");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally
        {
            string resolved = Path.GetFullPath(fixture);
            string allowed = fixtureParent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (resolved.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(resolved).StartsWith("database-", StringComparison.Ordinal))
                Directory.Delete(resolved, true);
        }
    }

    private static void TestUnknown(string path)
    {
        var options = new ScanOptions { FindOldSources = true };
        var file = Snapshot("test.jpg", 123);
        Check(!CatalogScanner.IsReviewSource(file, options, options.SourceExtensions, Stamp, true), "strict cutoff");
        file.LastWriteTimeUtc = Stamp.AddTicks(-1);
        Check(CatalogScanner.IsReviewSource(file, options, options.SourceExtensions, Stamp, true), "older by one tick");
        using (var db = new ScanDatabase(path))
        {
            file.LastWriteTimeUtc = DateTime.FromFileTimeUtc(0);
            Check(!CatalogScanner.IsReviewSource(file, options, options.SourceExtensions, Stamp, true), "1.3 skips age filtering without date");
            db.AppendFile(file, false, false);
            file.FullPath = "other.txt";
            Check(!CatalogScanner.IsReviewSource(file, options, options.SourceExtensions, Stamp, true), "non-media without date");
            db.ExecuteWrite("UPDATE files SET modified_utc=? WHERE id=1", Int64.MaxValue);
            db.Commit();
        }
        using (var db = new ScanDatabase(path, false))
        {
            Check(db.GetSummary().OldCount == 0 && db.ReadPage(true,0,500).Count == 0, "unknown date not old in 1.3");
            Check(MainForm.DisplayDate(db.ReadFile(1).Snapshot.LastWriteTimeUtc, true) == "", "invalid ticks blank");
        }
    }

    private static void TestRoundTrip(string path)
    {
        long first, extra, protectedId, longId;
        string longPath = "D:\\Source ảnh\\" + new String('x', 360) + "\\clip '日本語' 🎬.mp4";
        using (var db = new ScanDatabase(path))
        {
            Check(db.ScalarLong("PRAGMA cache_size") == -16384, "bounded SQLite page cache");
            Check(db.ScalarLong("PRAGMA temp_store") == 1, "temporary sorting stays on disk");
            db.AddRoot("D:\\"); db.SetInfo("status", "scanning");
            first = db.AppendFile(Snapshot("D:\\source\\clip.mp4", 4096), true, false);
            extra = db.AppendFile(Snapshot("D:\\source\\copy.mp4", 4096), true, false);
            protectedId = db.AppendFile(Snapshot("D:\\source\\protected.mp4", 4096), true, true);
            longId = db.AppendFile(Snapshot(longPath, 9L * 1024 * 1024 * 1024), true, true, false);
            db.AppendFile(Snapshot("D:\\case-sensitive\\Foo.png", 10), false, false);
            db.AppendFile(Snapshot("D:\\case-sensitive\\foo.png", 11), false, false);
            Check(db.ReadFile(longId).Snapshot.FullPath == longPath, "long Unicode/quoted paths round-trip exactly");
            Check(db.ReadFile(longId).Snapshot.Length == 9L * 1024 * 1024 * 1024, "file sizes exceed 32 bit");
            Check(db.ReadFile(longId).Snapshot.LastWriteTimeUtc == Stamp, "UTC ticks round trip");
            Check(db.ScalarLong("SELECT COUNT(*) FROM files WHERE path LIKE 'D:\\case-sensitive%'") == 2, "case-sensitive paths remain separate");
            long group = db.CreateGroup(4096, "hash-for-test-only");
            db.AssignGroup(first, group); db.AssignGroup(extra, group); db.AssignGroup(protectedId, group); db.SetKeeper(group, first); db.RefreshGroups();
            Check(db.GetKeeper(group).Id == first, "group keeper lookup");
            Check(db.ReadPage(false, 0, 500)[0].Id == first, "keeper sorts before spares");
            Check(db.GetSummary().DuplicateGroups == 1 && db.GetSummary().DuplicateRows == 3, "group totals");
            Check(db.GetSummary().ReclaimableBytes == 4096, "protected spare excluded from recoverable total");
            db.SelectAll(true, true);
            Check(db.GetSummary().SelectedCount == 1 && db.ReadFile(extra).Selected, "bulk selection protects keeper and protected files");
            db.SetSelected(first, true); db.SetSelected(protectedId, true);
            Check(!db.ReadFile(first).Selected && !db.ReadFile(protectedId).Selected, "individual selections also guard protected files");
            Check(db.ReadPage(true, 0, 500).Single(x => x.Id == extra).Selected, "cross-view selection shares canonical row");
            Check(db.ReadSelectedPage(0, 1).Single().Id == extra && db.ReadSelectedPage(extra, 1).Count == 0, "selected keyset page advances without repeats");
            db.SetSelected(extra, false); Check(db.GetSummary().SelectedCount == 0, "cross-view deselect clears one flag");
            db.SelectAll(false, true); Check(db.GetSummary().SelectedCount == 1, "duplicate bulk select guards keeper");
            db.ClearSelection(); Check(db.GetSummary().SelectedCount == 0, "clear selection");
            db.MarkUnavailable(extra); Check(!db.ReadFile(extra).Available && db.GetSummary().DuplicateRows == 2, "cleanup result reduces group");
            db.MarkUnavailable(protectedId); Check(db.ReadFile(first).GroupId == null && !db.ReadFile(first).Keeper, "single surviving group dissolves");
            db.SetSelected(first, true); Check(db.ReadFile(first).Selected, "former keeper may be reviewed as old media after group dissolves");
            db.ClearSelection();
            string reason = "Lỗi Unicode: ảnh 日本語\nline two\0tail";
            for (int i = 0; i < 250; i++) db.AppendIssue("D:\\blocked\\" + i, "AccessDenied", reason);
            Check(db.GetSummary().IssueCount == 250, "issues have no 100-entry truncation");
            Check(db.ReadIssuesPage(249, 10).Single().Reason == reason, "issue text preserves Unicode/newline/NUL");
            db.ExecuteWrite("INSERT INTO directories(path,path_key,state,identity_key) VALUES(?,?,0,?)", "D:\\A", "D:\\A", "directory-id");
            db.ExecuteWrite("INSERT OR IGNORE INTO directories(path,path_key,state,identity_key) VALUES(?,?,0,?)", "D:\\Alias", "D:\\Alias", "directory-id");
            Check(db.ScalarLong("SELECT COUNT(*) FROM directories") == 1, "directory queue identity deduplicates aliases");
            Check(db.ReadInventoryPage(0, 1000).Count == 6, "inventory includes unavailable entries");
            bool limitRejected = false; try { db.ReadPage(true, 0, 1001); } catch (ArgumentOutOfRangeException) { limitRejected = true; }
            Check(limitRejected, "unbounded result page rejected");
            db.Commit();
        }
        using (var db = new ScanDatabase(path, false))
        {
            Check(db.GetInfo("status") == "scanning", "uncompleted status persists without falsely reporting completed");
            Check(db.ReadFile(longId).Snapshot.FullPath == longPath, "reopen persisted long path");
            Check(db.GetSummary().FileCount == 6 && db.GetSummary().IssueCount == 250, "reopen persisted counts");
            db.SetInfo("rollback-test", "must not survive disposal");
        }
        using (var db = new ScanDatabase(path, false)) Check(db.GetInfo("rollback-test") == null, "uncommitted changes roll back on disposal");
    }

    private static void TestPagingAndBatches(string path)
    {
        const int records = 100000;
        var watch = Stopwatch.StartNew();
        long startingPrivate = Process.GetCurrentProcess().PrivateMemorySize64;
        using (var db = new ScanDatabase(path))
        {
            for (int i = 0; i < records; i++)
                db.AppendFile(Snapshot("D:\\synthetic-only\\" + i.ToString("D8") + ".mp4", (long)(i + 1) * 1024), i % 2 == 0, false);
            db.Commit();
            Check(db.GetSummary().FileCount == records, "100k metadata rows cataloged");
            Check(db.ReadPage(true, 49500, 500).Count == 500, "last old-media page present");
            Check(db.ReadInventoryPage(99500, 500).Last().Id == records, "deep inventory page preserves last row");
            long seen = 0, previous = 0;
            using (var query = db.Prepare("SELECT id FROM files ORDER BY id"))
                while (query.Read()) { long id = query.GetInt64(0); if (id <= previous) throw new Exception("stream order"); previous = id; seen++; }
            Check(seen == records, "statement streams every row without materializing list");
            db.SelectAll(true, true); db.Commit();
            Check(db.GetSummary().SelectedCount == 50000, "large bulk selection persisted");
            long selected = 0, last = 0;
            while (true)
            {
                var page = db.ReadSelectedPage(last, 500); if (page.Count == 0) break;
                selected += page.Count; last = page[page.Count - 1].Id;
            }
            Check(selected == 50000, "keyset pages enumerate all selected files");
        }
        watch.Stop();
        long endingPrivate = Process.GetCurrentProcess().PrivateMemorySize64;
        Console.WriteLine("100,000 synthetic metadata rows: " + watch.Elapsed.TotalSeconds.ToString("0.00") + " s; private bytes delta " + ((endingPrivate - startingPrivate) / 1048576.0).ToString("0.0") + " MiB. No source files read.");
    }

    private static void TestDiskFull(string path)
    {
        bool refused = false;
        using (var db = new ScanDatabase(path))
        {
            db.SetInfo("status", "scanning"); db.Commit();
            long max = db.ScalarLong("PRAGMA page_count") + 4;
            db.Execute("PRAGMA max_page_count=" + max);
            try
            {
                for (int i = 0; i < 10; i++) db.AppendIssue("D:\\test", "InjectedFull", new String('x', 32768));
                db.Commit();
            }
            catch (ScanDatabaseException error) { refused = (error.SqliteCode & 255) == 13; }
            Check(refused, "index disk-full propagates as fatal SQLite FULL");
        }
        using (var db = new ScanDatabase(path, false))
            Check(db.GetInfo("status") == "scanning", "disk-full index never reports completed");
    }
}
