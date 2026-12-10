using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WtKillSounds
{
    /// <summary>
    /// Stand-in "game" window used by the overlay test: a borderless dark
    /// window that owns a process literally named aces.exe, which is what the
    /// overlay looks for. Compiled to %TEMP%\aces.exe by dev/run-overlay-test.ps1.
    /// </summary>
    internal static class FakeGame
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private sealed class GameForm : Form
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                using (LinearGradientBrush sky = new LinearGradientBrush(ClientRectangle,
                    Color.FromArgb(0x2A, 0x39, 0x4B), Color.FromArgb(0x8C, 0xA6, 0xBC), 90f))
                {
                    g.FillRectangle(sky, ClientRectangle);
                }
                using (SolidBrush ground = new SolidBrush(Color.FromArgb(0x4C, 0x52, 0x3E)))
                {
                    g.FillRectangle(ground, 0, ClientSize.Height * 0.62f, ClientSize.Width, ClientSize.Height);
                }
                using (Font font = new Font("Consolas", 18f))
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
                {
                    g.DrawString("aces.exe test window  " + ClientSize.Width + "x" + ClientSize.Height,
                        font, brush, 24, 24);
                }
            }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); }
            catch { }
            Application.EnableVisualStyles();
            int width = 1280;
            int height = 720;
            if (args.Length >= 2 && !args[0].StartsWith("--"))
            {
                int.TryParse(args[0], out width);
                int.TryParse(args[1], out height);
            }
            bool focus = args.Length > 0 && Array.IndexOf(args, "--focus") >= 0;
            using (GameForm form = new GameForm())
            {
                form.FormBorderStyle = FormBorderStyle.None;
                form.StartPosition = FormStartPosition.Manual;
                form.Bounds = new Rectangle(240, 160, width, height);
                form.TopMost = false;
                form.Show();
                form.Activate();
                Application.DoEvents();

                if (focus)
                {
                    Timer timer = new Timer();
                    timer.Interval = 700;
                    timer.Tick += delegate
                    {
                        if (GetForegroundWindow() != form.Handle) SetForegroundWindow(form.Handle);
                    };
                    timer.Start();
                }

                Console.WriteLine("fake game hwnd=" + form.Handle.ToInt64());
                Application.Run(form);
            }
        }
    }
}
