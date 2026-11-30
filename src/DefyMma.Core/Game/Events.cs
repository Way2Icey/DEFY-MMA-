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
        /// <summary>Above 0: only a promotion that has built its arena to this level can book it.</summary>
        public int OwnedLevel { get; set; }

        public static readonly Venue[] All =
        {
            new Venue { Name = "Community hall", Capacity = 1_500, Rent = 1_500, Production = 2_500, MinReputation = 0, TravelPerFighter = 500 },
            new Venue { Name = "Theater", Capacity = 4_000, Rent = 35_000, Production = 40_000, MinReputation = 30, TravelPerFighter = 1_500 },
            new Venue { Name = "Arena", Capacity = 14_000, Rent = 160_000, Production = 150_000, MinReputation = 55, TravelPerFighter = 3_000 },
            new Venue { Name = "Stadium", Capacity = 45_000, Rent = 650_000, Production = 450_000, MinReputation = 80, TravelPerFighter = 5_000 },
            new Venue { Name = "Your arena", Capacity = 10_000, Rent = 0, Production = 60_000, MinReputation = 0, TravelPerFighter = 2_000, OwnedLevel = 1 },
            new Venue { Name = "Your arena, expanded", Capacity = 20_000, Rent = 0, Production = 110_000, MinReputation = 0, TravelPerFighter = 2_500, OwnedLevel = 2 },
        };
    }

    /// <summary>Where a bout sits on the card. The main card sells the event; prelims fill the broadcast.</summary>
    public enum CardSegment { MainCard, Prelims, EarlyPrelims }

    public sealed class Bout
    {
        /// <summary>The drama read of a finished fight, kept so it isn't re-read every time.</summary>
        internal DefyMma.Core.Fight.Drama? DramaCache { get; set; }
        internal int DramaCacheLog { get; set; } = -1;

        public string AId { get; set; } = "";
        public string BId { get; set; } = "";
        public WeightClass WeightClass { get; set; }
        public bool TitleFight { get; set; }
        /// <summary>Set when a fighter's camp held out for more money and is still waiting on an answer.</summary>
        internal bool HoldoutAsked { get; set; }
        /// <summary>An interim title fight: the champion is out, and the winner holds the interim belt until they meet.</summary>
        public bool Interim { get; set; }
        /// <summary>Title fights and main events go five rounds unless you set otherwise.</summary>
        public int Rounds => TitleFight || Interim ? 5 : RoundsOverride ?? (IsMainEvent ? 5 : 3);
        /// <summary>3 or 5, set by the matchmaker. Ignored for title fights.</summary>
        public int? RoundsOverride { get; set; }
        public bool IsMainEvent { get; set; }
        public CardSegment Segment { get; set; } = CardSegment.MainCard;
        /// <summary>Extra show money on top of each fighter's contract, from bout talks or set by you.</summary>
        public int ExtraA { get; set; }
        public int ExtraB { get; set; }
        /// <summary>Camp game plans and corner strategies, set for your fighters.</summary>
        public PlanStyle PlanA { get; set; }
        public PlanStyle PlanB { get; set; }
        public CornerStrategy CornerA { get; set; }
        public CornerStrategy CornerB { get; set; }
        /// <summary>Extra win bonus on top of each fighter's contract.</summary>
        public int ExtraWinA { get; set; }
        public int ExtraWinB { get; set; }
        // Filled in when the event runs.
        public FightResult? Result { get; set; }
        public bool Cancelled { get; set; }
        public string CancelReason { get; set; } = "";
        public List<FightEvent> Log { get; set; } = new List<FightEvent>();
        /// <summary>Per-round stats for each corner, for the breakdown of why the fight went the way it did.</summary>
        public List<FightStats> RoundsA { get; set; } = new List<FightStats>();
        public List<FightStats> RoundsB { get; set; } = new List<FightStats>();
        /// <summary>How each fighter showed up on the night, and why.</summary>
        /// <summary>The weigh-in the day before, once it has happened.</summary>
        public WeighIn? WeighA { get; set; }
        public WeighIn? WeighB { get; set; }
        /// <summary>Sold as a title fight, but someone missed weight. Tickets were already sold on it.</summary>
        public bool AdvertisedTitle { get; set; }
        public FightMind? MindA { get; set; }
        public FightMind? MindB { get; set; }
    }

    public sealed class FightNight
    {
        /// <summary>Unique within a game.</summary>
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string PromotionId { get; set; } = "";
        public int Week { get; set; }
        public Venue Venue { get; set; } = Venue.All[0];
        public int TicketPrice { get; set; } = 40;
        public bool Ppv { get; set; }
        public int PpvPrice { get; set; } = 50;
        /// <summary>Money put behind selling the card: ads, a countdown show, a press tour.</summary>
        public int Marketing { get; set; }
        /// <summary>Paid to each fighter in the Fight of the Night.</summary>
        public int FotnBonus { get; set; }
        /// <summary>Paid to each Performance of the Night winner.</summary>
        public int PotnBonus { get; set; }
        /// <summary>How many Performance of the Night awards to hand out, 0 to 4.</summary>
        public int PotnCount { get; set; } = 1;
        /// <summary>Fight of the Night picked by the promoter after watching: a bout index, -1 for none, null to let the night decide.</summary>
        public int? ChosenFotn { get; set; }
        /// <summary>How many times this card has been pushed back for being too thin.</summary>
        public int Postponed { get; set; }
        internal bool ShortCardAsked { get; set; }
        internal bool StingyNoted { get; set; }
        /// <summary>Performance of the Night bouts picked by the promoter after watching, or null to let the night decide.</summary>
        public List<int>? ChosenPotn { get; set; }
        /// <summary>Where the event is held. Empty means the promotion's home region.</summary>
        public string RegionId { get; set; } = "";
        /// <summary>Top of the card first: main card, then prelims, then early prelims.</summary>
        public List<Bout> Bouts { get; set; } = new List<Bout>();
        public bool Done { get; set; }
        public Finances? Finances { get; set; }
        /// <summary>Fight-week injuries have been rolled (a week out for the player's cards, so there's time to react).</summary>
        public bool FightWeekChecked { get; set; }
        /// <summary>Week the card was booked; tickets go on sale then.</summary>
        public int BookedWeek { get; set; } = -1;
        /// <summary>Tickets already sold, each at the price it was on the week it sold.</summary>
        public int TicketsSold { get; set; }
        /// <summary>Money already taken for those tickets.</summary>
        public long PresaleGate { get; set; }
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
        public long Medicals { get; set; }
        public long Sanctioning { get; set; }
        public long Marketing { get; set; }

        public long Income => Gate + PpvRevenue + TvRights + Sponsors + Merch;
        /// <summary>The main event stars' cut of pay-per-view money.</summary>
        public long PpvPoints { get; set; }
        public long Costs => Purses + WinBonuses + PerformanceBonuses + PpvPoints + VenueRent + Production + Travel + Refunds + Medicals + Sanctioning + Marketing;
        public long Profit => Income - Costs;
    }
}
