using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using MeriClean;

// In-memory UI invariants only. Never shows a window, discovers drives, scans,
// opens Explorer, or invokes cleanup. All file paths below are synthetic.
internal static class MainFormTests
{
    private static int assertions;
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static int Main()
    {
        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string history = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N") + ".log");
            using (var form = new MainForm(history))
            {
                // The inventory operation is attached to Shown. No message pump is used.
                Field<System.Windows.Forms.Timer>(form, "progressTimer").Stop();
                Check(!form.Visible, "test form is never shown");
                Check(Field<DataGridView>(form, "issueGrid").Columns[2].HeaderText == "Lý do", "reason column");
                var reason = IssueReason.Describe("ContentUnreadable", "Windows 32: test");
                Check(reason.Contains("khóa") && reason.Contains("Windows 32"), "lock guidance and original error");
                Check(IssueReason.Describe("DirectoryUnreadable", "Windows 5: test").Contains("quyền"), "permissions guidance");
                Check(Field<List<CheckBox>>(form, "driveChecks").Count == 0, "hidden construction does not discover real drives");
                SelectionSynchronizesAcrossTabs(form);
                TestPathAndHealth(form);
                CancellationAndBusyStateGateCleanup(form);
                RebuildingResultsClearsOldSelections(form);
                Check(!form.Visible, "tests never make the form visible");
                Invoke(form, "Log", "Saved message 1234");
                Field<System.Windows.Forms.Timer>(form, "progressTimer").Dispose();
            }
            using (var second = new MainForm(history))
                Check(Field<TextBox>(second, "logBox").Text.Contains("Saved message 1234"), "log restored after relaunch");
            System.IO.File.Delete(history);
            Check(MainForm.DisplayDate(DateTime.FromFileTimeUtc(0),false)=="" && MainForm.DisplayDate(DateTime.MinValue,true)=="", "missing dates empty in grid and CSV");
            Console.WriteLine("PASS: " + assertions + " hidden-form assertions; no scan or cleanup invoked.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }

    private static void TestPathAndHealth(MainForm form)
    {
        string path = @"\\server\Dự án\" + new string('x', 320) + ".jpg";
        Field<List<StoredFile>>(form,"inventoryRows").Add(new StoredFile { Snapshot = new FileSnapshot { FullPath = path } });
        Field<List<CatalogIssueRow>>(form,"issueRows").Add(new CatalogIssueRow { Path = path, Reason = "test" });
        Field<List<ResultRow>>(form,"linkRows").Add(new ResultRow { File = new FileSnapshot { FullPath = path, LinkCount = 2 } });
        foreach (string name in new[] { "inventoryGrid", "issueGrid", "linkGrid", "duplicatesGrid", "oldGrid" }) {
            var grid = Field<PathGrid>(form, name);
            bool media = name == "oldGrid" || name == "duplicatesGrid";
            if (!media) grid.RowCount = 1;
            grid.CurrentCell = grid[1,0];
            string expected = media ? Field<List<ResultRow>>(form, name == "oldGrid" ? "oldRows" : "duplicateRows")[0].File.FullPath : path;
            Check(grid.CurrentPath() == expected && grid.ContextMenuStrip.Items.Count == 1, "full path " + name);
        }
        using (var health = new DriveHealthView()) {
            var values = Enumerable.Repeat("—",17).ToArray();
            values[1] = "SSD"; values[3] = "40 °C";
            var sample = new List<string[]> { values };
            health.ShowDevices(sample);
            var grid = health.Controls.OfType<DataGridView>().Single();
            var temp = grid[1,2];
            Check((string)temp.Value == "40 °C", "temperature");
            values[3] = "41 °C"; health.ShowDevices(sample);
            Check(grid[1,2] == temp && (string)temp.Value == "41 °C", "updates in place");
            sample.Clear(); health.ShowDevices(sample);
            Check(grid.Columns.Count == 1, "removed device");
        }
    }

    private static void SelectionSynchronizesAcrossTabs(MainForm form)
    {
        var result = SyntheticResult();
        SetField(form, "result", result);
        Invoke(form, "BuildResultRows");
        var duplicateRows = Field<List<ResultRow>>(form, "duplicateRows");
        var oldRows = Field<List<ResultRow>>(form, "oldRows");
        var duplicateGrid = Field<DataGridView>(form, "duplicatesGrid");
        var oldGrid = Field<DataGridView>(form, "oldGrid");
        var keeper = duplicateRows.Single(r => r.Protected);
        var excess = duplicateRows.Single(r => !r.Protected);
        var oldKeeper = oldRows.Single(r => SamePath(r.File.FullPath, keeper.File.FullPath));
        var oldExcess = oldRows.Single(r => SamePath(r.File.FullPath, excess.File.FullPath));
        var unrelated = oldRows.Single(r => r.File.FullPath.EndsWith("standalone.jpg", StringComparison.OrdinalIgnoreCase));

        Check(duplicateRows.Count == 2 && oldRows.Count == 3, "one duplicate group plus three media candidates build complete rows");
        Check(duplicateGrid.RowCount == 2 && oldGrid.RowCount == 3, "virtual grid row counts match their backing lists");
        Check(keeper.File.LastWriteTimeUtc > excess.File.LastWriteTimeUtc, "most recently modified duplicate is protected even when input order differs");
        Check(oldKeeper.Protected && !oldExcess.Protected && !unrelated.Protected, "keeper protection follows the same path into the media tab");
        Check(Selection(form).Count == 0 && !Field<Button>(form, "cleanButton").Enabled, "all new results start unselected");
        Check(BeginEdit(duplicateGrid, duplicateRows.IndexOf(keeper)).Cancel, "keeper checkbox cannot enter edit mode");
        Check(BeginEdit(oldGrid, oldRows.IndexOf(oldKeeper)).Cancel, "keeper checkbox remains protected in media tab");
        Check(!BeginEdit(oldGrid, oldRows.IndexOf(oldExcess)).Cancel, "ordinary media candidate can enter edit mode");

        Select(form, new[] { excess.File.FullPath.ToUpperInvariant() }, true);
        Check(excess.Selected && oldExcess.Selected, "selecting either spelling synchronizes duplicate/media row state");
        Check(Checkbox(duplicateGrid, duplicateRows.IndexOf(excess)) && Checkbox(oldGrid, oldRows.IndexOf(oldExcess)), "both visible virtual checkbox values read selected");
        Check(Selection(form).Count == 1 && SamePath(Selection(form)[0].File.FullPath, excess.File.FullPath), "overlapping tabs produce one cleanup entry per path");
        Check(Field<Button>(form, "cleanButton").Enabled, "complete selected results enable cleanup");
        Check(Field<Label>(form, "selectionText").Text.Contains("1 file"), "selection summary counts a shared path only once");

        Select(form, new[] { oldExcess.File.FullPath }, false);
        Check(!excess.Selected && !oldExcess.Selected && Selection(form).Count == 0, "deselecting media row clears its duplicate row");
        Check(!Checkbox(duplicateGrid, duplicateRows.IndexOf(excess)) && !Checkbox(oldGrid, oldRows.IndexOf(oldExcess)), "virtual checkbox values reflect cross-tab deselection");
        Check(!Field<Button>(form, "cleanButton").Enabled, "no selected paths disables cleanup");

        PushCheckbox(oldGrid, oldRows.IndexOf(oldExcess), true);
        Check(excess.Selected && oldExcess.Selected && Selection(form).Count == 1, "media-grid edit event also synchronizes duplicate row");
        PushCheckbox(duplicateGrid, duplicateRows.IndexOf(excess), false);
        Check(!excess.Selected && !oldExcess.Selected, "duplicate-grid edit event synchronizes media row");

        Select(form, new[] { keeper.File.FullPath, oldKeeper.File.FullPath }, true);
        Check(!keeper.Selected && !oldKeeper.Selected && Selection(form).Count == 0, "bulk selection cannot select a protected keeper in either tab");
        // Defense in depth: even an inconsistent row state cannot enter cleanup selection.
        keeper.Selected = true;
        oldKeeper.Selected = true;
        Check(Selection(form).Count == 0, "cleanup selection filters protected rows independently of checkbox state");
        Select(form, new[] { keeper.File.FullPath }, false);

        Select(form, oldRows.Select(r => r.File.FullPath), true);
        Check(Selection(form).Count == 2, "select-all media includes only distinct removable paths");
        Check(!keeper.Selected && !oldKeeper.Selected, "select-all media retains duplicate keeper");
        Select(form, duplicateRows.Concat(oldRows).Select(r => r.File.FullPath), false);
    }

    private static void CancellationAndBusyStateGateCleanup(MainForm form)
    {
        var candidate = Field<List<ResultRow>>(form, "duplicateRows").Single(r => !r.Protected);
        Select(form, new[] { candidate.File.FullPath }, true);
        Invoke(form, "SetBusy", true, false);
        Check(!Field<Button>(form, "cleanButton").Enabled, "in-flight work disables cleanup even with a selection");
        var oldGrid = Field<DataGridView>(form, "oldGrid");
        var oldRows = Field<List<ResultRow>>(form, "oldRows");
        int candidateIndex = oldRows.FindIndex(r => SamePath(r.File.FullPath, candidate.File.FullPath));
        Check(BeginEdit(oldGrid, candidateIndex).Cancel, "busy state blocks checkbox editing");
        PushCheckbox(oldGrid, candidateIndex, false);
        Check(candidate.Selected, "busy state rejects pushed checkbox edits");
        Invoke(form, "SetBusy", false, false);
        Check(Field<Button>(form, "cleanButton").Enabled, "completed work restores valid selection action");

        Field<ScanResult>(form, "result").Cancelled = true;
        Invoke(form, "UpdateSelection");
        Check(!Field<Button>(form, "cleanButton").Enabled, "cancelled result cannot enable cleanup");
        Check(BeginEdit(oldGrid, candidateIndex).Cancel, "cancelled result cannot edit candidate checkboxes");

        Invoke(form, "SetCancelled");
        // StartScan always completes this transition in its finally block.
        Invoke(form, "SetBusy", false, false);
        Check(Field<ScanResult>(form, "result") == null, "cancellation drops the prior scan result");
        Check(Field<List<ResultRow>>(form, "duplicateRows").Count == 0 && Field<List<ResultRow>>(form, "oldRows").Count == 0,
            "cancellation clears actionable backing rows");
        Check(Field<DataGridView>(form, "duplicatesGrid").RowCount == 0 && oldGrid.RowCount == 0,
            "cancellation clears both virtual grids");
        Check(Selection(form).Count == 0 && !Field<Button>(form, "cleanButton").Enabled, "cancelled scan leaves no cleanup action");
    }

    private static void RebuildingResultsClearsOldSelections(MainForm form)
    {
        SetField(form, "result", SyntheticResult());
        Invoke(form, "BuildResultRows");
        var candidate = Field<List<ResultRow>>(form, "duplicateRows").Single(r => !r.Protected);
        Select(form, new[] { candidate.File.FullPath }, true);
        Check(Selection(form).Count == 1, "fresh result permits a new explicit selection");
        SetField(form, "result", new ScanResult { CutoffUtc = DateTime.UtcNow.AddYears(-2) });
        Invoke(form, "BuildResultRows");
        Check(Field<DataGridView>(form, "duplicatesGrid").RowCount == 0 && Field<DataGridView>(form, "oldGrid").RowCount == 0,
            "empty replacement result removes all prior grid rows");
        Check(Selection(form).Count == 0 && !Field<Button>(form, "cleanButton").Enabled, "new scan cannot inherit old cleanup selections");
    }

    private static ScanResult SyntheticResult()
    {
        var keeper = new FileSnapshot { FullPath = @"C:\MeriClean-SYNTHETIC-ONLY\keeper.mp4", Length = 4096,
            LastWriteTimeUtc = new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        var excess = new FileSnapshot { FullPath = @"C:\MeriClean-SYNTHETIC-ONLY\excess.mp4", Length = 4096,
            LastWriteTimeUtc = new DateTime(2022, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        var scan = new ScanResult { CutoffUtc = new DateTime(2024, 12, 21, 0, 0, 0, DateTimeKind.Utc) };
        scan.DuplicateGroups.Add(new DuplicateGroup { Id = "synthetic", Size = 4096, Files = new List<FileSnapshot> { excess, keeper } });
        scan.OldSources.Add(new SourceCandidate { FullPath = excess.FullPath.ToUpperInvariant(), Length = excess.Length, LastWriteTimeUtc = excess.LastWriteTimeUtc });
        scan.OldSources.Add(new SourceCandidate { FullPath = keeper.FullPath.ToUpperInvariant(), Length = keeper.Length, LastWriteTimeUtc = keeper.LastWriteTimeUtc });
        scan.OldSources.Add(new SourceCandidate { FullPath = @"C:\MeriClean-SYNTHETIC-ONLY\standalone.jpg", Length = 8192,
            LastWriteTimeUtc = new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
        return scan;
    }

    private static void Select(MainForm form, IEnumerable<string> paths, bool value)
    {
        Invoke(form, "SetPathsSelected", paths.ToList(), value);
    }

    private static List<ResultRow> Selection(MainForm form) { return (List<ResultRow>)Invoke(form, "GetSelection"); }
    private static bool SamePath(string first, string second) { return String.Equals(first, second, StringComparison.OrdinalIgnoreCase); }

    private static bool Checkbox(DataGridView grid, int row)
    {
        return Convert.ToBoolean(grid.Rows[row].Cells[0].Value);
    }

    private static DataGridViewCellCancelEventArgs BeginEdit(DataGridView grid, int row)
    {
        var args = new DataGridViewCellCancelEventArgs(0, row);
        typeof(DataGridView).GetMethod("OnCellBeginEdit", PrivateInstance).Invoke(grid, new object[] { args });
        return args;
    }

    private static void PushCheckbox(DataGridView grid, int row, bool value)
    {
        var args = new DataGridViewCellValueEventArgs(0, row) { Value = value };
        typeof(DataGridView).GetMethod("OnCellValuePushed", PrivateInstance, null, new[] { typeof(DataGridViewCellValueEventArgs) }, null)
            .Invoke(grid, new object[] { args });
    }

    private static T Field<T>(MainForm form, string name) { return (T)typeof(MainForm).GetField(name, PrivateInstance).GetValue(form); }
    private static void SetField(MainForm form, string name, object value) { typeof(MainForm).GetField(name, PrivateInstance).SetValue(form, value); }
    private static object Invoke(MainForm form, string name, params object[] args)
    {
        return typeof(MainForm).GetMethod(name, PrivateInstance).Invoke(form, args);
    }
    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new Exception("Assertion failed: " + message);
    }
}
