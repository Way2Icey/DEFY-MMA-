namespace DefyMma.Core.Fight
{
    internal enum StrikeSkill { Boxing, Kicks, Clinch, Ground }

    internal sealed class Strike
    {
        public readonly string Name;
        public readonly Target Target;
        public readonly double BaseDamage, AccuracyMod, StaminaCost;
        public readonly StrikeSkill Skill;

        private Strike(string name, Target target, double dmg, double acc, double cost, StrikeSkill skill)
        {
            Name = name; Target = target; BaseDamage = dmg; AccuracyMod = acc; StaminaCost = cost; Skill = skill;
        }

        // Base damage is for an average-power fighter at full gas.
        public static readonly Strike Jab = new Strike("jab", Target.Head, 1.6, 0.12, 0.35, StrikeSkill.Boxing);
        public static readonly Strike Cross = new Strike("straight", Target.Head, 4.6, 0.0, 0.6, StrikeSkill.Boxing);
        public static readonly Strike Hook = new Strike("hook", Target.Head, 5.4, -0.05, 0.7, StrikeSkill.Boxing);
        public static readonly Strike Uppercut = new Strike("uppercut", Target.Head, 5.8, -0.09, 0.7, StrikeSkill.Boxing);
        public static readonly Strike BodyShot = new Strike("body shot", Target.Body, 3.6, 0.03, 0.55, StrikeSkill.Boxing);
        public static readonly Strike LegKick = new Strike("leg kick", Target.Legs, 4.0, 0.06, 0.9, StrikeSkill.Kicks);
        public static readonly Strike BodyKick = new Strike("body kick", Target.Body, 5.5, -0.02, 1.1, StrikeSkill.Kicks);
        public static readonly Strike HeadKick = new Strike("head kick", Target.Head, 8.5, -0.15, 1.4, StrikeSkill.Kicks);
        public static readonly Strike KneeBody = new Strike("knee to the body", Target.Body, 5.0, 0.02, 0.9, StrikeSkill.Clinch);
        public static readonly Strike KneeHead = new Strike("knee", Target.Head, 6.5, -0.08, 1.0, StrikeSkill.Clinch);
        public static readonly Strike Elbow = new Strike("elbow", Target.Head, 5.0, -0.02, 0.7, StrikeSkill.Clinch);
        public static readonly Strike DirtyBoxing = new Strike("short punch", Target.Head, 3.0, 0.06, 0.5, StrikeSkill.Clinch);
        public static readonly Strike GroundPunch = new Strike("ground punch", Target.Head, 3.4, 0.06, 0.55, StrikeSkill.Ground);
        public static readonly Strike GroundElbow = new Strike("ground elbow", Target.Head, 4.6, 0.0, 0.65, StrikeSkill.Ground);

        public static readonly Strike[] Distance = { Jab, Cross, Hook, Uppercut, BodyShot, LegKick, BodyKick, HeadKick };
        public static readonly Strike[] InClinch = { KneeBody, KneeHead, Elbow, DirtyBoxing };
    }
}
