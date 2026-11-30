using System;
using System.Linq;
using System.Collections.Generic;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Core.Fight
{
    /// <summary>
    /// Simulates one fight in 5-second ticks (60 per 5-minute round).
    ///
    /// Call <see cref="Step"/> to advance one tick and get the new events (for a live feed),
    /// or <see cref="RunToEnd"/> to simulate instantly. The same fighters, plans and seed always
    /// produce the same fight.
    /// </summary>
    public sealed class FightEngine
    {
        public const int SecondsPerTick = 5;
        public const int TicksPerRound = 60;
        public const int RoundSeconds = SecondsPerTick * TicksPerRound;

        private readonly Corner[] _c;
        private readonly FightOptions _opt;
        private readonly Rng _rng;          // drives outcomes
        private readonly Narrator _narrator; // has its own stream, so wording changes never change results
        private readonly Judge[] _judges;
        private readonly List<FightEvent> _log = new List<FightEvent>();
        private readonly List<FightEvent> _new = new List<FightEvent>();
        private readonly List<int[]> _roundScores = new List<int[]>(); // per round: judge0 a,b, judge1 a,b, judge2 a,b

        private int _tick;
        private int _idleTicks;
        private int _groundStall;
        private int _clock; // seconds left shown on the next event this tick
        private readonly double _wcPower, _wcPace;

        public FightEngine(Fighter a, Fighter b, FightOptions? options = null)
        {
            _opt = options ?? new FightOptions();
            _rng = new Rng(_opt.Seed);
            _narrator = new Narrator(new Rng(_opt.Seed ^ 0x5EED_CAFEUL));
            // Nobody fights exactly to their ratings. Some nights everything lands, some nights nothing
            // does, and that's where upsets come from. Composed fighters swing less.
            // A clear mismatch swings less than a coin-flip fight, and a real elite fighter's bad nights are milder:
            // a phenom fed the right opponents can stay unbeaten for a long time.
            int gap = Math.Abs(a.Attributes.Overall - b.Attributes.Overall);
            double mismatch = Math.Max(0.55, 1 - Math.Max(0, gap - 6) / 22.0);
            int Form(Fighter f)
            {
                double x = _rng.Gaussian() * FormSpread * (1.2 - f.Attributes.Composure / 250.0) * mismatch;
                if (x < 0) x *= 1 - Math.Max(0, Math.Min(0.5, (f.Attributes.Overall - 78) / 20.0));
                return (int)Math.Round(Math.Max(-FormCap, Math.Min(FormCap, x)));
            }
            _c = new[]
            {
                new Corner(a, (_opt.PlanA ?? GamePlan.For(a)).Clone().Read(a, b), _opt.MindA, Form(a)),
                new Corner(b, (_opt.PlanB ?? GamePlan.For(b)).Clone().Read(b, a), _opt.MindB, Form(b)),
            };
            _judges = Judge.Panel(_rng);
            _wcPower = WeightPower(a.WeightClass);
            _wcPace = WeightPace(a.WeightClass);
        }

        public Fighter FighterA => _c[0].Fighter;
        public Fighter FighterB => _c[1].Fighter;
        public int Rounds => _opt.Rounds;
        public int Round { get; private set; }
        public int SecondsLeft => RoundSeconds - _tick * SecondsPerTick;
        public Position Position { get; private set; } = Position.Distance;
        public GroundPosition GroundPosition { get; private set; }
        /// <summary>Corner on top when the fight is on the ground, otherwise -1.</summary>
        public int TopIndex { get; private set; } = -1;
        public bool IsOver { get; private set; }
        public FightResult? Result { get; private set; }
        public IReadOnlyList<FightEvent> Log => _log;
        public IReadOnlyList<Judge> Judges => _judges;

        internal const double FormSpread = 9, FormCap = 20;
        /// <summary>Fight-night form in rating points: + sharp, - flat.</summary>
        public int Form(int corner) => _c[corner].Form;
        public double Stamina(int corner) => _c[corner].Stamina;
        public double HeadDamage(int corner) => _c[corner].HeadDamage;
        public double BodyDamage(int corner) => _c[corner].BodyDamage;
        public double LegDamage(int corner) => _c[corner].LegDamage;
        public bool IsHurt(int corner) => _c[corner].IsHurt;
        public GamePlan Plan(int corner) => _c[corner].Plan;
        public IReadOnlyList<FightStats> RoundStats(int corner) => _c[corner].Rounds;

        /// <summary>Everything a corner has done so far, the current round included.</summary>
        public FightStats Totals(int corner)
        {
            var c = _c[corner];
            var t = new FightStats();
            foreach (var r in c.Rounds) t.Add(r);
            if (!c.Rounds.Contains(c.Round)) t.Add(c.Round);
            return t;
        }

        /// <summary>Live fight stats for both corners: sig landed, sig thrown, total landed, total thrown, takedowns, takedown tries, knockdowns, sub attempts, control seconds, damage dealt (10 per corner).</summary>
        public int[] LiveStats()
        {
            var o = new int[20];
            for (int i = 0; i < 2; i++)
            {
                var t = Totals(i);
                var v = new[] { t.SigLanded, t.SigAttempted, t.TotalLanded, t.TotalAttempted, t.Takedowns, t.TakedownAttempts, t.Knockdowns, t.SubAttempts, t.ControlSeconds, (int)Math.Round(t.DamageDealt) };
                Array.Copy(v, 0, o, i * 10, 10);
            }
            return o;
        }

        /// <summary>Writes the current gas, damage and position onto an event.</summary>
        public void Stamp(FightEvent x)
        {
            x.Stats = LiveStats();
            x.State = new[] { (int)Math.Round(Stamina(0)), (int)Math.Round(Stamina(1)), (int)Math.Round(HeadDamage(0) + BodyDamage(0) * 0.5), (int)Math.Round(HeadDamage(1) + BodyDamage(1) * 0.5) };
            x.Pos = Position == Position.Distance ? "D" : Position == Position.Clinch ? "C" : $"G{TopIndex}{GroundPosition}";
        }

        /// <summary>Runs the whole fight and returns the result.</summary>
        public FightResult RunToEnd()
        {
            while (!IsOver) Step();
            return Result!;
        }

        /// <summary>Advances one tick, or one round transition, and returns the events it produced.</summary>
        public IReadOnlyList<FightEvent> Step()
        {
            _new.Clear();
            if (IsOver) return _new;

            if (Round == 0)
            {
                Emit(EventKind.FightStart, -1, 2);
                StartRound();
            }
            else if (_tick >= TicksPerRound)
            {
                EndRound();
                if (!IsOver) StartRound();
            }
            else
            {
                SimulateTick();
                _tick++;
            }
            return _new.ToArray();
        }

        // ------------------------------------------------------------------ rounds

        private void StartRound()
        {
            Round++;
            _tick = 0;
            _idleTicks = 0;
            _groundStall = 0;
            SetDistance();
            foreach (var c in _c) c.Round = new FightStats();
            Emit(EventKind.RoundStart, -1, 1, Round == _opt.Rounds ? "final" : "");
        }

        private void EndRound()
        {
            for (int k = 0; k < 2; k++)
            {
                var c = _c[k];
                if ((c.IsHurt && !c.Wobble) || c.LockedTick >= TicksPerRound - 3)
                {
                    _clock = 0;
                    Emit(EventKind.SavedByBell, k, 2, Round >= _opt.Rounds ? "final" : "");
                    break;
                }
            }
            Emit(EventKind.RoundEnd, -1, 1);
            if (Round < _opt.Rounds)
                for (int k = 0; k < 2; k++)
                {
                    var c = _c[k];
                    if (c.Cut < 45) continue;
                    Emit(EventKind.DoctorCheck, k, 2);
                    if (_rng.Chance(Math.Min(0.55, (c.Cut - 45) / 70.0)))
                    {
                        _clock = 0;
                        Stop(1 - k, FinishMethod.TKO, "doctor stoppage");
                        return;
                    }
                }
            foreach (var c in _c)
            {
                c.Rounds.Add(c.Round);
                c.Total.Add(c.Round);
            }

            var scores = new int[_judges.Length * 2];
            for (int j = 0; j < _judges.Length; j++)
            {
                var s = _judges[j].ScoreRound(_c[0].Round, _c[1].Round, _rng);
                scores[j * 2] = s[0];
                scores[j * 2 + 1] = s[1];
            }
            _roundScores.Add(scores);

            if (Round >= _opt.Rounds)
            {
                Decide();
                return;
            }

            // One minute in the corner.
            foreach (var c in _c)
            {
                c.MaxStamina = Math.Max(40, 100 - c.BodyDamage * 0.25);
                c.Stamina = Math.Min(c.MaxStamina, c.Stamina + 12 + c.A.Recovery * 0.18);
                c.HeadDamage *= 0.85 - c.A.Recovery / 800.0;
                c.LegDamage *= 0.95;
                c.HurtTicks = 0;
                c.Wobble = false;
                c.LockedTick = -99;
                c.Cut *= 0.8; // the cutman goes to work
            }
            for (int i = 0; i < 2; i++) GiveCornerAdvice(i, scores);
        }

        private void GiveCornerAdvice(int i, int[] scores)
        {
            var me = _c[i];
            var opp = _c[1 - i];
            int mine = 0, theirs = 0;
            for (int j = 0; j < _judges.Length; j++) { mine += scores[j * 2 + i]; theirs += scores[j * 2 + 1 - i]; }
            bool lostRound = mine < theirs;
            string advice;

            // Totals across the rounds so far: are we ahead or behind on the cards?
            int up = 0;
            foreach (var sc in _roundScores) for (int j = 0; j < _judges.Length; j++) up += sc[j * 2 + i] - sc[j * 2 + 1 - i];
            var strategy = i == 0 ? _opt.CornerA : _opt.CornerB;
            double skill = i == 0 ? _opt.CornerSkillA : _opt.CornerSkillB;

            if (strategy == CornerStrategy.StayTheCourse)
            {
                Emit(EventKind.CornerAdvice, i, 1, "Same plan. Trust it. Keep doing the work.");
                return;
            }
            if (strategy == CornerStrategy.ProtectTheLead && up > 0)
            {
                me.Plan.Pace = Math.Max(0.6, me.Plan.Pace - 0.15);
                me.Plan.Grappling += opp.A.StrikingOverall > me.A.StrikingOverall ? 0.2 : 0;
                Emit(EventKind.CornerAdvice, i, 1, "You're up on the cards. Stay safe, stay smart, don't give them anything.");
                return;
            }
            if (strategy == CornerStrategy.ChaseTheFinish && up < 0)
            {
                me.Plan.Pace = Math.Min(1.5, me.Plan.Pace + 0.25);
                me.Plan.Striking += 0.1;
                Emit(EventKind.CornerAdvice, i, 1, "You're down on the cards. You need a finish. Go get it, now!");
                return;
            }
            // A weak corner doesn't always see what's happening.
            if (_rng.Chance((1 - skill) * 0.5))
            {
                Emit(EventKind.CornerAdvice, i, 1, "Hands up, keep moving, you got this!");
                return;
            }

            if (me.Stamina < 45)
            {
                me.Plan.Pace = Math.Max(0.6, me.Plan.Pace - 0.15);
                advice = "Breathe. Pick your shots, don't chase.";
            }
            else if (lostRound && opp.Round.Takedowns >= 2)
            {
                me.Plan.Grappling = Math.Max(0.05, me.Plan.Grappling - 0.2);
                me.Plan.Striking += 0.1;
                advice = "Stay off the fence! Keep it standing and make them pay for shooting.";
            }
            else if (lostRound && opp.A.StrikingOverall > me.A.StrikingOverall + 4 && me.A.Takedowns > opp.A.TakedownDefense - 10)
            {
                me.Plan.Grappling += 0.4;
                me.Plan.Striking = Math.Max(0.3, me.Plan.Striking - 0.15);
                advice = "Stop standing with them. Shoot the takedown!";
            }
            else if (lostRound)
            {
                me.Plan.Pace = Math.Min(1.5, me.Plan.Pace + 0.15);
                advice = "You're losing this fight. You need to go get it!";
            }
            else if (opp.IsHurt || opp.HeadDamage > 35)
            {
                me.Plan.Pace = Math.Min(1.5, me.Plan.Pace + 0.1);
                advice = "They're fading. Push the pace and finish this!";
            }
            else
            {
                advice = "Good round. Keep doing exactly what you're doing.";
            }
            Emit(EventKind.CornerAdvice, i, 1, advice);
        }

        private void Decide()
        {
            int n = _judges.Length;
            var cards = new int[n][];
            for (int j = 0; j < n; j++) cards[j] = new int[2];
            foreach (var r in _roundScores)
                for (int j = 0; j < n; j++) { cards[j][0] += r[j * 2]; cards[j][1] += r[j * 2 + 1]; }

            int forA = 0, forB = 0, even = 0;
            foreach (var card in cards)
            {
                if (card[0] > card[1]) forA++;
                else if (card[1] > card[0]) forB++;
                else even++;
            }

            var result = NewResult();
            result.Scorecards = cards;
            result.Round = Round;
            result.TimeInRound = RoundSeconds;

            int winner = forA > forB ? 0 : forB > forA ? 1 : -1;
            int winnerCards = Math.Max(forA, forB);
            if (winner >= 0 && winnerCards >= 2)
            {
                result.Winner = winner;
                result.Method = FinishMethod.Decision;
                result.Decision = winnerCards == n ? DecisionType.Unanimous : (even > 0 ? DecisionType.Majority : DecisionType.Split);
            }
            else
            {
                result.Winner = -1;
                result.Method = FinishMethod.Draw;
                result.Decision = even == n ? DecisionType.Unanimous : (even >= 2 ? DecisionType.Majority : DecisionType.Split);
            }
            Finish(result);
        }

        private FightResult NewResult()
        {
            var r = new FightResult();
            r.Totals = new[] { _c[0].Total, _c[1].Total };
            r.Form = new[] { _c[0].Form, _c[1].Form };
            return r;
        }

        private void Stop(int winner, FinishMethod method, string detail)
        {
            foreach (var c in _c)
            {
                c.Rounds.Add(c.Round);
                c.Total.Add(c.Round);
            }
            var result = NewResult();
            result.Winner = winner;
            result.Method = method;
            result.Detail = detail;
            result.Round = Round;
            result.TimeInRound = Math.Max(1, RoundSeconds - _clock);
            Finish(result);
        }

        private void Finish(FightResult result)
        {
            result.RoundScores = _roundScores.Select(x => (int[])x.Clone()).ToList();
            Result = result;
            IsOver = true;
            Emit(EventKind.FightEnd, result.Winner, 2, result.MethodText);
            if (result.Method == FinishMethod.Decision || result.Method == FinishMethod.Draw)
                Emit(EventKind.Scorecards, result.Winner, 2);
        }

        // ------------------------------------------------------------------ the tick

        private void SimulateTick()
        {
            _clock = SecondsLeft - 1 - _narrator.Jitter() / 2;
            foreach (var c in _c)
            {
                double drain = 0.2 * c.Plan.Pace * (1.6 - c.A.Cardio / 100.0) + c.BodyDamage * 0.004;
                if (Position == Position.Ground && TopIndex >= 0 && c != _c[TopIndex]) drain += 0.1;
                Drain(c, drain);
                if (c.HurtTicks > 0)
                {
                    c.HurtTicks--;
                    if (c.HurtTicks == 0 && !c.Wobble)
                    {
                        Emit(EventKind.Recovered, Array.IndexOf(_c, c), 1);
                        // Surviving the storm: a fighter with heart gets a second wind and clears some of the fog.
                        if (_rng.Chance(c.A.Heart / 130.0)) { c.Stamina = Math.Min(c.MaxStamina, c.Stamina + 12); c.HeadDamage *= SecondWind; }
                    }
                    if (c.HurtTicks == 0) c.Wobble = false;
                }
                if (!c.GassedCalled && c.Stamina < 18)
                {
                    c.GassedCalled = true;
                    Emit(EventKind.Gassed, Array.IndexOf(_c, c), 1);
                }
            }
            if (Position == Position.Ground && TopIndex >= 0) _c[TopIndex].Round.ControlSeconds += SecondsPerTick;

            double pace = (_c[0].Plan.Pace * _c[0].Gas + _c[1].Plan.Pace * _c[1].Gas) / 2.0 * _wcPace;
            double pActive = Position == Position.Ground ? 0.75 : Math.Min(0.95, DistanceActivity * pace);
            if (Round == 1 && _tick < 8) pActive *= 0.7; // the feeling-out minute
            if (_c[0].IsHurt || _c[1].IsHurt) pActive = 0.9;

            if (!_rng.Chance(pActive))
            {
                _idleTicks++;
                if (Position == Position.Ground && ++_groundStall >= 5)
                {
                    Emit(EventKind.RefereeStandUp, -1, 1);
                    SetDistance();
                }
                else if (Position == Position.Distance && _idleTicks >= 4)
                {
                    _idleTicks = 0;
                    Emit(EventKind.Lull, PickActor(), 0);
                }
                return;
            }
            _idleTicks = 0;

            int actor = PickActor();
            switch (Position)
            {
                case Position.Distance: DistanceAction(actor); break;
                case Position.Clinch: ClinchAction(actor); break;
                case Position.Ground:
                    if (actor == TopIndex) TopAction(actor); else BottomAction(actor);
                    break;
            }
        }

        private int PickActor()
        {
            if (Position == Position.Ground && TopIndex >= 0)
            {
                var top = _c[TopIndex];
                var bottom = _c[1 - TopIndex];
                double pTop = 0.62 + (top.A.TopControl - bottom.A.Scrambles) / 300.0 + (bottom.IsHurt ? 0.2 : 0);
                return _rng.Chance(pTop) ? TopIndex : 1 - TopIndex;
            }
            var w = new double[2];
            for (int i = 0; i < 2; i++)
            {
                var c = _c[i];
                w[i] = (0.4 + c.A.Aggression / 160.0) * c.Plan.Pace * c.Gas;
                if (_c[1 - i].IsHurt) w[i] *= 2.5;
                if (c.IsHurt) w[i] *= 0.3 + c.A.Heart / 250.0;
            }
            return _rng.Weighted(w);
        }

        // ------------------------------------------------------------------ standing

        private void DistanceAction(int i)
        {
            var me = _c[i];
            var opp = _c[1 - i];
            double strike = me.Plan.Striking * (opp.IsHurt ? 1.6 : 1.0);
            double takedown = me.Plan.Grappling * (0.3 + me.A.Takedowns / 100.0) * 0.55;
            double clinch = me.Plan.Grappling * 0.2 + me.A.ClinchStriking / 500.0 + Math.Max(0, me.A.ClinchStriking - 60) / 120.0;

            switch (_rng.Weighted(new[] { strike, takedown, clinch }))
            {
                case 0:
                    ThrowCombination(i);
                    // The other fighter often fires back in the same exchange, and a hurt fighter swings back in desperation.
                    if (!IsOver && Position == Position.Distance && _rng.Chance(ReturnFire + opp.A.Aggression / 250.0 + (opp.IsHurt ? opp.A.Heart / 250.0 - 0.1 : 0)))
                        ThrowCombination(1 - i);
                    // Busy exchanges: a second burst in the same five seconds.
                    if (!IsOver && Position == Position.Distance && _rng.Chance(SecondBurst * _wcPace * me.Gas))
                        ThrowCombination(_rng.Chance(0.6) ? i : 1 - i);
                    break;
                case 1: ResolveTakedown(i, false); break;
                default:
                    double p = 0.55 + (me.A.Strength + me.A.ClinchStriking - opp.A.Speed - opp.A.Strength) / 300.0;
                    if (_rng.Chance(p))
                    {
                        Position = Position.Clinch;
                        Emit(EventKind.ClinchEntered, i, 0);
                    }
                    break;
            }
        }

        /// <summary>One to four strikes in a row. Better boxers string more together.</summary>
        private void ThrowCombination(int i)
        {
            var me = _c[i];
            int max = 2 + (int)(me.A.Boxing / 30.0);
            for (int n = 0; n < max && !IsOver && Position == Position.Distance; n++)
            {
                ResolveStrike(i, PickDistanceStrike(me), false);
                if (!_rng.Chance((ComboChain + me.A.Boxing / 250.0 + (_c[1 - i].IsHurt ? 0.25 : 0)) * (0.4 + 0.6 * me.Gas))) break;
            }
        }

        private Strike PickDistanceStrike(Corner me)
        {
            var a = me.A;
            double box = a.Boxing / 100.0, kick = a.Kicks / 100.0;
            var w = new[]
            {
                1.3 * box,                                // jab
                0.9 * box,                                // straight
                0.7 * box * (0.6 + a.Power / 125.0),      // hook
                0.25 * box,                               // uppercut
                0.25 * box,                               // body shot
                0.8 * kick * me.Plan.LegKickFocus * 2,    // leg kick
                0.3 * kick,                               // body kick
                0.12 * kick,                              // head kick
            };
            return Strike.Distance[_rng.Weighted(w)];
        }

        private void ClinchAction(int i)
        {
            var me = _c[i];
            double strikes = 0.2 + me.A.ClinchStriking / 100.0 * me.Plan.Striking;
            double takedown = me.Plan.Grappling * me.A.Takedowns / 100.0 * 0.9;
            double separate = 0.3 * (me.Plan.Striking > me.Plan.Grappling ? 1.3 : 0.5) * (me.A.ClinchStriking >= 70 ? 0.5 : 1.0);

            switch (_rng.Weighted(new[] { strikes, takedown, separate }))
            {
                case 0:
                    double cs = me.A.ClinchStriking / 60.0;
                    var w = new[] { 1.0, 0.5 * cs, 0.6 * cs, 1.0 / cs };
                    ResolveStrike(i, Strike.InClinch[_rng.Weighted(w)], false);
                    if (!IsOver && Position == Position.Clinch && _rng.Chance(0.3 + me.A.ClinchStriking / 300.0))
                        ResolveStrike(i, Strike.InClinch[_rng.Weighted(w)], false);
                    break;
                case 1: ResolveTakedown(i, true); break;
                default:
                    SetDistance();
                    Emit(EventKind.ClinchBroken, i, 0);
                    break;
            }
        }

        // ------------------------------------------------------------------ strikes

        private void ResolveStrike(int i, Strike s, bool counter)
        {
            var me = _c[i];
            var opp = _c[1 - i];
            var a = me.A;
            var d = opp.A;

            double skill;
            switch (s.Skill)
            {
                case StrikeSkill.Boxing: skill = a.Boxing; break;
                case StrikeSkill.Kicks: skill = a.Kicks; break;
                case StrikeSkill.Clinch: skill = a.ClinchStriking; break;
                default: skill = a.TopControl * 0.5 + a.Boxing * 0.2 + a.Power * 0.3; break;
            }
            double offense = skill * 0.6 + a.Accuracy * 0.4;
            double defense = s.Skill == StrikeSkill.Ground
                ? d.StrikeDefense * 0.4 + d.Scrambles * 0.3 + d.FightIQ * 0.3
                : d.StrikeDefense * 0.7 + d.Speed * 0.3 - opp.LegDamage * 0.15;

            double p = StrikeAccuracy + (offense - defense) / 160.0 + s.AccuracyMod + (me.Gas - opp.Gas) * 0.15;
            if (Position == Position.Distance) p += (me.Fighter.ReachCm - opp.Fighter.ReachCm) / 200.0;
            if (s.Skill == StrikeSkill.Ground) p += GroundStrikeBonus();
            if (opp.IsHurt) p += 0.18;
            if (counter) p += 0.08;
            p = Math.Max(0.06, Math.Min(0.88, p));

            me.Round.TotalAttempted++;
            if (s != Strike.Jab || a.Boxing > 40) me.Round.SigAttempted++;
            Drain(me, s.StaminaCost * (1.3 - a.Cardio / 200.0));

            if (!_rng.Chance(p))
            {
                Emit(counter ? EventKind.Counter : EventKind.StrikeMissed, i, 0, s.Name, 0, landed: false);
                if (!counter && Position == Position.Distance &&
                    _rng.Chance(0.1 + (d.FightIQ + d.Boxing - 100) / 400.0 + (opp.IsHurt && !opp.Wobble ? HunterCaught * d.Heart / 100.0 : 0)))
                {
                    var c = _rng.Chance(0.5) ? Strike.Cross : Strike.Hook;
                    ResolveStrike(1 - i, c, true);
                }
                return;
            }

            // The shot itself decides knockdowns and hurts; only part of it piles up as damage, because
            // real fights carry many more strikes than the old engine threw.
            double dmg = s.BaseDamage * (0.55 + a.Power / 100.0 * 0.9) * _rng.Range(0.6, 1.45) * me.Gas;
            if (s.Skill == StrikeSkill.Ground) dmg *= GroundDamageMultiplier();
            if (counter) dmg *= 1.25;
            double wear = dmg * DamageScale;

            me.Round.TotalLanded++;
            me.Round.SigLanded++;
            me.Round.DamageDealt += wear;
            switch (s.Target)
            {
                case Target.Head: opp.HeadDamage += wear; me.Round.HeadLanded++; break;
                case Target.Body: opp.BodyDamage += wear; Drain(opp, wear * 0.6); me.Round.BodyLanded++; break;
                case Target.Legs: opp.LegDamage += wear; Drain(opp, wear * 0.2); me.Round.LegsLanded++; break;
            }

            Emit(counter ? EventKind.Counter : EventKind.StrikeLanded, i, dmg >= 7 || counter ? 1 : 0, s.Name, dmg);

            switch (s.Target)
            {
                case Target.Head: HeadTrauma(i, s, dmg); break;
                case Target.Body: BodyTrauma(i, s, dmg); break;
                case Target.Legs: LegTrauma(i, wear); break;
            }
        }

        /// <summary>How much more (or less) a fighter's shots hurt than an average puncher's. Heavy hands scale fast.</summary>
        internal static double PunchFactor(int power) => Math.Max(0.3, Math.Min(2.4, Math.Pow(power / 68.0, 2.2)));

        /// <summary>How easily a fighter goes out: chin, damage taken tonight, and how tired they are.</summary>
        private double Vulnerability(Corner c) =>
            Math.Max(0.4, 1.55 - c.A.Chin / 90.0) * (1 + c.HeadDamage / CarryOver) * (1 + (1 - c.Gas) * 1.1) * (c.IsHurt && !c.Wobble ? 1.8 : c.IsHurt ? 1.3 : 1.0);

        private void HeadTrauma(int i, Strike s, double dmg)
        {
            if (IsOver) return;
            var me = _c[i];
            var opp = _c[1 - i];
            var d = opp.A;
            double pf = PunchFactor(me.A.Power) * _wcPower;
            double vulnerability = Vulnerability(opp);
            bool onGround = Position == Position.Ground;

            // Cuts: elbows and heavy shots open them, more shots make them worse.
            if (opp.Cut > 0) opp.Cut += dmg * DamageScale * 0.5;
            else if (dmg >= 5 && _rng.Chance(0.007 * (dmg - 4) * (s.Name.Contains("elbow") ? 4 : 1)))
            {
                opp.Cut = _rng.Range(12.0, 24.0);
                Emit(EventKind.Cut, i, 1, s.Name);
            }

            // Already hurt and taking more: the referee may step in.
            if (opp.IsHurt && !opp.Wobble)
            {
                double tko = (TkoBase + dmg * TkoPerDamage + opp.HeadDamage / 700.0 - d.Heart / 1500.0) * (onGround ? 1.5 : 1.0) * (0.6 + 0.4 * pf);
                if (_rng.Chance(tko))
                {
                    Stop(i, FinishMethod.TKO, onGround ? "ground and pound" : "punches");
                    return;
                }
            }

            if (!onGround && _rng.Chance(Math.Max(0, dmg - 4.5) * KnockdownRate * vulnerability * pf))
            {
                me.Round.Knockdowns++;
                Emit(EventKind.Knockdown, i, 2, s.Name, dmg);
                Trouble(i);
                double ko = 0.18 + (dmg - 6) * 0.04 + opp.HeadDamage / 250.0 - d.Chin / 400.0 + (pf - 1) * 0.15;
                if (_rng.Chance(ko))
                {
                    Stop(i, FinishMethod.KO, Narrator.Hand(me.Fighter, s.Name));
                    return;
                }
                opp.HurtTicks = 3 + _rng.Range(0, 3);
                opp.Wobble = false;
                if (_rng.Chance(0.45 + me.Plan.Grappling * 0.3))
                {
                    Position = Position.Ground;
                    TopIndex = i;
                    GroundPosition = GroundPosition.HalfGuard;
                    _groundStall = 0;
                    Emit(EventKind.PositionAdvanced, i, 2, "follow");
                }
                return;
            }

            if ((!opp.IsHurt || opp.Wobble) && _rng.Chance(Math.Max(0, dmg - 3.5) * HurtRate * vulnerability * pf))
            {
                opp.HurtTicks = 2 + _rng.Range(0, 3) + (d.Recovery < 40 ? 1 : 0) - (d.Recovery >= 75 && _rng.Chance(0.5) ? 1 : 0);
                opp.Wobble = false;
                Emit(EventKind.Hurt, i, 2, s.Name, dmg);
                Trouble(i);
            }
            else if (!opp.IsHurt && dmg >= 5 && _rng.Chance(0.06 * vulnerability * pf))
            {
                opp.HurtTicks = 1;
                opp.Wobble = true;
                Emit(EventKind.Wobbled, i, 1, s.Name, dmg);
            }
            else if (opp.IsHurt && !opp.Wobble && dmg >= 5 && opp.HurtTicks < 6)
            {
                opp.HurtTicks++; // only a real shot keeps them in trouble
            }
        }

        /// <summary>Corner i just hurt or dropped the other one. A fighter who was in trouble first and turns it around gets the comeback call.</summary>
        private void Trouble(int i)
        {
            var me = _c[i];
            var opp = _c[1 - i];
            if (me.Troubles > 0 && opp.Troubles == 0 && !me.ComebackCalled)
            {
                me.ComebackCalled = true;
                Emit(EventKind.Comeback, i, 2);
            }
            opp.Troubles++;
        }

        // Tuned so a 3-round fight between two average pros finishes about half the time, like the UFC.
        internal const double KnockdownRate = 0.006, HurtRate = 0.0085, TkoBase = 0.005, TkoPerDamage = 0.004;
        internal const double DamageScale = 0.62, ReturnFire = 0.3, SecondBurst = 0.6, StrikeAccuracy = 0.42, DistanceActivity = 0.85, ComboChain = 0.5, HunterCaught = 0.45, CarryOver = 110, SecondWind = 0.8;

        /// <summary>Heavier classes hit harder and slower; lighter ones throw more and go the distance more.</summary>
        internal static double WeightPower(WeightClass w) => w switch
        {
            WeightClass.Flyweight => 0.7, WeightClass.Bantamweight => 0.8, WeightClass.Featherweight => 0.9,
            WeightClass.Lightweight => 1.0, WeightClass.Welterweight => 1.08, WeightClass.Middleweight => 1.18,
            WeightClass.LightHeavyweight => 1.35, _ => 1.6,
        };
        internal static double WeightPace(WeightClass w) => w switch
        {
            WeightClass.Flyweight => 1.12, WeightClass.Bantamweight => 1.08, WeightClass.Featherweight => 1.05,
            WeightClass.Lightweight => 1.0, WeightClass.Welterweight => 0.98, WeightClass.Middleweight => 0.95,
            WeightClass.LightHeavyweight => 0.92, _ => 0.86,
        };


        private void BodyTrauma(int i, Strike s, double dmg)
        {
            var opp = _c[1 - i];
            if ((opp.IsHurt && !opp.Wobble) || dmg < 5 || opp.BodyDamage < 25) return;
            if (_rng.Chance((dmg - 4) * 0.02 * (1.4 - opp.A.Heart / 100.0)))
            {
                opp.HurtTicks = 2 + _rng.Range(0, 2);
                opp.Wobble = false;
                Drain(opp, 10);
                Emit(EventKind.Hurt, i, 2, "body");
                Trouble(i);
                if (_rng.Chance(0.12)) Stop(i, FinishMethod.TKO, s.Name);
            }
        }

        private void LegTrauma(int i, double dmg)
        {
            var opp = _c[1 - i];
            if (opp.LegDamage > 40 && opp.LegDamage - dmg <= 40)
                Emit(EventKind.Hurt, i, 1, "leg");
        }

        private double GroundStrikeBonus()
        {
            switch (GroundPosition)
            {
                case GroundPosition.Guard: return -0.05;
                case GroundPosition.Mount: return 0.1;
                case GroundPosition.BackControl: return 0.05;
                default: return 0.02;
            }
        }

        private double GroundDamageMultiplier()
        {
            switch (GroundPosition)
            {
                case GroundPosition.Guard: return 0.6;
                case GroundPosition.HalfGuard: return 0.8;
                case GroundPosition.SideControl: return 0.9;
                case GroundPosition.Mount: return 1.3;
                default: return 1.1;
            }
        }

        // ------------------------------------------------------------------ grappling

        private void ResolveTakedown(int i, bool fromClinch)
        {
            var me = _c[i];
            var opp = _c[1 - i];
            var a = me.A;
            var d = opp.A;
            me.Round.TakedownAttempts++;
            Drain(me, 2.5 * (1.3 - a.Cardio / 200.0));
            Drain(opp, 1.2);

            double off = a.Takedowns * 0.65 + a.Strength * 0.2 + a.Speed * 0.15;
            double def = d.TakedownDefense * 0.7 + d.Strength * 0.15 + d.Scrambles * 0.15 - opp.LegDamage * 0.2;
            double p = 0.32 + (off - def) / 100.0 + (fromClinch ? 0.08 : 0) + (me.Gas - opp.Gas) * 0.3 + (opp.IsHurt ? 0.2 : 0);
            p = Math.Max(0.05, Math.Min(0.85, p));

            if (_rng.Chance(p))
            {
                me.Round.Takedowns++;
                Position = Position.Ground;
                TopIndex = i;
                GroundPosition = _rng.Chance(0.3 + (a.TopControl - 50) / 200.0) ? GroundPosition.HalfGuard : GroundPosition.Guard;
                _groundStall = 0;
                bool slam = a.Strength > 70 && _rng.Chance(0.1);
                if (slam) { opp.HeadDamage += 3; me.Round.DamageDealt += 3; }
                Emit(EventKind.TakedownLanded, i, 1, slam ? "slam" : fromClinch ? "trip" : "shot");
                return;
            }

            Emit(EventKind.TakedownStuffed, i, 0, fromClinch ? "trip" : "shot");
            if (!fromClinch && d.Submissions > 60 && _rng.Chance(0.05 + (d.Submissions - a.SubmissionDefense) / 400.0))
            {
                ResolveSubmission(1 - i, "guillotine choke", -0.02);
                if (IsOver) return;
            }
            if (fromClinch) { if (_rng.Chance(0.4)) { SetDistance(); } }
            else if (_rng.Chance(0.35)) Position = Position.Clinch;
            else SetDistance();
        }

        private void TopAction(int i)
        {
            var me = _c[i];
            var opp = _c[1 - i];
            var gp = GroundPosition;

            double strike = 0.5 + me.Plan.Striking * 0.3 + me.A.Power / 200.0 + (opp.IsHurt ? 1.2 : 0);
            double advance = gp >= GroundPosition.Mount ? (gp == GroundPosition.Mount ? 0.1 : 0) : me.A.TopControl / 100.0 * 0.55;
            double sub = SubBonusTop(gp) < -0.5 ? 0 : SubDrive(me.A.Submissions) * 0.112 * (gp >= GroundPosition.Mount ? 1.8 : 1.0);
            double hold = 0.35;

            switch (_rng.Weighted(new[] { strike, advance, sub, hold }))
            {
                case 0:
                    _groundStall = 0;
                    int flurry = 1 + _rng.Range(0, opp.IsHurt ? 4 : 3);
                    for (int n = 0; n < flurry && !IsOver && Position == Position.Ground && TopIndex == i; n++)
                        ResolveStrike(i, _rng.Chance(0.3 + me.A.ClinchStriking / 300.0) ? Strike.GroundElbow : Strike.GroundPunch, false);
                    break;
                case 1:
                    _groundStall = 0;
                    Drain(me, 1.2);
                    double p = 0.3 + (me.A.TopControl - opp.A.Scrambles) / 150.0 + (me.Gas - opp.Gas) * 0.3 + (opp.IsHurt ? 0.15 : 0);
                    if (_rng.Chance(p))
                    {
                        GroundPosition = gp == GroundPosition.Mount ? GroundPosition.BackControl
                            : gp == GroundPosition.SideControl && _rng.Chance(0.25) ? GroundPosition.BackControl
                            : gp + 1;
                        Emit(EventKind.PositionAdvanced, i, GroundPosition >= GroundPosition.Mount ? 2 : 1, GroundPosition.ToString());
                    }
                    break;
                case 2:
                    _groundStall = 0;
                    ResolveSubmission(i, TopSubName(gp), SubBonusTop(gp));
                    if (!IsOver && gp >= GroundPosition.Mount && _rng.Chance(0.35))
                        GroundPosition = GroundPosition.HalfGuard;
                    break;
                default:
                    _groundStall++;
                    if (_groundStall >= 5)
                    {
                        Emit(EventKind.RefereeStandUp, -1, 1);
                        SetDistance();
                    }
                    break;
            }
        }

        private void BottomAction(int j)
        {
            var me = _c[j];
            var top = _c[TopIndex];
            var gp = GroundPosition;
            double posPenalty = gp == GroundPosition.Mount ? 0.12 : gp == GroundPosition.BackControl ? 0.1 : gp == GroundPosition.SideControl ? 0.06 : 0;

            double getUp = 0.6 * (me.Plan.Striking >= me.Plan.Grappling ? 1.3 : 0.7);
            double sweep = me.A.Scrambles / 100.0 * 0.5;
            double sub = gp == GroundPosition.Guard ? SubDrive(me.A.Submissions) * 0.175 : 0;

            switch (_rng.Weighted(new[] { getUp, sweep, sub }))
            {
                case 0:
                {
                    Drain(me, 1.8);
                    double p = 0.3 + (me.A.Scrambles * 0.5 + me.A.Strength * 0.2 + me.A.TakedownDefense * 0.3 - top.A.TopControl) / 140.0
                               - posPenalty + (me.Gas - top.Gas) * 0.3 - (me.IsHurt ? 0.15 : 0);
                    if (_rng.Chance(p))
                    {
                        Emit(EventKind.StoodUp, j, 1);
                        if (_rng.Chance(0.3)) { Position = Position.Clinch; TopIndex = -1; } else SetDistance();
                    }
                    else if (_rng.Chance(0.08)) Emit(EventKind.Scramble, j, 1, "held");
                    break;
                }
                case 1:
                {
                    Drain(me, 2);
                    double p = 0.12 + (me.A.Scrambles - top.A.TopControl) / 150.0 - posPenalty + (me.Gas - top.Gas) * 0.2;
                    if (_rng.Chance(p))
                    {
                        me.Round.Reversals++;
                        TopIndex = j;
                        GroundPosition = _rng.Chance(0.4) ? GroundPosition.HalfGuard : GroundPosition.Guard;
                        _groundStall = 0;
                        if (_rng.Chance(0.35)) Emit(EventKind.Scramble, j, 1, "won");
                        Emit(EventKind.Sweep, j, 1);
                    }
                    break;
                }
                default:
                    ResolveSubmission(j, _rng.Pick(new[] { "triangle choke", "armbar", "guillotine choke" }), -0.04);
                    break;
            }
        }

        /// <summary>How often a fighter hunts subs: specialists chain them, everyone else mostly holds position.</summary>
        internal static double SubDrive(int subs) => Math.Max(0.15, Math.Min(2.4, Math.Pow(subs / 70.0, 2.4)));
        internal const double LockBase = 0.16, SubSpecialist = 150;

        private static double SubBonusTop(GroundPosition gp)
        {
            switch (gp)
            {
                case GroundPosition.Guard: return -1; // no subs from inside the guard
                case GroundPosition.HalfGuard: return -0.02;
                case GroundPosition.SideControl: return 0.02;
                case GroundPosition.Mount: return 0.06;
                default: return 0.12;
            }
        }

        private string TopSubName(GroundPosition gp)
        {
            switch (gp)
            {
                case GroundPosition.HalfGuard: return _rng.Pick(new[] { "kimura", "D'Arce choke" });
                case GroundPosition.SideControl: return _rng.Pick(new[] { "kimura", "arm-triangle choke" });
                case GroundPosition.Mount: return _rng.Pick(new[] { "armbar", "arm-triangle choke" });
                default: return "rear-naked choke";
            }
        }

        private void ResolveSubmission(int i, string name, double bonus)
        {
            var me = _c[i];
            var opp = _c[1 - i];
            me.Round.SubAttempts++;
            Drain(me, 2.5);
            Drain(opp, 1.5);

            double skillGap = me.A.Submissions - opp.A.SubmissionDefense;
            double spec = Math.Max(0, me.A.Submissions - 70) / SubSpecialist;
            double lockP = LockBase + skillGap / 160.0 + spec + bonus + (me.Gas - opp.Gas) * 0.3 + (opp.IsHurt ? 0.15 : 0);
            lockP = Math.Max(0.03, Math.Min(0.8, lockP));
            Emit(EventKind.SubmissionAttempt, i, 1, name);

            if (!_rng.Chance(lockP))
            {
                Emit(EventKind.SubmissionEscaped, 1 - i, 0, name);
                return;
            }

            Emit(EventKind.SubmissionLocked, i, 2, name);
            opp.LockedTick = _tick;
            double tapP = 0.36 + spec + skillGap / 180.0 + (1 - opp.Gas) * 0.5 - opp.A.Heart / 500.0 + bonus;
            if (_rng.Chance(Math.Max(0.1, Math.Min(0.9, tapP))))
            {
                Stop(i, FinishMethod.Submission, name);
                return;
            }
            Drain(opp, 5);
            Emit(EventKind.SubmissionEscaped, 1 - i, 2, "deep");
        }

        // ------------------------------------------------------------------ helpers

        private void SetDistance()
        {
            Position = Position.Distance;
            TopIndex = -1;
            _groundStall = 0;
        }

        private static void Drain(Corner c, double amount)
        {
            c.Stamina = Math.Max(0, Math.Min(c.MaxStamina, c.Stamina - amount));
        }

        private FightEvent Emit(EventKind kind, int actor, int importance, string detail = "", double damage = 0, bool landed = true)
        {
            var e = new FightEvent
            {
                Round = Round,
                SecondsLeft = Math.Max(0, kind == EventKind.RoundStart || kind == EventKind.FightStart ? RoundSeconds : _clock),
                Kind = kind,
                Actor = actor,
                Detail = detail,
                Damage = damage,
                Importance = importance,
            };
            if (kind == EventKind.RoundEnd || kind == EventKind.CornerAdvice) e.SecondsLeft = 0;
            else if (_clock > SecondsLeft - SecondsPerTick + 1) _clock--; // later events in the same tick tick the clock down
            e.Text = _narrator.Describe(e, _c, Result, Round, _opt.Rounds);
            _log.Add(e);
            _new.Add(e);
            return e;
        }
    }
}
