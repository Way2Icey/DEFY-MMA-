using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Core.Game
{
    public enum ArcKind
    {
        /// <summary>Young, winning, and finishing people.</summary>
        Rising,
        /// <summary>A perfect record worth protecting.</summary>
        Unbeaten,
        /// <summary>Got knocked out. Can they come back?</summary>
        Comeback,
        /// <summary>Holding the belt; each defense is a chapter.</summary>
        Reign,
        /// <summary>Lost the belt and wants it back.</summary>
        Redemption,
        /// <summary>A veteran's last run at it.</summary>
        LastRide,
        /// <summary>Two fighters with bad blood.</summary>
        Grudge,
        /// <summary>Found as a kid in a camp, developed by the promotion.</summary>
        Homegrown,
    }

    /// <summary>A storyline that follows a fighter (or two) across fights.</summary>
    public sealed class Arc
    {
        public int Id { get; set; }
        public ArcKind Kind { get; set; }
        public string FighterId { get; set; } = "";
        /// <summary>The other fighter, for grudges.</summary>
        public string OtherId { get; set; } = "";
        public string Title { get; set; } = "";
        public int StartWeek { get; set; }
        public int EndWeek { get; set; } = -1;
        public bool Active => EndWeek < 0;
        /// <summary>What happened, in order, one line per chapter.</summary>
        public List<string> Chapters { get; set; } = new List<string>();
        /// <summary>How it ended, once it has.</summary>
        public string Ending { get; set; } = "";
        public bool Involves(string id) => FighterId == id || OtherId == id;
    }

    public enum PressKind { Preview, PressConference, Recap, Callout, Feature, WeighIn }

    /// <summary>A generated article or quote.</summary>
    public sealed class PressItem
    {
        public int Id { get; set; }
        public int Week { get; set; }
        public PressKind Kind { get; set; }
        public string Headline { get; set; } = "";
        public List<string> Body { get; set; } = new List<string>();
        public List<string> FighterIds { get; set; } = new List<string>();
        /// <summary>About the player's promotion.</summary>
        public bool Mine { get; set; }
    }

    /// <summary>
    /// Story arcs and the press. Every pro fight is written into a fighter's history, and the
    /// results start, continue or end storylines. The press previews big fights, runs the press
    /// conference, writes up the results and reports callouts. Arcs make fans care more.
    /// </summary>
    public sealed partial class GameWorld
    {
        public List<Arc> Arcs { get; } = new List<Arc>();
        public List<PressItem> Press { get; } = new List<PressItem>();
        /// <summary>Who each fighter has called out, by id.</summary>
        public Dictionary<string, string> Callouts { get; } = new Dictionary<string, string>();

        public IEnumerable<Arc> ArcsOf(Fighter f, bool activeOnly = true) =>
            Arcs.Where(a => a.Involves(f.Id) && (!activeOnly || a.Active));

        private Arc? ActiveArc(Fighter f, ArcKind kind) => Arcs.FirstOrDefault(a => a.Active && a.Kind == kind && a.FighterId == f.Id);

        private Arc? GrudgeArc(Fighter a, Fighter b) =>
            Arcs.FirstOrDefault(x => x.Active && x.Kind == ArcKind.Grudge && x.Involves(a.Id) && x.Involves(b.Id));

        private Rng StoryRng(string key) => new Rng(Hash(key, "story", Week));

        private bool Newsworthy(Fighter f) => EmployerOf(f)?.IsPlayer == true || f.Hype >= 55;

        private Arc StartArc(ArcKind kind, Fighter f, string title, string first, Fighter? other = null)
        {
            var arc = new Arc { Id = Arcs.Count + 1, Kind = kind, FighterId = f.Id, OtherId = other?.Id ?? "", Title = title, StartWeek = Week };
            arc.Chapters.Add(first);
            Arcs.Add(arc);
            if (Newsworthy(f) || (other != null && Newsworthy(other))) Say($"NEW STORY: {title}", EmployerOf(f)?.IsPlayer == true);
            return arc;
        }

        private void Chapter(Arc arc, string text, int hype = 0)
        {
            arc.Chapters.Add(text);
            var f = FighterById(arc.FighterId);
            if (f != null && hype != 0) f.Hype = Math.Max(0, Math.Min(100, f.Hype + hype));
        }

        private void EndArc(Arc arc, string ending, int hype = 0)
        {
            Chapter(arc, ending, hype);
            arc.Ending = ending;
            arc.EndWeek = Week;
            var f = FighterById(arc.FighterId);
            if (f != null && Newsworthy(f)) Say($"STORY ENDS: {arc.Title}{(arc.Title.EndsWith("?") ? "" : ".")} {ending}", EmployerOf(f)?.IsPlayer == true);
        }

        // ------------------------------------------------------------------ after every fight

        /// <summary>Writes the fight into both histories and moves their stories along.</summary>
        private void TellStories(Promotion p, FightNight e, Bout b, Fighter a, Fighter c, double expA, bool wasChampA, bool wasChampC)
        {
            var r = b.Result!;
            // A callout is answered once the fighter fights again, whoever it's against.
            Callouts.Remove(a.Id);
            Callouts.Remove(c.Id);
            foreach (var (f, i, exp, wasChamp) in new[] { (a, 0, expA, wasChampA), (c, 1, 1 - expA, wasChampC) })
            {
                var opp = i == 0 ? c : a;
                bool won = r.Winner == i, lost = r.Winner == 1 - i;
                f.Fights.Add(new ProFight
                {
                    Week = Week, OpponentId = opp.Id, OpponentName = opp.FullName, OppOverall = opp.Attributes.Overall,
                    Result = won ? "W" : lost ? "L" : "D", Method = r.MethodText, Round = r.Round,
                    Event = e.Name, Title = b.TitleFight, Finish = r.IsFinish, Upset = won && exp < 0.3, MainEvent = b.IsMainEvent,
                });
            }

            var winner = r.Winner < 0 ? null : r.Winner == 0 ? a : c;
            var loser = r.Winner < 0 ? null : r.Winner == 0 ? c : a;
            double expW = winner == a ? expA : 1 - expA;
            string how = HowItEnded(r);

            if (winner != null && loser != null)
            {
                if (expW < 0.3)
                {
                    winner.Hype = Math.Min(100, winner.Hype + 8);
                    if (Newsworthy(winner) || Newsworthy(loser)) Say($"UPSET: {winner.FullName} beats {loser.FullName} {how}.", p.IsPlayer);
                }
                WinnerStories(p, b, winner, loser, how, wasChamp: winner == a ? wasChampA : wasChampC);
                LoserStories(p, b, loser, winner, r, how, wasChamp: loser == a ? wasChampA : wasChampC);
                Callout(p, winner, loser, r);
            }
            GrudgeStory(a, c, winner, how);
            foreach (var f in new[] { a, c })
            {
                if (f.Age >= 35 && f.Hype >= 30 && ActiveArc(f, ArcKind.LastRide) == null && !ArcsOf(f, false).Any(x => x.Kind == ArcKind.LastRide))
                    StartArc(ArcKind.LastRide, f, $"{f.FullName}'s last run", $"At {f.Age}, {f.LastName} says there's one more run left in them.");
                var hg = ActiveArc(f, ArcKind.Homegrown);
                if (f.HomegrownBy != "" && hg == null && f.Fights.Count == 1)
                    StartArc(ArcKind.Homegrown, f, $"{f.FullName}: from camp kid to pro", $"{f.LastName} makes their pro debut for {PromotionById(f.HomegrownBy).Name}, the promotion that found them as a kid. {(f == winner ? "A winning start" : f == loser ? "A losing start" : "A draw to start")}, {how}.");
            }
        }

        private void WinnerStories(Promotion p, Bout b, Fighter w, Fighter l, string how, bool wasChamp)
        {
            var comeback = ActiveArc(w, ArcKind.Comeback);
            if (comeback != null) EndArc(comeback, $"{w.LastName} is back, beating {l.FullName} {how}.", 6);

            var unbeaten = ActiveArc(w, ArcKind.Unbeaten);
            if (unbeaten != null) Chapter(unbeaten, $"{w.Record}: past {l.LastName} {how}.", 2);
            else if (w.Record.Losses == 0 && w.Record.Draws == 0 && w.Record.Wins >= 6)
                StartArc(ArcKind.Unbeaten, w, $"{w.FullName} is {w.Record}", $"{w.LastName} stays perfect, beating {l.LastName} {how}.");

            var rising = ActiveArc(w, ArcKind.Rising);
            int streak = w.Fights.AsEnumerable().Reverse().TakeWhile(x => x.Result == "W").Count();
            if (rising != null) Chapter(rising, $"Win {streak} in a row: {l.LastName}, {how}.", 3);
            else if (w.Age <= 24 && streak >= 3 && w.Fights.Skip(w.Fights.Count - 3).Count(x => x.Finish) >= 2)
                StartArc(ArcKind.Rising, w, $"{w.FullName}, the next big thing?", $"Only {w.Age}, {w.LastName} has won {streak} straight, most of them early.");
            if (rising != null && w.Age > 27) EndArc(rising, $"{w.LastName} isn't a prospect anymore. They're a contender.");

            var hg = ActiveArc(w, ArcKind.Homegrown);
            if (hg != null && w.Record.Wins == 1) Chapter(hg, $"First pro win: {l.FullName}, {how}.", 3);

            if (!b.TitleFight) return;
            var reign = ActiveArc(w, ArcKind.Reign);
            if (wasChamp && reign == null)
                reign = StartArc(ArcKind.Reign, w, $"The {w.LastName} era at {b.WeightClass}", $"{w.LastName} came in as the {p.Name} {b.WeightClass} champion.");
            if (wasChamp)
            {
                int defenses = reign.Chapters.Count;
                Chapter(reign, $"Defense {defenses}: {l.FullName}, {how}.", 3);
            }
            else if (!wasChamp)
            {
                var red = ActiveArc(w, ArcKind.Redemption);
                if (red != null) EndArc(red, $"{w.LastName} gets the belt back, beating {l.FullName} {how}.", 10);
                if (hg != null) Chapter(hg, $"The camp kid is a champion: {w.LastName} wins the {p.Name} {b.WeightClass} title.", 5);
                StartArc(ArcKind.Reign, w, $"The {w.LastName} era at {b.WeightClass}", $"{w.LastName} wins the {p.Name} {b.WeightClass} title, beating {l.FullName} {how}.");
            }
        }

        private void LoserStories(Promotion p, Bout b, Fighter l, Fighter w, FightResult r, string how, bool wasChamp)
        {
            var unbeaten = ActiveArc(l, ArcKind.Unbeaten);
            if (unbeaten != null)
            {
                EndArc(unbeaten, $"The perfect record is gone. {w.FullName} beat {l.LastName} {how}.", -5);
                w.Hype = Math.Min(100, w.Hype + 6);
            }
            var rising = ActiveArc(l, ArcKind.Rising);
            if (rising != null) EndArc(rising, $"A reality check: {w.FullName} beat {l.LastName} {how}.", -3);

            var comeback = ActiveArc(l, ArcKind.Comeback);
            if (comeback != null) EndArc(comeback, $"No comeback. {w.LastName} beat {l.LastName} {how}, and people are asking if it's over.", -5);
            else if ((r.Method == FinishMethod.KO || r.Method == FinishMethod.TKO) && l.Hype >= 20)
                StartArc(ArcKind.Comeback, l, $"Can {l.FullName} come back?", $"{w.FullName} put {l.LastName} away {how}.");

            var last = ActiveArc(l, ArcKind.LastRide);
            if (last != null && l.Fights.Count >= 2 && l.Fights[^2].Result == "L")
                EndArc(last, $"Two losses in a row. {l.LastName}'s corner is talking about retirement.");

            var red = ActiveArc(l, ArcKind.Redemption);
            if (red != null)
            {
                Chapter(red, $"Another setback: {w.FullName}, {how}.", -2);
                if (red.Chapters.Count >= 4) EndArc(red, "The road back to the belt has gone cold.");
            }

            if (b.TitleFight && wasChamp)
            {
                var reign = ActiveArc(l, ArcKind.Reign);
                if (reign != null) EndArc(reign, $"The reign is over after {reign.Chapters.Count - 1} defenses. {w.FullName} took the belt {how}.");
                StartArc(ArcKind.Redemption, l, $"{l.FullName} wants the belt back", $"{l.LastName} lost the {b.WeightClass} title to {w.FullName}.");
            }
        }

        private void GrudgeStory(Fighter a, Fighter c, Fighter? winner, string how)
        {
            var g = GrudgeArc(a, c);
            int met = a.Fights.Count(x => x.OpponentId == c.Id);
            string result = winner == null ? $"a draw, {how}" : $"{winner.LastName} wins {how}";
            if (g != null)
            {
                Chapter(g, $"Fight {met}: {result}.", 4);
                var other = FighterById(g.OtherId == a.Id ? g.FighterId : g.OtherId);
                if (other != null) other.Hype = Math.Min(100, other.Hype + 4);
                if (met >= 3)
                {
                    int aw = a.Fights.Count(x => x.OpponentId == c.Id && x.Result == "W");
                    int cw = c.Fights.Count(x => x.OpponentId == a.Id && x.Result == "W");
                    EndArc(g, aw == cw ? "After all that, nothing is settled." : $"{(aw > cw ? a : c).LastName} wins the rivalry, {Math.Max(aw, cw)} to {Math.Min(aw, cw)}.");
                }
            }
            else if (HeatBetween(a, c) >= 30 && met < 3)
                StartArc(ArcKind.Grudge, a, $"{a.LastName} vs {c.LastName}: bad blood", $"Fight {met}: {result}, and neither side is happy about it.", c);
        }

        private static string HowItEnded(FightResult r)
        {
            switch (r.Method)
            {
                case FinishMethod.KO: return $"by knockout in round {r.Round}";
                case FinishMethod.TKO: return $"by TKO in round {r.Round}";
                case FinishMethod.Submission: return $"by {(string.IsNullOrEmpty(r.Detail) ? "submission" : r.Detail.ToLowerInvariant())} in round {r.Round}";
                case FinishMethod.Draw: return "on the cards";
                default: return $"by {r.Decision.ToString().ToLowerInvariant()} decision";
            }
        }

        // ------------------------------------------------------------------ callouts

        private void Callout(Promotion p, Fighter w, Fighter l, FightResult r)
        {
            var rng = StoryRng(w.Id + l.Id);
            double chance = (r.IsFinish ? 0.35 : 0.1) + (w.Has(Trait.Showman) ? 0.45 : 0) + (w.Hype >= 50 ? 0.15 : 0)
                            + (w.Has(Trait.Hothead) ? 0.25 : 0) - (w.Has(Trait.Grinder) ? 0.3 : 0);
            if (!rng.Chance(Math.Max(0.03, Math.Min(0.95, chance)))) return;
            var ranks = Rankings(p, w.WeightClass);
            int rank = ranks.IndexOf(w);
            Fighter? target = null;
            if (p.Champions.TryGetValue(w.WeightClass, out var cid) && cid != w.Id && rank >= 0 && rank <= 4) target = FighterById(cid);
            // Hotheads go after whoever they can't stand.
            if (target == null && w.Has(Trait.Hothead)) target = Enemies(w).Select(x => x.f).FirstOrDefault(o => o != l && o.WeightClass == w.WeightClass && EmployerOf(o) == p);
            target ??= ranks.Where(o => o != w && o != l && o.Hype >= w.Hype - 5 && !AreFriends(w, o)).OrderByDescending(o => o.Hype).FirstOrDefault();
            if (target == null) return;

            Callouts[w.Id] = target.Id;
            AddHeat(w, target, 10);
            w.Hype = Math.Min(100, w.Hype + 2);
            string T = target.LastName;
            var history = MomentAgainst(w, target);
            string quote = w.Has(Trait.Showman)
                ? rng.Pick(new[] { $"\"{T}! I know you're watching. You're next, and you know it.\"", $"\"Where's {T}? Get them in here. I'll do that again on them.\"", $"\"{T}, stop hiding. Sign the contract.\"" })
                : w.Has(Trait.Hothead)
                    ? rng.Pick(new[] { $"\"{T}! You've been running your mouth. Get in here and say it to my face.\"", $"\"I'm coming for you, {T}. This is personal now.\"", $"\"{T}, I don't like you. Sign the contract.\"" })
                : IsChampion(target)
                    ? $"\"I want {T} and that belt. I've earned it.\""
                    : $"\"{T}. That's the fight I want next.\"";
            // They bring up their history with the target, and their catchphrase.
            if (history != null)
                quote = quote.TrimEnd('"') + (history.Kind == MomentKind.BadLoss || (history.Kind == MomentKind.TitleLoss) ? $" You got me once. I remember every second of it.\"" : $" I've beaten you before and I'll do it again.\"");
            if ((w.Has(Trait.Showman) || w.Hype >= 50) && rng.Chance(0.6)) quote += $" Then, to the camera: \"{w.Persona.Catchphrase}\"";
            AddPress(new PressItem
            {
                Kind = PressKind.Callout, Mine = p.IsPlayer, FighterIds = { w.Id, target.Id },
                Headline = $"{w.FullName} calls out {target.FullName}",
                Body = { $"Still in the cage after beating {l.FullName}, {w.LastName} grabbed the mic: {quote}" },
            });
            if (p.IsPlayer) Say($"CALLOUT: {w.FullName} wants {target.FullName} next.", true);
        }

        // ------------------------------------------------------------------ fight week press

        /// <summary>Runs the press for cards a week out: a preview and a press conference.</summary>
        private void FightWeekPress()
        {
            foreach (var e in Events.Where(x => !x.Done && x.Week == Week + 1 && x.Bouts.Count > 0))
            {
                var p = PromotionById(e.PromotionId);
                var main = e.Bouts[0];
                if (!p.IsPlayer && !main.TitleFight) continue;
                var a = FighterById(main.AId)!;
                var c = FighterById(main.BId)!;
                Preview(p, e, main, a, c);
                if (p.IsPlayer || a.Hype + c.Hype >= 110) PressConference(p, e, main, a, c);
            }
        }

        /// <summary>Betting odds from ratings, as American moneylines.</summary>
        public (string a, string b) Odds(Fighter a, Fighter b)
        {
            double pa = 1 / (1 + Math.Pow(10, (b.Elo - a.Elo) / 400));
            pa = Math.Max(0.05, Math.Min(0.95, pa));
            string Line(double q) => q >= 0.5 ? $"-{Round5(q / (1 - q) * 100)}" : $"+{Round5((1 - q) / q * 100)}";
            return (Line(pa), Line(1 - pa));
        }

        private static int Round5(double v) => (int)(Math.Round(v / 5) * 5);

        private void Preview(Promotion p, FightNight e, Bout b, Fighter a, Fighter c)
        {
            var ranks = Rankings(p, b.WeightClass);
            string Who(Fighter f)
            {
                int r = ranks.IndexOf(f);
                string tag = IsChampion(f) ? "the champion" : r >= 0 && r < 10 ? $"ranked #{r + 1}" : "unranked";
                return $"{f.FullName} ({f.Record}, {tag})";
            }
            var (oa, oc) = Odds(a, c);
            var fans = Fans(a, c, b.TitleFight);
            var item = new PressItem
            {
                Kind = PressKind.Preview, Mine = p.IsPlayer, FighterIds = { a.Id, c.Id },
                Headline = b.TitleFight ? $"Preview: {a.LastName} vs {c.LastName} for the {p.Name} {b.WeightClass} title" : $"Preview: {a.LastName} vs {c.LastName} headlines {e.Name}",
            };
            item.Body.Add($"{Who(a)} meets {Who(c)} next week at a {e.Venue.Name.ToLowerInvariant()}. The books have {a.LastName} at {oa} and {c.LastName} at {oc}.");
            item.Body.Add(Matchup(a, c));
            item.Body.Add($"{a.LastName}: {Lower(Personas.PlainStyle(a))}. {c.LastName}: {Lower(Personas.PlainStyle(c))}.");
            if (AreFriends(a, c)) item.Body.Add($"Awkward one: {a.LastName} and {c.LastName} are friends. {BondReason(a, c)}.");
            else if (BondBetween(a, c) <= -FriendBond) item.Body.Add($"These two can't stand each other. {BondReason(a, c)}.");
            foreach (var f in new[] { a, c })
            {
                var big = f.Persona.Timeline.LastOrDefault(m => m.Big && m.Week >= 0);
                if (big != null) item.Body.Add($"{f.LastName}'s biggest moment so far: {Lower(big.Text)}");
            }
            item.Body.Add($"Walkouts: {a.LastName} to {a.Persona.WalkoutSong}, {c.LastName} to {c.Persona.WalkoutSong}.");
            var before = a.Fights.Where(x => x.OpponentId == c.Id).ToList();
            if (before.Count > 0)
            {
                int aw = before.Count(x => x.Result == "W"), cw = before.Count(x => x.Result == "L");
                item.Body.Add(before.Count == 1
                    ? $"It's a rematch. {(aw == 1 ? a.LastName : cw == 1 ? c.LastName : "Nobody")} won the first one, {before[0].Method.ToLowerInvariant()}."
                    : $"Fight number {before.Count + 1} between them. " + (aw == cw ? $"They're {aw}-{cw}." : $"{(aw > cw ? a : c).LastName} leads {Math.Max(aw, cw)} to {Math.Min(aw, cw)}."));
            }
            var told = new HashSet<int>();
            foreach (var f in new[] { a, c })
            {
                var arc = ArcsOf(f).OrderByDescending(x => x.StartWeek).FirstOrDefault();
                if (arc != null && told.Add(arc.Id)) item.Body.Add($"The story: {arc.Title}{(arc.Title.EndsWith("?") ? "" : ".")} {arc.Chapters.Last()}");
                var lastFight = f.Fights.LastOrDefault();
                if (lastFight != null && lastFight.OpponentId != (f == a ? c : a).Id) item.Body.Add($"{f.LastName} last fought {lastFight.OpponentName} and {(lastFight.Result == "W" ? "won" : lastFight.Result == "L" ? "lost" : "drew")}, {lastFight.Method.ToLowerInvariant()}.");
            }
            item.Body.Add($"Fan interest: {fans.Score} of 100, {fans.Label.ToLowerInvariant()}{(fans.Reasons.Count > 0 ? $" ({string.Join(", ", fans.Reasons).ToLowerInvariant()})" : "")}.");
            AddPress(item);
        }

        private static string Matchup(Fighter a, Fighter c)
        {
            int sa = a.Attributes.StrikingOverall, sc = c.Attributes.StrikingOverall;
            int ga = a.Attributes.GrapplingOverall, gc = c.Attributes.GrapplingOverall;
            if (sa - sc >= 6 && gc - ga >= 6) return $"It's a classic clash: {a.LastName} wants to keep it standing, {c.LastName} wants it on the mat.";
            if (sc - sa >= 6 && ga - gc >= 6) return $"It's a classic clash: {c.LastName} wants to keep it standing, {a.LastName} wants it on the mat.";
            if (a.Attributes.Power >= 75 && c.Attributes.Power >= 75) return "Both of them can end it with one shot. Don't blink.";
            var better = a.Attributes.Overall >= c.Attributes.Overall ? a : c;
            var other = better == a ? c : a;
            if (better.Attributes.Overall - other.Attributes.Overall >= 6) return $"On paper {better.LastName} is better everywhere. {other.LastName} needs something special.";
            if (Math.Abs(a.Attributes.Cardio - c.Attributes.Cardio) >= 15) { var f = a.Attributes.Cardio > c.Attributes.Cardio ? a : c; return $"Watch the gas tanks: {f.LastName} will want this to go long."; }
            return "Hard to split them. This could go either way.";
        }

        private void PressConference(Promotion p, FightNight e, Bout b, Fighter a, Fighter c)
        {
            var item = new PressItem
            {
                Kind = PressKind.PressConference, Mine = p.IsPlayer, FighterIds = { a.Id, c.Id },
                Headline = $"{e.Name} press conference: {a.LastName} and {c.LastName} face off",
            };
            bool heated = false;
            string prev = "";
            foreach (var (f, o) in new[] { (a, c), (c, a) })
            {
                string q = Quote(f, o, b, StoryRng(e.Name + f.Id));
                // Two fighters shouldn't say the same thing; try other takes, then fall back to a plain one.
                for (int k = 1; k < 6 && q.Replace(o.LastName, "") == prev.Replace(f.LastName, ""); k++) q = Quote(f, o, b, StoryRng(e.Name + f.Id + k));
                if (q.Replace(o.LastName, "") == prev.Replace(f.LastName, "")) q = $"\"I'm not here to talk about {o.LastName}. I'm here to fight.\"";
                prev = q;
                if (f.Has(Trait.Showman) || f.Has(Trait.Hothead)) heated = true;
                item.Body.Add($"{f.LastName}: {q}");
            }
            if (heated)
            {
                AddHeat(a, c, 5);
                a.Hype = Math.Min(100, a.Hype + 2);
                c.Hype = Math.Min(100, c.Hype + 2);
                item.Body.Add(StoryRng(e.Name).Pick(new[] { "Security had to step in at the face-off.", "The face-off got heated and both teams had to be separated.", "A shove at the face-off has fans buzzing." }));
                var hot = a.Has(Trait.Hothead) ? a : c.Has(Trait.Hothead) ? c : null;
                if (hot != null && StoryRng(e.Name + "shove").Chance(0.4))
                {
                    var other = hot == a ? c : a;
                    AddHeat(a, c, 6);
                    hot.Hype = Math.Min(100, hot.Hype + 3);
                    hot.Persona.ViralMoments++;
                    Personas.Add(hot, Week, MomentKind.Viral, $"Shoved {other.FullName} at the {e.Name} face-off. The clip went everywhere.", big: true, otherId: other.Id);
                    item.Body.Add($"{hot.LastName} shoved {other.LastName} at the face-off, and the clip has gone viral.");
                }
                if (p.IsPlayer) Say($"PRESS: the {e.Name} face-off got heated. {a.LastName} vs {c.LastName} is the talk of the week.", true);
            }
            AddPress(item);
        }

        private string Quote(Fighter f, Fighter o, Bout b, Rng rng)
        {
            string O = o.LastName;
            var grudge = GrudgeArc(f, o);
            if (f.Has(Trait.Showman))
                return rng.Pick(new[]
                {
                    $"\"{O} has been running from me for months. Saturday there's nowhere to run.\"",
                    $"\"Look at {O}. Already sweating. I'm going to finish this early and go to dinner.\"",
                    $"\"Nobody bought a ticket to watch {O}. They're coming to see me.\"",
                    grudge != null ? $"\"Last time was a fluke and everybody knows it. This time I end it.\"" : $"\"I'm the best thing that ever happened to {O}'s career. Biggest payday they'll ever get.\"",
                });
            if (f.Has(Trait.Hothead))
                return rng.Pick(new[]
                {
                    $"\"{O} keeps talking. Saturday I shut them up for good.\"",
                    $"\"Don't put me next to {O} again. I won't be responsible for what happens.\"",
                    grudge != null || BondBetween(f, o) <= -FriendBond ? $"\"I don't want to win. I want to hurt {O}.\"" : $"\"Look at me when I'm talking to you, {O}.\"",
                });
            var past = MomentAgainst(f, o);
            if (past != null && rng.Chance(0.6))
            {
                if (past.Kind == MomentKind.BadLoss) return $"\"{O} knocked me out once. I've thought about it every day since.\"";
                if (past.Kind == MomentKind.TitleLoss) return $"\"{O} has my belt. I'm here to take it back.\"";
                if (past.Kind == MomentKind.Upset || past.Kind == MomentKind.TitleWin) return $"\"Nobody gave me a chance against {O} last time either. Remember how that went?\"";
            }
            if (f.Has(Trait.Grinder)) return rng.Pick(new[] { "\"I don't do trash talk. I did the work. That's all I've got.\"", "\"Same as always. Train, fight, go home.\"" });
            if (f.Persona.ParentSinceWeek >= 0 && Week - f.Persona.ParentSinceWeek <= 26) return "\"First fight since my kid was born. That's a different kind of motivation.\"";
            if (EmployerOf(f)?.IsPlayer == true && f.Persona.Morale < 30) return rng.Pick(new[] { "\"Honestly? I'm here to finish my contract.\"", "\"Ask the promotion how I'm feeling. Actually, don't.\"" });
            if (IsChampion(f)) return rng.Pick(new[] { "\"This is my belt. People forget that. I'll remind them.\"", $"\"{O} is a good fighter. Good isn't enough.\"" });
            if (ActiveArc(f, ArcKind.Comeback) != null) return "\"People wrote me off after the last one. I heard all of it. Saturday I answer.\"";
            if (ActiveArc(f, ArcKind.Redemption) != null) return "\"That belt is coming back home. I've thought about nothing else.\"";
            if (ActiveArc(f, ArcKind.LastRide) != null) return "\"I know how old I am. I also know I've got one more great night left.\"";
            if (grudge != null) return rng.Pick(new[]
            {
                $"\"I don't like {O}. I'm not going to pretend I do.\"",
                $"\"{O} knows what they did. Saturday we settle it.\"",
                "\"I've been waiting for this one. Don't ask me to shake hands.\"",
            });
            if (f.Has(Trait.Clutch)) return "\"The bigger the night, the better I fight. Ask anyone I've beaten.\"";
            if (f.Has(Trait.FrontRunner)) return "\"I've got a plan. I'm not going to do anything stupid in there.\"";
            if (f.Has(Trait.Mercenary)) return "\"Win this and the next contract has a lot more zeros on it. That's motivation.\"";
            if (f.Has(Trait.Loyal)) return $"\"I'm doing this for {(LoyalTo(f).StartsWith("Coach") ? "my coach" : f.Persona.HomeGym)} and everyone back home who believed in me.\"";
            if (f.Has(Trait.PartyAnimal)) return "\"Win or lose, I'm having the party of my life Saturday night. Win, though.\"";
            if (f.HomegrownBy != "") return "\"I've been coming to these fights since I was a kid. Now it's my name on the poster.\"";
            var last = f.Fights.LastOrDefault();
            var met = f.Fights.LastOrDefault(x => x.OpponentId == o.Id);
            double exp = 1 / (1 + Math.Pow(10, (o.Elo - f.Elo) / 400));
            var lines = new List<string> { $"\"I respect {O}. I'm still going to beat them.\"", "\"Training went great. I'm ready.\"", "\"No predictions. Just watch.\"" };
            if (met != null) lines.Add(met.Result == "W" ? $"\"I beat {O} once. Nothing's changed.\"" : $"\"{O} got me last time. I've watched that tape a hundred times.\"");
            if (last != null && last.Result == "L") lines.Add("\"I didn't like how my last fight went. I fixed it.\"");
            if (f.Fights.Count >= 3 && f.Fights.Skip(f.Fights.Count - 3).All(x => x.Result == "W")) lines.Add("\"I'm on a run right now and I don't see anyone stopping it.\"");
            if (exp < 0.35) lines.Add("\"Everybody's picking against me. Good. Keep doing it.\"");
            if (exp > 0.7) lines.Add($"\"I'm not overlooking {O}. That's how favorites get knocked out.\"");
            if (b.TitleFight && !IsChampion(f)) lines.Add("\"I've wanted this belt since I was a kid. I'm not leaving without it.\"");
            if (f.Attributes.Power >= 75) lines.Add($"\"I hit harder than anyone {O} has ever been in there with.\"");
            if (f.Attributes.GrapplingOverall >= f.Attributes.StrikingOverall + 10) lines.Add($"\"{O} knows where this is going. Everyone does. Stopping it is the problem.\"");
            return rng.Pick(lines.Skip(lines.Count > 3 ? 3 : 0).ToArray());
        }

        // ------------------------------------------------------------------ results

        private void Recap(Promotion p, FightNight e)
        {
            foreach (var b in e.Bouts.Where(x => x.Result != null && (x.IsMainEvent || x.TitleFight)))
            {
                if (!p.IsPlayer && !b.TitleFight) continue;
                var a = FighterById(b.AId)!;
                var c = FighterById(b.BId)!;
                var r = b.Result!;
                var w = r.Winner < 0 ? null : r.Winner == 0 ? a : c;
                var l = w == null ? null : w == a ? c : a;
                var wf = w?.Fights.LastOrDefault();
                string headline;
                if (w == null) headline = $"{a.LastName} and {c.LastName} fight to a draw. Nobody's going home happy";
                else if (wf!.Upset) headline = $"UPSET: {w.FullName} stuns {l!.FullName}";
                else if (b.TitleFight && ActiveArc(w, ArcKind.Reign)?.Chapters.Count == 1) headline = $"AND NEW: {w.FullName} takes the {b.WeightClass} title from {l!.LastName}";
                else if (b.TitleFight) headline = $"{w.FullName} defends against {l!.LastName}";
                else if (r.Method == FinishMethod.KO && r.Round == 1) headline = $"{w.LastName} needs {r.Time} to flatten {l!.LastName}";
                else if (r.Method == FinishMethod.Submission) headline = $"{w.LastName} taps {l!.LastName} in round {r.Round}";
                else if (r.Decision == DecisionType.Split) headline = $"{w.LastName} edges {l!.LastName} in a split decision people will argue about for weeks";
                else headline = $"{w.LastName} beats {l!.LastName} {HowItEnded(r)}";

                var item = new PressItem { Kind = PressKind.Recap, Mine = p.IsPlayer, Week = Week, FighterIds = { a.Id, c.Id }, Headline = $"{e.Name}: {headline}" };
                var t = r.Totals;
                item.Body.Add($"{(w == null ? "It was scored a draw" : $"{w.FullName} beat {l!.FullName} {HowItEnded(r)}")}{(r.IsFinish ? $" at {r.Time}" : "")}. Significant strikes: {a.LastName} {t[0].SigLanded}, {c.LastName} {t[1].SigLanded}." +
                              (t[0].Knockdowns + t[1].Knockdowns > 0 ? $" Knockdowns: {t[0].Knockdowns} to {t[1].Knockdowns}." : "") +
                              (t[0].Takedowns + t[1].Takedowns > 0 ? $" Takedowns: {t[0].Takedowns} to {t[1].Takedowns}." : ""));
                foreach (var f in new[] { w ?? a, l ?? c })
                    foreach (var arc in Arcs.Where(x => x.Involves(f.Id) && (x.Active || x.EndWeek == Week) && x.Chapters.Count > 0 && (x.Kind != ArcKind.Grudge || f == (w ?? a))))
                        item.Body.Add($"{arc.Title}: {arc.Chapters.Last()}");
                if (w != null && w.Persona.Celebration != "") item.Body.Add($"{w.LastName} {w.Persona.Celebration}{(w.Has(Trait.Showman) || w.Hype >= 50 ? $", then gives the crowd the line they came for: \"{w.Persona.Catchphrase}\"" : "")}.");
                if (w != null && Callouts.TryGetValue(w.Id, out var tid)) item.Body.Add($"Afterward, {w.LastName} called out {FighterById(tid)!.FullName}.");
                AddPress(item);
            }
        }

        private void AddPress(PressItem item)
        {
            item.Id = Press.Count + 1;
            if (item.Week == 0) item.Week = Week;
            Press.Add(item);
        }

        // ------------------------------------------------------------------ what stories do to demand

        /// <summary>Extra fan interest from the stories around a matchup.</summary>
        private double StoryInterest(Fighter a, Fighter b, List<string> reasons)
        {
            double s = 0;
            if (GrudgeArc(a, b) is Arc g) { s += 10; reasons.Add($"Grudge match, part {g.Chapters.Count + 1}"); }
            if ((Callouts.TryGetValue(a.Id, out var ca) && ca == b.Id) || (Callouts.TryGetValue(b.Id, out var cb) && cb == a.Id))
            { s += 6; reasons.Add("Callout"); }
            foreach (var f in new[] { a, b })
                foreach (var arc in ArcsOf(f).Where(x => x.Kind != ArcKind.Grudge && x.Kind != ArcKind.Unbeaten))
                {
                    switch (arc.Kind)
                    {
                        case ArcKind.Rising: s += 5; reasons.Add($"{f.LastName} is on the rise"); break;
                        case ArcKind.Comeback: s += 5; reasons.Add($"{f.LastName}'s comeback"); break;
                        case ArcKind.Reign: if (arc.Chapters.Count >= 3) { s += 5; reasons.Add($"{f.LastName}'s reign"); } break;
                        case ArcKind.Redemption: s += 5; reasons.Add($"{f.LastName} wants the belt back"); break;
                        case ArcKind.LastRide: s += 4; reasons.Add($"{f.LastName}'s last run"); break;
                        case ArcKind.Homegrown: s += 3; reasons.Add($"{f.LastName} is homegrown"); break;
                    }
                }
            return Math.Min(20, s);
        }
    }
}
