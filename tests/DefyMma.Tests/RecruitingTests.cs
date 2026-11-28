using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using DefyMma.Core.Util;
using Xunit;

namespace DefyMma.Tests
{
    public class RecruitingTests
    {
        internal static List<Region> Regions()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "data", "regions.json"))) dir = dir.Parent;
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            options.Converters.Add(new JsonStringEnumConverter());
            return JsonSerializer.Deserialize<List<Region>>(File.ReadAllText(Path.Combine(dir!.FullName, "data", "regions.json")), options)!;
        }

        private static GameWorld NewWorld(ulong seed = 1) => GameWorld.Create(Regions(), seed);

        [Fact]
        public void WorldHasCampsEverywhereFullOfUniqueKids()
        {
            var w = NewWorld();
            Assert.All(w.Regions, r => Assert.Contains(w.Camps, c => c.RegionId == r.Id));
            var kids = w.AllKids.ToList();
            Assert.True(kids.Count > 400);
            Assert.All(kids, k => Assert.InRange(k.Age, 13, 18));
            Assert.Equal(kids.Count, kids.Select(k => k.FullName).Distinct().Count());
            Assert.Equal(w.Camps.Count, w.Camps.Select(c => c.Name).Distinct().Count());
        }

        [Fact]
        public void SameSeedSameWorld()
        {
            var a = NewWorld(3); var b = NewWorld(3);
            for (int i = 0; i < 30; i++) { a.AdvanceWeek(); b.AdvanceWeek(); }
            Assert.Equal(a.AllKids.Select(k => k.FullName + k.Attributes.Overall), b.AllKids.Select(k => k.FullName + k.Attributes.Overall));
            Assert.Equal(a.News.Select(n => n.Text), b.News.Select(n => n.Text));
        }

        private static double AverageError(double skill, int looks, double optimism = 0, AttrGroup? specialty = null, Func<Fighter, bool>? filter = null)
        {
            var gen = new FighterGenerator(Regions(), new Rng(11));
            var rng = new Rng(12);
            var scout = new Scout { Name = "Test", Skill = skill, Optimism = optimism, Specialty = specialty, HomeRegionId = "nowhere" };
            var kids = gen.GeneratePool(600, 16, 16).Where(filter ?? (_ => true)).ToList();
            double total = 0;
            foreach (var k in kids)
            {
                var intel = new FighterIntel { FighterId = k.Id };
                for (int i = 0; i < looks; i++) Scouting.Observe(scout, k, intel, "elsewhere", i, false, rng);
                total += intel.Potential.Mean - k.Potential;
            }
            return total / kids.Count;
        }

        private static double AverageAbsError(double skill, int looks)
        {
            var gen = new FighterGenerator(Regions(), new Rng(11));
            var rng = new Rng(12);
            var scout = new Scout { Name = "Test", Skill = skill, HomeRegionId = "nowhere" };
            double total = 0; int inRange = 0;
            var kids = gen.GeneratePool(600, 16, 16);
            foreach (var k in kids)
            {
                var intel = new FighterIntel { FighterId = k.Id };
                for (int i = 0; i < looks; i++) Scouting.Observe(scout, k, intel, "elsewhere", i, false, rng);
                total += Math.Abs(intel.Potential.Mean - k.Potential);
                var (lo, hi) = intel.Potential.Range();
                if (k.Potential >= lo && k.Potential <= hi) inRange++;
            }
            Assert.True(inRange / (double)kids.Count > 0.55, $"truth inside the range only {inRange} of {kids.Count}");
            return total / kids.Count;
        }

        [Fact]
        public void MoreLooksAndBetterScoutsSeeMoreClearly()
        {
            double greenOnce = AverageAbsError(0.3, 1);
            double greenMany = AverageAbsError(0.3, 12);
            double eliteOnce = AverageAbsError(0.9, 1);
            double eliteMany = AverageAbsError(0.9, 12);
            Assert.True(greenMany < greenOnce * 0.5, $"green {greenOnce:0.0} -> {greenMany:0.0}");
            Assert.True(eliteOnce < greenOnce * 0.6, $"elite {eliteOnce:0.0} vs green {greenOnce:0.0}");
            Assert.True(eliteMany < 3, $"elite after 12 looks still off by {eliteMany:0.0}");
        }

        [Fact]
        public void ScoutsHaveBiases()
        {
            Assert.InRange(AverageError(0.6, 10), -1.0, 1.0);
            Assert.True(AverageError(0.6, 10, optimism: 3) > 2);
            double grapplersByWrestlingScout = AverageError(0.6, 10, specialty: AttrGroup.Grappling,
                filter: f => f.Archetype == Archetype.Wrestler || f.Archetype == Archetype.Bjj || f.Archetype == Archetype.Sambo);
            Assert.True(grapplersByWrestlingScout > 1.5, $"grappling scout overrates grapplers by only {grapplersByWrestlingScout:0.0}");
        }

        [Fact]
        public void TraitsGetSpottedOverTime()
        {
            var gen = new FighterGenerator(Regions(), new Rng(13));
            var rng = new Rng(14);
            var scout = new Scout { Name = "Test", Skill = 0.6, HomeRegionId = "x" };
            var kids = gen.GeneratePool(400, 15, 15).Where(k => k.Traits.Count > 0).ToList();
            int Found(int looks) => kids.Sum(k =>
            {
                var intel = new FighterIntel();
                for (int i = 0; i < looks; i++) Scouting.Observe(scout, k, intel, "y", i, false, rng);
                return intel.KnownTraits.Count;
            });
            int total = kids.Sum(k => k.Traits.Count);
            Assert.True(Found(1) < total * 0.4);
            Assert.True(Found(10) > total * 0.85);
        }

        [Fact]
        public void KidsWeighMoneyReputationAndHome()
        {
            var w = NewWorld(5);
            var kid = w.AllKids.First(k => !k.Has(Trait.Loyal) && !k.Has(Trait.Mercenary));
            int ask = Recruiting.AskingStipend(kid);
            double low = w.Preview(kid, ask / 2, null, Promise.None).Score;
            double fair = w.Preview(kid, ask, null, Promise.None).Score;
            double rich = w.Preview(kid, ask * 2, null, Promise.None).Score;
            double promised = w.Preview(kid, ask, null, Promise.TitleShotBy25).Score;
            Assert.True(low < fair && fair < rich);
            Assert.True(promised > fair);

            var camp = w.CampOf(kid)!;
            var farCamp = w.Camps.First(c => c.RegionId != camp.RegionId && c.Quality <= camp.Quality);
            Assert.True(w.Preview(kid, ask, farCamp, Promise.None).Score < fair);

            kid.Traits.Add(Trait.Mercenary);
            Assert.True(w.Preview(kid, ask * 2, null, Promise.None).Score - w.Preview(kid, ask, null, Promise.None).Score > rich - fair);
        }

        [Fact]
        public void OffersGetAnswersAndSignedKidsAreOffLimits()
        {
            var w = NewWorld(6);
            var kid = w.AllKids.First();
            var result = w.MakeOffer(kid, Recruiting.AskingStipend(kid) * 3, null, Promise.TitleShotBy25);
            Assert.True(result.Ok, result.Message);
            for (int i = 0; i <= Recruiting.DecisionWeeks; i++) w.AdvanceWeek();
            Assert.DoesNotContain(w.Offers, o => o.FighterId == kid.Id);
            var deal = w.DealFor(kid.Id);
            Assert.NotNull(deal);
            Assert.False(w.MakeOffer(kid, 5000, null, Promise.None).Ok);
            if (deal!.PromotionId == w.Player.Id) Assert.Contains(w.News, n => n.Text.StartsWith("SIGNED"));
        }

        [Fact]
        public void RivalsRecruitTheBestKids()
        {
            var w = NewWorld(7);
            for (int i = 0; i < 52; i++) w.AdvanceWeek();
            var rivals = w.Promotions.Where(p => !p.IsPlayer).ToList();
            int signed = rivals.Sum(p => p.Deals.Count + p.Graduates.Count);
            Assert.True(signed >= 5, $"rivals only signed {signed}");
            var signedKids = rivals.SelectMany(p => p.Deals).Select(d => w.FighterById(d.FighterId)).Where(f => f != null).ToList();
            Assert.True(signedKids.Average(f => f!.Potential) > 72);
        }

        [Fact]
        public void NewYearGraduatesOldKidsAndBringsNewOnes()
        {
            var w = NewWorld(8);
            var kid = w.AllKids.First(k => k.Age == 18);
            w.MakeOffer(kid, Recruiting.AskingStipend(kid) * 4, null, Promise.TitleShotBy25);
            for (int i = 0; i < 52; i++) w.AdvanceWeek();
            Assert.All(w.AllKids, k => Assert.InRange(k.Age, 13, 18));
            Assert.Contains(w.AllKids, k => k.Age <= 14);
            if (w.Player.Graduates.Contains(kid)) Assert.Null(w.DealFor(kid.Id));
            Assert.True(w.FreeAgents.Count > 0);
        }

        [Fact]
        public void ScoutsAndStipendsCostMoney()
        {
            var w = NewWorld(9);
            long before = w.Player.Money;
            int costs = w.WeeklyCosts;
            w.AdvanceWeek();
            Assert.Equal(before - costs, w.Player.Money);
        }
    }
}
