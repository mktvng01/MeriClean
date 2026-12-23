using System;
using System.Collections.Generic;
using System.Drawing;
using System.Management;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MeriClean
{
    internal sealed class DriveHealthView : UserControl
    {
        private readonly DataGridView grid = new DataGridView();
        private readonly Label status = Theme.Label("", 9, Theme.Muted, false);
        private readonly Button refresh = Theme.Button("Đọc lại chỉ số", false);
        private readonly Timer clock = new Timer { Interval = 3000 };
        private bool reading;
        private DateTime lastUpdate;
        private static readonly int[] order = { 0, 2, 3, 4, 5, 16, 13, 12, 6, 7, 9, 8, 10, 11, 15, 14 };
        private readonly string[] metrics;

        public DriveHealthView()
        {
            Dock = DockStyle.Fill;
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48 };
            bar.Controls.Add(refresh); status.Margin = new Padding(12, 12, 0, 0); bar.Controls.Add(status);
            grid.Dock = DockStyle.Fill; grid.ReadOnly = true; grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false; grid.RowHeadersVisible = false; grid.BackgroundColor = Color.White;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.RowTemplate.Height = 29; grid.BorderStyle = BorderStyle.None; grid.GridColor = Theme.Line;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Theme.Background;
            string[] labels = { "Ổ vật lý", "Thiết bị", "Trạng thái", "Nhiệt độ", "Độ hao mòn", "Giờ hoạt động", "Lỗi đọc chưa sửa", "Lỗi ghi chưa sửa", "Giao tiếp", "Dung lượng", "Tốc độ đọc", "Tốc độ ghi", "Lỗi toàn vẹn NVMe", "Cảnh báo NVMe", "Nguồn cảm biến", "Yêu cầu I/O đang chờ", "Sức khỏe theo Sentinel" };
            metrics = labels;
            Controls.Add(grid); Controls.Add(bar);
            refresh.Click += async delegate { await RefreshData(); };
            clock.Tick += async delegate { await RefreshData(); };
            VisibleChanged += async delegate {
                clock.Enabled = Visible && FindForm() != null && FindForm().Visible && !Disposing;
                if (clock.Enabled) await RefreshData();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) clock.Dispose();
            base.Dispose(disposing);
        }

        internal void ShowDevices(List<string[]> rows)
        {
            bool reset = grid.Columns.Count != rows.Count + 1;
            for (int i = 0; !reset && i < rows.Count; i++)
                reset = grid.Columns[i+1].HeaderText != rows[i][1];
            if (reset)
            {
                grid.Rows.Clear();
                grid.Columns.Clear();
                grid.Columns.Add("metric", "Thông số");
                for (int i = 0; i < rows.Count; i++) grid.Columns.Add("d"+i, rows[i][1]);
                foreach (DataGridViewColumn column in grid.Columns)
                    column.SortMode = DataGridViewColumnSortMode.NotSortable;
                foreach (int index in order) grid.Rows.Add(metrics[index]);
            }
            for (int i = 0; i < rows.Count; i++)
                for (int j = 0; j < order.Length; j++)
                {
                    var cell = grid[i+1, j];
                    string value = rows[i][order[j]];
                    if (!Object.Equals(cell.Value, value)) cell.Value = value;
                }
        }

        private async Task RefreshData()
        {
            if (reading || !clock.Enabled || IsDisposed || Disposing) return;
            reading = true;
            refresh.Enabled = false;
            if (lastUpdate == default(DateTime)) status.Text = "Đang đọc chỉ số từ Windows…";
            try
            {
                var rows = await Task.Run(() => ReadDevices());
                if (IsDisposed || Disposing || !clock.Enabled) return;
                ShowDevices(rows);
                lastUpdate = DateTime.Now;
                status.Text = "Tự động 3 giây · " + lastUpdate.ToString("HH:mm:ss") +
                    (rows.Count == 0 ? " · Chưa có thiết bị" : " · Dấu — nghĩa là chưa có số liệu");
            }
            catch (Exception ex) {
                if (!IsDisposed && !Disposing)
                    status.Text = (lastUpdate == default(DateTime) ? "Chưa có dữ liệu" : "Số liệu cũ lúc " + lastUpdate.ToString("HH:mm:ss")) +
                        " · Sẽ thử lại · " + ex.Message;
            }
            finally {
                reading = false;
                if (!IsDisposed && !Disposing) refresh.Enabled = true;
            }
        }

        internal static List<string[]> ReadDevices()
        {
            var rows = new List<string[]>();
            using (var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk"))
            {
                search.Options.Timeout = TimeSpan.FromSeconds(15);
                using (var disks = search.Get())
                    foreach (ManagementObject disk in disks)
                    using (disk)
                    {
                        string health = Convert.ToString(disk["HealthStatus"]);
                        var row = new[] { Convert.ToString(disk["DeviceId"]), Convert.ToString(disk["FriendlyName"]),
                            health == "0" ? "Bình thường" : health == "1" ? "Cảnh báo" : health == "2" ? "Không khỏe" : "Chưa xác định", "—","—","—","—","—",
                            Convert.ToString(disk["BusType"]) == "17" ? "NVMe" : Convert.ToString(disk["BusType"]) == "8" ? "RAID" : Convert.ToString(disk["MediaType"]) == "4" ? "SSD" : "Ổ đĩa",
                            Theme.Bytes(Convert.ToInt64(disk["Size"])), "—","—","—","—","Windows","—","—" };
                        try
                        {
                            if (!ReadStorageCounters(disk, row))
                            using (var counters = disk.GetRelated("MSFT_StorageReliabilityCounter"))
                                foreach (ManagementObject c in counters)
                                using (c)
                                {
                                    row[3] = Value(c,"Temperature"," °C"); row[4] = Value(c,"Wear"," %");
                                    row[5] = Value(c,"PowerOnHours",""); row[6] = Value(c,"ReadErrorsUncorrected","");
                                    row[7] = Value(c,"WriteErrorsUncorrected",""); break;
                                }
                        }
                        catch (Exception) { row[14] = "Windows · hạn chế cảm biến"; }
                        rows.Add(row);
                    }
            }
            DiskSensors.Fill(rows);
            return rows;
        }
        private static bool ReadStorageCounters(ManagementObject disk, string[] row)
        {
            try
            {
                using (var provider = new ManagementClass(disk.Scope, new ManagementPath("PS_StorageCmdlets"), null))
                using (var args = provider.GetMethodParameters("GetStorageReliabilityCounter"))
                {
                    args["PhysicalDisk"] = disk;
                    using (var result = provider.InvokeMethod("GetStorageReliabilityCounter", args, new InvokeMethodOptions { Timeout = TimeSpan.FromSeconds(15) }))
                    {
                        var counter = result["StorageReliabilityCounter"] as ManagementBaseObject;
                        if (counter == null) return false;
                        using (counter)
                        {
                            row[3] = Value(counter,"Temperature"," °C"); row[4] = Value(counter,"Wear"," %");
                            row[5] = Value(counter,"PowerOnHours",""); row[6] = Value(counter,"ReadErrorsUncorrected","");
                            row[7] = Value(counter,"WriteErrorsUncorrected",""); return true;
                        }
                    }
                }
            }
            catch (ManagementException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        private static string Value(ManagementBaseObject item, string key, string suffix)
        { object value = item[key]; return value == null ? "—" : Convert.ToString(value) + suffix; }
    }
}
