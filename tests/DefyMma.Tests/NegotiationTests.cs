using System.Linq;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    public class NegotiationTests
    {
        private static GameWorld NewWorld(ulong seed = 3) => GameWorld.Create(RecruitingTests.Regions(), seed, starterRoster: true);

        private static (Fighter a, Fighter b) MyPair(GameWorld w)
        {
            foreach (WeightClass wc in System.Enum.GetValues(typeof(WeightClass)))
            {
                var r = w.Rankings(w.Player, wc).ToList();
                if (r.Count >= 2) return (r[0], r[1]);
            }
            throw new System.Exception("no pair");
        }

        [Fact]
        public void FansWantStarsTitlesAndGrudges()
        {
            var w = NewWorld();
            var (a, b) = MyPair(w);
            a.Hype = b.Hype = 10;
            var dull = w.Fans(a, b, false);
            a.Hype = b.Hype = 85;
            var big = w.Fans(a, b, true);
            Assert.True(big.Score >= 80, $"star title fight scored {big.Score}");
            Assert.True(big.Score > dull.Score + 40);
            Assert.Contains("Title fight", big.Reasons);
            Assert.Equal(10, big.Bars().Length);

            a.Hype = b.Hype = 30;
            int before = w.Fans(a, b, false).Score;
            w.AddHeat(a, b, 40);
            Assert.True(w.Fans(a, b, false).Score >= before + 10);
            var top = w.FanWishlist(w.Player, a.WeightClass, 1)[0];
            Assert.True((top.a == a && top.b == b) || (top.a == b && top.b == a));
        }

        [Fact]
        public void FrontRunnersDuckDangerAndClutchFightersDont()
        {
            var w = NewWorld();
            var (a, b) = MyPair(w);
            var e = w.NewEvent(6, Venue.All[0], 30, false);
            b.Elo = a.Elo + 300;
            a.Traits = new() { Trait.FrontRunner };
            a.Attributes[AttrId.Heart] = 20;
            int ducks = 0;
            for (int i = 0; i < 30; i++)
            {
                if (w.AskFighter(a, b, e, false, false).Stance == BoutStance.Decline) ducks++;
                w.AdvanceWeek();
                if (e.Done) e = w.NewEvent(6, Venue.All[0], 30, false);
            }
            Assert.True(ducks >= 5, $"front-runner ducked {ducks} of 30");

            w.Bonds.Clear(); // friends turn each other down, which is a different test
            a.Traits = new() { Trait.Clutch };
            a.Attributes[AttrId.Heart] = 90;
            for (int i = 0; i < 30; i++)
                Assert.NotEqual(BoutStance.Decline, w.AskFighter(a, b, e, false, false).Stance);
        }

        [Fact]
        public void TitleShotsAndGrudgesAreWanted()
        {
            var w = NewWorld();
            var (a, b) = MyPair(w);
            var e = w.NewEvent(6, Venue.All[0], 30, false);
            var shot = w.AskFighter(a, b, e, true, true);
            Assert.True(shot.Wanted);
            Assert.Equal(BoutStance.Accept, shot.Stance);
            w.AddHeat(a, b, 30);
            Assert.True(w.AskFighter(b, a, e, false, false).Wanted);
            Assert.Contains(w.Wants(a), x => x.Contains("rematch"));
        }

        [Fact]
        public void AnswersDontChangeIfYouAskTwiceInAWeek()
        {
            var w = NewWorld();
            var (a, b) = MyPair(w);
            var e = w.NewEvent(3, Venue.All[0], 30, false);
            var one = w.AskFighter(a, b, e, false, true);
            var two = w.AskFighter(a, b, e, false, true);
            Assert.Equal(one.Stance, two.Stance);
            Assert.Equal(one.ExtraPurse, two.ExtraPurse);
        }

        [Fact]
        public void PurseDemandsMustBeMetToBook()
        {
            var w = NewWorld();
            var (a, b) = MyPair(w);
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
            int extraB = pr.AnswerB.ExtraPurse;
            Assert.NotNull(w.ConfirmBout(pr, pr.AnswerA.ExtraPurse - 500, extraB));
            Assert.Empty(e.Bouts);
            long before = w.Project(e).Purses;
            Assert.Null(w.ConfirmBout(pr, pr.AnswerA.ExtraPurse, extraB));
            Assert.Single(e.Bouts);
            Assert.Equal(pr.AnswerA.ExtraPurse, e.Bouts[0].ExtraA);
            Assert.True(w.Project(e).Purses >= before + pr.AnswerA.ExtraPurse);
        }

        [Fact]
        public void AgentsComeDownOverRoundsButHangUpOnLowballs()
        {
            var w = NewWorld();
            var f = w.FreeAgents.OrderByDescending(x => x.Attributes.Overall).First();
            f.Traits = new();
            int ask = Agents.AskingShow(f, false), len = GameWorld.PreferredLength(f);
            int offer = (int)(ask * 0.95);
            var first = w.NegotiateContract(f, offer, offer, len);
            Assert.Equal(AgentAnswer.Counter, first.Answer);
            var second = w.NegotiateContract(f, offer, offer, len);
            // Same numbers, second round: they either take it or ask for less than before.
            Assert.True(second.Answer == AgentAnswer.Accepted || second.CounterShow < first.CounterShow);

            var g = w.FreeAgents.Where(x => x != f).OrderByDescending(x => x.Attributes.Overall).First();
            int gAsk = Agents.AskingShow(g, false);
            Assert.Equal(AgentAnswer.Declined, w.NegotiateContract(g, gAsk / 4, gAsk / 4, 4).Answer);
            var hung = w.NegotiateContract(g, gAsk / 4, gAsk / 4, 4);
            Assert.Contains("Call back", hung.Message);
            var cold = w.NegotiateContract(g, gAsk * 2, gAsk * 2, 4);
            Assert.Equal(AgentAnswer.Declined, cold.Answer);
            Assert.Contains("isn't taking your calls", cold.Message);
        }
    }
}
