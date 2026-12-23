using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MeriClean
{
    internal sealed partial class MainForm
    {
        private readonly List<ResultRow> linkRows = new List<ResultRow>();
        private DataGridView linkGrid;
        private Label linkSummary;
        private bool legacyLinks;

        private void BuildLinks()
        {
            var head = new Panel { Dock = DockStyle.Top, Height = 66 };
            linkSummary = Theme.Label("Quét ổ đĩa để xem các liên kết.", 11, Theme.Ink, true);
            head.Controls.Add(linkSummary);
            var hint = Theme.Label("Giữ ít nhất một tên nếu chưa có bản sao độc lập. Chọn từng tên sẽ không tự chọn các tên khác.", 9, Theme.Muted, false);
            hint.Top = 30;
            head.Controls.Add(hint);
            views[7].Controls.Add(head);
            linkGrid = MakeGrid(false, true);
            linkGrid.Columns[2].HeaderText = "Liên kết / xử lý";
            ((PathGrid)linkGrid).EnablePathCopy(5);
            views[7].Controls.Add(linkGrid);
            BuildPager(views[7], 4);
        }

        private void ShowFamily(int index)
        {
            if (busy || catalogLoading || catalogResult == null || index >= linkRows.Count) return;
            ReviewLinks(linkRows[index].File.IdentityKey);
        }

        private bool ConfirmLinks()
        {
            return catalogSummary.LinkRows == 0 || ReviewLinks(null);
        }

        // One identity at a time keeps the preview bounded even for a large selection.
        private bool ReviewLinks(string key)
        {
            try
            {
                using (var db = new ScanDatabase(catalogResult.DatabasePath, false))
                using (var groups = db.Prepare(key == null ?
                    "SELECT DISTINCT identity_key FROM files WHERE link_count>1 AND selected=1 AND available=1 ORDER BY identity_key" :
                    "SELECT identity_key FROM files WHERE link_count>1 AND identity_key=? LIMIT 1"))
                {
                    if (key != null) groups.Bind(key);
                    while (groups.Read())
                    {
                        string identity = groups.GetString(0);
                        var family = new List<StoredFile>();
                        using (var q = db.Prepare("SELECT " + ScanDatabase.FileColumns + " FROM files WHERE link_count>1 AND identity_key=? AND available=1 ORDER BY id"))
                        {
                            q.Bind(identity);
                            while (q.Read()) family.Add(ScanDatabase.ReadStoredFile(q));
                        }
                        if (family.Count == 0) continue;
                        using (var window = new Form { Text = "Hard Link · " + identity, Size = new Size(850,490),
                            MinimumSize = new Size(660,420), StartPosition = FormStartPosition.CenterParent, BackColor = Color.White })
                        {
                            var first = family[0];
                            var top = new Label { Dock = DockStyle.Top, Height = 118, Padding = new Padding(14), Font = Font };
                            top.Text = "Đã thấy " + family.Count + "/" + first.Snapshot.LinkCount + " tên · Dữ liệu chung " +
                                Theme.Bytes(first.Snapshot.Length) + " · Ước tính thu hồi " + Theme.Bytes(db.SelectedLinkBytes(identity)) +
                                "\r\nChuyển một tên có thể làm dự án mất đường dẫn. Dữ liệu vẫn chiếm chỗ khi còn liên kết hoặc còn trong Thùng rác." +
                                (family.Count != first.Snapshot.LinkCount ? "\r\nChưa thấy đủ liên kết. Một số tên có thể ngoài phạm vi hoặc đã chuyển đi." : "");
                            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(5) };
                            var close = Theme.Button(key == null ? "Hủy dọn" : "Đóng", false);
                            close.DialogResult = DialogResult.Cancel;
                            actions.Controls.Add(close); window.CancelButton = close;
                            if (key == null)
                            {
                                var accept = Theme.Button("Đã xem · Tiếp tục", true);
                                accept.DialogResult = DialogResult.OK; actions.Controls.Add(accept);
                            }
                            var table = new PathGrid { Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
                                AllowUserToAddRows = false, AllowUserToDeleteRows = false, MultiSelect = false,
                                SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = Color.White };
                            table.Columns.Add("state","Thao tác"); table.Columns[0].Width = 165;
                            table.Columns.Add("path","Đường dẫn"); table.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                            table.EnablePathCopy(1);
                            foreach (var row in family) table.Rows.Add(row.Selected ? "Chuyển vào Thùng rác" : "Giữ lại", row.Snapshot.FullPath);
                            if (first.GroupId.HasValue)
                            {
                                var keeper = db.GetKeeper(first.GroupId.Value);
                                if (keeper != null && keeper.Snapshot.IdentityKey != identity)
                                    table.Rows.Add("Bản độc lập giữ lại", keeper.Snapshot.FullPath);
                            }
                            window.Controls.Add(table); window.Controls.Add(top); window.Controls.Add(actions);
                            close.Select();
                            if (window.ShowDialog(this) != DialogResult.OK && key == null) return false;
                        }
                    }
                }
                return true;
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Không thể kiểm tra Hard Link"); return false; }
        }
    }
}
