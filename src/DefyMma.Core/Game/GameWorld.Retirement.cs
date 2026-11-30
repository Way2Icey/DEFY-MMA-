using System;
using System.Linq;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>
    /// Injuries and retirement. Fighters get hurt in training, the serious injuries add up, and age,
    /// damage and losing eventually end every career. Some retired fighters become coaches.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int ForcedRetirementAge = 42;

        /// <summary>Training injuries: most are a few weeks; some are serious and leave a mark.</summary>
        private void TrainingInjuries()
        {
            foreach (var f in Pros.ToList())
            {
                if (f.UnavailableUntilWeek > Week) continue;
                double risk = 0.0025 * (f.Has(Trait.InjuryProne) ? 2.2 : f.Has(Trait.Durable) ? 0.4 : 1) * (f.Age >= 33 ? 1.5 : 1)
                              * (EmployerOf(f)?.IsPlayer == true ? 1 - 0.15 * Level("institute") : 1);
                if (!_rng.Chance(risk)) continue;
                bool serious = _rng.Chance(0.15);
                int weeks = serious ? _rng.Range(12, 30) : _rng.Range(2, 8);
                f.UnavailableUntilWeek = Week + weeks;
                if (serious)
                {
                    f.SeriousInjuries++;
                    Personas.Add(f, Week, MomentKind.Injury, $"Serious training injury, out about {weeks} weeks.");
                    f.CareerDamage += 25;
                    foreach (var id in new[] { AttrId.Speed, AttrId.Cardio }) f.Attributes[id] = f.Attributes[id] - _rng.Range(1, 4);
                }
                var mine = EmployerOf(f)?.IsPlayer == true;
                // Pull them off any card they can't make.
                foreach (var e in Events.Where(x => !x.Done && x.Week < f.UnavailableUntilWeek))
                    foreach (var b in e.Bouts.Where(b => !b.Cancelled && (b.AId == f.Id || b.BId == f.Id)).ToList())
                    {
                        // Only your main event is worth a call; an undercard bout just comes off with a notice.
                        if (e.PromotionId == Player.Id && e.Bouts.IndexOf(b) == 0) Decide(InjuryDecision(e, b, f, serious, weeks));
                        else if (e.PromotionId == Player.Id) { e.Bouts.Remove(b); Reorder(e); Say($"{f.LastName}'s bout is off {e.Name}: the injury rules them out.", true); }
                        else { e.Bouts.Remove(b); Reorder(e); }
                    }
                if (mine) Say($"INJURY: {f.FullName} got hurt in training: {(serious ? "a serious injury" : "a minor one")}, out about {weeks} weeks.", true);
                else if (f.Hype >= 55) Say($"{f.FullName} ({EmployerOf(f)?.Short}) is out injured for about {weeks} weeks.", false);
            }
        }

        /// <summary>The chance, this quarter, that a fighter calls it a career.</summary>
        public double RetirementRisk(Fighter f)
        {
            if (f.Age >= ForcedRetirementAge) return 1;
            double r = f.Age >= 38 ? 0.22 : f.Age >= 35 ? 0.07 : f.Age >= 32 ? 0.015 : 0.002;
            double wear = f.CareerDamage / (Development.ChinWearThreshold * 3);
            if (wear > 1) r += (wear - 1) * 0.12;
            r += f.SeriousInjuries * 0.025;
            int losing = f.Fights.AsEnumerable().Reverse().TakeWhile(x => x.Result == "L").Count();
            if (losing >= 3) r += 0.08 * (losing - 2);
            if (f.Attributes.Overall < 45 && f.Age >= 30) r += 0.05;
            if (IsChampion(f)) r *= 0.4;          // nobody walks away with the belt
            if (f.Hype >= 60) r *= 0.7;           // or from the big money
            return Math.Min(1, r);
        }

        private void RetirementChecks()
        {
            foreach (var f in Pros.ToList())
            {
                // Don't retire anyone booked on a card.
                if (Events.Any(e => !e.Done && e.Bouts.Any(b => b.AId == f.Id || b.BId == f.Id))) continue;
                if (_rng.Chance(RetirementRisk(f))) Retire(f);
            }
        }

        public void Retire(Fighter f)
        {
            var emp = EmployerOf(f);
            if (emp != null)
            {
                LeaveFor(f, null);
                // LeaveFor announces a free agent; the retirement story replaces that.
                if (News.Count > 0 && News[^1].Text.StartsWith(f.FullName + " is now a free agent")) News.RemoveAt(News.Count - 1);
            }
            Market.RemoveAll(m => m.FighterId == f.Id);
            Referrals.RemoveAll(x => x.FighterId == f.Id);
            Callouts.Remove(f.Id);
            foreach (var arc in Arcs.Where(a => a.Active && a.Involves(f.Id)).ToList())
                EndArc(arc, $"{f.LastName} has retired.");
            Pros.Remove(f);
            Touch();
            f.Retired = true;
            f.RetiredWeek = Week;
            Personas.Add(f, Week, MomentKind.Retired, $"Retired at {f.Age}, {f.Record}.", big: true);
            f.CoachId = "";
            Retired.Add(f);
            HallOfFameCheck(f);

            string why = f.Age >= 37 ? $"at {f.Age}" : f.SeriousInjuries >= 2 ? "after one injury too many" : f.CareerDamage > Development.ChinWearThreshold * 3 ? "after years of damage" : "on their own terms";
            bool big = f.TitleFights > 0 || f.Hype >= 45 || emp?.IsPlayer == true;
            Say($"RETIRED: {f.FullName} ({f.Record}) hangs up the gloves {why}.", big);
            if (big)
            {
                var item = new PressItem { Kind = PressKind.Feature, Mine = emp?.IsPlayer == true, FighterIds = { f.Id }, Headline = $"{f.FullName} retires" };
                item.Body.Add($"{f.FullName} has retired {why}, finishing {f.Record}{(f.TitleFights > 0 ? $" with {f.TitleFights} title fight{(f.TitleFights == 1 ? "" : "s")}" : "")}.");
                if (f.Fights.Count > 0)
                    item.Body.Add($"The last fight: {(f.Fights[^1].Result == "W" ? "a win over" : f.Fights[^1].Result == "L" ? "a loss to" : "a draw with")} {f.Fights[^1].OpponentName}.");
                AddPress(item);
            }

            // Smart, experienced fighters often start coaching.
            double coachChance = 0.15 + (f.Attributes.FightIQ - 50) / 100.0 + f.TitleFights * 0.1 + (f.Record.Wins >= 15 ? 0.1 : 0);
            if (_rng.Chance(Math.Max(0, Math.Min(0.85, coachChance)))) BecomeCoach(f);
        }

        private void BecomeCoach(Fighter f)
        {
            var a = f.Attributes;
            var groups = new[] { (AttrGroup.Striking, a.StrikingOverall), (AttrGroup.Grappling, a.GrapplingOverall), (AttrGroup.Physical, a.PhysicalOverall), (AttrGroup.Mental, a.MentalOverall) };
            var c = new Coach
            {
                Id = "coach-" + (++_coachIds), Name = f.FullName, Age = f.Age,
                Skill = Math.Max(0.3, Math.Min(0.9, 0.3 + (a.FightIQ - 40) / 100.0 + _rng.Range(0.0, 0.15))),
                Tactics = Math.Max(0.3, Math.Min(0.95, 0.35 + (a.FightIQ - 40) / 80.0)),
                Specialty = groups.OrderByDescending(x => x.Item2).First().Item1,
                Capacity = _rng.Range(2, 5),
                Fame = Math.Min(100, f.Hype / 2 + f.TitleFights * 8),
                FormerFighterId = f.Id, FormerRecord = f.Record.ToString(),
            };
            c.WeeklySalary = CoachSalary(c);
            Coaches.Add(c);
            Say($"{f.FullName} is starting a coaching career (teaches {c.Specialty.ToString().ToLowerInvariant()}). They're available to hire.", c.Fame >= 30);
        }
    }
}
