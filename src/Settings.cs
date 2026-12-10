using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace WtKillSounds
{
    internal sealed class AwardSetting
    {
        public bool Enabled = true;
        public string SoundPath = string.Empty;

        public AwardSetting Copy()
        {
            AwardSetting copy = new AwardSetting();
            copy.Enabled = Enabled;
            copy.SoundPath = SoundPath;
            return copy;
        }
    }

    internal sealed class KillCategorySetting
    {
        public bool Enabled = true;
        public string SoundPath = string.Empty;

        public KillCategorySetting Copy()
        {
            KillCategorySetting copy = new KillCategorySetting();
            copy.Enabled = Enabled;
            copy.SoundPath = SoundPath;
            return copy;
        }
    }

    internal sealed class AppSettings
    {
        public string PlayerName = string.Empty;
        public string PlayMode = "sequence"; // sequence | random
        public List<string> SoundPaths = new List<string>();
        public Dictionary<string, int> SoundVolumes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public List<int> BundledVolumes = new List<int>();
        public int Volume = 100;
        public bool OnlyOwnKills = true;
        public bool Enabled = true;
        public bool PlayDeathSound = true;
        public bool PitchStreak = true;
        public bool AwardSoundsEnabled = true;
        public bool OnlyOwnAwards = true;
        public Dictionary<string, AwardSetting> Awards = new Dictionary<string, AwardSetting>(StringComparer.Ordinal);
        public KillCategorySetting MissileKill = new KillCategorySetting();
        public KillCategorySetting AiGroundKill = new KillCategorySetting();
        public bool AutoCheckUpdates = true;
        public string UpdateFeedUrl = string.Empty;
        public string BaseUrl = "http://127.0.0.1:8111";
        public int PollMs = 600;
        public bool OverlayEnabled = true;
        public int OverlayOpacity = 100;
        public int OverlayScale = 100;
        public int OverlayCardDx = 0;
        public int OverlayCardDy = 0;
        public int OverlayIconDx = 0;
        public int OverlayIconDy = 0;
        public int OverlayCalloutDx = 0;
        public int OverlayCalloutDy = 0;
        public bool StreamEnabled = false;
        public int StreamX = 0;
        public int StreamY = 0;
        public int StreamWidth = 0;
        public int StreamHeight = 0;
        public int StreamBackground = 0;
        public int StreamMode = 0;

        public AppSettings Copy()
        {
            AppSettings copy = new AppSettings();
            copy.PlayerName = PlayerName;
            copy.SoundPaths = new List<string>(SoundPaths);
            copy.SoundVolumes = SoundVolumes != null
                ? new Dictionary<string, int>(SoundVolumes, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            copy.BundledVolumes = BundledVolumes != null ? new List<int>(BundledVolumes) : new List<int>();
            copy.PlayMode = PlayMode;
            copy.OnlyOwnKills = OnlyOwnKills;
            copy.Enabled = Enabled;
            copy.PlayDeathSound = PlayDeathSound;
            copy.PitchStreak = PitchStreak;
            copy.AwardSoundsEnabled = AwardSoundsEnabled;
            copy.OnlyOwnAwards = OnlyOwnAwards;
            copy.MissileKill = MissileKill != null ? MissileKill.Copy() : new KillCategorySetting();
            copy.AiGroundKill = AiGroundKill != null ? AiGroundKill.Copy() : new KillCategorySetting();
            copy.AutoCheckUpdates = AutoCheckUpdates;
            copy.UpdateFeedUrl = UpdateFeedUrl;
            copy.Awards = new Dictionary<string, AwardSetting>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, AwardSetting> pair in Awards)
            {
                copy.Awards[pair.Key] = pair.Value != null ? pair.Value.Copy() : new AwardSetting();
            }
            copy.BaseUrl = BaseUrl;
            copy.PollMs = PollMs;
            copy.OverlayEnabled = OverlayEnabled;
            copy.OverlayOpacity = OverlayOpacity;
            copy.OverlayScale = OverlayScale;
            copy.OverlayCardDx = OverlayCardDx;
            copy.OverlayCardDy = OverlayCardDy;
            copy.OverlayIconDx = OverlayIconDx;
            copy.OverlayIconDy = OverlayIconDy;
            copy.OverlayCalloutDx = OverlayCalloutDx;
            copy.OverlayCalloutDy = OverlayCalloutDy;
            copy.StreamEnabled = StreamEnabled;
            copy.StreamX = StreamX;
            copy.StreamY = StreamY;
            copy.StreamWidth = StreamWidth;
            copy.StreamHeight = StreamHeight;
            copy.StreamBackground = StreamBackground;
            copy.StreamMode = StreamMode;
            return copy;
        }

        public static string DataDirectory
        {
            get
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string dir = Path.Combine(root, "WtKillSounds");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string SettingsFile
        {
            get { return Path.Combine(DataDirectory, "settings.json"); }
        }

        public static string LogFile
        {
            get { return Path.Combine(DataDirectory, "log.txt"); }
        }

        public static AppSettings Load()
        {
            return Load(SettingsFile);
        }

        public static AppSettings Load(string file)
        {
            AppSettings settings = new AppSettings();
            try
            {
                if (!File.Exists(file)) return settings;
                string json = File.ReadAllText(file, Encoding.UTF8);
                Dictionary<string, object> map =
                    new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                if (map == null) return settings;

                settings.PlayerName = ReadString(map, "playerName", settings.PlayerName);
                settings.PlayMode = ReadString(map, "playMode", settings.PlayMode);
                settings.SoundPaths = ReadStringList(map, "soundPaths");
                if (settings.SoundPaths.Count == 0)
                {
                    // Migrate the old single-file setting.
                    string legacy = ReadString(map, "soundPath", string.Empty).Trim();
                    if (legacy.Length > 0) settings.SoundPaths.Add(legacy);
                }
                settings.SoundVolumes = ReadVolumes(map);
                settings.BundledVolumes = ReadIntList(map, "bundledVolumes");
                settings.Volume = ReadInt(map, "volume", settings.Volume);
                settings.OnlyOwnKills = ReadBool(map, "onlyOwnKills", settings.OnlyOwnKills);
                settings.Enabled = ReadBool(map, "enabled", settings.Enabled);
                settings.PlayDeathSound = ReadBool(map, "playDeathSound", settings.PlayDeathSound);
                settings.PitchStreak = ReadBool(map, "pitchStreak", settings.PitchStreak);
                settings.AwardSoundsEnabled = ReadBool(map, "awardSoundsEnabled", settings.AwardSoundsEnabled);
                settings.OnlyOwnAwards = ReadBool(map, "onlyOwnAwards", settings.OnlyOwnAwards);
                settings.Awards = ReadAwards(map);
                settings.MissileKill = ReadKillCategory(map, "missileKill");
                settings.AiGroundKill = ReadKillCategory(map, "aiGroundKill");
                settings.AutoCheckUpdates = ReadBool(map, "autoCheckUpdates", settings.AutoCheckUpdates);
                settings.UpdateFeedUrl = ReadString(map, "updateFeedUrl", settings.UpdateFeedUrl);
                settings.BaseUrl = ReadString(map, "baseUrl", settings.BaseUrl);
                settings.PollMs = ReadInt(map, "pollMs", settings.PollMs);
                settings.OverlayEnabled = ReadBool(map, "overlayEnabled", settings.OverlayEnabled);
                settings.OverlayOpacity = ReadInt(map, "overlayOpacity", settings.OverlayOpacity);
                settings.OverlayScale = ReadInt(map, "overlayScale", settings.OverlayScale);
                settings.OverlayCardDx = ReadInt(map, "overlayCardDx", settings.OverlayCardDx);
                settings.OverlayCardDy = ReadInt(map, "overlayCardDy", settings.OverlayCardDy);
                settings.OverlayIconDx = ReadInt(map, "overlayIconDx", settings.OverlayIconDx);
                settings.OverlayIconDy = ReadInt(map, "overlayIconDy", settings.OverlayIconDy);
                settings.OverlayCalloutDx = ReadInt(map, "overlayCalloutDx", settings.OverlayCalloutDx);
                settings.OverlayCalloutDy = ReadInt(map, "overlayCalloutDy", settings.OverlayCalloutDy);
                settings.StreamEnabled = ReadBool(map, "streamEnabled", settings.StreamEnabled);
                settings.StreamX = ReadInt(map, "streamX", settings.StreamX);
                settings.StreamY = ReadInt(map, "streamY", settings.StreamY);
                settings.StreamWidth = ReadInt(map, "streamWidth", settings.StreamWidth);
                settings.StreamHeight = ReadInt(map, "streamHeight", settings.StreamHeight);
                settings.StreamBackground = ReadInt(map, "streamBackground", settings.StreamBackground);
                settings.StreamMode = ReadInt(map, "streamMode", settings.StreamMode);
            }
            catch (Exception ex)
            {
                Log.Write("settings load failed: " + ex.Message);
            }
            settings.Normalize();
            return settings;
        }

        public void Normalize()
        {
            if (PlayerName == null) PlayerName = string.Empty;
            PlayerName = PlayerName.Trim();
            if (SoundPaths == null) SoundPaths = new List<string>();
            List<string> cleaned = new List<string>();
            for (int i = 0; i < SoundPaths.Count && cleaned.Count < MaxSounds; i++)
            {
                string path = (SoundPaths[i] ?? string.Empty).Trim();
                if (path.Length == 0) continue;
                bool duplicate = false;
                for (int j = 0; j < cleaned.Count; j++)
                {
                    if (string.Equals(cleaned[j], path, StringComparison.OrdinalIgnoreCase))
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate) cleaned.Add(path);
            }
            SoundPaths = cleaned;
            if (SoundVolumes == null) SoundVolumes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> normalizedVolumes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < SoundPaths.Count; i++)
            {
                string path = SoundPaths[i];
                int volume;
                if (!SoundVolumes.TryGetValue(path, out volume)) volume = 100;
                if (volume < 0) volume = 0;
                if (volume > 100) volume = 100;
                normalizedVolumes[path] = volume;
            }
            SoundVolumes = normalizedVolumes;
            if (BundledVolumes == null) BundledVolumes = new List<int>();
            for (int i = 0; i < BundledVolumes.Count; i++)
            {
                int volume = BundledVolumes[i];
                if (volume < 0) volume = 0;
                if (volume > 100) volume = 100;
                BundledVolumes[i] = volume;
            }
            if (Awards == null) Awards = new Dictionary<string, AwardSetting>(StringComparer.Ordinal);
            Dictionary<string, AwardSetting> normalizedAwards = new Dictionary<string, AwardSetting>(StringComparer.Ordinal);
            for (int i = 0; i < AwardCatalog.All.Length; i++)
            {
                string id = AwardCatalog.All[i].Id;
                AwardSetting award;
                if (!Awards.TryGetValue(id, out award) || award == null) award = new AwardSetting();
                award.SoundPath = (award.SoundPath ?? string.Empty).Trim();
                normalizedAwards[id] = award;
            }
            Awards = normalizedAwards;
            if (MissileKill == null) MissileKill = new KillCategorySetting();
            if (AiGroundKill == null) AiGroundKill = new KillCategorySetting();
            MissileKill.SoundPath = (MissileKill.SoundPath ?? string.Empty).Trim();
            AiGroundKill.SoundPath = (AiGroundKill.SoundPath ?? string.Empty).Trim();
            if (!string.Equals(PlayMode, "random", StringComparison.OrdinalIgnoreCase)) PlayMode = "sequence";
            if (Volume < 0) Volume = 0;
            if (Volume > 100) Volume = 100;
            if (PollMs < 200) PollMs = 200;
            if (PollMs > 5000) PollMs = 5000;
            if (OverlayOpacity < 20) OverlayOpacity = 20;
            if (OverlayOpacity > 100) OverlayOpacity = 100;
            if (OverlayScale < 70) OverlayScale = 70;
            if (OverlayScale > 150) OverlayScale = 150;
            OverlayCardDx = ClampOffset(OverlayCardDx);
            OverlayCardDy = ClampOffset(OverlayCardDy);
            OverlayIconDx = ClampOffset(OverlayIconDx);
            OverlayIconDy = ClampOffset(OverlayIconDy);
            OverlayCalloutDx = ClampOffset(OverlayCalloutDx);
            OverlayCalloutDy = ClampOffset(OverlayCalloutDy);
            if (StreamWidth == 0 || StreamHeight == 0)
            {
                StreamWidth = 0;
                StreamHeight = 0;
            }
            else
            {
                if (StreamWidth < 320) StreamWidth = 320;
                if (StreamWidth > 1920) StreamWidth = 1920;
                if (StreamHeight < 180) StreamHeight = 180;
                if (StreamHeight > 1080) StreamHeight = 1080;
            }
            if (StreamX < -20000) StreamX = -20000;
            if (StreamX > 20000) StreamX = 20000;
            if (StreamY < -20000) StreamY = -20000;
            if (StreamBackground < 0) StreamBackground = 0;
            if (StreamBackground > 2) StreamBackground = 2;
            if (StreamMode < 0) StreamMode = 0;
            if (StreamMode > 1) StreamMode = 1;
            if (StreamY > 20000) StreamY = 20000;
            if (BaseUrl == null || BaseUrl.Trim().Length == 0) BaseUrl = "http://127.0.0.1:8111";
            BaseUrl = BaseUrl.Trim();
            if (UpdateFeedUrl == null) UpdateFeedUrl = string.Empty;
            UpdateFeedUrl = UpdateFeedUrl.Trim();
        }

        public const int MaxSounds = 30;

        private static int ClampOffset(int value)
        {
            if (value < -3000) return -3000;
            if (value > 3000) return 3000;
            return value;
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(SettingsFile, ToJson(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Log.Write("settings save failed: " + ex.Message);
            }
        }

        public string ToJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"playerName\": ").Append(JsonString(PlayerName)).Append(",\n");
            sb.Append("  \"playMode\": ").Append(JsonString(PlayMode)).Append(",\n");
            sb.Append("  \"soundPaths\": [");
            for (int i = 0; i < SoundPaths.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(JsonString(SoundPaths[i]));
            }
            sb.Append("],\n");
            sb.Append("  \"soundVolumes\": {");
            for (int i = 0; i < SoundPaths.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                int volume;
                if (SoundVolumes == null || !SoundVolumes.TryGetValue(SoundPaths[i], out volume)) volume = 100;
                sb.Append(JsonString(SoundPaths[i])).Append(": ").Append(volume.ToString(CultureInfo.InvariantCulture));
            }
            sb.Append("},\n");
            sb.Append("  \"bundledVolumes\": [");
            for (int i = 0; i < BundledVolumes.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(BundledVolumes[i].ToString(CultureInfo.InvariantCulture));
            }
            sb.Append("],\n");
            sb.Append("  \"volume\": ").Append(Volume.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"onlyOwnKills\": ").Append(OnlyOwnKills ? "true" : "false").Append(",\n");
            sb.Append("  \"enabled\": ").Append(Enabled ? "true" : "false").Append(",\n");
            sb.Append("  \"playDeathSound\": ").Append(PlayDeathSound ? "true" : "false").Append(",\n");
            sb.Append("  \"pitchStreak\": ").Append(PitchStreak ? "true" : "false").Append(",\n");
            sb.Append("  \"awardSoundsEnabled\": ").Append(AwardSoundsEnabled ? "true" : "false").Append(",\n");
            sb.Append("  \"onlyOwnAwards\": ").Append(OnlyOwnAwards ? "true" : "false").Append(",\n");
            sb.Append("  \"awardSounds\": {\n");
            for (int i = 0; i < AwardCatalog.All.Length; i++)
            {
                string id = AwardCatalog.All[i].Id;
                AwardSetting award;
                if (!Awards.TryGetValue(id, out award) || award == null) award = new AwardSetting();
                sb.Append("    ").Append(JsonString(id)).Append(": { \"enabled\": ");
                sb.Append(award.Enabled ? "true" : "false");
                sb.Append(", \"soundPath\": ").Append(JsonString(award.SoundPath ?? string.Empty)).Append(" }");
                if (i < AwardCatalog.All.Length - 1) sb.Append(",");
                sb.Append("\n");
            }
            sb.Append("  },\n");
            sb.Append("  \"missileKill\": { \"enabled\": ").Append(MissileKill.Enabled ? "true" : "false");
            sb.Append(", \"soundPath\": ").Append(JsonString(MissileKill.SoundPath ?? string.Empty)).Append(" },\n");
            sb.Append("  \"aiGroundKill\": { \"enabled\": ").Append(AiGroundKill.Enabled ? "true" : "false");
            sb.Append(", \"soundPath\": ").Append(JsonString(AiGroundKill.SoundPath ?? string.Empty)).Append(" },\n");
            sb.Append("  \"autoCheckUpdates\": ").Append(AutoCheckUpdates ? "true" : "false").Append(",\n");
            sb.Append("  \"updateFeedUrl\": ").Append(JsonString(UpdateFeedUrl ?? string.Empty)).Append(",\n");
            sb.Append("  \"baseUrl\": ").Append(JsonString(BaseUrl)).Append(",\n");
            sb.Append("  \"pollMs\": ").Append(PollMs.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"overlayEnabled\": ").Append(OverlayEnabled ? "true" : "false").Append(",\n");
            sb.Append("  \"overlayOpacity\": ").Append(OverlayOpacity.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"overlayScale\": ").Append(OverlayScale.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"overlayCardDx\": ").Append(OverlayCardDx.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"overlayCardDy\": ").Append(OverlayCardDy.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"overlayIconDx\": ").Append(OverlayIconDx.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"overlayIconDy\": ").Append(OverlayIconDy.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"overlayCalloutDx\": ").Append(OverlayCalloutDx.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"overlayCalloutDy\": ").Append(OverlayCalloutDy.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"streamEnabled\": ").Append(StreamEnabled ? "true" : "false").Append(",\n");
            sb.Append("  \"streamX\": ").Append(StreamX.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"streamY\": ").Append(StreamY.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"streamWidth\": ").Append(StreamWidth.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"streamHeight\": ").Append(StreamHeight.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"streamBackground\": ").Append(StreamBackground.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"streamMode\": ").Append(StreamMode.ToString(CultureInfo.InvariantCulture)).Append("\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        private static string JsonString(string value)
        {
            if (value == null) return "\"\"";
            StringBuilder sb = new StringBuilder("\"");
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append("\"");
            return sb.ToString();
        }

        private static KillCategorySetting ReadKillCategory(Dictionary<string, object> map, string key)
        {
            KillCategorySetting setting = new KillCategorySetting();
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return setting;
            Dictionary<string, object> entry = value as Dictionary<string, object>;
            if (entry == null) return setting;
            setting.Enabled = ReadBool(entry, "enabled", true);
            setting.SoundPath = ReadString(entry, "soundPath", string.Empty);
            return setting;
        }

        private static Dictionary<string, AwardSetting> ReadAwards(Dictionary<string, object> map)
        {
            Dictionary<string, AwardSetting> awards = new Dictionary<string, AwardSetting>(StringComparer.Ordinal);
            object value;
            if (!map.TryGetValue("awardSounds", out value) || value == null) return awards;
            Dictionary<string, object> entries = value as Dictionary<string, object>;
            if (entries == null) return awards;
            foreach (KeyValuePair<string, object> pair in entries)
            {
                Dictionary<string, object> entry = pair.Value as Dictionary<string, object>;
                if (entry == null) continue;
                AwardSetting setting = new AwardSetting();
                setting.Enabled = ReadBool(entry, "enabled", true);
                setting.SoundPath = ReadString(entry, "soundPath", string.Empty);
                awards[pair.Key] = setting;
            }
            return awards;
        }

        private static List<int> ReadIntList(Dictionary<string, object> map, string key)
        {
            List<int> list = new List<int>();
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return list;
            object[] array = value as object[];
            if (array == null) return list;
            for (int i = 0; i < array.Length; i++)
            {
                try { list.Add(Convert.ToInt32(array[i], CultureInfo.InvariantCulture)); }
                catch { list.Add(100); }
            }
            return list;
        }

        private static Dictionary<string, int> ReadVolumes(Dictionary<string, object> map)
        {
            Dictionary<string, int> volumes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            object value;
            if (!map.TryGetValue("soundVolumes", out value) || value == null) return volumes;
            Dictionary<string, object> entries = value as Dictionary<string, object>;
            if (entries == null) return volumes;
            foreach (KeyValuePair<string, object> pair in entries)
            {
                try { volumes[pair.Key] = Convert.ToInt32(pair.Value, CultureInfo.InvariantCulture); }
                catch { }
            }
            return volumes;
        }

        private static List<string> ReadStringList(Dictionary<string, object> map, string key)
        {
            List<string> list = new List<string>();
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return list;
            object[] array = value as object[];
            if (array == null) return list;
            for (int i = 0; i < array.Length; i++)
            {
                string text = Convert.ToString(array[i], CultureInfo.InvariantCulture);
                if (!string.IsNullOrEmpty(text)) list.Add(text);
            }
            return list;
        }

        private static string ReadString(Dictionary<string, object> map, string key, string fallback)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return fallback;
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static int ReadInt(Dictionary<string, object> map, string key, int fallback)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static bool ReadBool(Dictionary<string, object> map, string key, bool fallback)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return fallback;
            if (value is bool) return (bool)value;
            try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }
    }

    internal static class Log
    {
        private static readonly object Gate = new object();

        public static void Write(string message)
        {
            lock (Gate)
            {
                try
                {
                    FileInfo info = new FileInfo(AppSettings.LogFile);
                    if (info.Exists && info.Length > 256 * 1024)
                    {
                        try { File.Delete(AppSettings.LogFile); }
                        catch { }
                    }
                    File.AppendAllText(AppSettings.LogFile,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine,
                        new UTF8Encoding(false));
                }
                catch { }
            }
        }
        public static void WriteHud(string message)
        {
            lock (Gate)
            {
                try
                {
                    string path = Path.Combine(AppSettings.DataDirectory, "hud.txt");
                    FileInfo info = new FileInfo(path);
                    if (info.Exists && info.Length > 512 * 1024)
                    {
                        try { File.Delete(path); }
                        catch { }
                    }
                    File.AppendAllText(path,
                        DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine,
                        new UTF8Encoding(false));
                }
                catch { }
            }
        }
    }
}
