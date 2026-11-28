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
        public static int AskingShow(Fighter f, bool champion)
        {
            int ovr = f.Attributes.Overall;
            double ask = 1000 + Math.Pow(Math.Max(0, ovr - 45), 2) * 30 + Math.Pow(f.Hype, 2) * 8 + f.Record.Wins * 150;
            if (champion) ask *= 1.5;
            return RoundMoney(ask);
        }

        public static int AskingWin(Fighter f, bool champion) => AskingShow(f, champion);

        /// <summary>Value of a per-fight offer to the agent: guaranteed money counts fully, bonuses about half.</summary>
        public static double Value(int show, int win) => show + 0.55 * win;

        public static Negotiation Answer(Fighter f, bool champion, int show, int win, int fights, Promotion p, double give = 0)
        {
            double want = Value(AskingShow(f, champion), AskingWin(f, champion));
            // Long deals lock the fighter in: they want a little more per fight for that.
            want *= 1 + Math.Max(0, fights - 3) * 0.04;
            // A big name promotion is worth a discount; an unknown one costs extra.
            want *= 1.15 - p.Reputation / 300.0;
            if (f.Has(Trait.Mercenary)) want *= 1.15;
            if (f.Has(Trait.Loyal) && p.IsPlayer) want *= 0.95;

            // Agents meet you partway the longer talks go (give > 0); a bad deal length costs (give < 0).
            want *= 1 - give;
            double ratio = Value(show, win) / want;
            if (ratio >= 0.97)
                return new Negotiation { Answer = AgentAnswer.Accepted, Message = $"{f.FullName}'s agent: \"We have a deal.\"" };
            if (ratio >= 0.75)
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
