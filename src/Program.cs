using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace WtKillSounds
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); }
            catch { }

            if (args != null && args.Length >= 4 && string.Equals(args[0], "--apply-update", StringComparison.Ordinal))
            {
                Environment.Exit(RunApplyUpdate(args));
                return;
            }

            if (args != null && Array.IndexOf(args, "--check-update") >= 0)
            {
                Environment.Exit(RunCheckUpdate());
                return;
            }

            if (args != null && Array.IndexOf(args, "--test-sound") >= 0)
            {
                Environment.Exit(RunSoundCheck());
                return;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "WtKillSounds.SingleInstance.v1", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("战争雷霆击杀音效已经在运行了，请查看任务栏或系统托盘。", "战争雷霆击杀音效",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
                    {
                        Log.Write("UI exception: " + e.Exception);
                    };
                    AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                    {
                        Log.Write("fatal: " + e.ExceptionObject);
                    };
                }
                catch { }

                try
                {
                    Application.Run(new MainForm());
                }
                catch (Exception error)
                {
                    Log.Write("fatal: " + error);
                    MessageBox.Show("程序启动失败：" + error.Message, "战争雷霆击杀音效",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                GC.KeepAlive(mutex);
            }
        }

        private static int RunSoundCheck()
        {
            AppSettings settings = AppSettings.Load();
            KillSound sound = new KillSound();
            sound.Ensure(settings.SoundPaths, settings.PlayMode, settings.Volume);
            if (sound.Error != null)
            {
                Log.Write("test-sound error: " + sound.Error);
                return 2;
            }
            bool played = sound.Play();
            Thread.Sleep(2600);
            string file = sound.LastFile;
            sound.Dispose();
            Log.Write("test-sound played=" + played + " file=" + file);
            return played ? 0 : 1;
        }

        private static int RunCheckUpdate()
        {
            try
            {
                AppSettings settings = AppSettings.Load();
                string feed = UpdateChecker.FeedUrl(settings);
                if (feed.Length == 0)
                {
                    Log.Write("update check: no feed url configured");
                    return 3;
                }
                UpdateInfo info = UpdateChecker.Check(feed);
                if (info == null)
                {
                    Log.Write("update check: up to date " + UpdateChecker.CurrentVersion);
                    return 0;
                }
                Log.Write("update check: available " + info.Version + " " + info.Url);
                return 1;
            }
            catch (Exception ex)
            {
                Log.Write("update check failed: " + ex.Message);
                return 2;
            }
        }

        /// <summary>
        /// Runs from the temporary updater copy: waits for the old process to
        /// exit, swaps in the new executable and restarts it.
        /// </summary>
        private static int RunApplyUpdate(string[] args)
        {
            string source = args[1];
            string target = args[2];
            int pid;
            if (!int.TryParse(args[3], out pid)) pid = 0;

            Log.Write("update: applying " + source + " -> " + target + " (pid " + pid + ")");
            if (pid > 0)
            {
                try
                {
                    using (Process process = Process.GetProcessById(pid)) process.WaitForExit(60000);
                }
                catch { }
            }

            bool replaced = false;
            for (int attempt = 0; attempt < 120 && !replaced; attempt++)
            {
                try
                {
                    File.Copy(source, target, true);
                    replaced = new FileInfo(target).Length == new FileInfo(source).Length;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                if (!replaced) Thread.Sleep(500);
            }

            try
            {
                ProcessStartInfo start = new ProcessStartInfo(target);
                start.UseShellExecute = true;
                start.WorkingDirectory = Path.GetDirectoryName(target);
                Process.Start(start);
            }
            catch (Exception ex)
            {
                Log.Write("update: restart failed: " + ex.Message);
            }

            CleanupUpdateFiles();
            Log.Write("update: " + (replaced ? "done" : "copy failed"));
            return replaced ? 0 : 1;
        }

        private static void CleanupUpdateFiles()
        {
            try
            {
                string directory = UpdateChecker.UpdateDirectory;
                if (!Directory.Exists(directory)) return;
                string self = Process.GetCurrentProcess().MainModule.FileName;
                foreach (string file in Directory.GetFiles(directory))
                {
                    if (string.Equals(file, self, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(file); }
                    catch { }
                }
            }
            catch { }
        }
    }
}
