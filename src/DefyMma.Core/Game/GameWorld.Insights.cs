using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>One line of a fight breakdown: what a choice did, and whether it worked.</summary>
    public sealed class Insight
    {
        /// <summary>"Plan", "Corner", "Coach" or "Mind" (how they showed up: temper, mood, shape).</summary>
        public string Kind { get; set; } = "";
        /// <summary>0 or 1: whose choice it was.</summary>
        public int Side { get; set; }
        public string Text { get; set; } = "";
        /// <summary>+1 it worked, -1 it backfired, 0 no clear effect.</summary>
        public int Verdict { get; set; }
    }

    /// <summary>
    /// Turns a finished bout into a short, plain-English breakdown of what the game plans, the
    /// corners and the coaches actually did, from the fight's own numbers. Reads results only; it
    /// never changes them.
    /// </summary>
    public sealed partial class GameWorld
    {
        public List<Insight> Insights(Bout b)
        {
            var list = new List<Insight>();
            var r = b.Result;
            if (r == null) return list;
            var fs = new[] { FighterById(b.AId)!, FighterById(b.BId)! };
            var plans = new[] { b.PlanA, b.PlanB };
            var corners = new[] { b.CornerA, b.CornerB };
            var rounds = new[] { b.RoundsA, b.RoundsB };
            for (int i = 0; i < 2; i++)
            {
                var me = fs[i]; var opp = fs[1 - i];
                var t = r.Totals[i]; var o = r.Totals[1 - i];
                bool won = r.Winner == i, lost = r.Winner == 1 - i;
                list.Add(PlanInsight(i, me, plans[i], t, o, won, lost, r));
                var corner = CornerInsight(i, me, corners[i], b.Log, rounds[i], rounds[1 - i], won, lost, r);
                if (corner != null) list.Add(corner);
                var coach = CoachInsight(i, me);
                if (coach != null) list.Add(coach);
                int form = r.Form != null && r.Form.Length == 2 ? r.Form[i] : 0;
                if (form >= 8) list.Add(new Insight { Kind = "Mind", Side = i, Text = $"{me.LastName} was razor sharp tonight, fighting well above their ratings", Verdict = 1 });
                else if (form <= -8) list.Add(new Insight { Kind = "Mind", Side = i, Text = $"{me.LastName} looked flat tonight, a step behind their usual level", Verdict = -1 });
                var mind = i == 0 ? b.MindA : b.MindB;
                if (mind != null && mind.Notes.Count > 0)
                {
                    int good = mind.Heart + mind.Composure + mind.Cardio, bad = -Math.Min(0, mind.Heart) - Math.Min(0, mind.Composure) - Math.Min(0, mind.Cardio);
                    list.Add(new Insight { Kind = "Mind", Side = i, Text = string.Join(". ", mind.Notes) + ".", Verdict = good > 2 ? 1 : good < -2 || bad >= 6 ? -1 : 0 });
                }
            }
            return list;
        }

        /// <summary>The drama of a finished bout: momentum, swings, highlights and the crowd. Locals are the crowd's favorites.</summary>
        public Drama DramaOf(FightNight e, Bout b)
        {
            // Only a finished fight is cached: a read taken before the bout (an empty log) would stick otherwise.
            if (b.Result == null) return ReadDrama(e, b);
            if (b.DramaCache != null && b.DramaCacheLog == b.Log.Count) return b.DramaCache;
            b.DramaCacheLog = b.Log.Count;
            return b.DramaCache = ReadDrama(e, b);
        }

        private Drama ReadDrama(FightNight e, Bout b)
        {
            var a = FighterById(b.AId)!; var c = FighterById(b.BId)!;
            string where = e.RegionId == "" ? PromotionById(e.PromotionId).HomeRegionId : e.RegionId;
            return Drama.Read(b.Log, a.LastName, c.LastName, a.RegionId == where && c.RegionId != where, c.RegionId == where && a.RegionId != where);
        }

        private static string Mins(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

        private static Insight PlanInsight(int i, Fighter me, PlanStyle plan, FightStats t, FightStats o, bool won, bool lost, FightResult r)
        {
            string n = me.LastName;
            string text; int verdict;
            switch (plan)
            {
                case PlanStyle.Wrestle:
                    verdict = t.Takedowns >= 2 && t.ControlSeconds > o.ControlSeconds ? 1 : t.TakedownAttempts >= 3 && t.Takedowns <= 1 ? -1 : 0;
                    text = $"Wrestle plan: {n} landed {t.Takedowns} of {t.TakedownAttempts} takedowns and held {Mins(t.ControlSeconds)} of control"
                        + (verdict > 0 ? ". It worked." : verdict < 0 ? ". The shots kept getting stuffed." : ".");
                    break;
                case PlanStyle.Submissions:
                    verdict = r.Method == FinishMethod.Submission && won ? 1 : t.SubAttempts >= 2 ? 0 : -1;
                    text = $"Submission plan: {t.SubAttempts} attempts from {t.Takedowns} takedowns"
                        + (verdict > 0 ? $", and {n} found the tap." : verdict < 0 ? $". {n} never got the fight where they wanted it." : ".");
                    break;
                case PlanStyle.Pressure:
                    verdict = t.TotalAttempted > o.TotalAttempted * 1.2 && !lost ? 1 : lost && t.DamageDealt < o.DamageDealt ? -1 : 0;
                    text = $"Pressure plan: {n} threw {t.TotalAttempted} strikes to {o.TotalAttempted}"
                        + (verdict > 0 ? " and broke them down." : verdict < 0 ? ", walked onto shots and paid for it." : ".");
                    break;
                case PlanStyle.Counter:
                    double mine = t.SigAttempted == 0 ? 0 : t.SigLanded * 100.0 / t.SigAttempted, theirs = o.SigAttempted == 0 ? 0 : o.SigLanded * 100.0 / o.SigAttempted;
                    verdict = mine > theirs + 5 && !lost ? 1 : lost && t.SigLanded < o.SigLanded ? -1 : 0;
                    text = $"Counter plan: {n} landed {mine:F0}% of significant strikes to their {theirs:F0}%"
                        + (verdict > 0 ? ". Made them miss and made them pay." : verdict < 0 ? ", but waited too long and got outworked." : ".");
                    break;
                case PlanStyle.KeepItStanding:
                    int stuffed = o.TakedownAttempts - o.Takedowns;
                    verdict = o.TakedownAttempts > 0 && o.Takedowns <= 1 && !lost ? 1 : o.Takedowns >= 3 ? -1 : 0;
                    text = $"Keep-it-standing plan: {n} stuffed {stuffed} of {o.TakedownAttempts} takedowns and landed {t.SigLanded} significant strikes"
                        + (verdict > 0 ? ". The fight stayed where they wanted it." : verdict < 0 ? ", but kept ending up on their back." : ".");
                    break;
                default:
                    verdict = 0;
                    text = $"Natural game: {n} fought their own way, {t.SigLanded} significant strikes and {t.Takedowns} takedowns.";
                    break;
            }
            return new Insight { Kind = "Plan", Side = i, Text = text, Verdict = verdict };
        }

        private static Insight? CornerInsight(int i, Fighter me, CornerStrategy strategy, List<FightEvent> log, List<FightStats> rounds, List<FightStats> oppRounds, bool won, bool lost, FightResult r)
        {
            var advice = log.Where(e => e.Kind == EventKind.CornerAdvice && e.Actor == i).ToList();
            if (advice.Count == 0 || rounds.Count < 2) return null;
            // Output before and after the first real adjustment.
            int changeRound = advice.FindIndex(e => !e.Detail.StartsWith("Same plan") && !e.Detail.StartsWith("Hands up") && !e.Detail.StartsWith("Good round"));
            bool generic = advice.All(e => e.Detail.StartsWith("Hands up"));
            string name = strategy switch
            {
                CornerStrategy.StayTheCourse => "Stay the course",
                CornerStrategy.ProtectTheLead => "Protect the lead",
                CornerStrategy.ChaseTheFinish => "Chase the finish",
                _ => "Adapt",
            };
            if (generic) return new Insight { Kind = "Corner", Side = i, Verdict = lost ? -1 : 0, Text = $"{me.LastName}'s corner ({name}): only generic advice between rounds. A better tactical coach would have read the fight." };
            if (changeRound < 0 || changeRound + 1 >= rounds.Count)
                return new Insight { Kind = "Corner", Side = i, Verdict = 0, Text = $"{me.LastName}'s corner ({name}): {(strategy == CornerStrategy.StayTheCourse ? "stuck to the plan" : "no big changes")}{(won ? ", and it held up." : ".")}" };
            var before = rounds[changeRound];
            var after = rounds[changeRound + 1];
            // Compare per minute, since a finish cuts the last round short.
            double afterMins = changeRound + 2 == r.Round && r.IsFinish ? Math.Max(0.5, r.TimeInRound / 60.0) : 5;
            // Both fighters tire as a fight goes on, so judge the corner by this fighter's share of the action,
            // not raw output: a corner that keeps its fighter busier than a fading opponent did its job.
            double share(FightStats a, FightStats o) => a.TotalAttempted + o.TotalAttempted <= 0 ? 0.5 : a.TotalAttempted / (double)(a.TotalAttempted + o.TotalAttempted);
            var oBefore = changeRound < oppRounds.Count ? oppRounds[changeRound] : before;
            var oAfter = changeRound + 1 < oppRounds.Count ? oppRounds[changeRound + 1] : after;
            int pctOut = (int)Math.Round((share(after, oAfter) - share(before, oBefore)) * 100);
            int tdChange = (int)Math.Round(after.TakedownAttempts * 5 / afterMins) - before.TakedownAttempts;
            string what = advice[changeRound].Detail.TrimEnd('!', '.');
            bool aboutTakedowns = what.Contains("takedown") || what.Contains("Shoot") || what.Contains("fence") || what.Contains("mat");
            string effect = aboutTakedowns || Math.Abs(tdChange) >= 3 ? (tdChange == 0 ? $"takedown attempts the same in round {changeRound + 2}" : $"takedown attempts {(tdChange > 0 ? "up" : "down")} {Math.Abs(tdChange)} in round {changeRound + 2}")
                          : Math.Abs(pctOut) < 4 ? $"their share of the action about the same in round {changeRound + 2}"
                          : $"their share of the action {(pctOut >= 0 ? "up" : "down")} {Math.Abs(pctOut)} points in round {changeRound + 2}";
            bool roundAfterWon = after.DamageDealt + after.Takedowns * 3 >= before.DamageDealt + before.Takedowns * 3;
            int verdict = won && roundAfterWon ? 1 : lost && !roundAfterWon ? -1 : 0;
            return new Insight { Kind = "Corner", Side = i, Verdict = verdict, Text = $"{me.LastName}'s corner ({name}) after round {changeRound + 1}: \"{what}.\" {char.ToUpper(effect[0]) + effect.Substring(1)}." };
        }

        private Insight? CoachInsight(int i, Fighter me)
        {
            var c = CoachOf(me);
            if (c == null) return EmployerOf(me)?.IsPlayer == true
                ? new Insight { Kind = "Coach", Side = i, Verdict = 0, Text = $"No coach: {me.LastName} trains alone and the corner is guesswork. Assign a coach to improve both." }
                : null;
            string tactics = Scouting.Grade(c.Tactics * 100);
            string gained = me.CoachStartOverall >= 0 && me.Attributes.Overall != me.CoachStartOverall
                ? $" {me.LastName} is {me.Attributes.Overall - me.CoachStartOverall:+0;-0} overall since joining them."
                : "";
            return new Insight { Kind = "Coach", Side = i, Verdict = 0, Text = $"Coach {c.Name} (training {Scouting.Grade(c.Skill * 100)}, corner {tactics}).{gained}" };
        }
    }
}
