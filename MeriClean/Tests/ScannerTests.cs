using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using MeriClean;

internal static class ScannerTests
{
    private static string fixtureRoot;
    private static readonly DateTime Now = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
    private static int assertions;

    private static int Main()
    {
        var fixtureParent = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "Tests", "fixtures"));
        fixtureRoot = Path.Combine(fixtureParent, "scanner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixtureRoot);
        try
        {
            DuplicateAndMediaFilters();
            OverlappingRoots();
            CancellationClearsResults();
            MetadataAndIdentityChanges();
            HardLinksDoNotInflateReclaimableSpace();
            SourceModesRequireExplicitFilters();
            SkipProtectedMetadataAndAppDirectory();
            ChangingFileDuringScanIsRejected();
            JunctionsAreNeverTraversed();
            Console.WriteLine("PASS: " + assertions + " scanner assertions.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
        finally
        {
            // This directory is created above with a unique name. Never clean any caller-supplied path.
            var resolved = Path.GetFullPath(fixtureRoot);
            if (resolved.StartsWith(fixtureParent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(resolved).StartsWith("scanner-", StringComparison.Ordinal)
                && Directory.Exists(resolved)) Directory.Delete(resolved, true);
        }
    }

    private static string Folder(string name)
    {
        var directory = Path.Combine(fixtureRoot, name);
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string FileWith(string directory, string name, byte[] content, DateTime modified)
    {
        var path = Path.Combine(directory, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, content);
        File.SetLastWriteTimeUtc(path, modified);
        return path;
    }

    private static ScanOptions Options(string root)
    {
        return new ScanOptions { Roots = new List<string> { root }, NowUtc = Now };
    }

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new Exception("Assertion failed: " + message);
    }

    private static void DuplicateAndMediaFilters()
    {
        var root = Folder("duplicate-media");
        byte[] content = Enumerable.Range(0, 4096).Select(i => (byte)(i % 251)).ToArray();
        FileWith(root, "a\\first.mp4", content, Now.AddYears(-3));
        FileWith(root, "b\\copy.MOV", content, Now.AddDays(-1));
        FileWith(root, "different.bin", new byte[content.Length], Now.AddDays(-1));
        FileWith(root, "old.jpg", new byte[] { 1, 2, 3 }, Now.AddYears(-3));
        FileWith(root, "recent.png", new byte[] { 4 }, Now.AddYears(-1));
        FileWith(root, "old.cs", new byte[] { 5, 6 }, Now.AddYears(-3));
        FileWith(root, "old.JPEG", new byte[] { 7, 8, 9, 10 }, Now.AddYears(-3));
        FileWith(root, "cutoff.png", new byte[] { 11, 12, 13, 14, 15 }, Now.AddYears(-2));
        var options = Options(root);
        options.FindOldSources = true;
        var result = new ScanEngine().Scan(options, CancellationToken.None, null);
        Check(!result.Cancelled && result.FilesScanned == 8, "all ordinary files enumerated once");
        Check(result.DuplicateGroups.Count == 1, "same content despite different names/extensions, same size alone is insufficient");
        Check(result.DuplicateGroups[0].Files.Count == 2 && result.DuplicateGroups[0].Size == 4096, "verified duplicate group records size");
        Check(result.FilesHashed == 3, "only equal-size candidates hashed");
        Check(result.OldSources.Count == 3, "only old media matched; code and exact cutoff excluded");
        Check(result.OldSources.All(f => f.LastWriteTimeUtc < result.CutoffUtc), "strict older-than boundary");
        Check(result.DuplicateGroups[0].Files.All(f => !string.IsNullOrEmpty(f.IdentityKey) && !string.IsNullOrEmpty(f.Hash)), "stable identity and hash retained");
        Check(ScanEngine.ContentsEqual(result.DuplicateGroups[0].Files[0], result.DuplicateGroups[0].Files[1], CancellationToken.None), "public byte verification succeeds");
        var defaultResult = new ScanEngine().Scan(Options(root), CancellationToken.None, null);
        Check(defaultResult.OldSources.Count == 0, "old media mode is disabled by default");

        options.FindDuplicates = false;
        options.AgeBasis = SourceAgeBasis.Created;
        foreach (var path in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.SetCreationTimeUtc(path, Now.AddDays(-1));
        var createdOld = Path.Combine(root, "recent.png");
        File.SetCreationTimeUtc(createdOld, Now.AddYears(-3));
        var creationResult = new ScanEngine().Scan(options, CancellationToken.None, null);
        Check(creationResult.OldSources.Count == 1 && creationResult.OldSources[0].FullPath == createdOld, "creation-time mode honors its selected basis");
    }

    private static void OverlappingRoots()
    {
        var root = Folder("overlap");
        FileWith(root, "nested\\first.bin", new byte[] { 1, 2 }, Now);
        FileWith(root, "second.bin", new byte[] { 1, 2 }, Now);
        var options = Options(root);
        options.Roots.Add(Path.Combine(root, "nested"));
        options.Roots.Add(root.ToUpperInvariant());
        var result = new ScanEngine().Scan(options, CancellationToken.None, null);
        Check(result.FilesScanned == 2 && result.DuplicateGroups.Single().Files.Count == 2, "overlapping and case-equivalent roots deduplicated");
        var neighbor = Folder("overlap-neighbor");
        var normalized = ScanEngine.NormalizeRoots(new[] { root, neighbor, Path.Combine(root, "nested") });
        Check(normalized.Count == 2, "path boundary prevents sibling-prefix exclusions");
    }

    private static void CancellationClearsResults()
    {
        var root = Folder("cancel");
        var large = new byte[3 * 1024 * 1024];
        large[large.Length - 1] = 87;
        FileWith(root, "one.mp4", large, Now.AddYears(-3));
        FileWith(root, "two.mp4", large, Now.AddYears(-3));
        var options = Options(root);
        options.FindOldSources = true;
        using (var source = new CancellationTokenSource())
        {
            source.Cancel();
            var early = new ScanEngine().Scan(options, source.Token, null);
            Check(early.Cancelled && early.DuplicateGroups.Count == 0 && early.OldSources.Count == 0, "pre-cancelled scan has no actionable results");
        }
        using (var source = new CancellationTokenSource())
        {
            bool hashing = false;
            var during = new ScanEngine().Scan(options, source.Token, delegate(ScanProgress progress)
            {
                if (progress.Stage == "Hashing") { hashing = true; source.Cancel(); }
            });
            Check(hashing && during.Cancelled, "cancellation is checked within streaming hash work");
            Check(during.DuplicateGroups.Count == 0 && during.OldSources.Count == 0, "cancelled partial results cannot be cleaned");
        }
    }

    private static void MetadataAndIdentityChanges()
    {
        var root = Folder("changed");
        FileWith(root, "one.bin", new byte[] { 1, 2, 3, 4 }, Now);
        FileWith(root, "two.bin", new byte[] { 1, 2, 3, 4 }, Now);
        var result = new ScanEngine().Scan(Options(root), CancellationToken.None, null);
        var one = result.DuplicateGroups.Single().Files[0];
        var two = result.DuplicateGroups.Single().Files[1];
        Check(ScanEngine.IsUnchanged(one), "initial snapshot unchanged");
        File.AppendAllText(one.FullPath, "changed");
        Check(!ScanEngine.IsUnchanged(one), "size/metadata changes invalidate snapshot");
        Check(!ScanEngine.ContentsEqual(one, two, CancellationToken.None), "changed duplicate fails final content verification");
        File.Move(two.FullPath, two.FullPath + ".original");
        File.WriteAllBytes(two.FullPath, new byte[] { 1, 2, 3, 4 });
        File.SetCreationTimeUtc(two.FullPath, two.CreationTimeUtc);
        File.SetLastWriteTimeUtc(two.FullPath, two.LastWriteTimeUtc);
        Check(!ScanEngine.IsUnchanged(two), "replacement file rejected even with restored timestamps and length");
    }

    private static void HardLinksDoNotInflateReclaimableSpace()
    {
        var root = Folder("hardlinks");
        var first = FileWith(root, "first.mp4", new byte[] { 1, 9, 2, 8 }, Now.AddYears(-3));
        var alias = Path.Combine(root, "alias.mp4");
        if (!CreateHardLink(alias, first, IntPtr.Zero)) throw new Exception("Could not create hard-link fixture: " + Marshal.GetLastWin32Error());
        FileWith(root, "independent.mp4", new byte[] { 1, 9, 2, 8 }, Now.AddYears(-3));
        var options = Options(root);
        options.FindOldSources = true;
        var result = new ScanEngine().Scan(options, CancellationToken.None, null);
        Check(result.DuplicateGroups.Count == 0 && result.SkippedCount == 2, "hard-link aliases not represented as reclaimable duplicate copies");
        Check(result.OldSources.Count == 1, "media age candidates also avoid shared-storage aliases");
    }

    private static void SourceModesRequireExplicitFilters()
    {
        var root = Folder("validation");
        var options = Options(root);
        options.FindOldSources = true;
        options.SourceExtensions.Clear();
        bool rejected = false;
        try { new ScanEngine().Scan(options, CancellationToken.None, null); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "empty media filter rejected");
        options.SourceExtensions.Add("*");
        rejected = false;
        try { new ScanEngine().Scan(options, CancellationToken.None, null); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "wildcard media filter rejected");
        options.SourceExtensions.Clear();
        options.SourceExtensions.Add("MP4");
        FileWith(root, "clip.mp4", new byte[] { 1 }, Now.AddYears(-3));
        var result = new ScanEngine().Scan(options, CancellationToken.None, null);
        Check(result.OldSources.Count == 1, "case-insensitive extensions normalize missing period");
    }

    private static void SkipProtectedMetadataAndAppDirectory()
    {
        var root = Folder("exclusions");
        FileWith(root, ".git\\objects\\metadata.mp4", new byte[] { 1, 2 }, Now.AddYears(-3));
        FileWith(root, "visible.mp4", new byte[] { 1, 2 }, Now.AddYears(-3));
        var ignored = Path.Combine(root, "ignore");
        FileWith(root, "ignore\\asset.mp4", new byte[] { 1, 2 }, Now.AddYears(-3));
        var options = Options(root);
        options.FindOldSources = true;
        options.ExcludedDirectories.Add(ignored);
        var result = new ScanEngine().Scan(options, CancellationToken.None, null);
        Check(result.FilesScanned == 1 && result.DuplicateGroups.Count == 0 && result.OldSources.Count == 1, "Git metadata and explicit excluded directories skipped");
        var appResult = new ScanEngine().Scan(Options(AppDomain.CurrentDomain.BaseDirectory), CancellationToken.None, null);
        Check(appResult.FilesScanned == 0, "running app directory always excluded");
    }

    private static void ChangingFileDuringScanIsRejected()
    {
        var root = Folder("scan-race");
        FileWith(root, "one.bin", new byte[] { 1, 2, 3 }, Now);
        FileWith(root, "two.bin", new byte[] { 1, 2, 3 }, Now);
        bool changed = false;
        var result = new ScanEngine().Scan(Options(root), CancellationToken.None, delegate(ScanProgress progress)
        {
            if (!changed && progress.Stage == "Listing" && File.Exists(progress.CurrentPath))
            {
                File.AppendAllText(progress.CurrentPath, "changed");
                changed = true;
            }
        });
        Check(changed && result.DuplicateGroups.Count == 0 && result.Warnings.Count > 0, "file mutation after enumeration excluded before duplicate results");
    }

    private static void JunctionsAreNeverTraversed()
    {
        var root = Folder("junction-scan");
        var external = Folder("junction-target");
        FileWith(root, "visible.mp4", new byte[] { 1, 2, 3 }, Now.AddYears(-3));
        FileWith(external, "external.mp4", new byte[] { 1, 2, 3 }, Now.AddYears(-3));
        var junction = Path.Combine(root, "linked-folder");
        Directory.CreateDirectory(junction);
        // Create an NTFS junction without requiring symbolic-link privileges.
        using (var handle = OpenDirectory(junction, 0x40000000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
        {
            if (handle.IsInvalid) throw new Exception("Could not open junction fixture.");
            var substitute = Encoding.Unicode.GetBytes("\\??\\" + external);
            var printName = Encoding.Unicode.GetBytes(external);
            var buffer = new byte[16 + substitute.Length + 2 + printName.Length + 2];
            using (var memory = new MemoryStream(buffer))
            using (var writer = new BinaryWriter(memory))
            {
                writer.Write(0xA0000003u);
                writer.Write((ushort)(buffer.Length - 8));
                writer.Write((ushort)0);
                writer.Write((ushort)0);
                writer.Write((ushort)substitute.Length);
                writer.Write((ushort)(substitute.Length + 2));
                writer.Write((ushort)printName.Length);
                writer.Write(substitute);
                writer.Write((ushort)0);
                writer.Write(printName);
                writer.Write((ushort)0);
            }
            int returned;
            if (!DeviceIoControl(handle, 0x000900A4, buffer, buffer.Length, IntPtr.Zero, 0, out returned, IntPtr.Zero))
                throw new Exception("Could not create junction fixture: " + Marshal.GetLastWin32Error());
        }
        try
        {
            var options = Options(root);
            options.FindOldSources = true;
            var result = new ScanEngine().Scan(options, CancellationToken.None, null);
            Check(result.FilesScanned == 1 && result.DuplicateGroups.Count == 0 && result.OldSources.Count == 1, "directory junction does not escape scan scope");
            var protectedSnapshot = new FileSnapshot
            {
                FullPath = Path.Combine(junction, "external.mp4"), Length = 3, LastWriteTimeUtc = Now.AddYears(-3)
            };
            Check(!ScanEngine.IsUnchanged(protectedSnapshot), "cleanup validation rejects reparse ancestors");
        }
        finally
        {
            // Remove only the link itself, never recursively traverse the linked target.
            if ((File.GetAttributes(junction) & FileAttributes.ReparsePoint) != 0) Directory.Delete(junction, false);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle OpenDirectory(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, byte[] inputBuffer, int inputSize,
        IntPtr outputBuffer, int outputSize, out int bytesReturned, IntPtr overlapped);
}
