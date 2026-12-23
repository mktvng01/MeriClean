using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace MeriClean
{
    // The scanner owns its SQLite connection in a separate process. A blocked
    // filesystem driver must never prevent the interface from stopping a scan.
    internal static class ScanWorker
    {
        internal static CatalogScanResult Run(string executable, ScanOptions options, string dbPath, CancellationToken token, Action<ScanProgress> report)
        {
            return Run(executable, options, dbPath, token, report, TimeSpan.FromMinutes(15));
        }

        internal static CatalogScanResult Run(string executable, ScanOptions options, string dbPath, CancellationToken token, Action<ScanProgress> report, TimeSpan idleTimeout)
        {
            string request = Path.Combine(Path.GetDirectoryName(dbPath), "request.dat");
            using (var w = new BinaryWriter(File.Open(request, FileMode.CreateNew, FileAccess.Write, FileShare.None)))
            {
                w.Write(options.Roots.Count); foreach (string path in options.Roots) w.Write(path);
                w.Write(options.FindDuplicates); w.Write(options.FindOldSources); w.Write(options.SourceAgeYears);
                w.Write(options.SourceExtensions.Count); foreach (string ext in options.SourceExtensions) w.Write(ext);
            }
            var start = new ProcessStartInfo(executable, "--scan-worker \"" + dbPath + "\"") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardInput = true, RedirectStandardError = true
            };
            using (var child = new Process { StartInfo = start })
            {
                var timer = Stopwatch.StartNew();
                long lastSignal = 0;
                string lastPath = "", error = "";
                bool stopped = false, timeout = false;
                child.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                    if (e.Data == null) return;
                    var parts = e.Data.Split('\t');
                    if (parts.Length != 6) return;
                    long files, size, hashed, read;
                    if (!Int64.TryParse(parts[1], out files) || !Int64.TryParse(parts[2], out size) || !Int64.TryParse(parts[3], out hashed) || !Int64.TryParse(parts[4], out read)) return;
                    string path = Decode(parts[5]);
                    Interlocked.Exchange(ref lastPath, path);
                    Interlocked.Exchange(ref lastSignal, timer.ElapsedMilliseconds);
                    report(new ScanProgress { Stage = parts[0], FilesScanned = files, BytesScanned = size, FilesHashed = hashed, ContentBytesRead = read, CurrentPath = path });
                };
                child.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) error = e.Data; };
                child.Start(); child.BeginOutputReadLine(); child.BeginErrorReadLine();
                try
                {
                    while (!child.WaitForExit(200))
                    {
                        timeout = timer.ElapsedMilliseconds - Interlocked.Read(ref lastSignal) > idleTimeout.TotalMilliseconds;
                        if (!token.IsCancellationRequested && !timeout) continue;
                        stopped = true;
                        try { child.StandardInput.Close(); } catch (IOException) { }
                        if (!child.WaitForExit(4000)) { try { child.Kill(); } catch (InvalidOperationException) { } }
                        break;
                    }
                    if (!child.WaitForExit(5000)) throw new IOException("Windows chưa giải phóng tiến trình đọc ổ đĩa. Lượt quét chưa hoàn tất.");
                    child.WaitForExit(); // Flush the redirected progress and error streams.
                    if (stopped && File.Exists(dbPath))
                    {
                        using (var db = new ScanDatabase(dbPath, false))
                        {
                            string reason = timeout ? "Đã hết thời gian chờ tiến độ. Vị trí gần nhất: " + lastPath : "Đã dừng theo yêu cầu.";
                            db.SetInfo("status", timeout ? "failed" : "cancelled"); db.SetInfo("failure_message", reason);
                            db.AppendIssue(lastPath, timeout ? "NoProgress" : "Cancelled", reason); db.Commit();
                        }
                    }
                    if (!File.Exists(dbPath) || (!stopped && child.ExitCode != 0))
                    { if (token.IsCancellationRequested) throw new OperationCanceledException(token); throw new IOException("Tiến trình quét chưa hoàn tất. " + error); }
                    return CatalogScanResult.Load(dbPath);
                }
                finally { if (!child.HasExited) { try { child.Kill(); } catch (InvalidOperationException) { } } }
            }
        }

        internal static int Execute(string path)
        {
            try
            {
                var options = new ScanOptions();
                using (var r = new BinaryReader(File.OpenRead(Path.Combine(Path.GetDirectoryName(path), "request.dat"))))
                {
                    int roots = r.ReadInt32(); for (int i=0; i<roots; i++) options.Roots.Add(r.ReadString());
                    options.FindDuplicates = r.ReadBoolean(); options.FindOldSources = r.ReadBoolean(); options.SourceAgeYears = r.ReadInt32();
                    int extensions = r.ReadInt32(); options.SourceExtensions.Clear();
                    for (int i=0; i<extensions; i++) options.SourceExtensions.Add(r.ReadString());
                }
                var cancel = new CancellationTokenSource();
                var listener = new Thread(() => { try { Console.In.ReadLine(); } finally { cancel.Cancel(); } });
                listener.IsBackground = true; listener.Start();
                Action<ScanProgress> report = p => {
                    Console.WriteLine("{0}\t{1}\t{2}\t{3}\t{4}\t{5}", p.Stage, p.FilesScanned, p.BytesScanned, p.FilesHashed, p.ContentBytesRead,
                        Convert.ToBase64String(Encoding.UTF8.GetBytes(p.CurrentPath ?? "")));
                    Console.Out.Flush();
                };
                if (options.Roots.Count == 0) new CatalogScanner().Analyze(path, cancel.Token, report);
                else new CatalogScanner().Scan(options, path, cancel.Token, report);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 2; }
        }

        private static string Decode(string encoded) { return Encoding.UTF8.GetString(Convert.FromBase64String(encoded)); }
    }
}
