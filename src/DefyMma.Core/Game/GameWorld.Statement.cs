using System;
using System.Linq;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>
    /// Proving yourself. Beating a top-5 fighter is a statement that jumps hype (the rankings already
    /// climb on their own, since they weigh who you beat lately);
    /// feeding a good fighter mismatch after mismatch gets noticed, stalls the hype and wears on them.
    /// </summary>
    public sealed partial class GameWorld
    {
        /// <summary>Lopsided means the opponent was this many overall points worse or more.</summary>
        public const int MismatchGap = 10;
        /// <summary>Mismatches in a row before the press and the fighter start to notice.</summary>
        public const int DuckingStreak = 3;

        /// <summary>Wins in a row, most recent first, against clearly worse opposition.</summary>
        public static int MismatchStreak(Fighter f)
        {
            int n = 0;
            for (int i = f.Fights.Count - 1; i >= 0; i--)
            {
                var x = f.Fights[i];
                if (x.Result != "W" || x.OppOverall <= 0 || x.OppOverall > f.Attributes.Overall - MismatchGap) break;
                n++;
            }
            return n;
        }

        /// <summary>World rank from 1 (0 if outside the top 15) without filling the weekly cache, so asking mid-event changes nothing else.</summary>
        private int RankNow(Fighter f)
        {
            if (_worldRankWeek == Week && _worldRankCache.TryGetValue(f.WeightClass, out var hit)) { int j = hit.IndexOf(f); return j >= 0 && j < 15 ? j + 1 : 0; }
            double mine = RankScore(f);
            if (f.Record.Wins + f.Record.Losses + f.Record.Draws < 3) return 0;
            int above = Pros.Count(o => o != f && o.WeightClass == f.WeightClass && o.Record.Wins + o.Record.Losses + o.Record.Draws >= 3
                && (ContractOf(o.Id) != null || (o.LastFightWeek >= 0 && Week - o.LastFightWeek < 52)) && RankScore(o) > mine);
            return above < 15 ? above + 1 : 0;
        }

        /// <summary>Runs after the fight is written into both histories. Ranks are from before the fight.</summary>
        private void ProvingGround(Bout b, Fighter a, Fighter c, int rankA, int rankC)
        {
            var r = b.Result!;
            if (r.Winner < 0) return;
            var (w, l, rankW, rankL) = r.Winner == 0 ? (a, c, rankA, rankC) : (c, a, rankC, rankA);
            bool mine = EmployerOf(w)?.IsPlayer == true;

            // Statement win: a top-5 fighter beaten by someone ranked below them.
            if (rankL >= 1 && rankL <= 5 && (rankW == 0 || rankW > rankL))
            {
                w.Hype = Math.Min(100, w.Hype + 9 - (rankL - 1));
                ChangeMood(w, 5);
                if (w.Fights.Count > 0) w.Fights[^1].Statement = true;
                if (mine || EmployerOf(l)?.IsPlayer == true)
                    Say($"STATEMENT WIN: {w.FullName} beats the #{rankL} {b.WeightClass} in the world. {(rankW == 0 ? "From unranked to contender in one night." : $"Up from #{rankW}, and everyone is paying attention now.")}", true);
            }

            // Ducking: a good fighter fed mismatch after mismatch.
            if (w.Attributes.Overall < 65) return;
            int n = MismatchStreak(w);
            if (n < DuckingStreak) return;
            int over = n - DuckingStreak + 1;
            w.Hype = Math.Max(0, w.Hype - Math.Min(8, 3 * over)); // the win barely registers any more
            ChangeMood(w, -2 * over);
            if (!mine) return;
            if (n == DuckingStreak)
                Say($"The press is asking when {w.FullName} will face real competition. That's {n} mismatches in a row, and the hype has stopped growing.", true);
            else
                Say($"{w.FullName} wants a ranked opponent next. {n} straight mismatches and they're getting restless, and the fans have stopped caring.", true);
        }
    }
}
