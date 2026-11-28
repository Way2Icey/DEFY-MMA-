using System.Collections.Generic;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    public sealed class Venue
    {
        public string Name { get; set; } = "";
        public int Capacity { get; set; }
        public int Rent { get; set; }
        public int Production { get; set; }
        public int MinReputation { get; set; }
        public int TravelPerFighter { get; set; }

        public static readonly Venue[] All =
        {
            new Venue { Name = "Community hall", Capacity = 1_200, Rent = 6_000, Production = 12_000, MinReputation = 0, TravelPerFighter = 800 },
            new Venue { Name = "Theater", Capacity = 4_000, Rent = 35_000, Production = 40_000, MinReputation = 30, TravelPerFighter = 1_500 },
            new Venue { Name = "Arena", Capacity = 14_000, Rent = 160_000, Production = 150_000, MinReputation = 55, TravelPerFighter = 3_000 },
            new Venue { Name = "Stadium", Capacity = 45_000, Rent = 650_000, Production = 450_000, MinReputation = 80, TravelPerFighter = 5_000 },
        };
    }

    public sealed class Bout
    {
        public string AId { get; set; } = "";
        public string BId { get; set; } = "";
        public WeightClass WeightClass { get; set; }
        public bool TitleFight { get; set; }
        public int Rounds => TitleFight || IsMainEvent ? 5 : 3;
        public bool IsMainEvent { get; set; }
        /// <summary>Extra show money promised to each fighter in bout talks.</summary>
        public int ExtraA { get; set; }
        public int ExtraB { get; set; }
        // Filled in when the event runs.
        public FightResult? Result { get; set; }
        public bool Cancelled { get; set; }
        public string CancelReason { get; set; } = "";
        public List<FightEvent> Log { get; set; } = new List<FightEvent>();
    }

    public sealed class FightNight
    {
        public string Name { get; set; } = "";
        public string PromotionId { get; set; } = "";
        public int Week { get; set; }
        public Venue Venue { get; set; } = Venue.All[0];
        public int TicketPrice { get; set; } = 40;
        public bool Ppv { get; set; }
        public int PpvPrice { get; set; } = 50;
        /// <summary>Main event first.</summary>
        public List<Bout> Bouts { get; set; } = new List<Bout>();
        public bool Done { get; set; }
        public Finances? Finances { get; set; }
    }

    /// <summary>The money for one event. Positive is income, costs are stored as positive numbers.</summary>
    public sealed class Finances
    {
        public int Attendance { get; set; }
        public long Gate { get; set; }
        public long PpvBuys { get; set; }
        public long PpvRevenue { get; set; }
        public long TvRights { get; set; }
        public long Sponsors { get; set; }
        public long Merch { get; set; }
        public long Purses { get; set; }
        public long WinBonuses { get; set; }
        public long PerformanceBonuses { get; set; }
        public long VenueRent { get; set; }
        public long Production { get; set; }
        public long Travel { get; set; }
        public long Refunds { get; set; }

        public long Income => Gate + PpvRevenue + TvRights + Sponsors + Merch;
        public long Costs => Purses + WinBonuses + PerformanceBonuses + VenueRent + Production + Travel + Refunds;
        public long Profit => Income - Costs;
    }
}
