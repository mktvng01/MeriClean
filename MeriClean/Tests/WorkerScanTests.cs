using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using MeriClean;

internal static class WorkerScanTests
{
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle handle, uint code, IntPtr input, int inputSize, IntPtr output, int outputSize, out int bytes, IntPtr overlapped);

    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

    static int Main(string[] args)
    {
        // Simulate a driver call that never returns and ignores the graceful stop.
        if (args.Length == 2 && args[0] == "--scan-worker")
        { Thread.Sleep(Timeout.Infinite); return 1; }
        string root = Path.Combine(Environment.CurrentDirectory, "test-output", "worker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string data = Directory.CreateDirectory(Path.Combine(root, "data")).FullName;
            string session = Directory.CreateDirectory(Path.Combine(root, "session")).FullName;
            var options = new ScanOptions { FindOldSources = true };
            options.Roots.Add(data);
            options.Roots.Add(Path.Combine(data, ".git"));
            long huge = 4L << 40;
            using (var f = File.Create(Path.Combine(data, "large.sparse")))
            {
                int bytes;
                Check(DeviceIoControl(f.SafeFileHandle, 0x900C4, IntPtr.Zero, 0, IntPtr.Zero, 0, out bytes, IntPtr.Zero), "Sparse marking failed");
                f.SetLength(huge);
            }
            // Duplicates on either side of a page boundary, plus hidden .git entries.
            string nested = Directory.CreateDirectory(Path.Combine(data, ".git")).FullName;
            for(int i=0; i<270; i++) File.WriteAllText(Path.Combine(nested, i+".jpg"), "match");
            string locked = Path.Combine(data, "locked.bin");
            File.WriteAllText(locked, "match");
            string catalog = Path.Combine(session, "catalog.sqlite");
            File.SetLastWriteTimeUtc(Path.Combine(nested, "0.jpg"), DateTime.UtcNow.AddYears(-3));
            string listingDb = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "inventory")).FullName, "catalog.sqlite");
            options.FindDuplicates = false;
            var listing = ScanWorker.Run(Path.GetFullPath(args[0]), options, listingDb, CancellationToken.None, p => {});
            Check(listing.TraversalFinished && listing.FilesDiscovered == 272 && listing.BytesDiscovered == huge + 271 * 5 &&
                listing.HashedFiles == 0 && listing.BytesRead == 0, "1.3 inventory stops without reading contents");
            File.Copy(listingDb, catalog);
            bool listed = false;
            long contentPulse = 0;
            CatalogScanResult result;
            using (var guard = File.Open(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                result = ScanWorker.Run(Path.GetFullPath(args[0]), new ScanOptions(), catalog, CancellationToken.None, p => {
                    if (p.Stage == "Listing") listed = true;
                    if (p.ContentBytesRead > contentPulse) contentPulse = p.ContentBytesRead;
                });
            Check(result.CanClean && !result.CoverageComplete, "locked file should leave reported partial coverage: " + result.FailureMessage);
            Check(result.FilesDiscovered == 272 && result.BytesDiscovered == huge + 271 * 5, "all discovered beyond 3.44 TB");
            Check(!listed && contentPulse > 0 && result.BytesRead == 270 * 5 && result.HashedFiles == 270, "one traversal and bounded hashing");
            using (var db = new ScanDatabase(catalog, false))
            {
                Check(db.GetSummary().DuplicateRows == 270 && db.GetSummary().DuplicateGroups == 1, "full duplicate group across pages");
                Check(db.GetSummary().OldCount == 1 && db.ReadPage(true,0,1)[0].GroupId.HasValue, "same scan finds old and duplicate");
                Check(db.ScalarLong("SELECT COUNT(*) FROM issues WHERE path=?", locked) > 0, "locked path reported");
            }
            // Grow a file during hashing. The scanner must stop at its captured
            // size and record the change before publishing a duplicate group.
            string live = Directory.CreateDirectory(Path.Combine(root, "live")).FullName;
            var block = new byte[4 * 1024 * 1024];
            File.WriteAllBytes(Path.Combine(live, "a"), block);
            File.WriteAllBytes(Path.Combine(live, "b"), block);
            var liveOptions = new ScanOptions(); liveOptions.Roots.Add(live);
            bool changed = false;
            string liveDb = Path.Combine(root, "live-session", "catalog.sqlite");
            var liveResult = new CatalogScanner().Scan(liveOptions, liveDb, CancellationToken.None, p => {
                if (p.Stage != "Hashing" || changed || p.ContentBytesRead == 0) return;
                changed = true;
                using (var append = new FileStream(p.CurrentPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                    append.Write(block, 0, block.Length);
            });
            Check(changed && !liveResult.Failed && liveResult.IssueCount > 0 && liveResult.BytesRead <= 2L * block.Length, "bounded reading of growing file");
            using (var db = new ScanDatabase(liveDb, false)) Check(db.GetSummary().DuplicateGroups == 0, "growing file excluded");
            string hung = Directory.CreateDirectory(Path.Combine(root, "hung")).FullName;
            var clock = Stopwatch.StartNew();
            using (var cts = new CancellationTokenSource(500))
            {
                try { ScanWorker.Run(Process.GetCurrentProcess().MainModule.FileName, options, Path.Combine(hung,"catalog.sqlite"), cts.Token, p=>{}); throw new Exception("cancel expected"); }
                catch (OperationCanceledException) { }
            }
            Check(clock.Elapsed.TotalSeconds < 12, "unresponsive worker did not stop");
            double cancelSeconds = clock.Elapsed.TotalSeconds;
            string timed = Path.Combine(Directory.CreateDirectory(Path.Combine(root,"timeout")).FullName,"catalog.sqlite");
            using (var db = new ScanDatabase(timed)) { db.SetInfo("status", "running"); db.Commit(); }
            var timedResult = ScanWorker.Run(Process.GetCurrentProcess().MainModule.FileName, options, timed, CancellationToken.None, p=>{}, TimeSpan.FromMilliseconds(500));
            Check(timedResult.Failed && !timedResult.CanClean && !timedResult.CoverageComplete && timedResult.IssueCount == 1, "watchdog persisted incomplete result");
            Console.WriteLine("PASS: EXE worker finished above 4 TiB logical inventory, 270 duplicates, inaccessible content recorded, growing file bounded, byte progress advanced. Forced cancellation "+cancelSeconds.ToString("0.0")+" s. Idle watchdog persisted incomplete result.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { Directory.Delete(root, true); }
    }
}
