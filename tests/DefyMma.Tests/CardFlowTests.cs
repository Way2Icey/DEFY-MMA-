using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    public class CardFlowTests
    {
        private static GameWorld NewWorld(ulong seed = 3) => GameWorld.Create(RecruitingTests.Regions(), seed, starterRoster: true);

        private static (Fighter a, Fighter b, Fighter c) Trio(GameWorld w)
        {
            foreach (WeightClass wc in System.Enum.GetValues(typeof(WeightClass)))
            {
                var r = w.Rankings(w.Player, wc).ToList();
                if (r.Count < 2) continue;
                // Sign a third so the division can have a champion who isn't in the fight.
                var fa = w.FreeAgents.FirstOrDefault(f => f.WeightClass == wc);
                if (fa == null) continue;
                w.SignContract(fa, w.Player, 1000, 1000, 4);
                return (fa, r[0], r[1]);
            }
            throw new System.Exception("no division to build");
        }

        [Fact]
        public void MoneyDemandsBookTheFightAndCallLater()
        {
            var w = NewWorld();
            var (_, a, b) = Trio(w);
            a.Traits = new() { Trait.Mercenary };
            b.Traits = new();
            // Short notice + headliner + mercenary: they will want more money.
            var e = w.NewEvent(2, Venue.All[0], 30, false);
            BoutProposal? pr = null;
            for (int i = 0; i < 10 && (pr == null || pr.AnswerA.Stance != BoutStance.Demand || pr.Declined); i++)
            {
                if (i > 0) { e.Week++; w.Events.Remove(e); e = w.NewEvent(2, Venue.All[0], 30, false); }
                pr = w.ProposeBout(e, a, b, false, out var err);
                Assert.Null(err);
                if (pr.AnswerA.Stance != BoutStance.Demand || pr.Declined) w.AdvanceWeek();
            }
            Assert.Equal(BoutStance.Demand, pr!.AnswerA.Stance);
            int open = w.OpenDecisions.Count();
            Assert.Null(w.BookWithHoldouts(pr));
            Assert.Single(e.Bouts);
            var d = w.OpenDecisions.Single(x => x.Kind == "Holdout");
            Assert.Equal(open + 1, w.OpenDecisions.Count());
            // Paying keeps them on the card at the higher purse.
            w.Answer(d.Id, 0);
            Assert.Single(e.Bouts);
            Assert.Equal(pr.AnswerA.ExtraPurse, e.Bouts[0].ExtraA);
        }

        [Fact]
        public void InterimTitleCrownsAnInterimChampion()
        {
            var w = NewWorld(5);
            var (a, b, c) = Trio(w);
            var wc = a.WeightClass;
            w.Player.Money += 1_000_000;
            if (!w.Player.Belts.Contains(wc)) Assert.Null(w.BuyBelt(wc));
            w.Player.Champions[wc] = a.Id;
            var e = w.NewEvent(3, Venue.All[0], 30, false);
            Assert.Null(w.AddBout(e, b, c, false));
            // The champion isn't in it: a title fight is refused, an interim one is fine.
            Assert.NotNull(w.SetBoutTitle(e, 0, 1));
            Assert.Null(w.SetBoutTitle(e, 0, 2));
            Assert.Equal(5, e.Bouts[0].Rounds);
            for (int i = 0; i < 4 && !e.Done; i++) { foreach (var d in w.OpenDecisions.Where(d => d.Kind == "ShortCard").ToList()) w.Answer(d.Id, 1); w.AdvanceWeek(); }
            var bout = e.Bouts[0];
            if (bout.Cancelled || bout.Result!.Winner < 0) return; // a missed weight or a draw leaves it open
            var winner = bout.Result.Winner == 0 ? b : c;
            Assert.Equal(winner.Id, w.Player.InterimChampions[wc]);
            Assert.Equal(a.Id, w.Player.Champions[wc]);
        }

        [Fact]
        public void ThePromoterPicksTheNightBonuses()
        {
            var w = NewWorld(7);
            var e = w.NewEvent(3, Venue.All[0], 40, false);
            foreach (WeightClass wc in System.Enum.GetValues(typeof(WeightClass)))
            {
                var r = w.Rankings(w.Player, wc).Where(f => w.Available(f, e.Week)).ToList();
                if (r.Count >= 2) w.AddBout(e, r[0], r[1], false);
            }
            Assert.Null(w.SetBonuses(e, 10_000, 5_000, 2));
            for (int i = 0; i < 4 && !e.Done; i++) w.AdvanceWeek();
            Assert.True(e.Done);
            var fought = Enumerable.Range(0, e.Bouts.Count).Where(i => e.Bouts[i].Result != null && e.Bouts[i].Result!.Winner >= 0).ToList();
            Assert.True(fought.Count >= 2);
            long bank = w.Player.Money;
            long before = e.Finances!.PerformanceBonuses;
            // No Fight of the Night and one Performance award: 5,000 in all.
            Assert.Null(w.ChooseAwards(e, -1, new List<int> { fought[1] }));
            Assert.Equal(5_000, e.Finances.PerformanceBonuses);
            Assert.Equal(bank + before - 5_000, w.Player.Money);
            var (fotn, potn) = w.AwardsAll(e);
            Assert.Null(fotn);
            Assert.Equal(e.Bouts[fought[1]], potn.Single());
            // Too many Performance awards is refused.
            Assert.NotNull(w.ChooseAwards(e, fought[0], new List<int> { fought[0], fought[1], 99 }));
        }

        [Fact]
        public void CoachesDrawUpThePlans()
        {
            var w = NewWorld(9);
            var (a, b, _) = Trio(w);
            var e = w.NewEvent(3, Venue.All[0], 30, false);
            Assert.Equal(PlanStyle.Natural, w.CoachPlan(a, b, e)); // no coach yet
        }

        [Fact]
        public void TheMarketHasAMiddle()
        {
            var w = NewWorld(11);
            foreach (WeightClass wc in System.Enum.GetValues(typeof(WeightClass)))
                Assert.True(w.FreeAgents.Count(f => f.WeightClass == wc && f.Attributes.Overall >= 52 && f.Attributes.Overall <= 66) >= 6, $"{wc} has no middle");
            // Asking prices climb steadily with ability: no cliff between neighbours.
            var mid = w.FreeAgents.Where(f => f.Attributes.Overall >= 50 && f.Attributes.Overall <= 66 && f.Hype < 35).OrderBy(f => f.Attributes.Overall).ToList();
            Assert.All(mid, f => Assert.True(Agents.AskingShow(f, false) < 15_000, $"{f.FullName} OVR {f.Attributes.Overall} asks {Agents.AskingShow(f, false)}"));
        }

        [Fact]
        public void AThinCardIsPushedBackOnceThenRuns()
        {
            var w = NewWorld(13);
            var (_, a, b) = Trio(w);
            var e = w.NewEvent(3, Venue.All[0], 30, false);
            Assert.Null(w.AddBout(e, a, b, false));
            int start = e.Week;
            for (int i = 0; i < 12 && !e.Done; i++) w.AdvanceWeek();
            Assert.True(e.Done);
            Assert.Equal(start + 3, e.Week);
            Assert.Equal(1, e.Postponed);
        }

        [Fact]
        public void AnEmptyCardNeverRuns()
        {
            var w = NewWorld(14);
            var e = w.NewEvent(3, Venue.All[0], 30, false);
            int rep = w.Player.Reputation;
            for (int i = 0; i < 4; i++) w.AdvanceWeek();
            Assert.False(e.Done);
            Assert.Equal(1, e.Postponed);
            Assert.True(w.Player.Reputation >= rep - 1);
        }
    }
}
