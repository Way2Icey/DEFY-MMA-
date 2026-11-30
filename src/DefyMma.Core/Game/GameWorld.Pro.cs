using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>
    /// The pro side of the world: contracts, rankings and belts, rivalries, and fight nights with
    /// real money in and out.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int MinWeeksBetweenFights = 5;
        /// <summary>How far past the promotion's hype ceiling a fighter can run, briefly, after a big night.</summary>
        public const int HypeOvershoot = 6;
        public const int ContractGraceWeeks = 6;

        /// <summary>Rivalry heat between two fighters, 0 to 100. Heat sells tickets.</summary>
        public Dictionary<string, double> Heat { get; } = new Dictionary<string, double>();
        public List<FightNight> Events { get; } = new List<FightNight>();
        public FightNight? LastPlayerEvent => Events.LastOrDefault(e => e.PromotionId == Player.Id && e.Done);
        public IEnumerable<FightNight> Upcoming => Events.Where(e => e.PromotionId == Player.Id && !e.Done);

        private static string PairKey(string a, string b) => string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;

        public double HeatBetween(Fighter a, Fighter b) => Heat.TryGetValue(PairKey(a.Id, b.Id), out var h) ? h : 0;

        public void AddHeat(Fighter a, Fighter b, double amount)
        {
            var k = PairKey(a.Id, b.Id);
            // Hotheads hold on to it.
            if (amount > 0 && (a.Has(Trait.Hothead) || b.Has(Trait.Hothead))) amount *= 1.25;
            Heat[k] = Math.Min(100, (Heat.TryGetValue(k, out var h) ? h : 0) + amount);
        }

        // ------------------------------------------------------------------ setup

        private void InitPros(bool starterRoster)
        {
            // Room for the majors, the regional leagues and a healthy pool of free agents.
            const int perClass = 56;
            var buckets = Enum.GetValues(typeof(WeightClass)).Cast<WeightClass>().ToDictionary(c => c, c => new List<Fighter>());
            for (int guard = 0; guard < 20000 && buckets.Values.Any(b => b.Count < perClass); guard++)
            {
                var f = _gen.Generate(_rng.Range(21, 36));
                if (buckets[f.WeightClass].Count < perClass) buckets[f.WeightClass].Add(f);
            }

            var monarch = PromotionById("monarch");
            var zenith = PromotionById("zenith");
            var bastion = PromotionById("bastion");
            var guerreiro = PromotionById("guerreiro");
            foreach (var (wc, list) in buckets)
            {
                foreach (var f in list) TurnPro(f);
                var byOvr = list.OrderByDescending(f => f.Attributes.Overall).ToList();
                var pool = new List<Fighter>(byOvr);

                // The big promotion gets most of the elite; the others split the next tier.
                foreach (var f in byOvr.Take(13).OrderBy(_ => _rng.NextDouble()).Take(8).ToList()) { SignAtAsking(f, monarch); pool.Remove(f); }
                foreach (var f in pool.Take(11).OrderBy(_ => _rng.NextDouble()).Take(5).ToList()) { SignAtAsking(f, zenith); pool.Remove(f); }
                foreach (var f in pool.Take(10).OrderBy(_ => _rng.NextDouble()).Take(5).ToList()) { SignAtAsking(f, bastion); pool.Remove(f); }
                foreach (var f in pool.Take(10).OrderBy(_ => _rng.NextDouble()).Take(4).ToList()) { SignAtAsking(f, guerreiro); pool.Remove(f); }
                // The regional leagues get two each from the middle of what's left, locals first.
                foreach (var feeder in Promotions.Where(p => p.Feeder))
                    foreach (var f in pool.Skip(3).Take(20).OrderBy(f => (f.RegionId == feeder.HomeRegionId ? 0 : 1) + _rng.NextDouble()).Take(2).ToList()) { SignAtAsking(f, feeder); pool.Remove(f); }
                // Optionally start small: two mid-level fighters per division.
                // (The free agent middle is topped up after the draft, below.)
                if (starterRoster) foreach (var f in pool.Where(f => f.Attributes.Overall >= 45 && f.Attributes.Overall <= 62).OrderBy(_ => _rng.NextDouble()).Take(2).ToList())
                {
                    SignAtAsking(f, Player);
                    pool.Remove(f);
                }
            }

            TopUpFreeAgents(12, 12);

            foreach (var p in Promotions.Where(p => !p.IsPlayer))
            {
                if (!YearZero) foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
                {
                    var top = Rankings(p, wc).FirstOrDefault();
                    if (top != null) p.Champions[wc] = top.Id;
                }
                p.NextEventWeek = _rng.Range(2, 7);
            }
        }

        /// <summary>Free agents in the middle of the market: good enough to build a card around, cheap enough to afford.</summary>
        private bool MidTier(Fighter f) => f.Attributes.Overall >= 52 && f.Attributes.Overall <= 66;

        /// <summary>Keeps a few mid-level free agents in every division, so the market has a middle.</summary>
        private void TopUpFreeAgents(int target, int maxNew)
        {
            foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
            {
                int have = FreeAgents.Count(f => f.WeightClass == wc && MidTier(f));
                for (int added = 0, guard = 0; have < target && added < maxNew && guard < 400; guard++)
                {
                    var f = _gen.Generate(_rng.Range(23, 33));
                    if (f.WeightClass != wc || !MidTier(f)) continue;
                    // Journeymen with some miles on them, not unknowns.
                    f.Hype = Math.Min(f.Hype, 30);
                    TurnPro(f);
                    have++; added++;
                }
            }
        }

        /// <summary>The first week from now when the player's roster could fill a card of this many fights.</summary>
        public int ReadyWeek(int fights)
        {
            for (int w = Week + MinWeeksToSell; w < Week + 40; w++)
            {
                int pairs = Roster(Player).Where(f => Available(f, w) && ContractOf(f.Id)!.FightsLeft > 0 && !Upcoming.Any(o => o.Week > w - MinWeeksBetweenFights && o.Week < w + MinWeeksBetweenFights && o.Bouts.Any(b => b.AId == f.Id || b.BId == f.Id)))
                    .GroupBy(f => f.WeightClass).Sum(g => g.Count() / 2);
                if (pairs >= fights) return w;
            }
            return -1;
        }

        private void ShortCardCheck(FightNight e)
        {
            int live = e.Bouts.Count(b => !b.Cancelled);
            // One push-back per card: after that it runs with what it has.
            if (live >= MinSponsoredBouts || e.Bouts.Count == 0 || e.Postponed > 0) return;
            e.ShortCardAsked = true;
            Decide(new Decision
            {
                Kind = "ShortCard", Title = $"{e.Name} only has {live} fight{(live == 1 ? "" : "s")}",
                Text = $"Fight week, and the card is thin. Sponsors want at least {MinSponsoredBouts} fights and fans want more than that. Push it back three weeks to fill it, or run it as it is.",
                Options = { "Push it back three weeks", "Run it anyway" }, Default = 0,
                ExpiresWeek = e.Week,
                Apply = o =>
                {
                    if (o == 1 || e.Done) return "The card goes ahead as it is.";
                    Postpone(e, 3);
                    return $"{e.Name} moves to week {e.Week % 52 + 1}. Fill the card before then.";
                },
            });
        }

        private void Postpone(FightNight e, int weeks)
        {
            e.Week += weeks;
            e.Postponed++;
            e.FightWeekChecked = false;
            e.ShortCardAsked = false;
            foreach (var b in e.Bouts.Where(b => b.Cancelled).ToList()) e.Bouts.Remove(b);
        }

        private void EmptyCard(FightNight e)
        {
            if (e.Postponed < 2)
            {
                Postpone(e, 3);
                Say($"{e.Name} has no fights on it, so it won't run. It moves to week {e.Week % 52 + 1}. Book some fights.", true);
                return;
            }
            Events.Remove(e);
            Player.Reputation = Math.Max(0, Player.Reputation - 1);
            Say($"{e.Name} never got a card together and has been called off.", true);
        }

        /// <summary>Sets up a fighter's pro rating from their ability and record.</summary>
        private void TurnPro(Fighter f)
        {
            if (YearZero && Week == 0)
            {
                // Nobody has a history yet: a clean record, and only a little local fame.
                f.Record = new Record();
                f.Hype = (int)Math.Round(f.Hype * 0.35);
            }
            f.Elo = 1000 + f.Attributes.Overall * 10 + (f.Record.Wins - f.Record.Losses) * 6;
            if (!Pros.Contains(f)) Pros.Add(f);
            Touch();
            Personas.EnsureNickname(f);
            if (Week == 0) Personas.SeedHistory(f);
            else if (f.Persona.Timeline.Count == 0)
                Personas.Add(f, Week, MomentKind.Origin, $"Aged out of {f.Persona.HomeGym} at {f.Age} and turned pro{(f.Nickname != "" ? $" as \"{f.Nickname}\"" : "")}.");
        }

        private void SignAtAsking(Fighter f, Promotion p) =>
            SignContract(f, p, Agents.AskingShow(f, false, p.Reputation), Agents.AskingWin(f, false, p.Reputation), _rng.Range(3, 7));

        /// <summary>What a fighter thinks they are worth where they fight now (or to you, if they are a free agent).</summary>
        public int Ask(Fighter f) => Agents.AskingShow(f, IsChampion(f), (EmployerOf(f) ?? Player).Reputation);

        public Contract SignContract(Fighter f, Promotion p, int show, int win, int fights)
        {
            var before = EmployerOf(f);
            if ((Week > 0 || p.IsPlayer) && before != p)
            {
                f.Persona.Morale = Personas.Baseline(f) + 4;
                if (p.IsPlayer) JoinedPlayer(f);
                Personas.Add(f, Week, MomentKind.Signed, $"Signed with {p.Name}{(before != null ? $", leaving {before.Name}" : "")}.");
            }
            foreach (var other in Promotions) other.Contracts.RemoveAll(c => c.FighterId == f.Id);
            Touch();
            var c = new Contract { FighterId = f.Id, PromotionId = p.Id, ShowPurse = show, WinBonus = win, FightsLeft = fights, SignedWeek = Week };
            p.Contracts.Add(c);
            return c;
        }

        // ------------------------------------------------------------------ lookups

        // Lookups that run thousands of times a week are indexed; anything that changes who is signed,
        // who is a pro, or anyone's Elo calls Touch() so the indexes rebuild on next use.
        private Dictionary<string, Contract>? _contractIndex;
        private readonly Dictionary<WeightClass, List<Fighter>> _worldRankCache = new Dictionary<WeightClass, List<Fighter>>();
        private int _worldRankWeek = -1;

        internal void Touch() { _contractIndex = null; _worldRankCache.Clear(); }

        public Contract? ContractOf(string fighterId)
        {
            if (_contractIndex == null)
            {
                _contractIndex = new Dictionary<string, Contract>();
                foreach (var p in Promotions)
                    foreach (var c in p.Contracts)
                        if (!_contractIndex.ContainsKey(c.FighterId)) _contractIndex[c.FighterId] = c;
            }
            return _contractIndex.TryGetValue(fighterId, out var hit) ? hit : null;
        }

        public Promotion? EmployerOf(Fighter f)
        {
            var c = ContractOf(f.Id);
            return c == null ? null : PromotionById(c.PromotionId);
        }

        public IEnumerable<Fighter> Roster(Promotion p) => p.Contracts.Select(c => FighterById(c.FighterId)!);

        public List<Fighter> Rankings(Promotion p, WeightClass wc) =>
            Roster(p).Where(f => f.WeightClass == wc).OrderByDescending(RankScore).ToList();

        public bool IsChampion(Fighter f) => Promotions.Any(p => p.Champions.TryGetValue(f.WeightClass, out var id) && id == f.Id);

        public List<Fighter> FindPro(string query)
        {
            var exact = Pros.Where(f => f.Id.Equals(query, StringComparison.OrdinalIgnoreCase) || f.FullName.Equals(query, StringComparison.OrdinalIgnoreCase)).ToList();
            return exact.Count > 0 ? exact : Pros.Where(f => f.FullName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        public bool Available(Fighter f, int week) =>
            f.UnavailableUntilWeek <= week && (f.LastFightWeek < 0 || week - f.LastFightWeek >= MinWeeksBetweenFights);

        // ------------------------------------------------------------------ contracts

        /// <summary>A one-shot contract offer (no back-and-forth memory). See NegotiateContract for talks.</summary>
        public Negotiation OfferContract(Fighter f, int show, int win, int fights) => OfferContractCore(f, show, win, fights, -1);

        public string Release(Fighter f)
        {
            int n = Player.Contracts.RemoveAll(c => c.FighterId == f.Id);
            Touch();
            if (n > 0)
                foreach (var (friend, _) in Friends(f).Where(x => EmployerOf(x.f)?.IsPlayer == true))
                    Remember(friend, MemoryKind.Snub, $"releasing their friend {f.FullName}", friend.Has(Trait.Loyal) ? -8 : -4);
            foreach (var wc in Player.Champions.Where(x => x.Value == f.Id).Select(x => x.Key).ToList()) Player.Champions.Remove(wc);
            return n > 0 ? $"{f.FullName} has been released." : $"{f.FullName} isn't on your roster.";
        }

        // ------------------------------------------------------------------ booking

        public Venue[] VenuesAvailable => Venue.All.Where(v => VenueOpen(v)).ToArray();
        public bool VenueOpen(Venue v) => v.OwnedLevel > 0 ? Level("arena") >= v.OwnedLevel : v.MinReputation <= Player.Reputation;

        public FightNight NewEvent(int weeksOut, Venue venue, int ticketPrice, bool ppv, int ppvPrice = 50)
        {
            if (weeksOut < 2) throw new ArgumentException("Give it at least 2 weeks to sell tickets.");
            if (!VenueOpen(venue)) throw new ArgumentException(venue.OwnedLevel > 0 ? "You don't own an arena yet." : $"The {venue.Name} won't book a promotion with reputation under {venue.MinReputation}.");
            if (ppv && Player.Reputation < 45) throw new ArgumentException("No PPV distributor will carry you until your reputation reaches 45.");
            var e = new FightNight
            {
                Name = $"{Player.Name} {Player.EventsHeld + Upcoming.Count() + 1}",
                PromotionId = Player.Id,
                Week = Week + weeksOut,
                Venue = venue,
                TicketPrice = ticketPrice,
                Ppv = ppv,
                PpvPrice = ppvPrice,
                Id = ++_eventIds,
                FotnBonus = PerformanceBonus(Player),
                PotnBonus = PerformanceBonus(Player),
                BookedWeek = Week,
            };
            Events.Add(e);
            return e;
        }

        /// <summary>Adds a bout to a card. The first bout added is the main event. Returns an error, or null.</summary>
        public string? AddBout(FightNight e, Fighter a, Fighter b, bool title, CardSegment? segment = null)
        {
            var err = CheckBout(e, a, b, title);
            if (err != null) return err;
            // Unless told otherwise, fill the main card first, then the prelims.
            var seg = segment ?? (e.Bouts.Count(x => x.Segment == CardSegment.MainCard) < MaxMainCard ? CardSegment.MainCard : CardSegment.Prelims);
            e.Bouts.Add(new Bout { AId = a.Id, BId = b.Id, WeightClass = a.WeightClass, TitleFight = title, Segment = seg });
            if (title) e.Bouts.Last().Segment = CardSegment.MainCard;
            Reorder(e);
            return null;
        }

        /// <summary>Why a bout can't be booked, or null if it can.</summary>
        public string? CheckBout(FightNight e, Fighter a, Fighter b, bool title)
        {
            if (a == b) return "A fighter can't fight themselves.";
            if (e.Done) return "That event has already happened.";
            if (e.Bouts.Count >= MaxBouts) return $"The card is full: {MaxBouts} bouts.";
            foreach (var f in new[] { a, b })
            {
                var c = ContractOf(f.Id);
                if (c == null || c.PromotionId != e.PromotionId) return $"{f.FullName} isn't on your roster.";
                if (c.FightsLeft <= 0) return $"{f.FullName}'s contract is used up. Re-sign them first.";
                if (!Available(f, e.Week)) return $"{f.FullName} won't be cleared to fight by then.";
                if (e.Bouts.Any(x => x.AId == f.Id || x.BId == f.Id)) return $"{f.FullName} is already on this card.";
                if (Upcoming.Any(o => o != e && o.Bouts.Any(x => x.AId == f.Id || x.BId == f.Id))) return $"{f.FullName} is booked on another card.";
            }
            if (a.WeightClass != b.WeightClass) return $"{a.LastName} is a {a.WeightClass} and {b.LastName} is a {b.WeightClass}.";
            var p = PromotionById(e.PromotionId);
            if (title)
            {
                bool vacant = !p.Champions.ContainsKey(a.WeightClass);
                bool champIn = !vacant && (p.Champions[a.WeightClass] == a.Id || p.Champions[a.WeightClass] == b.Id);
                if (!vacant && !champIn) return "A title fight needs the champion in it.";
                if (!p.Belts.Contains(a.WeightClass)) return $"You don't own a {a.WeightClass} belt yet. Buy it from the {SanctioningShort} for ${BeltPrice(a.WeightClass):N0}.";
                if (vacant && Rankings(p, a.WeightClass).Count < 3) return "You need at least 3 fighters in a division to crown a champion.";
            }
            return null;
        }

        // ------------------------------------------------------------------ money

        /// <summary>How much a single bout sells, from hype, stakes and rivalry heat.</summary>
        public double BoutDraw(Fighter a, Fighter b, bool title)
        {
            double fa = a.Hype + LegacyDraw(a), fb = b.Hype + LegacyDraw(b);
            double hype = (fa + fb) / 2.0 + Math.Min(fa, fb) * 0.3;
            var p = EmployerOf(a);
            bool contenders = p != null && Rankings(p, a.WeightClass).Take(5).Contains(a) && Rankings(p, a.WeightClass).Take(5).Contains(b);
            double stakes = title ? TitleStakes(p, a.WeightClass) : contenders ? 1.2 : 1.0;
            return (hype + 3) * stakes * (1 + HeatBetween(a, b) / 100);
        }

        public double CardDraw(FightNight e) => CardDraw(e, false);

        /// <summary>Roughly what each bout on the card brings in: a share of the night's money by how much it sells.</summary>
        public List<long> BoutIncome(FightNight e, Finances f)
        {
            long income = f.Gate + f.TvRights + f.Merch + f.Sponsors + f.PpvRevenue;
            var draws = new List<double>();
            for (int i = 0; i < e.Bouts.Count; i++)
            {
                var b = e.Bouts[i];
                double weight = b.Segment == CardSegment.MainCard ? (i == 0 ? 1.0 : i == 1 ? 0.6 : 0.3) : b.Segment == CardSegment.Prelims ? 0.12 : 0.05;
                draws.Add(BoutDraw(FighterById(b.AId)!, FighterById(b.BId)!, b.TitleFight) * weight);
            }
            double total = draws.Sum(), n = Math.Max(1, e.Bouts.Count);
            // Every fight fills seats and broadcast time; the big ones sell the tickets.
            return draws.Select(d => (long)(income * (0.4 / n + (total > 0 ? 0.6 * d / total : 0.6 / n)))).ToList();
        }

        /// <summary>What the card sells. Advertised = as announced, including bouts that later fell off (tickets are sold in advance).</summary>
        public double CardDraw(FightNight e, bool advertised)
        {
            double total = 0;
            var live = e.Bouts.Where(b => advertised || !b.Cancelled).ToList();
            for (int i = 0; i < live.Count; i++)
            {
                double weight = live[i].Segment == CardSegment.MainCard ? (i == 0 ? 1.0 : i == 1 ? 0.6 : 0.3)
                              : live[i].Segment == CardSegment.Prelims ? 0.12 : 0.05;
                total += BoutDraw(FighterById(live[i].AId)!, FighterById(live[i].BId)!, live[i].TitleFight || (advertised && live[i].AdvertisedTitle)) * weight;
            }
            return total;
        }

        private double RepFactor(Promotion p) => 0.5 + p.Reputation / 100.0;

        /// <summary>A card needs this many fights that actually happen to earn its full TV fee.</summary>
        public const int FullCardBouts = 4;

        /// <summary>How fast ticket demand falls with price. A hot card holds its price better, but only so far.</summary>
        private static double TicketSensitivity(double draw) => 21 + Math.Min(draw, 140) * 0.3;

        /// <summary>Chance that a beats c, from the matchup: ability, styles, power, cardio and record.</summary>
        public double WinChance(Fighter a, Fighter c) => DefyMma.Core.Fight.Matchup.Chance(a, c);

        public long TvRightsPerEvent(Promotion p) => 20_000 + (long)p.Reputation * p.Reputation * 25;

        /// <summary>
        /// The box office for your upcoming cards: each week, sales catch up toward about 75% of the crowd the
        /// card would draw by fight night, at whatever the price is that week. Raising the price later doesn't
        /// re-charge fans who already bought, and cutting it doesn't refund them.
        /// </summary>
        private void SellTickets()
        {
            foreach (var e in Events.Where(x => !x.Done && x.PromotionId == Player.Id && x.Week > Week && x.Bouts.Count > 0).ToList())
            {
                int window = Math.Max(1, e.Week - (e.BookedWeek >= 0 ? e.BookedWeek : e.Week - 8));
                double elapsed = Math.Max(0, Math.Min(1, 1 - (e.Week - Week) / (double)window));
                var now = Money(e, 1.0, null, presaleOnly: true);
                int target = (int)(Math.Min(e.Venue.Capacity, now.Attendance) * 0.75 * elapsed);
                int sell = Math.Max(0, Math.Min(e.Venue.Capacity - e.TicketsSold, target - e.TicketsSold));
                e.TicketsSold += sell;
                e.PresaleGate += (long)sell * e.TicketPrice;
            }
        }

        /// <summary>Expected money for a card as booked: no injuries, average luck.</summary>
        public Finances Project(FightNight e) => Money(e, 1.0, null);

        private Finances Money(FightNight e, double luck, Func<Bout, int>? winnerOf, bool presaleOnly = false)
        {
            var p = PromotionById(e.PromotionId);
            var f = new Finances();
            double buzz = Buzz(e);
            double draw = CardDraw(e) * luck * buzz;
            var live = e.Bouts.Where(b => !b.Cancelled).ToList();
            // Tickets are sold on the card as announced. Bouts that fall off cost refunds, not the presale.
            double sold = CardDraw(e, true) * luck * buzz;

            double market = Competition(e) * RegionDraw(e) * (e.Venue.OwnedLevel > 0 ? 1.1 : 1);
            // Nobody buys a ticket to an empty cage: the walk-up crowd scales with how many fights are on the card.
            double baseCrowd = 240 * Math.Min(6, e.Bouts.Count);
            // An unknown promotion can't charge big-show prices, however good the card: fans pay for the name too.
            double priceTolerance = Math.Min(1.0, 0.55 + p.Reputation / 100.0);
            double demand = (baseCrowd + sold * 80) * RepFactor(p) * market * Math.Exp(-e.TicketPrice / (TicketSensitivity(sold) * priceTolerance));
            if (p.IsPlayer && e.TicketsSold > 0 && !presaleOnly)
            {
                // Tickets already sold stay sold at what fans paid; only the rest go at tonight's price.
                int cap = e.Venue.Capacity;
                int presold = Math.Min(e.TicketsSold, cap);
                long presaleGate = e.TicketsSold > cap ? e.PresaleGate * cap / e.TicketsSold : e.PresaleGate;
                int walkUp = (int)Math.Max(0, Math.Min(cap - presold, demand - presold));
                f.Attendance = presold + walkUp;
                f.Gate = presaleGate + (long)walkUp * e.TicketPrice;
            }
            else
            {
                f.Attendance = (int)Math.Min(e.Venue.Capacity, demand);
                f.Gate = (long)f.Attendance * e.TicketPrice;
            }
            if (live.Count == 0) f.Refunds = f.Gate;
            else if (sold > 0 && draw < sold)
            {
                // Fans who came for the fights that fell off want their money back; losing the main event stings most.
                double lost = 1 - draw / sold;
                f.Refunds = (long)(f.Gate * lost * 0.6);
                if (e.Bouts.Count > 0 && e.Bouts[0].Cancelled) f.Refunds = Math.Max(f.Refunds, f.Gate / 6);
            }

            if (e.Ppv && live.Count > 0)
            {
                var main = live[0];
                double mainDraw = BoutDraw(FighterById(main.AId)!, FighterById(main.BId)!, main.TitleFight) * luck;
                // PPV is a star's game: buys follow the main event's draw squared, and a big name promotion sells far more.
                // Reach grows with reputation, slowly in the middle and fast at the top: a mid-size promotion shouldn't print money, a giant should.
                double repK = 0.0625 * Math.Pow(p.Reputation / 50.0, 3.5);
                // Fans only buy so many: each extra pay-per-view this promotion ran in the last 16 weeks wears the next one down.
                int recentPpv = Events.Count(x => x != e && x.Done && x.Ppv && x.PromotionId == p.Id && e.Week - x.Week < 16);
                double fatigue = Math.Pow(0.75, Math.Max(0, recentPpv - 1));
                f.PpvBuys = (long)((Math.Pow(mainDraw, 1.7) + draw * 5) * repK * 35 * (market < 1 ? 0.8 : 1) * Math.Exp(-(e.PpvPrice - 50) / 40.0) * fatigue);
                f.PpvRevenue = (long)(f.PpvBuys * e.PpvPrice * 0.5);
                // Stars in the main event take PPV points: up to 15% of the PPV money each, by how famous they are.
                foreach (var id in new[] { main.AId, main.BId })
                {
                    var star = FighterById(id)!;
                    // A real star wants a real share: up to 20% each, and up to 30% once the promotion is big.
                    double cap = 0.2 + 0.1 * Math.Max(0, Math.Min(1, (p.Reputation - 50) / 25.0));
                    double points = Math.Max(0, Math.Min(cap, (star.Hype + LegacyDraw(star) - 45) / 200.0));
                    f.PpvPoints += (long)(f.PpvRevenue * points);
                }
            }
            // Prelims fill broadcast hours: a little more TV and sponsor money for each. Broadcasters pay for a
            // full card: fewer than four fights that actually happen and the fee is cut pro rata; none, and it's zero.
            int prelims = Math.Min(6, live.Count(b => b.Segment != CardSegment.MainCard));
            double broadcast = Math.Min(1.0, live.Count / (double)FullCardBouts);
            long tv = (long)(TvMoney(p, draw) * broadcast);
            f.TvRights = tv + prelims * tv / 25;
            // Local ads and banners, plus whatever brand deals the promotion has signed.
            if (live.Count == 0) f.Sponsors = 0;
            // Walk-up banner money from local businesses only starts once local brands take you seriously.
            else f.Sponsors = p.IsPlayer ? (TierReached(SponsorTiers, Proven()) > 0 ? 1_000 + (long)(draw * 120) + prelims * 300 : 0) + SponsorMoney(e, f, false) : 5_000 + (long)(draw * 400) + prelims * 1_000;
            f.Merch = live.Count == 0 ? 0 : (long)((f.Attendance - f.Refunds / Math.Max(1, e.TicketPrice)) * 6L) + f.PpvBuys / 2;

            foreach (var b in live)
            {
                var ca = ContractOf(b.AId);
                var cb = ContractOf(b.BId);
                f.Purses += (ca?.ShowPurse ?? 0) + (cb?.ShowPurse ?? 0) + b.ExtraA + b.ExtraB;
                int winA = (ca?.WinBonus ?? 0) + b.ExtraWinA, winB = (cb?.WinBonus ?? 0) + b.ExtraWinB;
                int w = winnerOf == null ? -2 : winnerOf(b);
                if (w == -2)
                {
                    // Projection: weight each bonus by that fighter's chance of winning.
                    double pa = WinChance(FighterById(b.AId)!, FighterById(b.BId)!);
                    f.WinBonuses += (long)(winA * pa + winB * (1 - pa));
                }
                else if (w == 0) f.WinBonuses += winA;
                else if (w == 1) f.WinBonuses += winB;
            }
            // Night bonuses: Fight of the Night pays both fighters; each Performance of the Night pays one.
            if (live.Count >= 2)
            {
                if (winnerOf == null) f.PerformanceBonuses = e.FotnBonus * 2L + (long)e.PotnBonus * Math.Min(e.PotnCount, live.Count - 1);
                else f.PerformanceBonuses = NightBonusCost(e);
            }
            f.VenueRent = e.Venue.Rent;
            // International offices stage away shows for a third less.
            f.Production = (long)(e.Venue.Production * (p.IsPlayer && e.RegionId != "" ? 1 - Level("global") / 3.0 : 1));
            f.Marketing = e.Marketing;
            // Fighters from the event's region drive in; everyone else flies. Road shows cost more.
            string where = e.RegionId == "" ? p.HomeRegionId : e.RegionId;
            double flights = live.SelectMany(b => new[] { b.AId, b.BId }).Sum(id => FighterById(id)!.RegionId == where ? 0.25 : 1.0);
            f.Travel = (long)(flights * e.Venue.TravelPerFighter * (e.RegionId == "" ? 1 : p.IsPlayer && Owns("global") ? 1.0 : 1.5));
            // Commission medicals for every fighter, and the sanctioning fee: a flat rate plus 3% of title purses.
            f.Medicals = (long)live.Count * 2 * MedicalsPerFighter;
            long titlePurses = live.Where(b => b.TitleFight).Sum(b => (long)(ContractOf(b.AId)?.ShowPurse ?? 0) + (ContractOf(b.BId)?.ShowPurse ?? 0));
            // Small rooms pay a small flat fee.
            f.Sanctioning = live.Count == 0 ? 0 : (e.Venue.Capacity <= 2_000 ? 800 : 2_500) + titlePurses * 3 / 100;
            return f;
        }

        /// <summary>The default night bonus: small for a small show, big for a big one.</summary>
        public int PerformanceBonus(Promotion p) => Agents.RoundMoney(300 + p.Reputation * p.Reputation * 2.5);

        // ------------------------------------------------------------------ the pro week

        private void ProWeek()
        {
            SellTickets();
            foreach (var f in Pros)
            {
                var emp = EmployerOf(f);
                Development.AdvanceWeek(f, FocusOf(f), TrainingQuality(f), _rng);
            }
            foreach (var h in Heat.Keys.ToList()) Heat[h] *= 0.99;
            HypeCeilings();

            TrainingInjuries();
            if (Week % 13 == 0) RetirementChecks();
            PrestigeWeek();
            if (Week > 0 && Week % 52 == 0) BeltFees();
            InvestorWeek();
            TvWeek();
            SponsorWeek();
            RivalReactions();
            GrowthWeek();
            InboxWeek();
            PeopleWeek();
            FightWeekPress();
            foreach (var e in Upcoming.Where(x => !x.FightWeekChecked && x.Week - Week == 1).ToList()) FightWeekInjuries(e, true);
            foreach (var e in Upcoming.Where(x => x.PromotionId == Player.Id && !x.ShortCardAsked && x.Week - Week == 1).ToList()) ShortCardCheck(e);
            // A card with nothing on it never runs: it's pushed back, then called off.
            foreach (var e in Upcoming.Where(x => x.PromotionId == Player.Id && x.Week <= Week && x.Bouts.Count == 0).ToList()) EmptyCard(e);
            foreach (var e in Events.Where(x => !x.Done && x.Week <= Week).ToList()) RunEvent(e);

            // Rival promotions announce their cards two weeks out, so the press can cover them.
            foreach (var p in Promotions.Where(p => !p.IsPlayer))
                if (Week >= p.NextEventWeek - 2 && !Events.Any(x => !x.Done && x.PromotionId == p.Id))
                {
                    var e = AiCard(p, Math.Max(Week + 1, p.NextEventWeek));
                    p.NextEventWeek = e == null ? Week + 1 : e.Week + _rng.Range(p.EventGapMin, p.EventGapMax + 1);
                }

            Contracts();
            MovingUp();
            ReignsWeek();
            GoalsWeek();
        }

        /// <summary>How famous a fighter can get where they fight: a small promotion's stars only reach so many people.</summary>
        public double HypeCeiling(Fighter f)
        {
            var emp = EmployerOf(f);
            double baseCap = emp == null ? 60 : 40 + emp.Reputation * 0.6 + (emp.IsPlayer ? TvReach : 0);
            // A great career outgrows any audience.
            return baseCap + Math.Min(8, Math.Max(0, Legacy(f).Score - LegacyTiers[2].at) / 12.0);
        }

        /// <summary>Hype above what the promotion's audience supports fades a little each week.</summary>
        private void HypeCeilings()
        {
            foreach (var f in Pros)
            {
                int cap = (int)HypeCeiling(f);
                // Hype above what the audience supports fades fast, and never runs more than a little past it.
                if (f.Hype > cap) f.Hype = Math.Min(cap + HypeOvershoot, Math.Max(cap, f.Hype - Math.Max(1, (int)Math.Round((f.Hype - cap) * 0.25))));
            }
        }

        private void Contracts()
        {
            foreach (var p in Promotions)
                foreach (var c in p.Contracts.Where(c => c.FightsLeft <= 0 && c.ExpiresWeek == int.MaxValue).ToList())
                {
                    var f = FighterById(c.FighterId)!;
                    c.ExpiresWeek = Week + ContractGraceWeeks;
                    // Bitter fighters are already listening to other offers.
                    if (p.IsPlayer && f.Persona.Morale < 30) _unhappy.Add(f.Id);
                    if (p.IsPlayer)
                        Say($"{f.FullName}'s contract is up. You have {ContractGraceWeeks} weeks to re-sign them before they hit free agency. Their agent wants ${AskFor(f, PreferredLength(f)):N0} to show.", true);
                    OpenEndingDeal(f, p, c);
                }

            CloseMarket();
            foreach (var p in Promotions)
                foreach (var c in p.Contracts.Where(c => c.FightsLeft <= 0 && Week >= c.ExpiresWeek).ToList())
                    LeaveFor(FighterById(c.FighterId)!, null);

            OpenFreeAgents();
            if (Week % 4 == 0) TopUpFreeAgents(6, 1);

            // AI promotions fill holes from whoever is left in free agency.
            // Each rival checks one division a week and fills it if it's short, so rosters don't wither as people retire.
            foreach (var p in Promotions.Where(p => !p.IsPlayer))
            {
                if (!_rng.Chance(0.6)) continue;
                var wc = (WeightClass)_rng.Range(0, 8);
                if (Rankings(p, wc).Count >= p.RosterTarget) continue;
                var fa = FreeAgents.Where(f => f.WeightClass == wc && f.Age < (p.Feeder ? 30 : 36) && MarketFor(f) == null && !Referrals.Any(x => x.FighterId == f.Id))
                    .OrderByDescending(f => f.Attributes.Overall + Math.Max(0, 26 - f.Age) * (p.Feeder ? 1.5 : 0.6) + (f.RegionId == p.HomeRegionId && p.Feeder ? 4 : 0)).FirstOrDefault();
                if (fa != null && fa.Attributes.Overall >= (p.Feeder ? 40 : 46))
                {
                    SignAtAsking(fa, p);
                    if (fa.Hype >= 40) Say($"{p.Name} signed free agent {fa.FullName}.", false);
                }
            }
        }

        /// <summary>
        /// The big promotions shop in the regional leagues: now and then one buys out a feeder league's
        /// best fighter who is winning and would make their roster better.
        /// </summary>
        private void MovingUp()
        {
            if (Week % 3 != 0 || !_rng.Chance(0.5)) return;
            var majors = Promotions.Where(p => !p.IsPlayer && !p.Feeder).ToList();
            var feeders = Promotions.Where(p => p.Feeder).ToList();
            if (feeders.Count == 0) return;
            var from = feeders[_rng.Range(0, feeders.Count)];
            var best = Roster(from).Where(f => f.Fights.Count >= 2 && f.Fights.Skip(f.Fights.Count - 2).All(x => x.Result == "W") && f.Age < 33)
                .OrderByDescending(f => f.Attributes.Overall + f.Hype * 0.2).FirstOrDefault();
            if (best == null) return;
            var to = majors.Where(p => p.Reputation > from.Reputation + 10)
                .Where(p => { var r = Rankings(p, best.WeightClass); return r.Count < p.RosterTarget + 1 || r.Min(x => x.Attributes.Overall) < best.Attributes.Overall; })
                .OrderBy(_ => _rng.NextDouble()).FirstOrDefault();
            if (to == null) return;
            bool champ = from.Champions.ContainsValue(best.Id);
            LeaveFor(best, to);
            SignAtAsking(best, to);
            Say($"MOVING UP: {to.Name} buys {best.FullName} ({best.Record}{(champ ? ", the champion" : "")}) out of {from.Name}.", best.Hype >= 45 || champ);
        }

        private FightNight? AiCard(Promotion p, int week)
        {
            var e = new FightNight { Id = ++_eventIds, FotnBonus = PerformanceBonus(p), PotnBonus = PerformanceBonus(p), Name = $"{p.Name} {p.EventsHeld + 1}", PromotionId = p.Id, Week = week, Venue = Venue.All[Math.Min(3, p.Reputation / 30)], TicketPrice = 60 + p.Reputation, Ppv = p.Reputation >= 45 };
            Events.Add(e);
            var used = new HashSet<string>();
            var classes = Enum.GetValues(typeof(WeightClass)).Cast<WeightClass>().OrderBy(_ => _rng.NextDouble()).ToList();
            foreach (var wc in classes)
            {
                var avail = Rankings(p, wc).Where(f => Available(f, week) && !used.Contains(f.Id) && ContractOf(f.Id)!.FightsLeft > 0).ToList();
                if (avail.Count < 2) continue;
                p.Champions.TryGetValue(wc, out var champId);
                var champ = avail.FirstOrDefault(f => f.Id == champId);
                Fighter a, b;
                bool title = false;
                if (champId == null && avail.Count >= 2 && Rankings(p, wc).Count >= (p.Feeder ? 2 : 3) && e.Bouts.Count < 3)
                {
                    // Vacant belt: the top two available fight for it.
                    a = avail[0]; b = avail[1]; title = true;
                }
                else if (champ != null && e.Bouts.Count < 2 && _rng.Chance(0.6))
                {
                    // The top contender who hasn't just lost to the champ, unless there's a grudge to settle.
                    a = champ;
                    b = avail.FirstOrDefault(f => f != champ && !(f.Fights.LastOrDefault()?.OpponentId == champ.Id && f.Fights.Last().Result == "L" && HeatBetween(f, champ) < 30))
                        ?? avail.First(f => f != champ);
                    title = true;
                }
                else
                {
                    int i = _rng.Range(0, avail.Count - 1);
                    a = avail[i]; b = avail[i + 1];
                    if (champ == a || champ == b) continue;
                }
                used.Add(a.Id); used.Add(b.Id);
                e.Bouts.Add(new Bout { AId = a.Id, BId = b.Id, WeightClass = wc, TitleFight = title, Segment = e.Bouts.Count < 5 || title ? CardSegment.MainCard : CardSegment.Prelims });
                if (e.Bouts.Count >= 8) break;
            }
            if (e.Bouts.Count == 0) { Events.Remove(e); return null; }
            // Title fights headline.
            e.Bouts = e.Bouts.OrderByDescending(b => b.TitleFight).ToList();
            Reorder(e);
            return e;
        }

        // ------------------------------------------------------------------ fight night

        /// <summary>
        /// Camp injuries in the last week before a card. On the player's card a lost main event comes with a
        /// call to make: move the next fight up, or bring in a short-notice replacement.
        /// </summary>
        private void FightWeekInjuries(FightNight e, bool warn)
        {
            e.FightWeekChecked = true;
            foreach (var b in e.Bouts.ToList())
                foreach (var id in new[] { b.AId, b.BId })
                {
                    if (b.Cancelled || _hurtFighters.Contains(id)) continue;
                    var f = FighterById(id)!;
                    double risk = f.Has(Trait.InjuryProne) ? 0.06 : f.Has(Trait.Durable) ? 0.012 : 0.024;
                    if (!_rng.Chance(risk)) continue;
                    b.Cancelled = true;
                    b.CancelReason = $"{f.FullName} pulled out injured";
                    f.UnavailableUntilWeek = Week + _rng.Range(4, 13);
                    if (!warn) continue;
                    bool main = e.Bouts.IndexOf(b) == 0;
                    Say($"FIGHT WEEK: {f.FullName} is hurt and out of {(main ? "the main event of " : "")}{e.Name}.", true);
                    if (main) Decide(MainEventDecision(e, b, f));
                }
        }

        private Decision MainEventDecision(FightNight e, Bout b, Fighter hurt)
        {
            var other = FighterById(b.AId == hurt.Id ? b.BId : b.AId)!;
            var sub = Roster(Player).Where(x => x.WeightClass == b.WeightClass && x != hurt && x != other && Available(x, e.Week)
                                               && !Upcoming.Any(u => u.Bouts.Any(y => !y.Cancelled && (y.AId == x.Id || y.BId == x.Id))))
                .OrderByDescending(x => x.Elo).FirstOrDefault();
            var next = e.Bouts.Skip(1).FirstOrDefault(x => !x.Cancelled);
            var options = new List<string> { next == null ? "Run the card without it" : $"Move {FighterById(next.AId)!.LastName} vs {FighterById(next.BId)!.LastName} up to headline" };
            int extra = 0;
            if (sub != null)
            {
                extra = Agents.RoundMoney((ContractOf(sub.Id)?.ShowPurse ?? 0) * 0.5 + 1_000);
                options.Add($"Short notice: {sub.FullName} steps in (+${extra:N0})");
            }
            return new Decision
            {
                Kind = "MainEvent", Title = $"{e.Name} has lost its main event", FighterIds = { hurt.Id }, ExpiresWeek = e.Week,
                Text = $"{hurt.FullName} is out. Tickets were sold on that fight, so some fans will want refunds." +
                       (sub != null ? $" {sub.FullName} ({sub.Record}) is cleared and could take the fight with {other.LastName} on a week's notice." : " Nobody on your roster is cleared to step in."),
                Options = options, Default = 0,
                Apply = o =>
                {
                    if (e.Done || !e.Bouts.Contains(b)) return "Too late: the card has run.";
                    if (o == 1 && sub != null && Available(sub, e.Week))
                    {
                        if (b.AId == hurt.Id) { b.AId = sub.Id; b.ExtraA = extra; } else { b.BId = sub.Id; b.ExtraB = extra; }
                        b.Cancelled = false; b.CancelReason = "";
                        // A title can't change hands without the champion in the cage.
                        bool champOut = b.TitleFight && IsChampion(hurt);
                        if (champOut) b.TitleFight = false;
                        return $"{sub.LastName} takes the fight on short notice. The main event is saved{(champOut ? ", but with the champion out it's no longer for the belt" : "")}.";
                    }
                    // Move the lost fight to the bottom so the next one headlines.
                    e.Bouts.Remove(b); e.Bouts.Add(b);
                    Reorder(e);
                    return next == null ? "The card goes ahead without it." : $"{FighterById(next.AId)!.LastName} vs {FighterById(next.BId)!.LastName} is your new main event.";
                },
            };
        }

        private void RunEvent(FightNight e)
        {
            var p = PromotionById(e.PromotionId);
            e.Done = true;
            p.EventsHeld++;

            // Fight week: someone always gets hurt in camp. The player's cards rolled this a week out.
            if (!e.FightWeekChecked) FightWeekInjuries(e, false);
            foreach (var b in e.Bouts.Where(b => !b.Cancelled))
                foreach (var id in new[] { b.AId, b.BId })
                    if (_hurtFighters.Remove(id) && !b.Cancelled)
                    {
                        // The injury they fought through didn't hold up.
                        var f = FighterById(id)!;
                        b.Cancelled = true;
                        b.CancelReason = $"{f.FullName} pulled out injured";
                        f.UnavailableUntilWeek = Week + _rng.Range(4, 13);
                    }

            // The day before: everyone on the scale.
            WeighIns(e);

            var live = e.Bouts.Where(b => !b.Cancelled).ToList();
            foreach (var b in live)
            {
                var a = FighterById(b.AId)!;
                var c = FighterById(b.BId)!;
                if (p.IsPlayer)
                {
                    // The coaches draw up the plans and work the corners. A plan set by hand (older saves) stands.
                    if (b.PlanA == PlanStyle.Natural && b.CornerA == CornerStrategy.Adapt) b.PlanA = CoachPlan(a, c, e);
                    if (b.PlanB == PlanStyle.Natural && b.CornerB == CornerStrategy.Adapt) b.PlanB = CoachPlan(c, a, e);
                }
                var engine = new FightEngine(a, c, new FightOptions
                {
                    Seed = _rng.NextUInt(), Rounds = b.Rounds, TitleFight = b.TitleFight,
                    PlanA = BonusPlan(e, b, a, 0), PlanB = BonusPlan(e, b, c, 1),
                    CornerA = b.CornerA, CornerB = b.CornerB, CornerSkillA = CornerSkill(a), CornerSkillB = CornerSkill(c),
                    MindA = b.MindA = MindFor(a, c, e, b), MindB = b.MindB = MindFor(c, a, e, b),
                });
                if (p.IsPlayer)
                {
                    // Stamp gas, damage and position on every event so the live view can show them on replay.
                    while (!engine.IsOver)
                        foreach (var x in engine.Step()) engine.Stamp(x);
                    b.Result = engine.Result;
                }
                else b.Result = engine.RunToEnd();
                b.Log = engine.Log.ToList();
                b.RoundsA = engine.RoundStats(0).ToList();
                b.RoundsB = engine.RoundStats(1).ToList();
                AfterFight(p, e, b, a, c, engine);
            }

            Recap(p, e);
            e.Finances = Money(e, _rng.Range(0.9, 1.1), b => b.Result?.Winner ?? -1);
            if (p.IsPlayer)
            {
                // Agents read the books: the more each card brings in, the bigger the cut fighters want.
                var last = Events.Where(x => x != e && x.Done && x.PromotionId == p.Id && x.Finances != null).OrderBy(x => x.Week).ToList();
                last.Add(e);
                double avg = last.Skip(Math.Max(0, last.Count - 4)).Average(x => (double)x.Finances!.Income);
                p.PayScale = 1 + Math.Max(0, Math.Min(0.8, (avg - 750_000) / 5_000_000.0));
            }
            if (p.IsPlayer)
            {
                long projected = SponsorMoney(e, e.Finances, false);
                e.Finances.Sponsors += SponsorMoney(e, e.Finances, true) - projected;
                _regionsVisited.Add(e.RegionId == "" ? p.HomeRegionId : e.RegionId);
            }


            if (!p.IsPlayer) RivalReputation(p, e, live);
            if (p.IsPlayer)
            {
                p.Money += e.Finances.Profit;
                RepayDebt(e.Finances);
                UpdateReputation(p, e, live);
                Say($"{e.Name} is in the books: {e.Finances.Attendance:N0} fans, {(e.Ppv ? $"{e.Finances.PpvBuys:N0} PPV buys, " : "")}{(e.Finances.Profit >= 0 ? "profit" : "loss")} ${Math.Abs(e.Finances.Profit):N0}. Reputation now {p.Reputation}.", true);
                foreach (var b in e.Bouts.Where(b => b.Cancelled)) Say($"{e.Name}: {b.CancelReason}. Bout cancelled.", true);
            }
            else
            {
                var main = live.FirstOrDefault();
                if (main?.Result != null && main.TitleFight)
                {
                    var w = main.Result.Winner < 0 ? null : FighterById(main.Result.Winner == 0 ? main.AId : main.BId);
                    if (w != null) Say($"{e.Name}: {w.FullName} wins the {main.WeightClass} title fight by {main.Result.MethodText.ToLowerInvariant()}.", false);
                }
            }
        }

        private void AfterFight(Promotion p, FightNight e, Bout b, Fighter a, Fighter c, FightEngine engine)
        {
            var r = b.Result!;
            int rankA = RankNow(a), rankC = RankNow(c);
            bool wasChampA = p.Champions.TryGetValue(b.WeightClass, out var champBefore) && champBefore == a.Id;
            bool wasChampC = champBefore == c.Id;
            Development.RecordFight(a, c, r, 0, engine.HeadDamage(0), _rng, coach: TrainingQuality(a));
            Development.RecordFight(c, a, r, 1, engine.HeadDamage(1), _rng, coach: TrainingQuality(c));

            // Ratings.
            double expA = 1 / (1 + Math.Pow(10, (c.Elo - a.Elo) / 400));
            double scoreA = r.Winner == 0 ? 1 : r.Winner == 1 ? 0 : 0.5;
            double k = 40 * (r.IsFinish ? 1.25 : 1);
            a.Elo += k * (scoreA - expA);
            c.Elo -= k * (scoreA - expA);
            Touch();

            foreach (var (f, i) in new[] { (a, 0), (c, 1) })
            {
                f.LastFightWeek = Week;
                bool lost = r.Winner == 1 - i;
                f.UnavailableUntilWeek = Week + (lost && r.Method == FinishMethod.KO ? 9 : lost && r.Method == FinishMethod.TKO ? 6 : 3);
                var con = ContractOf(f.Id);
                if (con != null) con.FightsLeft--;
            }

            if (b.Interim && r.Winner >= 0)
            {
                var w = r.Winner == 0 ? a : c;
                p.InterimChampions[b.WeightClass] = w.Id;
                w.Hype = Math.Min(100, w.Hype + 6);
                if (p.IsPlayer) Say($"{w.FullName} is the interim {p.Name} {b.WeightClass} champion. The real belt is next.", true);
            }
            if (b.TitleFight)
            {
                a.TitleFights++; c.TitleFights++;
                p.InterimChampions.Remove(b.WeightClass); // a title fight settles who holds the belt
                if (r.Winner >= 0)
                {
                    var w = r.Winner == 0 ? a : c;
                    bool newChamp = !p.Champions.TryGetValue(b.WeightClass, out var old) || old != w.Id;
                    p.Champions[b.WeightClass] = w.Id;
                    TitleFightPrestige(p, b, a, c);
                    w.Hype = Math.Min(100, w.Hype + 10);
                    if (p.IsPlayer && newChamp) Say($"AND NEW: {w.FullName} is the {p.Name} {b.WeightClass} champion!", true);
                }
            }

            // Stories: close fights and upsets create demand for the rematch.
            if (r.Decision == DecisionType.Split || r.Decision == DecisionType.Majority || r.Method == FinishMethod.Draw)
            {
                AddHeat(a, c, 35);
                if (p.IsPlayer) Say($"Fans are calling it a robbery. {a.LastName} vs {c.LastName} 2 would sell.", true);
            }
            else if (r.IsFinish)
            {
                var loser = r.Winner == 0 ? c : a;
                if (loser.Hype >= 45) AddHeat(a, c, 15);
            }

            TellStories(p, e, b, a, c, expA, wasChampA, wasChampC);
            ProvingGround(b, a, c, rankA, rankC);
            LegacyAfterFight(p, e, b, a, c, wasChampA, wasChampC);
            PeopleAfterFight(p, e, b, a, c, expA, wasChampA, wasChampC);
            CoachCredit(a, r.Winner == 0, b.TitleFight);
            CoachCredit(c, r.Winner == 1, b.TitleFight);
        }

        /// <summary>Average overall of the fighters on the main card (top five bouts that happened), headliners weighted more.</summary>
        private double CardQuality(List<Bout> live)
        {
            var main = live.Where(b => b.Segment == CardSegment.MainCard).Take(5).ToList();
            if (main.Count == 0) main = live.Take(2).ToList();
            double sum = 0, weight = 0;
            for (int i = 0; i < main.Count; i++)
            {
                double w = i == 0 ? 2 : i == 1 ? 1.5 : 1;
                sum += w * (FighterById(main[i].AId)!.Attributes.Overall + FighterById(main[i].BId)!.Attributes.Overall) / 2.0;
                weight += w;
            }
            return sum / weight;
        }

        /// <summary>
        /// Rival promotions' names move too, slowly: toward where they started, adjusted for the quality of
        /// their cards against their usual level, and they lose ground when the player outgrows them.
        /// </summary>
        private void RivalReputation(Promotion p, FightNight e, List<Bout> live)
        {
            if (live.Count == 0) { p.ReputationExact -= 1; p.Reputation = (int)Math.Round(p.ReputationExact); return; }
            if (p.BaseQuality == 0) p.BaseQuality = CardQuality(live);
            p.BaseQuality = p.BaseQuality * 0.97 + CardQuality(live) * 0.03;
            double quality = CardQuality(live) - p.BaseQuality;
            double target = p.StartReputation + quality * 1.5 + (Roster(p).Count() - p.RosterTarget * 8) * 0.25;
            if (Player.Reputation > p.ReputationExact) target -= Math.Min(8, (Player.Reputation - p.ReputationExact) * 0.3);
            p.ReputationExact += (target - p.ReputationExact) * 0.05;
            p.ReputationExact = Math.Max(5, Math.Min(98, p.ReputationExact));
            p.Reputation = (int)Math.Round(p.ReputationExact);
        }

        private void UpdateReputation(Promotion p, FightNight e, List<Bout> live)
        {
            // An empty night hurts. If fighters were booked and fell out, the fans are less harsh.
            if (live.Count == 0) { p.Reputation = Math.Max(0, p.Reputation - (e.Bouts.Count > 0 ? 2 : 6)); return; }
            // The fights people paid for set your name: the main card counts, prelims are where prospects learn.
            double avgOvr = CardQuality(live);
            // Running regular, well-matched shows earns a new promotion some standing of its own.
            double target = Math.Max(5, Math.Min(100, (avgOvr - 42) * 2 + (p.IsPlayer ? Math.Min(8, p.EventsHeld * 0.4) : 0)));
            int finishes = live.Count(b => b.Result!.IsFinish);
            double change = (target - p.Reputation) * 0.12 + finishes * 0.4
                            + (e.Finances!.Attendance >= e.Venue.Capacity * 0.95 ? 1 : 0)
                            // A hot card helps, but a name is built on more than one big night.
                            + Math.Min(1.5, CardDraw(e) / 200)
                            - (e.Bouts[0].Cancelled ? 1 : 0)
                            - (e.Finances.Profit < -200_000 ? 1 : 0);
            p.Reputation = (int)Math.Max(0, Math.Min(100, Math.Round(p.Reputation + change)));
        }

        /// <summary>Fight of the night and performance of the night, for the report.</summary>
        public (Bout? fotn, Bout? potn) Awards(FightNight e)
        {
            var (fotn, potn) = AwardsAll(e);
            return (fotn, potn.FirstOrDefault());
        }

        /// <summary>What the night's bonuses cost with the awards as they stand.</summary>
        public long NightBonusCost(FightNight e)
        {
            var (fotn, potn) = AwardsAll(e);
            return (fotn != null ? e.FotnBonus * 2L : 0) + (long)e.PotnBonus * potn.Count;
        }

        /// <summary>
        /// The promoter hands out the night's bonuses after watching: one Fight of the Night (or none) and
        /// up to the event's number of Performance of the Night awards, which go to winners. The bill
        /// is settled against the bank. Returns an error, or null.
        /// </summary>
        public string? ChooseAwards(FightNight e, int fotn, List<int> potn)
        {
            var p = PromotionById(e.PromotionId);
            if (!p.IsPlayer || !e.Done || e.Finances == null) return "Pick bonuses after your own fight night.";
            if (Week > e.Week + 3) return "It's too late to change that night's bonuses.";
            bool Fought(int i) => i >= 0 && i < e.Bouts.Count && e.Bouts[i].Result != null;
            if (fotn != -1 && !Fought(fotn)) return "That bout never happened.";
            potn = potn.Distinct().ToList();
            if (potn.Count > e.PotnCount) return $"This card only has {e.PotnCount} Performance award{(e.PotnCount == 1 ? "" : "s")}.";
            foreach (var i in potn)
            {
                if (!Fought(i)) return "That bout never happened.";
                if (e.Bouts[i].Result!.Winner < 0) return "A Performance of the Night goes to a winner. That one was a draw.";
            }
            long before = e.Finances.PerformanceBonuses;
            e.ChosenFotn = fotn; e.ChosenPotn = potn;
            // Promising bonuses and then paying none is noticed in the locker room.
            if (fotn == -1 && potn.Count == 0 && (e.FotnBonus > 0 || e.PotnBonus > 0) && !e.StingyNoted && e.Bouts.Count(b => b.Result != null) >= 3)
            {
                e.StingyNoted = true;
                foreach (var b in e.Bouts.Where(b => b.Result != null))
                    foreach (var id in new[] { b.AId, b.BId }) { var f = FighterById(id); if (f != null && EmployerOf(f) == p) ChangeMood(f, -2); }
                Say($"No bonuses at all for {e.Name}. The fighters noticed.", true);
            }
            long after = NightBonusCost(e);
            e.Finances.PerformanceBonuses = after;
            p.Money -= after - before;
            return null;
        }

        /// <summary>Fight of the Night, and up to the event's number of Performance of the Night awards (finishes, fastest first).</summary>
        public (Bout? fotn, List<Bout> potn) AwardsAll(FightNight e)
        {
            var live = e.Bouts.Where(b => b.Result != null).ToList();
            if (e.ChosenFotn != null || e.ChosenPotn != null)
            {
                var cf = e.ChosenFotn is int fi && fi >= 0 && fi < e.Bouts.Count ? e.Bouts[fi] : null;
                var cp = (e.ChosenPotn ?? new List<int>()).Where(i => i >= 0 && i < e.Bouts.Count).Select(i => e.Bouts[i]).Where(b => b.Result != null).ToList();
                return (cf?.Result != null ? cf : null, cp);
            }
            var fotn = live.OrderByDescending(b =>
            {
                var t = b.Result!.Totals;
                return t[0].SigLanded + t[1].SigLanded + (t[0].Knockdowns + t[1].Knockdowns) * 20 + (t[0].SubAttempts + t[1].SubAttempts) * 5
                       + (b.Result.Decision == DecisionType.Split ? 15 : 0) + DramaOf(e, b).Excitement * 0.8;
            }).FirstOrDefault();
            var potn = live.Where(b => b.Result!.IsFinish && b != fotn)
                .OrderBy(b => (b.Result!.Round - 1) * 300 + b.Result.TimeInRound).Take(e.PotnCount).ToList();
            return (fotn, potn);
        }
    }
}
