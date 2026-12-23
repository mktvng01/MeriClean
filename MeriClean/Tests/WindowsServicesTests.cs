using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using MeriClean;

internal static class WindowsServicesTests
{
    private static int assertions;

    private static void Assert(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new Exception(message);
    }

    [STAThread]
    private static int Main()
    {
        try
        {
            // These tests never submit an existing file to the Windows delete API.
            string[] invalid = { "relative.txt", "C:relative.txt", "\\root-relative.txt", "\\\\server\\share\\file.txt", "C:\\file.txt:stream", "", null };
            List<RecycleResult> results = RecycleService.RecycleFiles(invalid, IntPtr.Zero);
            Assert(results.Count == invalid.Length, "Every rejected input must have a result.");
            foreach (RecycleResult result in results)
            {
                Assert(!result.Success, "Invalid paths must never succeed.");
                Assert(!String.IsNullOrEmpty(result.Error), "A rejected path needs an error message.");
            }

            RecycleService.RecycleSink sink = new RecycleService.RecycleSink();
            Assert(sink.PreDeleteItem(0, null) < 0, "Permanent deletion must be vetoed.");
            Assert(sink.PreDeleteItem(0x80, null) == 0, "Recycle notification must be accepted.");
            Assert(sink.PreCopyItem(0, null, null, null) < 0, "Unexpected copy must be vetoed.");
            sink.PostDeleteItem(0x80, null, 0, null);
            Assert(!sink.Recycled, "S_OK without a Recycle Bin item is not confirmed success.");
            sink.PostDeleteItem(0x80, null, unchecked((int)0x80070005), null);
            Assert(!sink.Recycled, "A failed delete must not report success.");
            IntPtr sinkPointer = Marshal.GetComInterfaceForObject(sink, typeof(RecycleService.IFileOperationProgressSink));
            Assert(sinkPointer != IntPtr.Zero, "Progress sink must expose its COM interface.");
            Marshal.Release(sinkPointer);

            MethodInfo parser = typeof(DriveCatalog).GetMethod("ReferenceId", BindingFlags.NonPublic | BindingFlags.Static);
            string diskReference = "\\\\HOST\\root\\cimv2:Win32_DiskDrive.DeviceID=\"\\\\\\\\.\\\\PHYSICALDRIVE0\"";
            Assert((string)parser.Invoke(null, new object[] { diskReference }) == "\\\\.\\PHYSICALDRIVE0", "Disk association key must unescape correctly.");
            string volumeReference = "\\\\HOST\\root\\cimv2:Win32_LogicalDisk.DeviceID=\"C:\"";
            Assert((string)parser.Invoke(null, new object[] { volumeReference }) == "C:", "Volume key must parse correctly.");
            Console.WriteLine("Windows services: " + assertions + " assertions passed (no files deleted).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
