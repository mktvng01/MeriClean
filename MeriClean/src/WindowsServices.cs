using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace MeriClean
{
    public sealed class VolumeInfo
    {
        public string RootPath { get; set; }
        public string Label { get; set; }
        public string DriveKind { get; set; }
        public string FileSystem { get; set; }
        public string PhysicalDiskNames { get; set; }
        public string MediaType { get; set; }
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
        public bool IsReady { get; set; }
        public bool CanScan { get; set; }
    }

    public sealed class DriveInventory
    {
        public List<VolumeInfo> Volumes { get; private set; }
        public int? PhysicalDiskCount { get; set; }
        public List<string> Warnings { get; private set; }
        public DriveInventory()
        {
            Volumes = new List<VolumeInfo>();
            Warnings = new List<string>();
        }
    }

    public static class DriveCatalog
    {
        private sealed class DiskDetail
        {
            public string Device;
            public string Model;
            public string Serial;
            public string Media = "Chưa xác định";
        }

        private sealed class StorageDetail
        {
            public string Model;
            public string Serial;
            public string Media;
        }

        // WMI is optional. Volume discovery still works if a provider is unavailable.
        public static DriveInventory Discover()
        {
            DriveInventory result = new DriveInventory();
            Dictionary<string, List<DiskDetail>> volumeDisks = new Dictionary<string, List<DiskDetail>>(StringComparer.OrdinalIgnoreCase);
            List<DiskDetail> physical = new List<DiskDetail>();
            try
            {
                using (ManagementObjectSearcher search = CreateSearch("root\\cimv2", "SELECT DeviceID, Model, SerialNumber FROM Win32_DiskDrive"))
                using (ManagementObjectCollection objects = search.Get())
                {
                    foreach (ManagementObject disk in objects)
                    {
                        using (disk)
                        {
                            DiskDetail detail = new DiskDetail { Device = ReadString(disk, "DeviceID"), Model = ReadString(disk, "Model"), Serial = ReadString(disk, "SerialNumber") };
                            physical.Add(detail);
                        }
                    }
                }
                result.PhysicalDiskCount = physical.Count;
            }
            catch (Exception ex)
            {
                result.Warnings.Add("Không đọc được số ổ vật lý: " + ex.Message);
            }

            if (physical.Count > 0)
            {
                try
                {
                    // Match by serial or unambiguous model; do not assume that a Storage
                    // Spaces DeviceId is a Win32_DiskDrive index.
                    List<StorageDetail> storage = new List<StorageDetail>();
                    using (ManagementObjectSearcher search = CreateSearch("root\\Microsoft\\Windows\\Storage", "SELECT FriendlyName, SerialNumber, MediaType FROM MSFT_PhysicalDisk"))
                    using (ManagementObjectCollection objects = search.Get())
                    {
                        foreach (ManagementObject disk in objects)
                        {
                            using (disk)
                            {
                                string media = Convert.ToString(disk["MediaType"]);
                                storage.Add(new StorageDetail { Model = ReadString(disk, "FriendlyName"), Serial = ReadString(disk, "SerialNumber"), Media = media == "4" ? "SSD" : media == "3" ? "HDD" : "Chưa xác định" });
                            }
                        }
                    }
                    foreach (DiskDetail disk in physical)
                    {
                        List<StorageDetail> matches = storage.Where(s => !String.IsNullOrWhiteSpace(disk.Serial) && Normalize(s.Serial) == Normalize(disk.Serial)).ToList();
                        if (matches.Count == 0 && !String.IsNullOrWhiteSpace(disk.Model))
                            matches = storage.Where(s => Normalize(s.Model) == Normalize(disk.Model)).ToList();
                        if (matches.Count == 1) disk.Media = matches[0].Media;
                    }
                }
                catch (Exception)
                {
                    result.Warnings.Add("Windows không cung cấp loại SSD/HDD. Các ổ này được ghi là Chưa xác định.");
                }

                try
                {
                    Dictionary<string, DiskDetail> partitionDisks = new Dictionary<string, DiskDetail>(StringComparer.OrdinalIgnoreCase);
                    using (ManagementObjectSearcher search = CreateSearch("root\\cimv2", "SELECT Antecedent, Dependent FROM Win32_DiskDriveToDiskPartition"))
                    using (ManagementObjectCollection objects = search.Get())
                    {
                        foreach (ManagementObject link in objects)
                        {
                            using (link)
                            {
                                string device = ReferenceId(ReadString(link, "Antecedent"));
                                string partition = ReferenceId(ReadString(link, "Dependent"));
                                DiskDetail disk = physical.FirstOrDefault(d => String.Equals(d.Device, device, StringComparison.OrdinalIgnoreCase));
                                if (disk != null) partitionDisks[partition] = disk;
                            }
                        }
                    }
                    using (ManagementObjectSearcher search = CreateSearch("root\\cimv2", "SELECT Antecedent, Dependent FROM Win32_LogicalDiskToPartition"))
                    using (ManagementObjectCollection objects = search.Get())
                    {
                        foreach (ManagementObject link in objects)
                        {
                            using (link)
                            {
                                string partition = ReferenceId(ReadString(link, "Antecedent"));
                                string volume = ReferenceId(ReadString(link, "Dependent"));
                                DiskDetail disk;
                                if (!partitionDisks.TryGetValue(partition, out disk)) continue;
                                List<DiskDetail> list;
                                if (!volumeDisks.TryGetValue(volume, out list)) volumeDisks[volume] = list = new List<DiskDetail>();
                                if (!list.Contains(disk)) list.Add(disk);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    result.Warnings.Add("Không ghép được một số phân vùng với ổ vật lý: " + ex.Message);
                }
            }

            foreach (DriveInfo drive in DriveInfo.GetDrives().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                VolumeInfo volume = new VolumeInfo
                {
                    RootPath = drive.Name,
                    Label = "",
                    FileSystem = "—",
                    DriveKind = KindName(drive.DriveType),
                    PhysicalDiskNames = "Chưa xác định",
                    MediaType = "Chưa xác định"
                };
                try
                {
                    volume.IsReady = drive.IsReady;
                    if (volume.IsReady)
                    {
                        volume.Label = drive.VolumeLabel;
                        volume.FileSystem = drive.DriveFormat;
                        volume.TotalBytes = drive.TotalSize;
                        volume.FreeBytes = drive.AvailableFreeSpace;
                        volume.CanScan = drive.DriveType == DriveType.Fixed || drive.DriveType == DriveType.Removable || drive.DriveType == DriveType.Network;
                    }
                }
                catch (Exception ex)
                {
                    result.Warnings.Add(drive.Name + " " + ex.Message);
                    volume.IsReady = false;
                }
                List<DiskDetail> disks;
                if (volumeDisks.TryGetValue(drive.Name.TrimEnd('\\'), out disks))
                {
                    volume.PhysicalDiskNames = String.Join(" + ", disks.Select(d => String.IsNullOrWhiteSpace(d.Model) ? d.Device : d.Model).Distinct().ToArray());
                    volume.MediaType = String.Join(" + ", disks.Select(d => d.Media).Distinct().ToArray());
                }
                result.Volumes.Add(volume);
            }
            return result;
        }

        private static ManagementObjectSearcher CreateSearch(string scope, string query)
        {
            ManagementObjectSearcher search = new ManagementObjectSearcher(scope, query);
            search.Options.Timeout = TimeSpan.FromSeconds(5);
            return search;
        }

        private static string ReadString(ManagementBaseObject item, string key)
        {
            return Convert.ToString(item[key]).Trim();
        }

        private static string ReferenceId(string reference)
        {
            // WMI association references escape the key string as C-style literals.
            int start = reference.IndexOf("DeviceID=", StringComparison.OrdinalIgnoreCase);
            if (start < 0) return reference;
            string value = reference.Substring(start + 9).Trim().Trim('"');
            return value.Replace("\\\\", "\\").Replace("\\\"", "\"");
        }

        private static string Normalize(string text)
        {
            return (text ?? "").Trim().Replace(" ", "").ToUpperInvariant();
        }

        private static string KindName(DriveType type)
        {
            switch (type)
            {
                case DriveType.Fixed: return "Ổ cứng cục bộ";
                case DriveType.Removable: return "USB / ổ rời";
                case DriveType.Network: return "Ổ mạng";
                case DriveType.CDRom: return "CD / DVD";
                case DriveType.Ram: return "Ổ RAM";
                case DriveType.NoRootDirectory: return "Không sẵn sàng";
                default: return "Chưa xác định";
            }
        }
    }

    public sealed class RecycleResult
    {
        public string Path { get; set; }
        public bool Success { get; set; }
        public bool Cancelled { get; set; }
        public string Error { get; set; }
        internal uint NativeTransferFlags;
    }

    public static class RecycleService
    {
        // Windows 8+ FOFX_RECYCLEONDELETE requests recycling explicitly. A sink
        // vetoes non-recycle operations, and success requires a returned bin item.
        // No File.Delete / SHFileOperation / permanent-delete fallback is used.
        // Explicit recycling + early failure + undo record + no UI + no linked
        // web-page sidecars. ADDUNDORECORD replaces the legacy ALLOWUNDO flag.
        private const uint OperationFlags = 0x00080000 | 0x00100000 | 0x20000000 | 0x0004 | 0x0010 | 0x0400 | 0x0200 | 0x2000;
        private const int CancelHResult = unchecked((int)0x800704C7);

        public static List<RecycleResult> RecycleFiles(IEnumerable<string> paths, IntPtr ownerWindow)
        {
            if (paths == null) throw new ArgumentNullException("paths");
            List<string> unique = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<RecycleResult> results = null;
            Exception error = null;
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
                return RecycleOnSta(unique, ownerWindow);
            Thread worker = new Thread(delegate()
            {
                try { results = RecycleOnSta(unique, ownerWindow); }
                catch (Exception ex) { error = ex; }
            });
            worker.SetApartmentState(ApartmentState.STA);
            worker.IsBackground = true;
            worker.Start();
            worker.Join();
            if (error != null) throw new InvalidOperationException("Không khởi tạo được Thùng rác Windows.", error);
            return results;
        }

        private static List<RecycleResult> RecycleOnSta(List<string> paths, IntPtr ownerWindow)
        {
            List<RecycleResult> results = new List<RecycleResult>();
            bool cancelled = false;
            foreach (string path in paths)
            {
                if (cancelled)
                {
                    results.Add(new RecycleResult { Path = path, Cancelled = true, Error = "Đã dừng theo yêu cầu." });
                    continue;
                }
                RecycleResult result = RecycleOne(path, ownerWindow);
                results.Add(result);
                cancelled = result.Cancelled;
            }
            return results;
        }

        private static RecycleResult RecycleOne(string path, IntPtr ownerWindow)
        {
            RecycleResult result = new RecycleResult { Path = path };
            IFileOperation operation = null;
            IShellItem item = null;
            RecycleSink sink = new RecycleSink();
            try
            {
                string fullPath = ValidatePath(path);
                Guid itemId = typeof(IShellItem).GUID;
                Check(SHCreateItemFromParsingName(fullPath, IntPtr.Zero, ref itemId, out item));
                Type operationType = Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"), true);
                operation = (IFileOperation)Activator.CreateInstance(operationType);
                Check(operation.SetOwnerWindow(ownerWindow));
                Check(operation.SetOperationFlags(OperationFlags));
                Check(operation.DeleteItem(item, sink));
                int performResult = operation.PerformOperations();
                bool aborted;
                int abortResult = operation.GetAnyOperationsAborted(out aborted);
                result.Success = sink.Recycled;
                result.NativeTransferFlags = sink.PreDeleteFlags;
                result.Cancelled = !result.Success && !sink.RefusedUnsafeDelete && (aborted || sink.DeleteResult == CancelHResult || performResult == CancelHResult);
                if (!result.Success)
                {
                    int failure = sink.DeleteResult < 0 ? sink.DeleteResult : performResult < 0 ? performResult : abortResult < 0 ? abortResult : unchecked((int)0x80004005);
                    result.Error = sink.RefusedUnsafeDelete ? "Windows không xác nhận khả năng dùng Thùng rác; app đã giữ nguyên file." : result.Cancelled ? "Thao tác đã bị hủy." : "Windows không xác nhận đưa file vào Thùng rác. " + ErrorMessage(failure);
                }
            }
            catch (Exception ex)
            {
                result.Cancelled = Marshal.GetHRForException(ex) == CancelHResult;
                result.Error = ex.Message;
            }
            finally
            {
                if (item != null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);
                if (operation != null && Marshal.IsComObject(operation)) Marshal.ReleaseComObject(operation);
                GC.KeepAlive(sink);
            }
            return result;
        }

        // This validation is intentionally repeated at the mutation boundary.
        // The caller additionally validates scan metadata and duplicate keepers.
        private static string ValidatePath(string path)
        {
            if (Environment.OSVersion.Version < new Version(6, 2))
                throw new PlatformNotSupportedException("Cần Windows 8 trở lên để buộc thao tác đưa file vào Thùng rác.");
            if (String.IsNullOrWhiteSpace(path) || path.Length < 3 || !Char.IsLetter(path[0]) || path[1] != ':' || (path[2] != '\\' && path[2] != '/'))
                throw new IOException("Đường dẫn file phải đầy đủ.");
            string full = System.IO.Path.GetFullPath(path);
            if (full.StartsWith("\\", StringComparison.Ordinal) || full.IndexOf(':', 2) >= 0 || full.Length > 259)
                throw new IOException("Không hỗ trợ dọn ổ mạng, luồng dữ liệu phụ hoặc đường dẫn quá dài.");
            DriveInfo drive = new DriveInfo(System.IO.Path.GetPathRoot(full));
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                throw new IOException("Chỉ hỗ trợ đưa file trên ổ cứng cục bộ vào Thùng rác. Ổ mạng và USB chỉ được rà soát.");
            FileAttributes attributes = File.GetAttributes(full);
            if ((attributes & FileAttributes.Directory) != 0)
                throw new IOException("Chức năng này chỉ dọn từng file, không xóa thư mục.");
            DirectoryInfo parent = new FileInfo(full).Directory;
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Bỏ qua liên kết và file reparse point.");
            while (parent != null)
            {
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Bỏ qua file nằm trong thư mục liên kết.");
                if (String.Equals(parent.Name, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase) || String.Equals(parent.Name, "System Volume Information", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Không dọn thư mục được Windows bảo vệ.");
                parent = parent.Parent;
            }
            string[] protectedPaths = {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                AppDomain.CurrentDomain.BaseDirectory
            };
            foreach (string protectedPath in protectedPaths)
            {
                if (String.IsNullOrWhiteSpace(protectedPath)) continue;
                string prefix = protectedPath.TrimEnd('\\') + "\\";
                if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Không dọn thư mục hệ thống hoặc thư mục chứa ứng dụng.");
            }
            return full;
        }

        private static void Check(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        }

        private static string ErrorMessage(int hr)
        {
            Exception ex = Marshal.GetExceptionForHR(hr);
            return ex == null ? "Mã lỗi 0x" + hr.ToString("X8") : ex.Message;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid interfaceId, out IntPtr result);
            [PreserveSig] int GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(uint displayNameType, out IntPtr name);
            [PreserveSig] int GetAttributes(uint mask, out uint attributes);
            [PreserveSig] int Compare(IShellItem other, uint hint, out int order);
        }

        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            [PreserveSig] int Advise(IFileOperationProgressSink sink, out uint cookie);
            [PreserveSig] int Unadvise(uint cookie);
            [PreserveSig] int SetOperationFlags(uint flags);
            [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
            [PreserveSig] int SetProgressDialog(IntPtr dialog);
            [PreserveSig] int SetProperties(IntPtr properties);
            [PreserveSig] int SetOwnerWindow(IntPtr owner);
            [PreserveSig] int ApplyPropertiesToItem(IShellItem item);
            [PreserveSig] int ApplyPropertiesToItems(IntPtr items);
            [PreserveSig] int RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
            [PreserveSig] int RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int MoveItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
            [PreserveSig] int MoveItems(IntPtr items, IShellItem destination);
            [PreserveSig] int CopyItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
            [PreserveSig] int CopyItems(IntPtr items, IShellItem destination);
            [PreserveSig] int DeleteItem(IShellItem item, IFileOperationProgressSink sink);
            [PreserveSig] int DeleteItems(IntPtr items);
            [PreserveSig] int NewItem(IShellItem destination, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string newName, [MarshalAs(UnmanagedType.LPWStr)] string templateName, IFileOperationProgressSink sink);
            [PreserveSig] int PerformOperations();
            [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }

        [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IFileOperationProgressSink
        {
            [PreserveSig] int StartOperations();
            [PreserveSig] int FinishOperations(int result);
            [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, IShellItem newItem);
            [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, IShellItem newItem);
            [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, IShellItem newItem);
            [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
            [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem newItem);
            [PreserveSig] int PreNewItem(uint flags, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName);
            [PreserveSig] int PostNewItem(uint flags, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName, [MarshalAs(UnmanagedType.LPWStr)] string templateName, uint attributes, int result, IShellItem newItem);
            [PreserveSig] int UpdateProgress(uint total, uint soFar);
            [PreserveSig] int ResetTimer();
            [PreserveSig] int PauseTimer();
            [PreserveSig] int ResumeTimer();
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        public sealed class RecycleSink : IFileOperationProgressSink
        {
            public int DeleteResult = unchecked((int)0x80004005);
            public bool Recycled;
            public uint PreDeleteFlags;
            public bool RefusedUnsafeDelete;
            public int StartOperations() { return 0; }
            public int FinishOperations(int result) { return 0; }
            public int PreRenameItem(uint flags, IShellItem item, string newName) { return CancelHResult; }
            public int PostRenameItem(uint flags, IShellItem item, string newName, int result, IShellItem newItem) { return 0; }
            public int PreMoveItem(uint flags, IShellItem item, IShellItem destination, string newName) { return CancelHResult; }
            public int PostMoveItem(uint flags, IShellItem item, IShellItem destination, string newName, int result, IShellItem newItem) { return 0; }
            public int PreCopyItem(uint flags, IShellItem item, IShellItem destination, string newName) { return CancelHResult; }
            public int PostCopyItem(uint flags, IShellItem item, IShellItem destination, string newName, int result, IShellItem newItem) { return 0; }
            public int PreDeleteItem(uint flags, IShellItem item)
            {
                // TSF_DELETE_RECYCLE_IF_POSSIBLE is absent for permanent deletion.
                PreDeleteFlags = flags;
                RefusedUnsafeDelete = (flags & 0x80) == 0;
                return RefusedUnsafeDelete ? CancelHResult : 0;
            }
            public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem newItem)
            {
                DeleteResult = result;
                if (result >= 0 && newItem != null) Recycled = true;
                return 0;
            }
            public int PreNewItem(uint flags, IShellItem destination, string newName) { return CancelHResult; }
            public int PostNewItem(uint flags, IShellItem destination, string newName, string templateName, uint attributes, int result, IShellItem newItem) { return 0; }
            public int UpdateProgress(uint total, uint soFar) { return 0; }
            public int ResetTimer() { return 0; }
            public int PauseTimer() { return 0; }
            public int ResumeTimer() { return 0; }
        }
    }
}
