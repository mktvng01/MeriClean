using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MeriClean
{
    internal sealed class ResultRow
    {
        public long StoredId;
        public FileSnapshot File;
        public DuplicateGroup Group;
        public bool Selected;
        public bool Protected;
        public string GroupLabel;
        public string StatusLabel;
    }

    internal sealed class CatalogIssueRow
    {
        public long Id;
        public string Path, Category, Reason;
    }

    internal sealed partial class MainForm : Form
    {
        private const string DefaultExtensions = ".mp4, .mov, .mkv, .avi, .wmv, .m4v, .webm, .mpg, .mpeg, .mts, .m2ts, .mxf, .3gp, .jpg, .jpeg, .png, .gif, .webp, .bmp, .tif, .tiff, .heic, .heif, .dng, .cr2, .cr3, .nef, .arw, .orf, .rw2, .raf, .psd, .psb, .exr, .dpx";
        private readonly Panel pages = new Panel();
        private readonly Panel[] views = new Panel[8];
        private readonly Button[] nav = new Button[8];
        private Label pageTitle, pageSubtitle, statusText, statusDetail, selectionText;
        private Label driveSummary, spaceSummary, duplicatesSummary, oldSummary;
        private FlowLayoutPanel driveCards;
        private Button scanButton, stopButton, cleanButton, refreshButton, cancelTaskButton;
        private bool inventoryOnly;
        private CheckBox oldOption;
        private readonly Button analyze = Theme.Button("Tìm trùng từ danh mục", true);
        private readonly string historyFile;
        private NumericUpDown ageInput;
        private TextBox extensionsInput;
        private ListBox folderList;
        private ProgressBar progressBar;
        private TextBox logBox;
        private DataGridView duplicatesGrid, oldGrid;
        private readonly List<CheckBox> driveChecks = new List<CheckBox>();
        private readonly Dictionary<CheckBox, bool> driveCapabilities = new Dictionary<CheckBox, bool>();
        private readonly List<ResultRow> duplicateRows = new List<ResultRow>();
        private readonly List<ResultRow> oldRows = new List<ResultRow>();
        private readonly List<string> logLines = new List<string>();
        private ScanResult result;
        private CatalogScanResult catalogResult;
        private DatabaseSummary catalogSummary;
        private const int CatalogPageSize = 500;
        private readonly long[] catalogOffsets = new long[5];
        private readonly Label[] catalogPageLabels = new Label[5];
        private readonly NumericUpDown[] catalogPageInputs = new NumericUpDown[5];
        private readonly List<StoredFile> inventoryRows = new List<StoredFile>();
        private readonly List<CatalogIssueRow> issueRows = new List<CatalogIssueRow>();
        private DataGridView inventoryGrid, issueGrid;
        private Label inventorySummary, issuesSummary;
        private long cachedSelectedCount, cachedSelectedBytes;
        private bool catalogLoading;
        private int catalogLoadVersion;
        private readonly SemaphoreSlim catalogQueryGate = new SemaphoreSlim(1, 1);
        private CancellationTokenSource scanCancellation;
        private bool busy;
        private bool discovering;
        private int activePage;
        private string lastScanSummary = "Chọn ổ đĩa hoặc thư mục để bắt đầu.";
        private readonly System.Windows.Forms.Timer progressTimer;
        private ScanProgress latestProgress;
        private DateTime lastScanPulse;
        private readonly object progressLock = new object();

        public MainForm() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MeriClean", "history.log")) { }
        internal MainForm(string historyPath)
        {
            historyFile = historyPath;
            Text = "MeriClean 1.3.2 — Dọn ổ đĩa";
            Font = new Font("Segoe UI", 9F);
            BackColor = Theme.Background;
            ForeColor = Theme.Ink;
            var workArea = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(1260, workArea.Width - 48), Math.Min(850, workArea.Height - 80));
            MinimumSize = new Size(1000, 680);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            BuildShell();
            BuildOverview();
            BuildResults(1, false);
            BuildResults(2, true);
            BuildInventory();
            BuildIssues();
            BuildLinks(); BuildLog(); views[6].Controls.Add(new DriveHealthView());
            ShowPage(0);
            progressTimer = new System.Windows.Forms.Timer { Interval = 200 };
            progressTimer.Tick += delegate { UpdateProgress(); };
            progressTimer.Start();
            Shown += async delegate { await DiscoverDrives(); };
            FormClosing += OnClosing;
            RestoreHistory();
            Log("Mở MeriClean 1.3.2");
        }

        private void BuildShell()
        {
            var sidebar = new Panel { Dock = DockStyle.Left, Width = 218, BackColor = Theme.Navy };
            Controls.Add(sidebar);
            var logo = Theme.Label("M", 28, Color.White, true);
            logo.Location = new Point(25, 26); sidebar.Controls.Add(logo);
            var brand = Theme.Label("MeriClean", 19, Color.White, true);
            brand.Location = new Point(68, 31); sidebar.Controls.Add(brand);
            var sub = Theme.Label("KHÔNG GIAN CHO ĐIỀU MỚI", 7.7F, Color.FromArgb(147, 170, 198), false);
            sub.Location = new Point(25, 82); sidebar.Controls.Add(sub);
            string[] labels = { "01    Chọn nơi quét", "02    File trùng", "03    Video / ảnh cũ", "04    Tất cả file", "05    Mục chưa kiểm tra", "06    Nhật ký", "07    Sức khỏe ổ đĩa", "08    Hard Link" };
            for (int i = 0; i < nav.Length; i++)
            {
                int index = i;
                nav[i] = new Button { Text = labels[i], Location = new Point(12, 122 + i * 46),
                    Size = new Size(194, 44), FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(14, 0, 0, 0), Font = new Font("Segoe UI", 10, FontStyle.Bold),
                    ForeColor = Color.FromArgb(176, 194, 216), BackColor = Theme.Navy, Cursor = Cursors.Hand };
                nav[i].FlatAppearance.BorderSize = 0;
                nav[i].Click += delegate { ShowPage(index); };
                sidebar.Controls.Add(nav[i]);
            }
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 118, Padding = new Padding(24, 16, 16, 12) };
            footer.Controls.Add(new Label { Dock = DockStyle.Fill, Text = "BẠN LUÔN QUYẾT ĐỊNH\n\nXem trước, chọn file, rồi dọn.\nCó thể khôi phục từ Thùng rác.",
                ForeColor = Color.FromArgb(160, 181, 207), Font = new Font("Segoe UI", 9), AutoSize = false });
            sidebar.Controls.Add(footer);

            var main = new Panel { Dock = DockStyle.Fill, Padding = new Padding(26, 0, 26, 0) };
            Controls.Add(main); main.BringToFront();
            var header = new Panel { Dock = DockStyle.Top, Height = 116 };
            pageTitle = Theme.Label("", 24, Theme.Ink, true); pageTitle.Location = new Point(0, 25);
            pageSubtitle = Theme.Label("", 9.5F, Theme.Muted, false); pageSubtitle.Location = new Point(2, 76);
            header.Controls.Add(pageTitle); header.Controls.Add(pageSubtitle);
            main.Controls.Add(header);
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 122, Padding = new Padding(0, 12, 0, 10) };
            progressBar = new ProgressBar { Dock = DockStyle.Top, Height = 4, Style = ProgressBarStyle.Continuous };
            bottom.Controls.Add(progressBar);
            statusText = Theme.Label("Sẵn sàng", 9, Theme.Ink, true); statusText.Location = new Point(0, 27);
            statusText.AutoSize = false; statusText.Size = new Size(510, 23); statusText.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            statusDetail = Theme.Label(lastScanSummary, 8.5F, Theme.Muted, false); statusDetail.Location = new Point(0, 53);
            statusDetail.AutoSize = false; statusDetail.Size = new Size(510, 22); statusDetail.AutoEllipsis = true;
            statusDetail.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            selectionText = Theme.Label("Chưa chọn file để dọn", 8.5F, Theme.Muted, false); selectionText.Location = new Point(0, 80);
            cleanButton = Theme.Button("Chuyển vào Thùng rác", true); cleanButton.Enabled = false;
            cleanButton.Size = new Size(220, 42); cleanButton.AutoSize = false;
            cleanButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bottom.Resize += delegate { cleanButton.Location = new Point(bottom.Width - 220, 43); statusDetail.Width = Math.Max(200, bottom.Width - 240); statusText.Width = statusDetail.Width; };
            cleanButton.Click += async delegate { await CleanSelection(); };
            bottom.Controls.Add(statusText); bottom.Controls.Add(statusDetail); bottom.Controls.Add(selectionText); bottom.Controls.Add(cleanButton);
            cancelTaskButton = Theme.Button("Dừng tác vụ", false); cancelTaskButton.AutoSize = false; cancelTaskButton.Size = new Size(220, 30);
            cancelTaskButton.Visible = false; cancelTaskButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bottom.Resize += delegate { cancelTaskButton.Location = new Point(bottom.Width - 220, 6); };
            cancelTaskButton.Click += delegate { if (scanCancellation != null) { scanCancellation.Cancel(); cancelTaskButton.Enabled = false; stopButton.Enabled = false; statusText.Text = "Đang dừng tác vụ…"; } };
            bottom.Controls.Add(cancelTaskButton);
            main.Controls.Add(bottom);
            pages.Dock = DockStyle.Fill;
            main.Controls.Add(pages); pages.BringToFront();
            for (int i = 0; i < views.Length; i++)
            {
                views[i] = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
                pages.Controls.Add(views[i]);
            }
        }

        private void BuildOverview()
        {
            var page = views[0];
            var scrolling = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            page.Controls.Add(scrolling);
            var body = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
                RowCount = 6, Padding = new Padding(0, 0, 3, 15) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); scrolling.Controls.Add(body);
            var summary = new TableLayoutPanel { Dock = DockStyle.Top, Height = 76, ColumnCount = 3, Margin = new Padding(0, 0, 0, 16) };
            for (int i = 0; i < 3; i++) summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
            driveSummary = AddStat(summary, 0, "Đang đọc ổ đĩa…", "Ổ VẬT LÝ / PHÂN VÙNG");
            spaceSummary = AddStat(summary, 1, "—", "DUNG LƯỢNG TRỐNG");
            AddStat(summary, 2, "Xem trước khi dọn", "BẠN CHỌN FILE CẦN XÓA");
            body.Controls.Add(summary);
            var driveHeader = new Panel { Dock = DockStyle.Top, Height = 40, Margin = new Padding(0) };
            var title = Theme.Label("Chọn ổ đĩa", 12, Theme.Ink, true); title.Location = new Point(0, 6); driveHeader.Controls.Add(title);
            refreshButton = Theme.Button("Làm mới", false); refreshButton.MinimumSize = new Size(95, 30); refreshButton.Height = 30;
            refreshButton.Anchor = AnchorStyles.Top | AnchorStyles.Right; driveHeader.Controls.Add(refreshButton);
            driveHeader.Resize += delegate { refreshButton.Location = new Point(driveHeader.Width - refreshButton.Width, 0); };
            refreshButton.Click += async delegate { await DiscoverDrives(); };
            body.Controls.Add(driveHeader);
            driveCards = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, MinimumSize = new Size(0, 152),
                MaximumSize = new Size(0, 310), AutoScroll = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
            body.Controls.Add(driveCards);

            var folders = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, Height = 92, BackColor = Color.White, Padding = new Padding(10), Margin = new Padding(0, 0, 0, 12) };
            folders.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); folders.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
            var folderArea = new Panel { Dock = DockStyle.Fill };
            var folderCaption = Theme.Label("THƯ MỤC BỔ SUNG (TÙY CHỌN)", 7.7F, Theme.Muted, true); folderCaption.Dock = DockStyle.Top;
            folderList = new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, HorizontalScrollbar = true, Font = new Font("Segoe UI", 9) };
            folderArea.Controls.Add(folderCaption); folderArea.Controls.Add(folderList); folderList.BringToFront();
            folders.Controls.Add(folderArea, 0, 0);
            var folderActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            var addFolder = Theme.Button("+ Thư mục", false); addFolder.MinimumSize = new Size(100, 32); addFolder.Height = 32;
            addFolder.Click += delegate
            {
                if (busy) return; string picked = null;
                try { picked = FolderPicker.Choose(Handle, folderList.Items.Count > 0 ? (string)folderList.Items[folderList.Items.Count - 1] : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)); }
                catch (Exception ex)
                {
                    Log("Dùng hộp chọn thư mục dự phòng: " + ex.Message);
                    using (var d = new FolderBrowserDialog { Description = "Chọn thư mục muốn rà soát", ShowNewFolderButton = false })
                        if (d.ShowDialog(this) == DialogResult.OK) picked = d.SelectedPath;
                }
                if (!String.IsNullOrEmpty(picked) && !folderList.Items.Contains(picked)) folderList.Items.Add(picked);
            };
            var removeFolder = Theme.Button("Bỏ chọn", false); removeFolder.MinimumSize = new Size(90, 32); removeFolder.Height = 32;
            removeFolder.Click += delegate { if (!busy && folderList.SelectedIndex >= 0) folderList.Items.RemoveAt(folderList.SelectedIndex); };
            folderActions.Controls.Add(addFolder); folderActions.Controls.Add(removeFolder); folders.Controls.Add(folderActions, 1, 0);
            body.Controls.Add(folders);

            var options = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Color.White, Padding = new Padding(16), ColumnCount = 1, Margin = new Padding(0, 0, 0, 12) };
            options.Controls.Add(Theme.Label("Bạn muốn rà soát gì?", 12, Theme.Ink, true));
            options.Controls.Add(Theme.Label("Sau khi quét xong, vào File trùng để tìm trùng từ danh mục.", 9, Theme.Muted, false));
            oldOption = new CheckBox { Text = "Video / ảnh cũ dùng làm clip", Checked = true, AutoSize = true };
            options.Controls.Add(oldOption);
            oldOption.CheckedChanged += delegate { ageInput.Enabled = extensionsInput.Enabled = oldOption.Checked && !busy; };
            var ageRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(20, 0, 0, 4) };
            ageRow.Controls.Add(Theme.Label("Lần chỉnh sửa cuối cách đây hơn", 9, Theme.Muted, false));
            ageInput = new NumericUpDown { Minimum = 1, Maximum = 30, Value = 2, Width = 49, Height = 26, Margin = new Padding(7, 0, 7, 0) };
            ageRow.Controls.Add(ageInput); ageRow.Controls.Add(Theme.Label("năm", 9, Theme.Muted, false)); options.Controls.Add(ageRow);
            var extCaption = Theme.Label("Đuôi video / ảnh (có thể sửa, ngăn cách bằng dấu phẩy):", 8.5F, Theme.Muted, false);
            extCaption.Margin = new Padding(20, 3, 0, 4); options.Controls.Add(extCaption);
            extensionsInput = new TextBox { Text = DefaultExtensions, Multiline = true, ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Top, Height = 48, Margin = new Padding(20, 0, 0, 6), BorderStyle = BorderStyle.FixedSingle };
            options.Controls.Add(extensionsInput);
            var hint = Theme.Label("File cũ vẫn có thể đang được dùng trong dự án. Hãy kiểm tra trước khi dọn.", 8.5F, Theme.Teal, false);
            hint.Margin = new Padding(20, 0, 0, 0); options.Controls.Add(hint);
            body.Controls.Add(options);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, Margin = new Padding(0), Padding = new Padding(0, 6, 0, 0) };
            scanButton = Theme.Button("Bắt đầu quét", true); scanButton.Width = 165; scanButton.AutoSize = false;
            scanButton.Click += async delegate { await StartScan(); };
            stopButton = Theme.Button("Dừng quét", false); stopButton.Enabled = false;
            stopButton.Click += delegate { if (scanCancellation != null) { scanCancellation.Cancel(); stopButton.Enabled = false; statusText.Text = "Đang dừng…"; } };
            actions.Controls.Add(scanButton); actions.Controls.Add(stopButton); page.Controls.Add(actions); scrolling.BringToFront();
            var reopen = Theme.Button("Mở lượt quét đã lưu…", false);
            reopen.Click += async delegate { await OpenCatalog(); };
            actions.Controls.Add(reopen);
            var scope = Theme.Label("Quét cả file ẩn và thư mục hệ thống có thể đọc. Các mục chưa đọc được có báo cáo riêng.", 8.5F, Theme.Muted, false);
            scope.Margin = new Padding(0, 0, 0, 12); body.Controls.Add(scope);
        }

        private Label AddStat(TableLayoutPanel parent, int column, string value, string caption)
        {
            var card = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(column == 0 ? 0 : 8, 0, 0, 0), Padding = new Padding(14, 10, 10, 5) };
            var v = Theme.Label(value, 13, Theme.Ink, true); v.Location = new Point(14, 10);
            var c = Theme.Label(caption, 7.7F, Theme.Muted, false); c.Location = new Point(14, 47);
            card.Controls.Add(v); card.Controls.Add(c); parent.Controls.Add(card, column, 0); return v;
        }

        private void BuildResults(int index, bool old)
        {
            var view = views[index];
            var head = new Panel { Dock = DockStyle.Top, Height = 97 };
            var summary = Theme.Label("Chưa có kết quả. Bắt đầu bằng việc chọn nơi quét.", 12, Theme.Ink, true);
            summary.Location = new Point(0, 2); head.Controls.Add(summary);
            if (old) oldSummary = summary; else duplicatesSummary = summary;
            var note = Theme.Label(old ? "Lọc theo lần sửa cuối. File thiếu ngày được để trống trong danh mục." : "Nhóm theo dung lượng và SHA-256. App đối chiếu từng byte trước khi dọn.", 9, Theme.Muted, false);
            note.Location = new Point(0, 30); head.Controls.Add(note);
            var actions = new FlowLayoutPanel { Location = new Point(0, 55), Height = 40, Width = 800, WrapContents = false };
            var select = Theme.Button(old ? "Chọn file đã quá mốc" : "Chọn các bản dư", false);
            select.Click += async delegate { if (busy || catalogLoading) return;
                if (catalogResult != null) { await SetCatalogBulkSelection(old, true); return; }
                if (result == null || result.Cancelled) return;
                SetPathsSelected((old ? oldRows : duplicateRows).Where(r => !r.Protected).Select(r => r.File.FullPath), true); };
            var clear = Theme.Button("Bỏ chọn tất cả", false);
            clear.Click += async delegate { if (busy || catalogLoading) return;
                if (catalogResult != null) { await SetCatalogBulkSelection(old, false); return; }
                SetPathsSelected((old ? oldRows : duplicateRows).Select(r => r.File.FullPath), false); };
            var open = Theme.Button("Mở vị trí file", false); open.Click += delegate { OpenSelectedLocation(old); };
            if (!old) { analyze.Enabled = false; analyze.Click += async delegate { await AnalyzeInventory(); }; actions.Controls.Add(analyze); }
            actions.Controls.Add(select); actions.Controls.Add(clear); actions.Controls.Add(open); head.Controls.Add(actions);
            view.Controls.Add(head);
            var grid = MakeGrid(old);
            ((PathGrid)grid).EnablePathCopy(5);
            view.Controls.Add(grid); grid.BringToFront();
            if (old) oldGrid = grid; else duplicatesGrid = grid;
            BuildPager(view, old ? 1 : 0);
        }

        private DataGridView MakeGrid(bool old, bool links = false)
        {
            var grid = new PathGrid { Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersVisible = false, VirtualMode = true, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoGenerateColumns = false, EnableHeadersVisualStyles = false, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Theme.Line, ColumnHeadersHeight = 40, RowTemplate = { Height = 43 }, EditMode = DataGridViewEditMode.EditOnEnter };
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(231, 237, 246), ForeColor = Theme.Ink, Font = new Font("Segoe UI", 9, FontStyle.Bold), Padding = new Padding(5) };
            grid.DefaultCellStyle = new DataGridViewCellStyle { ForeColor = Theme.Ink, BackColor = Color.White, SelectionBackColor = Color.FromArgb(225, 237, 255), SelectionForeColor = Theme.Ink, Padding = new Padding(5) };
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Selected", HeaderText = "Chọn", Width = 48, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Tên file", Width = 200, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = old ? "Trạng thái" : "Nhóm / xử lý", Width = 210, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Size", HeaderText = "Dung lượng", Width = 92, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", HeaderText = "Sửa lần cuối", Width = 112, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Path", HeaderText = "Đường dẫn đầy đủ", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 160, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.CellValueNeeded += delegate(object sender, DataGridViewCellValueEventArgs e)
            {
                var list = links ? linkRows : old ? oldRows : duplicateRows; if (e.RowIndex < 0 || e.RowIndex >= list.Count) return; var r = list[e.RowIndex];
                switch (e.ColumnIndex)
                {
                    case 0: e.Value = r.Selected; break;
                    case 1: e.Value = Path.GetFileName(r.File.FullPath); break;
                    case 2: e.Value = !String.IsNullOrEmpty(r.StatusLabel) ? r.StatusLabel : r.Protected ? (old ? "Giữ lại" : r.GroupLabel + " · Giữ lại") : (old ? "Cần kiểm tra" : r.GroupLabel + " · Bản dư"); break;
                    case 3: e.Value = Theme.Bytes(r.File.Length); break;
                    case 4: e.Value = DisplayDate(r.File.LastWriteTimeUtc, false); break;
                    case 5: e.Value = r.File.FullPath; break;
                }
            };
            grid.CellValuePushed += delegate(object sender, DataGridViewCellValueEventArgs e)
            {
                var list = links ? linkRows : old ? oldRows : duplicateRows; if (e.RowIndex < 0 || e.RowIndex >= list.Count || e.ColumnIndex != 0 || busy || catalogLoading) return;
                var r = list[e.RowIndex];
                if (catalogResult != null) { QueueCatalogSelection(r.StoredId, !r.Protected && Convert.ToBoolean(e.Value)); return; }
                SetPathsSelected(new[] { r.File.FullPath }, !r.Protected && Convert.ToBoolean(e.Value));
            };
            grid.CellBeginEdit += delegate(object sender, DataGridViewCellCancelEventArgs e)
            { var list = links ? linkRows : old ? oldRows : duplicateRows; if (e.RowIndex < 0 || e.RowIndex >= list.Count || busy || catalogLoading || !CanReviewCleanup() || list[e.RowIndex].Protected) e.Cancel = true; };
            grid.CurrentCellDirtyStateChanged += delegate { if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            grid.CellFormatting += delegate(object sender, DataGridViewCellFormattingEventArgs e)
            { var list = links ? linkRows : old ? oldRows : duplicateRows; if (e.RowIndex >= 0 && e.RowIndex < list.Count && list[e.RowIndex].Protected) e.CellStyle.ForeColor = Theme.Teal; };
            grid.CellToolTipTextNeeded += delegate(object sender, DataGridViewCellToolTipTextNeededEventArgs e)
            { var list = links ? linkRows : old ? oldRows : duplicateRows; if (e.RowIndex >= 0 && e.RowIndex < list.Count) e.ToolTipText = list[e.RowIndex].File.FullPath; };
            grid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0 && e.ColumnIndex > 0) { if (links) ShowFamily(e.RowIndex); else OpenSelectedLocation(old); } };
            return grid;
        }

        private void BuildInventory()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 82 };
            inventorySummary = Theme.Label("Danh mục xuất hiện sau khi quét.", 12, Theme.Ink, true); inventorySummary.Location = new Point(0, 2);
            header.Controls.Add(inventorySummary);
            var actions = new FlowLayoutPanel { Location = new Point(0, 34), Width = 800, Height = 45 };
            var export = Theme.Button("Xuất danh mục CSV…", false); export.Click += async delegate { await ExportCatalog(false); };
            var location = Theme.Button("Mở vị trí file", false); location.Click += delegate { OpenInventoryLocation(); };
            actions.Controls.Add(export); actions.Controls.Add(location); header.Controls.Add(actions); views[3].Controls.Add(header);
            inventoryGrid = MakeReadOnlyGrid(new[] { "Tên file", "Dung lượng", "Sửa lần cuối", "Trạng thái", "Đường dẫn đầy đủ" }, new[] { 190, 100, 115, 165, 220 });
            ((PathGrid)inventoryGrid).EnablePathCopy(4);
            inventoryGrid.CellValueNeeded += delegate(object sender, DataGridViewCellValueEventArgs e)
            {
                if (e.RowIndex < 0 || e.RowIndex >= inventoryRows.Count) return; var row = inventoryRows[e.RowIndex];
                switch (e.ColumnIndex)
                {
                    case 0: e.Value = Path.GetFileName(row.Snapshot.FullPath); break;
                    case 1: e.Value = Theme.Bytes(row.Snapshot.Length); break;
                    case 2: e.Value = DisplayDate(row.Snapshot.LastWriteTimeUtc, false); break;
                    case 3: e.Value = !row.Available ? "Đã chuyển / không còn" : row.ProtectedCleanup ? "Được bảo vệ khi dọn" : row.Keeper ? "Bản giữ lại" : row.Snapshot.LinkCount > 1 ? "Hard link" : "Đã ghi nhận"; break;
                    case 4: e.Value = row.Snapshot.FullPath; break;
                }
            };
            inventoryGrid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) OpenInventoryLocation(); };
            views[3].Controls.Add(inventoryGrid); inventoryGrid.BringToFront(); BuildPager(views[3], 2);
        }

        private void BuildIssues()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 82 };
            issuesSummary = Theme.Label("Nhấp đúp một dòng để xem lý do và cách xử lý.", 12, Theme.Ink, true); issuesSummary.Location = new Point(0, 2); header.Controls.Add(issuesSummary);
            var export = Theme.Button("Xuất báo cáo CSV đầy đủ…", false); export.Location = new Point(0, 34);
            export.Click += async delegate { await ExportCatalog(true); }; header.Controls.Add(export); views[4].Controls.Add(header);
            issueGrid = MakeReadOnlyGrid(new[] { "Loại", "Đường dẫn", "Lý do" }, new[] { 145, 255, 420 });
            ((PathGrid)issueGrid).EnablePathCopy(1);
            issueGrid.Columns[2].MinimumWidth = 300;
            issueGrid.Columns[2].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            issueGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
            issueGrid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) {
                if (e.RowIndex < 0 || e.RowIndex >= issueRows.Count) return;
                var issue = issueRows[e.RowIndex];
                MessageBox.Show(this, issue.Path + Environment.NewLine + Environment.NewLine + issue.Reason, "Lý do · " + issue.Category);
            };
            issueGrid.CellValueNeeded += delegate(object sender, DataGridViewCellValueEventArgs e)
            {
                if (e.RowIndex < 0 || e.RowIndex >= issueRows.Count) return; var row = issueRows[e.RowIndex];
                e.Value = e.ColumnIndex == 0 ? row.Category : e.ColumnIndex == 1 ? row.Path : row.Reason;
            };
            views[4].Controls.Add(issueGrid); issueGrid.BringToFront(); BuildPager(views[4], 3);
        }

        private DataGridView MakeReadOnlyGrid(string[] headers, int[] widths)
        {
            var grid = new PathGrid { Dock = DockStyle.Fill, VirtualMode = true, ReadOnly = true, AllowUserToAddRows = false,
                AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, MultiSelect = false,
                BackgroundColor = Color.White, BorderStyle = BorderStyle.None, EnableHeadersVisualStyles = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, ColumnHeadersHeight = 40, RowTemplate = { Height = 42 } };
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(231, 237, 246), ForeColor = Theme.Ink, Font = new Font("Segoe UI", 9, FontStyle.Bold), Padding = new Padding(5) };
            grid.DefaultCellStyle = new DataGridViewCellStyle { ForeColor = Theme.Ink, BackColor = Color.White, SelectionBackColor = Color.FromArgb(225, 237, 255), SelectionForeColor = Theme.Ink, Padding = new Padding(5) };
            for (int i = 0; i < headers.Length; i++) grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = headers[i], Width = widths[i], MinimumWidth = 80,
                AutoSizeMode = i == headers.Length - 1 ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None, SortMode = DataGridViewColumnSortMode.NotSortable });
            return grid;
        }

        private void BuildPager(Panel view, int mode)
        {
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(0, 5, 0, 0), WrapContents = false };
            var previous = Theme.Button("‹ Trước", false); previous.MinimumSize = new Size(85, 31); previous.Height = 31;
            var next = Theme.Button("Sau ›", false); next.MinimumSize = new Size(85, 31); next.Height = 31;
            catalogPageLabels[mode] = Theme.Label("Chưa có trang kết quả", 9, Theme.Muted, false);
            catalogPageLabels[mode].Margin = new Padding(12, 8, 12, 0);
            catalogPageInputs[mode] = new NumericUpDown { Minimum = 1, Maximum = 1, Value = 1, Width = 85, Margin = new Padding(3, 5, 3, 0) };
            var go = Theme.Button("Đến trang", false); go.MinimumSize = new Size(95, 31); go.Height = 31;
            previous.Click += async delegate { await LoadCatalogPage(mode, Math.Max(0, catalogOffsets[mode] - CatalogPageSize)); };
            next.Click += async delegate { await LoadCatalogPage(mode, catalogOffsets[mode] + CatalogPageSize); };
            go.Click += async delegate { await LoadCatalogPage(mode, ((long)catalogPageInputs[mode].Value - 1) * CatalogPageSize); };
            footer.Controls.Add(previous); footer.Controls.Add(next); footer.Controls.Add(catalogPageLabels[mode]); footer.Controls.Add(catalogPageInputs[mode]); footer.Controls.Add(go);
            view.Controls.Add(footer);
            foreach (Control child in view.Controls) if (child is DataGridView) child.BringToFront();
        }

        private void BuildLog()
        {
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 50 };
            var save = Theme.Button("Lưu nhật ký…", false); save.Click += delegate { SaveLog(); };
            top.Controls.Add(save); views[5].Controls.Add(top);
            var cache = Theme.Button("Mở nơi lưu lượt quét", false);
            cache.Click += delegate { if (catalogResult != null) OpenCatalogFolder(); };
            top.Controls.Add(cache);
            logBox = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
                WordWrap = false, BackColor = Color.White, ForeColor = Theme.Ink, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.5F) };
            views[5].Controls.Add(logBox); logBox.BringToFront();
        }

        private void ShowPage(int index)
        {
            activePage = index;
            string[] titles = { "Dọn ổ đĩa, gọn không gian.", "Những file có cùng nội dung", "Video / ảnh đã lâu chưa sửa", "Danh mục file đã ghi nhận", "Phần chưa thể kiểm tra", "Theo dõi mỗi lần rà soát", "Sức khỏe ổ đĩa", "Hard Link · Đường dẫn chung dữ liệu" };
            string[] descriptions = { "Chọn phạm vi và bộ lọc. Mọi kết quả đều được xem trước khi dọn.", "Chọn bản dư cần dọn. Luôn giữ lại ít nhất một bản trong mỗi nhóm.", "Source đã quá mốc chỉnh sửa.", "Gồm file ẩn và hệ thống đọc được. Mỗi trang chỉ nạp tối đa 500 file.", "Xem từng đường dẫn và lý do; thư mục không đọc được có thể chứa số file chưa biết.", "Thông tin quét và dọn; báo cáo đầy đủ được giữ trong dữ liệu lượt quét.", "Chỉ số của từng thiết bị lưu trữ do Windows cung cấp.", "Nhấp đúp một dòng để xem các đường dẫn liên quan. Chọn riêng từng đường dẫn cần dọn." };
            pageTitle.Text = titles[index]; pageSubtitle.Text = descriptions[index];
            for (int i = 0; i < views.Length; i++) { views[i].Visible = i == index; nav[i].BackColor = i == index ? Color.FromArgb(43, 65, 94) : Theme.Navy; nav[i].ForeColor = i == index ? Color.White : Color.FromArgb(176, 194, 216); }
            if (catalogResult != null && index == 7 && !busy) QueueCatalogPage(4, catalogOffsets[4]);
            if (catalogResult != null && index >= 1 && index <= 4 && !busy) QueueCatalogPage(index - 1, catalogOffsets[index - 1]);
        }

        private async Task DiscoverDrives()
        {
            if (busy || discovering) return; discovering = true; refreshButton.Enabled = false; scanButton.Enabled = false;
            var selected = new HashSet<string>(driveChecks.Where(c => c.Checked).Select(c => (string)c.Tag), StringComparer.OrdinalIgnoreCase);
            try
            {
                var inventory = await Task.Run(() => DriveCatalog.Discover());
                driveCards.Controls.Clear(); driveChecks.Clear(); driveCapabilities.Clear();
                long free = 0; int readyCount = 0;
                foreach (var volume in inventory.Volumes)
                {
                    var card = new Panel { Width = 278, Height = 145, BackColor = Color.White, Margin = new Padding(0, 0, 10, 10) };
                    var check = new CheckBox { Text = volume.RootPath + "  " + (String.IsNullOrWhiteSpace(volume.Label) ? "Ổ đĩa" : volume.Label),
                        AutoEllipsis = true, Location = new Point(13, 12), Size = new Size(250, 26), Font = new Font("Segoe UI", 11, FontStyle.Bold),
                        Enabled = volume.CanScan, Tag = volume.RootPath, Checked = volume.CanScan && selected.Contains(volume.RootPath) };
                    card.Controls.Add(check); driveChecks.Add(check); driveCapabilities[check] = volume.CanScan;
                    var type = Theme.Label(volume.DriveKind + "  ·  " + volume.MediaType, 8.5F, Theme.Muted, false);
                    type.Location = new Point(15, 46); type.AutoSize = false; type.Size = new Size(250, 20); type.AutoEllipsis = true; card.Controls.Add(type);
                    var meter = new StorageMeter { Location = new Point(15, 77), Size = new Size(247, 6), UsedRatio = volume.TotalBytes > 0 ? 1.0 - (double)volume.FreeBytes / volume.TotalBytes : 0 };
                    card.Controls.Add(meter);
                    var capacity = Theme.Label(volume.IsReady ? Theme.Bytes(volume.FreeBytes) + " trống / " + Theme.Bytes(volume.TotalBytes) : "Chưa sẵn sàng", 8.5F, Theme.Ink, false);
                    capacity.Location = new Point(15, 94); card.Controls.Add(capacity);
                    var fs = Theme.Label(volume.FileSystem + (String.IsNullOrEmpty(volume.PhysicalDiskNames) ? "" : " · " + volume.PhysicalDiskNames), 7.5F, Theme.Muted, false);
                    fs.AutoSize = false; fs.AutoEllipsis = true; fs.Location = new Point(15, 117); fs.Size = new Size(247, 18); card.Controls.Add(fs);
                    driveCards.Controls.Add(card);
                    if (volume.IsReady) { free += volume.FreeBytes; readyCount++; }
                }
                driveSummary.Text = (inventory.PhysicalDiskCount.HasValue ? inventory.PhysicalDiskCount.Value.ToString() : "?") + " ổ  /  " + inventory.Volumes.Count + " phân vùng";
                spaceSummary.Text = Theme.Bytes(free);
                foreach (var warning in inventory.Warnings) Log(warning);
                Log("Đã nhận diện " + inventory.Volumes.Count + " ổ/phân vùng. Loại SSD/HDD theo dữ liệu Windows.");
            }
            catch (Exception ex) { Log("Không thể đọc danh sách ổ: " + ex.Message); driveSummary.Text = "Chưa đọc được ổ đĩa"; }
            finally { discovering = false; refreshButton.Enabled = !busy; scanButton.Enabled = !busy; }
        }

        private async Task StartScan()
        {
            if (busy || discovering) return;
            var roots = driveChecks.Where(c => c.Checked).Select(c => (string)c.Tag).Concat(folderList.Items.Cast<string>()).ToList();
            if (roots.Count == 0) { MessageBox.Show(this, "Hãy chọn ít nhất một ổ đĩa hoặc thêm thư mục muốn rà soát.", "Chọn nơi quét", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }

            var extensions = ParseExtensions(extensionsInput.Text);
            if (oldOption.Checked && extensions.Count == 0) { MessageBox.Show(this, "Nhập đuôi video / ảnh, ví dụ .mp4, .mov, .jpg, .png.", "Bộ lọc file cũ", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            var options = new ScanOptions { Roots = roots, FindDuplicates = false, FindOldSources = oldOption.Checked,
                SourceAgeYears = (int)ageInput.Value, SourceExtensions = extensions };
            result = null; catalogResult = null; catalogSummary = null;
            linkRows.Clear(); linkGrid.RowCount = 0; duplicateRows.Clear(); oldRows.Clear(); inventoryRows.Clear(); issueRows.Clear();
            duplicatesGrid.RowCount = oldGrid.RowCount = inventoryGrid.RowCount = issueGrid.RowCount = 0;
            cachedSelectedCount = cachedSelectedBytes = 0; catalogLoadVersion++;
            nav[1].Text = "02    File trùng"; nav[2].Text = "03    Video / ảnh cũ";
            duplicatesSummary.Text = oldSummary.Text = "Đang rà soát…"; UpdateSelection();
            scanCancellation = new CancellationTokenSource(); SetBusy(true, true);
            statusText.Text = "Đang rà soát…"; statusDetail.Text = "Bạn có thể tiếp tục dùng máy trong khi quét.";
            Log("Bắt đầu quét: " + String.Join("; ", roots));
            if (options.FindOldSources) Log("Video / ảnh cũ: hơn " + options.SourceAgeYears + " năm từ lần sửa cuối. Đuôi: " + String.Join(", ", extensions));
            try
            {
                string sessionFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MeriClean", "Scans", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(sessionFolder);
                string databasePath = Path.Combine(sessionFolder, "catalog.sqlite");
                Log("Lưu lượt quét: " + databasePath);
                var scan = await Task.Run(() => ScanWorker.Run(Application.ExecutablePath, options, databasePath, scanCancellation.Token, p => { lock (progressLock) latestProgress = p; }));
                lock (progressLock) latestProgress = null;
                progressBar.Style = ProgressBarStyle.Continuous;
                progressBar.Value = scan.CanClean ? 100 : 0;
                lastScanPulse = DateTime.MinValue;
                statusText.Text = scan.CanClean ? "Đang mở kết quả" : "Lượt quét chưa hoàn tất";
                await AttachCatalog(scan, false);
                SetCatalogCompletionStatus();
                ShowPage(scan.Cancelled || scan.Failed || !scan.CoverageComplete ? 4 : 3);
            }
            catch (OperationCanceledException) { SetCancelled(); }
            catch (Exception ex) { result = null; duplicatesSummary.Text = oldSummary.Text = "Lượt quét chưa hoàn tất. Hãy thử lại."; statusText.Text = "Quét chưa hoàn tất"; statusDetail.Text = ex.Message; Log("Lỗi quét: " + ex.Message); }
            finally
            {
                lock (progressLock) latestProgress = null;
                scanCancellation.Dispose(); scanCancellation = null; SetBusy(false, false);
                if (catalogResult != null && activePage >= 1 && activePage <= 4) QueueCatalogPage(activePage - 1, 0);
            }
        }

        private bool CanReviewCleanup()
        {
            return catalogResult != null ? catalogResult.CanClean : result != null && !result.Cancelled;
        }

        private async Task AttachCatalog(CatalogScanResult scan, bool clearSelection)
        {
            if (scan == null) throw new ArgumentNullException("scan");
            DatabaseSummary summary = await Task.Run(() =>
            {
                using (var db = new ScanDatabase(scan.DatabasePath, false))
                {
                    legacyLinks = db.GetInfo("hardlinks") != "1";
                    inventoryOnly = db.GetInfo("analysis") == "0";
                    if (clearSelection)
                        db.ExecuteWrite("UPDATE files SET old_candidate=0 WHERE old_candidate=1 AND (modified_utc<=? OR modified_utc>?)", DateTime.FromFileTimeUtc(0).Ticks, DateTime.MaxValue.Ticks);
                    if (clearSelection) {
                        db.ClearSelection(); db.Commit();
                    }
                    return db.GetSummary();
                }
            });

            result = null; catalogResult = scan; catalogSummary = summary;
            cachedSelectedCount = summary.SelectedCount; cachedSelectedBytes = summary.SelectedBytes;
            linkRows.Clear(); linkGrid.RowCount = 0; duplicateRows.Clear(); oldRows.Clear(); inventoryRows.Clear(); issueRows.Clear();
            duplicatesGrid.RowCount = oldGrid.RowCount = inventoryGrid.RowCount = issueGrid.RowCount = 0;
            for (int i = 0; i < catalogOffsets.Length; i++) catalogOffsets[i] = 0;
            UpdateCatalogSummaries(); UpdateSelection();
        }

        private void UpdateCatalogSummaries()
        {
            if (catalogSummary == null || catalogResult == null) return;
            duplicatesSummary.Text = !catalogResult.CanClean ? "Chưa hoàn tất kiểm tra trùng" : inventoryOnly ? "Danh mục chưa kiểm tra trùng" : catalogSummary.DuplicateGroups.ToString("N0") + " nhóm trùng · " + Theme.Bytes(catalogSummary.ReclaimableBytes) + " bản dư";
            oldSummary.Text = catalogSummary.OldCount.ToString("N0") + " video / ảnh cũ · trước " + catalogResult.CutoffUtc.ToLocalTime().ToString("dd/MM/yyyy");
            inventorySummary.Text = catalogSummary.FileCount.ToString("N0") + " đường dẫn · " + Theme.Bytes(catalogSummary.TotalBytes) + " theo tên · " + Theme.Bytes(catalogSummary.UniqueBytes) + " sau khi gộp Hard Link";
            linkSummary.Text = catalogSummary.LinkRows.ToString("N0") + " đường dẫn · " + catalogSummary.LinkData.ToString("N0") + " file độc lập" + (legacyLinks ? " · Quét mới để kiểm tra và dọn" : "");
            issuesSummary.Text = catalogSummary.IssueCount.ToString("N0") + " mục cần xem · không suy ra số file con trong thư mục chưa đọc được";
            nav[1].Text = "02    File trùng"; nav[2].Text = "03    Video / ảnh cũ";
            nav[3].Text = "04    Tất cả file"; nav[4].Text = "05    Mục chưa kiểm tra";
        }

        private void SetCatalogCompletionStatus()
        {
            if (catalogResult == null || catalogSummary == null) return;
            statusText.Text = catalogResult.Cancelled ? "Đã dừng · kết quả chưa hoàn tất" : catalogResult.Failed ? "Lượt quét chưa hoàn tất" : catalogResult.CoverageComplete ? "Đã duyệt xong phạm vi truy cập được" : "Đã duyệt xong · còn mục chưa kiểm tra";
            lastScanSummary = catalogSummary.FileCount.ToString("N0") + " file · " + Theme.Bytes(catalogSummary.TotalBytes) + " trong danh mục · " + catalogResult.HashedFiles.ToString("N0") + " file đã đọc để kiểm tra trùng · " + catalogSummary.IssueCount.ToString("N0") + " mục báo cáo";
            statusDetail.Text = String.IsNullOrEmpty(catalogResult.FailureMessage) ? lastScanSummary : catalogResult.FailureMessage;
            Log(statusText.Text + ". " + lastScanSummary);
            Log("Lượt quét đang hoạt động không phải bản snapshot tại một thời điểm. File đồng đội đang sửa có thể cần quét lại.");
        }

        private async Task OpenCatalog()
        {
            if (busy || catalogLoading) return;
            using (var dialog = new OpenFileDialog { Filter = "Lượt quét MeriClean (*.sqlite)|*.sqlite|Cơ sở dữ liệu (*.db)|*.db", CheckFileExists = true, Title = "Mở kết quả quét đã lưu" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                SetBusy(true, false); cancelTaskButton.Visible = false; statusText.Text = "Đang mở lượt quét đã lưu…";
                try
                {
                    var scan = await Task.Run(() => CatalogScanResult.Load(dialog.FileName));
                    await AttachCatalog(scan, true); SetCatalogCompletionStatus(); ShowPage(3);
                }
                catch (Exception ex) { statusText.Text = "Không mở được lượt quét"; statusDetail.Text = ex.Message; Log(statusText.Text + ": " + ex.Message); }
                finally { SetBusy(false, false); if (catalogResult != null) QueueCatalogPage(2, 0); }
            }
        }

        private long CatalogCount(int mode)
        {
            if (catalogSummary == null) return 0;
            return mode == 4 ? catalogSummary.LinkRows : mode == 0 ? catalogSummary.DuplicateRows : mode == 1 ? catalogSummary.OldCount : mode == 2 ? catalogSummary.FileCount : catalogSummary.IssueCount;
        }

        private async void QueueCatalogPage(int mode, long offset)
        {
            await LoadCatalogPage(mode, offset);
        }

        private async Task LoadCatalogPage(int mode, long offset)
        {
            if (busy || catalogResult == null || mode < 0 || mode > 4) return;
            int version = ++catalogLoadVersion; string path = catalogResult.DatabasePath;
            long count = CatalogCount(mode); long lastOffset = count == 0 ? 0 : ((count - 1) / CatalogPageSize) * CatalogPageSize;
            offset = Math.Max(0, Math.Min(offset, lastOffset));
            catalogLoading = true; UpdateSelection();
            await catalogQueryGate.WaitAsync();
            try
            {
                if (version != catalogLoadVersion || IsDisposed) return;
                var loaded = await Task.Run(() =>
                {
                    using (var db = new ScanDatabase(path, false))
                    {
                        if (mode == 4) return (object)db.ReadLinks(offset, CatalogPageSize);
                        if (mode == 3) return (object)db.ReadIssuesPage(offset, CatalogPageSize).Select(q => new CatalogIssueRow { Id = q.Id, Path = q.Path, Category = q.Category, Reason = IssueReason.Describe(q.Category, q.Reason) }).ToList();
                        return (object)(mode == 2 ? db.ReadInventoryPage(offset, CatalogPageSize) : db.ReadPage(mode == 1, offset, CatalogPageSize));
                    }
                });
                if (version != catalogLoadVersion || IsDisposed || catalogResult == null || catalogResult.DatabasePath != path) return;
                catalogOffsets[mode] = offset;
                if (mode < 2 || mode == 4)
                {
                    var target = mode == 4 ? linkRows : mode == 0 ? duplicateRows : oldRows; target.Clear();
                    foreach (var row in (List<StoredFile>)loaded) target.Add(ToResultRow(row, mode == 1));
                    var grid = mode == 4 ? linkGrid : mode == 0 ? duplicatesGrid : oldGrid; grid.RowCount = target.Count; grid.Invalidate();
                }
                else if (mode == 2) { inventoryRows.Clear(); inventoryRows.AddRange((List<StoredFile>)loaded); inventoryGrid.RowCount = inventoryRows.Count; inventoryGrid.Invalidate(); }
                else { issueRows.Clear(); issueRows.AddRange((List<CatalogIssueRow>)loaded); issueGrid.RowCount = issueRows.Count; issueGrid.Invalidate(); }
                long pagesCount = Math.Max(1, (count + CatalogPageSize - 1) / CatalogPageSize);
                catalogPageInputs[mode].Maximum = pagesCount; catalogPageInputs[mode].Value = offset / CatalogPageSize + 1;
                catalogPageLabels[mode].Text = "Trang " + (offset / CatalogPageSize + 1).ToString("N0") + " / " + pagesCount.ToString("N0") + " · " + count.ToString("N0") + " dòng";
            }
            catch (Exception ex) { if (!IsDisposed) { statusText.Text = "Không đọc được trang kết quả"; statusDetail.Text = ex.Message; Log(statusText.Text + ": " + ex.Message); } }
            finally { catalogQueryGate.Release(); if (version == catalogLoadVersion && !IsDisposed) { catalogLoading = false; UpdateSelection(); } }
        }

        private static ResultRow ToResultRow(StoredFile row, bool mediaTab)
        {
            bool protect = row.ProtectedCleanup || row.Keeper || !row.Available;
            string group = row.GroupId.HasValue ? "#" + row.GroupId.Value : "";
            string label = !row.Available ? "Chưa xác minh" : row.ProtectedCleanup ? "Được bảo vệ" :
                row.Keeper ? group + " · Giữ lại" : row.GroupId.HasValue ? group + " · Bản dư" : "Cần kiểm tra";
            if (row.OldCandidate && !CatalogScanner.KnownDate(row.Snapshot.LastWriteTimeUtc))
                label = mediaTab ? (protect ? "Chưa rõ tuổi · Giữ lại" : "Chưa rõ tuổi · Chọn riêng")
                    : group + (protect ? " · Giữ lại" : " · Bản dư") + " · Chưa rõ tuổi";
            if (row.Snapshot.LinkCount > 1)
                label = row.Snapshot.LinkCount + " tên · " + (protect ? "Giữ lại" : row.GroupId.HasValue ? group + " · Bản dư" : "Chọn riêng");
            return new ResultRow { StoredId = row.Id, File = row.Snapshot, Selected = row.Selected,
                Protected = protect, GroupLabel = group, StatusLabel = label };
        }

        private async void QueueCatalogSelection(long id, bool selected)
        {
            if (busy || catalogLoading || catalogResult == null || !catalogResult.CanClean) return;
            catalogLoading = true; UpdateSelection(); string path = catalogResult.DatabasePath;
            try
            {
                long linkDelta = 0;
                var state = await Task.Run(() =>
                {
                    using (var db = new ScanDatabase(path, false))
                    {
                        var before = db.ReadFile(id); if (before == null) return null;
                        var snap = before.Snapshot;
                        long previous = snap.LinkCount > 1 ? db.SelectedLinkBytes(snap.IdentityKey) : 0;
                        db.SetSelected(id, selected); db.Commit(); var after = db.ReadFile(id);
                        if (snap.LinkCount > 1) linkDelta = db.SelectedLinkBytes(snap.IdentityKey) - previous;
                        return new[] { before, after };
                    }
                });
                if (state == null || state[1] == null || catalogResult == null || catalogResult.DatabasePath != path) return;
                if (state[0].Selected != state[1].Selected)
                {
                    int sign = state[1].Selected ? 1 : -1;
                    cachedSelectedCount = Math.Max(0, cachedSelectedCount + sign); cachedSelectedBytes = Math.Max(0, cachedSelectedBytes + (state[1].Snapshot.LinkCount > 1 ? linkDelta : sign * state[1].Snapshot.Length));
                }
                foreach (var row in duplicateRows.Concat(oldRows).Concat(linkRows)) if (row.StoredId == id) row.Selected = state[1].Selected;
                duplicatesGrid.Invalidate(); oldGrid.Invalidate(); linkGrid.Invalidate();
            }
            catch (Exception ex) {
                duplicatesGrid.Invalidate(); oldGrid.Invalidate(); linkGrid.Invalidate();
                statusText.Text = "Không lưu được lựa chọn"; statusDetail.Text = ex.Message; Log(statusText.Text + ": " + ex.Message);
            }
            finally { catalogLoading = false; UpdateSelection(); }
        }

        private async Task SetCatalogBulkSelection(bool old, bool selected)
        {
            if (busy || catalogLoading || catalogResult == null || !catalogResult.CanClean) return;
            SetBusy(true, false); cancelTaskButton.Visible = false; statusText.Text = "Đang cập nhật lựa chọn cho toàn bộ kết quả…";
            try
            {
                string path = catalogResult.DatabasePath;
                catalogSummary = await Task.Run(() => { using (var db = new ScanDatabase(path, false)) { db.SelectAll(old, selected); db.Commit(); return db.GetSummary(); } });
                cachedSelectedCount = catalogSummary.SelectedCount; cachedSelectedBytes = catalogSummary.SelectedBytes;
                statusText.Text = "Đã cập nhật lựa chọn · gồm cả các trang chưa mở";
            }
            catch (Exception ex) { statusText.Text = "Không cập nhật được lựa chọn"; statusDetail.Text = ex.Message; Log(statusText.Text + ": " + ex.Message); }
            finally { SetBusy(false, false); if (activePage == 7) QueueCatalogPage(4, catalogOffsets[4]); else if (activePage >= 1 && activePage <= 4) QueueCatalogPage(activePage - 1, catalogOffsets[activePage - 1]); }
        }

        private static HashSet<string> ParseExtensions(string input)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var token in input.Split(new[] { ',', ';', ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var ext = token.Trim().ToLowerInvariant(); if (!ext.StartsWith(".")) ext = "." + ext;
                if (ext.Length > 1 && ext.Skip(1).All(c => Char.IsLetterOrDigit(c))) set.Add(ext);
            }
            return set;
        }

        private void SetCancelled()
        {
            result = null; duplicateRows.Clear(); oldRows.Clear(); duplicatesGrid.RowCount = oldGrid.RowCount = 0;
            duplicatesSummary.Text = oldSummary.Text = "Lượt quét đã dừng. Quét lại để có kết quả đầy đủ.";
            statusText.Text = "Đã dừng quét"; statusDetail.Text = "Chưa có kết quả đủ để dọn. Hãy bắt đầu lượt quét mới."; Log("Người dùng dừng quét. Không cho dọn từ kết quả chưa đầy đủ.");
        }

        private void BuildResultRows()
        {
            duplicateRows.Clear(); oldRows.Clear(); var protectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int number = 0; long reclaim = 0;
            foreach (var group in result.DuplicateGroups)
            {
                number++; var files = group.Files.OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase).ToList();
                if (files.Count < 2) continue;
                protectedPaths.Add(files[0].FullPath); reclaim += (files.Count - 1) * files[0].Length;
                for (int i = 0; i < files.Count; i++) duplicateRows.Add(new ResultRow { File = files[i], Group = group, GroupLabel = "#" + number, Protected = i == 0 });
            }
            foreach (var file in result.OldSources.OrderBy(f => f.LastWriteTimeUtc))
                oldRows.Add(new ResultRow { File = file, Protected = protectedPaths.Contains(file.FullPath) });
            duplicatesGrid.RowCount = duplicateRows.Count; oldGrid.RowCount = oldRows.Count;
            duplicatesSummary.Text = result.DuplicateGroups.Count.ToString("N0") + " nhóm trùng  ·  " + Theme.Bytes(reclaim) + " bản dư có thể dọn";
            oldSummary.Text = oldRows.Count.ToString("N0") + " video / ảnh cũ  ·  Mốc " + result.CutoffUtc.ToLocalTime().ToString("dd/MM/yyyy");
            nav[1].Text = "02    File trùng (" + result.DuplicateGroups.Count + ")"; nav[2].Text = "03    Video / ảnh cũ (" + oldRows.Count + ")";
            UpdateSelection();
        }

        private List<ResultRow> GetSelection()
        {
            return duplicateRows.Concat(oldRows).Where(r => r.Selected && !r.Protected)
                .GroupBy(r => r.File.FullPath, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        }

        private void SetPathsSelected(IEnumerable<string> paths, bool selected)
        {
            var targets = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
            foreach (var row in duplicateRows.Concat(oldRows))
                if (targets.Contains(row.File.FullPath)) row.Selected = selected && !row.Protected;
            duplicatesGrid.Invalidate(); oldGrid.Invalidate(); UpdateSelection();
        }

        private void UpdateSelection()
        {
            analyze.Enabled = !busy && !catalogLoading && catalogResult != null && catalogResult.CanClean && inventoryOnly;
            if (catalogResult != null)
            {
                selectionText.Text = cachedSelectedCount.ToString("N0") + " đường dẫn · Ước tính " + Theme.Bytes(cachedSelectedBytes);
                cleanButton.Enabled = !busy && !catalogLoading && cachedSelectedCount > 0 && catalogResult.CanClean;
                return;
            }
            var chosen = GetSelection(); long size = chosen.Sum(r => r.File.Length);
            selectionText.Text = chosen.Count == 0 ? "Chưa chọn file để dọn" : "Đã chọn " + chosen.Count.ToString("N0") + " file · " + Theme.Bytes(size) + " (mỗi file chỉ tính một lần)";
            cleanButton.Enabled = !busy && result != null && !result.Cancelled && chosen.Count > 0;
        }

        private void UpdateProgress()
        {
            ScanProgress p; lock (progressLock) { p = latestProgress; latestProgress = null; }
            if (!busy) return;
            if (p == null) {
                if (scanCancellation != null && !scanCancellation.IsCancellationRequested && lastScanPulse != DateTime.MinValue && (DateTime.UtcNow - lastScanPulse).TotalSeconds >= 10)
                    statusDetail.Text = "Chờ tiến độ từ ổ đĩa hoặc chỉ mục · " + ((long)(DateTime.UtcNow - lastScanPulse).TotalSeconds) + " giây · Có thể dừng";
                return;
            }
            lastScanPulse = DateTime.UtcNow;
            var stages = new Dictionary<string, string> { {"Listing", "Đang đọc danh sách"}, {"Hashing", "Đang kiểm tra nội dung"}, {"Comparing", "Đang so sánh file"}, {"Checking", "Đang kiểm tra lại"}, {"Done", "Hoàn tất"}, {"Cancelled", "Đã dừng"} };
            statusText.Text = (catalogResult == null ? "Đang đọc danh sách: " : "Tìm trùng từ danh mục: ") + p.FilesScanned.ToString("N0") + " file, " + Theme.Bytes(p.BytesScanned) + " trong danh mục";
            string stage = p.Stage == "Indexing" ? "Đang lập chỉ mục" : stages.ContainsKey(p.Stage) ? stages[p.Stage] : p.Stage;
            statusDetail.Text = stage + (p.Stage == "Hashing" ? " · " + p.FilesHashed.ToString("N0") + " file đã băm · Đã đọc " + Theme.Bytes(p.ContentBytesRead) : "") + " · " + p.CurrentPath;
        }

        private void SetBusy(bool value, bool scanning)
        {
            lastScanPulse = value && scanning ? DateTime.UtcNow : DateTime.MinValue;
            busy = value; scanButton.Enabled = !value && !discovering; refreshButton.Enabled = !value && !discovering;
            stopButton.Enabled = value && scanning;
            cancelTaskButton.Visible = value; cancelTaskButton.Enabled = value;
            oldOption.Enabled = !value;
            ageInput.Enabled = extensionsInput.Enabled = !value && oldOption.Checked;
            foreach (var c in driveChecks) c.Enabled = !value && driveCapabilities[c];
            folderList.Enabled = !value; progressBar.Style = value ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
            progressBar.Value = value ? 0 : 100; UpdateSelection();
        }

        private async Task CleanSelection()
        {
            if (catalogResult != null) { await CleanCatalogSelection(); return; }
            if (busy || result == null || result.Cancelled) return;
            var chosen = GetSelection(); if (chosen.Count == 0) return;
            string message = "Chuyển " + chosen.Count.ToString("N0") + " file (" + Theme.Bytes(chosen.Sum(r => r.File.Length)) + ") vào Thùng rác?\n\n" +
                "App sẽ kiểm tra lại file trước khi dọn. File đã thay đổi hoặc bản giữ lại không còn khớp sẽ được bỏ qua.\n\n" +
                "Video / ảnh cũ vẫn có thể đang được dùng trong dự án dựng clip. Bạn có thể khôi phục file trong Thùng rác.";
            if (MessageBox.Show(this, message, "Xác nhận dọn các file đã chọn", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            scanCancellation = new CancellationTokenSource(); var cleanupToken = scanCancellation.Token;
            SetBusy(true, false); statusText.Text = "Đang kiểm tra lại các file đã chọn…";
            var successful = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int skipped = 0;
            try
            {
                // Verify each duplicate against the protected survivor, including selections made in the media tab.
                var verified = await Task.Run(() => VerifySelection(chosen));
                skipped = chosen.Count - verified.Count;
                foreach (var row in chosen.Where(r => !verified.Contains(r.File.FullPath))) Log("Bỏ qua vì file/bản giữ lại đã thay đổi hoặc không hỗ trợ Thùng rác: " + row.File.FullPath);
                statusText.Text = "Đang chuyển vào Thùng rác…";
                IntPtr owner = Handle;
                var outcomes = await RunSta(() =>
                {
                    var all = new List<RecycleResult>();
                    foreach (var path in verified)
                    {
                        if (cleanupToken.IsCancellationRequested) break;
                        var row = chosen.First(r => String.Equals(r.File.FullPath, path, StringComparison.OrdinalIgnoreCase));
                        try
                        {
                            var keepers = duplicateRows.Where(r => r.Protected && r.Group.Files.Any(f => String.Equals(f.FullPath, path, StringComparison.OrdinalIgnoreCase))).Select(r => r.File).ToList();
                            using (CleanupGuard.Acquire(row.File, keepers, cleanupToken))
                            {
                                var one = RecycleService.RecycleFiles(new[] { path }, owner); all.AddRange(one);
                                if (one.Any(x => x.Cancelled)) break;
                            }
                        }
                        catch (OperationCanceledException) { break; }
                        catch (Exception ex) { all.Add(new RecycleResult { Path = path, Error = ex.Message }); }
                    }
                    return all;
                });
                foreach (var outcome in outcomes)
                {
                    if (outcome.Success) { successful.Add(outcome.Path); Log("Đã chuyển vào Thùng rác: " + outcome.Path); }
                    else { skipped++; Log("Chưa dọn: " + outcome.Path + " — " + outcome.Error); }
                }
                skipped += verified.Count - outcomes.Count;
                statusText.Text = (cleanupToken.IsCancellationRequested ? "Đã dừng · Đã dọn " : "Đã dọn ") + successful.Count.ToString("N0") + " file · " + skipped.ToString("N0") + " file chưa dọn";
                statusDetail.Text = "Khôi phục nếu cần trong Thùng rác Windows. Dung lượng có thể chưa được giải phóng ngay.";
                foreach (var group in result.DuplicateGroups) group.Files.RemoveAll(f => successful.Contains(f.FullPath));
                result.DuplicateGroups.RemoveAll(g => g.Files.Count < 2); result.OldSources.RemoveAll(f => successful.Contains(f.FullPath));
                BuildResultRows();
            }
            catch (Exception ex) { statusText.Text = "Dọn chưa hoàn tất"; statusDetail.Text = ex.Message; Log("Lỗi dọn: " + ex.Message); }
            finally { scanCancellation.Dispose(); scanCancellation = null; SetBusy(false, false); }
        }

        private HashSet<string> VerifySelection(List<ResultRow> selected)
        {
            var valid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var keepers = duplicateRows.Where(r => r.Protected).ToDictionary(r => r.Group);
            foreach (var row in selected)
            {
                try
                {
                    if (!ScanEngine.IsUnchanged(row.File)) continue;
                    var drive = new DriveInfo(Path.GetPathRoot(row.File.FullPath)); if (drive.DriveType != DriveType.Fixed) continue;
                    bool matches = true;
                    foreach (var group in result.DuplicateGroups.Where(g => g.Files.Any(f => String.Equals(f.FullPath, row.File.FullPath, StringComparison.OrdinalIgnoreCase))))
                    {
                        var keeper = keepers[group].File;
                        if (String.Equals(keeper.FullPath, row.File.FullPath, StringComparison.OrdinalIgnoreCase) || !ScanEngine.IsUnchanged(keeper)) { matches = false; break; }
                    }
                    if (matches && ScanEngine.IsUnchanged(row.File)) valid.Add(row.File.FullPath);
                }
                catch { }
            }
            return valid;
        }

        private static Task<T> RunSta<T>(Func<T> work)
        {
            var completion = new TaskCompletionSource<T>();
            var thread = new Thread(() => { try { completion.SetResult(work()); } catch (Exception e) { completion.SetException(e); } });
            thread.IsBackground = true; thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
        }

        private void OpenSelectedLocation(bool old)
        {
            var grid = old ? oldGrid : duplicatesGrid; var rows = old ? oldRows : duplicateRows;
            if (grid.CurrentCell == null || grid.CurrentCell.RowIndex >= rows.Count) return;
            var path = rows[grid.CurrentCell.RowIndex].File.FullPath;
            if (!File.Exists(path)) { MessageBox.Show(this, "File không còn ở vị trí đã quét.", "Mở vị trí file"); return; }
            try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Không mở được vị trí file"); }
        }

        internal static string DisplayDate(DateTime date, bool export)
        {
            if (!CatalogScanner.KnownDate(date)) return "";
            return export ? date.ToString("o") : date.ToLocalTime().ToString("dd/MM/yyyy");
        }

        private void RestoreHistory()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(historyFile));
                if (!File.Exists(historyFile)) return;
                var tail = new Queue<string>();
                foreach (string line in File.ReadLines(historyFile))
                {
                    tail.Enqueue(line);
                    if (tail.Count > 3000) tail.Dequeue();
                }
                logLines.AddRange(tail);
                logBox.Lines = logLines.ToArray();
                logBox.SelectionStart = logBox.TextLength;
                logBox.ScrollToCaret();
            }
            catch (Exception ex) { logBox.Text = "Chưa đọc được lịch sử: " + ex.Message + Environment.NewLine; }
        }

        private async Task AnalyzeInventory()
        {
            if (!analyze.Enabled || catalogResult == null) return;
            string source = catalogResult.DatabasePath;
            string dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MeriClean", "Scans", "duplicates-" + Guid.NewGuid().ToString("N"), "catalog.sqlite");
            scanCancellation = new CancellationTokenSource();
            SetBusy(true, false);
            try
            {
                statusText.Text = "Đang chuẩn bị danh mục";
                Log("Tìm file trùng từ " + source);
                await Task.Run(() => {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var db = new ScanDatabase(source, false)) {
                        db.Execute("BEGIN IMMEDIATE");
                        try { File.Copy(source, dest); }
                        finally { db.Execute("ROLLBACK"); }
                    }
                });
                scanCancellation.Token.ThrowIfCancellationRequested();
                var scan = await Task.Run(() => ScanWorker.Run(Application.ExecutablePath, new ScanOptions(), dest,
                    scanCancellation.Token, p => { lock (progressLock) latestProgress = p; }));
                if (!scan.CanClean) { statusText.Text = "Phân tích chưa xong · Đang xem danh mục gốc"; Log(statusText.Text); return; }
                await AttachCatalog(scan, true);
                SetCatalogCompletionStatus();
                Log("Kết quả trùng: " + dest);
                ShowPage(1);
            }
            catch (Exception ex) { statusText.Text = "Phân tích chưa hoàn tất"; statusDetail.Text = ex.Message; Log(statusText.Text + " · " + ex.Message); }
            finally {
                lock (progressLock) latestProgress = null;
                scanCancellation.Dispose(); scanCancellation = null; SetBusy(false, false);
                if (activePage == 1) QueueCatalogPage(0, 0);
            }
        }

        private void Log(string message)
        {
            string line = "[" + DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss") + "] " + message; logLines.Add(line);
            try { File.AppendAllText(historyFile, line + Environment.NewLine, Encoding.UTF8); }
            catch (Exception ex) { line += " · Lưu nhật ký thất bại: " + ex.Message; }
            if (logBox != null) { logBox.AppendText(line + Environment.NewLine); }
        }

        private void SaveLog()
        {
            using (var dialog = new SaveFileDialog { Filter = "Nhật ký (*.txt)|*.txt", FileName = "MeriClean-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt" })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try { if (File.Exists(historyFile)) File.Copy(historyFile, dialog.FileName, true); else File.WriteAllLines(dialog.FileName, logLines, new UTF8Encoding(true)); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Không lưu được nhật ký"); }
        }

        private void OpenCatalogFolder()
        {
            if (catalogResult != null) System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + catalogResult.DatabasePath + "\"");
        }

        private void OpenInventoryLocation()
        {
            if (inventoryGrid.CurrentCell == null) return;
            int index = inventoryGrid.CurrentCell.RowIndex;
            if (index >= 0 && index < inventoryRows.Count)
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + inventoryRows[index].Snapshot.FullPath + "\"");
        }

        private async Task ExportCatalog(bool issues)
        {
            if (busy || catalogResult == null) return;
            using (var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = issues ? "MeriClean-muc-chua-kiem-tra.csv" : "MeriClean-danh-muc.csv" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string dest = dialog.FileName, source = catalogResult.DatabasePath;
                if (String.Equals(Path.GetFullPath(dest), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)) return;
                try { await Task.Run(() => {
                    using (var db = new ScanDatabase(source, false))
                    using (var q = db.Prepare(issues ? "SELECT path,category,reason FROM issues ORDER BY id" : "SELECT path,length,modified_utc FROM files ORDER BY id"))
                    using (var writer = new StreamWriter(dest, false, new UTF8Encoding(true)))
                    {
                        writer.WriteLine(issues ? "Đường dẫn,Loại,Lý do" : "Đường dẫn,Byte,Lần sửa UTC");
                        while (q.Read()) {
                            var values = new[] { q.GetString(0), q.GetString(1), issues ? IssueReason.Describe(q.GetString(1), q.GetString(2)) : DisplayDate(ScanDatabase.ReadDate(q.GetInt64(2)), true) };
                            writer.WriteLine(String.Join(",", values.Select(v => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"")));
                        }
                    }
                }); Log("Đã xuất " + dest); }
                catch (Exception ex) { Log("Chưa xuất hết dữ liệu: " + ex.Message); }
            }
        }

        private async Task CleanCatalogSelection()
        {
            if (busy || catalogLoading || !catalogResult.CanClean || cachedSelectedCount == 0) return;
            if (!ConfirmLinks()) return;
            if (MessageBox.Show(this, "Chuyển " + cachedSelectedCount.ToString("N0") + " đường dẫn đã chọn vào Thùng rác?\r\nƯớc tính sau khi làm trống Thùng rác: " + Theme.Bytes(cachedSelectedBytes),
                "Xác nhận dọn file", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            var scan = catalogResult; IntPtr owner = Handle;
            scanCancellation = new CancellationTokenSource(); var token = scanCancellation.Token;
            SetBusy(true, false);
            long moved = 0, skipped = 0;
            try
            {
                await RunSta(() => {
                    using (var db = new ScanDatabase(scan.DatabasePath, false))
                    {
                        long cursor = 0;
                        while (!token.IsCancellationRequested)
                        {
                            var page = db.ReadSelectedPage(cursor, 100);
                            if (page.Count == 0) break;
                            foreach (var row in page)
                            {
                                cursor = row.Id;
                                if (token.IsCancellationRequested) break;
                                try
                                {
                                    var survivor = row.GroupId.HasValue ? db.GetKeeper(row.GroupId.Value) : null;
                                    if (row.GroupId.HasValue && survivor == null) throw new IOException("Bản giữ lại không còn khả dụng.");
                                    if (row.Snapshot.LinkCount > 1 && survivor == null)
                                        db.VerifyOtherLink(row);
                                    if (survivor != null && survivor.Snapshot.IdentityKey == row.Snapshot.IdentityKey)
                                        throw new IOException("Bản giữ lại phải độc lập.");
                                    using (CleanupGuard.Acquire(row.Snapshot, survivor == null ? null : new[] { survivor.Snapshot }, token))
                                    {
                                        if (NativeFileSystem.HasNamedStreams(row.Snapshot.FullPath)) throw new IOException("File có luồng NTFS bổ sung.");
                                        var outcome = RecycleService.RecycleFiles(new[] { row.Snapshot.FullPath }, owner).Single();
                                        if (!outcome.Success) throw new IOException(outcome.Error);
                                    }
                                    db.MarkUnavailable(row.Id); moved++;
                                }
                                catch (OperationCanceledException) { break; }
                                catch (ScanDatabaseException) { throw; }
                                catch (Exception ex) { db.AppendIssue(row.Snapshot.FullPath, "CleanupSkipped", ex.Message); skipped++; }
                            }
                            db.Commit();
                        }
                    }
                    return true;
                });
                await AttachCatalog(scan, false);
                statusText.Text = "Đã chuyển " + moved + " file vào Thùng rác · " + skipped + " file bỏ qua";
                Log(statusText.Text);
            }
            catch (Exception ex) { Log("Dọn chưa hoàn tất: " + ex.Message); statusText.Text = "Dọn chưa hoàn tất"; }
            finally { scanCancellation.Dispose(); scanCancellation = null; SetBusy(false, false); if (activePage == 7) QueueCatalogPage(4, catalogOffsets[4]); else if (activePage >= 1 && activePage <= 4) QueueCatalogPage(activePage - 1, 0); }
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (busy) { e.Cancel = true; if (scanCancellation != null) { scanCancellation.Cancel(); statusText.Text = "Đang dừng tác vụ. Có thể đóng app sau khi tác vụ dừng."; } else statusText.Text = "Chờ tác vụ hoàn tất trước khi đóng app."; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && progressTimer != null) progressTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
