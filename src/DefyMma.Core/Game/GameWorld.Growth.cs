using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>
    /// Something big the promotion can buy once it has the money and the name: a one-off cost, then
    /// upkeep every week. Each can be built up in levels, each bigger and dearer than the last.
    /// </summary>
    public sealed class Facility
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        /// <summary>What each level does, one line per level.</summary>
        public string[] Levels { get; set; } = Array.Empty<string>();
        public int[] Cost { get; set; } = Array.Empty<int>();
        public int[] Weekly { get; set; } = Array.Empty<int>();
        public int[] MinReputation { get; set; } = Array.Empty<int>();
        public int MaxLevel => Cost.Length;

        public static readonly Facility[] All =
        {
            new Facility
            {
                Id = "media", Name = "Media house",
                Description = "Your own content team: fight-week shows, highlight reels and countdowns.",
                Levels = new[] { "Every card sells 8% more, and your winners gain a point of hype.", "Cards sell 16% more.", "Cards sell 24% more, and winners gain two points of hype." },
                Cost = new[] { 300_000, 800_000, 2_000_000 }, Weekly = new[] { 3_000, 6_000, 12_000 }, MinReputation = new[] { 35, 50, 65 },
            },
            new Facility
            {
                Id = "institute", Name = "Performance institute",
                Description = "Strength coaches, physios and sports science for the whole roster.",
                Levels = new[] { "Everyone trains better, and 15% fewer camp injuries.", "Training gets better again, 30% fewer injuries.", "Elite: the best training in the sport, 45% fewer injuries." },
                Cost = new[] { 650_000, 1_600_000, 4_000_000 }, Weekly = new[] { 6_000, 12_000, 24_000 }, MinReputation = new[] { 42, 55, 70 },
            },
            new Facility
            {
                Id = "global", Name = "International offices",
                Description = "Offices abroad, so you can take shows on the road.",
                Levels = new[] { "Away shows cost a third less to stage and draw 10% better. Rival cards on your night bite a quarter less.", "Away shows cost two thirds less and draw 20% better. Rival cards bite half as much." },
                Cost = new[] { 1_200_000, 3_000_000 }, Weekly = new[] { 9_000, 18_000 }, MinReputation = new[] { 50, 65 },
            },
            new Facility
            {
                Id = "arena", Name = "Your own arena",
                Description = "A home arena: no rent, cheap production, and home crowds that turn out for you.",
                Levels = new[] { "A 10,000-seat arena in your home city.", "Expanded to 20,000 seats." },
                Cost = new[] { 5_000_000, 12_000_000 }, Weekly = new[] { 20_000, 40_000 }, MinReputation = new[] { 62, 75 },
            },
        };
    }

    /// <summary>A rival raid: a bigger promotion offering to buy one of your fighters out of their contract.</summary>
    public sealed class RivalMove
    {
        public int Week { get; set; }
        public string PromotionId { get; set; } = "";
        public string Text { get; set; } = "";
    }

    /// <summary>
    /// Growing the promotion: the front office that grows with your name, facilities to buy, marketing
    /// budgets for each card, and the rival promotion that has noticed you and fights back.
    /// </summary>
    public sealed partial class GameWorld
    {
        /// <summary>Facilities built, by id, with their level (1 and up).</summary>
        public Dictionary<string, int> Facilities { get; } = new Dictionary<string, int>();
        public int Level(string facilityId) => Facilities.TryGetValue(facilityId, out var l) ? l : 0;
        public bool Owns(string facilityId) => Level(facilityId) > 0;
        public int FacilityUpkeep => Facility.All.Sum(x => Level(x.Id) > 0 ? x.Weekly[Level(x.Id) - 1] : 0);

        /// <summary>Staff a bigger promotion has to carry: matchmakers, lawyers, marketing, a production crew. Grows with reputation.</summary>
        public int FrontOffice => Player.Reputation <= 35 ? 0 : (int)Math.Round((Player.Reputation - 35) * (Player.Reputation - 35) * 12 / 50.0) * 50;

        /// <summary>Builds a facility, or takes it up a level.</summary>
        public string? BuildFacility(string id)
        {
            var f = Facility.All.FirstOrDefault(x => x.Id == id);
            if (f == null) return "No such facility.";
            int next = Level(id);
            if (next >= f.MaxLevel) return $"The {f.Name.ToLowerInvariant()} is as big as it gets.";
            if (Player.Reputation < f.MinReputation[next]) return $"Nobody takes a promotion your size seriously enough for that yet. It needs reputation {f.MinReputation[next]}.";
            if (Player.Money < f.Cost[next]) return $"That costs ${f.Cost[next]:N0}. You have ${Player.Money:N0}.";
            Player.Money -= f.Cost[next];
            Facilities[id] = next + 1;
            Say($"BUILT: {f.Name}{(next > 0 ? $", level {next + 1}" : "")}, for ${f.Cost[next]:N0}. {f.Levels[next]} It costs ${f.Weekly[next]:N0} a week to run.", true);
            return null;
        }

        // ------------------------------------------------------------------ marketing

        /// <summary>Marketing budgets you can put behind a card.</summary>
        public static readonly int[] MarketingLevels = { 0, 10_000, 25_000, 50_000, 100_000, 250_000, 500_000 };

        public string? SetMarketing(FightNight e, int spend)
        {
            if (Editable(e) is string err) return err;
            if (!MarketingLevels.Contains(spend)) return "Pick one of the marketing budgets.";
            if (e.Week - Week < MinWeeksToSell) return "Too late to start a campaign.";
            e.Marketing = spend;
            return null;
        }

        /// <summary>How much more a card sells for its marketing and your media house. Money spent has diminishing returns, scaled to your size.</summary>
        public double Buzz(FightNight e)
        {
            var p = PromotionById(e.PromotionId);
            if (!p.IsPlayer) return 1;
            double scale = 15_000 + p.Reputation * p.Reputation * 30.0;
            double k = 1 + 0.3 * (1 - Math.Exp(-e.Marketing / scale));
            k *= 1 + 0.08 * Level("media");
            return k;
        }

        // ------------------------------------------------------------------ the rival who has noticed you

        /// <summary>The big promotion just above you, watching you come. Null until you're close enough to matter.</summary>
        public string NemesisId { get; private set; } = "";
        public Promotion? Nemesis => NemesisId == "" ? null : PromotionById(NemesisId);
        public List<RivalMove> RivalMoves { get; } = new List<RivalMove>();
        private int _nextRaid = 20;
        private readonly Dictionary<string, int> _raided = new Dictionary<string, int>();
        private readonly HashSet<string> _passed = new HashSet<string>();

        private void RivalMove(Promotion p, string text, bool important = true)
        {
            RivalMoves.Add(new RivalMove { Week = Week, PromotionId = p.Id, Text = text });
            if (RivalMoves.Count > 40) RivalMoves.RemoveAt(0);
            Say(text, important);
        }

        private void GrowthWeek()
        {
            if (Week % 4 == 0) PickNemesis();
            PassedRivals();
            RaidWeek();
            TvUpgradeWeek();
        }

        /// <summary>The major promotion closest above you (within 15 reputation) treats you as the threat. Pass them all and the giant does.</summary>
        private void PickNemesis()
        {
            if (Player.EventsHeld < 3) return;
            var majors = Promotions.Where(p => !p.IsPlayer && !p.Feeder).ToList();
            var above = majors.Where(p => p.Reputation >= Player.Reputation && p.Reputation - Player.Reputation <= 15).OrderBy(p => p.Reputation).FirstOrDefault();
            if (above == null && majors.All(p => p.Reputation < Player.Reputation)) above = majors.OrderByDescending(p => p.Reputation).First();
            if (above == null || above.Id == NemesisId) return;
            NemesisId = above.Id;
            RivalMove(above, $"RIVALRY: {above.Name} has noticed you. Expect them to book against your cards, bid on your free agents and come for your best fighters.");
        }

        private void PassedRivals()
        {
            foreach (var p in Promotions.Where(p => !p.IsPlayer && !p.Feeder && !_passed.Contains(p.Id) && p.StartReputation > 30))
            {
                if (Player.Reputation <= p.Reputation) continue;
                _passed.Add(p.Id);
                Say($"PASSED: {Player.Name} is now bigger than {p.Name} ({Player.Reputation} to {p.Reputation}).", true);
            }
        }

        /// <summary>Every couple of months the rival tries to buy one of your best fighters out of their deal.</summary>
        private void RaidWeek()
        {
            var n = Nemesis;
            if (n == null || Week < _nextRaid || OpenDecisions.Any(d => d.Kind == "Raid")) return;
            _nextRaid = Week + _rng.Range(14, 21);
            var target = Roster(Player)
                .Where(f => ContractOf(f.Id)!.FightsLeft >= 1 && f.Hype >= 30 && !f.Retired && (!_raided.TryGetValue(f.Id, out var w) || Week - w >= 30))
                .OrderByDescending(f => f.Hype + (IsChampion(f) ? 15 : 0) + Legacy(f).Score / 5.0).FirstOrDefault();
            if (target == null) return;
            _raided[target.Id] = Week;
            var c = ContractOf(target.Id)!;
            bool champ = IsChampion(target);
            int price = Agents.RoundMoney(((c.ShowPurse + c.WinBonus * 0.5) * c.FightsLeft * 1.6 + target.Hype * target.Hype * 40) * (champ ? 1.5 : 1));
            var f = target;
            Decide(new Decision
            {
                Kind = "Raid", Big = true, Title = $"{n.Name} wants to buy {f.FullName}", FighterIds = { f.Id }, ExpiresWeek = Week + 3,
                Text = $"{n.Name} offers ${price:N0} to buy out {f.LastName}'s contract ({c.FightsLeft} fight{(c.FightsLeft == 1 ? "" : "s")} left{(champ ? ", and your belt goes vacant" : "")}). " +
                       (f.Has(Trait.Mercenary) ? $"{f.LastName} is a mercenary and knows about the offer." : f.Has(Trait.Loyal) ? $"{f.LastName} is loyal and would rather stay." : $"{f.LastName}'s camp has heard about it."),
                Options = { $"Sell for ${price:N0}", "Not for sale" }, Default = 1,
                Apply = o =>
                {
                    var con = ContractOf(f.Id);
                    if (con == null || con.PromotionId != Player.Id) return $"{f.LastName} isn't yours to sell any more.";
                    if (o == 0)
                    {
                        Player.Money += price;
                        LeaveFor(f, n);
                        SignAtAsking(f, n);
                        foreach (var (friend, _) in Friends(f).Where(x => EmployerOf(x.f)?.IsPlayer == true))
                            Remember(friend, MemoryKind.Snub, $"selling their friend {f.FullName} to {n.Short}", -4);
                        RivalMove(n, $"SOLD: {f.FullName} goes to {n.Name} for ${price:N0}.");
                        return $"{f.LastName} is now with {n.Name}. ${price:N0} is in the bank.";
                    }
                    if (f.Has(Trait.Mercenary) || f.Persona.Morale < 40)
                    {
                        ChangeMood(f, -8);
                        _tampered[f.Id] = n.Id;
                        return $"{f.LastName} stays, but they wanted that money. {n.Short} will be waiting when the deal ends.";
                    }
                    Remember(f, MemoryKind.Respect, "being told they're not for sale", f.Has(Trait.Loyal) ? 10 : 5);
                    return $"{f.LastName} isn't for sale, and they heard you say it.";
                },
            });
        }

        // ------------------------------------------------------------------ TV ladder

        /// <summary>How much further your fighters' fame can reach with your TV deal behind them.</summary>
        public int TvReach => Tv == null || Week > Tv.EndWeek ? 0 : Tv.Tier switch { 1 => 1, 2 => 3, _ => 6 };

        /// <summary>A bigger network will buy you out of a smaller deal once you clear its bar.</summary>
        private void TvUpgradeWeek()
        {
            if (Tv == null || Week % 4 != 2 || OpenDecisions.Any(d => d.Kind == "TvDeal")) return;
            int tier = TierReached(TvTiers, Proven());
            if (tier <= Tv.Tier) return;
            var deal = NewTvDeal(tier);
            var old = Tv;
            Decide(new Decision
            {
                Kind = "TvDeal", Title = $"{deal.Network} wants you off {old.Network}", ExpiresWeek = Week + 3,
                Text = $"{deal.Network}, {TvBlurb(tier)}, will buy you out of your {old.Network} deal and pay ${deal.PerEvent:N0} per event for a year (you get ${old.PerEvent:N0} now), if you hold at least {deal.MinEventsPerYear} events. Bigger TV makes your fighters bigger names.",
                Options = { "Move to the bigger network", "Stay where you are" }, Default = 0,
                Apply = o =>
                {
                    if (o == 1) return $"You stay with {old.Network}. {deal.Network} will ask again.";
                    deal.StartWeek = Week; deal.EndWeek = Week + 52;
                    Tv = deal;
                    Say($"TV DEAL: {deal.Network}, ${deal.PerEvent:N0} per event for a year.", true);
                    return $"You move to {deal.Network} at ${deal.PerEvent:N0} per event.";
                },
            });
        }

        private TvDeal NewTvDeal(int tier) => new TvDeal
        {
            Tier = tier,
            Network = TvNetworkName(tier),
            PerEvent = Agents.RoundMoney(tier == 3 ? 300_000 + Player.Reputation * 3_500 : tier == 2 ? 70_000 + Player.Reputation * 1_300 : 12_000 + Player.Reputation * 500),
            MinEventsPerYear = tier == 3 ? 10 : tier == 2 ? 8 : 6,
        };

        public static string TvNetworkName(int tier) => tier == 3 ? "Horizon+" : tier == 2 ? "FightNation" : "Coastline Sports";
        private static string TvBlurb(int tier) => tier == 3 ? "the global streamer" : tier == 2 ? "a national sports network" : "a regional network";
    }
}
