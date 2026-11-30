using System;
using DefyMma.Core.Fight;
using DefyMma.Core.Util;

namespace DefyMma.Core.Fighters
{
    public enum TrainingFocus { Balanced, Striking, Grappling, Physical, Mental }

    /// <summary>
    /// How fighters grow and decline. Ratings climb toward the hidden ceiling, fastest when young,
    /// flatten around the peak age, and fall after it. Body ratings (power, chin, strength, speed)
    /// come mostly from growing up, not training. Fights teach more than the gym, and every fight
    /// wears the chin down a little.
    /// </summary>
    public static class Development
    {
        /// <summary>Tuning: share of the remaining gap a fighter closes in one week of normal training.</summary>
        public const double WeeklyGrowthRate = 0.0055;
        /// <summary>Tuning: career head damage that costs one point of chin.</summary>
        public const double ChinWearThreshold = 150;
        public const int MinChin = 15;

        private static bool IsNatural(AttrId id) => id == AttrId.Power || id == AttrId.Chin || id == AttrId.Strength || id == AttrId.Speed;
        private static bool IsExperience(AttrId id) => id == AttrId.FightIQ || id == AttrId.Composure;
        private static bool IsTemperament(AttrId id) => id == AttrId.Aggression || id == AttrId.Heart;

        // ------------------------------------------------------------------ starting ratings

        /// <summary>
        /// How much of a skill's ceiling a fighter of this age has reached, before training luck.
        /// A normal 15-year-old is around 40%; an early bloomer starts higher and finishes sooner.
        /// </summary>
        public static double SkillFraction(Fighter f, double age)
        {
            double start = f.Has(Trait.EarlyBloomer) ? 0.5 : f.Has(Trait.LateBloomer) ? 0.28 : 0.36;
            double fullAt = f.PeakAge - (f.Has(Trait.EarlyBloomer) ? 5 : 3);
            if (age >= fullAt) return 1;
            double t = Math.Max(0, (age - 14) / (fullAt - 14));
            return start + (1 - start) * Math.Pow(t, 0.9);
        }

        /// <summary>Body ratings mature with the body, done by about 22.</summary>
        public static double BodyFraction(double age) => 0.55 + 0.45 * Math.Min(1, Math.Max(0, (age - 13) / 9));

        /// <summary>Fight IQ and composure keep coming until about 30.</summary>
        public static double ExperienceFraction(double age) => 0.4 + 0.6 * Math.Min(1, Math.Max(0, (age - 14) / 16));

        public static Attributes CurrentFromCeiling(Fighter f, Rng rng)
        {
            var a = new Attributes();
            // Some kids have trained since they were six; some just walked in. Shift the whole curve.
            double headStart = rng.Gaussian() * 0.04;
            foreach (var id in Attributes.All)
            {
                double frac = IsNatural(id) ? BodyFraction(f.Age)
                    : IsExperience(id) ? ExperienceFraction(f.Age)
                    : IsTemperament(id) ? 0.9
                    : SkillFraction(f, f.Age) + headStart;
                a[id] = Math.Min(f.Ceiling[id], (int)Math.Round(f.Ceiling[id] * Math.Min(1, frac) + rng.Gaussian() * 2));
            }
            return a;
        }

        // ------------------------------------------------------------------ weekly growth

        /// <summary>One week of life: training, aging, and birthdays.</summary>
        /// <param name="coach">Coaching and facilities, 0 (garage gym) to 1 (elite camp).</param>
        public static void AdvanceWeek(Fighter f, TrainingFocus focus, double coach, Rng rng)
        {
            double age = f.Age + (52 - f.WeeksToBirthday) / 52.0;
            var a = f.Attributes;

            foreach (var id in Attributes.All)
            {
                int gap = f.Ceiling[id] - a[id];
                if (gap > 0)
                {
                    double rate = WeeklyGrowthRate * AgeFactor(f, id, age) * TraitFactor(f, id, age)
                                  * (0.7 + 0.6 * Math.Max(0, Math.Min(1, coach))) * FocusFactor(focus, id);
                    double expected = gap * rate;
                    int gain = (int)expected + (rng.Chance(expected - Math.Floor(expected)) ? 1 : 0);
                    if (gain > 0) a[id] = Math.Min(f.Ceiling[id], a[id] + gain);
                }
            }

            DeclineWeek(f, age, rng);

            if (--f.WeeksToBirthday < 0)
            {
                f.Age++;
                f.WeeksToBirthday = 51;
                f.Hype = (int)(f.Hype * 0.9); // the public forgets: hype has to be kept up with fights
            }
        }

        private static double AgeFactor(Fighter f, AttrId id, double age)
        {
            if (IsTemperament(id)) return 0.15;
            if (IsNatural(id)) return id == AttrId.Chin ? (age < 22 ? 1.0 : 0) : age < 22 ? 1.2 : age < f.PeakAge ? 0.3 : 0;
            if (IsExperience(id)) return age < 33 ? 0.6 : 0.2;
            if (age < 18) return 1.15;
            if (age < f.PeakAge - 3) return 1.0;
            if (age <= f.PeakAge + 1) return 0.5;
            return 0.1;
        }

        private static double TraitFactor(Fighter f, AttrId id, double age)
        {
            double m = 1;
            if (f.Has(Trait.GymRat)) m *= 1.25;
            if (f.Has(Trait.PartyAnimal)) m *= 0.7;
            if (f.Has(Trait.FastLearner) && !IsNatural(id)) m *= 1.3;
            if (f.Has(Trait.EarlyBloomer) && age < 21) m *= 1.2;
            if (f.Has(Trait.LateBloomer)) m *= age < 22 ? 0.85 : age < 31 ? 1.2 : 1;
            return m;
        }

        private static double FocusFactor(TrainingFocus focus, AttrId id)
        {
            if (focus == TrainingFocus.Balanced) return 1;
            var group = Attributes.GroupOf(id);
            bool match = (focus == TrainingFocus.Striking && group == AttrGroup.Striking)
                         || (focus == TrainingFocus.Grappling && group == AttrGroup.Grappling)
                         || (focus == TrainingFocus.Physical && group == AttrGroup.Physical)
                         || (focus == TrainingFocus.Mental && group == AttrGroup.Mental);
            return match ? 1.7 : 0.75;
        }

        private static void DeclineWeek(Fighter f, double age, Rng rng)
        {
            double years = age - f.PeakAge - 2;
            if (years <= 0) return;
            double body = f.Has(Trait.Durable) ? 0.7 : f.Has(Trait.InjuryProne) ? 1.3 : 1;
            var a = f.Attributes;
            foreach (var id in Attributes.All)
            {
                double p;
                switch (id)
                {
                    case AttrId.Speed: case AttrId.Cardio: case AttrId.Recovery: case AttrId.Strength: case AttrId.Power:
                        p = 0.018 * years * body; break;
                    case AttrId.FightIQ: case AttrId.Composure: case AttrId.Heart: case AttrId.Aggression: case AttrId.Chin:
                        p = 0; break;
                    default:
                        p = 0.004 * years; break;
                }
                if (p > 0 && rng.Chance(p)) a[id] = a[id] - 1;
            }
        }

        /// <summary>Used when generating veterans: applies the decline a fighter would have had by now.</summary>
        public static void ApplyYearsOfDecline(Fighter f, int years, Rng rng)
        {
            for (int y = 1; y <= years; y++)
                for (int w = 0; w < 52; w++)
                    DeclineWeek(f, f.PeakAge + 2 + y - 1 + w / 52.0, rng);
        }

        // ------------------------------------------------------------------ fights

        /// <summary>
        /// Updates a fighter after a bout: record, hype, chin wear from damage taken, and the
        /// lessons of the fight. A hard fight against a better opponent teaches the most.
        /// </summary>
        public static void RecordFight(Fighter f, Fighter opponent, FightResult result, int corner, double headDamageTaken, Rng rng, bool amateur = false, double coach = 0.4)
        {
            bool won = result.Winner == corner;
            bool lost = result.Winner == 1 - corner;
            var record = amateur ? f.AmateurRecord : f.Record;
            if (won) record.Wins++; else if (lost) record.Losses++; else record.Draws++;

            if (!amateur)
            {
                int quality = opponent.Attributes.Overall - f.Attributes.Overall;
                int hype = won ? 4 + (result.IsFinish ? 4 : 0) + Math.Max(0, quality / 3) : lost ? -5 - (result.IsFinish ? 2 : 0) : 0;
                if (f.Has(Trait.Showman)) hype += won ? 3 : 1;
                f.Hype = Math.Max(0, Math.Min(100, f.Hype + hype));
            }

            // Chin wear: every 150 points of career head damage costs a point of chin, and being
            // knocked out costs two more (stopped by strikes, one). Amateur headgear and shorter bouts halve the wear.
            double before = f.CareerDamage;
            double wearRate = (f.Has(Trait.IronChin) ? 0.6 : f.Has(Trait.GlassChin) ? 1.5 : 1.0) * (amateur ? 0.5 : 1.0);
            f.CareerDamage += headDamageTaken * wearRate;
            int lostChin = (int)(f.CareerDamage / ChinWearThreshold) - (int)(before / ChinWearThreshold)
                           + (lost && result.Method == FinishMethod.KO ? 2 : lost && result.Method == FinishMethod.TKO && result.Detail != "doctor stoppage" ? 1 : 0);
            if (lostChin > 0)
            {
                f.Attributes[AttrId.Chin] = Math.Max(MinChin, f.Attributes.Chin - lostChin);
                f.Ceiling[AttrId.Chin] = Math.Max(MinChin, f.Ceiling.Chin - lostChin);
            }

            // Lessons. Fights teach more than the gym: more against tougher opposition, more for the young,
            // and a good coach makes the lessons stick. A real win over someone as good or better can even
            // raise what a fighter is capable of (their ceiling), which is how prospects outgrow their scouting report.
            double toughness = Math.Max(0.5, Math.Min(2.0, 1 + (opponent.Attributes.Overall - f.Attributes.Overall) / 15.0));
            if (lost) toughness *= 1.2;
            double youth = f.Age <= 24 ? 1.3 : f.Age <= 28 ? 1.0 : f.Age <= 32 ? 0.7 : 0.4;
            double sticks = 0.7 + 0.8 * Math.Max(0, Math.Min(1, coach));
            double learn = toughness * youth * sticks * (amateur ? 0.6 : 1.0);
            foreach (var id in new[] { AttrId.FightIQ, AttrId.Composure })
                if (f.Attributes[id] < f.Ceiling[id] && rng.Chance(Math.Min(0.95, 0.5 * learn))) f.Attributes[id] += 1;
            int rolls = won ? 8 : 4;
            for (int i = 0; i < rolls; i++)
            {
                var id = Attributes.All[rng.Range(0, Attributes.All.Length)];
                if (IsNatural(id) || IsTemperament(id)) continue;
                if (f.Attributes[id] < f.Ceiling[id] && rng.Chance(Math.Min(0.95, 0.6 * learn))) f.Attributes[id] += 1;
            }
            if (won && !amateur && opponent.Attributes.Overall >= f.Attributes.Overall - 6)
            {
                // Beating real opposition is how a fighter finds another level: a handful of skills each
                // climb a point past where they were capped. Young fighters with good coaches grow the most.
                double raise = Math.Min(0.9, 0.5 * youth * sticks * Math.Min(1.4, toughness) * (result.IsFinish ? 1.2 : 1.0));
                for (int i = 0; i < 10; i++)
                {
                    var id = Attributes.All[rng.Range(0, Attributes.All.Length)];
                    if (IsNatural(id) || IsTemperament(id)) continue;
                    if (f.Ceiling[id] < 99 && rng.Chance(raise)) { f.Ceiling[id] += 1; if (f.Attributes[id] < f.Ceiling[id]) f.Attributes[id] += 1; }
                }
            }
        }
    }
}
