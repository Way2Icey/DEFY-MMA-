using System.Collections.Generic;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Fight
{
    public enum Position { Distance, Clinch, Ground }

    /// <summary>Ground positions from the top fighter's view, worst to best.</summary>
    public enum GroundPosition { Guard, HalfGuard, SideControl, Mount, BackControl }

    public enum Target { Head, Body, Legs }

    public enum EventKind
    {
        FightStart, RoundStart, RoundEnd, FightEnd,
        StrikeLanded, StrikeMissed, Counter,
        Hurt, Recovered, Knockdown,
        TakedownLanded, TakedownStuffed, ClinchEntered, ClinchBroken,
        PositionAdvanced, Sweep, StoodUp, RefereeStandUp,
        SubmissionAttempt, SubmissionLocked, SubmissionEscaped,
        Lull, CornerAdvice, Scorecards,
        Wobbled, Cut, DoctorCheck, Scramble, SavedByBell, Comeback, Gassed,
    }

    public enum FinishMethod { KO, TKO, Submission, Decision, Draw }

    public enum DecisionType { Unanimous, Split, Majority, None }

    /// <summary>
    /// One thing that happened in the fight. The engine fills the structured fields; the narrator
    /// fills Text. A frontend can show Text as-is or build its own visuals from the fields.
    /// </summary>
    public sealed class FightEvent
    {
        public int Round { get; set; }
        /// <summary>Seconds left in the round when it happened.</summary>
        public int SecondsLeft { get; set; }
        public EventKind Kind { get; set; }
        /// <summary>0 or 1 for the corner that acted, -1 for neither.</summary>
        public int Actor { get; set; } = -1;
        /// <summary>Extra detail: a strike name, submission name, position name.</summary>
        public string Detail { get; set; } = "";
        public double Damage { get; set; }
        /// <summary>0 routine, 1 notable, 2 big moment (knockdown, finish, near finish).</summary>
        public int Importance { get; set; }
        public string Text { get; set; } = "";
        /// <summary>Gas and damage for both corners right after this event: stamina A, stamina B, damage A, damage B. Only kept for the player's cards.</summary>
        public int[]? State { get; set; }
        /// <summary>Where the fight was right after this event: D distance, C clinch, G{top}{position} on the ground.</summary>
        public string? Pos { get; set; }
        /// <summary>Running fight stats for both corners right after this event (see FightEngine.LiveStats). Player's cards only.</summary>
        public int[]? Stats { get; set; }

        public string Clock => $"{SecondsLeft / 60}:{SecondsLeft % 60:00}";
        public override string ToString() => $"R{Round} {Clock}  {Text}";
    }

    /// <summary>How a fighter wants to fight. The corner can change it between rounds.</summary>
    /// <summary>A game plan picked in camp.</summary>
    public enum PlanStyle { Natural, Pressure, Counter, Wrestle, KeepItStanding, Submissions }

    /// <summary>What the corner does between rounds.</summary>
    public enum CornerStrategy
    {
        /// <summary>Read the fight and adjust. How well depends on the coach.</summary>
        Adapt,
        /// <summary>Stick to the plan no matter what.</summary>
        StayTheCourse,
        /// <summary>Ahead on the cards? Slow down, stay safe.</summary>
        ProtectTheLead,
        /// <summary>Behind on the cards? Throw caution away and hunt the finish.</summary>
        ChaseTheFinish,
    }

    public sealed class GamePlan
    {
        /// <summary>Relative wish to strike at distance.</summary>
        public double Striking { get; set; } = 1.0;
        /// <summary>Relative wish to take the fight down or clinch.</summary>
        public double Grappling { get; set; } = 0.5;
        /// <summary>0.6 slow and careful to 1.4 relentless.</summary>
        public double Pace { get; set; } = 1.0;
        /// <summary>Share of kicks aimed at the legs.</summary>
        public double LegKickFocus { get; set; } = 0.4;
        public string Summary { get; set; } = "";

        /// <summary>A sensible default plan from a fighter's strengths.</summary>
        public static GamePlan For(Fighter f)
        {
            var a = f.Attributes;
            double strike = a.StrikingOverall, grap = (a.Takedowns * 2 + a.TopControl + a.Submissions) / 4.0;
            var plan = new GamePlan
            {
                Striking = 0.4 + strike / 100.0,
                Grappling = 0.15 + System.Math.Max(0, grap - 35) / 60.0,
                Pace = 0.75 + a.Aggression / 200.0 + (a.Cardio - 50) / 400.0,
                LegKickFocus = 0.25 + a.Kicks / 400.0,
            };
            plan.Summary = plan.Grappling > plan.Striking ? "Get it to the mat" : "Win it on the feet";
            return plan;
        }

        public GamePlan Clone() => (GamePlan)MemberwiseClone();

        /// <summary>
        /// Bend the plan toward the matchup: shoot more on someone who can't stop takedowns, keep it standing
        /// against a better wrestler, strike more when the hands are better. Smart fighters (Fight IQ) read it
        /// harder; a dull one mostly fights their own fight whoever is across the cage.
        /// </summary>
        public GamePlan Read(Fighter me, Fighter opp)
        {
            var a = me.Attributes; var o = opp.Attributes;
            double wrestle = a.Takedowns - o.TakedownDefense;
            double ground = (a.TopControl + a.Submissions - o.Scrambles - o.SubmissionDefense) / 2.0;
            double strike = a.StrikingOverall - o.StrikingOverall;
            double iq = 0.5 + a.FightIQ / 100.0;
            Grappling *= System.Math.Max(0.35, System.Math.Min(2.8, System.Math.Exp(iq * (0.018 * wrestle + 0.008 * ground - 0.012 * strike))));
            Striking *= System.Math.Max(0.6, System.Math.Min(1.6, System.Math.Exp(iq * 0.01 * strike)));
            return this;
        }

        /// <summary>The natural plan, bent toward a camp game plan.</summary>
        public static GamePlan ForStyle(Fighter f, PlanStyle style)
        {
            var p = For(f);
            switch (style)
            {
                case PlanStyle.Pressure: p.Pace = System.Math.Min(1.4, p.Pace + 0.2); p.Summary = "Walk them down and break them"; break;
                case PlanStyle.Counter: p.Pace = System.Math.Max(0.6, p.Pace - 0.15); p.Striking += 0.1; p.Summary = "Make them miss, make them pay"; break;
                case PlanStyle.Wrestle: p.Grappling += 0.45; p.Striking = System.Math.Max(0.3, p.Striking - 0.15); p.Summary = "Take them down and keep them there"; break;
                case PlanStyle.KeepItStanding: p.Grappling = System.Math.Max(0.05, p.Grappling - 0.3); p.Striking += 0.15; p.Summary = "Stuff the shots and strike"; break;
                case PlanStyle.Submissions: p.Grappling += 0.35; p.Summary = "Get it down and hunt the neck"; break;
            }
            return p;
        }
    }

    public sealed class FightStats
    {
        public int SigLanded, SigAttempted, TotalLanded, TotalAttempted;
        public int HeadLanded, BodyLanded, LegsLanded;
        public int Takedowns, TakedownAttempts, SubAttempts, Knockdowns, Reversals;
        public int ControlSeconds;
        public double DamageDealt;

        public void Add(FightStats o)
        {
            SigLanded += o.SigLanded; SigAttempted += o.SigAttempted;
            TotalLanded += o.TotalLanded; TotalAttempted += o.TotalAttempted;
            HeadLanded += o.HeadLanded; BodyLanded += o.BodyLanded; LegsLanded += o.LegsLanded;
            Takedowns += o.Takedowns; TakedownAttempts += o.TakedownAttempts;
            SubAttempts += o.SubAttempts; Knockdowns += o.Knockdowns; Reversals += o.Reversals;
            ControlSeconds += o.ControlSeconds; DamageDealt += o.DamageDealt;
        }
    }

    public sealed class FightOptions
    {
        public int Rounds { get; set; } = 3;
        public ulong Seed { get; set; } = 1;
        public bool TitleFight { get; set; }
        public GamePlan? PlanA { get; set; }
        public GamePlan? PlanB { get; set; }
        public CornerStrategy CornerA { get; set; } = CornerStrategy.Adapt;
        public CornerStrategy CornerB { get; set; } = CornerStrategy.Adapt;
        /// <summary>How well each corner reads the fight, 0 to 1. Bad corners give generic advice.</summary>
        public double CornerSkillA { get; set; } = 0.6;
        public double CornerSkillB { get; set; } = 0.6;
        /// <summary>How each fighter shows up on the night: temper, mood, shape. Null means exactly as rated.</summary>
        public FightMind? MindA { get; set; }
        public FightMind? MindB { get; set; }
    }

    /// <summary>
    /// Small changes to how a fighter performs on one night, from who they are: a hothead fights angry,
    /// a bitter fighter's heart isn't in it, a party animal shows up out of shape. Ratings are never
    /// changed; the fight works on a copy.
    /// </summary>
    public sealed class FightMind
    {
        public int Aggression { get; set; }
        public int Composure { get; set; }
        public int Heart { get; set; }
        public int FightIQ { get; set; }
        public int Cardio { get; set; }
        public int StrikeDefense { get; set; }
        /// <summary>Added to the game plan's pace.</summary>
        public double Pace { get; set; }
        /// <summary>Why, in plain words, one entry per cause.</summary>
        public List<string> Notes { get; set; } = new List<string>();

        public bool IsEmpty => Aggression == 0 && Composure == 0 && Heart == 0 && FightIQ == 0 && Cardio == 0 && StrikeDefense == 0 && Pace == 0;

        public Attributes Apply(Attributes a)
        {
            if (IsEmpty) return a;
            var c = a.Clone();
            c.Aggression += Aggression; c.Composure += Composure; c.Heart += Heart;
            c.FightIQ += FightIQ; c.Cardio += Cardio; c.StrikeDefense += StrikeDefense;
            foreach (var id in Attributes.All) c[id] = c[id];
            return c;
        }
    }

    public sealed class FightResult
    {
        /// <summary>0 or 1, or -1 for a draw.</summary>
        public int Winner { get; set; } = -1;
        public FinishMethod Method { get; set; }
        public DecisionType Decision { get; set; } = DecisionType.None;
        /// <summary>Strike or submission that ended it, such as "Rear-naked choke".</summary>
        public string Detail { get; set; } = "";
        public int Round { get; set; }
        /// <summary>Seconds elapsed in the final round.</summary>
        public int TimeInRound { get; set; }
        /// <summary>How each corner showed up on the night, in rating points: + sharp, - flat.</summary>
        public int[] Form { get; set; } = new int[2];
        /// <summary>[judge][corner] totals. Empty if the fight was finished.</summary>
        public int[][] Scorecards { get; set; } = new int[0][];
        /// <summary>Each round as the judges scored it: judge 1 red, blue, judge 2 red, blue, judge 3 red, blue.</summary>
        public List<int[]> RoundScores { get; set; } = new List<int[]>();
        public FightStats[] Totals { get; set; } = { new FightStats(), new FightStats() };

        public bool IsFinish => Method == FinishMethod.KO || Method == FinishMethod.TKO || Method == FinishMethod.Submission;
        public string Time => $"{TimeInRound / 60}:{TimeInRound % 60:00}";

        public string MethodText
        {
            get
            {
                switch (Method)
                {
                    case FinishMethod.Decision: return $"{Decision} decision";
                    case FinishMethod.Draw: return Decision == DecisionType.None ? "Draw" : $"{Decision} draw";
                    case FinishMethod.Submission: return $"Submission ({Detail})";
                    default: return string.IsNullOrEmpty(Detail) ? Method.ToString() : $"{Method} ({Detail})";
                }
            }
        }
    }

    internal sealed class Corner
    {
        public Fighter Fighter;
        public GamePlan Plan;
        public double Stamina = 100, MaxStamina = 100;
        public double HeadDamage, BodyDamage, LegDamage;
        /// <summary>Ticks left of being hurt. 0 means fine.</summary>
        public int HurtTicks;
        /// <summary>The current hurt is only a wobble: it clears without a "recovered" call.</summary>
        public bool Wobble;
        /// <summary>How bad a cut is, 0 for none. The doctor looks at it between rounds.</summary>
        public double Cut;
        /// <summary>Times this fighter was hurt or dropped in this fight.</summary>
        public int Troubles;
        public bool GassedCalled, ComebackCalled;
        /// <summary>Tick of the round when a sub was last locked on this fighter, -99 for none.</summary>
        public int LockedTick = -99;
        public FightStats Round = new FightStats();
        public FightStats Total = new FightStats();
        public readonly List<FightStats> Rounds = new List<FightStats>();

        public Corner(Fighter f, GamePlan plan, FightMind? mind = null, int form = 0)
        {
            Fighter = f; Plan = plan; Form = form;
            var a = mind == null ? f.Attributes : mind.Apply(f.Attributes);
            A = form == 0 ? a : a.Shifted(form);
            if (mind != null && mind.Pace != 0) Plan.Pace = System.Math.Max(0.6, System.Math.Min(1.45, Plan.Pace + mind.Pace));
        }

        /// <summary>The ratings they fight with tonight.</summary>
        public readonly Attributes A;
        /// <summary>Fight-night form: every rating moves this much tonight.</summary>
        public readonly int Form;
        public bool IsHurt => HurtTicks > 0;
        /// <summary>0.55 when exhausted up to 1.0 when fresh.</summary>
        public double Gas => 0.55 + 0.45 * Stamina / 100.0;
        public string Name => Fighter.LastName;
    }
}
