using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Media;

namespace WtKillSounds
{
    internal sealed class KillSound : IDisposable
    {
        // A voice pool so rapid kills, awards and special-kill announcements
        // layer on top of each other instead of cutting the previous sound
        // short. Twenty voices cover dense battle feeds without the oldest
        // sound being recycled too early.
        private const int VoiceCount = 20;

        private static readonly Random Rng = new Random();

        private MediaPlayer[] _voices;
        private string[] _voiceFiles;
        private string[] _paths = new string[0];
        private IDictionary<string, int> _fileVolumes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private string _mode = "sequence";
        private int _nextVoice;
        private int _nextIndex;
        private int _lastRandom = -1;
        private int _volumePercent = 100;

        public string Error = null;
        public string LastFile = string.Empty;
        public double LastRatio = 1.0;

        private static string[] _bundledPaths = null;
        private static string _bundledAwardPath = null;
        private static string _bundledMissilePath = null;
        private static string _bundledAiGroundPath = null;

        // Order matters: index 0 keeps the historical pitch resource names.
        private static readonly string[] BundledResources = { "kill.m4a", "kill2.m4a" };
        private static readonly string[] BundledFiles = { "饿啊2.m4a", "饿啊.m4a" };

        /// <summary>All bundled kill sounds, extracted on first use.</summary>
        public static string[] BundledPaths
        {
            get
            {
                if (_bundledPaths != null) return _bundledPaths;
                string[] paths = new string[BundledResources.Length];
                for (int i = 0; i < paths.Length; i++)
                {
                    paths[i] = Extract(BundledResources[i], BundledFiles[i]);
                }
                _bundledPaths = paths;
                return _bundledPaths;
            }
        }

        public static int BundledCount
        {
            get { return BundledPaths.Length; }
        }

        public static int BundledIndex(string file)
        {
            if (string.IsNullOrEmpty(file)) return -1;
            string[] bundled = BundledPaths;
            for (int i = 0; i < bundled.Length; i++)
            {
                if (string.Equals(bundled[i], file, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        /// <summary>The bundled award chime, extracted on first use.</summary>
        public static string BundledAwardPath
        {
            get
            {
                if (_bundledAwardPath != null) return _bundledAwardPath;
                _bundledAwardPath = Extract("award.wav", "award.wav");
                return _bundledAwardPath;
            }
        }

        private static readonly Dictionary<string, string> _awardDefaults =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Per-award bundled default, extracted on first use. Returns an empty
        /// string when that award has no embedded default, in which case the
        /// generic chime is used.
        /// </summary>
        public static string BundledAwardDefaultPath(string id)
        {
            if (string.IsNullOrEmpty(id)) return string.Empty;
            string cached;
            if (_awardDefaults.TryGetValue(id, out cached)) return cached;

            string resource = "awarddef_" + id;
            bool exists = false;
            try
            {
                string[] names = Assembly.GetExecutingAssembly().GetManifestResourceNames();
                for (int i = 0; i < names.Length; i++)
                {
                    if (string.Equals(names[i], resource, StringComparison.Ordinal))
                    {
                        exists = true;
                        break;
                    }
                }
            }
            catch { }

            string path = exists
                ? Extract(resource, Path.Combine("awards", id + ".m4a"))
                : string.Empty;
            _awardDefaults[id] = path;
            return path;
        }

        /// <summary>Bundled default for "shot down a missile".</summary>
        public static string BundledMissilePath
        {
            get
            {
                if (_bundledMissilePath != null) return _bundledMissilePath;
                _bundledMissilePath = Extract("missile.m4a", "区.m4a");
                return _bundledMissilePath;
            }
        }

        /// <summary>Bundled default for "destroyed a ground AI unit".</summary>
        public static string BundledAiGroundPath
        {
            get
            {
                if (_bundledAiGroundPath != null) return _bundledAiGroundPath;
                _bundledAiGroundPath = Extract("aiground.m4a", "老贝炸.m4a");
                return _bundledAiGroundPath;
            }
        }

        /// <summary>
        /// Writes an embedded sound to the data directory (once per version of
        /// the file) and returns its path, or an empty string on failure.
        /// </summary>
        private static string Extract(string resourceName, string relativeTarget)
        {
            try
            {
                string target = Path.Combine(AppSettings.DataDirectory, relativeTarget);
                string directory = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

                Assembly assembly = Assembly.GetExecutingAssembly();
                using (Stream stream = assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        Log.Write("bundled sound missing from resources: " + resourceName);
                        return string.Empty;
                    }
                    bool needsWrite = true;
                    try
                    {
                        FileInfo existing = new FileInfo(target);
                        needsWrite = !existing.Exists || existing.Length != stream.Length;
                    }
                    catch { }
                    if (needsWrite)
                    {
                        try
                        {
                            using (FileStream file = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.Read))
                            {
                                stream.CopyTo(file);
                            }
                        }
                        catch (IOException)
                        {
                            // Another instance keeps the extracted file open; reuse it.
                            if (!File.Exists(target)) throw;
                        }
                    }
                }
                return target;
            }
            catch (Exception ex)
            {
                Log.Write("bundled sound extract failed (" + resourceName + "): " + ex.Message);
                return string.Empty;
            }
        }

        private static readonly Dictionary<string, string> _pitchCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Pre-rendered pitch-shifted copies of a bundled sound (levels 1-6,
        /// +2 to +12 semitones) with the original duration preserved, so the
        /// streak never speeds the audio up.
        /// </summary>
        public static string PitchPath(int bundledIndex, int level)
        {
            if (bundledIndex < 0 || bundledIndex >= BundledCount) bundledIndex = 0;
            if (level <= 0) return BundledPaths[bundledIndex];
            if (level > 6) level = 6;

            string key = bundledIndex.ToString(CultureInfo.InvariantCulture) + ":" +
                         level.ToString(CultureInfo.InvariantCulture);
            string cached;
            if (_pitchCache.TryGetValue(key, out cached)) return cached;

            string resource = bundledIndex == 0
                ? "pitch" + level.ToString(CultureInfo.InvariantCulture)
                : "pitch2_" + level.ToString(CultureInfo.InvariantCulture);
            string relative = bundledIndex == 0
                ? Path.Combine("pitch", "p" + level.ToString(CultureInfo.InvariantCulture) + "_b2.m4a")
                : Path.Combine("pitch2", "p" + level.ToString(CultureInfo.InvariantCulture) + "_b2.m4a");

            string target = Extract(resource, relative);
            string resolved = target.Length > 0 ? target : BundledPaths[bundledIndex];
            _pitchCache[key] = resolved;
            return resolved;
        }


        private static double Gain(int percent)
        {
            int value = Math.Max(0, Math.Min(100, percent));
            return value / 100.0;
        }

        public void Ensure(IList<string> paths, string mode, int volume)
        {
            List<string> resolved = new List<string>();
            if (paths != null)
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    string path = (paths[i] ?? string.Empty).Trim();
                    if (path.Length == 0) continue;
                    if (!File.Exists(path)) continue;
                    resolved.Add(path);
                }
            }
            if (resolved.Count == 0)
            {
                string[] bundled = BundledPaths;
                for (int i = 0; i < bundled.Length; i++)
                {
                    if (!string.IsNullOrEmpty(bundled[i]) && File.Exists(bundled[i])) resolved.Add(bundled[i]);
                }
            }

            _paths = resolved.ToArray();
            _mode = string.Equals(mode, "random", StringComparison.OrdinalIgnoreCase) ? "random" : "sequence";
            if (_paths.Length > 0 && _nextIndex >= _paths.Length) _nextIndex = 0;

            if (_voices == null) CreateVoices();
            SetVolume(volume);
            Error = _paths.Length == 0 ? "没有可用的音效文件" : null;
        }

        private void CreateVoices()
        {
            _voices = new MediaPlayer[VoiceCount];
            _voiceFiles = new string[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                _voices[i] = new MediaPlayer();
                _voiceFiles[i] = null;
            }
        }

        public void SetVolume(int volume)
        {
            _volumePercent = Math.Max(0, Math.Min(100, volume));
            if (_voices == null) return;
            for (int i = 0; i < _voices.Length; i++) ApplyVoiceVolume(i);
        }

        /// <summary>
        /// Per-file volumes (0-100) multiplied with the global volume; files
        /// without an entry play at 100.
        /// </summary>
        public void SetFileVolumes(IDictionary<string, int> volumes)
        {
            _fileVolumes = volumes ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (_voices == null) return;
            for (int i = 0; i < _voices.Length; i++) ApplyVoiceVolume(i);
        }

        private int FileVolume(string file)
        {
            int volume;
            if (!string.IsNullOrEmpty(file) && _fileVolumes != null &&
                _fileVolumes.TryGetValue(file, out volume))
            {
                return Math.Max(0, Math.Min(100, volume));
            }
            return 100;
        }

        private void ApplyVoiceVolume(int index)
        {
            if (_voices == null || index < 0 || index >= _voices.Length) return;
            string file = _voiceFiles != null ? _voiceFiles[index] : null;
            try { _voices[index].Volume = Gain(_volumePercent) * Gain(FileVolume(file)); }
            catch { }
        }

        private string PickFile()
        {
            if (_paths.Length == 0) return null;
            if (_paths.Length == 1) return _paths[0];

            if (_mode == "random")
            {
                int index = Rng.Next(_paths.Length);
                if (index == _lastRandom) index = (index + 1) % _paths.Length;
                _lastRandom = index;
                return _paths[index];
            }

            string file = _paths[_nextIndex];
            _nextIndex = (_nextIndex + 1) % _paths.Length;
            return file;
        }

        public bool Play()
        {
            return Play(0);
        }

        public bool Play(int pitchLevel)
        {
            string file = PickFile();
            if (file == null)
            {
                Error = "没有可用的音效文件";
                return false;
            }

            int level = Math.Max(0, Math.Min(6, pitchLevel));
            int bundledIndex = BundledIndex(file);
            double ratio = 1.0;
            string suffix = string.Empty;
            if (level > 0)
            {
                if (bundledIndex >= 0)
                {
                    // The bundled sounds ship with pitch-shifted copies that
                    // keep the original length, so the streak never shortens
                    // them.
                    file = PitchPath(bundledIndex, level);
                }
                else
                {
                    // Imported files get pre-rendered copies in the background;
                    // until they exist, speed up as a temporary fallback.
                    string cached = PitchRenderer.CachedPath(file, level);
                    if (cached != null) file = cached;
                    else ratio = Math.Pow(2.0, level * 2.0 / 12.0);
                }
                suffix = " +" + (level * 2) + "st";
            }
            return PlayResolved(file, ratio, suffix);
        }

        /// <summary>Plays one specific file, used for the award announcements.</summary>
        public bool PlayFile(string file)
        {
            if (string.IsNullOrEmpty(file))
            {
                Error = "没有可用的音效文件";
                return false;
            }
            return PlayResolved(file, 1.0, string.Empty);
        }

        private bool PlayResolved(string file, double ratio, string suffix)
        {
            if (_voices == null) CreateVoices();
            if (string.IsNullOrEmpty(file) || !File.Exists(file))
            {
                Error = "音效文件不存在";
                return false;
            }

            int slot = _nextVoice;
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            MediaPlayer voice = _voices[slot];
            try
            {
                if (!string.Equals(_voiceFiles[slot], file, StringComparison.OrdinalIgnoreCase))
                {
                    voice.Close();
                    voice.Open(new Uri(file, UriKind.Absolute));
                    voice.Volume = Gain(_volumePercent) * Gain(FileVolume(file));
                    _voiceFiles[slot] = file;
                }
                voice.Stop();
                voice.Position = TimeSpan.Zero;
                voice.SpeedRatio = ratio;
                voice.Volume = Gain(_volumePercent) * Gain(FileVolume(file));
                voice.Play();
                LastFile = file;
                LastRatio = ratio;
                Error = null;
                Log.Write("play " + Path.GetFileName(file) + suffix + (ratio > 1.0001 ? string.Format(CultureInfo.InvariantCulture, " (x{0:0.00})", ratio) : string.Empty));
                return true;
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                _voiceFiles[slot] = null;
                Log.Write("sound play failed: " + ex.Message);
                return false;
            }
        }

        public void Dispose()
        {
            if (_voices == null) return;
            for (int i = 0; i < _voices.Length; i++)
            {
                try { _voices[i].Close(); }
                catch { }
            }
            _voices = null;
            _voiceFiles = null;
        }
    }
}
