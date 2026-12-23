using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MeriClean;

internal static class RecycleIntegrationTest
{
    [STAThread]
    private static int Main()
    {
        string fixtureRoot = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "test-output", "fixture"));
        Directory.CreateDirectory(fixtureRoot);
        string path = Path.Combine(fixtureRoot, "recycle-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(path, "Disposable MeriClean integration test fixture. Created only for this recycle test.");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddYears(-3));
        Console.WriteLine("Generated fixture: " + path);
        ScanOptions options = new ScanOptions
        {
            Roots = new List<string> { fixtureRoot }, FindDuplicates = false, FindOldSources = true,
            SourceExtensions = new HashSet<string>(new[] { ".txt" }, StringComparer.OrdinalIgnoreCase)
        };
        FileSnapshot snapshot = new ScanEngine().Scan(options, CancellationToken.None, null).OldSources.Single(f => f.FullPath == path);
        RecycleResult result;
        using (CleanupGuard.Acquire(snapshot, null))
            result = RecycleService.RecycleFiles(new[] { path }, IntPtr.Zero).Single();
        Console.WriteLine("Success=" + result.Success + "; Cancelled=" + result.Cancelled + "; StillExists=" + File.Exists(path));
        Console.WriteLine("Native transfer flags=0x" + result.NativeTransferFlags.ToString("X8"));
        if (!String.IsNullOrEmpty(result.Error)) Console.WriteLine(result.Error);
        if (!result.Success || File.Exists(path))
        {
            Console.WriteLine("Recycle was not confirmed. The test never attempts a permanent-delete fallback.");
            return 1;
        }
        Console.WriteLine("Confirmed by Windows PostDeleteItem Recycle Bin item. No user files touched.");
        return 0;
    }
}
