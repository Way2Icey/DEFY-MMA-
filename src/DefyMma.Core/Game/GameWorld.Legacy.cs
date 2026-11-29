using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>What a fighter's career adds up to: the wins that mattered, the belts, the defenses.</summary>
    public sealed class LegacyInfo
    {
        public int Score { get; set; }
        public string Tier { get; set; } = "Unproven";
        public int TierIndex { get; set; }
        /// <summary>Score where the next tier starts, or -1 at the top.</summary>
        public int NextAt { get; set; } = -1;
        public string NextTier { get; set; } = "";
        public int TitleWins { get; set; }
        public int Defenses { get; set; }
        public int MainEventWins { get; set; }
        public int Finishes { get; set; }
        public int Upsets { get; set; }
        public int BestStreak { get; set; }
    }

    /// <summary>One champion's time with one of your belts.</summary>
    public sealed class Reign
    {
        public WeightClass WeightClass { get; set; }
        public string FighterId { get; set; } = "";
        public string FighterName { get; set; } = "";
        public int StartWeek { get; set; }
        public int EndWeek { get; set; } = -1;
        public int Defenses { get; set; }
        public string Won { get; set; } = "";
        public string Ended { get; set; } = "";
        /// <summary>Signed or found by you before they were anybody, and you made them champion.</summary>
        public bool BuiltHere { get; set; }
        public bool Interim { get; set; }
        public bool Active => EndWeek < 0;
    }

    public sealed class HallOfFamer
    {
        public string FighterId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Record { get; set; } = "";
        public string WeightClass { get; set; } = "";
        public string Tier { get; set; } = "";
        public int Score { get; set; }
        public int Week { get; set; }
        public int TitleWins { get; set; }
        public int Defenses { get; set; }
        public bool BuiltHere { get; set; }
    }

    /// <summary>
    /// The core loop's payoff: take a prospect or a hot fighter, make them champion, and watch time and
    /// your matchmaking turn them into a name. Legacy builds from the wins that matter, sells fights,
    /// lets a fighter outgrow your audience, and puts your best into the Hall of Fame.
    /// </summary>
    public sealed partial class GameWorld
    {
        public static readonly (string name, int at)[] LegacyTiers =
        {
            ("Unproven", 0), ("Known", 10), ("Contender", 25), ("Star", 45), ("Great", 80), ("Legend", 125),
        };

        public List<Reign> Reigns { get; } = new List<Reign>();
        public List<HallOfFamer> HallOfFame { get; } = new List<HallOfFamer>();
        /// <summary>Legacy when each fighter joined you, to tell the fighters you built from the ones you bought.</summary>
        private readonly Dictionary<string, int> _joinedAt = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _fightsForYou = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _legacyTierSeen = new Dictionary<string, int>();
        private readonly Dictionary<string, (int fights, bool champ, LegacyInfo info)> _legacyCache = new Dictionary<string, (int, bool, LegacyInfo)>();

        public LegacyInfo Legacy(Fighter f)
        {
            bool champ = IsChampion(f);
            if (_legacyCache.TryGetValue(f.Id, out var hit) && hit.fights == f.Fights.Count && hit.champ == champ) return hit.info;
            var info = new LegacyInfo();
            double s = 0;
            int streak = 0, listedWins = 0;
            bool holding = false;
            foreach (var x in f.Fights)
            {
                // Who you beat matters: a win over a top fighter counts several times a win over a journeyman.
                double q = x.OppOverall <= 0 ? 1 : Math.Max(0.2, Math.Min(1.4, (x.OppOverall - 50) / 15.0));
                if (x.Result == "W")
                {
                    listedWins++;
                    streak++;
                    info.BestStreak = Math.Max(info.BestStreak, streak);
                    s += 1 + q;
                    if (x.Finish) { s += 0.5; info.Finishes++; }
                    if (x.MainEvent) { s += 0.5 * q; info.MainEventWins++; }
                    if (x.Upset) { s += 2; info.Upsets++; }
                    if (x.Title)
                    {
                        s += 6 * q;
                        info.TitleWins++;
                        if (holding) { s += 3 * q; info.Defenses++; }
                        holding = true;
                    }
                }
                else
                {
                    streak = 0;
                    if (x.Result == "L") { s -= 1; if (x.Title) { s += 2; holding = false; } }
                }
            }
            // Wins from before the game started count for something.
            s += Math.Max(0, f.Record.Wins - listedWins) * 1.0;
            s += Math.Max(0, info.BestStreak - 4);
            if (champ) s += 6;
            info.Score = (int)Math.Max(0, Math.Round(s));
            for (int i = 0; i < LegacyTiers.Length; i++)
                if (info.Score >= LegacyTiers[i].at) info.TierIndex = i;
            info.Tier = LegacyTiers[info.TierIndex].name;
            if (info.TierIndex + 1 < LegacyTiers.Length) { info.NextAt = LegacyTiers[info.TierIndex + 1].at; info.NextTier = LegacyTiers[info.TierIndex + 1].name; }
            _legacyCache[f.Id] = (f.Fights.Count, champ, info);
            return info;
        }

        /// <summary>Fame that outlasts hype: a legend still sells after a loss.</summary>
        /// <summary>Only a real career counts: nothing until they're a contender, up to 10 points of draw for a legend.</summary>
        public double LegacyDraw(Fighter f) => Math.Min(10, Math.Max(0, Legacy(f).Score - LegacyTiers[2].at) / 10.0);

        /// <summary>True when you signed them as nobody (or found them as a kid) and they became somebody with you.</summary>
        public bool BuiltHere(Fighter f) => f.HomegrownBy == Player.Id || (_joinedAt.TryGetValue(f.Id, out var at) && at < LegacyTiers[2].at);

        public int FightsForYou(Fighter f) => _fightsForYou.TryGetValue(f.Id, out var n) ? n : 0;

        private void JoinedPlayer(Fighter f)
        {
            if (!_joinedAt.ContainsKey(f.Id)) _joinedAt[f.Id] = Legacy(f).Score;
        }

        /// <summary>After each of your fights: belt lineage, and legacy milestones that make news.</summary>
        private void LegacyAfterFight(Promotion p, FightNight e, Bout b, Fighter a, Fighter c, bool wasChampA, bool wasChampC)
        {
            if (!p.IsPlayer) return;
            foreach (var f in new[] { a, c }) _fightsForYou[f.Id] = FightsForYou(f) + 1;
            var r = b.Result!;
            // The media house makes sure everyone sees the highlight.
            if (Owns("media") && r.Winner >= 0) { var hw = r.Winner == 0 ? a : c; hw.Hype = Math.Min(100, hw.Hype + (Level("media") >= 3 ? 2 : 1)); }
            if ((b.TitleFight || b.Interim) && r.Winner >= 0)
            {
                var w = r.Winner == 0 ? a : c;
                var l = r.Winner == 0 ? c : a;
                bool defended = b.TitleFight && (r.Winner == 0 ? wasChampA : wasChampC);
                var reign = Reigns.FirstOrDefault(x => x.Active && x.WeightClass == b.WeightClass && x.Interim == b.Interim && x.FighterId == w.Id);
                if (b.TitleFight) CloseReigns(b.WeightClass, w.Id, $"lost to {w.FullName}");
                if (defended && reign != null) reign.Defenses++;
                else if (reign == null)
                {
                    Reigns.Add(new Reign
                    {
                        WeightClass = b.WeightClass, FighterId = w.Id, FighterName = w.FullName, StartWeek = Week, Interim = b.Interim,
                        Won = $"beat {l.FullName}, {r.MethodText.ToLowerInvariant()}", BuiltHere = BuiltHere(w),
                    });
                    if (BuiltHere(w) && b.TitleFight && !Reigns.Any(x => x.FighterId == w.Id && !x.Interim && x != Reigns[^1]))
                        Say($"BUILT HERE: {w.FullName} came to you as {(w.HomegrownBy == Player.Id ? "a kid in a camp" : "an unknown")} and leaves tonight as champion.", true);
                }
            }
            foreach (var f in new[] { a, c }) LegacyMilestone(f);
        }

        private void CloseReigns(WeightClass wc, string keepId, string how)
        {
            foreach (var x in Reigns.Where(x => x.Active && x.WeightClass == wc && x.FighterId != keepId))
            {
                x.EndWeek = Week;
                x.Ended = how;
            }
        }

        /// <summary>Weekly: belts that went vacant (released, sold, retired, left) end their reigns.</summary>
        private void ReignsWeek()
        {
            foreach (var x in Reigns.Where(x => x.Active).ToList())
            {
                var holder = x.Interim ? Player.InterimChampions : Player.Champions;
                if (holder.TryGetValue(x.WeightClass, out var id) && id == x.FighterId) continue;
                x.EndWeek = Week;
                if (x.Ended == "") x.Ended = x.Interim && Player.Champions.TryGetValue(x.WeightClass, out var cid) && cid == x.FighterId ? "became the full champion" : "vacated";
            }
        }

        private void LegacyMilestone(Fighter f)
        {
            var info = Legacy(f);
            int seen = _legacyTierSeen.TryGetValue(f.Id, out var s) ? s : -1;
            if (seen < 0) { _legacyTierSeen[f.Id] = info.TierIndex; return; }
            if (info.TierIndex <= seen) return;
            _legacyTierSeen[f.Id] = info.TierIndex;
            if (info.TierIndex < 3) return;
            string line = info.Tier switch
            {
                "Star" => $"{f.FullName} is a star now. People who don't watch MMA know the name.",
                "Great" => $"{f.FullName} is one of the greats. {info.TitleWins} title win{(info.TitleWins == 1 ? "" : "s")}, {info.Defenses} defense{(info.Defenses == 1 ? "" : "s")}.",
                _ => $"{f.FullName} is a legend of the sport.",
            };
            Personas.Add(f, Week, MomentKind.Legacy, line, big: true);
            bool mine = EmployerOf(f)?.IsPlayer == true;
            Say($"LEGACY: {line}", mine);
            if (mine && info.TierIndex >= 4)
            {
                AddPress(new PressItem
                {
                    Kind = PressKind.Feature, Mine = true, FighterIds = { f.Id },
                    Headline = info.TierIndex >= 5 ? $"{f.FullName}: a legend made at {Player.Name}" : $"{f.FullName} joins the greats",
                    Body =
                    {
                        $"{f.FullName} is {f.Record} with {info.TitleWins} title win{(info.TitleWins == 1 ? "" : "s")} and {info.Defenses} defense{(info.Defenses == 1 ? "" : "s")}.",
                        BuiltHere(f) ? $"Nobody knew the name when {Player.Name} signed them. Now everyone does." : $"{Player.Name} has made the most of a fighter at the top of their game.",
                    },
                });
            }
        }

        /// <summary>Your best retire into your Hall of Fame, and the induction is good for your name.</summary>
        private void HallOfFameCheck(Fighter f)
        {
            var info = Legacy(f);
            if (info.Score < LegacyTiers[3].at || FightsForYou(f) < 3 || HallOfFame.Any(h => h.FighterId == f.Id)) return;
            HallOfFame.Add(new HallOfFamer
            {
                FighterId = f.Id, Name = f.FullName, Record = f.Record.ToString(), WeightClass = f.WeightClass.ToString(), Tier = info.Tier, Score = info.Score,
                Week = Week, TitleWins = info.TitleWins, Defenses = info.Defenses, BuiltHere = BuiltHere(f),
            });
            Player.Reputation = Math.Min(100, Player.Reputation + 1);
            Say($"HALL OF FAME: {f.FullName} goes into the {Player.Name} Hall of Fame ({info.Tier}, {f.Record}).", true);
        }
    }
}
