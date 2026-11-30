using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Core.Fight
{
    /// <summary>
    /// Turns fight events into play-by-play text. It has its own random stream, so rewording
    /// lines never changes how a fight plays out. Later these templates can move to JSON.
    /// </summary>
    internal sealed class Narrator
    {
        private readonly Rng _rng;

        public Narrator(Rng rng) { _rng = rng; }

        /// <summary>A few seconds of clock variety so events don't all land on 5-second marks.</summary>
        public int Jitter() => _rng.Range(0, FightEngine.SecondsPerTick);

        public string Describe(FightEvent e, Corner[] c, FightResult? result, int round, int rounds)
        {
            string A = e.Actor >= 0 ? c[e.Actor].Name : "";
            string D = e.Actor >= 0 ? c[1 - e.Actor].Name : "";

            switch (e.Kind)
            {
                case EventKind.FightStart:
                    return $"{c[0].Fighter.DisplayName} vs {c[1].Fighter.DisplayName}. {rounds} rounds. The referee brings them to the center... let's go!";
                case EventKind.RoundStart:
                    if (round == 1) return "Round 1. Touch of the gloves, and we are underway.";
                    return e.Detail == "final" ? $"FINAL ROUND! Round {round}, and everything is on the line." : $"Round {round} begins.";
                case EventKind.RoundEnd:
                    return $"There's the horn. End of round {round}.";

                case EventKind.StrikeLanded:
                    return Landed(A, D, e.Detail, e.Damage, c[e.Actor].Fighter);
                case EventKind.StrikeMissed:
                    return Pick(
                        $"{A} misses with the {e.Detail}.",
                        $"{D} slips the {e.Detail}.",
                        $"{A} throws the {e.Detail}, {D} rolls under it.",
                        $"{A} reaches with the {e.Detail}, short.",
                        $"{D} blocks the {e.Detail}.");
                case EventKind.Counter:
                    return e.Damage > 0
                        ? Pick($"{A} times the counter! {Cap(An(Hand(c[e.Actor].Fighter, e.Detail)))} lands flush!",
                               $"Beautiful counter from {A}! {D} walked right into that {Hand(c[e.Actor].Fighter, e.Detail)}.",
                               $"{D} misses and {A} makes them pay with {An(Hand(c[e.Actor].Fighter, e.Detail))}.",
                               $"{A} slips and fires back. The {Hand(c[e.Actor].Fighter, e.Detail)} lands.")
                        : $"{A} fires back with a counter {e.Detail}, just misses.";

                case EventKind.Hurt:
                    if (e.Detail == "body") return Pick($"{D} folds from the body shot! {D} is HURT!", $"That one went to the liver! {D} is in real trouble!");
                    if (e.Detail == "leg") return Pick($"{D}'s lead leg is compromised. Every kick is landing now.", $"{D} is limping. Those leg kicks are adding up.");
                    return Pick($"{D} is HURT! The legs are gone!", $"{D} is rocked! {A} smells blood!", $"{A} buzzes {D} with that {Hand(c[e.Actor].Fighter, e.Detail)}! {D} is wobbly!");
                case EventKind.Recovered:
                    return Pick($"{A} has cleared the cobwebs.", $"{A} seems to have recovered.", $"{A} survives the storm and finds their legs.");
                case EventKind.Knockdown:
                    return Pick($"DOWN GOES {D.ToUpper()}! {A} drops {D} with a {e.Detail}!",
                                $"{A} PUTS {D.ToUpper()} ON THE CANVAS! What {An(Hand(c[e.Actor].Fighter, e.Detail))}!");

                case EventKind.TakedownLanded:
                    if (e.Detail == "slam") return $"{A} lifts {D} and SLAMS them to the mat!";
                    if (e.Detail == "trip") return Pick($"{A} hits a slick trip from the clinch. {D} is down.", $"{A} drags {D} down off the fence.");
                    return Pick($"{A} changes levels and drives through the double leg. {D} is on their back.",
                                $"{A} shoots and finishes the single leg.",
                                $"Takedown, {A}! Right through the middle.");
                case EventKind.TakedownStuffed:
                    return e.Detail == "trip"
                        ? $"{A} looks for the trip, {D} keeps their balance."
                        : Pick($"{A} shoots, but {D} sprawls and stuffs it.", $"{D} stuffs the takedown attempt.", $"{A} changes levels, {D} reads it all the way.");
                case EventKind.ClinchEntered:
                    return Pick($"{A} closes the distance and ties up {D} against the fence.", $"{A} grabs the clinch.", $"They're tied up in the clinch, {A} with the underhooks.");
                case EventKind.ClinchBroken:
                    return Pick("They break apart, back to the center.", $"{A} shoves off and resets.", $"{A} creates space and circles out.");

                case EventKind.PositionAdvanced:
                    switch (e.Detail)
                    {
                        case "follow": return $"{A} jumps on {D}, looking to finish!";
                        case nameof(GroundPosition.HalfGuard): return $"{A} passes to half guard.";
                        case nameof(GroundPosition.SideControl): return $"{A} clears the legs and settles into side control.";
                        case nameof(GroundPosition.Mount): return $"{A} climbs to the MOUNT! {D} is in big trouble.";
                        default: return $"{A} takes the BACK! Hooks are in!";
                    }
                case EventKind.Sweep:
                    return Pick($"{A} hits a sweep and comes up on top!", $"What a reversal! {A} is on top now.");
                case EventKind.StoodUp:
                    return Pick($"{A} scrambles back to the feet.", $"{A} wall-walks up the cage and gets back up.", $"{A} explodes up and is standing again.");
                case EventKind.RefereeStandUp:
                    return "The referee has seen enough inactivity and stands them up.";

                case EventKind.SubmissionAttempt:
                    return Pick($"{A} goes for {An(e.Detail)}!", $"{A} is hunting {An(e.Detail)}!", $"{A} snatches at the {e.Detail}!");
                case EventKind.SubmissionLocked:
                    return Pick($"That {e.Detail} is DEEP! {D} is in serious trouble!", $"{A} has it locked in! Is {D} going to tap?");
                case EventKind.SubmissionEscaped:
                    return e.Detail == "deep"
                        ? Pick($"{A} somehow survives! Unbelievable heart!", $"{A} fights the hands and escapes! How did they get out of that?")
                        : Pick($"{A} defends and pops free.", $"{A} is too slippery, no danger.", $"{A} pulls out of the {e.Detail}.");

                case EventKind.Wobbled:
                    return Pick($"{D}'s knees dip for a second after that {Hand(c[e.Actor].Fighter, e.Detail)}!", $"{A} wobbles {D}! {D} shakes it off.", $"That {Hand(c[e.Actor].Fighter, e.Detail)} stiffened {D}'s legs for a moment.");
                case EventKind.Cut:
                    return Pick($"{D} is CUT! The {Hand(c[e.Actor].Fighter, e.Detail)} opened something up.", $"Blood! {A}'s {Hand(c[e.Actor].Fighter, e.Detail)} has split {D} open.", $"{D} is bleeding now, a cut over the eye.");
                case EventKind.DoctorCheck:
                    return Pick($"The doctor is in {A}'s corner taking a long look at that cut...", $"The cage-side doctor is called in to check {A}'s cut.");
                case EventKind.Scramble:
                    return e.Detail == "won"
                        ? Pick($"Wild scramble on the mat! {A} wins it.", $"They scramble for position and {A} comes out on top!")
                        : Pick($"{A} explodes into a scramble, but {D} rides it out and stays on top.", $"Frantic scramble! {D} keeps the position.", $"{A} nearly gets out, {D} holds on.");
                case EventKind.SavedByBell:
                    return e.Detail == "final"
                        ? $"{A} hangs on to the final horn! Survived!"
                        : Pick($"SAVED BY THE BELL! {A} was in deep trouble there.", $"The horn rescues {A}! That round couldn't end soon enough.");
                case EventKind.Comeback:
                    return Pick($"What a turnaround! {A} was in trouble and now {D} is the one in danger! The crowd is on its feet!", $"{A} storms back! This place is going crazy!", $"Momentum swing! {A} was hurt earlier and now has {D} rocked!");
                case EventKind.Gassed:
                    return Pick($"{A}'s hands are dropping. They're breathing hard.", $"{A} is fading. The pace has caught up with them.", $"{A} looks exhausted, mouth open, feet getting heavy.");
                case EventKind.Lull:
                    return Pick("Both fighters circling, feinting, looking for an opening.",
                                $"{A} stalks forward, {D} on the outside.",
                                $"A cagey stretch. {A} pumps the jab without committing.",
                                "Neither fighter wants to make the first mistake here.");
                case EventKind.CornerAdvice:
                    return $"[{A}'s corner: \"{e.Detail}\"]";

                case EventKind.FightEnd:
                    if (result == null) return "It's over.";
                    if (result.Winner < 0) return $"After {rounds} rounds, it goes to the judges... and it's a {result.MethodText.ToLower()}!";
                    string W = c[result.Winner].Name, L = c[1 - result.Winner].Name;
                    switch (result.Method)
                    {
                        case FinishMethod.KO: return $"IT'S ALL OVER! {W} knocks {L} out cold with {An(result.Detail)}!";
                        case FinishMethod.TKO: return result.Detail == "doctor stoppage" ? $"The doctor has seen enough! The cut ends it, {W} wins by TKO!" : $"The referee waves it off! {W} wins by TKO, {result.Detail}!";
                        case FinishMethod.Submission: return $"{L} TAPS! {W} wins by {result.Detail}!";
                        default: return $"After {rounds} rounds, it goes to the judges... {W} wins by {result.MethodText.ToLower()}!";
                    }
                case EventKind.Scorecards:
                    if (result == null) return "";
                    var lines = new System.Text.StringBuilder("Scorecards:");
                    foreach (var card in result.Scorecards) lines.Append($" {card[0]}-{card[1]},");
                    return lines.ToString().TrimEnd(',');
            }
            return "";
        }

        private string Landed(string A, string D, string strike, double dmg, Fighter attacker)
        {
            string s = Hand(attacker, strike);
            if (dmg >= 8)
                return Pick($"HUGE {s} from {A}! {D} felt that one!", $"{A} lands a crushing {s}!", $"BANG! {A} cracks {D} with the {s}!");
            switch (strike)
            {
                case "jab": return Pick($"{A} pops the jab.", $"{A} snaps {D}'s head back with a jab.", $"Double jab from {A}.");
                case "leg kick": return Pick($"{A} chops the lead leg.", $"Hard leg kick from {A}.", $"{A} slams a kick into {D}'s thigh.");
                case "body kick": return Pick($"{A} digs a kick into the ribs.", $"Thudding body kick from {A}.");
                case "head kick": return $"{A} lands a head kick! {D} partially blocked it.";
                case "body shot": return Pick($"{A} goes downstairs to the body.", $"{A} rips a shot to the body.");
                case "knee": case "knee to the body": return Pick($"{A} drives {An(strike)} in the clinch.", $"Knee from {A}!");
                case "elbow": return Pick($"{A} slices in an elbow.", $"Short elbow from {A}.");
                case "short punch": return Pick($"{A} works short punches on the inside.", $"Dirty boxing from {A}.");
                case "ground punch": return Pick($"{A} rains down punches.", $"{A} lands ground and pound.", $"{A} postures up and drops a punch.");
                case "ground elbow": return Pick($"{A} drops a sharp elbow from the top.", $"Nasty elbow on the ground from {A}.");
                default: return Pick($"{A} lands the {s}.", $"{A} connects with {An(s)}.", $"Clean {s} from {A}.");
            }
        }

        /// <summary>Names the hand for power punches: an orthodox fighter's straight is a right.</summary>
        internal static string Hand(Fighter f, string strike)
        {
            bool southpaw = f.Stance == Stance.Southpaw;
            switch (strike)
            {
                case "straight": return southpaw ? "straight left" : "straight right";
                case "hook": return southpaw ? "right hook" : "left hook";
                case "uppercut": return southpaw ? "left uppercut" : "right uppercut";
                default: return strike;
            }
        }

        private static string An(string noun) => ("aeiou".IndexOf(char.ToLower(noun[0])) >= 0 ? "an " : "a ") + noun;
        private static string Cap(string s) => char.ToUpper(s[0]) + s.Substring(1);

        private string Pick(params string[] options) => options[_rng.Range(0, options.Length)];
    }
}
