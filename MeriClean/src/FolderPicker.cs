using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace MeriClean
{
    /// <summary>Modern Windows folder dialog, including its editable address bar.</summary>
    internal static class FolderPicker
    {
        private const int Cancelled = unchecked((int)0x800704C7);
        private const uint PickFolders = 0x00000020;
        private const uint ForceFileSystem = 0x00000040;
        private const uint PathMustExist = 0x00000800;
        private const uint NoChangeDirectory = 0x00000008;
        private const uint DontAddToRecent = 0x02000000;
        private const uint FileSystemPathName = 0x80058000;

        // Call on the UI's STA thread. Cancellation returns null; initialization
        // failures propagate so the caller can offer its legacy dialog fallback.
        public static string Choose(IntPtr ownerWindow, string initialPath)
        {
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
                throw new InvalidOperationException("Hộp chọn thư mục cần chạy trên luồng giao diện STA.");

            IFileDialog dialog = null;
            IShellItem initialFolder = null;
            IShellItem result = null;
            IntPtr displayName = IntPtr.Zero;
            try
            {
                Type dialogType = Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7"), true);
                dialog = (IFileDialog)Activator.CreateInstance(dialogType);
                uint options;
                Check(dialog.GetOptions(out options));
                // FOS_ALLNONSTORAGEITEMS cannot be combined with FORCEFILESYSTEM.
                options = (options & ~0x80u) | PickFolders | ForceFileSystem | PathMustExist | NoChangeDirectory | DontAddToRecent;
                Check(dialog.SetOptions(options));
                Check(dialog.SetTitle("Chọn thư mục muốn rà soát"));
                Check(dialog.SetOkButtonLabel("Chọn thư mục"));

                if (!String.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath))
                {
                    Guid shellItemId = typeof(IShellItem).GUID;
                    int initialResult = SHCreateItemFromParsingName(Path.GetFullPath(initialPath), IntPtr.Zero, ref shellItemId, out initialFolder);
                    if (initialResult >= 0 && initialFolder != null)
                        Check(dialog.SetFolder(initialFolder));
                }

                int showResult = dialog.Show(ownerWindow);
                if (showResult == Cancelled) return null;
                Check(showResult);
                Check(dialog.GetResult(out result));
                if (result == null) throw new IOException("Windows chưa trả về thư mục đã chọn.");
                Check(result.GetDisplayName(FileSystemPathName, out displayName));
                string chosen = Marshal.PtrToStringUni(displayName);
                if (String.IsNullOrWhiteSpace(chosen) || !Directory.Exists(chosen))
                    throw new DirectoryNotFoundException("Thư mục đã chọn không còn tồn tại hoặc không truy cập được.");
                return Path.GetFullPath(chosen);
            }
            finally
            {
                if (displayName != IntPtr.Zero) Marshal.FreeCoTaskMem(displayName);
                Release(result);
                Release(initialFolder);
                Release(dialog);
            }
        }

        private static void Check(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        }

        private static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid interfaceId, out IntPtr result);
            [PreserveSig] int GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(uint nameType, out IntPtr displayName);
            [PreserveSig] int GetAttributes(uint mask, out uint attributes);
            [PreserveSig] int Compare(IShellItem other, uint hint, out int order);
        }

        // IFileDialog inherits IModalWindow. Show is its first vtable slot after
        // IUnknown, followed by all IFileDialog methods in SDK declaration order.
        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr ownerWindow);
            [PreserveSig] int SetFileTypes(uint count, IntPtr filterSpecifications);
            [PreserveSig] int SetFileTypeIndex(uint index);
            [PreserveSig] int GetFileTypeIndex(out uint index);
            [PreserveSig] int Advise(IntPtr events, out uint cookie);
            [PreserveSig] int Unadvise(uint cookie);
            [PreserveSig] int SetOptions(uint options);
            [PreserveSig] int GetOptions(out uint options);
            [PreserveSig] int SetDefaultFolder(IShellItem folder);
            [PreserveSig] int SetFolder(IShellItem folder);
            [PreserveSig] int GetFolder(out IShellItem folder);
            [PreserveSig] int GetCurrentSelection(out IShellItem item);
            [PreserveSig] int SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            [PreserveSig] int GetFileName(out IntPtr name);
            [PreserveSig] int SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            [PreserveSig] int SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            [PreserveSig] int SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            [PreserveSig] int GetResult(out IShellItem item);
            [PreserveSig] int AddPlace(IShellItem item, uint alignment);
            [PreserveSig] int SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            [PreserveSig] int Close(int result);
            [PreserveSig] int SetClientGuid(ref Guid clientGuid);
            [PreserveSig] int ClearClientData();
            [PreserveSig] int SetFilter(IntPtr filter);
        }
    }
}
