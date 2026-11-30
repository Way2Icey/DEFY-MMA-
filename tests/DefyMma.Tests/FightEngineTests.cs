using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using Xunit;

namespace DefyMma.Tests
{
    public class FightEngineTests
    {
        private static Fighter Make(string last, int shift = 0, string style = "")
        {
            return new Fighter
            {
                Id = last.ToLower(), FirstName = "Test", LastName = last, Style = style,
                Attributes = new Attributes().Shifted(shift),
            };
        }

        private static Fighter Striker() => new Fighter
        {
            Id = "striker", FirstName = "Sam", LastName = "Striker",
            Attributes = new Attributes { Boxing = 85, Kicks = 75, Power = 80, Accuracy = 75, StrikeDefense = 72, Takedowns = 30, TakedownDefense = 55, TopControl = 40, Submissions = 30 },
        };

        private static Fighter Grappler() => new Fighter
        {
            Id = "grappler", FirstName = "Gus", LastName = "Grappler",
            Attributes = new Attributes { Boxing = 45, Kicks = 40, Power = 55, Takedowns = 88, TakedownDefense = 75, TopControl = 85, Submissions = 82, SubmissionDefense = 80, Scrambles = 78 },
        };

        [Fact]
        public void SameSeedReplaysTheExactFight()
        {
            var a = Make("Alpha"); var b = Make("Bravo");
            var first = new FightEngine(a, b, new FightOptions { Seed = 99 });
            var second = new FightEngine(a, b, new FightOptions { Seed = 99 });
            var r1 = first.RunToEnd();
            var r2 = second.RunToEnd();

            Assert.Equal(first.Log.Select(e => e.ToString()), second.Log.Select(e => e.ToString()));
            Assert.Equal(r1.Winner, r2.Winner);
            Assert.Equal(r1.MethodText, r2.MethodText);
            Assert.Equal(r1.TimeInRound, r2.TimeInRound);
        }

        [Fact]
        public void DifferentSeedsGiveDifferentFights()
        {
            // Typical pros (all-50 fighters have no power or subs, so they mostly go to the cards).
            var a = Make("Alpha", 15); var b = Make("Bravo", 15);
            var outcomes = Enumerable.Range(1, 50)
                .Select(s => new FightEngine(a, b, new FightOptions { Seed = (ulong)s }).RunToEnd())
                .Select(r => $"{r.Winner}-{r.Method}-{r.Round}")
                .Distinct()
                .Count();
            Assert.True(outcomes >= 5, $"only {outcomes} distinct outcomes");
        }

        [Theory]
        [InlineData(3)]
        [InlineData(5)]
        public void EveryFightEndsWithAValidResult(int rounds)
        {
            var a = Striker(); var b = Grappler();
            for (ulong seed = 1; seed <= 300; seed++)
            {
                var engine = new FightEngine(a, b, new FightOptions { Seed = seed, Rounds = rounds });
                var r = engine.RunToEnd();

                Assert.True(engine.IsOver);
                Assert.InRange(r.Round, 1, rounds);
                Assert.InRange(r.TimeInRound, 1, FightEngine.RoundSeconds);
                Assert.Equal(EventKind.FightEnd, engine.Log.Last(e => e.Kind != EventKind.Scorecards).Kind);
                if (r.IsFinish)
                {
                    Assert.InRange(r.Winner, 0, 1);
                    Assert.Empty(r.Scorecards);
                }
                else
                {
                    Assert.Equal(rounds, r.Round);
                    Assert.Equal(3, r.Scorecards.Length);
                    Assert.All(r.Scorecards, card => Assert.InRange(card[0], rounds * 7, rounds * 10));
                }
                for (int i = 0; i < 2; i++) Assert.InRange(engine.Stamina(i), 0, 100);
            }
        }

        [Fact]
        public void ClockOnlyRunsDownWithinARound()
        {
            var engine = new FightEngine(Make("Alpha"), Make("Bravo"), new FightOptions { Seed = 7 });
            engine.RunToEnd();
            foreach (var round in engine.Log.Where(e => e.Kind != EventKind.RoundEnd && e.Kind != EventKind.CornerAdvice && e.Kind != EventKind.FightEnd && e.Kind != EventKind.Scorecards).GroupBy(e => e.Round))
            {
                var clocks = round.Select(e => e.SecondsLeft).ToList();
                for (int i = 1; i < clocks.Count; i++)
                    Assert.True(clocks[i] <= clocks[i - 1], $"round {round.Key}: {clocks[i - 1]} then {clocks[i]}");
            }
        }

        [Fact]
        public void BetterFighterWinsMostOfTheTime()
        {
            var better = Make("Better", +15);
            var worse = Make("Worse");
            int wins = 0, n = 500;
            for (ulong s = 1; s <= (ulong)n; s++)
                if (new FightEngine(better, worse, new FightOptions { Seed = s }).RunToEnd().Winner == 0) wins++;
            double rate = wins / (double)n;
            // +15 on every rating is a mismatch; it was already ~98.5% before style-driven finishes.
            Assert.InRange(rate, 0.75, 1.0);
        }

        [Fact]
        public void EvenMatchupIsRoughlyEven()
        {
            var a = Make("Alpha"); var b = Make("Bravo");
            int winsA = 0, n = 1000;
            for (ulong s = 1; s <= (ulong)n; s++)
                if (new FightEngine(a, b, new FightOptions { Seed = s }).RunToEnd().Winner == 0) winsA++;
            Assert.InRange(winsA / (double)n, 0.42, 0.58);
        }

        [Fact]
        public void FinishRateLooksLikeRealMma()
        {
            // Real top-level MMA finishes roughly half its fights.
            var pairs = new[] { (Striker(), Grappler()), (Make("Alpha"), Make("Bravo")), (Striker(), Make("Bravo")) };
            int finishes = 0, n = 0;
            foreach (var (a, b) in pairs)
                for (ulong s = 1; s <= 400; s++, n++)
                    if (new FightEngine(a, b, new FightOptions { Seed = s }).RunToEnd().IsFinish) finishes++;
            Assert.InRange(finishes / (double)n, 0.3, 0.75);
        }

        [Fact]
        public void StylesShowUpInTheStats()
        {
            int strikerSig = 0, grapplerSig = 0, strikerTd = 0, grapplerTd = 0, grapplerSubs = 0, strikerSubs = 0;
            for (ulong s = 1; s <= 300; s++)
            {
                var r = new FightEngine(Striker(), Grappler(), new FightOptions { Seed = s }).RunToEnd();
                strikerSig += r.Totals[0].SigLanded; grapplerSig += r.Totals[1].SigLanded;
                strikerTd += r.Totals[0].Takedowns; grapplerTd += r.Totals[1].Takedowns;
                strikerSubs += r.Totals[0].SubAttempts; grapplerSubs += r.Totals[1].SubAttempts;
            }
            Assert.True(grapplerTd > strikerTd * 3, $"takedowns {grapplerTd} vs {strikerTd}");
            Assert.True(grapplerSubs > strikerSubs * 3, $"sub attempts {grapplerSubs} vs {strikerSubs}");
        }
    

        private static Fighter Puncher() => new Fighter
        {
            Id = "puncher", FirstName = "Hal", LastName = "Hammer",
            Attributes = new Attributes { Boxing = 70, Power = 92, Accuracy = 65, StrikeDefense = 60, Chin = 65, Takedowns = 35, TakedownDefense = 60, Submissions = 35 },
        };

        private static Fighter Technician() => new Fighter
        {
            Id = "tech", FirstName = "Tom", LastName = "Points",
            Attributes = new Attributes { Boxing = 75, Kicks = 65, Power = 45, Accuracy = 75, StrikeDefense = 72, Chin = 65, Takedowns = 50, TakedownDefense = 65, Submissions = 40, FightIQ = 70 },
        };

        [Fact]
        public void HowAFighterWinsFollowsTheirStyle()
        {
            int Share(Fighter f, System.Func<FightResult, bool> how)
            {
                int wins = 0, hits = 0;
                var opp = Make("Opp", 12);
                for (ulong s = 1; s <= 600; s++)
                {
                    var r = new FightEngine(f, opp, new FightOptions { Seed = s }).RunToEnd();
                    if (r.Winner != 0) continue;
                    wins++; if (how(r)) hits++;
                }
                return wins == 0 ? 0 : hits * 100 / wins;
            }
            bool Strikes(FightResult r) => r.Method == FinishMethod.KO || r.Method == FinishMethod.TKO;
            int punch = Share(Puncher(), Strikes), tech = Share(Technician(), Strikes);
            int techDec = Share(Technician(), r => r.Method == FinishMethod.Decision);
            int grapSub = Share(Grappler(), r => r.Method == FinishMethod.Submission);
            Assert.True(punch >= 50, $"heavy hitter finished only {punch}% of wins by KO/TKO");
            Assert.True(tech <= 25, $"light hitter finished {tech}% of wins by KO/TKO");
            Assert.True(techDec >= 60, $"technician won only {techDec}% on the cards");
            Assert.True(grapSub >= 30, $"sub specialist won only {grapSub}% by submission");
        }
    

        [Fact]
        public void UpsetsAndSplitDecisionsHappen()
        {
            var fav = Make("Fav", 19); var dog = Make("Dog", 15);
            int favWins = 0, decisions = 0, splits = 0, n = 800;
            for (ulong s = 1; s <= (ulong)n; s++)
            {
                var r = new FightEngine(fav, dog, new FightOptions { Seed = s }).RunToEnd();
                if (r.Winner == 0) favWins++;
                if (r.Method == FinishMethod.Decision) { decisions++; if (r.Decision != DecisionType.Unanimous) splits++; }
            }
            // A small edge wins more often than not, but nowhere near every time.
            Assert.InRange(favWins / (double)n, 0.55, 0.85);
            Assert.True(splits * 100 / decisions >= 12, $"only {splits} of {decisions} decisions were split or majority");
        }
    

        [Fact]
        public void APhenomAgainstClearlyWorseOppositionRarelySlips()
        {
            var kid = Make("Kid", 35); var opp = Make("Opp", 20);
            int wins = 0, n = 1000;
            for (ulong s = 1; s <= (ulong)n; s++)
                if (new FightEngine(kid, opp, new FightOptions { Seed = s }).RunToEnd().Winner == 0) wins++;
            // About 19 in 20: a careful build has a real shot at 10-0, but it isn't guaranteed.
            Assert.InRange(wins / (double)n, 0.9, 0.99);
        }

        [Fact]
        public void StylesMatterBeyondOverall()
        {
            Fighter Mk(string n, System.Action<Attributes> set) { var a = new Attributes().Shifted(15); set(a); return new Fighter { Id = n, FirstName = "T", LastName = n, Attributes = a, WeightClass = WeightClass.Lightweight }; }
            var wrestler = Mk("Wr", a => { a.Takedowns = 88; a.TopControl = 82; a.Scrambles = 75; a.TakedownDefense = 80; a.Boxing = 52; a.Kicks = 45; a.Accuracy = 55; a.Power = 58; });
            double Rate(int tdd)
            {
                var striker = Mk("St", a => { a.Boxing = 85; a.Kicks = 80; a.Accuracy = 80; a.Power = 78; a.StrikeDefense = 75; a.TakedownDefense = tdd; a.Takedowns = 40; a.TopControl = 45; });
                int w = 0; for (ulong s = 1; s <= 600; s++) if (new FightEngine(wrestler, striker, new FightOptions { Seed = s }).RunToEnd().Winner == 0) w++;
                return w / 600.0;
            }
            double vsLeaky = Rate(35), vsWall = Rate(90);
            Assert.True(vsLeaky > 0.62, $"wrestler vs bad takedown defense won {vsLeaky:P0}");
            Assert.True(vsWall < 0.48, $"wrestler vs great takedown defense won {vsWall:P0}");
            Assert.True(Matchup.Chance(wrestler, Mk("St2", a => { a.Boxing = 85; a.Kicks = 80; a.Accuracy = 80; a.Power = 78; a.TakedownDefense = 35; a.Takedowns = 40; })) > 0.55);
        }
    }
}
