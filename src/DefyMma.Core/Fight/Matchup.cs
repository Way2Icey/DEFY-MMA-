using System;
using System.Collections.Generic;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Fight
{
    /// <summary>
    /// Who's favoured and why. Fitted to thousands of simulated fights, so the odds read the same things
    /// the fight engine rewards: overall ability most, then the striking exchange, the wrestling and ground
    /// game, power against chin, cardio, and track record.
    /// </summary>
    public static class Matchup
    {
        public sealed class Edge
        {
            public string Area { get; set; } = "";
            /// <summary>Positive favours the first fighter.</summary>
            public int Points { get; set; }
            public string Note { get; set; } = "";
        }

        private static double Offense(Attributes t) => (t.Boxing + t.Kicks + t.Accuracy + t.Power + t.Speed) / 5.0;

        public static double Striking(Fighter a, Fighter c) =>
            (Offense(a.Attributes) - c.Attributes.StrikeDefense) - (Offense(c.Attributes) - a.Attributes.StrikeDefense);
        public static double Wrestling(Fighter a, Fighter c) =>
            (a.Attributes.Takedowns - c.Attributes.TakedownDefense) - (c.Attributes.Takedowns - a.Attributes.TakedownDefense);
        public static double Ground(Fighter a, Fighter c) =>
            (a.Attributes.TopControl + a.Attributes.Scrambles - c.Attributes.TopControl - c.Attributes.Scrambles) / 2.0
            + ((a.Attributes.Submissions - c.Attributes.SubmissionDefense) - (c.Attributes.Submissions - a.Attributes.SubmissionDefense)) / 2.0;
        public static double PowerChin(Fighter a, Fighter c) =>
            (a.Attributes.Power - c.Attributes.Chin) - (c.Attributes.Power - a.Attributes.Chin);

        /// <summary>Chance the first fighter wins.</summary>
        public static double Chance(Fighter a, Fighter c)
        {
            double z = 0.066 * (a.Attributes.Overall - c.Attributes.Overall)
                     + 0.0167 * Striking(a, c)
                     + 0.0078 * Wrestling(a, c)
                     + 0.011 * Ground(a, c)
                     + 0.0026 * PowerChin(a, c)
                     + 0.0088 * (a.Attributes.Cardio - c.Attributes.Cardio)
                     + 0.0035 * (a.Elo - c.Elo) / 10.0;
            return Math.Max(0.03, Math.Min(0.97, 1 / (1 + Math.Exp(-z))));
        }

        /// <summary>The areas where one fighter has a real edge, biggest first. Points favour the first fighter.</summary>
        public static List<Edge> Edges(Fighter a, Fighter c)
        {
            var list = new List<Edge>();
            void Add(string area, double v, int min, string up, string down)
            {
                int p = (int)Math.Round(v);
                if (Math.Abs(p) >= min) list.Add(new Edge { Area = area, Points = p, Note = p > 0 ? up : down });
            }
            Add("Striking", Striking(a, c) / 2, 4, "sharper on the feet", "sharper on the feet");
            Add("Wrestling", Wrestling(a, c) / 2, 6, "can put it on the mat", "can put it on the mat");
            Add("Ground", Ground(a, c), 5, "better once it hits the mat", "better once it hits the mat");
            Add("Power", PowerChin(a, c) / 2, 6, "hits harder than the other can take", "hits harder than the other can take");
            Add("Cardio", a.Attributes.Cardio - c.Attributes.Cardio, 8, "the deeper gas tank", "the deeper gas tank");
            Add("Fight IQ", a.Attributes.FightIQ - c.Attributes.FightIQ, 10, "reads fights better", "reads fights better");
            list.Sort((x, y) => Math.Abs(y.Points).CompareTo(Math.Abs(x.Points)));
            return list;
        }
    }
}
