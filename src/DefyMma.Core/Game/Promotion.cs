using System.Collections.Generic;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    public enum Promise
    {
        None,
        /// <summary>"You'll fight for a belt before you're 25."</summary>
        TitleShotBy25,
        /// <summary>"You'll headline a card before you're 23."</summary>
        MainEventBy23,
    }

    public sealed class Promotion
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string HomeRegionId { get; set; } = "";
        /// <summary>0 to 100. Kids want to sign with promotions they've heard of.</summary>
        public int Reputation { get; set; } = 30;
        /// <summary>Rivals only: reputation as a fraction, so small moves add up, and where they started.</summary>
        public double ReputationExact { get; set; }
        public int StartReputation { get; set; }
        /// <summary>Rivals only: the usual quality of their main cards, a slow running average.</summary>
        public double BaseQuality { get; set; }
        public long Money { get; set; }
        public bool IsPlayer { get; set; }
        /// <summary>A small regional league: runs little cards, develops fighters, and loses its best to bigger promotions.</summary>
        public bool Feeder { get; set; }
        /// <summary>AI only: how well their scouts read talent, 0 to 1.</summary>
        public double ScoutingQuality { get; set; } = 0.5;
        /// <summary>AI only: how many prospects they'll carry.</summary>
        public int ProspectCap { get; set; } = 12;
        public List<DevelopmentDeal> Deals { get; set; } = new List<DevelopmentDeal>();
        public List<Contract> Contracts { get; set; } = new List<Contract>();
        /// <summary>Belt holders by division. Missing means vacant.</summary>
        public Dictionary<WeightClass, string> Champions { get; set; } = new Dictionary<WeightClass, string>();
        /// <summary>Interim champions, crowned while the real champion is busy or out.</summary>
        public Dictionary<WeightClass, string> InterimChampions { get; set; } = new Dictionary<WeightClass, string>();
        /// <summary>
        /// How much more agents ask because they know this promotion is making money: 1.0 for a small show,
        /// up to 1.8 for one whose recent cards each bring in $4.75M or more. Fighters want a cut of the boom.
        /// </summary>
        public double PayScale { get; set; } = 1.0;
        public int EventsHeld { get; set; }
        /// <summary>Divisions whose title belt this promotion owns. Bought once from the sanctioning body.</summary>
        public HashSet<WeightClass> Belts { get; set; } = new HashSet<WeightClass>();
        /// <summary>Short name for tables, like "MFC".</summary>
        public string Short { get; set; } = "";
        /// <summary>One line on who they are.</summary>
        public string Tagline { get; set; } = "";
        /// <summary>AI only: fighters they like to carry per division.</summary>
        public int RosterTarget { get; set; } = 5;
        /// <summary>AI only: how much they pay relative to an agent's asking price.</summary>
        public double Spend { get; set; } = 1.0;
        /// <summary>AI only: chance they move to keep a good fighter whose deal is ending.</summary>
        public double KeepRate { get; set; } = 0.7;
        /// <summary>AI only: weeks between their cards.</summary>
        public int EventGapMin { get; set; } = 4;
        public int EventGapMax { get; set; } = 6;
        /// <summary>AI only: week of their next event.</summary>
        public int NextEventWeek { get; set; }
        /// <summary>Prospects who aged out of camp under contract. Pro careers start in milestone 4.</summary>
        public List<Fighter> Graduates { get; set; } = new List<Fighter>();
    }

    /// <summary>
    /// A deal with a kid too young for a pro contract: you pay a weekly stipend and their camp
    /// costs, and they owe you first rights when they turn pro.
    /// </summary>
    public sealed class DevelopmentDeal
    {
        public string FighterId { get; set; } = "";
        public string PromotionId { get; set; } = "";
        public int WeeklyStipend { get; set; }
        public string CampId { get; set; } = "";
        public Promise Promise { get; set; }
        public int SignedWeek { get; set; }
    }

    public sealed class Offer
    {
        public string PromotionId { get; set; } = "";
        public string FighterId { get; set; } = "";
        public int WeeklyStipend { get; set; }
        /// <summary>Move the kid to this camp, or null to leave them where they are.</summary>
        public string? MoveToCampId { get; set; }
        public Promise Promise { get; set; }
        public int MadeWeek { get; set; }
    }
}
