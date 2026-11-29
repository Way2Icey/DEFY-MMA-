using System.Linq;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    public class BusinessTests
    {
        private static GameWorld Fresh(ulong seed = 41) => GameWorld.Create(RecruitingTests.Regions(), seed);
        private static GameWorld Legacy(ulong seed = 41) => GameWorld.Create(RecruitingTests.Regions(), seed, starterRoster: true);

        [Fact]
        public void EveryGymHasCoachesAndYouCanHireYourOwn()
        {
            var w = Fresh();
            Assert.All(w.Camps, c => Assert.InRange(w.CoachesAt(c).Count(), 2, 3));
            Assert.NotEmpty(w.CoachMarket);
            Assert.All(w.Promotions.Where(p => !p.IsPlayer), p => Assert.NotEmpty(w.TeamCoaches(p)));

            var coach = w.CoachMarket.First();
            int before = w.WeeklyCosts;
            Assert.Contains("joins your team", w.HireCoach(coach));
            Assert.Equal(before + coach.WeeklySalary, w.WeeklyCosts);

            var f = w.FreeAgents.OrderBy(x => Agents.AskingShow(x, false)).First();
            w.SignContract(f, w.Player, Agents.AskingShow(f, false), Agents.AskingWin(f, false), 4);
            Assert.Contains("now trains with", w.AssignCoach(f, coach));
            Assert.Equal(coach, w.CoachOf(f));
            Assert.Equal(coach.Tactics, w.CornerSkill(f));

            // A gym coach needs the gym to know you.
            var gymCoach = w.Coaches.First(c => c.CampId != null);
            Assert.Contains("Sponsor them first", w.AssignCoach(f, gymCoach));
            Assert.Contains("has left your team", w.FireCoach(coach));
            Assert.Null(w.CoachOf(f));
        }

        [Fact]
        public void OldBeatUpFightersRetireAndSomeBecomeCoaches()
        {
            var w = Legacy();
            var young = w.Roster(w.Player).OrderBy(f => f.Age).First();
            Assert.True(w.RetirementRisk(young) < 0.05);
            var old = w.Roster(w.Player).First(f => f != young);
            old.Age = GameWorld.ForcedRetirementAge;
            Assert.Equal(1, w.RetirementRisk(old));

            int coaches = w.Coaches.Count;
            // Retire a lot of veterans: at least one of them should start coaching.
            var vets = w.Pros.Where(f => w.EmployerOf(f) != null && !w.Events.Any(e => e.Bouts.Any(b => b.AId == f.Id || b.BId == f.Id))).Take(25).ToList();
            foreach (var v in vets) { v.Attributes.FightIQ = 80; w.Retire(v); }
            Assert.All(vets, v => Assert.True(v.Retired));
            Assert.All(vets, v => Assert.Null(w.ContractOf(v.Id)));
            Assert.All(vets, v => Assert.DoesNotContain(v, w.Pros));
            Assert.True(w.Coaches.Count > coaches, "some retired fighters should become coaches");
            Assert.Contains(w.Coaches, c => vets.Any(v => v.Id == c.FormerFighterId));
            Assert.Contains(w.News, n => n.Text.StartsWith("RETIRED:"));
            Assert.Equal(vets[0], w.FighterById(vets[0].Id));
        }

        [Fact]
        public void DecisionsAreFewAndBig()
        {
            var w = Legacy();
            for (int i = 0; i < 20; i++) w.AdvanceWeek();
            // With nothing booked and nobody famous, a quiet promotion has quiet weeks: no chores to fill them.
            Assert.True(w.Inbox.Count <= 8, $"20 weeks shouldn't bury you in chores, got {w.Inbox.Count}");
            Assert.DoesNotContain(w.Inbox, d => d.Kind == "Camp" || d.Kind == "CoPromotion");
            // Only the calls that really matter are flagged big, so the big ones stand out.
            Assert.True(w.Inbox.Count(x => x.Big) <= 6, $"{w.Inbox.Count(x => x.Big)} big calls in 20 weeks is too many to stand out");
            var d = w.OpenDecisions.FirstOrDefault() ?? w.Inbox.LastOrDefault();
            if (d != null && !d.Resolved)
            {
                var msg = w.Answer(d.Id, d.Default);
                Assert.False(string.IsNullOrEmpty(msg));
                Assert.True(d.Resolved);
            }
            // Lapsed decisions take their default.
            Assert.All(w.Inbox.Where(x => x.ExpiresWeek < w.Week), x => Assert.True(x.Resolved));
        }

        [Fact]
        public void BrandsAndNetworksComeCallingOnceYouRunEvents()
        {
            var w = Legacy();
            w.Player.Reputation = 40;
            w.Player.EventsHeld = 5;
            ProveBusiness(w, cards: 5, gatePerCard: 60_000, crowd: 1_500);
            for (int i = 0; i < 24 && (w.Tv == null || w.SponsorDeals.Count == 0); i++)
            {
                w.AdvanceWeek();
                foreach (var d in w.OpenDecisions.Where(d => d.Kind == "Sponsor" || d.Kind == "TvDeal").ToList()) w.Answer(d.Id, 0);
            }
            Assert.NotEmpty(w.SponsorDeals);
            Assert.NotNull(w.Tv);
            Assert.True(w.Tv!.PerEvent >= 20_000);
        }

        /// <summary>Gives the player a history of finished, full cards.</summary>
        private static void ProveBusiness(GameWorld w, int cards, long gatePerCard, int crowd)
        {
            for (int i = 0; i < cards; i++)
            {
                var e = new FightNight { PromotionId = w.Player.Id, Done = true, Finances = new Finances { Gate = gatePerCard, Attendance = crowd } };
                for (int b = 0; b < GameWorld.FullCardBouts; b++) e.Bouts.Add(new Bout());
                w.Events.Add(e);
            }
        }

        [Fact]
        public void NoMoneyBrandsOrTvBeforeYouHaveProvedAnything()
        {
            // A big name with no history: reputation alone doesn't get TV or sponsors to call.
            var w = Legacy();
            w.Player.Reputation = 60;
            w.Player.EventsHeld = 5;
            for (int i = 0; i < 24; i++)
            {
                w.AdvanceWeek();
                foreach (var d in w.OpenDecisions.Where(d => d.Kind == "Sponsor" || d.Kind == "TvDeal").ToList()) w.Answer(d.Id, 0);
            }
            Assert.Empty(w.SponsorDeals);
            Assert.Null(w.Tv);
        }

        [Fact]
        public void BiggerBrandsWaitForBiggerNumbers()
        {
            var w = Legacy();
            w.Player.Reputation = 40;
            ProveBusiness(w, cards: 3, gatePerCard: 60_000, crowd: 1_300);
            var r = w.Proven();
            Assert.Equal(3, r.RealCards);
            Assert.True(GameWorld.SponsorTiers[1].Met(w.Player, r), "drinks brands should talk after three solid cards");
            Assert.False(GameWorld.SponsorTiers[2].Met(w.Player, r), "national brands need more than that");
            Assert.False(GameWorld.TvTiers[0].Met(w.Player, r), "TV needs four real cards");
        }

        [Fact]
        public void AnEmptyCardPaysNothing()
        {
            var w = Fresh();
            var picks = w.FreeAgents.Where(f => f.WeightClass == WeightClass.Lightweight).OrderBy(f => Agents.AskingShow(f, false)).Take(2).ToList();
            foreach (var f in picks) w.SignContract(f, w.Player, Agents.AskingShow(f, false), Agents.AskingWin(f, false), 4);
            var e = w.NewEventOn(w.Week + 6, Venue.All[0], 30, false);
            Assert.Null(w.AddBout(e, picks[0], picks[1], false));
            e.Bouts[0].Cancelled = true;
            var money = w.Project(e);
            Assert.Equal(money.Gate, money.Refunds);
            Assert.Equal(0L, money.TvRights);
            Assert.Equal(0L, money.Sponsors);
            Assert.True(money.Profit < 0, $"an empty night should only cost money, got {money.Profit}");
        }

        [Fact]
        public void NoTvDealMeansLittleBroadcastMoney()
        {
            var w = Fresh();
            var picks = w.FreeAgents.Where(f => f.WeightClass == WeightClass.Lightweight).OrderBy(f => Agents.AskingShow(f, false)).Take(4).ToList();
            foreach (var f in picks) w.SignContract(f, w.Player, Agents.AskingShow(f, false), Agents.AskingWin(f, false), 4);
            var e = w.NewEventOn(w.Week + 6, Venue.All[0], 30, false);
            Assert.Null(w.AddBout(e, picks[0], picks[1], false));
            Assert.Null(w.AddBout(e, picks[2], picks[3], false));
            var money = w.Project(e);
            Assert.True(money.TvRights < 10_000, $"streaming should pay little, got {money.TvRights}");
            Assert.True(money.Medicals > 0 && money.Sanctioning > 0);
            Assert.True(w.Overhead > 0);
        }

        [Fact]
        public void RubioBailsYouOutOnceThenPullsThePlug()
        {
            var w = Fresh();
            w.Player.Money = -20_000;
            w.AdvanceWeek();
            var bailout = w.OpenDecisions.FirstOrDefault(d => d.Kind == "Bailout");
            Assert.NotNull(bailout);
            w.Answer(bailout!.Id, 0);
            Assert.True(w.Player.Money > 100_000);
            Assert.Equal(225_000, w.Debt);

            w.Player.Money = -400_000;
            w.AdvanceWeek();
            Assert.True(w.Bankrupt);
            int week = w.Week;
            w.AdvanceWeek();
            Assert.Equal(week, w.Week); // game over
            Assert.DoesNotContain(w.OpenDecisions, d => d.Kind == "Bailout" && d.Week > bailout.Week);
        }

        [Fact]
        public void GoalsTrackTheLongGame()
        {
            var w = Fresh();
            Assert.True(w.Goals.Count >= 10);
            Assert.All(w.Goals, g => Assert.False(g.Done));
            w.Player.Money = 1_200_000;
            w.AdvanceWeek();
            var rich = w.Goals.First(g => g.Id == "profit");
            Assert.True(rich.Done);
            Assert.Contains(w.News, n => n.Text.StartsWith("GOAL:"));
        }

        [Fact]
        public void BeltPrestigeRaisesTitleFightStakes()
        {
            var w = Legacy();
            var monarch = w.PromotionById("monarch");
            Assert.True(w.TitleStakes(monarch, WeightClass.Lightweight) > w.TitleStakes(w.Player, WeightClass.Lightweight));
            Assert.Equal(1.25, w.TitleStakes(w.Player, WeightClass.Lightweight), 2);
        }

        [Fact]
        public void RivalsCircleYourRisingStars()
        {
            var w = Legacy();
            var star = w.Roster(w.Player).OrderByDescending(f => f.Attributes.Overall).First();
            star.Hype = 70;
            star.Elo += 300; // a real contender, so the big shows notice
            w.Player.Champions[star.WeightClass] = star.Id; // and your champion: only names like that reach the inbox
            w.ContractOf(star.Id)!.FightsLeft = 1;
            for (int i = 0; i < 8 && !w.Inbox.Any(d => d.Kind == "Tampering"); i++) w.AdvanceWeek();
            var d = w.Inbox.FirstOrDefault(x => x.Kind == "Tampering");
            Assert.NotNull(d);
            if (!d!.Resolved)
            {
                int left = w.ContractOf(star.Id)?.FightsLeft ?? 0;
                w.Answer(d.Id, 0);
                if (w.ContractOf(star.Id)?.PromotionId == w.Player.Id) Assert.Equal(left + 4, w.ContractOf(star.Id)!.FightsLeft);
            }
        }

        [Fact]
        public void GamePlansAndCornersAreSetPerBout()
        {
            var w = Legacy();
            var lw = w.Rankings(w.Player, WeightClass.Lightweight);
            var e = w.NewEventOn(w.Week + 6, Venue.All[0], 30, false);
            Assert.Null(w.AddBout(e, lw[0], lw[1], false));
            Assert.Null(w.SetGamePlan(e, 0, 0, DefyMma.Core.Fight.PlanStyle.Wrestle, DefyMma.Core.Fight.CornerStrategy.ProtectTheLead));
            Assert.Equal(DefyMma.Core.Fight.PlanStyle.Wrestle, e.Bouts[0].PlanA);
            Assert.Equal(DefyMma.Core.Fight.CornerStrategy.ProtectTheLead, e.Bouts[0].CornerA);
            Assert.NotNull(w.SetGamePlan(e, 5, 0, DefyMma.Core.Fight.PlanStyle.Wrestle, DefyMma.Core.Fight.CornerStrategy.Adapt));
        }
    }
}
