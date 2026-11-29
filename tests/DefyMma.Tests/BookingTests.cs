using System.Linq;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    public class BookingTests
    {
        private static GameWorld NewWorld(ulong seed = 31) => GameWorld.Create(RecruitingTests.Regions(), seed, starterRoster: true);

        /// <summary>A card of up to n bouts from the player's roster, booked directly (no talks).</summary>
        private static FightNight Card(GameWorld w, int n, int weeksOut = 6)
        {
            var e = w.NewEventOn(w.Week + weeksOut, Venue.All[0], 30, false);
            foreach (WeightClass wc in System.Enum.GetValues(typeof(WeightClass)))
            {
                var r = w.Rankings(w.Player, wc).Where(f => w.Available(f, e.Week)).ToList();
                if (r.Count >= 2 && e.Bouts.Count < n) Assert.Null(w.AddBout(e, r[0], r[1], false));
            }
            return e;
        }

        [Fact]
        public void EventsGoOnARealDate()
        {
            var w = NewWorld();
            var e = w.NewEventOn(w.Week + 8, Venue.All[0], 30, false, name: "DEFY: Opening Night");
            Assert.Equal(w.Week + 8, e.Week);
            Assert.Equal("DEFY: Opening Night", e.Name);
            Assert.Throws<System.ArgumentException>(() => w.NewEventOn(w.Week + 8, Venue.All[0], 30, false));
            Assert.Throws<System.ArgumentException>(() => w.NewEventOn(w.Week + 1, Venue.All[0], 30, false));
            Assert.Null(w.Reschedule(e, w.Week + 10));
            Assert.Equal(w.Week + 10, e.Week);
            Assert.NotNull(w.Rename(e, ""));
            Assert.Same(e, w.EventById(e.Id));
        }

        [Fact]
        public void ReschedulingFlagsFightersWhoCantMakeIt()
        {
            var w = NewWorld();
            var e = Card(w, 3, 10);
            var hurt = w.FighterById(e.Bouts[1].AId)!;
            hurt.UnavailableUntilWeek = w.Week + 5;
            var err = w.Reschedule(e, w.Week + 4);
            Assert.NotNull(err);
            Assert.Contains(hurt.LastName, err);
            Assert.Equal(3, e.Bouts.Count);
            Assert.Null(w.Reschedule(e, w.Week + 4, dropConflicts: true));
            Assert.Equal(2, e.Bouts.Count);
        }

        [Fact]
        public void TheCardHasAMainCardAndPrelims()
        {
            var w = NewWorld();
            var e = Card(w, 8);
            Assert.Equal(8, e.Bouts.Count);
            Assert.True(e.Bouts[0].IsMainEvent);
            Assert.Equal(5, e.Bouts[0].Rounds);
            Assert.Equal(3, e.Bouts[1].Rounds);

            // The main card holds six; the rest go to the prelims.
            Assert.Equal(GameWorld.MaxMainCard, e.Bouts.Count(b => b.Segment == CardSegment.MainCard));
            Assert.Equal(CardSegment.Prelims, e.Bouts[7].Segment);
            Assert.NotNull(w.SetSegment(e, 7, CardSegment.MainCard));
            Assert.Null(w.SetSegment(e, 7, CardSegment.EarlyPrelims));

            // Moving a bout to the top makes it the main event.
            var third = e.Bouts[2];
            Assert.Null(w.MoveBout(e, 2, 0));
            Assert.Same(third, e.Bouts[0]);
            Assert.True(third.IsMainEvent);
            Assert.Single(e.Bouts, b => b.IsMainEvent);
            // The card stays sorted: main card, then prelims, then early prelims.
            Assert.True(e.Bouts.Zip(e.Bouts.Skip(1), (a, b) => a.Segment <= b.Segment).All(x => x));

            Assert.Null(w.SetRounds(e, 1, 5));
            Assert.Equal(5, e.Bouts[1].Rounds);
            Assert.NotNull(w.SetRounds(e, 1, 4));
        }

        [Fact]
        public void PrelimsSellLessThanTheMainCard()
        {
            var w = NewWorld();
            var e = Card(w, 4);
            double before = w.CardDraw(e);
            // Move the last main-card bout, so nothing else changes slot.
            Assert.Null(w.SetSegment(e, e.Bouts.Count - 1, CardSegment.Prelims));
            Assert.True(w.CardDraw(e) < before);
        }

        [Fact]
        public void PursesCanGoUpButNotBelowTheContract()
        {
            var w = NewWorld();
            var e = Card(w, 2);
            var c = w.ContractOf(e.Bouts[0].AId)!;
            Assert.NotNull(w.SetPurse(e, 0, 0, c.ShowPurse - 100, c.WinBonus));
            long before = w.Project(e).Purses;
            Assert.Null(w.SetPurse(e, 0, 0, c.ShowPurse + 5_000, c.WinBonus + 3_000));
            Assert.Equal(before + 5_000, w.Project(e).Purses);
            Assert.Equal((c.ShowPurse + 5_000, c.WinBonus + 3_000), w.PurseFor(e.Bouts[0], 0));
        }

        [Fact]
        public void YouSetTheNightsBonuses()
        {
            var w = NewWorld();
            var e = Card(w, 5);
            Assert.Null(w.SetBonuses(e, 20_000, 10_000, 3));
            Assert.Equal(20_000 * 2 + 10_000 * 3, w.Project(e).PerformanceBonuses);
            Assert.True(w.GenerousBonuses(e));
            Assert.NotNull(w.SetBonuses(e, 1, 1, 5));

            for (int i = 0; i < 7 && !e.Done; i++) w.AdvanceWeek();
            Assert.True(e.Done);
            var (fotn, potn) = w.AwardsAll(e);
            Assert.True(potn.Count <= 3);
            if (e.Bouts.Count(b => !b.Cancelled) >= 2) Assert.Equal(20_000 * 2 + 10_000L * potn.Count, e.Finances!.PerformanceBonuses);
        }

        [Fact]
        public void StarsDontWantThePrelims()
        {
            var w = NewWorld();
            var e = w.NewEventOn(w.Week + 6, Venue.All[0], 30, false);
            var r = w.Rankings(w.Player, WeightClass.Lightweight);
            var star = r[0]; var other = r[1];
            star.Hype = 75; star.Traits = new() { Trait.Showman };
            int plain = 0;
            for (int i = 0; i < 10; i++)
            {
                var ans = w.AskFighter(star, other, e, false, false, CardSegment.Prelims);
                if (ans.Stance == BoutStance.Accept && !ans.Wanted) plain++;
                w.AdvanceWeek();
                if (e.Done) e = w.NewEventOn(w.Week + 6, Venue.All[0], 30, false);
            }
            Assert.True(plain <= 2, $"star took the prelims without complaint {plain} times");
        }

        [Fact]
        public void LateCancellationsCost()
        {
            var w = NewWorld();
            var e = Card(w, 2, 3);
            long money = w.Player.Money; int rep = w.Player.Reputation;
            Assert.Null(w.CancelEvent(e));
            Assert.True(w.Player.Money < money);
            Assert.True(w.Player.Reputation < rep);
            Assert.DoesNotContain(e, w.Upcoming);
        }
    }
}
