using System;
using System.IO;
using System.Reflection;

namespace WtKillSounds
{
    /// <summary>
    /// Stand-in executable used by dev/update-apply-test.ps1: when started it
    /// drops a marker file next to itself, so the test can see that the
    /// replacement binary was relaunched.
    /// </summary>
    internal static class DummyApp
    {
        [STAThread]
        private static void Main()
        {
            try
            {
                string path = Assembly.GetExecutingAssembly().Location;
                string directory = Path.GetDirectoryName(path);
                File.WriteAllText(Path.Combine(directory, "started.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            }
            catch { }
        }
    }
}
