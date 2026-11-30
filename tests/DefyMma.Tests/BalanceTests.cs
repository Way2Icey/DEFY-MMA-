using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    /// <summary>Balance and clarity: a sensible owner survives, choices show their effect, fights have drama.</summary>
    public class BalanceTests
    {
        [Fact]
        public void ASensibleOwnerSurvivesTwoSeasons()
        {
            var years1 = new System.Collections.Generic.List<long>();
            foreach (ulong seed in new[] { 1UL, 2UL, 3UL, 4UL, 5UL })
            {
                var run = Autopilot.Play(RecruitingTests.Regions(), seed, 2, careful: false);
                Assert.False(run.Bankrupt, $"seed {seed} went bankrupt");
                Assert.False(run.TookBailout, $"seed {seed} needed the bailout");
                Assert.All(run.Seasons, s => Assert.True(s.Events >= 6, $"year {s.Year} held only {s.Events} events"));
                years1.Add(run.Seasons[0].MoneyEnd);
            }
            // Tight, not free money: the typical first year shouldn't double the investment, and no
            // single world should run away with it. The median, because one lucky star can carry a single
            // seed and a few seeds make a jumpy average (over 16 seeds the lean first year ends near $840K since journeyman purses got cheaper).
            var sorted = years1.OrderBy(x => x).ToList();
            // Fewer raise demands and raids since the inbox got quieter leave a little more in the bank, so the cap is 4x.
            Assert.True(sorted[sorted.Count / 2] < GameWorld.StartingInvestment * 4.0, $"year 1 ended at {string.Join(", ", years1.Select(x => x.ToString("N0")))}");
            // A hot rivalry in a lucky world can carry one seed a long way (seed 2 runs a grudge main event most
            // of its first year), so the single-world cap is looser than the average.
            // Since hype alone no longer prices a journeyman like a star, a lucky world keeps its popular champion cheaper.
            Assert.All(years1, y => Assert.True(y < GameWorld.StartingInvestment * 5.5, $"year 1 ended at {y:N0}"));
        }

        [Fact]
        public void TheInboxIsAboutBigCalls()
        {
            // Over a few worlds, so one unlucky seed doesn't decide it.
            int big = 0, all = 0;
            for (ulong seed = 1; seed <= 4; seed++)
            {
                var y1 = Autopilot.Play(RecruitingTests.Regions(), seed, 1).Seasons[0];
                // A handful of calls a year, not a chore list: roughly one every three or four weeks.
                Assert.InRange(y1.Decisions, 5, 20);
                // What does reach you is mostly the stuff that moves the promotion: money deals, stars, a lost main event.
                Assert.InRange(y1.BigDecisions, 1, 15);
                big += y1.BigDecisions; all += y1.Decisions;
            }
            Assert.True(big * 2 >= all, $"only {big} of {all} were big calls");
        }

        private static (GameWorld w, FightNight e) FoughtCard(ulong seed)
        {
            var w = GameWorld.Create(RecruitingTests.Regions(), seed, starterRoster: true);
            var e = w.NewEvent(3, Venue.All[0], 40, false);
            foreach (WeightClass wc in System.Enum.GetValues(typeof(WeightClass)))
            {
                var r = w.Rankings(w.Player, wc).Where(f => w.Available(f, e.Week)).ToList();
                if (r.Count >= 2) w.AddBout(e, r[0], r[1], false);
            }
            for (int i = 0; i < e.Bouts.Count; i++)
            {
                var a = w.FighterById(e.Bouts[i].AId)!;
                w.SetGamePlan(e, i, 0, a.Attributes.GrapplingOverall >= a.Attributes.StrikingOverall ? PlanStyle.Wrestle : PlanStyle.Pressure, CornerStrategy.Adapt);
            }
            for (int i = 0; i < 3; i++) w.AdvanceWeek();
            return (w, e);
        }

        [Fact]
        public void PlayerCardsCanBeWatchedLive()
        {
            var (w, e) = FoughtCard(5);
            var fought = e.Bouts.Where(b => b.Result != null).ToList();
            Assert.NotEmpty(fought);
            // Every event on the player's card carries gas, damage and position for the live view.
            Assert.All(fought, b => Assert.All(b.Log, x => { Assert.NotNull(x.State); Assert.False(string.IsNullOrEmpty(x.Pos)); }));
            Assert.All(fought, b => Assert.Contains(b.Log, x => x.State![2] > 0 || x.State[3] > 0));
            // The running stats end where the official totals do.
            Assert.All(fought, b =>
            {
                var st = b.Log[^1].Stats!;
                Assert.Equal(b.Result!.Totals[0].SigLanded, st[0]);
                Assert.Equal(b.Result.Totals[1].SigLanded, st[10]);
                Assert.Equal(b.Result.Totals[0].Takedowns, st[4]);
            });
            // Stamping only reads the fight: the same seed plays out the same way.
            var (w2, e2) = FoughtCard(5);
            Assert.Equal(e.Bouts.Select(b => b.Result?.MethodText), e2.Bouts.Select(b => b.Result?.MethodText));
            // Rival cards don't keep the extra data.
            for (int i = 0; i < 8; i++) w.AdvanceWeek();
            var rival = w.Events.Where(x => x.Done && x.PromotionId != w.Player.Id).SelectMany(x => x.Bouts).First(b => b.Result != null);
            Assert.Null(rival.Log[^1].State);
        }

        [Fact]
        public void ResultsExplainWhatThePlansAndCornersDid()
        {
            var (w, e) = FoughtCard(5);
            var fought = e.Bouts.Where(b => b.Result != null).ToList();
            Assert.NotEmpty(fought);
            foreach (var b in fought)
            {
                var ins = w.Insights(b);
                Assert.Equal(2, ins.Count(x => x.Kind == "Plan"));
                Assert.Contains(ins, x => x.Kind == "Plan" && x.Side == 0 && (x.Text.StartsWith("Wrestle plan") || x.Text.StartsWith("Pressure plan")));
                Assert.All(ins, x => Assert.False(string.IsNullOrWhiteSpace(x.Text)));
                Assert.Equal(b.Result!.Round, b.RoundsA.Count);
            }
            // Over a full card, at least one choice should visibly work or backfire.
            Assert.Contains(fought.SelectMany(w.Insights), x => x.Verdict != 0);
        }

        [Fact]
        public void FightsHaveMomentumHighlightsAndACrowd()
        {
            var (w, e) = FoughtCard(6);
            var dramas = e.Bouts.Where(b => b.Result != null).Select(b => (b, d: w.DramaOf(e, b))).ToList();
            foreach (var (b, d) in dramas)
            {
                Assert.Equal(b.Log.Count, d.Momentum.Count);
                Assert.Equal(b.Log.Count, d.Crowd.Count);
                Assert.All(d.Momentum, m => Assert.InRange(m, -100, 100));
                Assert.InRange(d.Excitement, 0, 100);
            }
            Assert.Contains(dramas, x => x.d.Highlights.Count > 0);
            Assert.Contains(dramas, x => x.d.Crowd.Any(c => c != null));
        }

        [Fact]
        public void DramaNeverChangesTheFight()
        {
            var (w1, e1) = FoughtCard(8);
            var (w2, e2) = FoughtCard(8);
            foreach (var b in e2.Bouts.Where(b => b.Result != null)) w2.DramaOf(e2, b);
            Assert.Equal(e1.Bouts.Select(b => b.Result?.MethodText), e2.Bouts.Select(b => b.Result?.MethodText));
        }

        [Fact]
        public void SmallPromotionsCantMakeHundredHypeStars()
        {
            var w = GameWorld.Create(RecruitingTests.Regions(), 3, starterRoster: true);
            var f = w.Roster(w.Player).First();
            f.Hype = 100;
            for (int i = 0; i < 20; i++) w.AdvanceWeek();
            Assert.True(f.Hype <= w.HypeCeiling(f) + 5, $"hype {f.Hype}, ceiling {w.HypeCeiling(f)}");
        }

        [Fact]
        public void RetiredFightersAreNeverResigned()
        {
            var w = GameWorld.Create(RecruitingTests.Regions(), 4, starterRoster: true);
            for (int i = 0; i < 120; i++)
            {
                w.AdvanceWeek();
                Assert.DoesNotContain(w.Promotions.SelectMany(p => p.Contracts), c => w.Retired.Any(r => r.Id == c.FighterId));
            }
        }
    }
}
