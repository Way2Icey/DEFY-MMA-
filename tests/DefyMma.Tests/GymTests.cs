using System.Linq;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    public class GymTests
    {
        private static GameWorld Fresh(ulong seed = 41) => GameWorld.Create(RecruitingTests.Regions(), seed);

        [Fact]
        public void YouStartWithNothingButRubiosMoney()
        {
            var w = Fresh();
            Assert.Empty(w.Player.Contracts);
            Assert.Empty(w.Player.Belts);
            Assert.Equal(GameWorld.StartingInvestment, w.Player.Money);
            Assert.Contains(w.News, n => n.Text.Contains(GameWorld.InvestorName));
            Assert.All(w.Promotions.Where(p => !p.IsPlayer), p => Assert.Equal(8, p.Belts.Count));
            Assert.True(w.FreeAgents.Count(f => f.Attributes.Overall <= 62) > 40, "there should be affordable free agents to start with");
        }

        [Fact]
        public void TitleFightsNeedABeltYouBought()
        {
            var w = Fresh();
            var cheap = w.FreeAgents.Where(f => f.WeightClass == WeightClass.Flyweight).OrderBy(f => Agents.AskingShow(f, false)).Take(3).ToList();
            foreach (var f in cheap) w.SignContract(f, w.Player, Agents.AskingShow(f, false), Agents.AskingWin(f, false), 4);
            var e = w.NewEventOn(w.Week + 6, Venue.All[0], 30, false);
            var err = w.AddBout(e, cheap[0], cheap[1], true);
            Assert.Contains("belt", err);

            long money = w.Player.Money;
            Assert.Null(w.BuyBelt(WeightClass.Flyweight));
            Assert.Equal(money - GameWorld.BeltPrice(WeightClass.Flyweight), w.Player.Money);
            Assert.NotNull(w.BuyBelt(WeightClass.Flyweight));
            Assert.Null(w.AddBout(e, cheap[0], cheap[1], true));

            w.Player.Money = 1_000;
            Assert.Contains("wants", w.BuyBelt(WeightClass.Heavyweight));
        }

        [Fact]
        public void SponsoringAGymBuildsARelationship()
        {
            var w = Fresh();
            var camp = w.Camps.OrderByDescending(c => c.Quality).First();
            int rate = GameWorld.SponsorRate(camp);
            Assert.Contains("won't", w.Sponsor(camp, rate / 10));
            w.Sponsor(camp, rate);
            Assert.Equal(rate, w.SponsorshipCosts);
            Assert.True(w.WeeklyCosts >= rate);
            for (int i = 0; i < 20; i++) w.AdvanceWeek();
            double r = w.Relationship(camp, w.Player);
            Assert.True(r >= 30, $"relationship {r:0}");
            Assert.Contains(w.News, n => n.Text.StartsWith("GYM TIP") && n.Text.Contains(camp.Name));
            Assert.Contains(w.Intel.Values, i => i.Starred);

            // Recruits notice who sponsors their gym.
            var kid = camp.Kids.First();
            var offer = new Offer { PromotionId = w.Player.Id, FighterId = kid.Id, WeeklyStipend = 300 };
            Assert.Contains(Recruiting.Breakdown(offer, kid, camp, camp, w.Player), x => x.reason.Contains("sponsors their gym"));

            w.Sponsor(camp, 0);
            for (int i = 0; i < 10; i++) w.AdvanceWeek();
            Assert.True(w.Relationship(camp, w.Player) < r);
        }

        [Fact]
        public void GymsThatTreatYouLikeFamilySendFighters()
        {
            var w = Fresh();
            var camp = w.Camps.OrderByDescending(c => c.Quality).First();
            w.Sponsor(camp, GameWorld.SponsorRate(camp) * 2);
            camp.Relationships[w.Player.Id] = 90;
            for (int i = 0; i < 14 && w.Referrals.Count == 0; i++)
            {
                w.AdvanceWeek();
                // Rivals court good gyms; match them to keep the gym in the family.
                foreach (var d in w.OpenDecisions.Where(d => d.Kind == "GymOutbid").ToList()) w.Answer(d.Id, 0);
            }
            var refl = Assert.Single(w.Referrals);
            var f = w.FighterById(refl.FighterId)!;
            Assert.Null(w.ContractOf(f.Id));
            Assert.Contains(w.News, n => n.Text.StartsWith("RECRUIT") && n.Text.Contains(f.FullName));
            f.Traits.Remove(Trait.Mercenary);
            // They will take less from you than their asking price.
            int lowball = (int)(Agents.AskingShow(f, false) * 0.95);
            var n = w.NegotiateContract(f, lowball, lowball, GameWorld.PreferredLength(f));
            Assert.Equal(AgentAnswer.Accepted, n.Answer);
            Assert.Empty(w.Referrals);
        }
    }
}
