using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MeriClean
{
    public enum SourceAgeBasis { LastModified, Created }

    public sealed class ScanOptions
    {
        public List<string> Roots = new List<string>();
        public bool FindDuplicates = true;
        public bool FindOldSources = false;
        public int SourceAgeYears = 2;
        public SourceAgeBasis AgeBasis = SourceAgeBasis.LastModified;
        public HashSet<string> SourceExtensions = new HashSet<string>(new[]
        {
            ".mp4", ".mov", ".mkv", ".avi", ".wmv", ".m4v", ".webm", ".mpg", ".mpeg", ".mts", ".m2ts", ".mxf", ".3gp",
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".heic", ".heif", ".dng", ".cr2", ".cr3",
            ".nef", ".arw", ".orf", ".rw2", ".raf", ".psd", ".psb", ".exr", ".dpx"
        }, StringComparer.OrdinalIgnoreCase);
        public List<string> ExcludedDirectories = new List<string>();
        // Useful for reproducible reports and tests. The UI normally leaves this unset.
        public DateTime? NowUtc;
    }

    public class FileSnapshot
    {
        public string FullPath;
        public long Length;
        public DateTime LastWriteTimeUtc;
        public DateTime CreationTimeUtc;
        public string IdentityKey;
        public string Hash;
        public uint LinkCount;
    }

    public sealed class SourceCandidate : FileSnapshot { }

    public sealed class DuplicateGroup
    {
        public string Id;
        public List<FileSnapshot> Files = new List<FileSnapshot>();
        public long Size;
    }

    public sealed class ScanProgress
    {
        public long ContentBytesRead;
        public string Stage;
        public string CurrentPath;
        public long FilesScanned;
        public long BytesScanned;
        public long FilesHashed;
    }

    public sealed class ScanResult
    {
        public List<DuplicateGroup> DuplicateGroups = new List<DuplicateGroup>();
        public List<SourceCandidate> OldSources = new List<SourceCandidate>();
        public long FilesScanned;
        public long BytesScanned;
        public long FilesHashed;
        public int SkippedCount;
        public List<string> Warnings = new List<string>();
        public bool Cancelled;
        public DateTime CutoffUtc;
    }

    /// <summary>Read-only scanner. It never removes or modifies scanned files.</summary>
    public sealed class ScanEngine
    {
        private const int BufferSize = 1024 * 1024;
        private const int MaxWarnings = 100;
        private static readonly HashSet<string> ProtectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "$Recycle.Bin", "System Volume Information", ".git", "$Windows.~BT", "$Windows.~WS",
            "Windows.old", "Config.Msi", "Recovery"
        };
        private static readonly List<string> ProtectedRoots = BuildProtectedRoots();

        public ScanResult Scan(ScanOptions options, CancellationToken cancellationToken, Action<ScanProgress> progress)
        {
            if (options == null) throw new ArgumentNullException("options");
            if (!options.FindDuplicates && !options.FindOldSources)
                throw new ArgumentException("Choose at least one scan mode.");
            if (options.FindOldSources && (options.SourceAgeYears < 1 || options.SourceAgeYears > 100))
                throw new ArgumentException("The source age must be between 1 and 100 years.");
            var extensions = NormalizeExtensions(options.SourceExtensions);
            if (options.FindOldSources && extensions.Count == 0)
                throw new ArgumentException("Specify source file extensions before enabling source cleanup.");

            var result = new ScanResult();
            var now = options.NowUtc.HasValue ? options.NowUtc.Value.ToUniversalTime() : DateTime.UtcNow;
            result.CutoffUtc = now.AddYears(-options.SourceAgeYears);
            var roots = NormalizeRoots(options.Roots);
            if (roots.Count == 0) throw new ArgumentException("Choose an existing folder or drive.");
            var excluded = NormalizePaths(options.ExcludedDirectories);
            excluded.Add(CleanPath(AppDomain.CurrentDomain.BaseDirectory));
            var bySize = new Dictionary<long, List<FileSnapshot>>();
            var stack = new Stack<string>(roots.AsEnumerable().Reverse());
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nextProgress = DateTime.MinValue;
            string lastStage = null;

            Action<string, string, bool> report = delegate(string stage, string path, bool force)
            {
                if (progress == null) return;
                var time = DateTime.UtcNow;
                if (!force && stage == lastStage && time < nextProgress) return;
                lastStage = stage;
                nextProgress = time.AddMilliseconds(120);
                progress(new ScanProgress
                {
                    Stage = stage, CurrentPath = path, FilesScanned = result.FilesScanned,
                    BytesScanned = result.BytesScanned, FilesHashed = result.FilesHashed
                });
            };

            try
            {
                while (stack.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var directory = stack.Pop();
                    if (!visited.Add(directory)) continue;
                    if (IsProtectedPath(directory) || IsExcluded(directory, excluded))
                    {
                        result.SkippedCount++;
                        continue;
                    }
                    try
                    {
                        if (HasReparsePoint(directory))
                        {
                            Skip(result, directory, "Skipped a symbolic link or junction.");
                            continue;
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!IsFileException(ex)) throw;
                        Skip(result, directory, ex.Message);
                        continue;
                    }

                    IEnumerator<string> entries = null;
                    try
                    {
                        entries = Directory.EnumerateFileSystemEntries(directory).GetEnumerator();
                        while (entries.MoveNext())
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var path = entries.Current;
                            try
                            {
                                var attributes = File.GetAttributes(path);
                                if ((attributes & FileAttributes.ReparsePoint) != 0)
                                {
                                    result.SkippedCount++;
                                    continue;
                                }
                                if ((attributes & FileAttributes.Directory) != 0)
                                {
                                    stack.Push(path);
                                    continue;
                                }
                                if (IsProtectedPath(path) || IsExcluded(path, excluded))
                                {
                                    result.SkippedCount++;
                                    continue;
                                }
                                var snapshot = CaptureSnapshot(path);
                                result.FilesScanned++;
                                result.BytesScanned += snapshot.Length;
                                // Hard links share storage; neither mode should advertise them as reclaimable copies.
                                if (snapshot.LinkCount > 1)
                                {
                                    result.SkippedCount++;
                                    report("Listing", path, false);
                                    continue;
                                }
                                if (options.FindDuplicates)
                                {
                                    List<FileSnapshot> sizeMatches;
                                    if (!bySize.TryGetValue(snapshot.Length, out sizeMatches))
                                    {
                                        sizeMatches = new List<FileSnapshot>();
                                        bySize.Add(snapshot.Length, sizeMatches);
                                    }
                                    sizeMatches.Add(snapshot);
                                }
                                if (options.FindOldSources && extensions.Contains(Path.GetExtension(path)))
                                {
                                    var ageDate = options.AgeBasis == SourceAgeBasis.Created
                                        ? snapshot.CreationTimeUtc : snapshot.LastWriteTimeUtc;
                                    if (ageDate < result.CutoffUtc)
                                        result.OldSources.Add(CopySource(snapshot));
                                }
                                report("Listing", path, false);
                            }
                            catch (Exception ex)
                            {
                                if (!IsFileException(ex)) throw;
                                Skip(result, path, ex.Message);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!IsFileException(ex)) throw;
                        Skip(result, directory, ex.Message);
                    }
                    finally { if (entries != null) entries.Dispose(); }
                    report("Listing", directory, false);
                }

                foreach (var bucket in bySize.Values.Where(b => b.Count > 1))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var byHash = new Dictionary<string, List<FileSnapshot>>(StringComparer.Ordinal);
                    foreach (var file in bucket)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        try
                        {
                            file.Hash = HashFile(file, cancellationToken, delegate { report("Hashing", file.FullPath, false); });
                            result.FilesHashed++;
                            List<FileSnapshot> matches;
                            if (!byHash.TryGetValue(file.Hash, out matches))
                            {
                                matches = new List<FileSnapshot>();
                                byHash.Add(file.Hash, matches);
                            }
                            matches.Add(file);
                        }
                        catch (Exception ex)
                        {
                            if (!IsFileException(ex)) throw;
                            Skip(result, file.FullPath, ex.Message);
                        }
                        report("Hashing", file.FullPath, false);
                    }
                    foreach (var hashBucket in byHash.Values.Where(b => b.Count > 1))
                    {
                        // SHA-256 narrows the candidates; byte comparison establishes equality.
                        var verified = new List<List<FileSnapshot>>();
                        foreach (var file in hashBucket)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            bool added = false;
                            foreach (var group in verified)
                            {
                                if (ContentsEqual(group[0], file, cancellationToken, delegate { report("Comparing", file.FullPath, false); }))
                                {
                                    group.Add(file);
                                    added = true;
                                    break;
                                }
                            }
                            if (!added && IsUnchanged(file)) verified.Add(new List<FileSnapshot> { file });
                            report("Comparing", file.FullPath, false);
                        }
                        foreach (var files in verified.Where(g => g.Count > 1))
                        {
                            // A later edit must never turn a stale result into an actionable group.
                            var current = files.Where(delegate(FileSnapshot candidate)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    report("Checking", candidate.FullPath, false);
                                    return IsUnchanged(candidate);
                                }).OrderBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase).ToList();
                            if (current.Count > 1)
                                result.DuplicateGroups.Add(new DuplicateGroup
                                {
                                    Id = files[0].Hash + "-" + result.DuplicateGroups.Count,
                                    Files = current,
                                    Size = current[0].Length
                                });
                        }
                    }
                }
                result.DuplicateGroups = result.DuplicateGroups.OrderByDescending(g => g.Size * (g.Files.Count - 1))
                    .ThenBy(g => g.Files[0].FullPath, StringComparer.OrdinalIgnoreCase).ToList();
                result.OldSources = result.OldSources.Where(delegate(SourceCandidate candidate)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        report("Checking", candidate.FullPath, false);
                        return IsUnchanged(candidate);
                    })
                    .OrderBy(f => options.AgeBasis == SourceAgeBasis.Created ? f.CreationTimeUtc : f.LastWriteTimeUtc).ToList();
                report("Done", "", true);
            }
            catch (OperationCanceledException)
            {
                result.Cancelled = true;
                result.DuplicateGroups.Clear();
                result.OldSources.Clear();
                report("Cancelled", "", true);
            }
            return result;
        }

        public static List<string> NormalizeRoots(IEnumerable<string> roots)
        {
            var paths = NormalizePaths(roots).Where(Directory.Exists).OrderBy(p => p.Length).ToList();
            var result = new List<string>();
            foreach (var path in paths)
                if (!result.Any(parent => IsWithin(path, parent))) result.Add(path);
            return result;
        }

        public static bool IsUnchanged(FileSnapshot file)
        {
            if (file == null || string.IsNullOrEmpty(file.FullPath)) return false;
            try
            {
                if (HasReparsePoint(file.FullPath)) return false;
                return SameSnapshot(file, CaptureSnapshot(file.FullPath));
            }
            catch (Exception ex)
            {
                if (!IsFileException(ex)) throw;
                return false;
            }
        }

        public static bool ContentsEqual(FileSnapshot a, FileSnapshot b, CancellationToken cancellationToken)
        {
            return ContentsEqual(a, b, cancellationToken, null);
        }

        private static bool ContentsEqual(FileSnapshot a, FileSnapshot b, CancellationToken cancellationToken, Action heartbeat)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (a == null || b == null || a.Length != b.Length || !IsUnchanged(a) || !IsUnchanged(b)) return false;
            try
            {
                using (var first = OpenRead(a.FullPath))
                using (var second = OpenRead(b.FullPath))
                {
                    if (!MatchesHandle(a, first.SafeFileHandle) || !MatchesHandle(b, second.SafeFileHandle)) return false;
                    var left = new byte[BufferSize];
                    var right = new byte[BufferSize];
                    while (true)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int countLeft = ReadBlock(first, left, cancellationToken);
                        int countRight = ReadBlock(second, right, cancellationToken);
                        if (countLeft != countRight) return false;
                        for (int i = 0; i < countLeft; i++) if (left[i] != right[i]) return false;
                        if (countLeft == 0) break;
                        if (heartbeat != null) heartbeat();
                    }
                    return MatchesHandle(a, first.SafeFileHandle) && MatchesHandle(b, second.SafeFileHandle);
                }
            }
            catch (Exception ex)
            {
                if (!IsFileException(ex)) throw;
                return false;
            }
        }

        public static bool IsProtectedPath(string path)
        {
            var fullPath = CleanPath(path);
            if (ProtectedRoots.Any(parent => IsWithin(fullPath, parent))) return true;
            return fullPath.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)
                .Any(part => ProtectedNames.Contains(part));
        }

        private static HashSet<string> NormalizeExtensions(IEnumerable<string> extensions)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (extensions == null) return result;
            foreach (var extension in extensions)
            {
                if (string.IsNullOrWhiteSpace(extension)) continue;
                var value = extension.Trim();
                if (!value.StartsWith(".")) value = "." + value;
                if (value.Length < 2 || value.IndexOfAny(new[] { '*', '?', '/', '\\', ':', ' ' }) >= 0)
                    throw new ArgumentException("Use explicit source extensions such as .cs or .py.");
                result.Add(value);
            }
            return result;
        }

        private static List<string> NormalizePaths(IEnumerable<string> paths)
        {
            var result = new List<string>();
            if (paths == null) return result;
            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                var clean = CleanPath(path);
                if (!result.Contains(clean, StringComparer.OrdinalIgnoreCase)) result.Add(clean);
            }
            return result;
        }

        private static string CleanPath(string path)
        {
            var fullPath = Path.GetFullPath(path);
            var root = Path.GetPathRoot(fullPath);
            return fullPath.Length > root.Length ? fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : fullPath;
        }

        private static bool IsWithin(string path, string parent)
        {
            return string.Equals(path, parent, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsExcluded(string path, List<string> excluded)
        {
            return excluded.Any(parent => IsWithin(path, parent));
        }

        private static List<string> BuildProtectedRoots()
        {
            var result = new List<string>();
            foreach (var folder in new[]
            {
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
                Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData
            })
            {
                var path = Environment.GetFolderPath(folder);
                if (!string.IsNullOrEmpty(path)) result.Add(CleanPath(path));
            }
            return result;
        }

        private static bool HasReparsePoint(string path)
        {
            string current = CleanPath(path);
            while (!string.IsNullOrEmpty(current))
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
                var parent = Path.GetDirectoryName(current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.Equals(current, parent, StringComparison.OrdinalIgnoreCase)) break;
                current = parent;
            }
            return false;
        }

        internal static FileSnapshot CaptureSnapshot(string path)
        {
            using (var handle = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw new IOException("Cannot read file metadata (Windows " + Marshal.GetLastWin32Error() + ").");
                ByHandleFileInformation information;
                if (!GetFileInformationByHandle(handle, out information)) throw new IOException("Cannot read file identity.");
                if ((information.FileAttributes & ((uint)FileAttributes.ReparsePoint | (uint)FileAttributes.Directory)) != 0)
                    throw new IOException("The path is a directory or a symbolic link.");
                return FromInformation(path, information);
            }
        }

        private static FileSnapshot FromInformation(string path, ByHandleFileInformation information)
        {
            return new FileSnapshot
            {
                FullPath = path,
                Length = ((long)information.FileSizeHigh << 32) | information.FileSizeLow,
                CreationTimeUtc = FileTime(information.CreationTime),
                LastWriteTimeUtc = FileTime(information.LastWriteTime),
                IdentityKey = information.VolumeSerialNumber.ToString("X8") + ":" + information.FileIndexHigh.ToString("X8") + information.FileIndexLow.ToString("X8"),
                LinkCount = information.NumberOfLinks
            };
        }

        private static bool SameSnapshot(FileSnapshot expected, FileSnapshot current)
        {
            return expected.Length == current.Length && expected.LastWriteTimeUtc == current.LastWriteTimeUtc
                && expected.CreationTimeUtc == current.CreationTimeUtc
                && expected.LinkCount == current.LinkCount
                && !string.IsNullOrEmpty(expected.IdentityKey) && expected.IdentityKey == current.IdentityKey;
        }

        internal static bool MatchesHandle(FileSnapshot file, SafeFileHandle handle)
        {
            ByHandleFileInformation info;
            return GetFileInformationByHandle(handle, out info) && SameSnapshot(file, FromInformation(file.FullPath, info));
        }

        private static FileStream OpenRead(string path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.SequentialScan);
        }

        private static string HashFile(FileSnapshot file, CancellationToken token, Action heartbeat)
        {
            token.ThrowIfCancellationRequested();
            if (!IsUnchanged(file)) throw new IOException("The file changed while scanning.");
            using (var stream = OpenRead(file.FullPath))
            using (var sha = SHA256.Create())
            {
                if (!MatchesHandle(file, stream.SafeFileHandle)) throw new IOException("The file changed while opening.");
                var buffer = new byte[BufferSize];
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer, 0, count, buffer, 0);
                    heartbeat();
                }
                token.ThrowIfCancellationRequested();
                sha.TransformFinalBlock(new byte[0], 0, 0);
                if (!MatchesHandle(file, stream.SafeFileHandle)) throw new IOException("The file changed while hashing.");
                return BitConverter.ToString(sha.Hash).Replace("-", "");
            }
        }

        private static int ReadBlock(Stream stream, byte[] buffer, CancellationToken token)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                token.ThrowIfCancellationRequested();
                int count = stream.Read(buffer, total, buffer.Length - total);
                if (count == 0) break;
                total += count;
            }
            return total;
        }

        private static SourceCandidate CopySource(FileSnapshot source)
        {
            return new SourceCandidate
            {
                FullPath = source.FullPath, Length = source.Length, LastWriteTimeUtc = source.LastWriteTimeUtc,
                CreationTimeUtc = source.CreationTimeUtc, IdentityKey = source.IdentityKey,
                Hash = source.Hash, LinkCount = source.LinkCount
            };
        }

        private static void Skip(ScanResult result, string path, string reason)
        {
            result.SkippedCount++;
            if (result.Warnings.Count < MaxWarnings) result.Warnings.Add(path + ": " + reason);
        }

        private static bool IsFileException(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException
                || ex is ArgumentException || ex is NotSupportedException;
        }

        private static DateTime FileTime(System.Runtime.InteropServices.ComTypes.FILETIME value)
        {
            return DateTime.FromFileTimeUtc(((long)(uint)value.dwHighDateTime << 32) | (uint)value.dwLowDateTime);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleFileInformation
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleFileInformation information);
    }
}
