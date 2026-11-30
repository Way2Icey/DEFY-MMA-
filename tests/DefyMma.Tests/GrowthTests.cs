using System.Linq;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    /// <summary>Growing the promotion: facilities, costs that grow with you, the TV ladder, the rival who notices, and legacy.</summary>
    public class GrowthTests
    {
        private static GameWorld World(ulong seed = 41) => GameWorld.Create(RecruitingTests.Regions(), seed, starterRoster: true);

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
        public void TheFrontOfficeGrowsWithYourName()
        {
            var w = World();
            w.Player.Reputation = 35;
            Assert.Equal(0, w.FrontOffice);
            w.Player.Reputation = 50;
            int mid = w.FrontOffice;
            w.Player.Reputation = 70;
            Assert.True(mid > 0 && w.FrontOffice > mid * 3, $"front office {mid} at 45, {w.FrontOffice} at 70");
            Assert.True(w.Overhead >= w.FrontOffice);
        }

        [Fact]
        public void FacilitiesCostMoneyAndNeedAName()
        {
            var w = World();
            w.Player.Money = 10_000_000;
            w.Player.Reputation = 30;
            Assert.NotNull(w.BuildFacility("media"));
            w.Player.Reputation = 50;
            int weekly = w.WeeklyCosts;
            long money = w.Player.Money;
            Assert.Null(w.BuildFacility("media"));
            Assert.Equal(1, w.Level("media"));
            Assert.Equal(money - Facility.All.First(f => f.Id == "media").Cost[0], w.Player.Money);
            Assert.True(w.WeeklyCosts > weekly, "a facility costs upkeep every week");
            // Level two needs the money and the name for it.
            Assert.Null(w.BuildFacility("media"));
            Assert.Equal(2, w.Level("media"));
            Assert.NotNull(w.BuildFacility("media")); // level three needs reputation 65
            w.Player.Money = 1_000;
            w.Player.Reputation = 90;
            Assert.NotNull(w.BuildFacility("media"));
        }

        [Fact]
        public void MarketingAndTheMediaHouseSellMoreTickets()
        {
            var w = World();
            w.Player.Reputation = 50;
            var e = w.NewEvent(6, Venue.All[1], 120, false);
            foreach (WeightClass wc in System.Enum.GetValues(typeof(WeightClass)))
            {
                var r = w.Rankings(w.Player, wc).Where(f => w.Available(f, e.Week)).ToList();
                if (r.Count >= 2) w.AddBout(e, r[0], r[1], false);
                if (e.Bouts.Count >= 4) break;
            }
            var plain = w.Project(e);
            Assert.Null(w.SetMarketing(e, 100_000));
            var pushed = w.Project(e);
            Assert.True(pushed.Attendance > plain.Attendance, $"{pushed.Attendance} vs {plain.Attendance}");
            Assert.Equal(100_000, pushed.Marketing);
            Assert.NotNull(w.SetMarketing(e, 12_345));
            double buzz = w.Buzz(e);
            w.Player.Money = 1_000_000;
            w.BuildFacility("media");
            Assert.True(w.Buzz(e) > buzz);
        }

        [Fact]
        public void YourOwnArenaIsOnlyYoursOnceYouBuildIt()
        {
            var w = World();
            var arena = Venue.All.First(v => v.OwnedLevel == 1);
            Assert.DoesNotContain(arena, w.VenuesAvailable);
            w.Player.Reputation = 70;
            w.Player.Money = 20_000_000;
            Assert.Null(w.BuildFacility("arena"));
            Assert.Contains(arena, w.VenuesAvailable);
            Assert.DoesNotContain(Venue.All.First(v => v.OwnedLevel == 2), w.VenuesAvailable);
            var e = w.NewEvent(4, arena, 80, false);
            Assert.Equal(0, w.Project(e).VenueRent);
        }

        [Fact]
        public void ABiggerNetworkBuysYouOut()
        {
            var w = World();
            w.Player.Reputation = 40;
            w.Player.EventsHeld = 5;
            ProveBusiness(w, cards: 5, gatePerCard: 60_000, crowd: 1_500);
            for (int i = 0; i < 12 && w.Tv == null; i++)
            {
                w.AdvanceWeek();
                foreach (var d in w.OpenDecisions.Where(d => d.Kind == "TvDeal").ToList()) w.Answer(d.Id, 0);
            }
            Assert.NotNull(w.Tv);
            Assert.Equal(1, w.Tv!.Tier);
            // Now the business is national-sized.
            w.Player.Reputation = 60;
            ProveBusiness(w, cards: 6, gatePerCard: 400_000, crowd: 5_500);
            for (int i = 0; i < 8 && w.Tv!.Tier == 1; i++)
            {
                w.Player.Reputation = 60;
                w.AdvanceWeek();
                foreach (var d in w.OpenDecisions.Where(d => d.Kind == "TvDeal").ToList()) w.Answer(d.Id, 0);
            }
            Assert.Equal(2, w.Tv!.Tier);
            Assert.True(w.TvReach > 0);
        }

        [Fact]
        public void TheRivalAboveYouComesForYourBestFighter()
        {
            var w = World();
            var bastion = w.PromotionById("bastion");
            w.Player.EventsHeld = 5;
            var star = w.Roster(w.Player).OrderByDescending(f => f.Attributes.Overall).First();
            star.Hype = 55;
            w.ContractOf(star.Id)!.FightsLeft = 3;
            Decision? raid = null;
            for (int i = 0; i < 40 && raid == null; i++)
            {
                w.Player.Reputation = bastion.Reputation - 5;
                star.Hype = 55;
                w.AdvanceWeek();
                raid = w.OpenDecisions.FirstOrDefault(d => d.Kind == "Raid");
            }
            Assert.NotNull(w.Nemesis);
            Assert.NotNull(raid);
            Assert.True(raid!.Big);
            var target = w.FighterById(raid.FighterIds[0])!;
            long before = w.Player.Money;
            w.Answer(raid.Id, 0);
            Assert.Equal(w.Nemesis, w.EmployerOf(target));
            Assert.True(w.Player.Money > before);
            Assert.Contains(w.RivalMoves, m => m.Text.StartsWith("SOLD:"));
        }

        [Fact]
        public void LegacyCountsWhoYouBeatAndTheBeltsYouDefend()
        {
            var w = World();
            var a = w.Roster(w.Player).First();
            var b = w.Roster(w.Player).Skip(1).First();
            a.Fights.Clear(); b.Fights.Clear();
            a.Record = new DefyMma.Core.Fighters.Record(); b.Record = new DefyMma.Core.Fighters.Record();
            for (int i = 0; i < 6; i++)
            {
                a.Fights.Add(new ProFight { Week = i, Result = "W", OppOverall = 72 });
                b.Fights.Add(new ProFight { Week = i, Result = "W", OppOverall = 50 });
            }
            a.Record.Wins = b.Record.Wins = 6;
            Assert.True(w.Legacy(a).Score > w.Legacy(b).Score * 1.5, $"{w.Legacy(a).Score} vs {w.Legacy(b).Score}");

            // A champion who keeps defending becomes somebody.
            int before = w.Legacy(a).Score;
            for (int i = 0; i < 4; i++) a.Fights.Add(new ProFight { Week = 10 + i, Result = "W", Title = true, MainEvent = true, OppOverall = 70 });
            var info = w.Legacy(a);
            Assert.Equal(4, info.TitleWins);
            Assert.Equal(3, info.Defenses);
            Assert.True(info.Score > before + 30);
            Assert.True(info.TierIndex >= 3, $"{info.Tier} at {info.Score}");
            Assert.True(w.LegacyDraw(a) > w.LegacyDraw(b));
        }

        [Fact]
        public void YourBeltsKeepALineage()
        {
            var w = World(43);
            var wc = System.Enum.GetValues(typeof(WeightClass)).Cast<WeightClass>().First(x => w.Rankings(w.Player, x).Count(f => w.Available(f, w.Week + 3)) >= 2);
            var extra = w.FreeAgents.First(f => f.WeightClass == wc);
            w.SignContract(extra, w.Player, 2_000, 2_000, 3);
            var r = w.Rankings(w.Player, wc).Where(f => w.Available(f, w.Week + 3)).ToList();
            var e = w.NewEvent(3, Venue.All[0], 40, false);
            Assert.Null(w.AddBout(e, r[0], r[1], true));
            for (int i = 0; i < 3; i++) { foreach (var d in w.OpenDecisions.Where(d => d.Kind == "ShortCard").ToList()) w.Answer(d.Id, 1); w.AdvanceWeek(); }
            var bout = e.Bouts[0];
            if (bout.Cancelled || bout.Result!.Winner < 0) return; // nothing to crown this time
            var reign = Assert.Single(w.Reigns);
            var champ = w.FighterById(w.Player.Champions[wc])!;
            Assert.Equal(champ.Id, reign.FighterId);
            Assert.True(reign.Active);
            Assert.True(reign.BuiltHere, "a starter fighter crowned by you was built here");
            w.Release(champ);
            w.AdvanceWeek();
            Assert.False(reign.Active);
            Assert.Equal("vacated", reign.Ended);
        }

        [Fact]
        public void StarsWantMoreAsYourNameGrows()
        {
            var w = World();
            var star = w.Roster(w.Player).OrderByDescending(f => f.Attributes.Overall).First();
            var nobody = w.Roster(w.Player).OrderBy(f => f.Attributes.Overall).First();
            star.Hype = 85; nobody.Hype = 10;
            star.Attributes = star.Attributes.Shifted(Math.Max(0, 76 - star.Attributes.Overall)); // a star is good as well as famous
            w.Player.Reputation = 30;
            int starSmall = w.Ask(star), nobodySmall = w.Ask(nobody);
            w.Player.Reputation = 75;
            Assert.True(w.Ask(star) > starSmall * 3, $"{w.Ask(star)} vs {starSmall}");
            Assert.Equal(nobodySmall, w.Ask(nobody)); // the stage only matters to a name
            Assert.True(w.AskFor(star, 4) > Agents.Quote(star, false, 4, w.PromotionById("guerreiro")));
        }

        [Fact]
        public void NoStringsSponsorsJustSign()
        {
            // Offers are random, so look across a few worlds; any one of them showing a no-strings deal is enough.
            bool seen = false;
            foreach (ulong seed in new ulong[] { 41, 42, 43, 44 })
            {
                var w = World(seed);
                w.Player.Reputation = 40;
                w.Player.EventsHeld = 5;
                ProveBusiness(w, cards: 5, gatePerCard: 60_000, crowd: 1_500);
                // Hold reputation where it was: above 45 the PPV-only offers take its place, which isn't what this checks.
                for (int i = 0; i < 60 && w.SponsorDeals.All(d => d.Condition != SponsorCondition.None); i++) { w.Player.Reputation = 40; w.AdvanceWeek(); }
                Assert.DoesNotContain(w.Inbox, d => d.Kind == "Sponsor" && d.Text.Contains("No strings"));
                if (w.SponsorDeals.Any(d => d.Condition == SponsorCondition.None)) { seen = true; break; }
            }
            Assert.True(seen);
        }
    

        [Fact]
        public void MismatchStreakCountsOnlyRecentLopsidedWins()
        {
            var f = new Fighter { Id = "kid", FirstName = "Wonder", LastName = "Kid", Attributes = new Attributes().Shifted(30) }; // 80 overall
            f.Fights.Add(new ProFight { Result = "W", OppOverall = 78 }); // a real test
            f.Fights.Add(new ProFight { Result = "W", OppOverall = 62 });
            f.Fights.Add(new ProFight { Result = "W", OppOverall = 65 });
            f.Fights.Add(new ProFight { Result = "W", OppOverall = 70 });
            Assert.Equal(3, GameWorld.MismatchStreak(f));
            f.Fights.Add(new ProFight { Result = "W", OppOverall = 75 });
            Assert.Equal(0, GameWorld.MismatchStreak(f));
        }

        [Fact]
        public void StatementWinsHappenAcrossTheSport()
        {
            var w = World(5);
            new Autopilot(w).Run(1);
            Assert.Contains(w.Pros, f => f.Fights.Any(x => x.Statement));
        }
    

        [Fact]
        public void AChampionIsNeverRankedBelowTheirOwnFighters()
        {
            var w = World(7);
            new Autopilot(w).Run(1);
            int checkedChamps = 0;
            foreach (var p in w.Promotions)
                foreach (var (wc, id) in p.Champions)
                {
                    var list = w.WorldRankings(wc);
                    int at = list.FindIndex(f => f.Id == id);
                    if (at < 0) continue;
                    checkedChamps++;
                    Assert.DoesNotContain(list.Take(at), f => w.ContractOf(f.Id)?.PromotionId == p.Id);
                }
            Assert.True(checkedChamps > 0);
        }

        [Fact]
        public void AnUnbeatenRunOutranksALosingVeteranAtTheSameElo()
        {
            var w = World(7);
            var pair = w.Pros.Where(f => !w.IsChampion(f)).GroupBy(f => f.WeightClass).First(g => g.Count() >= 2).Take(2).ToList();
            Fighter kid = pair[0], vet = pair[1];
            kid.Elo = vet.Elo = 1700;
            kid.Fights.Clear(); vet.Fights.Clear();
            kid.Record = new DefyMma.Core.Fighters.Record { Wins = 6 }; vet.Record = new DefyMma.Core.Fighters.Record { Wins = 4, Losses = 4 };
            for (int i = 0; i < 6; i++) kid.Fights.Add(new ProFight { Week = w.Week, Result = "W" });
            foreach (var r in "WLWLLWLL") vet.Fights.Add(new ProFight { Week = w.Week, Result = r.ToString() });
            kid.LastFightWeek = vet.LastFightWeek = w.Week;
            Assert.True(w.RankScore(kid) > w.RankScore(vet) + 60);
        }

        [Fact]
        public void WinsOverRealOppositionGrowAFighterAndCoachesMakeItStick()
        {
            double Gain(bool win, double coach)
            {
                double total = 0;
                for (ulong seed = 1; seed <= 40; seed++)
                {
                    Fighter Mk(string n) => new Fighter { Id = n, FirstName = "T", LastName = n, Attributes = new Attributes().Shifted(10), Ceiling = new Attributes().Shifted(12) };
                    var f = Mk("f"); var opp = Mk("o");
                    f.Age = 22;
                    int before = f.Attributes.Overall;
                    var rng = new DefyMma.Core.Util.Rng(seed);
                    for (int k = 0; k < 5; k++)
                        Development.RecordFight(f, opp, new DefyMma.Core.Fight.FightResult { Winner = win ? 0 : 1, Method = DefyMma.Core.Fight.FinishMethod.Decision, Decision = DefyMma.Core.Fight.DecisionType.Unanimous }, 0, 0, rng, coach: coach);
                    total += f.Attributes.Overall - before;
                }
                return total / 40;
            }
            double winner = Gain(true, 0.5), loser = Gain(false, 0.5), coached = Gain(true, 1.0), alone = Gain(true, 0.0);
            Assert.True(winner >= 1, $"five good wins added {winner:F1} overall");
            Assert.True(winner > loser + 1, $"winner {winner:F1} vs loser {loser:F1}");
            Assert.True(coached > alone + 0.5, $"coached {coached:F1} vs alone {alone:F1}");
        }
    }
}
