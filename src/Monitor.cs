using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace WtKillSounds
{
    internal enum KillVictim
    {
        Player,
        Missile,
        AiGround
    }

    internal sealed class KillInfo
    {
        public string Text = string.Empty;
        public string Attacker = string.Empty;
        public string Victim = string.Empty;
        public string AttackerVehicle = string.Empty;
        public string VictimVehicle = string.Empty;
        public DateTime At = DateTime.MinValue;
        public bool IsDeath;
        public bool Aircraft;
        public KillVictim Kind = KillVictim.Player;
    }

    internal sealed class HudEntry
    {
        public int Id;
        public string Message = string.Empty;
        public string Sender = string.Empty;
        public string Source = string.Empty;
    }

    internal sealed class MonitorSnapshot
    {
        public bool Connected;
        public bool InBattle;
        public string Error;
        public int Kills;
        public int TotalKills;
        public KillInfo LastKill;
        public int Awards;
        public AwardInfo LastAward;
        public string BaseUrl = "http://127.0.0.1:8111";
    }

    internal sealed class KillMonitor : IDisposable
    {
        private static readonly Regex[] KillPatterns = new Regex[]
        {
            new Regex(@"\bdestroyed\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex(@"\bshot down\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex(@"\bkilled\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex(@"\bshattered\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex(@"\bwrecked\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex("击毁了", RegexOptions.CultureInvariant),
            new Regex("击落了", RegexOptions.CultureInvariant),
            new Regex("摧毁了", RegexOptions.CultureInvariant),
            new Regex("击杀了", RegexOptions.CultureInvariant),
            new Regex("уничтожил", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex("сбил", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex("убил", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex("abgeschossen", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex("zerstört", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
        };

        private static readonly Regex Parens = new Regex(@"[（(][^）)]*[）)]", RegexOptions.CultureInvariant);
        private static readonly Regex ClanPrefix = new Regex(@"^\[[^\]]*\]\s*", RegexOptions.CultureInvariant);
        private static readonly Regex Marks = new Regex(@"^[=*~|]+|[=*~|]+$", RegexOptions.CultureInvariant);
        private static readonly Regex AiMarker = new Regex(@"\[ai\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly object _gate = new object();
        private readonly Timer _timer;
        private AppSettings _settings;
        private int _busy;
        private volatile bool _disposed;
        private bool _baseline = true;
        private int _lastDamageId = -1;
        private int _lastEventId = -1;
        private string _army = string.Empty;

        private bool _connected;
        private bool _inBattle;
        private string _error;
        private int _kills;
        private int _totalKills;
        private KillInfo _lastKill;
        private int _awards;
        private AwardInfo _lastAward;

        public event Action<MonitorSnapshot> StatusChanged;
        public event Action<KillInfo> KillDetected;
        public event Action<KillInfo> SpecialKillDetected;
        public event Action<AwardInfo> AwardDetected;

        public KillMonitor(AppSettings settings)
        {
            _settings = settings.Copy();
            _timer = new Timer(OnTimer, null, 400, Timeout.Infinite);
        }

        public void UpdateSettings(AppSettings settings)
        {
            lock (_gate) { _settings = settings.Copy(); }
        }

        public MonitorSnapshot Snapshot()
        {
            lock (_gate)
            {
                MonitorSnapshot snapshot = new MonitorSnapshot();
                snapshot.Connected = _connected;
                snapshot.InBattle = _inBattle;
                snapshot.Error = _error;
                snapshot.Kills = _kills;
                snapshot.TotalKills = _totalKills;
                snapshot.LastKill = _lastKill;
                snapshot.Awards = _awards;
                snapshot.LastAward = _lastAward;
                snapshot.BaseUrl = _settings.BaseUrl;
                return snapshot;
            }
        }

        private void OnTimer(object state)
        {
            if (_disposed) return;
            if (Interlocked.Exchange(ref _busy, 1) == 1)
            {
                Schedule();
                return;
            }
            try
            {
                PollOnce();
            }
            catch (Exception ex)
            {
                Log.Write("poll crashed: " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
                Schedule();
            }
        }

        private void Schedule()
        {
            if (_disposed) return;
            int delay;
            lock (_gate) { delay = _settings.PollMs; }
            try { _timer.Change(delay, Timeout.Infinite); }
            catch { }
        }

        private void PollOnce()
        {
            AppSettings settings;
            lock (_gate) { settings = _settings.Copy(); }

            try
            {
                Dictionary<string, object> indicators = GetJson(settings.BaseUrl, "/indicators", 2500);
                bool valid = indicators != null && AsBool(Get(indicators, "valid"));
                // army is "air" / "helicopter" in the air, "ground" or "tank" on
                // the ground; an empty value means the client did not report it.
                string army = valid ? AsString(Get(indicators, "army")) : string.Empty;

                lock (_gate)
                {
                    _connected = true;
                    _inBattle = valid;
                    _army = army;
                    _error = null;
                }

                if (valid)
                {
                    PollHud(settings);
                }
                else
                {
                    _baseline = true;
                    _lastDamageId = -1;
                    _lastEventId = -1;
                }
            }
            catch (Exception ex)
            {
                lock (_gate)
                {
                    _connected = false;
                    _inBattle = false;
                    _army = string.Empty;
                    _error = ClassifyError(ex);
                }
                _baseline = true;
                _lastDamageId = -1;
                _lastEventId = -1;
            }

            RaiseStatus();
        }

        private void PollHud(AppSettings settings)
        {
            Dictionary<string, object> root = GetJson(settings.BaseUrl, "/hudmsg?lastEvt=-1&lastDmg=-1", 2500);
            if (root == null) return;

            object[] damage = Get(root, "damage") as object[];
            List<HudEntry> fresh = new List<HudEntry>();
            bool firstSnapshot = _baseline;

            Collect("damage", damage, ref _lastDamageId, firstSnapshot, fresh);
            Collect("events", Get(root, "events") as object[], ref _lastEventId, firstSnapshot, fresh);

            if (firstSnapshot)
            {
                _baseline = false;
                return;
            }
            if (fresh.Count == 0) return;
            fresh.Sort(delegate(HudEntry left, HudEntry right)
            {
                return left.Id.CompareTo(right.Id);
            });

            string army;
            lock (_gate) { army = _army; }
            List<KillInfo> matches = new List<KillInfo>();
            List<KillInfo> deaths = new List<KillInfo>();
            List<KillInfo> specials = new List<KillInfo>();
            List<AwardInfo> awards = new List<AwardInfo>();
            HashSet<string> seenAwardLines = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < fresh.Count; i++)
            {
                KillInfo kill = ClassifyKill(fresh[i].Message);
                if (kill != null)
                {
                    lock (_gate) { _totalKills = _totalKills + 1; }
                    kill.At = DateTime.Now;

                    bool mine = IsMine(kill.Attacker, settings.PlayerName) || IsMine(fresh[i].Sender, settings.PlayerName);
                    if (mine)
                    {
                        lock (_gate)
                        {
                            _kills = _kills + 1;
                            _lastKill = kill;
                        }
                    }

                    if (SpecialCategoryEnabled(settings, kill.Kind))
                    {
                        // A ground vehicle destroying AI ground is an ordinary
                        // kill (it uses the normal kill sound); the special AI
                        // sound is kept for aircraft attacks and unknown cases.
                        if (kill.Kind == KillVictim.AiGround && mine && IsGroundArmy(army))
                        {
                            matches.Add(kill);
                            continue;
                        }
                        // Any unit can take a missile down, so those are announced
                        // whoever the attacker is; AI ground kills still follow the
                        // normal ownership setting.
                        bool wanted = kill.Kind == KillVictim.Missile || mine || !settings.OnlyOwnKills;
                        if (wanted) specials.Add(kill);
                        continue;
                    }

                    if (mine)
                    {
                        matches.Add(kill);
                    }
                    else if (settings.PlayDeathSound && IsMine(kill.Victim, settings.PlayerName))
                    {
                        // Someone destroyed you: same sound, but it is not a kill.
                        kill.IsDeath = true;
                        deaths.Add(kill);
                    }
                    else if (!settings.OnlyOwnKills)
                    {
                        lock (_gate) { _lastKill = kill; }
                        matches.Add(kill);
                    }
                    continue;
                }

                // Awards arrive in the damage feed in some client languages
                // (English) and in the events feed in others; accept both feeds
                // and de-duplicate identical lines within one poll.
                AwardInfo award = AwardCatalog.Classify(fresh[i].Message);
                if (award == null) continue;
                if (!seenAwardLines.Add(fresh[i].Message)) continue;

                bool ownAward = IsMineByName(award.Who, settings.PlayerName);
                if (!ownAward && settings.OnlyOwnAwards) continue;
                award.At = DateTime.Now;
                if (ownAward)
                {
                    lock (_gate)
                    {
                        _awards = _awards + 1;
                        _lastAward = award;
                    }
                }
                awards.Add(award);
            }

            // One sound per event: short multi-kill bursts and a death within
            // the same window layer on top of each other.
            if (settings.Enabled)
            {
                for (int i = 0; i < matches.Count; i++)
                {
                    Log.Write("kill detected: " + matches[i].Text);
                    RaiseKill(matches[i]);
                }
                for (int i = 0; i < deaths.Count; i++)
                {
                    Log.Write("death detected: " + deaths[i].Text);
                    RaiseKill(deaths[i]);
                }
                for (int i = 0; i < specials.Count; i++)
                {
                    Log.Write("special kill detected (" +
                        (specials[i].Kind == KillVictim.Missile ? "missile" : "ai") + "): " + specials[i].Text);
                    RaiseSpecial(specials[i]);
                }
            }
            for (int i = 0; i < awards.Count; i++)
            {
                Log.Write("award detected: " + awards[i].Text);
                RaiseAward(awards[i]);
            }
        }

        private void Collect(string source, object[] raw, ref int cursor, bool baseline, List<HudEntry> fresh)
        {
            if (raw == null || raw.Length == 0) return;

            List<HudEntry> entries = new List<HudEntry>();
            for (int i = 0; i < raw.Length; i++)
            {
                Dictionary<string, object> map = raw[i] as Dictionary<string, object>;
                if (map == null || !map.ContainsKey("id")) continue;
                HudEntry entry = new HudEntry();
                entry.Id = AsInt(Get(map, "id"));
                entry.Message = AsString(Get(map, "msg"));
                entry.Sender = AsString(Get(map, "sender"));
                entry.Source = source;
                entries.Add(entry);
            }
            if (entries.Count == 0) return;

            entries.Sort(delegate(HudEntry left, HudEntry right)
            {
                return left.Id.CompareTo(right.Id);
            });
            int maxId = entries[entries.Count - 1].Id;

            if (maxId < cursor)
            {
                // A new battle restarts the log numbering at 1. Drop the stale
                // cursor and take only the newest line, so a fresh battle cannot
                // replay its whole backlog as a burst of sounds.
                Log.Write("hud log restarted (" + source + "): " + cursor + " -> " + maxId);
                cursor = maxId - 1;
            }

            if (baseline)
            {
                if (maxId > cursor) cursor = maxId;
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Id <= cursor) continue;
                fresh.Add(entries[i]);
                Log.WriteHud(source + " #" + entries[i].Id + "  " + entries[i].Message);
            }
            if (maxId > cursor) cursor = maxId;
        }

        private void RaiseStatus()
        {
            Action<MonitorSnapshot> handler = StatusChanged;
            if (handler == null) return;
            try { handler(Snapshot()); }
            catch (Exception ex) { Log.Write("status handler failed: " + ex.Message); }
        }

        private void RaiseKill(KillInfo kill)
        {
            Action<KillInfo> handler = KillDetected;
            if (handler == null) return;
            try { handler(kill); }
            catch (Exception ex) { Log.Write("kill handler failed: " + ex.Message); }
        }

        private void RaiseAward(AwardInfo award)
        {
            Action<AwardInfo> handler = AwardDetected;
            if (handler == null) return;
            try { handler(award); }
            catch (Exception ex) { Log.Write("award handler failed: " + ex.Message); }
        }

        private void RaiseSpecial(KillInfo kill)
        {
            Action<KillInfo> handler = SpecialKillDetected;
            if (handler == null) return;
            try { handler(kill); }
            catch (Exception ex) { Log.Write("special kill handler failed: " + ex.Message); }
        }

        internal static KillInfo ClassifyKill(string message)
        {
            if (string.IsNullOrEmpty(message)) return null;
            for (int i = 0; i < KillPatterns.Length; i++)
            {
                Match match = KillPatterns[i].Match(message);
                if (!match.Success) continue;
                string attacker = CleanName(message.Substring(0, match.Index));
                string rest = message.Substring(match.Index + match.Length);
                string victim = CleanName(rest);
                if (attacker.Length == 0) continue;
                KillInfo info = new KillInfo();
                info.Text = message.Trim();
                info.Attacker = attacker;
                info.Victim = victim;
                info.AttackerVehicle = ExtractVehicle(message.Substring(0, match.Index));
                info.VictimVehicle = ExtractVehicle(rest);
                info.Kind = ClassifyVictim(rest, victim);
                // AI aircraft are reported with "destroyed" as well, but they
                // carry the [ai] marker; without it an AI victim is a ground unit.
                info.Aircraft = IsAirVerb(i) || AiMarker.IsMatch(rest);
                return info;
            }
            return null;
        }

        /// <summary>
        /// Splits kills by what the victim was: a player vehicle always has its
        /// vehicle name in parentheses, AI aircraft carry the [ai] marker, AI
        /// ground units are bare names, and destroyed ordnance is a weapons/…
        /// path.
        /// </summary>
        private static KillVictim ClassifyVictim(string rawVictim, string victim)
        {
            if (string.IsNullOrEmpty(victim)) return KillVictim.Player;
            if (victim.IndexOf("weapons/", StringComparison.OrdinalIgnoreCase) >= 0) return KillVictim.Missile;
            bool hasVehicle = rawVictim.IndexOf('(') >= 0 || rawVictim.IndexOf('（') >= 0;
            if (!hasVehicle && !AiMarker.IsMatch(rawVictim)) return KillVictim.AiGround;
            return KillVictim.Player;
        }

        internal static string CleanName(string value)
        {
            if (value == null) return string.Empty;
            // Vehicle names can nest parentheses, e.g. "(NASAMS 3 (TEL))".
            // Strip balanced groups instead of one flat regex pass, otherwise a
            // stray ")" is left behind and the attacker name stops matching.
            StringBuilder cleaned = new StringBuilder(value.Length);
            int depth = 0;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '(' || c == '（')
                {
                    depth++;
                    continue;
                }
                if (c == ')' || c == '）')
                {
                    if (depth > 0) depth--;
                    continue;
                }
                if (depth == 0) cleaned.Append(c);
            }
            string text = Regex.Replace(cleaned.ToString(), @"\s+", " ");
            return text.Trim();
        }

        /// <summary>
        /// The kill verbs that the client uses for aircraft. Everything else
        /// (destroyed / 击毁了 / уничтожил …) is treated as a ground or generic
        /// kill so the overlay can pick the aircraft icon.
        /// </summary>
        private static bool IsAirVerb(int patternIndex)
        {
            return patternIndex == 1 || patternIndex == 6 || patternIndex == 10 || patternIndex == 12;
        }

        /// <summary>
        /// Returns the first balanced parenthesised group of a kill-message
        /// fragment, which is where the client puts the vehicle name
        /// ("German (M4A3 (105))" → "M4A3 (105)").
        /// </summary>
        internal static string ExtractVehicle(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            int start = -1;
            int depth = 0;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '(' || c == '（')
                {
                    if (depth == 0) start = i + 1;
                    depth++;
                }
                else if (c == ')' || c == '）')
                {
                    if (depth == 0) continue;
                    depth--;
                    if (depth == 0 && start >= 0)
                    {
                        return value.Substring(start, i - start).Trim();
                    }
                }
            }
            return string.Empty;
        }

        private static string NormalizeName(string value)
        {
            string name = CleanName(value).ToLowerInvariant();
            name = ClanPrefix.Replace(name, string.Empty);
            name = Marks.Replace(name, string.Empty);
            return name.Trim();
        }

        private static bool IsMine(string attacker, string playerName)
        {
            string name = NormalizeName(playerName ?? string.Empty);
            if (name.Length == 0) return false;
            string who = NormalizeName(attacker ?? string.Empty);
            if (who.Length == 0) return false;
            if (who == name) return true;
            return who.EndsWith(" " + name, StringComparison.Ordinal);
        }

        /// <summary>
        /// Award lines may omit the name (a personal popup) or address the
        /// player in the second person; both count as ours.
        /// </summary>
        private static bool IsMineByName(string who, string playerName)
        {
            string plain = NormalizeName(who ?? string.Empty);
            if (plain.Length == 0) return true;
            if (plain == "you" || plain == "你" || plain == "вы") return true;
            return IsMine(who, playerName);
        }

        internal static bool IsGroundArmy(string army)
        {
            if (string.IsNullOrEmpty(army)) return false;
            string value = army.Trim();
            return string.Equals(value, "ground", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "tank", StringComparison.OrdinalIgnoreCase);
        }

        private static bool SpecialCategoryEnabled(AppSettings settings, KillVictim kind)
        {
            if (kind == KillVictim.Missile) return settings.MissileKill != null && settings.MissileKill.Enabled;
            if (kind == KillVictim.AiGround) return settings.AiGroundKill != null && settings.AiGroundKill.Enabled;
            return false;
        }

        private static string ClassifyError(Exception ex)
        {
            WebException web = ex as WebException;
            if (web != null)
            {
                if (web.Status == WebExceptionStatus.ConnectFailure ||
                    web.Status == WebExceptionStatus.Timeout ||
                    web.Status == WebExceptionStatus.NameResolutionFailure)
                    return "offline";
            }
            if (ex is TimeoutException) return "offline";
            return ex.Message;
        }

        private static Dictionary<string, object> GetJson(string baseUrl, string path, int timeout)
        {
            string url = (baseUrl ?? string.Empty).TrimEnd('/') + path;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Proxy = null;
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            request.KeepAlive = false;
            request.UserAgent = "WtKillSounds/1.0";

            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (MemoryStream buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return new JavaScriptSerializer().DeserializeObject(Decode(buffer.ToArray())) as Dictionary<string, object>;
            }
        }

        private static string Decode(byte[] bytes)
        {
            string text;
            try
            {
                text = new UTF8Encoding(false, true).GetString(bytes);
            }
            catch
            {
                try { text = Encoding.GetEncoding(936).GetString(bytes); }
                catch { text = Encoding.UTF8.GetString(bytes); }
            }
            return text.TrimStart('\uFEFF');
        }

        private static object Get(Dictionary<string, object> map, string key)
        {
            if (map == null) return null;
            object value;
            return map.TryGetValue(key, out value) ? value : null;
        }

        private static bool AsBool(object value)
        {
            if (value is bool) return (bool)value;
            if (value == null) return false;
            try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
            catch { return false; }
        }

        private static int AsInt(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static string AsString(object value)
        {
            if (value == null) return string.Empty;
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public void Dispose()
        {
            _disposed = true;
            try { _timer.Dispose(); }
            catch { }
        }
    }
}
