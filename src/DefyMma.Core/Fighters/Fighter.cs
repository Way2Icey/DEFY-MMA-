using System;

namespace DefyMma.Core.Fighters
{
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

        public Attributes Clone() => (Attributes)MemberwiseClone();

        /// <summary>Adds the same amount to every rating, clamped to 0..100. Handy for tests.</summary>
        public Attributes Shifted(int amount)
        {
            var a = Clone();
            foreach (var p in typeof(Attributes).GetProperties())
            {
                if (p.PropertyType == typeof(int) && p.CanWrite)
                    p.SetValue(a, Math.Max(0, Math.Min(100, (int)p.GetValue(a)! + amount)));
            }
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

        public string FullName => $"{FirstName} {LastName}";
        public string DisplayName => string.IsNullOrEmpty(Nickname) ? FullName : $"{FirstName} \"{Nickname}\" {LastName}";
        public override string ToString() => FullName;
    }
}
