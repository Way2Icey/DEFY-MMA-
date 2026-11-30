using System;
using System.Collections.Generic;

namespace DefyMma.Core.Fighters
{
    /// <summary>Every rating, so growth code can loop over them without reflection.</summary>
    public enum AttrId
    {
        Boxing, Kicks, ClinchStriking, Power, Accuracy, StrikeDefense,
        Takedowns, TakedownDefense, TopControl, Submissions, SubmissionDefense, Scrambles,
        Cardio, Chin, Recovery, Strength, Speed,
        FightIQ, Composure, Aggression, Heart,
    }

    public enum AttrGroup { Striking, Grappling, Physical, Mental }

    /// <summary>Base fighting style. Shapes where a fighter's ceiling is high or low.</summary>
    public enum Archetype { Boxer, Kickboxer, MuayThai, Wrestler, Bjj, Sambo, Judo, Brawler, AllRounder }

    /// <summary>Hidden personality and body traits. Scouts reveal them over time.</summary>
    public enum Trait
    {
        EarlyBloomer, LateBloomer, GymRat, PartyAnimal, FastLearner,
        IronChin, GlassChin, Clutch, FrontRunner, Showman, Loyal, Mercenary, InjuryProne, Durable,
        Hothead, Grinder,
    }
    public enum Stance { Orthodox, Southpaw, Switch }

    public enum WeightClass
    {
        Flyweight, Bantamweight, Featherweight, Lightweight,
        Welterweight, Middleweight, LightHeavyweight, Heavyweight
    }

    /// <summary>Fighter ratings, all 0 to 100.</summary>
    public sealed class Attributes
    {
        // Striking
        public int Boxing { get; set; } = 50;
        public int Kicks { get; set; } = 50;
        public int ClinchStriking { get; set; } = 50;
        public int Power { get; set; } = 50;
        public int Accuracy { get; set; } = 50;
        public int StrikeDefense { get; set; } = 50;

        // Grappling
        public int Takedowns { get; set; } = 50;
        public int TakedownDefense { get; set; } = 50;
        public int TopControl { get; set; } = 50;
        public int Submissions { get; set; } = 50;
        public int SubmissionDefense { get; set; } = 50;
        public int Scrambles { get; set; } = 50;

        // Physical
        public int Cardio { get; set; } = 50;
        public int Chin { get; set; } = 50;
        public int Recovery { get; set; } = 50;
        public int Strength { get; set; } = 50;
        public int Speed { get; set; } = 50;

        // Mental
        public int FightIQ { get; set; } = 50;
        public int Composure { get; set; } = 50;
        public int Aggression { get; set; } = 50;
        public int Heart { get; set; } = 50;

        public int StrikingOverall => (Boxing + Kicks + ClinchStriking + Power + Accuracy + StrikeDefense) / 6;
        public int GrapplingOverall => (Takedowns + TakedownDefense + TopControl + Submissions + SubmissionDefense + Scrambles) / 6;
        public int PhysicalOverall => (Cardio + Chin + Recovery + Strength + Speed) / 5;
        public int MentalOverall => (FightIQ + Composure + Aggression + Heart) / 4;
        public int Overall => (StrikingOverall * 3 + GrapplingOverall * 3 + PhysicalOverall * 2 + MentalOverall * 2) / 10;

        public static readonly AttrId[] All = (AttrId[])Enum.GetValues(typeof(AttrId));

        public static AttrGroup GroupOf(AttrId id) =>
            id <= AttrId.StrikeDefense ? AttrGroup.Striking
            : id <= AttrId.Scrambles ? AttrGroup.Grappling
            : id <= AttrId.Speed ? AttrGroup.Physical
            : AttrGroup.Mental;

        public int this[AttrId id]
        {
            get
            {
                switch (id)
                {
                    case AttrId.Boxing: return Boxing;
                    case AttrId.Kicks: return Kicks;
                    case AttrId.ClinchStriking: return ClinchStriking;
                    case AttrId.Power: return Power;
                    case AttrId.Accuracy: return Accuracy;
                    case AttrId.StrikeDefense: return StrikeDefense;
                    case AttrId.Takedowns: return Takedowns;
                    case AttrId.TakedownDefense: return TakedownDefense;
                    case AttrId.TopControl: return TopControl;
                    case AttrId.Submissions: return Submissions;
                    case AttrId.SubmissionDefense: return SubmissionDefense;
                    case AttrId.Scrambles: return Scrambles;
                    case AttrId.Cardio: return Cardio;
                    case AttrId.Chin: return Chin;
                    case AttrId.Recovery: return Recovery;
                    case AttrId.Strength: return Strength;
                    case AttrId.Speed: return Speed;
                    case AttrId.FightIQ: return FightIQ;
                    case AttrId.Composure: return Composure;
                    case AttrId.Aggression: return Aggression;
                    default: return Heart;
                }
            }
            set
            {
                int v = Math.Max(1, Math.Min(99, value));
                switch (id)
                {
                    case AttrId.Boxing: Boxing = v; break;
                    case AttrId.Kicks: Kicks = v; break;
                    case AttrId.ClinchStriking: ClinchStriking = v; break;
                    case AttrId.Power: Power = v; break;
                    case AttrId.Accuracy: Accuracy = v; break;
                    case AttrId.StrikeDefense: StrikeDefense = v; break;
                    case AttrId.Takedowns: Takedowns = v; break;
                    case AttrId.TakedownDefense: TakedownDefense = v; break;
                    case AttrId.TopControl: TopControl = v; break;
                    case AttrId.Submissions: Submissions = v; break;
                    case AttrId.SubmissionDefense: SubmissionDefense = v; break;
                    case AttrId.Scrambles: Scrambles = v; break;
                    case AttrId.Cardio: Cardio = v; break;
                    case AttrId.Chin: Chin = v; break;
                    case AttrId.Recovery: Recovery = v; break;
                    case AttrId.Strength: Strength = v; break;
                    case AttrId.Speed: Speed = v; break;
                    case AttrId.FightIQ: FightIQ = v; break;
                    case AttrId.Composure: Composure = v; break;
                    case AttrId.Aggression: Aggression = v; break;
                    default: Heart = v; break;
                }
            }
        }

        public Attributes Clone() => (Attributes)MemberwiseClone();

        /// <summary>Adds the same amount to every rating, clamped to 0..100. Handy for tests.</summary>
        public Attributes Shifted(int amount)
        {
            var a = Clone();
            foreach (var id in All) a[id] = a[id] + amount;
            return a;
        }
    }

    public sealed class Record
    {
        public int Wins { get; set; }
        public int Losses { get; set; }
        public int Draws { get; set; }
        public override string ToString() => Draws > 0 ? $"{Wins}-{Losses}-{Draws}" : $"{Wins}-{Losses}";
    }

    /// <summary>One line of a fighter's pro record.</summary>
    public sealed class ProFight
    {
        public int Week { get; set; }
        public string OpponentId { get; set; } = "";
        public string OpponentName { get; set; } = "";
        /// <summary>"W", "L" or "D".</summary>
        public string Result { get; set; } = "";
        public string Method { get; set; } = "";
        public int Round { get; set; }
        public string Event { get; set; } = "";
        public bool Title { get; set; }
        public bool Finish { get; set; }
        /// <summary>True if this fighter was the big underdog going in.</summary>
        public bool Upset { get; set; }
        /// <summary>True if they beat a top-5 ranked fighter from below.</summary>
        public bool Statement { get; set; }
        /// <summary>True if it headlined the card.</summary>
        public bool MainEvent { get; set; }
        /// <summary>The opponent's overall on the night, so a win over somebody counts for more than a win over nobody. 0 if unknown.</summary>
        public int OppOverall { get; set; }
    }

    public sealed class Fighter
    {
        public string Id { get; set; } = "";
        public string FirstName { get; set; } = "";
        public string LastName { get; set; } = "";
        public string Nickname { get; set; } = "";
        public string Hometown { get; set; } = "";
        public int Age { get; set; } = 25;
        public int HeightCm { get; set; } = 178;
        public int ReachCm { get; set; } = 180;
        public Stance Stance { get; set; } = Stance.Orthodox;
        public WeightClass WeightClass { get; set; } = WeightClass.Lightweight;
        /// <summary>Short style label for the tale of the tape, such as "Pressure boxer".</summary>
        public string Style { get; set; } = "";
        public Record Record { get; set; } = new Record();
        /// <summary>0 to 100. How much the public cares about this fighter.</summary>
        public int Hype { get; set; } = 30;
        public Attributes Attributes { get; set; } = new Attributes();

        // ---- Career and development. Hidden values are never shown to the player directly;
        // scouts estimate them (milestone 3).

        public string Country { get; set; } = "";
        public string RegionId { get; set; } = "";
        public Archetype Archetype { get; set; } = Archetype.AllRounder;
        public List<Trait> Traits { get; set; } = new List<Trait>();
        /// <summary>Hidden. The overall rating this fighter can reach at their peak.</summary>
        public int Potential { get; set; } = 50;
        /// <summary>Hidden. The most each rating can reach. Shaped by archetype and body.</summary>
        public Attributes Ceiling { get; set; } = new Attributes();
        /// <summary>Hidden. Age when the fighter is at their best.</summary>
        public int PeakAge { get; set; } = 29;
        /// <summary>Weeks until the next birthday.</summary>
        public int WeeksToBirthday { get; set; } = 26;
        /// <summary>Head damage absorbed over a career. Wears down the chin.</summary>
        public double CareerDamage { get; set; }
        /// <summary>Amateur record for prospects who are not pro yet.</summary>
        public Record AmateurRecord { get; set; } = new Record();

        // ---- Pro career

        /// <summary>Skill rating from results, used for rankings. Starts from ability, moves with wins and losses.</summary>
        public double Elo { get; set; } = 1500;
        /// <summary>Absolute game week of the last fight, or -1.</summary>
        public int LastFightWeek { get; set; } = -1;
        /// <summary>Can't fight before this week: medical suspension or injury.</summary>
        public int UnavailableUntilWeek { get; set; }
        public int TitleFights { get; set; }
        /// <summary>Every pro fight, oldest first.</summary>
        public List<ProFight> Fights { get; set; } = new List<ProFight>();
        /// <summary>Id of the promotion that developed this fighter from a youth camp, if any.</summary>
        public string HomegrownBy { get; set; } = "";
        /// <summary>Id of the coach they train with, or "".</summary>
        public string CoachId { get; set; } = "";
        /// <summary>Overall rating when they started with their current coach, to show what the coach has done.</summary>
        public int CoachStartOverall { get; set; } = -1;
        public int CoachStartWeek { get; set; } = -1;
        /// <summary>Serious injuries over a career. They add up.</summary>
        public int SeriousInjuries { get; set; }
        public bool Retired { get; set; }
        public int RetiredWeek { get; set; } = -1;
        /// <summary>Who they are outside the numbers: gym, walkout, mood, memories, career story.</summary>
        public Persona Persona { get; set; } = new Persona();

        public bool Has(Trait t) => Traits.Contains(t);

        public string FullName => $"{FirstName} {LastName}";
        public string DisplayName => string.IsNullOrEmpty(Nickname) ? FullName : $"{FirstName} \"{Nickname}\" {LastName}";
        public override string ToString() => FullName;
    }
}
