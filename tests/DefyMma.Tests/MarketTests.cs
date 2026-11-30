using System.Linq;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    public class MarketTests
    {
        private static GameWorld NewWorld(ulong seed = 21) => GameWorld.Create(RecruitingTests.Regions(), seed, starterRoster: true);

        [Fact]
        public void RivalsHaveDistinctRoles()
        {
            var w = NewWorld();
            var giant = w.PromotionById("monarch");
            Assert.Equal(10, w.Promotions.Count);
            Assert.Equal(5, w.Promotions.Count(p => p.Feeder));
            Assert.All(w.Promotions.Where(p => !p.IsPlayer), p => Assert.True(giant.Reputation >= p.Reputation));
            // The regional leagues are small and below every major.
            Assert.All(w.Promotions.Where(p => p.Feeder), p =>
            {
                Assert.True(p.Reputation < w.PromotionById("guerreiro").Reputation);
                Assert.InRange(w.Roster(p).Count(), 8, 24);
            });
            Assert.True(w.Roster(giant).Average(f => f.Elo) > w.Roster(w.PromotionById("guerreiro")).Average(f => f.Elo));
            Assert.Equal("thailand", w.PromotionById("zenith").HomeRegionId);
        }

        [Fact]
        public void RegionalLeaguesFeedTheBigShows()
        {
            var w = NewWorld();
            for (int i = 0; i < 78; i++) w.AdvanceWeek();
            // They run their own small cards...
            Assert.All(w.Promotions.Where(p => p.Feeder), p => Assert.True(p.EventsHeld >= 4, $"{p.Name} held {p.EventsHeld} events"));
            // ...and the majors buy their best fighters.
            Assert.Contains(w.News, n => n.Text.StartsWith("MOVING UP:"));
        }

        [Fact]
        public void WorldRankingsSpanPromotions()
        {
            var w = NewWorld();
            var r = w.WorldRankings(WeightClass.Lightweight);
            Assert.True(r.Take(15).Select(f => w.EmployerOf(f)?.Id ?? "fa").Distinct().Count() >= 2);
            var rest = r.Where(f => !w.IsChampion(f)).ToList();
            Assert.True(rest.Zip(rest.Skip(1), (a, b) => w.RankScore(a) >= w.RankScore(b)).All(x => x));
            Assert.Equal(15, w.PoundForPound(15).Count);
        }

        [Fact]
        public void TheWorldMovesWithoutYou()
        {
            var w = NewWorld();
            var before = w.WorldRankings(WeightClass.Welterweight).Take(10).Select(f => f.Id).ToList();
            for (int i = 0; i < 52; i++) w.AdvanceWeek();
            var after = w.WorldRankings(WeightClass.Welterweight).Take(10).Select(f => f.Id).ToList();
            Assert.NotEqual(before, after);
            Assert.Contains(w.News, n => n.Text.StartsWith("POACHED"));
            Assert.All(w.Promotions.Where(p => !p.IsPlayer), p => Assert.True(p.EventsHeld >= 8, $"{p.Name} held {p.EventsHeld}"));
            // Careers end: some veterans retire over a year.
            Assert.NotEmpty(w.Retired);
            // Vacated belts (injuries, retirements, departures) get filled again.
            Assert.All(w.Promotions.Where(p => !p.IsPlayer && !p.Feeder), p => Assert.True(p.Champions.Count >= 5, $"{p.Name} has {p.Champions.Count} champions"));
            // The regional leagues are thin and keep losing people upward, so some of their belts sit vacant.
            Assert.All(w.Promotions.Where(p => p.Feeder), p => Assert.True(p.Champions.Count >= 3, $"{p.Name} has {p.Champions.Count} champions"));
        }

        [Fact]
        public void YouCanJoinABiddingWarAndWin()
        {
            var w = NewWorld();
            var bastion = w.PromotionById("bastion");
            var f = w.Rankings(bastion, WeightClass.Middleweight).First(x => !w.IsChampion(x));
            w.ContractOf(f.Id)!.FightsLeft = 0;
            w.AdvanceWeek();
            var m = w.MarketFor(f)!;
            Assert.NotNull(m);
            // Make sure there's a rival bid to beat.
            int ask = Agents.AskingShow(f, false);
            m.Bids.Add(new Bid { PromotionId = "monarch", Show = ask, Win = ask, Fights = 4 });

            var low = w.NegotiateContract(f, ask, ask, GameWorld.PreferredLength(f));
            Assert.Equal(AgentAnswer.Counter, low.Answer);
            Assert.Contains("has offered", low.Message);
            var win = w.NegotiateContract(f, low.CounterShow, low.CounterWin, GameWorld.PreferredLength(f));
            Assert.Equal(AgentAnswer.Accepted, win.Answer);
            Assert.Equal(w.Player, w.EmployerOf(f));
            Assert.Null(w.MarketFor(f));
            Assert.Contains(w.News, n => n.Text.Contains("POACHED: you sign"));
        }

        [Fact]
        public void RivalsTakeYourFightersIfYouDontReSign()
        {
            var w = NewWorld();
            var f = w.Roster(w.Player).OrderByDescending(x => x.Attributes.Overall).First();
            f.Elo = 2600; // suddenly the best in the world: everyone wants them
            w.ContractOf(f.Id)!.FightsLeft = 0;
            w.AdvanceWeek();
            var m = w.MarketFor(f)!;
            Assert.NotEmpty(m.Bids);
            Assert.Contains(w.News, n => n.Text.Contains("Beat it by week"));
            for (int i = 0; i < GameWorld.ContractGraceWeeks; i++) w.AdvanceWeek();
            Assert.NotEqual(w.Player, w.EmployerOf(f));
            Assert.Contains(w.News, n => n.Text.StartsWith($"POACHED: {f.FullName} leaves you"));
        }

        [Fact]
        public void BuyoutsCostMoneyAndChampionsArentForSale()
        {
            var w = NewWorld();
            var lgr = w.PromotionById("guerreiro");
            var champ = w.FighterById(lgr.Champions.Values.First())!;
            Assert.Null(w.BuyoutFee(champ, out var why));
            Assert.Contains("champion", why);
            // The big show sells anyone, but its stars cost a fortune: far more than a small promotion's whole bank.
            var monarch = w.PromotionById("monarch");
            var star = w.Roster(monarch).Where(x => w.ContractOf(x.Id)!.FightsLeft > 0).OrderByDescending(x => x.Hype).First();
            star.Hype = 90;
            Assert.True(w.BuyoutFee(star, out _) > 4_000_000, $"{star.FullName}: {w.BuyoutFee(star, out _)}");

            var f = w.Rankings(lgr, WeightClass.Featherweight).Last();
            int fee = w.BuyoutFee(f, out _)!.Value;
            Assert.True(fee > 0);
            long money = w.Player.Money;
            int show = (int)(Agents.AskingShow(f, false) * 1.2);
            var n = w.Buyout(f, show, show, 4);
            Assert.Equal(AgentAnswer.Accepted, n.Answer);
            Assert.Equal(money - fee, w.Player.Money);
            Assert.Equal(w.Player, w.EmployerOf(f));
        }
    }
}
