using System;
using System.Collections.Generic;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>
    /// How a kid and their family weigh an offer: money against what they think they're worth,
    /// the promotion's name, the camp they'd train at, staying close to home, and promises.
    /// Traits change the weights: mercenaries chase money, loyal kids hate leaving their coach.
    /// </summary>
    public static class Recruiting
    {
        public const double SignThreshold = 30;
        public const double SignNowThreshold = 65;
        public const int DecisionWeeks = 2;

        /// <summary>What the family thinks a fair weekly stipend is.</summary>
        public static int AskingStipend(Fighter f)
        {
            int ovr = f.Attributes.Overall;
            return 60 + Math.Max(0, ovr - 30) * 8 + f.AmateurRecord.Wins * 12 + f.Hype * 3;
        }

        public static double Score(Offer o, Fighter f, Camp current, Camp target, Promotion p)
        {
            double total = 0;
            foreach (var (_, value) in Breakdown(o, f, current, target, p)) total += value;
            return total;
        }

        /// <summary>Each reason and how much it helps (+) or hurts (-) the offer. Used for the UI too.</summary>
        public static List<(string reason, double value)> Breakdown(Offer o, Fighter f, Camp current, Camp target, Promotion p)
        {
            var list = new List<(string, double)>();
            double asking = AskingStipend(f);
            double money = Math.Max(-40, Math.Min(40, (o.WeeklyStipend / asking - 1) * 50));
            if (f.Has(Trait.Mercenary)) money *= 2;
            list.Add((o.WeeklyStipend >= asking ? "The money is good" : "The money is low", money));

            list.Add(($"{p.Name}'s reputation", p.Reputation * 0.45));

            if (target != current)
            {
                double camp = (target.Quality - current.Quality) * 40;
                list.Add((camp >= 0 ? $"Training at {target.Name}" : $"{target.Name} is a step down", camp));
                if (target.RegionId != current.RegionId) list.Add(("Moving far from home", f.Has(Trait.Loyal) ? -20 : -8));
                else if (f.Has(Trait.Loyal)) list.Add(("Leaving their coach", -12));
            }
            else if (f.Has(Trait.Loyal)) list.Add(("Gets to stay with their coach", 8));

            if (p.HomeRegionId == f.RegionId) list.Add(("A promotion from home", 10));
            if (target.CoachFame >= 30) list.Add(("Trains under a famous coach", target.CoachFame * 0.2));
            if (current.Relationships.TryGetValue(p.Id, out var rel) && rel >= 8)
                list.Add(($"{p.Name} sponsors their gym", rel * 0.3));

            if (o.Promise == Promise.TitleShotBy25) list.Add(("Promised a title shot by 25", 14));
            if (o.Promise == Promise.MainEventBy23) list.Add(("Promised a main event by 23", 9));
            return list;
        }

        public static string InterestLabel(double score) =>
            score >= SignNowThreshold ? "Ready to sign" : score >= 48 ? "Very interested" : score >= SignThreshold ? "Interested" : score >= 15 ? "Lukewarm" : "Not interested";
    }
}
