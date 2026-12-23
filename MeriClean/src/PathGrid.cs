using System;
using System.Windows.Forms;

namespace MeriClean
{
    internal sealed class PathGrid : DataGridView
    {
        private int pathColumn = -1;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly ToolTip feedback = new ToolTip();

        internal void EnablePathCopy(int column)
        {
            pathColumn = column;
            Columns[column].HeaderText = "Đường dẫn · Ctrl+C";
            Columns[column].HeaderCell.ToolTipText = "Chọn dòng và nhấn Ctrl+C hoặc nhấp chuột phải để sao chép đường dẫn đầy đủ.";
            var item = new ToolStripMenuItem("Sao chép đường dẫn") { ShortcutKeyDisplayString = "Ctrl+C" };
            item.Click += delegate { CopyPath(); };
            menu.Items.Add(item);
            menu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                e.Cancel = String.IsNullOrEmpty(CurrentPath());
            };
            ContextMenuStrip = menu;
        }

        protected override void OnCellMouseDown(DataGridViewCellMouseEventArgs e)
        {
            base.OnCellMouseDown(e);
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && pathColumn >= 0)
                CurrentCell = Rows[e.RowIndex].Cells[pathColumn];
        }

        internal string CurrentPath()
        {
            return CurrentCell == null || pathColumn < 0 ? null :
                Convert.ToString(Rows[CurrentCell.RowIndex].Cells[pathColumn].Value);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != (Keys.Control | Keys.C)) return base.ProcessCmdKey(ref msg, keyData);
            CopyPath();
            return true;
        }

        private void CopyPath()
        {
            string path = CurrentPath();
            if (String.IsNullOrEmpty(path)) return;
            try {
                Clipboard.SetText(path, TextDataFormat.UnicodeText);
                feedback.Show("Đã sao chép đường dẫn", this, 12, 30, 1400);
            }
            catch (System.Runtime.InteropServices.ExternalException) {
                feedback.Show("Bộ nhớ tạm đang bận. Hãy thử lại.", this, 12, 30, 2500);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { menu.Dispose(); feedback.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
