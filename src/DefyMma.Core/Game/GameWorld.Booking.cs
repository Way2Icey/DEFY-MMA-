using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>
    /// Building and managing a fight card: the date, the name, the venue and prices, the running
    /// order across main card and prelims, rounds, each fighter's purse, and the night's bonuses.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int MaxBouts = 14;
        public const int MaxMainCard = 6;
        public const int MinWeeksToSell = 2;

        private int _eventIds;

        public FightNight? EventById(int id) => Events.FirstOrDefault(e => e.Id == id);

        /// <summary>Books an event for an exact week (absolute game week, like Week + 6).</summary>
        public FightNight NewEventOn(int week, Venue venue, int ticketPrice, bool ppv, int ppvPrice = 50, string? name = null)
        {
            if (week - Week < MinWeeksToSell) throw new ArgumentException($"Give it at least {MinWeeksToSell} weeks to sell tickets.");
            if (Upcoming.Any(x => x.Week == week)) throw new ArgumentException("You already have an event that week.");
            var e = NewEvent(week - Week, venue, ticketPrice, ppv, ppvPrice);
            if (!string.IsNullOrWhiteSpace(name)) e.Name = name.Trim();
            return e;
        }

        private static string? Editable(FightNight e) => e.Done ? "That event has already happened." : null;

        public string? Rename(FightNight e, string name)
        {
            if (Editable(e) is string err) return err;
            if (string.IsNullOrWhiteSpace(name) || name.Length > 60) return "Give it a name, up to 60 characters.";
            e.Name = name.Trim();
            return null;
        }

        /// <summary>
        /// Moves the event. Bouts whose fighters can't make the new date are listed; pass dropConflicts
        /// to take them off the card. Moving a card inside its last 3 weeks costs a little reputation.
        /// </summary>
        public string? Reschedule(FightNight e, int week, bool dropConflicts = false)
        {
            if (Editable(e) is string err) return err;
            if (week - Week < MinWeeksToSell) return $"The new date needs to be at least {MinWeeksToSell} weeks out.";
            if (Upcoming.Any(x => x != e && x.Week == week)) return "You already have an event that week.";
            var conflicts = e.Bouts.Where(b => !Available(FighterById(b.AId)!, week) || !Available(FighterById(b.BId)!, week)
                                               || Upcoming.Any(o => o != e && o.Week > week - MinWeeksBetweenFights && o.Week < week + MinWeeksBetweenFights
                                                                    && o.Bouts.Any(x => x.AId == b.AId || x.BId == b.AId || x.AId == b.BId || x.BId == b.BId))).ToList();
            if (conflicts.Count > 0 && !dropConflicts)
                return "These fighters can't make that date: " + string.Join("; ", conflicts.Select(b => $"{FighterById(b.AId)!.LastName} vs {FighterById(b.BId)!.LastName}")) + ".";
            foreach (var b in conflicts) e.Bouts.Remove(b);
            bool late = e.Week - Week <= 3 && e.Bouts.Count > 0;
            e.Week = week;
            Reorder(e);
            if (late)
            {
                Player.Reputation = Math.Max(0, Player.Reputation - 1);
                Say($"{e.Name} has been moved at short notice. Fans with tickets aren't happy.", true);
            }
            return null;
        }

        public string? SetVenue(FightNight e, Venue v)
        {
            if (Editable(e) is string err) return err;
            if (v.MinReputation > Player.Reputation) return $"The {v.Name} won't book a promotion with reputation under {v.MinReputation}.";
            if (e.Week - Week < MinWeeksToSell) return "Too late to change venues.";
            e.Venue = v;
            return null;
        }

        public string? SetPrices(FightNight e, int ticket, bool ppv, int ppvPrice)
        {
            if (Editable(e) is string err) return err;
            if (ticket < 5 || ticket > 2_000) return "Tickets run $5 to $2,000.";
            if (ppv && Player.Reputation < 45) return "No PPV distributor will carry you until your reputation reaches 45.";
            if (ppv && (ppvPrice < 10 || ppvPrice > 150)) return "PPV runs $10 to $150.";
            e.TicketPrice = ticket;
            e.Ppv = ppv;
            if (ppv) e.PpvPrice = ppvPrice;
            return null;
        }

        /// <summary>Sets the night's bonuses. Big bonuses make fighters chase finishes and make them happier to work for you.</summary>
        public string? SetBonuses(FightNight e, int fotn, int potn, int potnCount)
        {
            if (Editable(e) is string err) return err;
            if (fotn < 0 || potn < 0 || fotn > 1_000_000 || potn > 1_000_000) return "Bonuses run $0 to $1,000,000.";
            if (potnCount < 0 || potnCount > 4) return "Hand out 0 to 4 Performance of the Night awards.";
            e.FotnBonus = fotn;
            e.PotnBonus = potn;
            e.PotnCount = potnCount;
            return null;
        }

        /// <summary>Cancels a card. Inside 3 weeks it costs reputation and part of the venue rent.</summary>
        public string? CancelEvent(FightNight e)
        {
            if (Editable(e) is string err) return err;
            Events.Remove(e);
            if (e.Week - Week <= 3 && e.Bouts.Count > 0)
            {
                long lost = e.Venue.Rent / 4;
                Player.Money -= lost;
                Player.Reputation = Math.Max(0, Player.Reputation - 2);
                Say($"{e.Name} is cancelled. You lose ${lost:N0} of the venue deposit, and fans remember.", true);
            }
            return null;
        }

        // ------------------------------------------------------------------ the running order

        /// <summary>Keeps the card sorted by segment, the main event on top. Title fights stay on the main card.</summary>
        private static void Reorder(FightNight e)
        {
            foreach (var b in e.Bouts.Where(b => b.TitleFight)) b.Segment = CardSegment.MainCard;
            var sorted = e.Bouts.Select((b, i) => (b, i)).OrderBy(x => (int)x.b.Segment).ThenBy(x => x.i).Select(x => x.b).ToList();
            e.Bouts.Clear();
            e.Bouts.AddRange(sorted);
            for (int i = 0; i < e.Bouts.Count; i++) e.Bouts[i].IsMainEvent = i == 0 && e.Bouts[i].Segment == CardSegment.MainCard;
        }

        private string? BoutAt(FightNight e, int index, out Bout b)
        {
            b = null!;
            if (Editable(e) is string err) return err;
            if (index < 0 || index >= e.Bouts.Count) return $"There's no bout {index + 1} on the card.";
            b = e.Bouts[index];
            return null;
        }

        /// <summary>Moves a bout to a new position (0 is the top of the card). It joins whichever segment it lands in.</summary>
        public string? MoveBout(FightNight e, int from, int to)
        {
            if (BoutAt(e, from, out var b) is string err) return err;
            to = Math.Max(0, Math.Min(e.Bouts.Count - 1, to));
            e.Bouts.RemoveAt(from);
            e.Bouts.Insert(to, b);
            // Take the segment of the bout it now sits next to.
            var neighbour = to > 0 ? e.Bouts[to - 1] : e.Bouts.Count > 1 ? e.Bouts[1] : null;
            if (neighbour != null && !b.TitleFight) b.Segment = to == 0 ? CardSegment.MainCard : neighbour.Segment;
            if (b.TitleFight && b.Segment != CardSegment.MainCard) b.Segment = CardSegment.MainCard;
            var mainCount = e.Bouts.Count(x => x.Segment == CardSegment.MainCard);
            if (mainCount > MaxMainCard) b.Segment = CardSegment.Prelims;
            Reorder(e);
            return null;
        }

        /// <summary>Makes a bout a title fight, an interim title fight (kind 2), or neither (kind 0).</summary>
        public string? SetBoutTitle(FightNight e, int index, int kind)
        {
            if (BoutAt(e, index, out var b) is string err) return err;
            var a = FighterById(b.AId)!; var c = FighterById(b.BId)!;
            var p = PromotionById(e.PromotionId);
            if (kind == 1)
            {
                bool vacant = !p.Champions.ContainsKey(b.WeightClass);
                bool champIn = !vacant && (p.Champions[b.WeightClass] == a.Id || p.Champions[b.WeightClass] == c.Id);
                if (!p.Belts.Contains(b.WeightClass)) return $"You don't own the {b.WeightClass} belt yet.";
                if (!vacant && !champIn) return "A title fight needs the champion in it. Make it an interim title fight instead.";
                if (vacant && Rankings(p, b.WeightClass).Count < 3) return "You need at least 3 fighters in a division to crown a champion.";
                if (e.Bouts.Any(x => x != b && x.TitleFight && x.WeightClass == b.WeightClass)) return "There's already a title fight in this division on the card.";
            }
            else if (kind == 2)
            {
                if (!p.Belts.Contains(b.WeightClass)) return $"You don't own the {b.WeightClass} belt yet.";
                if (!p.Champions.TryGetValue(b.WeightClass, out var champ)) return "There's no champion yet. Make it a title fight for the vacant belt.";
                if (champ == a.Id || champ == c.Id) return "The champion is in this fight, so it's a real title fight.";
                if (e.Bouts.Any(x => x != b && x.Interim && x.WeightClass == b.WeightClass)) return "There's already an interim title fight in this division on the card.";
            }
            b.TitleFight = kind == 1; b.Interim = kind == 2;
            if (kind != 0 && b.Segment != CardSegment.MainCard) b.Segment = CardSegment.MainCard;
            Reorder(e);
            return null;
        }

        public string? SetSegment(FightNight e, int index, CardSegment segment)
        {
            if (BoutAt(e, index, out var b) is string err) return err;
            if ((b.TitleFight || b.Interim) && segment != CardSegment.MainCard) return "Title fights go on the main card.";
            if (segment == CardSegment.MainCard && b.Segment != CardSegment.MainCard && e.Bouts.Count(x => x.Segment == CardSegment.MainCard) >= MaxMainCard)
                return $"The main card holds {MaxMainCard} bouts. Move one down first.";
            b.Segment = segment;
            Reorder(e);
            return null;
        }

        public string? SetRounds(FightNight e, int index, int rounds)
        {
            if (BoutAt(e, index, out var b) is string err) return err;
            if (rounds != 3 && rounds != 5) return "Bouts are 3 or 5 rounds.";
            if (b.TitleFight || b.Interim) return "Title fights are always 5 rounds.";
            b.RoundsOverride = rounds;
            return null;
        }

        /// <summary>
        /// Sets one fighter's money for this bout. Contracts are a floor: you can pay more, not less.
        /// side 0 is the first fighter listed, 1 the second.
        /// </summary>
        public string? SetPurse(FightNight e, int index, int side, int show, int win)
        {
            if (BoutAt(e, index, out var b) is string err) return err;
            var f = FighterById(side == 0 ? b.AId : b.BId)!;
            var c = ContractOf(f.Id);
            if (c == null) return $"{f.FullName} has no contract.";
            if (show < c.ShowPurse || win < c.WinBonus)
                return $"{f.FullName}'s contract guarantees ${c.ShowPurse:N0} to show and ${c.WinBonus:N0} to win. You can pay more, not less.";
            if (side == 0) { b.ExtraA = show - c.ShowPurse; b.ExtraWinA = win - c.WinBonus; }
            else { b.ExtraB = show - c.ShowPurse; b.ExtraWinB = win - c.WinBonus; }
            return null;
        }

        /// <summary>What a fighter is paid for this bout, show and win, contract plus extras.</summary>
        public (int show, int win) PurseFor(Bout b, int side)
        {
            var c = ContractOf(side == 0 ? b.AId : b.BId);
            return side == 0 ? ((c?.ShowPurse ?? 0) + b.ExtraA, (c?.WinBonus ?? 0) + b.ExtraWinA)
                             : ((c?.ShowPurse ?? 0) + b.ExtraB, (c?.WinBonus ?? 0) + b.ExtraWinB);
        }

        /// <summary>Sets the camp game plan and the corner's between-rounds strategy for one of your fighters in a bout.</summary>
        public string? SetGamePlan(FightNight e, int index, int side, PlanStyle plan, CornerStrategy corner)
        {
            if (BoutAt(e, index, out var b) is string err) return err;
            if (side == 0) { b.PlanA = plan; b.CornerA = corner; } else { b.PlanB = plan; b.CornerB = corner; }
            return null;
        }

        public string? RemoveBout(FightNight e, int index)
        {
            if (BoutAt(e, index, out var b) is string err) return err;
            e.Bouts.Remove(b);
            Reorder(e);
            if (e.Week - Week <= 2)
                foreach (var id in new[] { b.AId, b.BId })
                {
                    var f = FighterById(id)!;
                    f.Hype = Math.Max(0, f.Hype - 2);
                }
            return null;
        }

        // ------------------------------------------------------------------ how bonuses change the fights

        /// <summary>
        /// Fighters chase bonuses that are big next to their purse: a little more pace, more risk.
        /// A $50,000 bonus means a lot to someone making $8,000, and nothing to a star.
        /// </summary>
        private GamePlan BonusPlan(FightNight e, Bout b, Fighter f, int side)
        {
            var plan = GamePlan.ForStyle(f, side == 0 ? b.PlanA : b.PlanB);
            int purse = Math.Max(1, PurseFor(b, side).show);
            double pot = e.FotnBonus + e.PotnBonus * Math.Min(1, e.PotnCount);
            double chase = Math.Min(0.12, pot / purse * 0.03);
            if (b.Segment != CardSegment.MainCard) chase *= 1.25; // prelim fighters need the money most
            plan.Pace = Math.Min(1.4, plan.Pace * (1 + chase));
            return plan;
        }

        /// <summary>True when the event's bonuses are well above the going rate.</summary>
        public bool GenerousBonuses(FightNight e)
        {
            int norm = PerformanceBonus(PromotionById(e.PromotionId));
            return e.FotnBonus + e.PotnBonus * e.PotnCount >= norm * 3;
        }
    }
}
