using System;
using System.Collections.Generic;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Core.Game
{
    public sealed class Scout
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string HomeRegionId { get; set; } = "";
        /// <summary>0.3 (green) to 0.9 (legendary eye). Sharper reads, more kids seen per week.</summary>
        public double Skill { get; set; } = 0.5;
        /// <summary>What they read best. They also overrate kids who fight that way.</summary>
        public AttrGroup? Specialty { get; set; }
        /// <summary>Hidden. Positive scouts oversell potential, negative ones undersell it.</summary>
        public double Optimism { get; set; }
        public int WeeklySalary { get; set; } = 1000;
        public string? CampId { get; set; }
        public int WeeksAtCamp { get; set; }

        // A few kids a week: building a full picture of a camp takes a season, not a month.
        public int KidsPerWeek => 1 + (int)Math.Round(Skill * 2.5);

        public string SkillLabel =>
            Skill >= 0.8 ? "Elite" : Skill >= 0.65 ? "Sharp" : Skill >= 0.5 ? "Solid" : Skill >= 0.4 ? "Raw" : "Green";

        public string SpecialtyLabel => Specialty switch
        {
            AttrGroup.Striking => "Striking eye",
            AttrGroup.Grappling => "Grappling eye",
            AttrGroup.Physical => "Athletes",
            AttrGroup.Mental => "Character",
            _ => "Generalist",
        };
    }

    /// <summary>A running estimate built from noisy observations. Newer looks count more.</summary>
    public sealed class Estimate
    {
        public double WeightedSum { get; set; }
        public double Weight { get; set; }

        public bool Known => Weight > 0;
        public double Mean => Weight > 0 ? WeightedSum / Weight : 0;
        /// <summary>Standard error of the estimate.</summary>
        public double Error => Weight > 0 ? 1 / Math.Sqrt(Weight) : 99;

        /// <param name="fade">How much older looks still count. Below 1 for things that change, like current ratings.</param>
        public void Add(double sample, double sd, double fade = 1.0)
        {
            WeightedSum *= fade;
            Weight *= fade;
            double w = 1 / (sd * sd);
            WeightedSum += sample * w;
            Weight += w;
        }

        public (int lo, int hi) Range(double width = 1.0)
        {
            double half = Math.Max(2, Error * width);
            return ((int)Math.Max(1, Math.Round(Mean - half)), (int)Math.Min(99, Math.Round(Mean + half)));
        }
    }

    /// <summary>Everything your promotion believes about one fighter. The truth stays hidden.</summary>
    public sealed class FighterIntel
    {
        public string FighterId { get; set; } = "";
        public int Looks { get; set; }
        public Estimate[] Groups { get; set; } = { new Estimate(), new Estimate(), new Estimate(), new Estimate() };
        public Estimate Potential { get; set; } = new Estimate();
        public HashSet<Trait> KnownTraits { get; set; } = new HashSet<Trait>();
        public int LastSeenWeek { get; set; } = -1;
        public string LastReport { get; set; } = "";
        public string LastScout { get; set; } = "";
        public bool Starred { get; set; }

        public Estimate Group(AttrGroup g) => Groups[(int)g];

        /// <summary>0 (never seen) to 1 (know them inside out).</summary>
        public double Confidence => Potential.Known ? Math.Max(0, Math.Min(1, 1 - (Potential.Error - 2) / 12)) : 0;

        public string ConfidenceLabel =>
            Confidence >= 0.8 ? "High" : Confidence >= 0.55 ? "Good" : Confidence >= 0.3 ? "Some" : Looks > 0 ? "Low" : "None";
    }

    public static class Scouting
    {
        public static int GroupValue(Attributes a, AttrGroup g) => g switch
        {
            AttrGroup.Striking => a.StrikingOverall,
            AttrGroup.Grappling => a.GrapplingOverall,
            AttrGroup.Physical => a.PhysicalOverall,
            _ => a.MentalOverall,
        };

        public static AttrGroup StrongestGroup(Fighter f)
        {
            var best = AttrGroup.Striking;
            foreach (AttrGroup g in Enum.GetValues(typeof(AttrGroup)))
                if (g != AttrGroup.Mental && GroupValue(f.Ceiling, g) > GroupValue(f.Ceiling, best)) best = g;
            return best;
        }

        /// <summary>
        /// One look at a fighter: noisy samples of each rating group and of potential, and a chance to
        /// spot hidden traits. Watching a real bout is worth more than watching drills.
        /// </summary>
        public static void Observe(Scout scout, Fighter f, FighterIntel intel, string campRegionId, int week, bool watchedBout, Rng rng)
        {
            double baseSd = 12 * (1.25 - scout.Skill);
            if (scout.HomeRegionId == campRegionId) baseSd *= 0.8;
            if (watchedBout) baseSd *= 0.75;

            foreach (AttrGroup g in Enum.GetValues(typeof(AttrGroup)))
            {
                double sd = scout.Specialty == g ? baseSd * 0.6 : baseSd;
                // Ratings change as kids grow, so older looks fade.
                intel.Group(g).Add(GroupValue(f.Attributes, g) + rng.Gaussian() * sd, sd, fade: 0.85);
            }

            // Potential is the hardest read, and harder the younger the kid.
            double potSd = 13 * (1.25 - scout.Skill) * (1 + Math.Max(0, 18 - f.Age) * 0.08) * (watchedBout ? 0.85 : 1);
            double bias = scout.Optimism + (scout.Specialty.HasValue && scout.Specialty == StrongestGroup(f) ? 3 : 0);
            intel.Potential.Add(f.Potential + bias + rng.Gaussian() * potSd, potSd);

            foreach (var t in f.Traits)
                if (!intel.KnownTraits.Contains(t) && rng.Chance((0.12 + 0.25 * scout.Skill) * (watchedBout ? 1.5 : 1)))
                    intel.KnownTraits.Add(t);

            intel.Looks++;
            intel.LastSeenWeek = week;
            intel.LastScout = scout.Name;
            intel.LastReport = ReportWriter.Write(f, intel, rng);
        }

        /// <summary>Letter grade for a potential number, as scouts talk about it.</summary>
        public static string Grade(double potential) =>
            potential >= 88 ? "A+" : potential >= 82 ? "A" : potential >= 77 ? "B+" : potential >= 72 ? "B"
            : potential >= 66 ? "C+" : potential >= 60 ? "C" : potential >= 52 ? "D" : "F";

        public static string PotentialText(FighterIntel intel)
        {
            if (!intel.Potential.Known) return "?";
            var (lo, hi) = intel.Potential.Range();
            string a = Grade(lo), b = Grade(hi);
            return a == b ? a : $"{a} to {b}";
        }
    }
}
