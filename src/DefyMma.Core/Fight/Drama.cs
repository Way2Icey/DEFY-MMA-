using System;
using System.Collections.Generic;
using System.Linq;

namespace DefyMma.Core.Fight
{
    /// <summary>A moment worth replaying: a knockdown, a near finish, a big swing.</summary>
    public sealed class Highlight
    {
        public int Round { get; set; }
        public int SecondsLeft { get; set; }
        public string Clock => $"{SecondsLeft / 60}:{SecondsLeft % 60:00}";
        /// <summary>0 or 1 for whose moment it was, -1 for neither.</summary>
        public int Actor { get; set; } = -1;
        public string Text { get; set; } = "";
        /// <summary>"finish", "knockdown", "hurt", "submission", "swing", "takedown".</summary>
        public string Kind { get; set; } = "";
    }

    /// <summary>
    /// The drama layer of a fight, read from the engine's events after the fact: a momentum meter, the
    /// swings, a highlight reel and the crowd. It never touches the fight's random stream, so it can be
    /// changed freely without changing any result.
    /// </summary>
    public sealed class Drama
    {
        /// <summary>Momentum after each event of the log, -100 (all corner B) to +100 (all corner A).</summary>
        public List<int> Momentum { get; } = new List<int>();
        /// <summary>Momentum at the end of each round.</summary>
        public List<int> RoundMomentum { get; } = new List<int>();
        public List<Highlight> Highlights { get; } = new List<Highlight>();
        /// <summary>A crowd line for some events, by index into the log, or null.</summary>
        public List<string?> Crowd { get; } = new List<string?>();
        public int Swings { get; private set; }
        /// <summary>0 to 100: how wild it was. Knockdowns, near subs, swings and a close finish all count.</summary>
        public int Excitement { get; private set; }

        public static Drama Read(IReadOnlyList<FightEvent> log, string nameA, string nameB, bool crowdFavoriteA = false, bool crowdFavoriteB = false)
        {
            var d = new Drama();
            double m = 0;
            int lastSide = 0, lastRound = 1, lastRoundSeen = 1, lastSecs = FightEngine.RoundSeconds;
            int bigMoments = 0;
            string Name(int i) => i == 0 ? nameA : nameB;
            for (int k = 0; k < log.Count; k++)
            {
                var e = log[k];
                double sign = e.Actor == 0 ? 1 : e.Actor == 1 ? -1 : 0;
                // Momentum leaks away as time passes, and jumps on big moments.
                if (e.Round == lastRoundSeen && e.SecondsLeft < lastSecs && e.Kind != EventKind.RoundEnd && e.Kind != EventKind.CornerAdvice)
                    m *= Math.Pow(0.985, (lastSecs - e.SecondsLeft) / 5.0);
                if (e.Kind != EventKind.RoundEnd && e.Kind != EventKind.CornerAdvice) { lastRoundSeen = e.Round; lastSecs = e.SecondsLeft; }
                if (e.Kind == EventKind.RoundStart) lastSecs = FightEngine.RoundSeconds;
                switch (e.Kind)
                {
                    case EventKind.StrikeLanded: m += sign * (2 + e.Damage * 1.2); break;
                    case EventKind.Counter: m += e.Damage > 0 ? sign * (4 + e.Damage * 1.4) : 0; break;
                    case EventKind.Knockdown: m += sign * 45; break;
                    case EventKind.Hurt: m += sign * 25; break;
                    case EventKind.Recovered: m += sign * 8; break;
                    case EventKind.TakedownLanded: m += sign * (e.Detail == "slam" ? 18 : 10); break;
                    case EventKind.TakedownStuffed: m -= sign * 4; break;
                    case EventKind.PositionAdvanced: m += sign * 6; break;
                    case EventKind.Sweep: m += sign * 14; break;
                    case EventKind.SubmissionAttempt: m += sign * 8; break;
                    case EventKind.SubmissionLocked: m += sign * 30; break;
                    case EventKind.SubmissionEscaped: m += sign * (e.Importance >= 2 ? 30 : 10); break;
                    case EventKind.Wobbled: m += sign * 12; break;
                    case EventKind.Cut: m += sign * 8; break;
                    case EventKind.Comeback: m += sign * 15; break;
                    case EventKind.Scramble: m += e.Detail == "won" ? sign * 6 : 0; break;
                    case EventKind.RoundStart: m *= 0.5; break;
                }
                m = Math.Max(-100, Math.Min(100, m));
                int side = m >= 30 ? 1 : m <= -30 ? -1 : 0;
                if (side != 0 && lastSide != 0 && side != lastSide)
                {
                    d.Swings++;
                    int who = side > 0 ? 0 : 1;
                    d.Highlights.Add(new Highlight { Round = e.Round, SecondsLeft = e.SecondsLeft, Actor = who, Kind = "swing", Text = $"Momentum swing: {Name(who)} turns it around." });
                }
                if (side != 0) lastSide = side;
                if (e.Kind == EventKind.RoundEnd) { d.RoundMomentum.Add((int)Math.Round(m)); lastRound = e.Round; }
                d.Momentum.Add((int)Math.Round(m));

                string? kind = e.Kind switch
                {
                    EventKind.Knockdown => "knockdown",
                    EventKind.Hurt when e.Importance >= 2 => "hurt",
                    EventKind.SubmissionLocked => "submission",
                    EventKind.SubmissionEscaped when e.Importance >= 2 => "submission",
                    EventKind.TakedownLanded when e.Detail == "slam" => "takedown",
                    EventKind.SavedByBell => "bell",
                    EventKind.Comeback => "comeback",
                    EventKind.FightEnd => "finish",
                    _ => null,
                };
                bool decided = e.Kind == EventKind.FightEnd && (e.Detail.Contains("decision") || e.Detail.Contains("draw") || e.Detail.Contains("Draw"));
                if (kind != null && !decided)
                {
                    if (kind != "finish") bigMoments++;
                    if (!string.IsNullOrEmpty(e.Text)) d.Highlights.Add(new Highlight { Round = e.Round, SecondsLeft = e.SecondsLeft, Actor = e.Actor, Kind = kind, Text = e.Text });
                }
                d.Crowd.Add(CrowdLine(e, k, m, Name, crowdFavoriteA, crowdFavoriteB));
            }
            if (d.RoundMomentum.Count < lastRound) d.RoundMomentum.Add((int)Math.Round(m));
            d.Excitement = Math.Min(100, bigMoments * 12 + d.Swings * 15 + (log.Any(x => x.Kind == EventKind.FightEnd && !x.Detail.Contains("decision") && !x.Detail.Contains("raw")) ? 20 : 0)
                                         + log.Count(x => x.Kind == EventKind.StrikeLanded && x.Damage >= 7) * 2);
            return d;
        }

        private static string? CrowdLine(FightEvent e, int k, double m, Func<int, string> name, bool favA, bool favB)
        {
            int pick = (int)((uint)(k * 2654435761u) % 4);
            switch (e.Kind)
            {
                case EventKind.Knockdown:
                    return new[] { "The building erupts!", "Everyone is on their feet!", "The roof nearly comes off!", "A roar you can feel in your chest!" }[pick];
                case EventKind.Hurt when e.Importance >= 2:
                    return new[] { "The crowd senses it!", "A huge roar goes up!", "They're screaming for the finish!", "The noise is deafening!" }[pick];
                case EventKind.SubmissionLocked:
                    return new[] { "The crowd is on its feet, waiting for the tap!", "Gasps all around the cage!", "Nobody is sitting down now!", "A wall of noise!" }[pick];
                case EventKind.SubmissionEscaped when e.Importance >= 2:
                    return "An enormous cheer for the escape!";
                case EventKind.FightEnd:
                    return e.Detail.Contains("decision") || e.Detail.Contains("raw") ? "The crowd waits on the scorecards." : "Pandemonium in the arena!";
                case EventKind.RefereeStandUp:
                    return "The crowd boos the stalling. The referee stands them up.";
                case EventKind.Lull when pick == 0:
                    return "A few boos ring out. The crowd wants action.";
                case EventKind.RoundStart when e.Detail == "final":
                    return "The crowd is up for the final round!";
                case EventKind.RoundEnd when Math.Abs(m) < 15 && pick < 2:
                    return "Big applause for that round. Hard to score.";
                case EventKind.StrikeLanded when e.Damage >= 9 && (favA && e.Actor == 0 || favB && e.Actor == 1):
                    return $"The hometown crowd chants \"{name(e.Actor).ToUpperInvariant()}! {name(e.Actor).ToUpperInvariant()}!\"";
                default:
                    return null;
            }
        }

        /// <summary>A text momentum bar, A on the left: "ALVES [=====|---] SILVA".</summary>
        public static string Bar(int momentum, int width = 20)
        {
            int half = width / 2;
            int fill = (int)Math.Round(Math.Abs(momentum) / 100.0 * half);
            var left = momentum > 0 ? new string(' ', half - fill) + new string('█', fill) : new string(' ', half);
            var right = momentum < 0 ? new string('█', fill) + new string(' ', half - fill) : new string(' ', half);
            return $"[{left}|{right}]";
        }
    }
}
