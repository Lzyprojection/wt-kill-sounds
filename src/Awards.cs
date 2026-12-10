using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace WtKillSounds
{
    internal sealed class AwardInfo
    {
        public string Id = string.Empty;
        public string Name = string.Empty;
        public int Count;
        public string Who = string.Empty;
        public string Text = string.Empty;
        public DateTime At = DateTime.MinValue;
    }

    /// <summary>
    /// The battle awards announced in the /hudmsg feed, plus the parsing that
    /// turns “X（载具）获得成就 “先拔头筹！”” / "X (Vehicle) has achieved
    /// "First Strike!"" into an <see cref="AwardInfo"/>.
    /// </summary>
    internal static class AwardCatalog
    {
        internal sealed class Def
        {
            public readonly string Id;
            public readonly string Label;
            public readonly string[] Aliases;

            public Def(string id, string label, string[] aliases)
            {
                Id = id;
                Label = label;
                Aliases = aliases;
            }
        }

        public const string OtherId = "other";

        private static readonly Def[] Defs = new Def[]
        {
            // 击杀与连杀
            new Def("firstStrike", "先拔头筹", new string[] { "先拔头筹", "first strike" }),
            new Def("doubleStrike", "双杀", new string[] { "双杀", "double strike", "ground double strike", "water double strike" }),
            new Def("tripleStrike", "三杀", new string[] { "三杀", "triple strike", "ground triple strike", "water triple strike" }),
            new Def("multiStrike", "连杀", new string[] { "连杀", "multi strike", "ground multi strike", "water multi strike" }),
            new Def("finalBlow", "最后一击", new string[] { "最后一击", "final blow" }),
            new Def("professional", "势不可挡", new string[] { "势不可挡", "professional" }),
            new Def("assistsStreak", "连续助攻", new string[] { "连续助攻", "assists streak" }),
            new Def("baseCapturerStreak", "连续占领基地", new string[] { "连续占领基地", "base capturer streak" }),
            new Def("shadowStrikeStreak", "连续无伤歼敌", new string[] { "连续无伤歼敌", "shadow strike streak" }),
            new Def("godMode", "神挡杀神", new string[] { "神挡杀神", "god mode" }),
            new Def("skillMatters", "技术碾压", new string[] { "技术碾压", "skill matters" }),
            new Def("rankDoesNotMatter", "等级不是问题", new string[] { "等级不是问题", "rank does not matter" }),
            new Def("balancer", "刀尖舔血", new string[] { "刀尖舔血", "balancer" }),
            new Def("doomsday", "末日审判", new string[] { "末日审判", "doomsday" }),
            new Def("oneShot", "百发百中", new string[] { "百发百中", "one shot" }),

            // 复仇、支援与协力
            new Def("avenger", "同仇敌忾", new string[] { "同仇敌忾", "avenger" }),
            new Def("eyeForEye", "以眼还眼", new string[] { "以眼还眼", "eye for eye" }),
            new Def("survivor", "天神下凡", new string[] { "天神下凡", "survivor" }),
            new Def("punisher", "虎口拔牙", new string[] { "虎口拔牙", "punisher" }),
            new Def("intelligence", "战场引导", new string[] { "战场引导", "intelligence" }),
            new Def("accordingToIntelligence", "密接支援", new string[] { "密接支援", "according to intelligence" }),
            new Def("teamwork", "团队协作", new string[] { "团队协作", "teamwork" }),
            new Def("theBestSquad", "最佳小队", new string[] { "最佳小队", "the best squad" }),
            new Def("onHand", "一臂之力", new string[] { "一臂之力", "on hand" }),
            new Def("wingman", "金牌僚机", new string[] { "金牌僚机", "wingman" }),
            new Def("supportingFire", "火力支援", new string[] { "火力支援", "supporting fire" }),
            new Def("helpWithRepairing", "救死扶伤", new string[] { "救死扶伤", "help with repairing" }),
            new Def("firefighter", "消防员", new string[] { "消防员", "firefighter" }),

            // 救援
            new Def("tankRescuer", "战车救星", new string[] { "战车救星", "tank rescuer" }),
            new Def("fighterRescuer", "战斗机救星", new string[] { "战斗机救星", "fighter rescuer" }),
            new Def("bomberRescuer", "轰炸机救星", new string[] { "轰炸机救星", "bomber rescuer" }),
            new Def("groundForceRescuer", "地面部队救星", new string[] { "地面部队救星", "ground force rescuer" }),
            new Def("waterTroopsRescuer", "水面单位救星", new string[] { "水面单位救星", "water troops rescuer", "ship rescuer" }),

            // 兵种与队伍类
            new Def("antimech", "破坏机器", new string[] { "破坏机器", "antimech" }),
            new Def("heavyMetalFury", "装甲克星", new string[] { "装甲克星", "heavy metal fury" }),
            new Def("heavyMetalHero", "陆战英豪", new string[] { "陆战英豪", "heavy metal hero" }),
            new Def("heroOfTheSky", "空战英豪", new string[] { "空战英豪", "hero of the sky" }),
            new Def("terrorOfTheSky", "空中杀手", new string[] { "空中杀手", "terror of the sky" }),
            new Def("terrorOfTheSea", "海战英豪", new string[] { "海战英豪", "terror of the sea" }),
            new Def("terrorOfTheOcean", "大洋屠夫", new string[] { "大洋屠夫", "terror of the ocean" }),
            new Def("bomberHunter", "轰炸机杀手", new string[] { "轰炸机杀手", "bomber hunter" }),
            new Def("fighterHunter", "战斗机杀手", new string[] { "战斗机杀手", "fighter hunter" }),
            new Def("bombersNightmare", "轰炸机梦魇", new string[] { "轰炸机梦魇", "bombers nightmare" }),
            new Def("fightersNightmare", "战斗机梦魇", new string[] { "战斗机梦魇", "fighters nightmare" }),
            new Def("wingBreaker", "破羽碎翼", new string[] { "破羽碎翼", "wing breaker" }),
            new Def("thunderer", "毁灭之王", new string[] { "毁灭之王", "thunderer" }),
            new Def("tsunami", "劈波斩浪", new string[] { "劈波斩浪", "tsunami" }),
            new Def("rogueWave", "乘风破浪", new string[] { "乘风破浪", "rogue wave" }),
            new Def("armoredHunter", "装甲猎手", new string[] { "装甲猎手" }),
            new Def("armoredNightmare", "装甲梦魇", new string[] { "装甲梦魇" }),

            // 防御与生存
            new Def("adamant", "铜墙铁壁", new string[] { "铜墙铁壁", "adamant" }),
            new Def("bulletProof", "毫发无伤", new string[] { "毫发无伤", "bullet proof" }),
            new Def("baseDefender", "连保基地不失", new string[] { "连保基地不失", "base defender" }),
            new Def("theLastManstanding", "最终赢家", new string[] { "最终赢家", "the last manstanding" }),
            new Def("missionMaker", "任务达人", new string[] { "任务达人", "mission maker", "missionmaker" }),
            new Def("sniper", "百步穿杨", new string[] { "百步穿杨", "sniper" }),
            new Def("softLanding", "软着陆", new string[] { "软着陆", "soft landing" }),
            new Def("surprise", "意外之喜", new string[] { "意外之喜", "surprise" }),
            new Def("unguided", "火焰飞箭", new string[] { "火焰飞箭", "unguided" }),

            // 安然无恙系列
            new Def("safeBomber", "安然无恙：轰炸机", new string[] { "安然无恙：轰炸机", "safe and sound: bomber", "safe and sound bomber" }),
            new Def("safeAttacker", "安然无恙：攻击机", new string[] { "安然无恙：攻击机", "safe and sound: attacker", "safe and sound attacker" }),
            new Def("safeFighter", "安然无恙：战斗机", new string[] { "安然无恙：战斗机", "safe and sound: fighter", "safe and sound fighter" }),

            new Def("other", "其他嘉奖", new string[0])
        };

        private static readonly Dictionary<string, string> ByAlias = BuildAliasMap();

        private static readonly Regex Marker = new Regex(
            @"获得(?:了)?(?:成就|嘉奖)|ha(?:s|ve) achieved",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Quote = new Regex(
            "[“\"«「『《]([^”\"»」』》]{1,80})[”\"»」』》]",
            RegexOptions.CultureInvariant);
        private static readonly Regex Multiplier = new Regex(
            @"[×x]\s*(\d+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex FirstStrike = new Regex(
            @"先拔头筹|first strike",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static Def[] All
        {
            get { return Defs; }
        }

        private static Dictionary<string, string> BuildAliasMap()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < Defs.Length; i++)
            {
                for (int j = 0; j < Defs[i].Aliases.Length; j++)
                {
                    map[NormalizeName(Defs[i].Aliases[j])] = Defs[i].Id;
                }
            }
            return map;
        }

        public static string NormalizeName(string value)
        {
            string text = (value ?? string.Empty).ToLowerInvariant();
            text = Regex.Replace(text, @"[（(][^）)]*[）)]", " ", RegexOptions.CultureInvariant);
            text = Regex.Replace(text, @"[×x]\s*\d+", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            text = Regex.Replace(text, @"[\s""'“”«»!！。.:：,，、·]+", string.Empty, RegexOptions.CultureInvariant);
            return text;
        }

        public static Def Find(string id)
        {
            for (int i = 0; i < Defs.Length; i++)
            {
                if (string.Equals(Defs[i].Id, id, StringComparison.Ordinal)) return Defs[i];
            }
            return null;
        }

        public static string LabelOf(string id)
        {
            Def def = Find(id);
            return def != null ? def.Label : OtherId;
        }

        /// <summary>
        /// Returns the award a HUD line announces, or null when the line is not
        /// an award announcement.
        /// </summary>
        public static AwardInfo Classify(string message)
        {
            if (string.IsNullOrEmpty(message)) return null;

            Match marker = Marker.Match(message);
            if (marker.Success)
            {
                string rest = message.Substring(marker.Index + marker.Length);
                Match quoted = Quote.Match(rest);
                if (quoted.Success)
                {
                    string name = quoted.Groups[1].Value.Trim();
                    AwardInfo info = new AwardInfo();
                    info.Name = name;
                    info.Text = message.Trim();
                    info.Who = KillMonitor.CleanName(message.Substring(0, marker.Index));
                    string id;
                    info.Id = ByAlias.TryGetValue(NormalizeName(name), out id) ? id : OtherId;
                    Match multiplier = Multiplier.Match(name);
                    if (multiplier.Success)
                    {
                        int count;
                        if (int.TryParse(multiplier.Groups[1].Value, out count)) info.Count = count;
                    }
                    return info;
                }
            }

            // First strike is also broadcast as a plain sentence without a
            // quoted name, e.g. "Dogbolter (HMS Rodney) has delivered the first
            // strike!".
            Match broadcast = FirstStrike.Match(message);
            if (broadcast.Success)
            {
                AwardInfo info = new AwardInfo();
                info.Id = "firstStrike";
                info.Name = broadcast.Value;
                info.Text = message.Trim();
                info.Who = CutBroadcastWho(KillMonitor.CleanName(message.Substring(0, broadcast.Index)));
                return info;
            }
            return null;
        }

        /// <summary>
        /// A broadcast sentence keeps wrapping words after the name, so trim the
        /// leading name at the verb that introduces the announcement.
        /// </summary>
        private static string CutBroadcastWho(string prefix)
        {
            string text = prefix ?? string.Empty;
            string[] cuts = new string[]
            {
                " has ", " have ", " 完成了", " 拿下了", " 获得了", " 取得了", " 完成", " 拿下"
            };
            for (int i = 0; i < cuts.Length; i++)
            {
                int index = text.IndexOf(cuts[i], StringComparison.OrdinalIgnoreCase);
                if (index >= 0) text = text.Substring(0, index);
            }
            return text.Trim();
        }

        /// <summary>
        /// The configured file for one award, falling back to the bundled chime.
        /// </summary>
        public static string SoundPath(AppSettings settings, string id)
        {
            if (settings != null && settings.Awards != null)
            {
                AwardSetting setting;
                if (settings.Awards.TryGetValue(id, out setting) && setting != null)
                {
                    string custom = (setting.SoundPath ?? string.Empty).Trim();
                    if (custom.Length > 0)
                    {
                        try
                        {
                            if (File.Exists(custom)) return custom;
                        }
                        catch { }
                    }
                }
            }
            string builtin = KillSound.BundledAwardDefaultPath(id);
            return string.IsNullOrEmpty(builtin) ? KillSound.BundledAwardPath : builtin;
        }
    }
}
