using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Util;

namespace DefyMma.Core.Fighters
{
    /// <summary>The kinds of moment that go into a fighter's career story.</summary>
    public enum MomentKind
    {
        Origin, Debut, FirstWin, FirstFinish, Upset, Streak, TitleWin, TitleDefense, TitleLoss, BadLoss,
        Signed, Viral, Rivalry, LifeEvent, Injury, Retired, Legacy,
    }

    /// <summary>One line of a career timeline. Week is the game week; negative means before the game started.</summary>
    public sealed class Moment
    {
        public int Week { get; set; }
        public MomentKind Kind { get; set; }
        public string Text { get; set; } = "";
        /// <summary>A moment fighters bring up in the press: titles, upsets, bad knockouts, viral clips.</summary>
        public bool Big { get; set; }
        /// <summary>The other fighter involved, if any.</summary>
        public string OtherId { get; set; } = "";
    }

    public enum MemoryKind { Snub, BrokenPromise, KeptPromise, Respect, Refused }

    /// <summary>Something a promotion did to a fighter that they won't forget soon.</summary>
    public sealed class Memory
    {
        public int Week { get; set; }
        public MemoryKind Kind { get; set; }
        public string PromotionId { get; set; } = "";
        /// <summary>What they'd say about it, such as "putting them on the prelims at DEFY 4".</summary>
        public string Text { get; set; } = "";
        public bool Good => Kind == MemoryKind.KeptPromise || Kind == MemoryKind.Respect;
    }

    /// <summary>
    /// Who a fighter is outside the numbers: where they came up, how they walk out, how they
    /// celebrate, how they feel about their promotion, and the story of their career so far.
    /// </summary>
    public sealed class Persona
    {
        /// <summary>How they grew up, as a clause after the hometown: "as the oldest of five kids".</summary>
        public string Background { get; set; } = "";
        /// <summary>The gym they came up in.</summary>
        public string HomeGym { get; set; } = "";
        public string WalkoutSong { get; set; } = "";
        /// <summary>What they do after a win, as a verb phrase: "climbs the cage and salutes the crowd".</summary>
        public string Celebration { get; set; } = "";
        public string Catchphrase { get; set; } = "";
        /// <summary>0 to 100: how they feel about the promotion they fight for.</summary>
        public double Morale { get; set; } = 60;
        public List<Moment> Timeline { get; set; } = new List<Moment>();
        public List<Memory> Memories { get; set; } = new List<Memory>();
        /// <summary>Week of the last life event, so they don't pile up on one person.</summary>
        public int LastLifeEventWeek { get; set; } = -100;
        /// <summary>Week their first child was born, or -1.</summary>
        public int ParentSinceWeek { get; set; } = -1;
        public int ViralMoments { get; set; }

        public string MoodLabel => MoodOf(Morale);

        public static string MoodOf(double morale) => morale >= 70 ? "Happy" : morale >= 50 ? "Content" : morale >= 30 ? "Restless" : "Bitter";
    }

    /// <summary>Makes personas, and describes fighters in plain words.</summary>
    public static class Personas
    {
        /// <summary>The traits that shape how a fighter behaves, and are public knowledge once they're a pro.</summary>
        public static readonly Trait[] Personality =
        {
            Trait.Showman, Trait.Hothead, Trait.Loyal, Trait.Mercenary, Trait.PartyAnimal, Trait.Grinder,
            Trait.GymRat, Trait.Clutch, Trait.FrontRunner,
        };

        private static readonly string[] Backgrounds =
        {
            "as the oldest of five kids", "working nights to pay for gym fees", "as the child of two schoolteachers",
            "as a high school wrestling standout", "getting into fights until a coach took them in", "on a family farm",
            "in a family of fighters", "as a shy kid who found confidence in the gym", "and spent a few years in the army before fighting",
            "selling fruit at the market with their grandmother", "as a promising footballer until a knee injury", "in a tough part of town",
            "as a skinny kid who got picked on", "helping out in the family restaurant", "and started training to lose weight",
        };

        private static readonly string[] GymSuffix = { "Top Team", "Fight Academy", "Combat Club", "Fight Factory", "MMA", "Martial Arts" };

        private static readonly string[] SongTitles =
        {
            "Run It Back", "Concrete Heart", "No Retreat", "Hometown Smoke", "Iron Lung", "Last One Standing", "Thunder Road Blues",
            "Teeth", "Big Dog Energy", "Paper Crowns", "Ghost in the Ring", "Heavy Hands", "Midnight Engine", "Blood Orange Sky", "Pressure",
            "Still Here", "Wolves", "Broken Compass", "Gold Teeth", "Rise Up Slow",
        };

        private static readonly string[] Artists =
        {
            "The Night Shift", "Kilo Verde", "Brass Lantern", "MC Dorado", "Static Parade", "Lola Vex", "The Low Ceilings",
            "Ruff Draft", "Sons of August", "DJ Marrow", "Cinder & Ash", "Velvet Hammer", "The Back Rows", "Sabi Kaze",
        };

        private static readonly string[] Celebrations =
        {
            "climbs the cage and salutes the crowd", "drops to one knee and points to the sky", "bows to all four sides of the cage",
            "runs a lap of the cage with arms out like an airplane", "does a little dance in the center of the cage",
            "kneels and kisses the canvas", "hugs their coach and won't let go", "sits on the cage and soaks it in",
            "taps their wrist like they're checking the time", "salutes their corner",
        };
        private static readonly string[] ShowmanCelebrations =
        {
            "does a backflip off the cage", "hops the fence and celebrates with the front row",
            "struts around the cage pointing at the cameras", "grabs a camera and shouts at it",
        };
        private static readonly string[] HotheadCelebrations = { "screams at the crowd and pounds their chest", "jaws at the other corner until the ref pulls them away" };
        private static readonly string[] GrinderCelebrations = { "nods once and walks back to their corner", "helps their opponent up, shakes hands and leaves" };

        private static readonly string[] Catchphrases =
        {
            "Lights off, good night.", "Nobody does it like me.", "Bring the storm.", "One more round, always.", "Hard work, hard hands.",
            "Earned, not given.", "Same plan as always: hurt them.", "Keep the change.", "Too easy.", "That's the job.",
        };
        private static readonly string[] ShowmanPhrases = { "Pay me!", "You're welcome.", "Main event. Every time.", "Box office, baby." };
        private static readonly string[] HotheadPhrases = { "Say it to my face.", "I don't forget.", "Talk is cheap. I'm not." };
        private static readonly string[] GrinderPhrases = { "Back to work Monday.", "Just doing my job.", "No shortcuts." };

        private static readonly Dictionary<Archetype, string[]> Nicknames = new Dictionary<Archetype, string[]>
        {
            [Archetype.Boxer] = new[] { "Hands", "The Hammer", "Sweet Science", "Uppercut", "Smokey", "The Jab" },
            [Archetype.Kickboxer] = new[] { "The Axe", "Switch", "The Whip", "Scythe", "High Kick" },
            [Archetype.MuayThai] = new[] { "Elbows", "The Plum", "Eight Limbs", "Knees", "The Shin" },
            [Archetype.Wrestler] = new[] { "The Tractor", "Bulldozer", "Mat Rat", "The Anvil", "Double Leg" },
            [Archetype.Bjj] = new[] { "The Professor", "Python", "Octopus", "Choke Artist", "Black Belt" },
            [Archetype.Sambo] = new[] { "The Bear", "Iron Grip", "Leg Lock", "Tank" },
            [Archetype.Judo] = new[] { "Ippon", "The Throw", "Hip Toss", "Slam" },
            [Archetype.Brawler] = new[] { "Wrecking Ball", "Dynamite", "Chaos", "The Storm", "Bar Fight" },
            [Archetype.AllRounder] = new[] { "Swiss Army", "The Complete", "Problem", "Wildcard", "Blueprint" },
        };
        private static readonly string[] ShowmanNicknames = { "Prime Time", "Showtime", "Hollywood", "Main Event", "Superstar" };
        private static readonly string[] HotheadNicknames = { "Mad Dog", "Hothead", "The Fuse", "Trouble" };
        private static readonly string[] GrinderNicknames = { "The Mule", "Workhorse", "Quiet Storm", "Lunchbox" };

        /// <summary>A stable random stream for one fighter, separate from the world's, so a persona never changes the world.</summary>
        public static Rng RngFor(Fighter f, string salt)
        {
            ulong h = 1469598103934665603UL;
            foreach (char ch in f.Id + "|" + f.FullName + "|" + salt) { h ^= ch; h *= 1099511628211UL; }
            return new Rng(h);
        }

        /// <summary>The temperament traits a fighter is born with, beyond the ones the generator rolls.</summary>
        public static void RollTemperament(Fighter f)
        {
            var rng = RngFor(f, "temper");
            if (rng.Chance(0.10)) f.Traits.Add(Trait.Hothead);
            if (!f.Has(Trait.PartyAnimal) && !f.Has(Trait.Showman) && rng.Chance(0.12)) f.Traits.Add(Trait.Grinder);
        }

        /// <summary>Fills in who they are: background, gym, walkout, celebration, catchphrase and how they start out feeling.</summary>
        public static void Fill(Fighter f, string? gym = null)
        {
            var rng = RngFor(f, "persona");
            var p = f.Persona;
            p.Background = rng.Pick(Backgrounds);
            string city = f.Hometown.Split(',')[0].Trim();
            p.HomeGym = gym ?? $"{(city == "" ? f.LastName : city)} {rng.Pick(GymSuffix)}";
            p.WalkoutSong = $"\"{rng.Pick(SongTitles)}\" by {rng.Pick(Artists)}";
            p.Celebration = f.Has(Trait.Showman) ? rng.Pick(ShowmanCelebrations)
                : f.Has(Trait.Hothead) ? rng.Pick(HotheadCelebrations)
                : f.Has(Trait.Grinder) ? rng.Pick(GrinderCelebrations)
                : rng.Pick(Celebrations);
            p.Catchphrase = f.Has(Trait.Showman) ? rng.Pick(ShowmanPhrases)
                : f.Has(Trait.Hothead) ? rng.Pick(HotheadPhrases)
                : f.Has(Trait.Grinder) ? rng.Pick(GrinderPhrases)
                : rng.Pick(Catchphrases);
            p.Morale = Baseline(f) + rng.Range(-6, 7);
        }

        /// <summary>Where a fighter's mood settles when nothing is happening.</summary>
        public static double Baseline(Fighter f) => f.Has(Trait.Loyal) ? 66 : f.Has(Trait.Mercenary) ? 55 : f.Has(Trait.Hothead) ? 56 : 60;

        /// <summary>A ring name, given when a fighter turns pro. Not everyone gets one.</summary>
        public static void EnsureNickname(Fighter f)
        {
            if (!string.IsNullOrEmpty(f.Nickname)) return;
            var rng = RngFor(f, "nick");
            if (!rng.Chance(f.Has(Trait.Showman) ? 0.95 : 0.6)) return;
            var pool = f.Has(Trait.Showman) && rng.Chance(0.6) ? ShowmanNicknames
                : f.Has(Trait.Hothead) && rng.Chance(0.5) ? HotheadNicknames
                : f.Has(Trait.Grinder) && rng.Chance(0.5) ? GrinderNicknames
                : Nicknames[f.Archetype];
            f.Nickname = rng.Pick(pool);
        }

        /// <summary>The pre-game career: a line or two about how they got here.</summary>
        public static void SeedHistory(Fighter f)
        {
            if (f.Persona.Timeline.Count > 0) return;
            var rng = RngFor(f, "history");
            int pros = f.Record.Wins + f.Record.Losses + f.Record.Draws;
            if (pros == 0) return;
            int debutAge = Math.Max(18, f.Age - (int)Math.Ceiling(pros / 2.2));
            Add(f, -1, MomentKind.Origin, $"Turned pro at {debutAge} out of {f.Persona.HomeGym}.");
            if (f.Record.Wins >= 8 && f.Record.Wins >= f.Record.Losses * 3)
                Add(f, -1, MomentKind.TitleWin, $"Won a regional title on the way up.", big: true);
            else if (f.Record.Losses >= 4 && rng.Chance(0.5))
                Add(f, -1, MomentKind.BadLoss, "Lost three straight early on and nearly quit.");
            if (f.Record.Wins >= 5 && rng.Chance(0.35))
                Add(f, -1, MomentKind.Upset, "Made their name with an upset nobody saw coming.", big: true);
        }

        public static Moment Add(Fighter f, int week, MomentKind kind, string text, bool big = false, string otherId = "")
        {
            var m = new Moment { Week = week, Kind = kind, Text = text, Big = big, OtherId = otherId };
            f.Persona.Timeline.Add(m);
            if (f.Persona.Timeline.Count > 60)
            {
                int i = f.Persona.Timeline.FindIndex(x => !x.Big);
                f.Persona.Timeline.RemoveAt(i >= 0 ? i : 0);
            }
            return m;
        }

        /// <summary>How they fight, in words a fan would use: "Pressure boxer who fades late".</summary>
        public static string PlainStyle(Fighter f)
        {
            var a = f.Attributes;
            string noun = f.Archetype switch
            {
                Archetype.Boxer => "boxer", Archetype.Kickboxer => "kickboxer", Archetype.MuayThai => "Muay Thai striker",
                Archetype.Wrestler => "wrestler", Archetype.Bjj => "jiu-jitsu ace", Archetype.Sambo => "sambo grappler",
                Archetype.Judo => "judoka", Archetype.Brawler => "brawler", _ => "all-rounder",
            };
            bool grappler = f.Archetype == Archetype.Wrestler || f.Archetype == Archetype.Bjj || f.Archetype == Archetype.Sambo || f.Archetype == Archetype.Judo;
            string adj = a.Aggression >= 65 && f.Archetype != Archetype.Brawler ? (grappler ? "relentless" : "pressure")
                : a.Power >= 72 && !grappler ? "heavy-handed"
                : a.Speed >= 72 ? "slick"
                : grappler && a.TopControl >= 68 ? "smothering"
                : a.FightIQ >= 68 && a.Aggression < 55 ? "patient"
                : a.Aggression <= 38 ? "cautious"
                : "";
            string clause = a.Cardio <= 45 ? "who fades late"
                : a.Chin <= 42 ? "with a suspect chin"
                : !grappler && a.TakedownDefense <= 42 ? "who struggles if it hits the mat"
                : a.StrikeDefense <= 40 ? "who gets hit a lot"
                : a.Cardio >= 74 ? "who never slows down"
                : a.Power >= 76 ? "with one-punch power"
                : a.Submissions >= 74 ? "who hunts the neck"
                : a.Chin >= 76 ? "who can take a shot"
                : a.Heart >= 76 ? "who never quits"
                : a.FightIQ >= 72 ? "who out-thinks people"
                : "";
            string s = (adj == "" ? noun : adj + " " + noun) + (clause == "" ? "" : " " + clause);
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        public static string TraitLine(Trait t) => t switch
        {
            Trait.Showman => "Lives for the cameras and never turns down a microphone.",
            Trait.Hothead => "Short fuse, in the cage and out of it.",
            Trait.Loyal => "Fiercely loyal to their coach and the people who got them here.",
            Trait.Mercenary => "Treats fighting as a business and follows the money.",
            Trait.PartyAnimal => "Loves the nightlife a little too much.",
            Trait.Grinder => "A quiet grinder who lets the work do the talking.",
            Trait.GymRat => "First in the gym, last to leave.",
            Trait.Clutch => "The bigger the moment, the better they get.",
            Trait.FrontRunner => "Great when it's going their way. Less so when it isn't.",
            _ => "",
        };

        /// <summary>What a trait makes them do, for the profile.</summary>
        public static string TraitEffect(Trait t) => t switch
        {
            Trait.Showman => "Calls people out, heats up press conferences, gains extra hype. Won't sit on the prelims.",
            Trait.Hothead => "Rivalries burn hotter. Fights angry: more aggressive, less careful. Walks out of talks fast. Trouble finds them.",
            Trait.Loyal => "Takes less to stay, hates leaving a coach, wants to fight at home. Remembers how you treat them.",
            Trait.Mercenary => "Asks for more and wants every dollar of a demand. Will fight anyone, even a friend, for a price.",
            Trait.PartyAnimal => "Develops slower and can show up out of shape. Ends up in the news.",
            Trait.Grinder => "Always in shape, rarely complains, takes any fight. Doesn't sell much.",
            Trait.GymRat => "Improves faster in training.",
            Trait.Clutch => "Never ducks a big fight. Rises in title fights.",
            Trait.FrontRunner => "Avoids dangerous fights. Fades when it goes wrong.",
            _ => "",
        };
    }
}
