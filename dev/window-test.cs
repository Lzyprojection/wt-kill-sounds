using System;
using System.Drawing;
using System.Windows.Forms;

namespace WtKillSounds
{
    /// <summary>
    /// Reproduces the minimize/restore layout path of the main window and
    /// prints every control's bounds so a regression is visible in the console.
    /// Compiled by dev/run-window-test.ps1.
    /// </summary>
    internal static class WindowTest
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            using (MainForm form = new MainForm())
            {
                form.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(400);
                Report(form, "start");
                Save(form, Environment.GetEnvironmentVariable("WTK_MIN_BEFORE"));

                form.WindowState = FormWindowState.Minimized;
                Application.DoEvents();
                System.Threading.Thread.Sleep(700);
                Report(form, "min");

                form.WindowState = FormWindowState.Normal;
                Application.DoEvents();
                System.Threading.Thread.Sleep(500);
                Report(form, "restored");
                Save(form, Environment.GetEnvironmentVariable("WTK_MIN_AFTER"));

                form.Hide();
            }
        }

        private static void Report(MainForm form, string tag)
        {
            Console.WriteLine(tag + " client=" + form.ClientSize.Width + "x" + form.ClientSize.Height +
                              " state=" + form.WindowState);
            foreach (Control control in form.Controls)
            {
                Console.WriteLine(tag + " " + control.GetType().Name + " " + control.Bounds);
            }
        }

        private static void Save(Form form, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
            Console.WriteLine("saved " + path);
        }
    }
}
