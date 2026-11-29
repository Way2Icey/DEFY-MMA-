using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>
    /// A coach. Gym coaches work at a camp and take a few pro fighters on the side; team coaches work
    /// for a promotion. Skill drives how fast fighters improve, Tactics how well the corner reads a
    /// fight. Retired fighters can become coaches, and famous ones pull in recruits.
    /// </summary>
    public sealed class Coach
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int Age { get; set; }
        /// <summary>The gym they work at, or null.</summary>
        public string? CampId { get; set; }
        /// <summary>The promotion that employs them as a team coach, or null.</summary>
        public string? PromotionId { get; set; }
        /// <summary>0.3 to 0.95. How much fighters improve with them.</summary>
        public double Skill { get; set; }
        /// <summary>0.3 to 0.95. How well they read a fight from the corner.</summary>
        public double Tactics { get; set; }
        /// <summary>What they teach best.</summary>
        public AttrGroup Specialty { get; set; }
        /// <summary>Pro fighters they'll take on at once.</summary>
        public int Capacity { get; set; } = 3;
        public int WeeklySalary { get; set; }
        /// <summary>0 to 100. Champions and big wins make a coach famous.</summary>
        public int Fame { get; set; }
        /// <summary>The fighter they used to be, if they're a former fighter.</summary>
        public string FormerFighterId { get; set; } = "";
        public string FormerRecord { get; set; } = "";
        public int ChampionsCoached { get; set; }
    }

    public sealed partial class GameWorld
    {
        public List<Coach> Coaches { get; } = new List<Coach>();
        /// <summary>Coaches out of work, available to hire.</summary>
        public IEnumerable<Coach> CoachMarket => Coaches.Where(c => c.CampId == null && c.PromotionId == null);

        public Coach? CoachOf(Fighter f) => f.CoachId == "" ? null : Coaches.FirstOrDefault(c => c.Id == f.CoachId);
        public IEnumerable<Fighter> FightersOf(Coach c) => Pros.Where(f => f.CoachId == c.Id);
        public IEnumerable<Coach> CoachesAt(Camp camp) => Coaches.Where(c => c.CampId == camp.Id);
        public IEnumerable<Coach> TeamCoaches(Promotion p) => Coaches.Where(c => c.PromotionId == p.Id);

        private int _coachIds;

        private Coach NewCoach(string regionId, double skill, string? campId)
        {
            var person = _gen.Generate(_rng.Range(34, 62), regionId);
            var c = new Coach
            {
                Id = "coach-" + (++_coachIds), Name = person.FullName, Age = person.Age, CampId = campId,
                Skill = Math.Max(0.3, Math.Min(0.95, skill + _rng.Gaussian() * 0.06)),
                Tactics = Math.Max(0.3, Math.Min(0.95, skill + _rng.Gaussian() * 0.12)),
                Specialty = (AttrGroup)_rng.Range(0, 4),
                Capacity = _rng.Range(2, 5),
            };
            c.WeeklySalary = CoachSalary(c);
            return c;
        }

        public static int CoachSalary(Coach c) => Agents.RoundMoney(300 + Math.Pow((c.Skill + c.Tactics) / 2, 2) * 3_000 + c.Fame * 25);

        /// <summary>Two or three coaches per gym, as good as the gym; a few free agents to hire.</summary>
        private void BuildCoaches()
        {
            foreach (var camp in Camps)
                for (int i = 0, n = _rng.Range(2, 4); i < n; i++)
                    Coaches.Add(NewCoach(camp.RegionId, camp.Quality * (i == 0 ? 1.0 : 0.85), camp.Id));
            for (int i = 0; i < 6; i++) Coaches.Add(NewCoach(RandomRegion(), _rng.Range(0.35, 0.75), null));
            // Rival promotions have team coaches for their fighters.
            foreach (var p in Promotions.Where(p => !p.IsPlayer))
                for (int i = 0; i < 3 + (int)(p.Spend * 2); i++)
                {
                    var c = NewCoach(p.HomeRegionId, 0.5 + p.Reputation / 300.0, null);
                    c.PromotionId = p.Id;
                    c.Capacity = 8;
                    Coaches.Add(c);
                }
        }

        /// <summary>How much a fighter improves each week: their coach's skill, or a weaker default.</summary>
        private double TrainingQuality(Fighter f)
        {
            var c = CoachOf(f);
            var emp = EmployerOf(f);
            // The performance institute lifts everyone on the roster.
            double lift = emp?.IsPlayer == true ? 0.06 * Level("institute") : 0;
            if (c != null) return Math.Min(1, c.Skill + lift);
            return emp == null ? 0.4 : emp.IsPlayer ? 0.45 + lift : 0.6;
        }

        private TrainingFocus FocusOf(Fighter f)
        {
            var c = CoachOf(f);
            if (c == null) return TrainingFocus.Balanced;
            return c.Specialty switch
            {
                AttrGroup.Striking => TrainingFocus.Striking,
                AttrGroup.Grappling => TrainingFocus.Grappling,
                AttrGroup.Physical => TrainingFocus.Physical,
                _ => TrainingFocus.Mental,
            };
        }

        /// <summary>The corner's fight-reading for a fighter.</summary>
        /// <summary>
        /// The game plan a fighter's coach draws up for this opponent. A coach reads the matchup and
        /// leans into the fighter's edge; the better their tactics, the more often they read it right.
        /// Without a coach the fighter just fights their natural game.
        /// </summary>
        public PlanStyle CoachPlan(Fighter f, Fighter opp, FightNight e)
        {
            var c = CoachOf(f);
            if (c == null) return PlanStyle.Natural;
            int strikeEdge = f.Attributes.StrikingOverall - opp.Attributes.StrikingOverall;
            int grappleEdge = f.Attributes.GrapplingOverall - opp.Attributes.GrapplingOverall;
            var right = PlanStyle.Natural;
            if (grappleEdge >= 6 && grappleEdge >= strikeEdge + 4) right = PlanStyle.Wrestle;
            else if (strikeEdge >= 6 && strikeEdge >= grappleEdge + 4) right = grappleEdge < -4 ? PlanStyle.KeepItStanding : PlanStyle.Pressure;
            else if (strikeEdge < -6 && grappleEdge < -6) right = PlanStyle.Counter;
            // A deterministic roll per fight, so the plan never moves the fight's own random stream.
            uint h = 2166136261;
            foreach (char ch in f.Id + opp.Id + e.Id) h = (h ^ ch) * 16777619;
            double roll = (h % 1000) / 1000.0;
            return roll < 0.35 + c.Tactics * 0.6 ? right : PlanStyle.Natural;
        }

        public double CornerSkill(Fighter f) => CoachOf(f)?.Tactics ?? (EmployerOf(f)?.IsPlayer == true ? 0.4 : 0.6);

        // ------------------------------------------------------------------ hiring and assigning

        public string HireCoach(Coach c)
        {
            if (c.CampId != null || c.PromotionId != null) return $"{c.Name} already has a job.";
            if (TeamCoaches(Player).Count() >= 4) return "Your team has room for 4 coaches.";
            c.PromotionId = Player.Id;
            return $"{c.Name} joins your team at ${c.WeeklySalary:N0} a week. Assign fighters to them.";
        }

        public string FireCoach(Coach c)
        {
            if (c.PromotionId != Player.Id) return $"{c.Name} doesn't work for you.";
            c.PromotionId = null;
            foreach (var f in FightersOf(c).ToList())
            {
                if (EmployerOf(f)?.IsPlayer == true && f.CoachStartWeek >= 0 && Week - f.CoachStartWeek >= 12)
                    Remember(f, MemoryKind.Snub, $"firing their coach, {c.Name}", f.Has(Trait.Loyal) ? -12 : -3);
                f.CoachId = "";
            }
            return $"{c.Name} has left your team.";
        }

        public int TeamCoachCosts => TeamCoaches(Player).Sum(c => c.WeeklySalary);

        /// <summary>Gym coaches charge a weekly fee per fighter: half their salary.</summary>
        public static int GymCoachFee(Coach c) => Agents.RoundMoney(c.WeeklySalary * 0.5);

        public int GymCoachCosts => Roster(Player).Select(CoachOf).Where(c => c != null && c.CampId != null).Sum(c => GymCoachFee(c!));

        /// <summary>
        /// Puts one of your fighters with a coach: one of your team coaches, or a gym coach (the gym
        /// has to be at least friendly with you, and charges a weekly fee). Pass null to remove.
        /// </summary>
        public string AssignCoach(Fighter f, Coach? c)
        {
            if (EmployerOf(f) != Player) return $"{f.FullName} doesn't fight for you.";
            if (c == null) { f.CoachId = ""; return $"{f.FullName} trains on their own now."; }
            if (c.PromotionId != Player.Id && c.CampId == null) return $"{c.Name} doesn't work with you. Hire them first.";
            if (c.CampId != null)
            {
                var camp = Camps.First(x => x.Id == c.CampId);
                if (Relationship(camp, Player) < 25) return $"{camp.Name} doesn't know you well enough to take your fighters. Sponsor them first.";
            }
            if (FightersOf(c).Count(x => x != f) >= c.Capacity) return $"{c.Name} already has {c.Capacity} fighters.";
            if (f.CoachId != c.Id)
            {
                // Loyal fighters hate leaving a coach they've been with a while, and love going home.
                if (f.Has(Trait.Loyal) && f.CoachId != "" && f.CoachStartWeek >= 0 && Week - f.CoachStartWeek >= 26)
                    Remember(f, MemoryKind.Snub, $"splitting them from {CoachOf(f)?.Name ?? "their coach"}", -6);
                else if (f.Has(Trait.Loyal) && c.CampId != null && Camps.First(x => x.Id == c.CampId).Name == f.Persona.HomeGym)
                    Remember(f, MemoryKind.Respect, $"sending them back home to {f.Persona.HomeGym}", 8);
                f.CoachStartOverall = f.Attributes.Overall; f.CoachStartWeek = Week;
            }
            f.CoachId = c.Id;
            return $"{f.FullName} now trains with {c.Name}" + (c.CampId != null ? $" at {Camps.First(x => x.Id == c.CampId).Name} (${GymCoachFee(c):N0} a week)." : ".");
        }

        /// <summary>After a fight: winning coaches gain fame; champions make them famous.</summary>
        private void CoachCredit(Fighter f, bool won, bool title)
        {
            var c = CoachOf(f);
            if (c == null || !won) return;
            c.Fame = Math.Min(100, c.Fame + (title ? 10 : 1));
            if (title) c.ChampionsCoached++;
            c.WeeklySalary = Math.Max(c.WeeklySalary, CoachSalary(c));
        }

        /// <summary>AI fighters train with their promotion's team coaches.</summary>
        private void AiCoaching()
        {
            foreach (var p in Promotions.Where(p => !p.IsPlayer))
            {
                var team = TeamCoaches(p).ToList();
                if (team.Count == 0) continue;
                foreach (var f in Roster(p).Where(f => f.CoachId == "" || CoachOf(f)?.PromotionId != p.Id))
                {
                    var c = team.OrderBy(x => FightersOf(x).Count()).First();
                    if (FightersOf(c).Count() < c.Capacity) f.CoachId = c.Id;
                }
            }
            // Fighters who leave a promotion leave its coaches.
            foreach (var f in Pros.Where(f => f.CoachId != ""))
            {
                var c = CoachOf(f);
                if (c == null || (c.PromotionId != null && EmployerOf(f)?.Id != c.PromotionId)) f.CoachId = "";
            }
        }

        /// <summary>Famous coaches at a gym help recruiting there.</summary>
        public int GymFame(Camp camp) => CoachesAt(camp).Select(c => c.Fame).DefaultIfEmpty(0).Max();
    }
}
