using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;
using Xunit;

namespace DefyMma.Tests
{
    /// <summary>Fighters as people: who they are, how they feel, who they like, and the story of their career.</summary>
    public class PersonalityTests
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
        public void EveryProIsAPerson()
        {
            var w = NewWorld();
            foreach (var f in w.Pros)
            {
                var p = f.Persona;
                Assert.False(string.IsNullOrWhiteSpace(p.HomeGym), f.FullName);
                Assert.False(string.IsNullOrWhiteSpace(p.WalkoutSong));
                Assert.False(string.IsNullOrWhiteSpace(p.Celebration));
                Assert.False(string.IsNullOrWhiteSpace(p.Catchphrase));
                Assert.InRange(p.Morale, 40, 80);
                var bio = w.Bio(f);
                Assert.Contains(f.Hometown, bio);
                Assert.Contains(Personas.PlainStyle(f), bio);
            }
            // Most pros have a ring name, and most with a record have a backstory.
            Assert.True(w.Pros.Count(f => f.Nickname != "") > w.Pros.Count / 2);
            Assert.True(w.Pros.Where(f => f.Record.Wins + f.Record.Losses > 0).All(f => f.Persona.Timeline.Count > 0));
            // The new temperaments show up in the population.
            Assert.Contains(w.Pros, f => f.Has(Trait.Hothead));
            Assert.Contains(w.Pros, f => f.Has(Trait.Grinder));
            Assert.DoesNotContain(w.Pros, f => f.Has(Trait.Grinder) && (f.Has(Trait.Showman) || f.Has(Trait.PartyAnimal)));
        }

        [Fact]
        public void PersonasAreStableForASeed()
        {
            var a = NewWorld(9).Pros.Take(40).Select(f => (f.Nickname, f.Persona.WalkoutSong, f.Persona.HomeGym, f.Persona.Background)).ToList();
            var b = NewWorld(9).Pros.Take(40).Select(f => (f.Nickname, f.Persona.WalkoutSong, f.Persona.HomeGym, f.Persona.Background)).ToList();
            Assert.Equal(a, b);
        }

        [Fact]
        public void StyleIsDescribedInPlainWords()
        {
            var f = new Fighter { Archetype = Archetype.Boxer, Attributes = new Attributes { Aggression = 75, Cardio = 35 } };
            Assert.Equal("Pressure boxer who fades late", Personas.PlainStyle(f));
            f = new Fighter { Archetype = Archetype.Wrestler, Attributes = new Attributes { TopControl = 75, Cardio = 80 } };
            Assert.Equal("Smothering wrestler who never slows down", Personas.PlainStyle(f));
        }

        [Fact]
        public void RefusingARaiseIsRememberedAndCostsYouAtContractTime()
        {
            var w = NewWorld();
            var f = w.Roster(w.Player).First();
            f.Traits = new() { };
            int show = Agents.AskingShow(f, w.IsChampion(f)), fights = GameWorld.PreferredLength(f);
            show = Agents.RoundMoney(show * 1.15);
            var happy = w.OfferContract(f, show, show, fights);

            var w2 = NewWorld();
            var g = w2.Roster(w2.Player).First();
            g.Traits = new() { };
            g.Persona.Morale = 15;
            for (int i = 0; i < 3; i++) g.Persona.Memories.Add(new Memory { Week = 0, Kind = MemoryKind.Refused, PromotionId = w2.Player.Id, Text = "being told to earn a raise" });
            Assert.Equal("Bitter", g.Persona.MoodLabel);
            Assert.True(w2.MoodPremium(g) > 0.1);
            var bitter = w2.OfferContract(g, show, show, fights);
            Assert.Equal(AgentAnswer.Accepted, happy.Answer);
            Assert.NotEqual(AgentAnswer.Accepted, bitter.Answer);
            Assert.Contains("haven't forgotten", bitter.Message);
        }

        [Fact]
        public void FriendsWontFightEachOtherUnlessThePriceIsRight()
        {
            var w = NewWorld();
            var (a, b) = MyPair(w);
            var e = w.NewEvent(6, Venue.All[0], 30, false);
            a.Traits = new() { }; b.Traits = new() { };
            w.AddBond(a, b, 60, "Came up together at Test Gym");
            Assert.True(w.AreFriends(a, b));
            Assert.Contains(w.Friends(a), x => x.f == b);
            Assert.Equal(BoutStance.Decline, w.AskFighter(a, b, e, false, false).Stance);
            a.Traits = new() { Trait.Mercenary };
            var merc = w.AskFighter(a, b, e, false, false);
            Assert.Equal(BoutStance.Demand, merc.Stance);
            Assert.True(merc.ExtraPurse >= 1000);
        }

        [Fact]
        public void BadBloodMakesThemWantTheFight()
        {
            var w = NewWorld();
            var (a, b) = MyPair(w);
            var e = w.NewEvent(6, Venue.All[0], 30, false);
            w.AddBond(a, b, -60, "Got into it in training");
            Assert.Contains(w.Enemies(a), x => x.f == b);
            var ans = w.AskFighter(a, b, e, false, false);
            Assert.Equal(BoutStance.Accept, ans.Stance);
            Assert.True(ans.Wanted);
        }

        [Fact]
        public void HotheadsFightAngryAndBitterFightersFightFlat()
        {
            var w = NewWorld();
            var (a, b) = MyPair(w);
            var e = w.NewEvent(6, Venue.All[0], 30, false);
            w.AddBout(e, a, b, false);
            var bout = e.Bouts[0];
            a.Traits = new() { Trait.Hothead };
            w.AddHeat(a, b, 40);
            var mind = w.MindFor(a, b, e, bout);
            Assert.True(mind.Aggression >= 10 && mind.StrikeDefense < 0 && mind.Pace > 0);
            Assert.Contains(mind.Notes, n => n.Contains("angry"));

            a.Traits = new() { };
            a.Persona.Morale = 10;
            var flat = w.MindFor(a, b, e, bout);
            Assert.True(flat.Heart < 0);
            // The fight works on a copy: ratings never change.
            int before = a.Attributes.Heart;
            var copy = flat.Apply(a.Attributes);
            Assert.Equal(before, a.Attributes.Heart);
            Assert.Equal(before + flat.Heart, copy.Heart);
        }

        [Fact]
        public void EmptyMindsLeaveTheFightExactlyAsItWas()
        {
            var w = NewWorld();
            var (a, b) = MyPair(w);
            var r1 = new FightEngine(a, b, new FightOptions { Seed = 77 }).RunToEnd();
            var r2 = new FightEngine(a, b, new FightOptions { Seed = 77, MindA = new FightMind(), MindB = new FightMind() }).RunToEnd();
            Assert.Equal(r1.MethodText + r1.Round + r1.TimeInRound, r2.MethodText + r2.Round + r2.TimeInRound);
        }

        [Fact]
        public void FightsWriteTheCareerStoryAndThePressUsesIt()
        {
            var w = NewWorld(5);
            var e = w.NewEvent(3, Venue.All[0], 40, false);
            foreach (WeightClass wc in System.Enum.GetValues(typeof(WeightClass)))
            {
                var r = w.Rankings(w.Player, wc).Where(f => w.Available(f, e.Week)).ToList();
                if (r.Count >= 2) { w.Bonds.Clear(); w.AddBout(e, r[0], r[1], false); }
            }
            w.SetSegment(e, e.Bouts.Count - 1, CardSegment.Prelims);
            var prelim = e.Bouts[^1];
            var pf = w.FighterById(prelim.AId)!;
            pf.Traits.Remove(Trait.Grinder);
            pf.Hype = 70;
            Assert.Equal(CardSegment.Prelims, prelim.Segment);
            for (int i = 0; i < 3; i++) w.AdvanceWeek();
            var fought = e.Bouts.Where(b => b.Result != null).SelectMany(b => new[] { w.FighterById(b.AId)!, w.FighterById(b.BId)! }).ToList();
            Assert.NotEmpty(fought);
            var headliners = e.Bouts.First(b => b.Result != null);
            foreach (var id in new[] { headliners.AId, headliners.BId })
                Assert.Contains(w.FighterById(id)!.Persona.Timeline, m => m.Week > 0 && m.Text.StartsWith("First main event"));
            Assert.All(e.Bouts.Where(b => b.Result != null), b => Assert.NotNull(b.MindA));
            // The hyped fighter on the prelims took it personally.
            if (prelim.Result != null)
                Assert.True(pf.Persona.Memories.Any(m => m.Kind == MemoryKind.Snub), $"hype {pf.Hype}, segment {prelim.Segment}, memories {pf.Persona.Memories.Count}");
            // The recap mentions the winner's celebration.
            var recap = w.Press.First(p => p.Kind == PressKind.Recap && p.Mine);
            var main = e.Bouts.First(b => b.Result != null && b.Result.Winner >= 0);
            var winner = w.FighterById(main.Result!.Winner == 0 ? main.AId : main.BId)!;
            Assert.Contains(recap.Body, line => line.Contains(winner.Persona.Celebration));
        }

        [Fact]
        public void LivesHappenOutsideTheCage()
        {
            var w = NewWorld(7);
            for (int i = 0; i < 104; i++) w.AdvanceWeek();
            var life = w.Inbox.Where(d => d.Kind == "Life").ToList();
            var news = w.News.Where(n => n.Text.StartsWith("BEEF:") || n.Text.StartsWith("LIFE:") || n.Text.StartsWith("LOCKER ROOM:") || n.Text.StartsWith("GOOD PRESS:") || n.Text.StartsWith("PRESS: ")).ToList();
            Assert.True(life.Count + news.Count >= 3, $"{life.Count} life decisions and {news.Count} stories in two years");
            Assert.InRange(life.Count, 0, 12);
            // Life events are spaced out, not a soap opera every week.
            var weeks = life.Select(d => d.Week).OrderBy(x => x).ToList();
            for (int i = 1; i < weeks.Count; i++) Assert.True(weeks[i] - weeks[i - 1] >= GameWorld.LifeEventGapWeeks, $"life events in weeks {weeks[i - 1]} and {weeks[i]}");
            Assert.All(life.Where(d => d.Resolved), d => Assert.False(string.IsNullOrEmpty(d.Outcome)));
        }

        [Fact]
        public void HomeFightPromisesAreKeptOrBroken()
        {
            var w = NewWorld();
            var f = w.Roster(w.Player).First();
            w.Promises.Add(new HeldPromise { FighterId = f.Id, Kind = "HomeFight", Text = "a fight at home", MadeWeek = 0, DeadlineWeek = 2, RegionId = "nowhere" });
            double before = f.Persona.Morale;
            for (int i = 0; i < 4; i++) w.AdvanceWeek();
            Assert.Empty(w.Promises.Where(p => p.FighterId == f.Id));
            Assert.Contains(f.Persona.Memories, m => m.Kind == MemoryKind.BrokenPromise);
            Assert.True(f.Persona.Morale < before - 10);
            Assert.Contains(w.News, n => n.Text.StartsWith("BROKEN PROMISE"));
        }

        [Fact]
        public void DisciplinedFightersMakeWeight()
        {
            var w = NewWorld(5);
            var strict = w.Pros.OrderByDescending(f => w.Discipline(f)).First();
            var wild = w.Pros.Where(f => f.WeightClass != WeightClass.Heavyweight).OrderBy(f => w.Discipline(f)).First();
            Assert.True(w.Discipline(strict) > w.Discipline(wild) + 30);
            Assert.True(w.MissChance(wild) > w.MissChance(strict) * 5, $"{w.MissChance(wild)} vs {w.MissChance(strict)}");
            Assert.True(w.MissChance(strict) < 0.01);
            // Gym rats are stricter than party animals, on average.
            var rats = w.Pros.Where(f => f.Has(Trait.GymRat)).ToList();
            var party = w.Pros.Where(f => f.Has(Trait.PartyAnimal)).ToList();
            if (rats.Count > 3 && party.Count > 3) Assert.True(rats.Average(f => w.Discipline(f)) > party.Average(f => w.Discipline(f)) + 15);
        }

        [Fact]
        public void EveryCardHasWeighInsAndMissesCost()
        {
            var w = NewWorld(6);
            for (int i = 0; i < 104; i++) w.AdvanceWeek();
            var bouts = w.Events.Where(e => e.Done).SelectMany(e => e.Bouts).Where(b => b.WeighA != null).ToList();
            Assert.True(bouts.Count > 200, $"{bouts.Count} bouts weighed");
            Assert.All(bouts, b => Assert.InRange(b.WeighA!.Pounds, 100, 270));
            var missed = bouts.Where(b => b.WeighA!.Missed || b.WeighB!.Missed).ToList();
            // Misses happen, but they're the exception.
            Assert.InRange(missed.Count, 1, bouts.Count / 10);
            // A miss is never a title fight, and the miss shows up in how they fought.
            Assert.All(missed.Where(b => !b.Cancelled), b => Assert.False(b.TitleFight));
            Assert.Contains(missed.Where(b => !b.Cancelled && b.Result != null), b =>
                (b.WeighA!.Missed ? b.MindA : b.MindB)!.Notes.Any(n => n.Contains("missed weight")));
            Assert.Contains(w.Press, p => p.Kind == PressKind.WeighIn);
        }
    }
}
