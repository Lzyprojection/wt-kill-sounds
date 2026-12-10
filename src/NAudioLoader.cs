using System;
using System.IO;
using System.Reflection;

namespace WtKillSounds
{
    /// <summary>
    /// Extracts the embedded NAudio.dll and resolves it on demand.
    ///
    /// This class deliberately contains no NAudio types: callers must invoke
    /// Ensure() from a method that does not reference NAudio either, otherwise
    /// the JIT would try to resolve NAudio before the resolver is registered.
    /// </summary>
    internal static class NAudioLoader
    {
        private static readonly object Gate = new object();
        private static bool _ready;
        private static bool _resolving;

        public static void Ensure()
        {
            if (_ready) return;
            lock (Gate)
            {
                if (_ready) return;
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                Extract();
                _ready = true;
            }
        }

        private static string TargetPath
        {
            get { return Path.Combine(AppSettings.DataDirectory, "NAudio.dll"); }
        }

        private static void Extract()
        {
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                using (Stream stream = assembly.GetManifestResourceStream("NAudio.dll"))
                {
                    if (stream == null)
                    {
                        Log.Write("NAudio resource missing from build");
                        return;
                    }
                    string target = TargetPath;
                    bool needsWrite = true;
                    try
                    {
                        FileInfo existing = new FileInfo(target);
                        needsWrite = !existing.Exists || existing.Length != stream.Length;
                    }
                    catch { }
                    if (!needsWrite) return;

                    using (FileStream file = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.Read))
                    {
                        stream.CopyTo(file);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("NAudio extract failed: " + ex.Message);
            }
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            if (_resolving) return null;
            if (args == null || args.Name == null) return null;
            if (!args.Name.StartsWith("NAudio", StringComparison.OrdinalIgnoreCase)) return null;

            _resolving = true;
            try
            {
                string target = TargetPath;
                if (File.Exists(target)) return Assembly.LoadFrom(target);
            }
            catch { }
            finally
            {
                _resolving = false;
            }
            return null;
        }
    }
}
