using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MeriClean
{
    internal static class Program
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--scan-worker") return ScanWorker.Execute(args[1]);
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show("Tác vụ chưa hoàn tất.\n\n" + e.Exception.Message,
                    "MeriClean", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            Application.Run(new MainForm());
            return 0;
        }
    }
}
