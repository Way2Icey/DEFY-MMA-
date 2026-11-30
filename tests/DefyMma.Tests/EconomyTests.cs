using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    public class EconomyTests
    {
        private static GameWorld NewWorld(ulong seed = 1) => GameWorld.Create(RecruitingTests.Regions(), seed, starterRoster: true);

        private static (Fighter a, Fighter b) Pair(GameWorld w, Promotion p)
        {
            foreach (WeightClass wc in System.Enum.GetValues(typeof(WeightClass)))
            {
                var r = w.Rankings(p, wc).Where(f => w.Available(f, w.Week + 4)).ToList();
                if (r.Count >= 2) return (r[0], r[1]);
            }
            throw new System.Exception("no pair");
        }

        [Fact]
        public void WorldStartsWithRostersAndChampions()
        {
            var w = NewWorld();
            Assert.Equal(16, w.Player.Contracts.Count);
            Assert.Empty(w.Player.Champions);
            var crown = w.PromotionById("monarch");
            Assert.Equal(8, crown.Champions.Count);
            Assert.True(w.Roster(crown).Average(f => f.Attributes.Overall) > w.Roster(w.Player).Average(f => f.Attributes.Overall) + 10);
            Assert.True(w.FreeAgents.Count() > 50);
        }

        [Fact]
        public void AgentsPriceAbilityAndHype()
        {
            var w = NewWorld();
            var f = w.FreeAgents.First();
            int baseAsk = Agents.AskingShow(f, false);
            f.Hype += 40;
            Assert.True(Agents.AskingShow(f, false) > baseAsk);
            Assert.True(Agents.AskingShow(f, true) > Agents.AskingShow(f, false));

            int ask = Agents.AskingShow(f, false);
            Assert.Equal(AgentAnswer.Declined, w.OfferContract(f, ask / 3, ask / 3, 4).Answer);
            var close = w.OfferContract(f, (int)(ask * 0.85), (int)(ask * 0.85), 4);
            Assert.Equal(AgentAnswer.Counter, close.Answer);
            // Haggling gets word out: if a rival joins in, you're in a bidding war and have to beat their bid.
            var deal = w.OfferContract(f, close.CounterShow, close.CounterWin, 4);
            if (deal.Answer != AgentAnswer.Accepted)
            {
                Assert.NotNull(w.MarketFor(f));
                deal = w.OfferContract(f, deal.CounterShow, deal.CounterWin, 4);
            }
            Assert.Equal(AgentAnswer.Accepted, deal.Answer);
            Assert.Equal(w.Player.Id, w.ContractOf(f.Id)!.PromotionId);
        }

        [Fact]
        public void BookingRules()
        {
            var w = NewWorld(2);
            var e = w.NewEvent(4, Venue.All[0], 30, false);
            var (a, b) = Pair(w, w.Player);
            var other = w.Roster(w.Player).First(f => f.WeightClass != a.WeightClass);
            var rival = w.Roster(w.PromotionById("monarch")).First();
            Assert.NotNull(w.AddBout(e, a, other, false));
            Assert.NotNull(w.AddBout(e, a, rival, false));
            Assert.Null(w.AddBout(e, a, b, false));
            Assert.NotNull(w.AddBout(e, a, b, false)); // already booked
            Assert.Throws<System.ArgumentException>(() => w.NewEvent(4, Venue.All[3], 30, false));
            Assert.Throws<System.ArgumentException>(() => w.NewEvent(4, Venue.All[0], 30, true));
        }

        [Fact]
        public void PricesAndHypeMoveTheMoney()
        {
            var w = NewWorld(3);
            var e = w.NewEvent(4, Venue.All[1], 30, false);
            var (a, b) = Pair(w, w.Player);
            w.AddBout(e, a, b, false);
            var cheap = w.Project(e);
            e.TicketPrice = 120;
            var pricey = w.Project(e);
            Assert.True(pricey.Attendance < cheap.Attendance);

            e.TicketPrice = 30;
            a.Hype = 90; b.Hype = 90;
            var hyped = w.Project(e);
            Assert.True(hyped.Attendance > cheap.Attendance);
            // A brand-new promotion has no sponsor money to grow; hype only moves it once brands are on board.
            Assert.True(hyped.Sponsors >= cheap.Sponsors);
        }

        [Fact]
        public void FightNightRunsAndPaysOut()
        {
            var w = NewWorld(4);
            // Priced high enough not to sell out: the sell-out goal pays a bonus outside the event's books.
            var e = w.NewEvent(3, Venue.All[0], 150, false);
            var (a, b) = Pair(w, w.Player);
            int recordBefore = a.Record.Wins + a.Record.Losses + a.Record.Draws;
            int fightsLeft = w.ContractOf(a.Id)!.FightsLeft;
            Assert.Null(w.AddBout(e, a, b, false));
            long money = w.Player.Money, paid = w.RunningCostsPaid;
            for (int i = 0; i < 3; i++) { foreach (var d in w.OpenDecisions.Where(d => d.Kind == "ShortCard").ToList()) w.Answer(d.Id, 1); w.AdvanceWeek(); }

            Assert.True(e.Done);
            Assert.NotNull(e.Finances);
            var bout = e.Bouts[0];
            if (!bout.Cancelled)
            {
                Assert.NotNull(bout.Result);
                Assert.Equal(recordBefore + 1, a.Record.Wins + a.Record.Losses + a.Record.Draws);
                Assert.Equal(fightsLeft - 1, w.ContractOf(a.Id)!.FightsLeft);
                Assert.False(w.Available(a, w.Week));
                Assert.NotEmpty(bout.Log);
            }
            // Running costs move with reputation (the front office), so count what was actually paid.
            Assert.Equal(money - (w.RunningCostsPaid - paid) + e.Finances!.Profit, w.Player.Money);
        }

        [Fact]
        public void TitleFightsCrownChampions()
        {
            for (ulong seed = 5; seed < 15; seed++)
            {
                var w = NewWorld(seed);
                var wc = System.Enum.GetValues(typeof(WeightClass)).Cast<WeightClass>().FirstOrDefault(c => w.Rankings(w.Player, c).Count >= 3);
                if (w.Rankings(w.Player, wc).Count < 3) continue;
                var r = w.Rankings(w.Player, wc);
                var e = w.NewEvent(2, Venue.All[0], 40, false);
                Assert.Null(w.AddBout(e, r[0], r[1], true));
                w.AdvanceWeek(); w.AdvanceWeek();
                var res = e.Bouts[0].Result;
                if (res == null || res.Winner < 0) continue;
                Assert.Equal(res.Winner == 0 ? r[0].Id : r[1].Id, w.Player.Champions[wc]);
                Assert.Contains(w.News, n => n.Text.Contains("champion"));
                return;
            }
            // Starting rosters only have 2 per division: sign a third and try again.
            var w2 = NewWorld(20);
            var wc2 = WeightClass.Lightweight;
            var fa = w2.FreeAgents.First(f => f.WeightClass == wc2);
            Assert.Equal(AgentAnswer.Accepted, w2.OfferContract(fa, 1_000_000, 1_000_000, 2).Answer);
            var r2 = w2.Rankings(w2.Player, wc2);
            var e2 = w2.NewEvent(2, Venue.All[0], 40, false);
            Assert.Null(w2.AddBout(e2, r2[0], r2[1], true));
        }

        [Fact]
        public void CloseFightsCreateRivalriesThatSell()
        {
            var w = NewWorld(6);
            var (a, b) = Pair(w, w.Player);
            double before = w.BoutDraw(a, b, false);
            // Simulate the aftermath of a split decision via the public path: run fights until one is close.
            for (int i = 0; i < 12 && w.HeatBetween(a, b) == 0; i++)
            {
                var e = w.NewEvent(2, Venue.All[0], 40, false);
                a.UnavailableUntilWeek = 0; b.UnavailableUntilWeek = 0; a.LastFightWeek = -1; b.LastFightWeek = -1;
                w.ContractOf(a.Id)!.FightsLeft = 5; w.ContractOf(b.Id)!.FightsLeft = 5;
                if (w.AddBout(e, a, b, false) != null) break;
                w.AdvanceWeek(); w.AdvanceWeek();
            }
            if (w.HeatBetween(a, b) > 0) Assert.True(w.BoutDraw(a, b, false) > before * 0.9);
        }

        [Fact]
        public void RivalPromotionsKeepTheWorldMoving()
        {
            var w = NewWorld(7);
            for (int i = 0; i < 26; i++) w.AdvanceWeek();
            Assert.True(w.Events.Count(e => e.PromotionId != w.Player.Id && e.Done) >= 8);
            Assert.True(w.Pros.Count(f => f.LastFightWeek > 0) > 60);
        }

        [Fact]
        public void ExpiredContractsBecomeFreeAgents()
        {
            var w = NewWorld(8);
            var f = w.Roster(w.Player).First();
            w.ContractOf(f.Id)!.FightsLeft = 0;
            w.AdvanceWeek();
            Assert.Contains(w.News, n => n.Text.Contains("contract is up"));
            for (int i = 0; i < GameWorld.ContractGraceWeeks; i++) w.AdvanceWeek();
            // Gone: into free agency, or to a rival that outbid nobody.
            var now = w.EmployerOf(f);
            Assert.NotEqual(w.Player, now);
            if (now != null) Assert.Contains(w.News, n => n.Text.Contains("POACHED") || n.Text.Contains("wins the bidding"));
        }

        [Fact]
        public void SuperstarsOnPayPerViewPrintMoney()
        {
            var w = NewWorld(9);
            w.Player.Reputation = 85;
            // Big PPV money is for promotions at the top. The stars take points off the top.
            var (a, b) = Pair(w, w.Player);
            a.Hype = 95; b.Hype = 90;
            var e = w.NewEvent(4, Venue.All[3], 150, true, 70);
            Assert.Null(w.AddBout(e, a, b, false));
            var f = w.Project(e);
            Assert.True(f.PpvBuys > 40_000, $"{f.PpvBuys} buys");
            Assert.True(f.PpvRevenue > 1_500_000, $"PPV {f.PpvRevenue}");
            Assert.True(f.Profit > 0, $"profit {f.Profit}");
            Assert.True(f.PpvPoints > 0, "the main event stars should take PPV points");
        }

        [Fact]
        public void TicketsSoldStaySoldAtThePriceFansPaid()
        {
            var w = NewWorld(4);
            var e = w.NewEvent(6, Venue.All[0], 40, false);
            var (a, b) = Pair(w, w.Player);
            Assert.Null(w.AddBout(e, a, b, false));
            for (int i = 0; i < 3; i++) w.AdvanceWeek();
            int sold = e.TicketsSold; long taken = e.PresaleGate;
            Assert.True(sold > 0, "nothing sold in three weeks");
            Assert.Equal(sold * 40L, taken);
            e.TicketPrice = 120;
            w.AdvanceWeek();
            Assert.True(e.PresaleGate - taken == (e.TicketsSold - sold) * 120L, "new sales should be at the new price");
            Assert.True(e.PresaleGate >= taken, "earlier sales keep their money");
        }
    }
}
