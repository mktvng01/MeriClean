using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MeriClean;

internal static class CleanupGuardTests
{
    private static int assertions;
    private static void Assert(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new Exception(message);
    }
    private static bool ThrowsIo(Action action)
    {
        try { action(); return false; }
        catch (IOException) { return true; }
    }

    [STAThread]
    private static int Main()
    {
        string fixtureRoot = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "test-output", "fixture"));
        string directory = Path.Combine(fixtureRoot, "guard-" + Guid.NewGuid().ToString("N"));
        string selectedPath = Path.Combine(directory, "selected.bin");
        string keeperPath = Path.Combine(directory, "keeper.bin");
        Directory.CreateDirectory(directory);
        try
        {
            string content = new String('a', 4096);
            File.WriteAllText(selectedPath, content);
            File.WriteAllText(keeperPath, content);
            ScanResult scan = new ScanEngine().Scan(new ScanOptions { Roots = new List<string> { directory } }, CancellationToken.None, null);
            Assert(scan.DuplicateGroups.Count == 1, "The fixture must contain one duplicate group.");
            FileSnapshot selected = scan.DuplicateGroups[0].Files.Single(f => f.FullPath == selectedPath);
            FileSnapshot keeper = scan.DuplicateGroups[0].Files.Single(f => f.FullPath == keeperPath);
            using (CleanupGuard.Acquire(selected, new[] { keeper }))
            {
                Assert(ThrowsIo(delegate { using (FileStream writer = new FileStream(keeperPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { } }), "Keeper must remain protected against writes.");
                Assert(ThrowsIo(delegate { File.Delete(keeperPath); }), "Keeper must remain protected against deletion.");
                Assert(ThrowsIo(delegate { using (FileStream writer = new FileStream(selectedPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { } }), "Selected candidate must remain protected against writes.");
            }
            using (FileStream writable = new FileStream(keeperPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { }
            Assert(ThrowsIo(delegate { using (CleanupGuard.Acquire(selected, new[] { selected })) { } }), "The protected keeper cannot clean itself.");

            // Equal-size edits can preserve timestamps. Comparing bytes under locks
            // must still reject such a keeper.
            File.WriteAllText(keeperPath, new String('b', 4096));
            File.SetLastWriteTimeUtc(keeperPath, keeper.LastWriteTimeUtc);
            Assert(ScanEngine.IsUnchanged(keeper), "Fixture must preserve snapshot metadata for the byte comparison check.");
            Assert(ThrowsIo(delegate { using (CleanupGuard.Acquire(selected, new[] { keeper })) { } }), "Changed keeper content must reject cleanup.");
            using (FileStream writable = new FileStream(keeperPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { }
            Assert(true, "A failed acquisition releases its keeper lock.");
            using (CleanupGuard.Acquire(selected, null))
                Assert(ThrowsIo(delegate { using (FileStream writer = new FileStream(selectedPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { } }), "Old-media candidates also deny writes during cleanup.");
            Console.WriteLine("Cleanup guard: " + assertions + " assertions passed.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally
        {
            // Only files created by this test, in its GUID-named fixture directory.
            if (File.Exists(selectedPath)) File.Delete(selectedPath);
            if (File.Exists(keeperPath)) File.Delete(keeperPath);
            if (Directory.Exists(directory)) Directory.Delete(directory, false);
        }
    }
}
