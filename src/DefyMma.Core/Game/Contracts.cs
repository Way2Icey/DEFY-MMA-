using System;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>A pro contract: paid per fight, a show purse plus a win bonus.</summary>
    public sealed class Contract
    {
        public string FighterId { get; set; } = "";
        public string PromotionId { get; set; } = "";
        public int ShowPurse { get; set; }
        public int WinBonus { get; set; }
        public int FightsLeft { get; set; }
        public int SignedWeek { get; set; }
        /// <summary>Set when the last fight is used up: the promotion has until this week to re-sign them.</summary>
        public int ExpiresWeek { get; set; } = int.MaxValue;
    }

    public enum AgentAnswer { Accepted, Counter, Declined }

    public sealed class Negotiation
    {
        public AgentAnswer Answer { get; set; }
        public int CounterShow { get; set; }
        public int CounterWin { get; set; }
        public string Message { get; set; } = "";
    }

    /// <summary>
    /// What fighters' agents ask for, and how they answer offers. The asking price follows ability,
    /// hype and record; champions charge a premium. Agents value guaranteed money more than bonuses.
    /// </summary>
    public static class Agents
    {
        /// <summary>How much of a star they are, 0 to 1: the hype that makes the stage matter to their price.</summary>
        // A star is famous and good: hype alone (a popular journeyman) doesn't make a big-show price.
        public static double Star(Fighter f) => Math.Max(0, Math.Min(1, (f.Hype - 30) / 50.0)) * Math.Max(0, Math.Min(1, (f.Attributes.Overall - 50) / 25.0));

        /// <summary>
        /// The size of the stage multiplies a star's price: a big promotion makes big money off them, and
        /// their agent knows it. Nothing below reputation 45 or for a fighter nobody has heard of; about
        /// four to five times the price for a real star at a top promotion.
        /// </summary>
        public static double StageFactor(Fighter f, int stage) => 1 + Star(f) * Math.Max(0, stage - 45) / 8.0;

        /// <param name="stage">Reputation of the promotion they would fight for (0: just the fighter).</param>
        public static int AskingShow(Fighter f, bool champion, int stage = 0)
        {
            int ovr = f.Attributes.Overall;
            // Fame is only worth what the fighter can back up: a hyped journeyman doesn't price like a hyped contender.
            double backsItUp = Math.Max(0.25, Math.Min(1.0, (ovr - 40) / 35.0));
            // Ability climbs about 9% a point, so there is no cliff between a journeyman and a contender.
            double ask = 950 * Math.Exp((ovr - 45) * 0.1) + Math.Pow(f.Hype, 2) * 5.5 * backsItUp + f.Record.Wins * 60;
            // Journeymen come cheap: below about 63 overall the price falls away (15% off at 50), and a
            // record full of losses talks it down further. Contenders and stars cost what they always did.
            ask *= Math.Max(0.85, Math.Min(1.0, 0.85 + (ovr - 50) * 0.0125));
            int bouts = f.Record.Wins + f.Record.Losses + f.Record.Draws;
            if (bouts >= 4) ask *= 0.9 + 0.1 * f.Record.Wins / (double)bouts;
            if (champion) ask *= 1.5;
            ask *= StageFactor(f, stage);
            return RoundMoney(ask);
        }

        public static int AskingWin(Fighter f, bool champion, int stage = 0) => AskingShow(f, champion, stage);

        /// <summary>Value of a per-fight offer to the agent: guaranteed money counts fully, bonuses about half.</summary>
        public static double Value(int show, int win) => show + 0.55 * win;

        /// <summary>What the agent really wants per unit of the asking price from this promotion, for this many fights.</summary>
        private static double Markup(Fighter f, int fights, Promotion p, double give)
        {
            // Long deals lock the fighter in: they want a little more per fight for that.
            double k = 1 + Math.Max(0, fights - 3) * 0.04;
            // A big name promotion is worth a discount; an unknown one costs extra.
            k *= 1.15 - p.Reputation / 300.0;
            k *= p.PayScale;
            if (f.Has(Trait.Mercenary)) k *= 1.15;
            if (f.Has(Trait.Loyal) && p.IsPlayer) k *= 0.95;
            // Agents meet you partway the longer talks go (give > 0); a bad deal length costs (give < 0).
            return k * (1 - give);
        }

        /// <summary>The show and win money (each) this agent would sign for today: the real price, not the list price.</summary>
        public static int Quote(Fighter f, bool champion, int fights, Promotion p, double give = 0)
        {
            double v = AskingShow(f, champion, p.Reputation) * Markup(f, fights, p, give);
            double step = v < 10_000 ? 100 : 1000;
            return (int)(Math.Ceiling(v / step) * step);
        }

        public static Negotiation Answer(Fighter f, bool champion, int show, int win, int fights, Promotion p, double give = 0)
        {
            double want = Value(AskingShow(f, champion, p.Reputation), AskingWin(f, champion, p.Reputation)) * Markup(f, fights, p, give);
            double ratio = Value(show, win) / want;
            if (ratio >= 0.97)
                return new Negotiation { Answer = AgentAnswer.Accepted, Message = $"{f.FullName}'s agent: \"We have a deal.\"" };
            if (ratio >= 0.65)
            {
                double gap = want / Value(show, win);
                int cs = RoundMoney(show * (1 + (gap - 1) * 0.75) + 499), cw = RoundMoney(win * (1 + (gap - 1) * 0.75) + 499);
                return new Negotiation
                {
                    Answer = AgentAnswer.Counter, CounterShow = cs, CounterWin = cw,
                    Message = $"{f.FullName}'s agent: \"Close. Make it ${cs:N0} to show and ${cw:N0} to win and we'll sign.\"",
                };
            }
            return new Negotiation { Answer = AgentAnswer.Declined, Message = $"{f.FullName}'s agent: \"That's not a serious offer.\"" };
        }

        public static int RoundMoney(double v) => v < 10_000 ? (int)Math.Round(v / 100) * 100 : (int)Math.Round(v / 1000) * 1000;
    }
}
