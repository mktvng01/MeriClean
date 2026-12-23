using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MeriClean
{
    internal static class DiskSensors
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int length,
            [Out] byte[] output, int capacity, out int returned, IntPtr overlapped);

        // Read-only IOCTL_STORAGE_QUERY_PROPERTY, NVMe SMART / health log page 02h.
        private static void ReadNvme(uint disk, string[] row)
        {
            using (var handle = CreateFile(@"\\.\PhysicalDrive" + disk, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid) return;
                foreach (int property in new[] { 50, 49 })
                {
                    var query = new byte[560];
                    int[] fields = { property, 0, 3, 2, 2, 0, 40, 512 };
                    Buffer.BlockCopy(fields, 0, query, 0, fields.Length * 4);
                    var response = new byte[query.Length];
                    int returned;
                    if (!DeviceIoControl(handle, 0x2D1400, query, query.Length, response, response.Length, out returned, IntPtr.Zero)) continue;
                    if (returned < 560 || BitConverter.ToInt32(response, 8) != 3 || BitConverter.ToInt32(response, 12) != 2 ||
                        BitConverter.ToInt32(response, 24) != 40 || BitConverter.ToInt32(response, 28) < 512) continue;
                    int offset = 48;
                    int kelvin = BitConverter.ToUInt16(response, offset + 1);
                    if (kelvin < 200 || kelvin > 500) continue;
                    row[3] = (kelvin - 273) + " °C";
                    row[4] = response[offset + 5] + " %";
                    row[5] = BitConverter.ToUInt64(response, offset + 128).ToString("N0");
                    row[12] = BitConverter.ToUInt64(response, offset + 160).ToString("N0");
                    row[13] = response[offset] == 0 ? "Không có" : "0x" + response[offset].ToString("X2");
                    row[14] = "NVMe SMART";
                    return;
                }
            }
        }

        internal static void Fill(List<string[]> rows)
        {
            var disks = new Dictionary<string, string[]>();
            foreach (var row in rows) {
                uint id;
                if (UInt32.TryParse(row[0], out id)) disks[row[0]] = row;
            }
            try
            {
                using (var search = new ManagementObjectSearcher("SELECT Model,Size,Index FROM Win32_DiskDrive"))
                using (var items = search.Get())
                foreach (ManagementObject item in items)
                using (item)
                {
                    string[] row;
                    if (!disks.TryGetValue(Convert.ToString(item["Index"]), out row)) continue;
                    if (!String.Equals(row[1].Trim(), Convert.ToString(item["Model"]).Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    if (row[8] == "NVMe") ReadNvme(Convert.ToUInt32(item["Index"]), row);
                }
            }
            catch (Exception) { /* Windows storage data remains available. */ }
            try
            {
                using (var search = new ManagementObjectSearcher("SELECT Name,DiskReadBytesPersec,DiskWriteBytesPersec,CurrentDiskQueueLength FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk"))
                using (var items = search.Get())
                foreach (ManagementObject item in items)
                using (item)
                {
                    string[] row;
                    string name = Convert.ToString(item["Name"]);
                    if (!disks.TryGetValue(name.Split(' ')[0], out row)) continue;
                    row[0] = name;
                    if (item["DiskReadBytesPersec"] != null) row[10] = Theme.Bytes(Convert.ToInt64(item["DiskReadBytesPersec"])) + "/s";
                    if (item["DiskWriteBytesPersec"] != null) row[11] = Theme.Bytes(Convert.ToInt64(item["DiskWriteBytesPersec"])) + "/s";
                    if (item["CurrentDiskQueueLength"] != null) row[15] = Convert.ToString(item["CurrentDiskQueueLength"]);
                }
            }
            catch (Exception) { /* Optional performance counters. */ }
            try
            {
                using (var search = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM HDSentinel"))
                using (var items = search.Get())
                foreach (ManagementObject item in items)
                using (item)
                {
                    string[] row;
                    if (!disks.TryGetValue(Convert.ToString(item["ID"]), out row) ||
                        !String.Equals(row[1].Trim(), Convert.ToString(item["ModelID"]).Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    int health;
                    if (Int32.TryParse(Convert.ToString(item["Health"]), out health) && health >= 0 && health <= 100)
                        row[16] = health + " %";
                    int temp;
                    if (Int32.TryParse(Convert.ToString(item["TemperatureC"]), out temp) && temp > 0 && temp < 150) row[3] = temp + " °C";
                    if (item["PowerOnHours"] != null) row[5] = Convert.ToString(item["PowerOnHours"]);
                    row[14] = "Hard Disk Sentinel";
                }
            }
            catch (Exception) { /* Optional HDSentinel WMI provider. */ }
        }
    }
}
