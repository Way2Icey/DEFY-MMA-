using System.Linq;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    public class YearZeroTests
    {
        [Fact]
        public void YearZeroStartsEveryoneFreshAndCrownsChampionsAsItGoes()
        {
            var w = GameWorld.Create(RecruitingTests.Regions(), 7, yearZero: true);
            Assert.All(w.Pros, f => Assert.Equal(0, f.Record.Wins + f.Record.Losses + f.Record.Draws));
            Assert.All(w.Promotions, p => Assert.Empty(p.Champions));
            for (int i = 0; i < 40; i++) w.AdvanceWeek();
            Assert.True(w.Promotions.Sum(p => p.Champions.Count) >= 10, "rivals should crown champions in the first months");
            Assert.Contains(w.Pros, f => f.Record.Wins > 0);

            var normal = GameWorld.Create(RecruitingTests.Regions(), 7);
            Assert.Contains(normal.Pros, f => f.Record.Wins > 0);
            Assert.Contains(normal.Promotions, p => p.Champions.Count > 0);
        }
    }
}
