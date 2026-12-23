using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MeriClean;

internal static class ScaleStressTests
{
    private static int Main(string[] args)
    {
        int count = args.Length > 0 ? Int32.Parse(args[0], CultureInfo.InvariantCulture) : 1000000;
        if (count < 1000 || count > 10000000) throw new ArgumentOutOfRangeException("count", "Use 1,000 to 10,000,000 synthetic metadata records.");
        string project = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", ".."));
        string allowed = Path.Combine(project, "Tests", "fixtures");
        string fixture = Path.Combine(allowed, "database-stress-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        string databasePath = Path.Combine(fixture, "catalog.sqlite");
        var watch = Stopwatch.StartNew();
        long privateStart = PrivateBytes(), peakPrivate = privateStart, peakWorking = 0;
        long oldCount = (count + 1L) / 2;
        long expectedBytes = count * 64L * 1024 * 1024;
        int checks = 0;
        try
        {
            using (var db = new ScanDatabase(databasePath))
            {
                db.SetInfo("status", "synthetic stress; no source contents read");
                for (int i = 0; i < count; i++)
                {
                    string path = "T:\\Synthetic-only\\" + (i / 10000).ToString("D4") + "\\source-" + i.ToString("D8") + (i % 100 == 0 ? "-ảnh-日本語" : "") + ".mp4";
                    db.AppendFile(new FileSnapshot { FullPath = path, Length = 64L * 1024 * 1024,
                        LastWriteTimeUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                        CreationTimeUtc = new DateTime(2019, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                        IdentityKey = "SYNTHETIC:" + i, LinkCount = 1 }, i % 2 == 0, false);
                    if ((i + 1) % 25000 == 0) Sample(ref peakPrivate, ref peakWorking);
                    if ((i + 1) % 250000 == 0) Console.WriteLine("Synthetic metadata inserted: " + (i + 1).ToString("N0"));
                }
                db.Commit();
                long group = db.CreateGroup(64L * 1024 * 1024, "synthetic-not-content-hash");
                db.AssignGroup(1, group); db.AssignGroup(2, group); db.SetKeeper(group, 2); db.RefreshGroups(); db.Commit();
                var summary = db.GetSummary();
                Check(summary.FileCount == count, "catalog count", ref checks);
                Check(summary.TotalBytes == expectedBytes, "64-bit logical byte total", ref checks);
                Check(summary.OldCount == oldCount, "old candidate count", ref checks);
                Check(db.ReadInventoryPage(count - 500, 500).Last().Id == count, "last inventory page", ref checks);
                Check(db.ReadPage(true, oldCount - 500, 500).Last().Id == (count % 2 == 0 ? count - 1 : count), "last old-media page", ref checks);
                Check(db.ReadPage(false, 0, 500).First().Id == 2, "keeper first on duplicate page", ref checks);
                db.SelectAll(true, true); db.Commit();
                summary = db.GetSummary();
                Check(summary.SelectedCount == oldCount, "bulk selection without materializing candidates", ref checks);
                long traversed = 0, lastId = 0;
                while (true)
                {
                    var page = db.ReadSelectedPage(lastId, 500); if (page.Count == 0) break;
                    Check(page[0].Id > lastId && page.Count <= 500, "bounded keyset selection page", ref checks);
                    traversed += page.Count; lastId = page[page.Count - 1].Id;
                }
                Check(traversed == oldCount, "all selected rows visited exactly once", ref checks);
                for (int i = 0; i < 50000; i++) db.AppendIssue("T:\\Synthetic\\" + i, "SyntheticIssue", "Generated coverage issue; not an error from an actual source file.");
                db.Commit();
                Check(db.GetSummary().IssueCount == 50000, "large issue catalog", ref checks);
                Check(db.ReadIssuesPage(49500, 500).Last().Id == 50000, "last issue page", ref checks);
                Check(db.ScalarText("PRAGMA quick_check") == "ok", "SQLite catalog consistency", ref checks);
                db.SetInfo("status", "synthetic stress passed"); db.Commit();
                Sample(ref peakPrivate, ref peakWorking);
            }
            using (var db = new ScanDatabase(databasePath, false))
            {
                Check(db.GetSummary().FileCount == count, "reopen count", ref checks);
                Check(db.GetSummary().SelectedCount == oldCount, "reopen persisted selections", ref checks);
            }
            watch.Stop();
            Check(peakPrivate - privateStart < 256L * 1024 * 1024, "private-memory growth below 256 MiB for disk-backed catalog", ref checks);
            long databaseBytes = new FileInfo(databasePath).Length;
            string reportDir = Path.Combine(project, "test-output", "scalability"); Directory.CreateDirectory(reportDir);
            string reportPath = Path.Combine(reportDir, "database-" + count.ToString(CultureInfo.InvariantCulture) + "-report.json");
            string report = "{\n  \"test\": \"disk-backed synthetic metadata; no source file bytes read\",\n" +
                "  \"records\": " + count + ",\n  \"logicalBytesOnly\": " + expectedBytes + ",\n  \"actualSourceBytesRead\": 0,\n" +
                "  \"checksPassed\": " + checks + ",\n  \"durationSeconds\": " + watch.Elapsed.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture) + ",\n" +
                "  \"peakPrivateBytes\": " + peakPrivate + ",\n  \"privateBytesGrowth\": " + (peakPrivate - privateStart) + ",\n  \"peakWorkingSetBytes\": " + peakWorking + ",\n" +
                "  \"databaseBytes\": " + databaseBytes + ",\n  \"nativeSQLite\": \"" + ScanDatabase.NativeVersion + "\",\n  \"passed\": true\n}\n";
            File.WriteAllText(reportPath, report, new UTF8Encoding(false));
            Console.WriteLine(report);
            Console.WriteLine("Report: " + reportPath);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally
        {
            string resolved = Path.GetFullPath(fixture);
            string permitted = Path.GetFullPath(allowed).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (resolved.StartsWith(permitted, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(resolved).StartsWith("database-stress-", StringComparison.Ordinal))
                Directory.Delete(resolved, true);
        }
    }
    private static long PrivateBytes() { using (var p = Process.GetCurrentProcess()) return p.PrivateMemorySize64; }
    private static void Sample(ref long peakPrivate, ref long peakWorking)
    { using (var p = Process.GetCurrentProcess()) { peakPrivate = Math.Max(peakPrivate, p.PrivateMemorySize64); peakWorking = Math.Max(peakWorking, p.WorkingSet64); } }
    private static void Check(bool value, string message, ref int checks)
    { checks++; if (!value) throw new Exception("FAIL: " + message); }
}
