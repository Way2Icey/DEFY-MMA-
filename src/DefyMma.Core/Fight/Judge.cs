using System;
using DefyMma.Core.Util;

namespace DefyMma.Core.Fight
{
    /// <summary>
    /// Scores rounds 10-9 from damage, volume and control. Each judge leans a little toward
    /// striking or grappling, which is where split decisions and robberies come from.
    /// </summary>
    public sealed class Judge
    {
        private static readonly string[] Names = { "M. Castellano", "T. Brooks", "R. Abara", "J. Lindqvist", "S. Moreau", "K. Tanaka" };

        public string Name { get; }
        public double StrikingWeight { get; }
        public double GrapplingWeight { get; }
        /// <summary>How much random disagreement this judge adds to close rounds.</summary>
        public double Noise { get; }

        public Judge(string name, double strikingWeight, double grapplingWeight, double noise)
        {
            Name = name; StrikingWeight = strikingWeight; GrapplingWeight = grapplingWeight; Noise = noise;
        }

        public static Judge[] Panel(Rng rng)
        {
            var start = rng.Range(0, Names.Length);
            var panel = new Judge[3];
            for (int i = 0; i < 3; i++)
                panel[i] = new Judge(Names[(start + i * 2) % Names.Length], rng.Range(0.75, 1.25), rng.Range(0.65, 1.35), rng.Range(0.7, 1.3));
            return panel;
        }

        internal const double Spread = 2.0, RelNoise = 0.3;

        public double Points(FightStats s) =>
            StrikingWeight * (s.DamageDealt + s.SigLanded * 0.35)
            + s.Knockdowns * 14
            + GrapplingWeight * (s.Takedowns * 3 + s.ControlSeconds * 0.05 + s.SubAttempts * 2.5 + s.Reversals * 2);

        /// <summary>Returns {scoreA, scoreB} for one round.</summary>
        public int[] ScoreRound(FightStats a, FightStats b, Rng rng)
        {
            // Judges see the round, not the stat sheet: a close round is a coin flip between them,
            // a one-sided round isn't. Their noise grows with how much happened.
            double pa = Points(a), pb = Points(b);
            double diff = pa - pb + rng.Gaussian() * Noise * (Spread + RelNoise * (pa + pb));
            if (Math.Abs(diff) < 0.4) return new[] { 10, 10 };
            var winner = diff > 0 ? a : b;
            var loser = diff > 0 ? b : a;
            double margin = Math.Abs(diff);
            double total = Points(a) + Points(b);
            bool dominant = (margin > 75 && margin > 0.8 * total) || (winner.Knockdowns >= 2 && loser.Knockdowns == 0) || (winner.Knockdowns >= 1 && margin > 0.65 * total && margin > 45);
            int low = dominant ? 8 : 9;
            return diff > 0 ? new[] { 10, low } : new[] { low, 10 };
        }
    }
}
