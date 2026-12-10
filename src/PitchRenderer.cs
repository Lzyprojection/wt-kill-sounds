using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NAudio.Wave;

namespace WtKillSounds
{
    /// <summary>
    /// Renders duration-preserving pitch-shifted copies of imported audio, so
    /// the kill-streak pitch never speeds a custom sound up.
    ///
    /// The WAV copies are cached under
    /// %LOCALAPPDATA%\WtKillSounds\pitchcache\&lt;source key&gt;\p1..p6.wav and
    /// regenerated when the source file changes.
    /// </summary>
    internal static class PitchRenderer
    {
        public const int Levels = 6;
        private static readonly object Gate = new object();

        public static string CacheRoot
        {
            get { return Path.Combine(AppSettings.DataDirectory, "pitchcache"); }
        }

        /// <summary>Stable key for a source file: path + size + write time.</summary>
        public static string KeyFor(string source)
        {
            FileInfo info = new FileInfo(source);
            string raw = source.ToLowerInvariant() + "|" +
                         info.Length.ToString(CultureInfo.InvariantCulture) + "|" +
                         info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
            using (SHA1 sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                StringBuilder text = new StringBuilder(16);
                for (int i = 0; i < 8; i++) text.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        public static string CachedPath(string source, int level)
        {
            if (level < 1 || level > Levels) return null;
            try
            {
                if (!File.Exists(source)) return null;
                string path = Path.Combine(CacheRoot, KeyFor(source),
                    "p" + level.ToString(CultureInfo.InvariantCulture) + ".wav");
                return File.Exists(path) ? path : null;
            }
            catch { return null; }
        }

        public static bool IsRendered(string source)
        {
            for (int level = 1; level <= Levels; level++)
            {
                if (CachedPath(source, level) == null) return false;
            }
            return true;
        }

        public static long CacheSizeBytes()
        {
            try
            {
                if (!Directory.Exists(CacheRoot)) return 0;
                long total = 0;
                foreach (string file in Directory.GetFiles(CacheRoot, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(file).Length; }
                    catch { }
                }
                return total;
            }
            catch { return 0; }
        }

        /// <summary>Deletes every cached pitch WAV and returns the freed size.</summary>
        public static long ClearCache()
        {
            lock (Gate)
            {
                long size = CacheSizeBytes();
                try
                {
                    if (Directory.Exists(CacheRoot)) Directory.Delete(CacheRoot, true);
                }
                catch
                {
                    // A cached WAV may still be open in a MediaPlayer; delete what
                    // we can and leave the rest for the next attempt.
                    try
                    {
                        foreach (string directory in Directory.GetDirectories(CacheRoot))
                        {
                            foreach (string file in Directory.GetFiles(directory))
                            {
                                try { File.Delete(file); }
                                catch { }
                            }
                            try { Directory.Delete(directory, true); }
                            catch { }
                        }
                    }
                    catch { }
                }
                Log.Write("pitch cache cleared: " + size + " bytes");
                return size;
            }
        }

        public static void Render(string source)
        {
            if (string.IsNullOrEmpty(source) || !File.Exists(source)) return;
            lock (Gate)
            {
                if (IsRendered(source)) return;
                NAudioLoader.Ensure();
                RenderCore(source);
            }
        }

        /// <summary>
        /// Kept separate from Render so NAudio is resolved only after
        /// NAudioLoader.Ensure() has registered the assembly resolver.
        /// </summary>
        private static void RenderCore(string source)
        {
            string directory = Path.Combine(CacheRoot, KeyFor(source));
            Directory.CreateDirectory(directory);

            using (NAudio.Wave.MediaFoundationReader reader = new NAudio.Wave.MediaFoundationReader(source))
            {
                for (int level = 1; level <= Levels; level++)
                {
                    reader.Position = 0;
                    NAudio.Wave.SampleProviders.SmbPitchShiftingSampleProvider shifter =
                        new NAudio.Wave.SampleProviders.SmbPitchShiftingSampleProvider(reader.ToSampleProvider());
                    shifter.PitchFactor = (float)Math.Pow(2.0, level * 2.0 / 12.0);
                    string path = Path.Combine(directory,
                        "p" + level.ToString(CultureInfo.InvariantCulture) + ".wav");
                    NAudio.Wave.WaveFileWriter.CreateWaveFile16(path, shifter);
                }
            }
            Log.Write("pitch rendered: " + source);
        }
    }
}
