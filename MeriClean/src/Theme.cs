using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MeriClean
{
    internal static class Theme
    {
        public static readonly Color Navy = Color.FromArgb(20, 35, 57);
        public static readonly Color Ink = Color.FromArgb(29, 45, 66);
        public static readonly Color Muted = Color.FromArgb(104, 119, 138);
        public static readonly Color Blue = Color.FromArgb(44, 103, 232);
        public static readonly Color Teal = Color.FromArgb(16, 142, 125);
        public static readonly Color Background = Color.FromArgb(243, 246, 251);
        public static readonly Color Line = Color.FromArgb(224, 231, 240);

        public static Label Label(string text, float size, Color color, bool bold)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = color,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                BackColor = Color.Transparent };
        }
        public static Button Button(string text, bool primary)
        {
            var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(110, 36),
                Height = 38, Padding = new Padding(12, 3, 12, 3), FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Blue : Color.White, ForeColor = primary ? Color.White : Ink,
                Cursor = Cursors.Hand, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            b.FlatAppearance.BorderColor = primary ? Blue : Line;
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            if (primary) b.EnabledChanged += delegate {
                b.BackColor = b.Enabled ? Blue : Color.FromArgb(219, 227, 239);
                b.ForeColor = b.Enabled ? Color.White : Muted;
            };
            return b;
        }
        public static string Bytes(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
            double n = Math.Max(0, bytes); int u = 0;
            while (n >= 1024 && u < units.Length - 1) { n /= 1024; u++; }
            return n.ToString(u == 0 ? "N0" : "0.##") + " " + units[u];
        }
    }
    internal sealed class StorageMeter : Control
    {
        public double UsedRatio;
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.FromArgb(232, 238, 247));
            using (var b = new SolidBrush(UsedRatio > .9 ? Color.FromArgb(220, 131, 70) : Theme.Blue))
                e.Graphics.FillRectangle(b, 0, 0, (int)(Width * Math.Max(0, Math.Min(1, UsedRatio))), Height);
        }
    }
}
