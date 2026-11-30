using System.Linq;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    public class StoryTests
    {
        private static GameWorld _two;
        /// <summary>One world run for two years, shared by the tests that only read it.</summary>
        private static GameWorld TwoYears()
        {
            if (_two != null) return _two;
            var w = GameWorld.Create(RecruitingTests.Regions(), 11, starterRoster: true);
            for (int i = 0; i < 104; i++) w.AdvanceWeek();
            return _two = w;
        }

        [Fact]
        public void EveryFightIsWrittenIntoBothHistories()
        {
            var w = TwoYears();
            var fought = w.Pros.Where(f => f.Fights.Count > 0).ToList();
            Assert.True(fought.Count > 100);
            foreach (var f in fought.Take(60))
                foreach (var x in f.Fights)
                {
                    var o = w.FighterById(x.OpponentId)!;
                    var mirror = o.Fights.Single(y => y.OpponentId == f.Id && y.Week == x.Week);
                    Assert.Equal(x.Result == "W" ? "L" : x.Result == "L" ? "W" : "D", mirror.Result);
                }
        }

        [Fact]
        public void LongCareersGrowManyKindsOfStory()
        {
            var w = TwoYears();
            var kinds = w.Arcs.Select(a => a.Kind).Distinct().ToList();
            Assert.True(kinds.Count >= 5, "kinds: " + string.Join(", ", kinds));
            Assert.Contains(w.Arcs, a => a.Kind == ArcKind.Comeback && !a.Active);
            Assert.Contains(w.Arcs, a => a.Kind == ArcKind.Reign && a.Chapters.Count >= 3);
            Assert.All(w.Arcs.Where(a => !a.Active), a => Assert.False(string.IsNullOrEmpty(a.Ending)));
            // Stories add hype, but it shouldn't run away.
            Assert.True(w.Pros.Average(f => f.Hype) < 60, $"average hype {w.Pros.Average(f => f.Hype):0}");
        }

        [Fact]
        public void ThePressCoversFightsAndCallouts()
        {
            var w = TwoYears();
            Assert.Contains(w.Press, p => p.Kind == PressKind.Preview);
            Assert.Contains(w.Press, p => p.Kind == PressKind.PressConference);
            Assert.Contains(w.Press, p => p.Kind == PressKind.Recap);
            Assert.Contains(w.Press, p => p.Kind == PressKind.Callout);
            Assert.All(w.Press, p => Assert.NotEmpty(p.Body));
            Assert.Equal(w.Press.Count, w.Press.Select(p => p.Id).Distinct().Count());
        }

        [Fact]
        public void GrudgesAndCalloutsMakeFansAndFightersWantIt()
        {
            var w = GameWorld.Create(RecruitingTests.Regions(), 12, starterRoster: true);
            for (int i = 0; i < 156 && !w.Arcs.Any(a => a.Active && a.Kind == ArcKind.Grudge); i++) w.AdvanceWeek();
            var g = w.Arcs.First(a => a.Active && a.Kind == ArcKind.Grudge);
            var a1 = w.FighterById(g.FighterId)!; var b1 = w.FighterById(g.OtherId)!;
            Assert.Contains(w.Fans(a1, b1, false).Reasons, r => r.StartsWith("Grudge match"));

            for (int i = 0; i < 156 && w.Callouts.Count == 0; i++) w.AdvanceWeek();
            var (callerId, targetId) = w.Callouts.First();
            var caller = w.FighterById(callerId)!; var target = w.FighterById(targetId)!;
            var e = new FightNight { Name = "Test", PromotionId = w.EmployerOf(caller)!.Id, Week = w.Week + 6 };
            var ans = w.AskFighter(caller, target, e, false, true);
            Assert.True(ans.Wanted);
            Assert.Equal(BoutStance.Accept, ans.Stance);
            Assert.Contains(w.Wants(caller), x => x.Contains(target.FullName));
        }

        [Fact]
        public void OddsFavorTheBetterFighter()
        {
            var w = GameWorld.Create(RecruitingTests.Regions(), 3, starterRoster: true);
            var a = w.Pros[0]; var b = w.Pros[1];
            a.Attributes = b.Attributes.Shifted(10); a.Elo = 1600; b.Elo = 1400;
            var (oa, ob) = w.Odds(a, b);
            Assert.StartsWith("-", oa);
            Assert.StartsWith("+", ob);
        }
    }
}
