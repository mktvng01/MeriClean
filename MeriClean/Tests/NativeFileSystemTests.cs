using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using MeriClean;

internal static class NativeFileSystemTests
{
    private static string fixtureRoot;
    private static int assertions;

    private static int Main()
    {
        string fixtureParent = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "Tests", "fixtures"));
        fixtureRoot = Path.Combine(fixtureParent, "native-fs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixtureRoot);
        try
        {
            PathNormalization();
            EnumerationAndErrors();
            PermissionDeniedIsNotEmpty();
            LongPathsAndSnapshots();
            HiddenSystemFilesAndStreams();
            HardLinksAndLocks();
            LinkCatalog();
            JunctionMetadata();
            LargeSparseMetadata();
            EnumerationDisposesHandles();
            Console.WriteLine("PASS: " + assertions + " native filesystem assertions (long paths, hidden/system, ADS, hardlinks, junction, 5GB sparse metadata).");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally
        {
            // Every removed entry must remain inside this test's own GUID folder.
            string checkedRoot = NativeFileSystem.NormalizePath(fixtureRoot);
            if (checkedRoot.StartsWith(NativeFileSystem.NormalizePath(fixtureParent) + "\\", StringComparison.OrdinalIgnoreCase)
                && checkedRoot.Substring(checkedRoot.LastIndexOf('\\') + 1).StartsWith("native-fs-", StringComparison.Ordinal))
                DeleteFixture(checkedRoot);
        }
    }

    private static void Check(bool value, string message)
    {
        assertions++;
        if (!value) throw new Exception("Assertion failed: " + message);
    }

    private static void PathNormalization()
    {
        Check(NativeFileSystem.NormalizePath(@"c:/video/../clip.mp4") == @"C:\clip.mp4", "drive slash and dot segments normalized");
        Check(NativeFileSystem.NormalizePath(@"\\?\C:\video\..\clip.mp4") == @"C:\clip.mp4", "extended drive path round trip");
        Check(NativeFileSystem.NormalizePath(@"\\?\UNC\server\share\video\..\clip.mp4") == @"\\server\share\clip.mp4", "extended UNC round trip");
        Check(NativeFileSystem.ToExtendedPath(@"\\server\share\clip.mp4") == @"\\?\UNC\server\share\clip.mp4", "UNC native prefix correct");
        Check(NativeFileSystem.NormalizePath(@"C:\a\..\..\b") == @"C:\b", "dot-dot never escapes drive root");
        Check(NativeFileSystem.NormalizePath(@"\\server\share\a\..\..\b") == @"\\server\share\b", "dot-dot never escapes share root");
        Check(NativeFileSystem.NormalizePath(@"C:\folder. \clip. ") == @"C:\folder. \clip. ", "trailing spaces and dots preserved for native enumeration");
        Check(NativeFileSystem.NormalizePath(".") == NativeFileSystem.NormalizePath(Environment.CurrentDirectory), "relative path resolved");
        bool rejected = false;
        try { NativeFileSystem.NormalizePath(@"\\.\PhysicalDrive0"); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "device namespace rejected");
        rejected = false;
        try { NativeFileSystem.NormalizePath(@"\\?\GLOBALROOT\Device\HarddiskVolume1"); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "GLOBALROOT rejected");
        rejected = false;
        try { NativeFileSystem.NormalizePath(@"C:\a\*"); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "caller-supplied wildcards rejected");
    }

    private static void EnumerationAndErrors()
    {
        string empty = Folder("empty");
        Check(!NativeFileSystem.EnumerateEntries(empty).Any(), "empty directory is valid zero entries");
        string data = Folder("enumeration");
        Write(data + "\\ảnh tiếng Việt.mp4", new byte[] { 10, 20, 30 });
        Folder("enumeration\\subfolder");
        var entries = NativeFileSystem.EnumerateEntries(data).ToList();
        Check(entries.Count == 2 && entries.All(e => !e.FullPath.EndsWith("\\.") && !e.FullPath.EndsWith("\\..")), "all entries except pseudo dot entries returned");
        Check(entries.Single(e => !e.IsDirectory).Length == 3, "metadata includes full 64-bit length");
        Check(entries.Single(e => e.IsDirectory).FullPath.EndsWith("subfolder"), "directory entries exposed without recursive traversal");
        Check(!String.IsNullOrEmpty(NativeFileSystem.GetDirectoryIdentity(data)), "directory identity available");
        Check(NativeFileSystem.GetDirectoryIdentity(data) == NativeFileSystem.GetDirectoryIdentity(data.ToUpperInvariant()), "same actual directory identity independent of path case");
        bool threw = false;
        try { NativeFileSystem.EnumerateEntries(data + "\\missing").Count(); }
        catch (IOException ex) { threw = NativeFileSystem.GetNativeError(ex) == 3 || NativeFileSystem.GetNativeError(ex) == 2; }
        Check(threw, "missing directory errors propagate with native error code");
        Check(!NativeFileSystem.Exists(data + "\\missing") && !NativeFileSystem.DirectoryExists(data + "\\missing"), "existence checks return false for missing entries");
        threw = false;
        try { NativeFileSystem.EnumerateEntries(data + "\\ảnh tiếng Việt.mp4").Count(); } catch (IOException) { threw = true; }
        Check(threw, "file is never silently treated as empty directory");
    }

    private static void LongPathsAndSnapshots()
    {
        string directory = fixtureRoot;
        for (int i = 0; i < 7; i++)
        {
            directory += "\\" + i + "-" + new String('d', 62);
            if (!CreateDirectoryW(NativeFileSystem.ToExtendedPath(directory), IntPtr.Zero)) throw Win32Error("create long directory");
        }
        string path = directory + "\\source-tiếng-Việt.mp4";
        byte[] content = Enumerable.Range(0, 65537).Select(i => (byte)(i % 251)).ToArray();
        Write(path, content);
        Check(path.Length > 500, "fixture exceeds MAX_PATH without registry changes");
        var entry = NativeFileSystem.EnumerateEntries(directory).Single();
        Check(entry.FullPath == path && entry.Length == content.Length, "long file enumerated with full display path");
        var snap = NativeFileSystem.CaptureSnapshot(path);
        Check(snap.FullPath == path && snap.LinkCount == 1 && !String.IsNullOrEmpty(snap.IdentityKey), "long file identity and metadata captured");
        Check(NativeFileSystem.IsUnchanged(snap) && !NativeFileSystem.HasReparseAncestor(path), "long snapshot revalidation and ancestor checks work");
        using (var read = NativeFileSystem.OpenRead(path))
        {
            Check(NativeFileSystem.MatchesHandle(snap, read.SafeFileHandle), "long native read handle matches snapshot");
            var bytes = new byte[content.Length]; int total = 0; int count;
            while ((count = read.Read(bytes, total, bytes.Length - total)) > 0) total += count;
            Check(total == content.Length && content.SequenceEqual(bytes), "long file content read fully");
        }
        Write(path, new byte[] { 2, 3, 4 });
        Check(!NativeFileSystem.IsUnchanged(snap), "snapshot rejects modified long file");
    }

    private static void PermissionDeniedIsNotEmpty()
    {
        string directory = Folder("denied-listing");
        Write(directory + "\\must-not-disappear.mp4", new byte[] { 1, 2, 3 });
        var original = Directory.GetAccessControl(directory, AccessControlSections.Access);
        byte[] originalDescriptor = original.GetSecurityDescriptorBinaryForm();
        var denied = new DirectorySecurity();
        denied.SetSecurityDescriptorBinaryForm(originalDescriptor, AccessControlSections.Access);
        denied.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, FileSystemRights.ListDirectory,
            InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny));
        try
        {
            Directory.SetAccessControl(directory, denied);
            bool threw = false;
            try { NativeFileSystem.EnumerateEntries(directory).Count(); }
            catch (IOException ex) { threw = NativeFileSystem.GetNativeError(ex) == 5; }
            Check(threw, "ACL-denied directory is reported with native access-denied error, never empty success");
        }
        finally
        {
            var restored = new DirectorySecurity();
            restored.SetSecurityDescriptorBinaryForm(originalDescriptor, AccessControlSections.Access);
            Directory.SetAccessControl(directory, restored);
        }
        Check(NativeFileSystem.EnumerateEntries(directory).Count() == 1, "test restores ACL and fixture remains accessible");
    }

    private static void HiddenSystemFilesAndStreams()
    {
        string data = Folder("attributes");
        string path = data + "\\hidden-system.mp4";
        Write(path, new byte[] { 1, 2, 3, 4 });
        if (!SetFileAttributesW(NativeFileSystem.ToExtendedPath(path), 2 | 4)) throw Win32Error("set hidden/system");
        var entry = NativeFileSystem.EnumerateEntries(data).Single();
        Check((entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System), "hidden and system files included");
        Check(NativeFileSystem.CaptureSnapshot(path).Length == 4, "hidden/system snapshot readable");
        Check(!NativeFileSystem.HasNamedStreams(path), "default unnamed data stream not treated as ADS");
        using (var handle = CreateFileW(NativeFileSystem.ToExtendedPath(path) + ":MeriCleanFixture", 0x40000000, 7, IntPtr.Zero, 2, 0, IntPtr.Zero))
        {
            if (handle.IsInvalid) throw Win32Error("create fixture ADS");
            using (var stream = new FileStream(handle, FileAccess.Write)) stream.WriteByte(77);
        }
        Check(NativeFileSystem.HasNamedStreams(path), "named stream detected without confusing it with another file");
        bool threw = false;
        try { NativeFileSystem.HasNamedStreams(data + "\\missing.mp4"); } catch (IOException) { threw = true; }
        Check(threw, "ADS enumeration errors never appear as no ADS");
    }

    private static void HardLinksAndLocks()
    {
        string directory = Folder("hardlink");
        string original = directory + "\\original.mp4", link = directory + "\\linked.mp4";
        Write(original, new byte[] { 4, 5, 6, 7 });
        if (!CreateHardLinkW(NativeFileSystem.ToExtendedPath(link), NativeFileSystem.ToExtendedPath(original), IntPtr.Zero)) throw Win32Error("create hardlink");
        var first = NativeFileSystem.CaptureSnapshot(original); var second = NativeFileSystem.CaptureSnapshot(link);
        Check(first.LinkCount == 2 && second.LinkCount == 2 && first.IdentityKey == second.IdentityKey, "hardlinks share actual file identity and count");
        Check(NativeFileSystem.EnumerateEntries(directory).Count() == 2, "both hardlink names remain visible for scan coverage");
        using (var handle = CreateFileW(NativeFileSystem.ToExtendedPath(original), 0x40000000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero))
        {
            if (handle.IsInvalid) throw Win32Error("lock fixture");
            bool threw = false;
            try { using (NativeFileSystem.OpenRead(original)) { } }
            catch (IOException ex) { threw = NativeFileSystem.GetNativeError(ex) == 32; }
            Check(threw, "sharing violation reported as unreadable content, not empty file");
        }
        using (var stream = NativeFileSystem.OpenRead(original)) Check(stream.Length == 4, "read handle works after lock released");
    }

    private static void LinkCatalog()
    {
        var dir = Folder("links-scan");
        var original = Path.Combine(dir, "source.mov");
        var alias = Path.Combine(dir, "media.bin");
        Write(original, new byte[] { 2,4,6,8 });
        Check(CreateHardLinkW(alias, original, IntPtr.Zero), "create catalog hardlink");
        var opts = new ScanOptions(); opts.Roots.Add(dir);
        var token = System.Threading.CancellationToken.None;
        string dbPath = Path.Combine(fixtureRoot, "catalog", "links.sqlite");
        var scan = new CatalogScanner().Scan(opts, dbPath, token, null);
        Check(scan.CoverageComplete && scan.HashedFiles == 0, "aliases alone do not require hashing");
        using (var db = new ScanDatabase(dbPath, false))
        {
            var s = db.GetSummary();
            Check(s.LinkRows == 2 && s.LinkData == 1 && s.TotalBytes == 8 && s.UniqueBytes == 4 && s.DuplicateGroups == 0, "two names one object");
            var links = db.ReadLinks(0, 10);
            db.SetSelected(links[0].Id, true);
            Check(db.GetSummary().SelectedCount == 1 && db.GetSummary().SelectedBytes == 0, "one alias frees no space");
            bool prevented = false;
            try { db.SetSelected(links[1].Id, true); } catch(IOException) { prevented = true; }
            Check(prevented, "keep one alias without independent survivor");
        }
        File.Copy(original,Path.Combine(dir,"independent.mp4"));
        dbPath = Path.Combine(fixtureRoot, "catalog", "links-dup.sqlite");
        opts.FindDuplicates = false;
        scan = new CatalogScanner().Scan(opts, dbPath, token, null);
        Check(scan.IssueCount == 0 && scan.BytesRead == 0, "inventory hard links are not issues");
        new CatalogScanner().Analyze(dbPath,token,null);
        scan = CatalogScanResult.Load(dbPath);
        Check(scan.CoverageComplete && scan.HashedFiles == 2 && scan.BytesRead == 8, "hash once per independent object");
        using (var db = new ScanDatabase(dbPath, false))
        {
            var s = db.GetSummary();
            Check(s.DuplicateGroups == 1 && s.DuplicateRows == 3 && s.ReclaimableBytes == 4 && s.UniqueBytes == 8,"mixed duplicate group");
            db.SelectAll(false,true);
            Check(db.GetSummary().SelectedCount == 0, "no bulk link selection");
            var links = db.ReadLinks(0,10);
            foreach(var link in links) db.SetSelected(link.Id,true);
            Check(db.GetSummary().SelectedBytes == 4 && db.GetSummary().SelectedCount == 2, "count bytes once");
            var survivor = db.GetKeeper(links[0].GroupId.Value);
            using (CleanupGuard.Acquire(links[0].Snapshot,new[] { survivor.Snapshot },token)) {}
            Check(CreateHardLinkW(Path.Combine(fixtureRoot,"outside.mov"),original,IntPtr.Zero), "outside name");
            Check(!ScanEngine.IsUnchanged(links[0].Snapshot), "changed link count veto");
        }
        opts.FindDuplicates = true;
        dbPath = Path.Combine(fixtureRoot, "catalog", "outside.sqlite");
        scan = new CatalogScanner().Scan(opts, dbPath, token, null);
        using (var db = new ScanDatabase(dbPath,false))
        {
            foreach(var link in db.ReadLinks(0,10)) db.SetSelected(link.Id,true);
            Check(db.GetSummary().ReclaimableBytes == 0 && db.GetSummary().SelectedBytes == 0, "unseen link prevents space credit");
        }
    }

    private static void JunctionMetadata()
    {
        string directory = Folder("junction"), target = Folder("junction-target");
        string junction = directory + "\\linked";
        Directory.CreateDirectory(junction);
        Write(target + "\\asset.mp4", new byte[] { 8, 9 });
        using (var handle = CreateFileW(NativeFileSystem.ToExtendedPath(junction), 0x40000000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
        {
            if (handle.IsInvalid) throw Win32Error("open junction");
            byte[] substitute = Encoding.Unicode.GetBytes("\\??\\" + target), display = Encoding.Unicode.GetBytes(target);
            byte[] buffer = new byte[16 + substitute.Length + 2 + display.Length + 2];
            using (var memory = new MemoryStream(buffer))
            using (var writer = new BinaryWriter(memory))
            {
                writer.Write(0xA0000003u); writer.Write((ushort)(buffer.Length - 8)); writer.Write((ushort)0);
                writer.Write((ushort)0); writer.Write((ushort)substitute.Length); writer.Write((ushort)(substitute.Length + 2)); writer.Write((ushort)display.Length);
                writer.Write(substitute); writer.Write((ushort)0); writer.Write(display); writer.Write((ushort)0);
            }
            int returned;
            if (!DeviceIoControl(handle, 0x000900A4, buffer, buffer.Length, IntPtr.Zero, 0, out returned, IntPtr.Zero)) throw Win32Error("set junction");
        }
        var entry = NativeFileSystem.EnumerateEntries(directory).Single();
        Check(entry.IsDirectory && entry.ReparseTag == 0xA0000003 && (entry.Attributes & FileAttributes.ReparsePoint) != 0, "junction tag exposed, target not recursively enumerated");
        Check(NativeFileSystem.GetReparseTag(junction) == 0xA0000003, "direct reparse tag lookup correct");
        Check(NativeFileSystem.HasReparseAncestor(junction + "\\asset.mp4"), "reparse ancestor detected");
        bool threw = false;
        try { NativeFileSystem.GetDirectoryIdentity(junction); } catch (IOException) { threw = true; }
        Check(threw, "junction never assigned target directory identity");
        var snapshot = NativeFileSystem.CaptureSnapshot(junction + "\\asset.mp4");
        Check(!NativeFileSystem.IsUnchanged(snapshot), "cleanup revalidation rejects files reached through junction");
    }

    private static void LargeSparseMetadata()
    {
        string directory = Folder("large-sparse"), path = directory + "\\5gb-fixture.bin";
        long size = 5L * 1024 * 1024 * 1024 + 17;
        using (var handle = CreateFileW(NativeFileSystem.ToExtendedPath(path), 0x40000000, 7, IntPtr.Zero, 2, 0, IntPtr.Zero))
        {
            if (handle.IsInvalid) throw Win32Error("create sparse fixture");
            int returned;
            if (!DeviceIoControl(handle, 0x000900C4, null, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero)) throw Win32Error("mark sparse fixture (will not allocate 5GB)");
            using (var stream = new FileStream(handle, FileAccess.Write)) { stream.SetLength(size); stream.Seek(size - 1, SeekOrigin.Begin); stream.WriteByte(91); }
        }
        Check(NativeFileSystem.EnumerateEntries(directory).Single().Length == size, "enumeration length correct above 4GB");
        Check(NativeFileSystem.CaptureSnapshot(path).Length == size, "snapshot length correct above 4GB");
        using (var stream = NativeFileSystem.OpenRead(path))
        {
            stream.Seek(size - 1, SeekOrigin.Begin); Check(stream.ReadByte() == 91 && stream.Position == size, "native stream seeks and reads above 4GB");
        }
    }

    private static void EnumerationDisposesHandles()
    {
        string directory = Folder("streaming");
        for (int i = 0; i < 100; i++) Write(directory + "\\" + i + ".bin", new byte[] { 1 });
        for (int i = 0; i < 10; i++) NativeFileSystem.EnumerateEntries(directory).Take(1).Count();
        using (var process = Process.GetCurrentProcess())
        {
            process.Refresh(); int before = process.HandleCount;
            for (int i = 0; i < 600; i++) using (var iterator = NativeFileSystem.EnumerateEntries(directory).GetEnumerator())
                if (!iterator.MoveNext()) throw new Exception("Fixture unexpectedly empty.");
            process.Refresh(); int after = process.HandleCount;
            Check(after <= before + 8, "early cancellation/disposal closes native search handles (before " + before + ", after " + after + ")");
        }
        Check(NativeFileSystem.EnumerateEntries(directory).Count() == 100, "full streaming enumeration returns exact entry count");
    }

    private static string Folder(string name)
    {
        string folder = Path.Combine(fixtureRoot, name); Directory.CreateDirectory(folder); return folder;
    }
    private static void Write(string path, byte[] bytes)
    {
        using (var handle = CreateFileW(NativeFileSystem.ToExtendedPath(path), 0x40000000, 7, IntPtr.Zero, 2, 0, IntPtr.Zero))
        {
            if (handle.IsInvalid) throw Win32Error("write fixture");
            using (var stream = new FileStream(handle, FileAccess.Write)) stream.Write(bytes, 0, bytes.Length);
        }
    }
    private static Exception Win32Error(string operation) { return new IOException(operation + ": Windows " + Marshal.GetLastWin32Error()); }
    private static void DeleteFixture(string path)
    {
        string normal = NativeFileSystem.NormalizePath(path);
        string root = NativeFileSystem.NormalizePath(fixtureRoot);
        if (!String.Equals(normal, root, StringComparison.OrdinalIgnoreCase) && !normal.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Refusing fixture cleanup outside exact GUID root.");
        var attributes = NativeFileSystem.GetAttributes(path);
        if ((attributes & FileAttributes.Directory) != 0)
        {
            if ((attributes & FileAttributes.ReparsePoint) == 0)
                foreach (var entry in NativeFileSystem.EnumerateEntries(path)) DeleteFixture(entry.FullPath);
            if (!RemoveDirectoryW(NativeFileSystem.ToExtendedPath(path))) throw Win32Error("remove fixture directory");
        }
        else
        {
            SetFileAttributesW(NativeFileSystem.ToExtendedPath(path), 128);
            if (!DeleteFileW(NativeFileSystem.ToExtendedPath(path))) throw Win32Error("remove fixture file");
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)] private static extern bool CreateDirectoryW(string path, IntPtr security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)] private static extern bool RemoveDirectoryW(string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)] private static extern bool DeleteFileW(string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)] private static extern bool SetFileAttributesW(string path, uint attributes);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)] private static extern bool CreateHardLinkW(string name, string existing, IntPtr security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)] private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int inputSize, IntPtr output, int outputSize, out int bytes, IntPtr overlapped);
}
