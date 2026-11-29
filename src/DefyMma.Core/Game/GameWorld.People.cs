using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Core.Game
{
    /// <summary>A promise the promotion made to a fighter, with a deadline.</summary>
    public sealed class HeldPromise
    {
        public string FighterId { get; set; } = "";
        /// <summary>"Title", "MainEvent" or "HomeFight".</summary>
        public string Kind { get; set; } = "";
        public string Text { get; set; } = "";
        public int MadeWeek { get; set; }
        public int DeadlineWeek { get; set; }
        /// <summary>For a home fight: the region the show has to be in.</summary>
        public string RegionId { get; set; } = "";
    }

    /// <summary>
    /// The people side of the sport. Fighters have moods about the promotion, friends and enemies on
    /// the roster, loyalty to a coach or gym, memories of how they were treated, a career story,
    /// signature moments that go viral, and lives outside the cage that land in your inbox.
    /// All of it draws on its own random streams, so it never shifts the fights or the economy by itself.
    /// </summary>
    public sealed partial class GameWorld
    {
        /// <summary>Friendship (positive) or bad blood (negative) between two fighters, -100 to 100.</summary>
        public Dictionary<string, int> Bonds { get; } = new Dictionary<string, int>();
        private readonly Dictionary<string, string> _bondWhy = new Dictionary<string, string>();
        public List<HeldPromise> Promises { get; } = new List<HeldPromise>();
        /// <summary>Fighters who'll show up to their next fight out of shape.</summary>
        private readonly HashSet<string> _outOfShape = new HashSet<string>();
        private readonly HashSet<string> _bondsSeeded = new HashSet<string>();

        public const int FriendBond = 30;

        // ------------------------------------------------------------------ relationships

        public int BondBetween(Fighter a, Fighter b) => Bonds.TryGetValue(PairKey(a.Id, b.Id), out var v) ? v : 0;

        public string BondReason(Fighter a, Fighter b) => _bondWhy.TryGetValue(PairKey(a.Id, b.Id), out var w) ? w : "";

        public void AddBond(Fighter a, Fighter b, int amount, string why)
        {
            if (a == b) return;
            var k = PairKey(a.Id, b.Id);
            int v = Math.Max(-100, Math.Min(100, BondBetween(a, b) + amount));
            Bonds[k] = v;
            if (why != "") _bondWhy[k] = why;
        }

        public bool AreFriends(Fighter a, Fighter b) => BondBetween(a, b) >= FriendBond;

        public List<(Fighter f, string why)> Friends(Fighter f) =>
            Pros.Where(o => o != f && AreFriends(f, o)).OrderByDescending(o => BondBetween(f, o)).Select(o => (o, BondReason(f, o))).ToList();

        /// <summary>People they can't stand: bad blood off a bond, or a hot rivalry.</summary>
        public List<(Fighter f, string why)> Enemies(Fighter f) =>
            Pros.Where(o => o != f && (BondBetween(f, o) <= -FriendBond || HeatBetween(f, o) >= 25))
                .OrderByDescending(o => HeatBetween(f, o) - BondBetween(f, o))
                .Select(o => (o, BondBetween(f, o) <= -FriendBond && BondReason(f, o) != "" ? BondReason(f, o) : HeatBetween(f, o) >= 40 ? "Real bad blood" : "A rivalry"))
                .Take(5).ToList();

        /// <summary>Teammates on your roster get to know each other: same gym, same town, same coach.</summary>
        private void TeamBonds()
        {
            var roster = Roster(Player).ToList();
            for (int i = 0; i < roster.Count; i++)
                for (int j = i + 1; j < roster.Count; j++)
                {
                    var a = roster[i]; var b = roster[j];
                    var key = PairKey(a.Id, b.Id);
                    if (_bondsSeeded.Add(key))
                    {
                        var rng = new Rng(Hash(key, "bond", 0));
                        if (a.Persona.HomeGym != "" && a.Persona.HomeGym == b.Persona.HomeGym) AddBond(a, b, 50, $"Came up together at {a.Persona.HomeGym}");
                        else if (a.Hometown == b.Hometown) AddBond(a, b, 35, $"Both from {a.Hometown.Split(',')[0]}");
                        else if (a.Country == b.Country && rng.Chance(0.3)) AddBond(a, b, 32, "Teammates who hit it off");
                        else if (a.Has(Trait.Hothead) && b.Has(Trait.Hothead) && rng.Chance(0.35)) AddBond(a, b, -40, "Two hotheads in one locker room");
                        else if ((a.Has(Trait.Showman) && b.Has(Trait.Grinder) || a.Has(Trait.Grinder) && b.Has(Trait.Showman)) && rng.Chance(0.2))
                            AddBond(a, b, -32, $"{(a.Has(Trait.Grinder) ? a : b).LastName} thinks {(a.Has(Trait.Showman) ? a : b).LastName} is all talk");
                    }
                    // Training under the same coach builds a friendship over a few months.
                    if (a.CoachId != "" && a.CoachId == b.CoachId && BondBetween(a, b) < 45 && Week % 4 == 0)
                        AddBond(a, b, 4, $"Train together under {CoachOf(a)?.Name ?? "the same coach"}");
                }
        }

        // ------------------------------------------------------------------ mood and memory

        public void ChangeMood(Fighter f, double delta) => f.Persona.Morale = Math.Max(0, Math.Min(100, f.Persona.Morale + delta));

        private void Remember(Fighter f, MemoryKind kind, string text, double mood, Promotion? by = null)
        {
            f.Persona.Memories.Add(new Memory { Week = Week, Kind = kind, PromotionId = (by ?? Player).Id, Text = text });
            if (f.Persona.Memories.Count > 30) f.Persona.Memories.RemoveAt(0);
            ChangeMood(f, mood);
        }

        /// <summary>What a fighter holds against you (or thanks you for) from the last two years.</summary>
        public List<Memory> MemoriesOf(Fighter f, Promotion p) =>
            f.Persona.Memories.Where(m => m.PromotionId == p.Id && Week - m.Week <= 104).ToList();

        /// <summary>Why they feel the way they do, in plain words.</summary>
        public List<string> MoodReasons(Fighter f)
        {
            var list = new List<string>();
            var emp = EmployerOf(f);
            if (emp == null) return list;
            foreach (var m in MemoriesOf(f, emp).AsEnumerable().Reverse().Take(3))
                list.Add(m.Good ? $"Grateful for {m.Text}" : $"Hasn't forgotten {m.Text}");
            var c = ContractOf(f.Id);
            if (c != null && c.ShowPurse < Agents.AskingShow(f, IsChampion(f)) * 0.65) list.Add("Feels underpaid");
            if (f.LastFightWeek >= 0 && Week - f.LastFightWeek > 16) list.Add($"Hasn't fought in {Week - f.LastFightWeek} weeks");
            int streak = f.Fights.AsEnumerable().Reverse().TakeWhile(x => x.Result == "W").Count();
            if (streak >= 3) list.Add($"On a {streak}-fight win streak");
            if (f.Fights.Count >= 2 && f.Fights[^1].Result == "L" && f.Fights[^2].Result == "L") list.Add("Two losses in a row");
            if (IsChampion(f)) list.Add("Holding a belt");
            return list;
        }

        /// <summary>
        /// How much more (or less) a fighter wants from you because of how you've treated them: a bitter
        /// fighter charges for it, a happy one gives you a little back. A fraction of their asking price.
        /// </summary>
        public double MoodPremium(Fighter f)
        {
            double prem = 0;
            if (EmployerOf(f)?.IsPlayer == true) prem += (60 - f.Persona.Morale) / 400.0;
            foreach (var m in MemoriesOf(f, Player)) prem += m.Good ? -0.02 : m.Kind == MemoryKind.BrokenPromise ? 0.06 : 0.03;
            return Math.Max(-0.08, Math.Min(0.18, prem));
        }

        private string MoodTalk(Fighter f, double premium)
        {
            if (premium >= 0.04)
            {
                var bad = MemoriesOf(f, Player).LastOrDefault(m => !m.Good);
                return bad != null ? $" They haven't forgotten {bad.Text}, and it's in the price." : " Honestly, they're not happy with how things have gone here, and it's in the price.";
            }
            if (premium <= -0.03) return " They like it here. That's worth something.";
            return "";
        }

        /// <summary>Who they're loyal to: their coach if they have one, otherwise the gym they came up in.</summary>
        public string LoyalTo(Fighter f)
        {
            var coach = CoachOf(f);
            if (coach != null && f.CoachStartWeek >= 0 && Week - f.CoachStartWeek >= 26) return $"Coach {coach.Name}";
            return f.Persona.HomeGym;
        }

        // ------------------------------------------------------------------ the week

        private void PeopleWeek()
        {
            var roster = Roster(Player).ToList();
            foreach (var f in Pros)
            {
                var p = f.Persona;
                p.Morale += (Personas.Baseline(f) - p.Morale) * 0.02;
                if (!roster.Contains(f)) continue;
                bool idle = f.LastFightWeek >= 0 ? Week - f.LastFightWeek > 16 : Week - (ContractOf(f.Id)?.SignedWeek ?? Week) > 16;
                if (idle && Available(f, Week)) ChangeMood(f, f.Has(Trait.Grinder) ? -0.3 : f.Has(Trait.Hothead) || f.Has(Trait.Showman) ? -1.0 : -0.6);
                var c = ContractOf(f.Id);
                if (c != null && c.ShowPurse < Agents.AskingShow(f, IsChampion(f)) * 0.65) ChangeMood(f, f.Has(Trait.Mercenary) ? -0.7 : -0.3);
            }
            TeamBonds();
            PromisesWeek();
            LifeWeek();
        }

        private void PromisesWeek()
        {
            foreach (var pr in Promises.ToList())
            {
                var f = FighterById(pr.FighterId);
                if (f == null || f.Retired || EmployerOf(f)?.IsPlayer != true) { Promises.Remove(pr); continue; }
                bool kept = pr.Kind == "Title" ? f.Fights.Any(x => x.Title && x.Week >= pr.MadeWeek) || IsChampion(f)
                    : pr.Kind == "MainEvent" ? f.Fights.Any(x => x.MainEvent && x.Week >= pr.MadeWeek)
                    : false; // home fights are checked on fight night
                if (kept) KeepPromise(f, pr);
                else if (Week > pr.DeadlineWeek)
                {
                    Promises.Remove(pr);
                    Remember(f, MemoryKind.BrokenPromise, $"the broken promise of {pr.Text}", f.Has(Trait.Loyal) ? -30 : -22);
                    Say($"BROKEN PROMISE: you told {f.FullName} {pr.Text}. It didn't happen, and they're telling everyone.", true);
                    if (f.Has(Trait.Hothead) || f.Has(Trait.Showman))
                    {
                        Player.Reputation = Math.Max(0, Player.Reputation - 1);
                        AddPress(new PressItem
                        {
                            Kind = PressKind.Feature, Mine = true, FighterIds = { f.Id },
                            Headline = $"{f.FullName} rips {Player.Name}: \"They lied to me\"",
                            Body = { $"{f.LastName} went off on a podcast this week: \"They promised me {pr.Text}. Promised. I'm done believing anything they say.\"" },
                        });
                    }
                }
            }
        }

        private void KeepPromise(Fighter f, HeldPromise pr)
        {
            Promises.Remove(pr);
            Remember(f, MemoryKind.KeptPromise, $"keeping the promise of {pr.Text}", f.Has(Trait.Loyal) ? 16 : 12);
            Say($"PROMISE KEPT: {f.FullName} got {pr.Text}, like you said. They won't forget it.", true);
        }

        /// <summary>Carries a development deal's promise into the pro career, with its deadline.</summary>
        private void CarryPromise(Fighter f, Promise promise, Promotion p)
        {
            if (!p.IsPlayer || promise == Promise.None) return;
            int byAge = promise == Promise.TitleShotBy25 ? 25 : 23;
            Promises.Add(new HeldPromise
            {
                FighterId = f.Id, Kind = promise == Promise.TitleShotBy25 ? "Title" : "MainEvent", MadeWeek = Week,
                Text = promise == Promise.TitleShotBy25 ? "a title shot by 25" : "a main event by 23",
                DeadlineWeek = Week + Math.Max(26, (byAge - f.Age + 1) * 52 - (52 - f.WeeksToBirthday)),
            });
        }

        // ------------------------------------------------------------------ fight night

        /// <summary>How a fighter shows up tonight, from temper, mood, shape and the crowd.</summary>
        public FightMind MindFor(Fighter f, Fighter opp, FightNight e, Bout b)
        {
            var m = new FightMind();
            double heat = HeatBetween(f, opp);
            if (f.Has(Trait.Hothead))
            {
                bool angry = heat >= 25 || BondBetween(f, opp) <= -FriendBond;
                m.Aggression += angry ? 12 : 8; m.StrikeDefense -= angry ? 5 : 3; m.FightIQ -= angry ? 4 : 2; m.Pace += 0.08;
                m.Notes.Add(angry ? $"{f.LastName} fought angry against someone they can't stand" : $"{f.LastName}'s temper had them swinging");
            }
            if (f.Has(Trait.Grinder)) { m.Cardio += 3; m.Composure += 2; m.Notes.Add($"{f.LastName} showed up in shape, like always"); }
            if (f.Has(Trait.Showman) && (b.IsMainEvent || b.TitleFight)) { m.Composure += 3; m.Heart += 2; m.Notes.Add($"{f.LastName} loves the big stage"); }
            bool outOfShape = _outOfShape.Remove(f.Id)
                || (f.Has(Trait.PartyAnimal) && new Rng(Hash(f.Id, "shape" + e.Id, e.Week)).Chance(0.2));
            if (outOfShape) { m.Cardio -= 8; m.Notes.Add($"{f.LastName} came in out of shape"); }
            if (EmployerOf(f)?.IsPlayer == true)
            {
                double mood = f.Persona.Morale;
                if (mood < 30) { m.Heart -= 4; m.Composure -= 3; m.Notes.Add($"{f.LastName}'s heart wasn't in it: they're unhappy with you"); }
                else if (mood >= 75) { m.Heart += 2; m.Notes.Add($"{f.LastName} is happy and it showed"); }
            }
            string where = e.RegionId == "" ? PromotionById(e.PromotionId).HomeRegionId : e.RegionId;
            if (f.RegionId == where && opp.RegionId != where)
            {
                m.Composure += 1; m.Heart += f.Has(Trait.Loyal) ? 4 : 1;
                if (f.Has(Trait.Loyal)) m.Notes.Add($"{f.LastName} fought for the home crowd");
            }
            if (f.Persona.ParentSinceWeek >= 0 && Week - f.Persona.ParentSinceWeek <= 26) { m.Heart += 2; m.Notes.Add($"{f.LastName} fought for their new family"); }
            WeightCutMind(f, b, m);
            return m;
        }

        /// <summary>After every pro fight: moods, the career story, friendships tested, promises, and what goes viral.</summary>
        private void PeopleAfterFight(Promotion p, FightNight e, Bout b, Fighter a, Fighter c, double expA, bool wasChampA, bool wasChampC)
        {
            var r = b.Result!;
            var rng = StoryRng("people" + a.Id + c.Id);
            foreach (var (f, i, exp, wasChamp) in new[] { (a, 0, expA, wasChampA), (c, 1, 1 - expA, wasChampC) })
            {
                var opp = i == 0 ? c : a;
                bool won = r.Winner == i, lost = r.Winner == 1 - i;
                string how = HowItEnded(r);
                int pros = f.Record.Wins + f.Record.Losses + f.Record.Draws;

                // Mood.
                if (won) ChangeMood(f, 4 + (r.IsFinish ? 2 : 0) + (b.TitleFight ? 8 : 0));
                else if (lost) ChangeMood(f, f.Has(Trait.Grinder) ? -1 : f.Has(Trait.FrontRunner) ? -5 : -3);
                if (p.IsPlayer)
                {
                    if (b.IsMainEvent) ChangeMood(f, 3);
                    if (b.Segment != CardSegment.MainCard && (f.Hype >= 50 || wasChamp) && !f.Has(Trait.Grinder))
                        Remember(f, MemoryKind.Snub, $"being put on the prelims at {e.Name}", f.Has(Trait.Showman) ? -10 : -6);
                }

                // The career story.
                if (pros == 1) Personas.Add(f, Week, MomentKind.Debut, $"Pro debut at {e.Name}: {(won ? "beat" : lost ? "lost to" : "drew with")} {opp.FullName} {how}.");
                else if (won && f.Record.Wins == 1) Personas.Add(f, Week, MomentKind.FirstWin, $"First pro win: {opp.FullName}, {how}.");
                if (won && r.IsFinish && !f.Persona.Timeline.Any(x => x.Kind == MomentKind.FirstFinish) && f.Fights.Count(x => x.Finish && x.Result == "W") == 1 && pros > 1)
                    Personas.Add(f, Week, MomentKind.FirstFinish, $"First finish in {PromotionById(p.Id).Short}: stopped {opp.LastName} {how}.");
                if (won && exp < 0.3) Personas.Add(f, Week, MomentKind.Upset, $"Upset {opp.FullName} {how} at {e.Name}.", big: true, otherId: opp.Id);
                if (b.TitleFight && won && !wasChamp) Personas.Add(f, Week, MomentKind.TitleWin, $"Won the {p.Name} {b.WeightClass} title from {opp.FullName}, {how}.", big: true, otherId: opp.Id);
                else if (b.TitleFight && won) Personas.Add(f, Week, MomentKind.TitleDefense, $"Defended the {p.Short} {b.WeightClass} title against {opp.FullName}, {how}.", big: true, otherId: opp.Id);
                else if (b.TitleFight && lost && wasChamp) Personas.Add(f, Week, MomentKind.TitleLoss, $"Lost the {p.Short} {b.WeightClass} title to {opp.FullName}, {how}.", big: true, otherId: opp.Id);
                if (lost && (r.Method == FinishMethod.KO || r.Method == FinishMethod.TKO) && f.Hype >= 25)
                    Personas.Add(f, Week, MomentKind.BadLoss, $"Knocked out by {opp.FullName} in round {r.Round} at {e.Name}.", big: f.Hype >= 40, otherId: opp.Id);
                int streak = f.Fights.AsEnumerable().Reverse().TakeWhile(x => x.Result == "W").Count();
                if (won && (streak == 5 || streak == 10)) Personas.Add(f, Week, MomentKind.Streak, $"{streak} straight wins, the last over {opp.LastName}.", big: streak == 10);
                if (b.IsMainEvent && p.IsPlayer && f.Fights.Count(x => x.MainEvent) == 1)
                    Personas.Add(f, Week, MomentKind.Debut, $"First main event: {e.Name}, against {opp.LastName}.");

                // Promises: a home show counts the night they fight on it.
                string where = e.RegionId == "" ? p.HomeRegionId : e.RegionId;
                if (p.IsPlayer)
                    foreach (var pr in Promises.Where(x => x.FighterId == f.Id && x.Kind == "HomeFight" && x.RegionId == where).ToList())
                        KeepPromise(f, pr);
            }

            // Friends who had to fight each other.
            if (AreFriends(a, c))
            {
                AddBond(a, c, r.IsFinish ? -45 : -25, r.IsFinish ? "Friends until one finished the other" : "Used to be friends");
                if (BondBetween(a, c) < 0) AddHeat(a, c, 15);
                if (p.IsPlayer) Say($"{a.LastName} and {c.LastName} were friends before tonight. {(BondBetween(a, c) < 0 ? "They aren't now." : "It's strained.")}", true);
            }
            if (BondBetween(a, c) <= -FriendBond && r.Winner >= 0)
                Personas.Add(r.Winner == 0 ? a : c, Week, MomentKind.Rivalry, $"Settled it with {(r.Winner == 0 ? c : a).LastName}, {HowItEnded(r)}.", big: HeatBetween(a, c) >= 40, otherId: (r.Winner == 0 ? c : a).Id);

            if (r.Winner >= 0) Viral(p, e, b, r.Winner == 0 ? a : c, r.Winner == 0 ? c : a, rng);
        }

        /// <summary>Some finishes and some celebrations end up everywhere.</summary>
        private void Viral(Promotion p, FightNight e, Bout b, Fighter w, Fighter l, Rng rng)
        {
            var r = b.Result!;
            string? what = null;
            double chance = 0;
            string detail = (r.Detail ?? "").ToLowerInvariant();
            if (r.Method == FinishMethod.KO && detail.Contains("head kick")) { chance = 0.6; what = $"head kick knockout of {l.LastName}"; }
            else if (r.Method == FinishMethod.KO && r.Round == 1 && r.TimeInRound <= 45) { chance = 0.55; what = $"{r.TimeInRound}-second knockout of {l.LastName}"; }
            else if (r.IsFinish && r.Round == 1) { chance = 0.2; what = $"first-round finish of {l.LastName}"; }
            else if (r.IsFinish) { chance = 0.06; what = $"finish of {l.LastName}"; }
            if (w.Has(Trait.Showman)) { chance += 0.2; what ??= $"post-fight celebration"; }
            if (what == null || !rng.Chance(Math.Min(0.85, chance))) return;
            w.Persona.ViralMoments++;
            w.Hype = Math.Min(100, w.Hype + 5);
            if (p.IsPlayer) ChangeMood(w, 3);
            string clip = w.Has(Trait.Showman) && rng.Chance(0.5)
                ? $"the {what}, and the way {w.LastName} {w.Persona.Celebration} after it"
                : $"the {what}";
            Personas.Add(w, Week, MomentKind.Viral, $"Went viral: {clip} at {e.Name}.", big: true, otherId: l.Id);
            AddPress(new PressItem
            {
                Kind = PressKind.Feature, Mine = p.IsPlayer, FighterIds = { w.Id, l.Id },
                Headline = $"Everyone is watching {w.FullName}'s {what}",
                Body = { $"The clip of {clip} has millions of views by Monday. \"{w.Persona.Catchphrase}\" is all over the comments." },
            });
            if (p.IsPlayer || Newsworthy(w)) Say($"VIRAL: {w.FullName}'s {what} is everywhere. Hype +5.", p.IsPlayer);
        }

        // ------------------------------------------------------------------ who they are, in words

        /// <summary>A short bio: where they're from, how they fight, who they are, and where the career is.</summary>
        public string Bio(Fighter f)
        {
            var p = f.Persona;
            var parts = new List<string>();
            if (p.Background != "") parts.Add($"{f.FirstName} grew up in {f.Hometown} {p.Background}{(p.HomeGym != "" ? $", and came up at {p.HomeGym}" : "")}.");
            parts.Add($"{Personas.PlainStyle(f)}.");
            var trait = Personas.Personality.FirstOrDefault(f.Has);
            if (Personas.TraitLine(trait) is string line && line != "" && f.Has(trait)) parts.Add(line);
            var big = p.Timeline.LastOrDefault(m => m.Big);
            if (f.Retired) parts.Add($"Retired {f.Record}.");
            else if (IsChampion(f)) parts.Add($"Champion of {EmployerOf(f)?.Name}, {f.Record}.");
            else if (f.Record.Wins + f.Record.Losses > 0) parts.Add($"{f.Record} as a pro{(big != null ? $". Best known for: {Lower(big.Text)}" : ".")}");
            if (parts.Count > 0 && !parts[^1].EndsWith(".")) parts[^1] += ".";
            return string.Join(" ", parts);
        }

        private static string Lower(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

        /// <summary>A big moment from their career that bears on this opponent, or the latest big moment.</summary>
        public Moment? MomentAgainst(Fighter f, Fighter opp) =>
            f.Persona.Timeline.LastOrDefault(m => m.OtherId == opp.Id && m.Week >= 0);

        // ------------------------------------------------------------------ life outside the cage

        private int _lastLifeEvent = -100;
        public const int LifeEventGapWeeks = 8;

        private void LifeWeek()
        {
            var roster = Roster(Player).Where(f => Week - f.Persona.LastLifeEventWeek >= 30).ToList();
            if (roster.Count < 3) return;
            // Life happens, but not all at once: at most one story every few weeks across the roster.
            if (Week - _lastLifeEvent < LifeEventGapWeeks) return;
            var rng = StoryRng("life");
            if (!rng.Chance(0.07)) return;
            var pick = roster[rng.Weighted(roster.Select(f => 1.0 + (f.Has(Trait.Hothead) || f.Has(Trait.PartyAnimal) ? 1.5 : 0) + (f.Has(Trait.Showman) ? 0.8 : 0) + f.Hype / 60.0).ToArray())];
            pick.Persona.LastLifeEventWeek = Week;
            _lastLifeEvent = Week;
            var booked = Upcoming.Where(e => e.Bouts.Any(b => !b.Cancelled && (b.AId == pick.Id || b.BId == pick.Id))).OrderBy(e => e.Week).FirstOrDefault();

            var options = new List<(double w, Action go)>();
            bool babyBoom = Roster(Player).Any(x => x.Persona.ParentSinceWeek >= 0 && Week - x.Persona.ParentSinceWeek < 26);
            // A baby is only a call to make when it clashes with a booked fight; otherwise they just go home for a bit.
            if (pick.Age >= 23 && pick.Persona.ParentSinceWeek < 0) options.Add(((pick.Age >= 27 ? 1.6 : 0.8) * (babyBoom ? 0.2 : 1), () =>
            {
                if (booked != null && booked.Week - Week <= 8) { Decide(BabyDecision(pick)); return; }
                pick.Persona.ParentSinceWeek = Week;
                Personas.Add(pick, Week, MomentKind.LifeEvent, "Became a parent.", big: true);
                Remember(pick, MemoryKind.Respect, "the time off when their baby came", 6);
                pick.UnavailableUntilWeek = Math.Max(pick.UnavailableUntilWeek, Week + 4);
                Say($"LIFE: {pick.FullName} became a parent this week. They're taking a month at home.", true);
            }));
            options.Add((pick.Has(Trait.Hothead) || pick.Has(Trait.PartyAnimal) ? 1.6 : 0.25, () => Decide(LegalDecision(pick))));
            if (pick.RegionId != Player.HomeRegionId) options.Add((pick.Has(Trait.Loyal) ? 2.0 : 0.7, () => Decide(HomeFightDecision(pick))));
            if (pick.Has(Trait.PartyAnimal) && booked != null && booked.Week - Week <= 6) options.Add((2.5, () => Decide(NightOutDecision(pick, booked))));
            if (pick.Has(Trait.Hothead) || pick.Has(Trait.Showman)) options.Add((1.4, () => OnlineBeef(pick, rng)));
            if (pick.Has(Trait.Hothead) && Roster(Player).Count() >= 4) options.Add((0.8, () => GymScuffle(pick, rng)));
            if ((pick.Has(Trait.Hothead) || pick.Has(Trait.Showman)) && pick.Persona.Morale < 30) options.Add((3.0, () => PublicBlast(pick)));
            if (pick.Has(Trait.Loyal) || pick.Has(Trait.Grinder) || pick.Hype >= 40) options.Add((0.8, () => Clinic(pick)));
            var o = options[rng.Weighted(options.Select(x => x.w).ToArray())];
            o.go();
        }

        private Decision BabyDecision(Fighter f)
        {
            return new Decision
            {
                Kind = "Life", Title = $"{f.FullName} is going to be a parent", FighterIds = { f.Id },
                Text = $"{f.FirstName}'s partner is due any day. They'd like six weeks at home. Booked fights would wait.",
                Options = { "Give them six weeks with the family", "Keep them on schedule" }, Default = 0,
                Apply = o =>
                {
                    f.Persona.ParentSinceWeek = Week;
                    Personas.Add(f, Week, MomentKind.LifeEvent, "Became a parent.", big: true);
                    if (o == 1)
                    {
                        ChangeMood(f, f.Has(Trait.Mercenary) || f.Has(Trait.Grinder) ? -2 : -8);
                        return $"{f.LastName} stays on schedule{(f.Has(Trait.Grinder) ? " without a word of complaint" : ", but they won't forget it")}.";
                    }
                    Remember(f, MemoryKind.Respect, "the time off when their baby came", 10);
                    f.UnavailableUntilWeek = Math.Max(f.UnavailableUntilWeek, Week + 6);
                    PullFromCards(f, Week + 6);
                    return $"{f.LastName} goes home to the family. Out six weeks, and very grateful.";
                },
            };
        }

        private Decision LegalDecision(Fighter f)
        {
            var rng = StoryRng("legal" + f.Id);
            string what = f.Has(Trait.Hothead) ? rng.Pick(new[] { "arrested after a fight outside a bar", "charged after a road-rage scuffle", "in trouble for shoving a photographer" })
                : f.Has(Trait.PartyAnimal) ? rng.Pick(new[] { "arrested after a wild night out", "caught speeding at three in the morning", "kicked out of a club and charged" })
                : rng.Pick(new[] { "in a legal fight with a former manager", "named in a lawsuit over an old sponsorship" });
            int lawyers = Agents.RoundMoney(8_000 + f.Hype * 300);
            return new Decision
            {
                Kind = "Life", Big = true, Title = $"{f.FullName} is in trouble", FighterIds = { f.Id },
                Text = $"{f.LastName} was {what}. The story is spreading. How do you handle it?",
                Options = { $"Pay for good lawyers (${lawyers:N0})", "Suspend them for two months", "Say nothing" }, Default = 2,
                Apply = o =>
                {
                    Personas.Add(f, Week, MomentKind.LifeEvent, $"Was {what}.");
                    if (o == 0)
                    {
                        Player.Money -= lawyers;
                        Remember(f, MemoryKind.Respect, "standing by them when they were in trouble", 8);
                        return $"The lawyers sort it out. ${lawyers:N0}, and {f.LastName} owes you one.";
                    }
                    if (o == 1)
                    {
                        Player.Reputation = Math.Min(100, Player.Reputation + 1);
                        f.UnavailableUntilWeek = Math.Max(f.UnavailableUntilWeek, Week + 8);
                        PullFromCards(f, Week + 8);
                        Remember(f, MemoryKind.Snub, "being suspended", f.Has(Trait.Hothead) ? -16 : -10);
                        return $"{f.LastName} is suspended for eight weeks. The press likes it; {f.LastName} doesn't. Reputation +1.";
                    }
                    Player.Reputation = Math.Max(0, Player.Reputation - 2);
                    f.Hype = Math.Min(100, f.Hype + 3);
                    return $"You stay quiet. Some fans love the bad-guy image (hype +3), sponsors don't (reputation -2).";
                },
            };
        }

        private Decision HomeFightDecision(Fighter f)
        {
            var region = Regions.FirstOrDefault(r => r.Id == f.RegionId);
            string country = region?.Country ?? f.Country;
            bool canTravel = Player.Reputation >= AwayShowReputation;
            return new Decision
            {
                Kind = "Life", Title = $"{f.FullName} wants to fight at home", FighterIds = { f.Id },
                Text = $"{f.LastName} wants to fight in front of a home crowd in {country}. Promise them a show there and they'll love you for it, if you deliver."
                       + (canTravel ? "" : $" You need reputation {AwayShowReputation} before you can take a show abroad."),
                Options = { $"Promise a show in {country} within six months", "Not right now" }, Default = 1,
                Apply = o =>
                {
                    if (o == 1)
                    {
                        ChangeMood(f, f.Has(Trait.Loyal) ? -8 : -4);
                        return $"{f.LastName} understands. Sort of.";
                    }
                    Promises.Add(new HeldPromise { FighterId = f.Id, Kind = "HomeFight", Text = $"a fight at home in {country}", MadeWeek = Week, DeadlineWeek = Week + 26, RegionId = f.RegionId });
                    ChangeMood(f, 5);
                    return $"Promise made. Book {f.LastName} on a show in {country} (set the event's region) within 26 weeks.";
                },
            };
        }

        private Decision NightOutDecision(Fighter f, FightNight e)
        {
            int camp = Agents.RoundMoney(4_000 + f.Attributes.Overall * 60);
            return new Decision
            {
                Kind = "Life", Big = true, Title = $"{f.FullName} was out partying", FighterIds = { f.Id }, ExpiresWeek = Math.Min(e.Week, Week + 2),
                Text = $"Photos of {f.LastName} out until sunrise are all over social media, {e.Week - Week} weeks before {e.Name}. Their coach says they're behind on weight and cardio.",
                Options = { $"Fine them and pay for a strict camp (${camp:N0})", "Let it go" }, Default = 1,
                Apply = o =>
                {
                    if (o == 0)
                    {
                        Player.Money -= camp;
                        ChangeMood(f, -4);
                        _outOfShape.Remove(f.Id);
                        return $"{f.LastName} grumbles through a strict camp and makes weight in good shape.";
                    }
                    _outOfShape.Add(f.Id);
                    return $"You let it go. Expect {f.LastName} to be short on gas on fight night.";
                },
            };
        }

        private void OnlineBeef(Fighter f, Rng rng)
        {
            var target = Pros.Where(o => o != f && o.WeightClass == f.WeightClass && !o.Retired && !AreFriends(f, o))
                .OrderByDescending(o => o.Hype + (EmployerOf(o) == EmployerOf(f) ? 10 : 0) + rng.Range(0, 15)).FirstOrDefault();
            if (target == null) return;
            AddHeat(f, target, 20);
            AddBond(f, target, -20, "A beef that started online");
            f.Hype = Math.Min(100, f.Hype + 3);
            target.Hype = Math.Min(100, target.Hype + 2);
            string post = rng.Pick(new[]
            {
                $"\"{target.LastName} is the most overrated fighter in the division and everybody knows it.\"",
                $"\"Saw {target.LastName}'s last fight. I'd have finished them in one.\"",
                $"\"{target.LastName}, you keep ducking me. I see you.\"",
            });
            Personas.Add(f, Week, MomentKind.Rivalry, $"Started a beef online with {target.FullName}.", otherId: target.Id);
            Personas.Add(target, Week, MomentKind.Rivalry, $"Got called out online by {f.FullName}.", otherId: f.Id);
            AddPress(new PressItem
            {
                Kind = PressKind.Callout, Mine = true, FighterIds = { f.Id, target.Id },
                Headline = $"{f.FullName} and {target.FullName} go at it online",
                Body = { $"It started with one post from {f.LastName}: {post} {target.LastName} answered, and it's been going for three days." },
            });
            Say($"BEEF: {f.FullName} picked a fight online with {target.FullName}. Heat +20, and fans want to see it.", true);
        }

        private void GymScuffle(Fighter f, Rng rng)
        {
            var mate = Roster(Player).Where(o => o != f && !AreFriends(f, o)).OrderByDescending(o => (o.CoachId != "" && o.CoachId == f.CoachId ? 10 : 0) + (o.WeightClass == f.WeightClass ? 5 : 0) + rng.Range(0, 6)).FirstOrDefault();
            if (mate == null) return;
            AddBond(f, mate, -45, $"Got into it in training");
            AddHeat(f, mate, 15);
            ChangeMood(f, -2); ChangeMood(mate, -3);
            Personas.Add(f, Week, MomentKind.Rivalry, $"Got into a fight with teammate {mate.FullName} in training.", otherId: mate.Id);
            Personas.Add(mate, Week, MomentKind.Rivalry, $"Got jumped in training by teammate {f.FullName}.", otherId: f.Id);
            Say($"LOCKER ROOM: {f.FullName} and {mate.FullName} had to be pulled apart in training. They won't be sharing a corner any time soon.", true);
        }

        private void PublicBlast(Fighter f)
        {
            Player.Reputation = Math.Max(0, Player.Reputation - 1);
            f.Hype = Math.Min(100, f.Hype + 2);
            var why = MemoriesOf(f, Player).LastOrDefault(m => !m.Good);
            AddPress(new PressItem
            {
                Kind = PressKind.Feature, Mine = true, FighterIds = { f.Id },
                Headline = $"{f.FullName} goes off on {Player.Name}",
                Body = { $"An unhappy {f.LastName} let it all out on a podcast: \"{(why != null ? $"After {why.Text}? " : "")}They don't respect me here. When this contract's done, I'm gone.\"" },
            });
            _unhappy.Add(f.Id);
            Say($"PRESS: {f.FullName} trashed you on a podcast. They're unhappy (reputation -1) and will listen to rival offers when their deal ends.", true);
        }

        private void Clinic(Fighter f)
        {
            Player.Reputation = Math.Min(100, Player.Reputation + 1);
            f.Hype = Math.Min(100, f.Hype + 3);
            string town = f.Hometown.Split(',')[0];
            Personas.Add(f, Week, MomentKind.LifeEvent, $"Ran a free kids' clinic back in {town}.");
            AddPress(new PressItem
            {
                Kind = PressKind.Feature, Mine = true, FighterIds = { f.Id },
                Headline = $"{f.FullName} goes home to give back",
                Body = { $"{f.LastName} spent the week running a free clinic for kids at {f.Persona.HomeGym} in {town}. \"Somebody did this for me once.\"" },
            });
            Say($"GOOD PRESS: {f.FullName} ran a free kids' clinic in {town}. Hype +3, reputation +1.", true);
        }

        /// <summary>Takes a fighter off any of your cards before a week.</summary>
        private void PullFromCards(Fighter f, int untilWeek)
        {
            foreach (var e in Events.Where(x => !x.Done && x.Week < untilWeek && x.PromotionId == Player.Id))
                foreach (var b in e.Bouts.Where(b => b.AId == f.Id || b.BId == f.Id).ToList())
                {
                    e.Bouts.Remove(b);
                    Reorder(e);
                    Say($"{f.FullName} is off {e.Name}. The bout is cancelled.", true);
                }
        }
    }
}
