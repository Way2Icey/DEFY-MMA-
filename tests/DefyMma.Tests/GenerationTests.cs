using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;
using Xunit;

namespace DefyMma.Tests
{
    public class GenerationTests
    {
        private static readonly Lazy<List<Region>> Regions = new Lazy<List<Region>>(() =>
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "data", "regions.json"))) dir = dir.Parent;
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            options.Converters.Add(new JsonStringEnumConverter());
            return JsonSerializer.Deserialize<List<Region>>(File.ReadAllText(Path.Combine(dir!.FullName, "data", "regions.json")), options)!;
        });

        private static FighterGenerator Gen(ulong seed) => new FighterGenerator(Regions.Value, new Rng(seed));

        [Fact]
        public void SameSeedMakesTheSameWorld()
        {
            var a = Gen(5).GeneratePool(200);
            var b = Gen(5).GeneratePool(200);
            Assert.Equal(a.Select(f => $"{f.FullName}|{f.Age}|{f.Potential}|{f.Attributes.Overall}|{string.Join(",", f.Traits)}"),
                         b.Select(f => $"{f.FullName}|{f.Age}|{f.Potential}|{f.Attributes.Overall}|{string.Join(",", f.Traits)}"));
        }

        [Fact]
        public void EveryFighterHasAUniqueName()
        {
            var pool = Gen(1).GeneratePool(4000);
            Assert.Equal(pool.Count, pool.Select(f => f.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(pool.Count, pool.Select(f => f.Id).Distinct().Count());
        }

        [Fact]
        public void GemsAreRare()
        {
            var pool = Gen(2).GeneratePool(10000);
            double gems = pool.Count(FighterGenerator.IsGem) / (double)pool.Count;
            double generational = pool.Count(f => FighterGenerator.TierOf(f.Potential) == TalentTier.Generational) / (double)pool.Count;
            Assert.InRange(gems, 0.02, 0.045);
            Assert.InRange(generational, 0.001, 0.01);
        }

        [Fact]
        public void YoungAndAlreadyGoodIsRare()
        {
            var young = Gen(3).GeneratePool(20000, 14, 20);
            double share = young.Count(f => f.Attributes.Overall >= 65) / (double)young.Count;
            Assert.True(share > 0, "it should still happen sometimes");
            Assert.True(share < 0.02, $"{share:P1} of 14 to 20 year olds are already 65+");
            // And when it happens it's nearly always a real talent.
            Assert.All(young.Where(f => f.Attributes.Overall >= 65), f => Assert.True(f.Potential >= 68, $"{f.FullName} potential {f.Potential}"));
        }

        [Fact]
        public void CeilingMatchesPotentialAndCurrentStaysUnderIt()
        {
            foreach (var f in Gen(4).GeneratePool(2000))
            {
                Assert.InRange(f.Ceiling.Overall, f.Potential - 4, f.Potential + 2);
                foreach (var id in Attributes.All) Assert.True(f.Attributes[id] <= f.Ceiling[id], $"{f.FullName} {id}");
            }
        }

        [Fact]
        public void StylesShapeTheCeiling()
        {
            var pool = Gen(6).GeneratePool(6000);
            var wrestlers = pool.Where(f => f.Archetype == Archetype.Wrestler).ToList();
            var boxers = pool.Where(f => f.Archetype == Archetype.Boxer).ToList();
            Assert.True(wrestlers.Average(f => f.Ceiling.Takedowns - f.Ceiling.Boxing) > 15);
            Assert.True(boxers.Average(f => f.Ceiling.Boxing - f.Ceiling.Takedowns) > 15);
        }

        [Fact]
        public void KidsGrowTowardTheirPotential()
        {
            var rng = new Rng(7);
            var kids = Gen(7).GeneratePool(150, 15, 15);
            foreach (var f in kids)
            {
                int start = f.Attributes.Overall;
                for (int w = 0; w < 52 * 11; w++) Development.AdvanceWeek(f, TrainingFocus.Balanced, 0.6, rng);
                Assert.Equal(26, f.Age);
                Assert.True(f.Attributes.Overall > start + 5, $"{f.FullName}: {start} -> {f.Attributes.Overall}");
                Assert.True(f.Attributes.Overall >= f.Potential * 0.88, $"{f.FullName}: {f.Attributes.Overall} of {f.Potential}");
                foreach (var id in Attributes.All) Assert.True(f.Attributes[id] <= f.Ceiling[id]);
            }
        }

        [Fact]
        public void VeteransDecline()
        {
            var rng = new Rng(8);
            var vets = Gen(8).GeneratePool(100, 33, 33);
            foreach (var f in vets)
            {
                int before = f.Attributes.PhysicalOverall;
                for (int w = 0; w < 52 * 4; w++) Development.AdvanceWeek(f, TrainingFocus.Balanced, 0.6, rng);
                if (f.PeakAge <= 30) Assert.True(f.Attributes.PhysicalOverall < before, $"{f.FullName} peak {f.PeakAge}: {before} -> {f.Attributes.PhysicalOverall}");
            }
        }

        [Fact]
        public void GymRatsOutgrowPartyAnimals()
        {
            double Grow(Trait trait)
            {
                var rng = new Rng(9);
                double total = 0;
                foreach (var f in Gen(9).GeneratePool(200, 16, 16))
                {
                    f.Traits.RemoveAll(t => t == Trait.GymRat || t == Trait.PartyAnimal);
                    f.Traits.Add(trait);
                    int start = f.Attributes.Overall;
                    for (int w = 0; w < 52 * 3; w++) Development.AdvanceWeek(f, TrainingFocus.Balanced, 0.6, rng);
                    total += f.Attributes.Overall - start;
                }
                return total;
            }
            Assert.True(Grow(Trait.GymRat) > Grow(Trait.PartyAnimal) * 1.2);
        }

        [Fact]
        public void BeatingsWearTheChinDown()
        {
            var f = Gen(10).Generate(25);
            var opp = Gen(11).Generate(25);
            int chin = f.Attributes.Chin, losses = f.Record.Losses;
            var loss = new FightResult { Winner = 1, Method = FinishMethod.KO };
            for (int i = 0; i < 40; i++) Development.RecordFight(f, opp, loss, 0, 60, new Rng((ulong)i));
            Assert.True(chin > Development.MinChin);
            Assert.Equal(Development.MinChin, f.Attributes.Chin); // 40 knockouts take it all the way down, but no lower
            Assert.Equal(losses + 40, f.Record.Losses);
        }
    }
}
