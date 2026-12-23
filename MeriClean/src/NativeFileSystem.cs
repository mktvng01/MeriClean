using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MeriClean
{
    public sealed class NativeEntry
    {
        public string FullPath;
        public FileAttributes Attributes;
        public long Length;
        public DateTime LastWriteTimeUtc;
        public DateTime CreationTimeUtc;
        public uint ReparseTag;
        public bool IsDirectory { get { return (Attributes & FileAttributes.Directory) != 0; } }
    }

    /// <summary>
    /// Read-only Win32 file I/O. Enumeration is streaming, includes hidden/system
    /// entries, and does not impose the legacy .NET Framework MAX_PATH limit.
    /// Enumeration/metadata/read errors always propagate to the scan coverage log.
    /// </summary>
    public static class NativeFileSystem
    {
        private const uint InvalidAttributes = 0xFFFFFFFF;
        private const int ErrorFileNotFound = 2;
        private const int ErrorPathNotFound = 3;
        private const int ErrorNoMoreFiles = 18;
        private const int ErrorHandleEof = 38;
        private const int ErrorNotSupported = 50;
        private const int ErrorInvalidParameter = 87;
        private const uint OpenReparsePoint = 0x00200000;
        private const uint BackupSemantics = 0x02000000;
        private const uint SequentialScan = 0x08000000;

        public static IEnumerable<NativeEntry> EnumerateEntries(string directory)
        {
            string full = NormalizePath(directory);
            if ((GetAttributes(full) & FileAttributes.Directory) == 0)
                throw new IOException("Đường dẫn không phải thư mục: " + full);
            string pattern = ToExtendedPath(full).TrimEnd('\\') + "\\*";
            FindData data;
            SafeFindHandle search = FindFirstFileExW(pattern, 1, out data, 0, IntPtr.Zero, 2);
            int error = Marshal.GetLastWin32Error();
            if (search.IsInvalid && (error == ErrorInvalidParameter || error == ErrorNotSupported))
            {
                search.Dispose();
                search = FindFirstFileExW(pattern, 1, out data, 0, IntPtr.Zero, 0);
                error = Marshal.GetLastWin32Error();
            }
            if (search.IsInvalid)
            {
                search.Dispose();
                if (error == ErrorFileNotFound)
                {
                    // Empty directories have no matching entries. Check that the
                    // directory did not disappear between the two native calls.
                    if ((GetAttributes(full) & FileAttributes.Directory) == 0)
                        throw new IOException("Thư mục đã thay đổi trong lúc quét: " + full);
                    yield break;
                }
                throw Error("Không liệt kê được thư mục", full, error);
            }
            using (search)
            {
                while (true)
                {
                    if (data.FileName != "." && data.FileName != "..")
                    {
                        yield return new NativeEntry
                        {
                            FullPath = Append(full, data.FileName),
                            Attributes = (FileAttributes)data.Attributes,
                            Length = (data.Attributes & (uint)FileAttributes.Directory) != 0 ? 0 : Length(data.FileSizeHigh, data.FileSizeLow),
                            CreationTimeUtc = FileTime(data.CreationTime),
                            LastWriteTimeUtc = FileTime(data.LastWriteTime),
                            ReparseTag = (data.Attributes & (uint)FileAttributes.ReparsePoint) != 0 ? data.Reserved0 : 0
                        };
                    }
                    if (FindNextFileW(search, out data)) continue;
                    error = Marshal.GetLastWin32Error();
                    if (error != ErrorNoMoreFiles) throw Error("Không đọc hết được thư mục", full, error);
                    break;
                }
            }
        }

        public static FileAttributes GetAttributes(string path)
        {
            uint attributes = GetFileAttributesW(ToExtendedPath(path));
            if (attributes == InvalidAttributes) throw Error("Không đọc được thuộc tính", path, Marshal.GetLastWin32Error());
            return (FileAttributes)attributes;
        }

        public static bool Exists(string path)
        {
            try { GetAttributes(path); return true; }
            catch (Exception ex) { if (!ExpectedFileError(ex)) throw; return false; }
        }

        public static bool DirectoryExists(string path)
        {
            try { return (GetAttributes(path) & FileAttributes.Directory) != 0; }
            catch (Exception ex) { if (!ExpectedFileError(ex)) throw; return false; }
        }

        public static uint GetReparseTag(string path)
        {
            if ((GetAttributes(path) & FileAttributes.ReparsePoint) == 0) return 0;
            FindData data;
            using (var handle = FindFirstFileExW(ToExtendedPath(path), 1, out data, 0, IntPtr.Zero, 0))
            {
                if (handle.IsInvalid) throw Error("Không đọc được loại liên kết", path, Marshal.GetLastWin32Error());
                return data.Reserved0;
            }
        }

        public static bool HasNamedStreams(string path)
        {
            StreamData data;
            using (var search = FindFirstStreamW(ToExtendedPath(path), 0, out data, 0))
            {
                if (search.IsInvalid)
                {
                    int error = Marshal.GetLastWin32Error();
                    // Documented no-streams / filesystem-without-streams outcomes.
                    if (error == ErrorHandleEof || error == ErrorInvalidParameter) return false;
                    throw Error("Không kiểm tra được luồng dữ liệu phụ", path, error);
                }
                while (true)
                {
                    if (!String.Equals(data.StreamName, "::$DATA", StringComparison.OrdinalIgnoreCase)) return true;
                    if (FindNextStreamW(search, out data)) continue;
                    int error = Marshal.GetLastWin32Error();
                    if (error != ErrorHandleEof) throw Error("Không kiểm tra hết luồng dữ liệu phụ", path, error);
                    return false;
                }
            }
        }

        public static FileSnapshot CaptureSnapshot(string path)
        {
            string full = NormalizePath(path);
            using (var handle = CreateFileW(ToExtendedPath(full), 0, 7, IntPtr.Zero, 3, OpenReparsePoint | BackupSemantics, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw Error("Không đọc được thông tin file", full, Marshal.GetLastWin32Error());
                HandleInformation info;
                if (!GetFileInformationByHandle(handle, out info)) throw Error("Không đọc được định danh file", full, Marshal.GetLastWin32Error());
                if ((info.Attributes & ((uint)FileAttributes.Directory | (uint)FileAttributes.ReparsePoint)) != 0)
                    throw new IOException("Đường dẫn là thư mục hoặc file liên kết/reparse: " + full);
                return Snapshot(full, info);
            }
        }

        public static string GetDirectoryIdentity(string path)
        {
            string full = NormalizePath(path);
            using (var handle = CreateFileW(ToExtendedPath(full), 0, 7, IntPtr.Zero, 3, OpenReparsePoint | BackupSemantics, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw Error("Không đọc được định danh thư mục", full, Marshal.GetLastWin32Error());
                HandleInformation info;
                if (!GetFileInformationByHandle(handle, out info)) throw Error("Không đọc được định danh thư mục", full, Marshal.GetLastWin32Error());
                if ((info.Attributes & (uint)FileAttributes.Directory) == 0 || (info.Attributes & (uint)FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Không lấy định danh thư mục qua đường dẫn file hoặc liên kết: " + full);
                return Identity(info);
            }
        }

        public static bool IsUnchanged(FileSnapshot file)
        {
            if (file == null || String.IsNullOrEmpty(file.FullPath)) return false;
            try
            {
                if (HasReparseAncestor(file.FullPath)) return false;
                return Same(file, CaptureSnapshot(file.FullPath));
            }
            catch (Exception ex) { if (!ExpectedFileError(ex)) throw; return false; }
        }

        public static bool MatchesHandle(FileSnapshot expected, SafeFileHandle handle)
        {
            if (expected == null || handle == null || handle.IsInvalid || handle.IsClosed) return false;
            HandleInformation info;
            return GetFileInformationByHandle(handle, out info)
                && (info.Attributes & ((uint)FileAttributes.Directory | (uint)FileAttributes.ReparsePoint)) == 0
                && Same(expected, Snapshot(expected.FullPath, info));
        }

        public static FileStream OpenRead(string path)
        {
            return OpenRead(path, FileShare.Read);
        }

        public static FileStream OpenRead(string path, FileShare share)
        {
            string full = NormalizePath(path);
            var handle = CreateFileW(ToExtendedPath(full), 0x80000000, (uint)share, IntPtr.Zero, 3, SequentialScan | OpenReparsePoint, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error(); handle.Dispose();
                throw Error("Không đọc được nội dung file", full, error);
            }
            try
            {
                HandleInformation info;
                if (!GetFileInformationByHandle(handle, out info)) throw Error("Không đọc được thông tin file đang mở", full, Marshal.GetLastWin32Error());
                if ((info.Attributes & ((uint)FileAttributes.Directory | (uint)FileAttributes.ReparsePoint)) != 0)
                    throw new IOException("Không đọc nội dung qua file liên kết/reparse: " + full);
                return new FileStream(handle, FileAccess.Read, 4096, false);
            }
            catch { handle.Dispose(); throw; }
        }

        public static bool HasReparseAncestor(string path)
        {
            string current = NormalizePath(path);
            while (current != null)
            {
                if ((GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
                current = Parent(current);
            }
            return false;
        }

        public static int GetNativeError(Exception error)
        {
            while (error != null)
            {
                var win32 = error as Win32Exception;
                if (win32 != null) return win32.NativeErrorCode;
                error = error.InnerException;
            }
            return 0;
        }

        public static string ToExtendedPath(string path)
        {
            string full = NormalizePath(path);
            string extended = full.StartsWith("\\\\", StringComparison.Ordinal) ? "\\\\?\\UNC\\" + full.Substring(2) : "\\\\?\\" + full;
            if (extended.Length >= 32767) throw new PathTooLongException("Đường dẫn vượt giới hạn Unicode của Windows.");
            return extended;
        }

        public static string NormalizePath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("Đường dẫn không được để trống.", "path");
            string value = path.Replace('/', '\\');
            if (value.StartsWith("\\\\?\\UNC\\", StringComparison.OrdinalIgnoreCase)) value = "\\\\" + value.Substring(8);
            else if (value.StartsWith("\\\\?\\", StringComparison.Ordinal))
            {
                value = value.Substring(4);
                if (!IsDriveAbsolute(value)) throw new ArgumentException("Không hỗ trợ namespace thiết bị.", "path");
            }
            if (value.StartsWith("\\\\.\\", StringComparison.Ordinal) || value.IndexOf('\0') >= 0 || value.IndexOfAny(new[] { '*', '?', '"', '<', '>', '|' }) >= 0)
                throw new ArgumentException("Đường dẫn chứa ký tự hoặc namespace không hợp lệ.", "path");
            if (!IsDriveAbsolute(value) && !value.StartsWith("\\\\", StringComparison.Ordinal))
            {
                // Path.GetFullPath on Framework 4 rejects >260 characters; resolve
                // ordinary relative paths before lexical normalization instead.
                if (value.Length >= 2 && value[1] == ':')
                {
                    if (!Char.IsLetter(value[0])) throw new ArgumentException("Ký tự ổ đĩa không hợp lệ.", "path");
                    string driveBase = DriveCurrentDirectory(value.Substring(0, 2));
                    value = Append(driveBase, value.Substring(2));
                }
                else if (value.StartsWith("\\", StringComparison.Ordinal))
                {
                    string cwd = Environment.CurrentDirectory;
                    if (!IsDriveAbsolute(cwd)) throw new ArgumentException("Cần đường dẫn ổ đĩa hoặc UNC đầy đủ.", "path");
                    value = cwd.Substring(0, 2) + value;
                }
                else value = Append(Environment.CurrentDirectory, value);
            }
            string root; int start;
            ParseRoot(value, out root, out start);
            var parts = new List<string>();
            foreach (string component in value.Substring(start).Split('\\'))
            {
                if (component.Length == 0 || component == ".") continue;
                if (component == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
                if (component.IndexOf(':') >= 0) throw new ArgumentException("Không hỗ trợ đường dẫn luồng dữ liệu phụ làm file gốc.", "path");
                parts.Add(component);
            }
            string full = parts.Count == 0 ? root : root + String.Join("\\", parts.ToArray());
            if (full.Length > 32759) throw new PathTooLongException("Đường dẫn vượt giới hạn Unicode của Windows.");
            return full;
        }

        private static void ParseRoot(string path, out string root, out int start)
        {
            if (IsDriveAbsolute(path)) { root = Char.ToUpperInvariant(path[0]) + ":\\"; start = 3; return; }
            if (!path.StartsWith("\\\\", StringComparison.Ordinal)) throw new ArgumentException("Cần đường dẫn đầy đủ.", "path");
            int serverEnd = path.IndexOf('\\', 2);
            if (serverEnd <= 2) throw new ArgumentException("Đường dẫn UNC thiếu tên máy chủ hoặc thư mục chia sẻ.", "path");
            int shareEnd = path.IndexOf('\\', serverEnd + 1);
            if (shareEnd < 0) shareEnd = path.Length;
            if (shareEnd == serverEnd + 1) throw new ArgumentException("Đường dẫn UNC thiếu thư mục chia sẻ.", "path");
            root = path.Substring(0, shareEnd) + "\\"; start = shareEnd < path.Length ? shareEnd + 1 : shareEnd;
        }

        private static string Parent(string path)
        {
            string root; int start; ParseRoot(path, out root, out start);
            if (String.Equals(path.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return null;
            int last = path.LastIndexOf('\\');
            return last < root.Length ? root : path.Substring(0, last);
        }

        private static bool IsDriveAbsolute(string path)
        {
            return path.Length >= 3 && Char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\';
        }

        private static string DriveCurrentDirectory(string drive)
        {
            var buffer = new System.Text.StringBuilder(32768);
            uint length = GetFullPathNameW(drive + ".", (uint)buffer.Capacity, buffer, IntPtr.Zero);
            if (length == 0 || length >= buffer.Capacity) throw Error("Không xác định được thư mục hiện tại của ổ", drive, Marshal.GetLastWin32Error());
            return buffer.ToString();
        }

        private static string Append(string directory, string name) { return directory.TrimEnd('\\') + "\\" + name; }
        private static long Length(uint high, uint low)
        {
            ulong length = ((ulong)high << 32) | low;
            if (length > Int64.MaxValue) throw new IOException("Dung lượng file vượt giới hạn số nguyên 64 bit.");
            return (long)length;
        }
        private static DateTime FileTime(System.Runtime.InteropServices.ComTypes.FILETIME time)
        {
            long value = ((long)(uint)time.dwHighDateTime << 32) | (uint)time.dwLowDateTime;
            try { return DateTime.FromFileTimeUtc(value); }
            catch (ArgumentOutOfRangeException) { return DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc); }
        }
        private static FileSnapshot Snapshot(string path, HandleInformation info)
        {
            return new FileSnapshot { FullPath = path, Length = Length(info.FileSizeHigh, info.FileSizeLow),
                LastWriteTimeUtc = FileTime(info.LastWriteTime), CreationTimeUtc = FileTime(info.CreationTime),
                IdentityKey = Identity(info), LinkCount = info.NumberOfLinks };
        }
        private static string Identity(HandleInformation info)
        {
            // Some remote/non-Windows filesystems return zero when stable file IDs
            // are unavailable. Never turn that into a shared identity for all files.
            return info.FileIndexHigh == 0 && info.FileIndexLow == 0 ? null
                : info.VolumeSerialNumber.ToString("X8") + ":" + info.FileIndexHigh.ToString("X8") + info.FileIndexLow.ToString("X8");
        }
        private static bool Same(FileSnapshot expected, FileSnapshot actual)
        {
            return expected.Length == actual.Length && expected.LastWriteTimeUtc == actual.LastWriteTimeUtc
                && expected.CreationTimeUtc == actual.CreationTimeUtc && expected.LinkCount == actual.LinkCount
                && !String.IsNullOrEmpty(expected.IdentityKey) && expected.IdentityKey == actual.IdentityKey;
        }
        private static bool ExpectedFileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException
                || error is ArgumentException || error is NotSupportedException;
        }
        private static IOException Error(string operation, string path, int code)
        {
            var native = new Win32Exception(code);
            return new IOException(operation + ": " + path + " (Windows " + code + ": " + native.Message + ")", native);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FindData
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime, LastAccessTime, LastWriteTime;
            public uint FileSizeHigh, FileSizeLow, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string FileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string AlternateFileName;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StreamData
        {
            public long Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)] public string StreamName;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct HandleInformation
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime, LastAccessTime, LastWriteTime;
            public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
        }
        private sealed class SafeFindHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            private SafeFindHandle() : base(true) { }
            protected override bool ReleaseHandle() { return FindClose(handle); }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFindHandle FindFirstFileExW(string name, int infoLevel, out FindData data, int searchOperation, IntPtr filter, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool FindNextFileW(SafeFindHandle handle, out FindData data);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool FindClose(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern uint GetFileAttributesW(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFindHandle FindFirstStreamW(string name, int infoLevel, out StreamData data, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool FindNextStreamW(SafeFindHandle handle, out StreamData data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint desiredAccess, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out HandleInformation info);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern uint GetFullPathNameW(string path, uint bufferSize, System.Text.StringBuilder result, IntPtr filePart);
    }
}
