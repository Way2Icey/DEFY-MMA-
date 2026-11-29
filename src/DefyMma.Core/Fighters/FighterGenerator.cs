using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Util;

namespace DefyMma.Core.Fighters
{
    /// <summary>Talent tiers by hidden potential. Most fighters are journeymen; gems are rare.</summary>
    public enum TalentTier { Journeyman, Solid, Contender, Elite, Generational }

    /// <summary>
    /// Creates the world's fighters. The player never creates fighters: everyone in the game comes
    /// from here, with a hidden potential, hidden traits, and a body and style shaped by where they
    /// grew up. Names are unique across everything this generator has made.
    /// </summary>
    public sealed class FighterGenerator
    {
        // Share of the population in each tier, and the potential range each tier covers.
        // Elite plus Generational together are the "gems": about 3 in 100 fighters.
        private static readonly (TalentTier tier, double share, int min, int max)[] Tiers =
        {
            (TalentTier.Generational, 0.004, 90, 98),
            (TalentTier.Elite, 0.026, 82, 89),
            (TalentTier.Contender, 0.12, 72, 81),
            (TalentTier.Solid, 0.35, 60, 71),
            (TalentTier.Journeyman, 0.50, 42, 59),
        };

        private static readonly (WeightClass wc, double share, int heightCm)[] Classes =
        {
            (WeightClass.Flyweight, 0.08, 166), (WeightClass.Bantamweight, 0.12, 170),
            (WeightClass.Featherweight, 0.14, 174), (WeightClass.Lightweight, 0.18, 177),
            (WeightClass.Welterweight, 0.17, 181), (WeightClass.Middleweight, 0.13, 185),
            (WeightClass.LightHeavyweight, 0.10, 189), (WeightClass.Heavyweight, 0.08, 193),
        };

        private static readonly Dictionary<Archetype, Dictionary<AttrId, int>> Shapes = new Dictionary<Archetype, Dictionary<AttrId, int>>
        {
            [Archetype.Boxer] = Shape((AttrId.Boxing, 14), (AttrId.Accuracy, 8), (AttrId.StrikeDefense, 8), (AttrId.Power, 4), (AttrId.Speed, 4),
                (AttrId.Kicks, -12), (AttrId.Takedowns, -14), (AttrId.TopControl, -10), (AttrId.Submissions, -14), (AttrId.SubmissionDefense, -8), (AttrId.Scrambles, -6)),
            [Archetype.Kickboxer] = Shape((AttrId.Kicks, 15), (AttrId.Boxing, 6), (AttrId.StrikeDefense, 6), (AttrId.Accuracy, 4), (AttrId.Speed, 4),
                (AttrId.Takedowns, -14), (AttrId.TopControl, -12), (AttrId.Submissions, -12), (AttrId.SubmissionDefense, -8), (AttrId.Scrambles, -6)),
            [Archetype.MuayThai] = Shape((AttrId.Kicks, 12), (AttrId.ClinchStriking, 15), (AttrId.Power, 3), (AttrId.Cardio, 3), (AttrId.Boxing, 2),
                (AttrId.Takedowns, -12), (AttrId.TopControl, -10), (AttrId.Submissions, -14), (AttrId.SubmissionDefense, -6)),
            [Archetype.Wrestler] = Shape((AttrId.Takedowns, 16), (AttrId.TakedownDefense, 14), (AttrId.TopControl, 12), (AttrId.Scrambles, 8), (AttrId.Strength, 6), (AttrId.Cardio, 6),
                (AttrId.Boxing, -8), (AttrId.Kicks, -12), (AttrId.Submissions, -4), (AttrId.Accuracy, -4)),
            [Archetype.Bjj] = Shape((AttrId.Submissions, 18), (AttrId.SubmissionDefense, 12), (AttrId.Scrambles, 8), (AttrId.TopControl, 6),
                (AttrId.Takedowns, -4), (AttrId.TakedownDefense, -6), (AttrId.Boxing, -10), (AttrId.Kicks, -10), (AttrId.Power, -6)),
            [Archetype.Sambo] = Shape((AttrId.Takedowns, 12), (AttrId.TopControl, 12), (AttrId.TakedownDefense, 10), (AttrId.Submissions, 8), (AttrId.SubmissionDefense, 8), (AttrId.Strength, 6),
                (AttrId.Kicks, -10), (AttrId.Boxing, -4)),
            [Archetype.Judo] = Shape((AttrId.Takedowns, 10), (AttrId.TakedownDefense, 12), (AttrId.Strength, 6), (AttrId.ClinchStriking, 4), (AttrId.Submissions, 4), (AttrId.TopControl, 4),
                (AttrId.Kicks, -10), (AttrId.Boxing, -6)),
            [Archetype.Brawler] = Shape((AttrId.Power, 14), (AttrId.Chin, 8), (AttrId.Aggression, 15), (AttrId.Heart, 6), (AttrId.Boxing, 4),
                (AttrId.Accuracy, -8), (AttrId.StrikeDefense, -10), (AttrId.FightIQ, -8), (AttrId.Submissions, -12), (AttrId.TakedownDefense, -4)),
            [Archetype.AllRounder] = Shape((AttrId.FightIQ, 4)),
        };

        private static readonly Dictionary<Archetype, string> StyleNames = new Dictionary<Archetype, string>
        {
            [Archetype.Boxer] = "Boxer", [Archetype.Kickboxer] = "Kickboxer", [Archetype.MuayThai] = "Muay Thai",
            [Archetype.Wrestler] = "Wrestler", [Archetype.Bjj] = "Jiu-jitsu", [Archetype.Sambo] = "Sambo",
            [Archetype.Judo] = "Judoka", [Archetype.Brawler] = "Brawler", [Archetype.AllRounder] = "All-rounder",
        };

        // Chance of each trait, and the trait it can't appear with.
        private static readonly (Trait trait, double chance, Trait? excludes)[] TraitOdds =
        {
            (Trait.EarlyBloomer, 0.08, Trait.LateBloomer), (Trait.LateBloomer, 0.10, Trait.EarlyBloomer),
            (Trait.GymRat, 0.15, Trait.PartyAnimal), (Trait.PartyAnimal, 0.10, Trait.GymRat),
            (Trait.FastLearner, 0.08, null),
            (Trait.IronChin, 0.07, Trait.GlassChin), (Trait.GlassChin, 0.07, Trait.IronChin),
            (Trait.Clutch, 0.08, Trait.FrontRunner), (Trait.FrontRunner, 0.08, Trait.Clutch),
            (Trait.Showman, 0.10, null),
            (Trait.Loyal, 0.12, Trait.Mercenary), (Trait.Mercenary, 0.12, Trait.Loyal),
            (Trait.InjuryProne, 0.06, Trait.Durable), (Trait.Durable, 0.08, Trait.InjuryProne),
        };

        private readonly Rng _rng;
        private readonly List<Region> _regions;
        private readonly HashSet<string> _usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _nextId = 1;

        public FighterGenerator(IEnumerable<Region> regions, Rng rng, IEnumerable<Fighter>? existing = null)
        {
            _regions = regions.ToList();
            if (_regions.Count == 0) throw new ArgumentException("Need at least one region.");
            _rng = rng;
            if (existing != null)
                foreach (var f in existing) _usedNames.Add(f.FullName);
        }

        public static TalentTier TierOf(int potential) =>
            potential >= 90 ? TalentTier.Generational
            : potential >= 82 ? TalentTier.Elite
            : potential >= 72 ? TalentTier.Contender
            : potential >= 60 ? TalentTier.Solid
            : TalentTier.Journeyman;

        public static bool IsGem(Fighter f) => f.Potential >= 82;

        /// <summary>A world population with ages spread from youth camps to veterans.</summary>
        public List<Fighter> GeneratePool(int count, int minAge = 14, int maxAge = 36)
        {
            var list = new List<Fighter>(count);
            for (int i = 0; i < count; i++) list.Add(Generate(_rng.Range(minAge, maxAge + 1)));
            return list;
        }

        /// <summary>One new fighter of the given age, optionally from a given region.</summary>
        /// <param name="style">Force an archetype, such as the style a camp teaches.</param>
        /// <param name="talentDensity">0 to 1. Chance to roll potential again and keep the better roll; strong camps attract talent.</param>
        public Fighter Generate(int age, string? regionId = null, Archetype? style = null, double talentDensity = 0)
        {
            var region = regionId != null ? _regions.First(r => r.Id == regionId) : PickRegion();
            var f = new Fighter
            {
                Age = age,
                WeeksToBirthday = _rng.Range(0, 52),
                RegionId = region.Id,
                Country = region.Country,
                Hometown = $"{_rng.Pick(region.Cities.ToArray())}, {region.Country}",
                Archetype = style ?? PickArchetype(region),
            };
            f.Style = StyleNames[f.Archetype];
            Name(f, region);
            f.Id = $"{Slug(f.FullName)}-{_nextId++}";

            f.Traits = RollTraits();
            Personas.RollTemperament(f);
            f.Potential = RollPotential();
            if (talentDensity > 0 && _rng.Chance(talentDensity)) f.Potential = Math.Max(f.Potential, RollPotential());
            f.PeakAge = f.Has(Trait.EarlyBloomer) ? _rng.Range(25, 27) : f.Has(Trait.LateBloomer) ? _rng.Range(31, 33) : (int)Math.Round(28.5 + _rng.Gaussian() * 1.2);

            Body(f);
            f.Ceiling = BuildCeiling(f);
            f.Attributes = Development.CurrentFromCeiling(f, _rng);
            if (age > f.PeakAge + 2) Development.ApplyYearsOfDecline(f, age - f.PeakAge - 2, _rng);
            History(f);
            Personas.Fill(f);
            return f;
        }

        // ------------------------------------------------------------------ pieces

        public IReadOnlyList<Region> Regions => _regions;
        public Rng Rng => _rng;

        /// <summary>A unique person's name from a region, for scouts, coaches and other staff.</summary>
        public (string first, string last) StaffName(string regionId)
        {
            var r = _regions.First(x => x.Id == regionId);
            var f = new Fighter();
            Name(f, r);
            return (f.FirstName, f.LastName);
        }

        public static string StyleName(Archetype a) => StyleNames[a];

        private Region PickRegion() => _regions[_rng.Weighted(_regions.Select(r => r.Weight).ToArray())];

        private Archetype PickArchetype(Region r)
        {
            if (r.Styles.Count == 0) return Archetype.AllRounder;
            var keys = r.Styles.Keys.ToArray();
            return keys[_rng.Weighted(keys.Select(k => r.Styles[k]).ToArray())];
        }

        private void Name(Fighter f, Region r)
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                f.FirstName = _rng.Pick(r.FirstNames.ToArray());
                f.LastName = _rng.Pick(r.LastNames.ToArray());
                if (_usedNames.Add(f.FullName)) return;
            }
            // Region is crowded: borrow a surname from anywhere in the world so the name stays unique.
            for (int attempt = 0; attempt < 2000; attempt++)
            {
                var other = _regions[_rng.Range(0, _regions.Count)];
                f.FirstName = _rng.Pick(r.FirstNames.ToArray());
                f.LastName = _rng.Pick(other.LastNames.ToArray());
                if (_usedNames.Add(f.FullName)) return;
            }
            throw new InvalidOperationException("Ran out of unique names. Add more names to data/regions.json.");
        }

        private List<Trait> RollTraits()
        {
            var traits = new List<Trait>();
            foreach (var (trait, chance, excludes) in TraitOdds)
            {
                if (excludes.HasValue && traits.Contains(excludes.Value)) continue;
                if (_rng.Chance(chance)) traits.Add(trait);
            }
            return traits;
        }

        private int RollPotential()
        {
            double roll = _rng.NextDouble();
            foreach (var (_, share, min, max) in Tiers)
            {
                if (roll < share) return _rng.Range(min, max + 1);
                roll -= share;
            }
            return _rng.Range(42, 60);
        }

        private void Body(Fighter f)
        {
            var c = Classes[_rng.Weighted(Classes.Select(x => x.share).ToArray())];
            f.WeightClass = c.wc;
            f.HeightCm = (int)Math.Round(c.heightCm + _rng.Gaussian() * 4);
            f.ReachCm = (int)Math.Round(f.HeightCm + 3 + _rng.Gaussian() * 5);
            double stance = _rng.NextDouble();
            bool kicker = f.Archetype == Archetype.Kickboxer || f.Archetype == Archetype.MuayThai;
            f.Stance = stance < (kicker ? 0.12 : 0.04) ? Stance.Switch : stance < 0.26 ? Stance.Southpaw : Stance.Orthodox;
        }

        private Attributes BuildCeiling(Fighter f)
        {
            var shape = Shapes[f.Archetype];
            var c = new Attributes();
            foreach (var id in Attributes.All)
            {
                shape.TryGetValue(id, out int offset);
                double spread = id == AttrId.Chin ? 10 : id == AttrId.Aggression || id == AttrId.Heart ? 12 : 6;
                c[id] = (int)Math.Round(f.Potential + offset + _rng.Gaussian() * spread);
            }

            if (f.Has(Trait.IronChin)) c.Chin += 12;
            if (f.Has(Trait.GlassChin)) c.Chin -= 15;
            if (f.Has(Trait.Clutch)) { c.Heart += 10; c.Composure += 6; }
            if (f.Has(Trait.FrontRunner)) { c.Heart -= 10; c.Composure -= 10; }
            if (f.Has(Trait.Showman)) c.Aggression += 10;
            if (f.Has(Trait.Durable)) c.Recovery += 8;
            if (f.Has(Trait.Hothead)) { c.Aggression += 8; c.Composure -= 8; }
            if (f.Has(Trait.Grinder)) { c.Cardio += 5; c.Heart += 4; }

            // Reach and size matter: long fighters get a little more out of their striking.
            int reachEdge = (f.ReachCm - f.HeightCm - 3) / 3;
            c.Boxing += reachEdge; c.Kicks += reachEdge;

            c[AttrId.Chin] = Math.Max(Development.MinChin + 10, c.Chin);

            // Nudge everything so the overall lands on the potential (clamping can pull it off).
            for (int pass = 0; pass < 4; pass++)
            {
                int diff = f.Potential - c.Overall;
                if (diff == 0) break;
                foreach (var id in Attributes.All)
                    if (id != AttrId.Chin && id != AttrId.Aggression) c[id] = c[id] + diff;
            }
            return c;
        }

        private void History(Fighter f)
        {
            int ovr = f.Attributes.Overall;
            double winP = Math.Max(0.25, Math.Min(0.92, 0.5 + (ovr - 50) / 45.0));
            if (f.Age >= 16)
            {
                int ams = _rng.Range(0, Math.Min(f.Age - 15, 5) * 3 + 1);
                for (int i = 0; i < ams; i++) { if (_rng.Chance(winP)) f.AmateurRecord.Wins++; else f.AmateurRecord.Losses++; }
            }
            if (f.Age >= 19 && ovr >= 40)
            {
                int pros = (int)Math.Max(0, (f.Age - 19) * 2.2 + _rng.Gaussian() * 3);
                for (int i = 0; i < pros; i++)
                {
                    if (_rng.Chance(0.015)) f.Record.Draws++;
                    else if (_rng.Chance(winP)) f.Record.Wins++;
                    else f.Record.Losses++;
                }
                f.CareerDamage = pros * _rng.Range(15, 45);
            }
            int fights = f.Record.Wins + f.Record.Losses;
            f.Hype = (int)Math.Max(0, Math.Min(90, fights == 0 ? _rng.Range(0, 8) : f.Record.Wins * 2.5 - f.Record.Losses * 2 + (ovr - 50) * 0.8 + (f.Has(Trait.Showman) ? 15 : 0)));
        }

        private static Dictionary<AttrId, int> Shape(params (AttrId id, int offset)[] items) => items.ToDictionary(x => x.id, x => x.offset);

        private static string Slug(string s)
        {
            var chars = s.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
            return new string(chars).Replace("--", "-").Trim('-');
        }
    }
}
