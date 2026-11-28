using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    public enum SponsorCondition { None, BigCrowd, TitleFight, PayPerView }

    /// <summary>A brand sponsoring the promotion: money per event, sometimes with strings attached.</summary>
    public sealed class SponsorDeal
    {
        public int Id { get; set; }
        public string Brand { get; set; } = "";
        public string Category { get; set; } = "";
        public int PerEvent { get; set; }
        public int SigningBonus { get; set; }
        public int EventsLeft { get; set; }
        public SponsorCondition Condition { get; set; }
        /// <summary>Events that missed the condition. Two and they walk.</summary>
        public int Strikes { get; set; }
        public string ConditionText => Condition switch
        {
            SponsorCondition.BigCrowd => "the venue at least 70% full",
            SponsorCondition.TitleFight => "a title fight on the card",
            SponsorCondition.PayPerView => "the event on PPV",
            _ => "no conditions",
        };
    }

    /// <summary>A TV rights deal. Without one, events only stream for small money.</summary>
    public sealed class TvDeal
    {
        public string Network { get; set; } = "";
        public int PerEvent { get; set; }
        public int MinEventsPerYear { get; set; }
        public int StartWeek { get; set; }
        public int EndWeek { get; set; }
        public int Tier { get; set; }
    }

    /// <summary>A long-term goal for the promotion.</summary>
    public sealed class Goal
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string Reward { get; set; } = "";
        public bool Done { get; set; }
        public int DoneWeek { get; set; } = -1;
        internal Func<bool> Check { get; set; } = () => false;
        internal Action Grant { get; set; } = () => { };
    }

    /// <summary>
    /// The business side: running costs, sponsors, TV deals, the investor, the long-term goals, belt
    /// prestige, and rival promotions that react to what you do.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int OfficeOverhead = 1_000;
        public const int OverheadPerFighter = 100;
        public const int MedicalsPerFighter = 500;

        public List<SponsorDeal> SponsorDeals { get; } = new List<SponsorDeal>();
        public TvDeal? Tv { get; private set; }
        /// <summary>What you owe Rubio after a bailout. Half of each event's profit goes to paying it back.</summary>
        public long Debt { get; private set; }
        public bool Bankrupt { get; private set; }
        public List<Goal> Goals { get; } = new List<Goal>();
        /// <summary>Belt prestige per division, 0 to 100, for each promotion. Prestige sells title fights.</summary>
        public Dictionary<string, Dictionary<WeightClass, double>> BeltPrestige { get; } = new Dictionary<string, Dictionary<WeightClass, double>>();

        private bool _bailedOut;
        private int _weeksInRed;
        private int _sponsorIds;
        private int _nextSponsorOffer = 6;
        private readonly HashSet<int> _counterProgrammed = new HashSet<int>();
        private readonly Dictionary<string, string> _tampered = new Dictionary<string, string>();
        private readonly Dictionary<string, int> _tamperAsked = new Dictionary<string, int>();
        private readonly HashSet<string> _regionsVisited = new HashSet<string>();
        private readonly HashSet<string> _talkedTo = new HashSet<string>();

        public int Overhead => OfficeOverhead + Player.Contracts.Count * OverheadPerFighter;

        // ------------------------------------------------------------------ belt prestige

        public double Prestige(Promotion p, WeightClass wc) =>
            BeltPrestige.TryGetValue(p.Id, out var d) && d.TryGetValue(wc, out var v) ? v : 0;

        private void SetPrestige(Promotion p, WeightClass wc, double v)
        {
            if (!BeltPrestige.TryGetValue(p.Id, out var d)) BeltPrestige[p.Id] = d = new Dictionary<WeightClass, double>();
            d[wc] = Math.Max(0, Math.Min(100, v));
        }

        /// <summary>How much a title fight's stakes multiply its draw: 1.25 for a new belt, up to 1.75 for a legendary one.</summary>
        public double TitleStakes(Promotion? p, WeightClass wc) => p == null ? 1.6 : 1.25 + Prestige(p, wc) / 200;

        private void SeedPrestige()
        {
            foreach (var p in Promotions.Where(p => !p.IsPlayer))
                foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass))) SetPrestige(p, wc, p.Reputation * 0.8);
        }

        private void TitleFightPrestige(Promotion p, Bout b, Fighter a, Fighter c)
        {
            double quality = (a.Attributes.Overall + c.Attributes.Overall) / 2.0;
            double gain = 2 + Math.Max(0, quality - 50) / 6 + HeatBetween(a, c) / 20 + (b.Result?.IsFinish == true ? 1 : 0);
            SetPrestige(p, b.WeightClass, Prestige(p, b.WeightClass) + gain);
        }

        private void PrestigeWeek()
        {
            foreach (var p in Promotions)
                foreach (var wc in p.Belts)
                {
                    double v = Prestige(p, wc) * 0.997;
                    bool idle = !Events.Any(e => e.PromotionId == p.Id && e.Done && Week - e.Week < 26 && e.Bouts.Any(b => b.TitleFight && b.WeightClass == wc && b.Result != null));
                    if (idle && Week > 26) v -= 0.2;
                    SetPrestige(p, wc, v);
                }
        }

        /// <summary>Each year the sanctioning body bills 10% of each belt's price to keep it sanctioned.</summary>
        private void BeltFees()
        {
            if (Player.Belts.Count == 0) return;
            int fee = Player.Belts.Sum(wc => BeltPrice(wc) / 10);
            Player.Money -= fee;
            Say($"The {SanctioningShort} bills ${fee:N0} in yearly sanctioning fees for your {Player.Belts.Count} belt{(Player.Belts.Count == 1 ? "" : "s")}.", true);
        }

        // ------------------------------------------------------------------ TV

        /// <summary>TV money for one event: the deal's fee, or a little streaming money without one.</summary>
        private long TvMoney(Promotion p, double draw)
        {
            if (!p.IsPlayer) return TvRightsPerEvent(p);
            if (Tv != null && Week <= Tv.EndWeek) return Tv.PerEvent;
            return 5_000 + (long)(draw * 120);
        }

        private void TvWeek()
        {
            if (Tv != null && Week > Tv.EndWeek)
            {
                int held = Events.Count(e => e.PromotionId == Player.Id && e.Done && e.Week >= Tv.StartWeek && e.Week <= Tv.EndWeek);
                bool kept = held >= Tv.MinEventsPerYear;
                Say(kept ? $"Your deal with {Tv.Network} has run its year. Expect a new offer." : $"{Tv.Network} won't renew: you held {held} events, the deal needed {Tv.MinEventsPerYear}.", true);
                if (!kept) Player.Reputation = Math.Max(0, Player.Reputation - 2);
                Tv = null;
            }
            if (Tv != null || OpenDecisions.Any(d => d.Kind == "TvDeal")) return;
            int tier = Player.Reputation >= 75 && Player.EventsHeld >= 15 ? 3 : Player.Reputation >= 55 && Player.EventsHeld >= 8 ? 2 : Player.Reputation >= 25 && Player.EventsHeld >= 3 ? 1 : 0;
            if (tier == 0 || Week % 4 != 0) return;
            var deal = new TvDeal
            {
                Tier = tier,
                Network = tier == 3 ? "Horizon+" : tier == 2 ? "FightNation" : "Coastline Sports",
                PerEvent = Agents.RoundMoney(tier == 3 ? 350_000 + Player.Reputation * 4_000 : tier == 2 ? 100_000 + Player.Reputation * 1_500 : 20_000 + Player.Reputation * 700),
                MinEventsPerYear = tier == 3 ? 10 : tier == 2 ? 8 : 6,
            };
            Decide(new Decision
            {
                Kind = "TvDeal", Title = $"TV offer from {deal.Network}", ExpiresWeek = Week + 3,
                Text = $"{deal.Network}, {(tier == 3 ? "the global streamer" : tier == 2 ? "a national sports network" : "a regional network")}, will pay ${deal.PerEvent:N0} per event for a year, if you hold at least {deal.MinEventsPerYear} events. Miss that and they walk, and it hurts your name.",
                Options = { "Sign it", "Hold out for more", "Pass" }, Default = 2,
                Apply = o =>
                {
                    if (o == 2) return "You passed on the TV deal.";
                    if (o == 1)
                    {
                        if (!StoryRng("tv" + deal.Network).Chance(0.5)) return $"{deal.Network} walked away. They'll be back when you're bigger.";
                        deal.PerEvent = Agents.RoundMoney(deal.PerEvent * 1.15);
                    }
                    deal.StartWeek = Week; deal.EndWeek = Week + 52;
                    Tv = deal;
                    Say($"TV DEAL: {deal.Network}, ${deal.PerEvent:N0} per event for a year.", true);
                    return $"Signed with {deal.Network} at ${deal.PerEvent:N0} per event.";
                },
            });
        }

        // ------------------------------------------------------------------ sponsors

        private static readonly (string category, string[] brands)[] SponsorBrands =
        {
            ("Energy drink", new[] { "Volt Rush", "Cobra Energy", "Kinetic Fuel" }),
            ("Apparel", new[] { "Ironthread", "Southpaw Supply", "Grit & Grain" }),
            ("Sportsbook", new[] { "BetHaven", "LuckyLine", "Oddsmaker" }),
            ("Beer", new[] { "Northgate Lager", "Red Anvil Brewing" }),
            ("Trucks", new[] { "Ridgeback Trucks", "Atlas Motors" }),
            ("Phones", new[] { "Nimbus Mobile", "Pulse Wireless" }),
            ("Supplements", new[] { "Primal Fuel", "Apex Nutrition Co." }),
        };

        private void SponsorWeek()
        {
            if (Player.EventsHeld == 0 || Week < _nextSponsorOffer || OpenDecisions.Any(d => d.Kind == "Sponsor")) return;
            _nextSponsorOffer = Week + _rng.Range(4, 9);
            var open = SponsorBrands.Where(x => SponsorDeals.All(d => d.Category != x.category)).ToList();
            if (open.Count == 0) return;
            var (category, brands) = open[_rng.Range(0, open.Count)];
            var last = LastPlayerEvent;
            double crowd = last?.Finances?.Attendance ?? 500;
            var cond = (SponsorCondition)_rng.Range(0, 4);
            if (cond == SponsorCondition.PayPerView && Player.Reputation < 45) cond = SponsorCondition.None;
            if (cond == SponsorCondition.TitleFight && Player.Belts.Count == 0) cond = SponsorCondition.BigCrowd;
            double per = (1_500 + Player.Reputation * Player.Reputation * 6 + crowd * 1.2) * _rng.Range(0.8, 1.2) * (cond == SponsorCondition.None ? 1 : 1.4);
            var deal = new SponsorDeal
            {
                Brand = brands[_rng.Range(0, brands.Length)], Category = category, Condition = cond,
                PerEvent = Agents.RoundMoney(per), SigningBonus = Agents.RoundMoney(per * 0.5), EventsLeft = _rng.Range(4, 9),
            };
            Decide(new Decision
            {
                Kind = "Sponsor", Title = $"{deal.Brand} wants to sponsor you", ExpiresWeek = Week + 3,
                Text = $"{deal.Brand} ({category.ToLowerInvariant()}) offers ${deal.PerEvent:N0} per event for {deal.EventsLeft} events, plus ${deal.SigningBonus:N0} up front. " +
                       (cond == SponsorCondition.None ? "No strings." : $"They want {deal.ConditionText} every time, or the event pays nothing; miss twice and they walk."),
                Options = { "Sign", "Ask for 25% more", "Pass" }, Default = 2,
                Apply = o =>
                {
                    if (o == 2) return $"You passed on {deal.Brand}.";
                    if (o == 1)
                    {
                        if (!StoryRng("sponsor" + deal.Brand).Chance(0.45)) return $"{deal.Brand} found someone cheaper.";
                        deal.PerEvent = Agents.RoundMoney(deal.PerEvent * 1.25);
                    }
                    deal.Id = ++_sponsorIds;
                    SponsorDeals.Add(deal);
                    Player.Money += deal.SigningBonus;
                    Say($"SPONSOR: {deal.Brand} signs on at ${deal.PerEvent:N0} per event ({deal.ConditionText}).", true);
                    return $"Signed {deal.Brand}: ${deal.SigningBonus:N0} now, ${deal.PerEvent:N0} per event.";
                },
            });
        }

        /// <summary>Sponsor money for an event, checking each deal's condition. Projections assume conditions are met if they can be.</summary>
        private long SponsorMoney(FightNight e, Finances f, bool settle)
        {
            if (e.PromotionId != Player.Id) return 0;
            long total = 0;
            foreach (var d in SponsorDeals.ToList())
            {
                bool met = d.Condition switch
                {
                    SponsorCondition.BigCrowd => f.Attendance >= e.Venue.Capacity * 0.7,
                    SponsorCondition.TitleFight => e.Bouts.Any(b => b.TitleFight && !b.Cancelled),
                    SponsorCondition.PayPerView => e.Ppv,
                    _ => true,
                };
                if (met) total += d.PerEvent;
                if (!settle) continue;
                d.EventsLeft--;
                if (!met && ++d.Strikes >= 2)
                {
                    SponsorDeals.Remove(d);
                    Say($"{d.Brand} has pulled its sponsorship: you missed {d.ConditionText} twice.", true);
                    continue;
                }
                if (!met) Say($"{d.Brand} won't pay for {e.Name}: they wanted {d.ConditionText}. One more miss and they walk.", true);
                if (d.EventsLeft <= 0)
                {
                    SponsorDeals.Remove(d);
                    Say($"{d.Brand}'s sponsorship has run its course.", true);
                }
            }
            return total;
        }

        // ------------------------------------------------------------------ the investor

        private void InvestorWeek()
        {
            if (Bankrupt) return;
            _weeksInRed = Player.Money < 0 ? _weeksInRed + 1 : 0;
            if (Player.Money < 0 && !_bailedOut && !OpenDecisions.Any(d => d.Kind == "Bailout"))
            {
                Decide(new Decision
                {
                    Kind = "Bailout", Title = $"{InvestorName} will put in more, for a price", ExpiresWeek = Week + 2,
                    Text = $"You're ${-Player.Money:N0} in the red. {InvestorName} offers another $150,000, but wants $225,000 back: half of every event's profit until it's paid.",
                    Options = { "Take the money", "We'll manage" }, Default = 0,
                    Apply = o =>
                    {
                        if (o == 1) return "You turned it down. The bank won't wait forever.";
                        _bailedOut = true;
                        Player.Money += 150_000;
                        Debt += 225_000;
                        return $"{InvestorName} wires $150,000. You owe $225,000.";
                    },
                });
            }
            if (_weeksInRed >= 10 || Player.Money < -300_000)
            {
                Bankrupt = true;
                Say($"BANKRUPT: {Player.Name} can't pay its bills. {InvestorName} pulls the plug. Game over.", true);
            }
            else if (Week % 13 == 0 && Week > 0 && _weeksInRed == 0)
            {
                long made = Player.Money - StartingInvestment;
                Say($"{InvestorName}'s quarterly call: " + (made >= 0 ? $"\"You're up ${made:N0} on my money. Keep going.\"" : Player.Money > 150_000 ? $"\"You've burned ${-made:N0}. I want to see a plan.\"" : $"\"${Player.Money:N0} left. This is getting close.\""), true);
            }
            else if (_weeksInRed == 4)
                Say($"{InvestorName}: \"Four weeks in the red. I'm not a charity. Fix it.\"", true);
        }

        private void RepayDebt(Finances f)
        {
            if (Debt <= 0 || f.Profit <= 0) return;
            long pay = Math.Min(Debt, f.Profit / 2);
            Player.Money -= pay;
            Debt -= pay;
            Say(Debt == 0 ? $"You've paid {InvestorName} back in full." : $"${pay:N0} of the profit goes to {InvestorName}. You still owe ${Debt:N0}.", true);
        }

        // ------------------------------------------------------------------ rivals that react

        private void RivalReactions()
        {
            LeakTalks();

            // (a) Rivals circle your rising stars late in their deals.
            if (Week % 4 == 0)
                foreach (var f in Roster(Player).ToList())
                {
                    var c = ContractOf(f.Id)!;
                    int wr = WorldRank(f);
                    bool star = f.Hype >= 45 || (wr > 0 && wr <= 15);
                    if (!star || c.FightsLeft > 2 || c.FightsLeft <= 0) continue;
                    if (_tamperAsked.TryGetValue(f.Id, out int asked) && Week - asked < 20) continue;
                    var rival = Promotions.Where(p => !p.IsPlayer && Wants(p, f)).OrderByDescending(p => p.Spend).FirstOrDefault();
                    if (rival == null) continue;
                    _tamperAsked[f.Id] = Week;
                    int show = Agents.RoundMoney(Agents.AskingShow(f, IsChampion(f)) * 1.1), win = Agents.RoundMoney(Agents.AskingWin(f, IsChampion(f)) * 1.1);
                    Decide(new Decision
                    {
                        Kind = "Tampering", Title = $"{rival.Name} is circling {f.FullName}", FighterIds = { f.Id }, ExpiresWeek = Week + 3,
                        Text = $"Word is {rival.Name} has been talking to {f.LastName}'s camp. {c.FightsLeft} fight{(c.FightsLeft == 1 ? "" : "s")} left on the deal. Extend now: 4 more fights at ${show:N0} + ${win:N0}?",
                        Options = { "Extend now", "Let it play out" }, Default = 1,
                        Apply = o =>
                        {
                            var con = ContractOf(f.Id);
                            if (con == null || con.PromotionId != Player.Id) return $"{f.LastName} is already gone.";
                            if (o == 0)
                            {
                                con.FightsLeft += 4; con.ShowPurse = Math.Max(con.ShowPurse, show); con.WinBonus = Math.Max(con.WinBonus, win);
                                _tampered.Remove(f.Id);
                                return $"{f.LastName} extends: {con.FightsLeft} fights at ${con.ShowPurse:N0} + ${con.WinBonus:N0}.";
                            }
                            _tampered[f.Id] = rival.Id;
                            return $"{rival.Name} will be ready with a big offer when {f.LastName}'s deal ends.";
                        },
                    });
                }

            // (d) Rivals try to buy your best gym relationships out from under you.
            if (Week % 6 == 3)
            {
                var target = Sponsorships.Select(sp => (sp, camp: Camps.First(c => c.Id == sp.CampId)))
                    .Where(x => x.camp.Quality >= 0.6 && Relationship(x.camp, Player) >= 40 && !OpenDecisions.Any(d => d.Kind == "GymOutbid"))
                    .OrderByDescending(x => x.camp.Quality).FirstOrDefault();
                var rival = Promotions.Where(p => !p.IsPlayer && p.Spend >= 1.0).OrderByDescending(p => p.Spend).FirstOrDefault();
                if (target.camp != null && rival != null && _rng.Chance(0.35))
                {
                    var (sp, camp) = target;
                    int match = Agents.RoundMoney(sp.Weekly * 1.3);
                    Decide(new Decision
                    {
                        Kind = "GymOutbid", Title = $"{rival.Name} is courting {camp.Name}", ExpiresWeek = Week + 2,
                        Text = $"{rival.Name} has offered {camp.Name} more than your ${sp.Weekly:N0} a week. Match it at ${match:N0} a week to keep them close, or let them drift.",
                        Options = { $"Match (${match:N0}/wk)", "Let them talk" }, Default = 1,
                        Apply = o =>
                        {
                            if (o == 0) { sp.Weekly = match; return $"You're paying {camp.Name} ${match:N0} a week now. They're staying with you."; }
                            camp.Relationships[Player.Id] = Relationship(camp, Player) * 0.7;
                            camp.Relationships[rival.Id] = Math.Max(camp.Relationships.TryGetValue(rival.Id, out var rr) ? rr : 0, 45);
                            return $"{camp.Name} cools on you. {rival.Short} is in their good books now.";
                        },
                    });
                }
            }

            // (b) Big rivals book against your best cards.
            foreach (var e in Upcoming.Where(e => e.Week - Week >= 2 && e.Week - Week <= 5 && !_counterProgrammed.Contains(e.Id)).ToList())
            {
                if (CardDraw(e) < 35) continue;
                var theirs = Events.FirstOrDefault(x => !x.Done && x.PromotionId != Player.Id && Math.Abs(x.Week - e.Week) <= 2 && x.Week != e.Week && x.Week > Week + 1);
                _counterProgrammed.Add(e.Id);
                if (theirs == null || !_rng.Chance(0.6)) continue;
                theirs.Week = e.Week;
                var p = PromotionById(theirs.PromotionId);
                Say($"COUNTER-PROGRAMMED: {p.Name} has moved {theirs.Name} onto the same night as {e.Name}. Expect a smaller crowd.", true);
            }
        }

        /// <summary>Rival cards on the same night take a bite out of your crowd and PPV.</summary>
        public double Competition(FightNight e)
        {
            if (e.PromotionId != Player.Id) return 1;
            double k = 1;
            foreach (var x in Events.Where(x => x != e && x.PromotionId != Player.Id && x.Week == e.Week))
                k *= PromotionById(x.PromotionId).Spend >= 1.2 ? 0.75 : 0.88;
            return k;
        }

        /// <summary>A rival bid in place when a tampered or unhappy fighter's deal ends.</summary>
        private void ExtraBids(MarketEntry m, Fighter f)
        {
            if (m.FromId != Player.Id) return;
            if (_tampered.TryGetValue(f.Id, out var rid) || _unhappy.Contains(f.Id))
            {
                var q = rid != null ? PromotionById(rid) : Promotions.Where(p => !p.IsPlayer).OrderByDescending(p => p.Spend).First();
                var bid = AiOffer(q, f);
                bid.Show = Agents.RoundMoney(bid.Show * 1.2); bid.Win = Agents.RoundMoney(bid.Win * 1.2);
                m.Bids.RemoveAll(b => b.PromotionId == q.Id);
                m.Bids.Add(bid);
                Say($"{q.Name} moves fast: ${bid.Show:N0} + ${bid.Win:N0} for {f.FullName}. Beat it by week {m.DecideWeek % 52 + 1}.", true);
                _tampered.Remove(f.Id); _unhappy.Remove(f.Id);
            }
        }

        /// <summary>(c) Haggle with a good free agent and by next week word gets out: a rival bids.</summary>
        private void WordGetsOut(Fighter f) => _talkedTo.Add(f.Id);

        private void LeakTalks()
        {
            foreach (var id in _talkedTo.ToList()) { var f = FighterById(id); if (f != null) Leak(f); }
            _talkedTo.Clear();
        }

        private void Leak(Fighter f)
        {
            if (f.Retired || ContractOf(f.Id) != null || MarketFor(f) != null || f.Attributes.Overall < 55 || Referrals.Any(x => x.FighterId == f.Id)) return;
            if (!StoryRng("word" + f.Id).Chance(0.5)) return;
            var m = new MarketEntry { FighterId = f.Id, OpenedWeek = Week, DecideWeek = Week + FreeAgentWindowWeeks };
            RivalBids(m, f);
            if (m.Bids.Count == 0) return;
            Market.Add(m);
            Say($"Word got out you're talking to {f.FullName}. {PromotionById(m.Bids[0].PromotionId).Name} has put in a bid.", true);
        }

        // ------------------------------------------------------------------ goals

        private void BuildGoals()
        {
            void G(string id, string title, string desc, string reward, Func<bool> check, Action grant) =>
                Goals.Add(new Goal { Id = id, Title = title, Description = desc, Reward = reward, Check = check, Grant = grant });
            var mine = (Func<IEnumerable<FightNight>>)(() => Events.Where(e => e.PromotionId == Player.Id && e.Done));
            G("first-night", "Opening night", "Hold your first event.", "+2 reputation", () => Player.EventsHeld >= 1, () => Player.Reputation += 2);
            G("first-champ", "Crown a champion", "Win a title fight on your own card.", "+3 reputation", () => Player.Champions.Count >= 1, () => Player.Reputation += 3);
            G("sellout", "Sold out", "Fill a venue to 95% or more.", $"$25,000 bonus from {InvestorName}", () => mine().Any(e => e.Finances != null && e.Finances.Attendance >= e.Venue.Capacity * 0.95), () => Player.Money += 25_000);
            G("tv", "On TV", "Sign a TV deal.", "+3 reputation", () => Tv != null, () => Player.Reputation += 3);
            G("four-belts", "Four divisions", "Own four belts.", "+3 reputation", () => Player.Belts.Count >= 4, () => Player.Reputation += 3);
            G("arena", "The big room", "Hold an event in an arena.", "+4 reputation", () => mine().Any(e => e.Venue.Capacity >= 14_000), () => Player.Reputation += 4);
            G("ppv", "Pay-per-view power", "Sell 100,000 PPV buys for one event.", $"$100,000 bonus from {InvestorName}", () => mine().Any(e => e.Finances != null && e.Finances.PpvBuys >= 100_000), () => Player.Money += 100_000);
            G("world-top5", "World class", "Have a world top-5 fighter on your roster.", "+3 reputation", () => Roster(Player).Any(f => WorldRank(f) is int r && r > 0 && r <= 5), () => Player.Reputation += 3);
            G("global", "Going global", "Hold events in three different regions.", "+4 reputation", () => _regionsVisited.Count >= 3, () => Player.Reputation += 4);
            G("profit", "In the black", "Reach $1,000,000 in the bank.", $"{InvestorName} forgives any debt", () => Player.Money >= 1_000_000, () => Debt = 0);
            G("pass-monarch", "Top of the sport", "Pass Monarch Fighting Championship in reputation.", "You've won the long game", () => Player.Reputation > PromotionById("monarch").Reputation, () => { });
        }

        private void GoalsWeek()
        {
            foreach (var g in Goals.Where(g => !g.Done))
            {
                if (!g.Check()) continue;
                g.Done = true;
                g.DoneWeek = Week;
                g.Grant();
                Player.Reputation = Math.Min(100, Player.Reputation);
                Say($"GOAL: {g.Title}. {g.Reward}.", true);
            }
        }

        public const int AwayShowReputation = 35;

        /// <summary>Take an event on the road. Locals turn out for their own fighters; travel costs more.</summary>
        public string? SetRegion(FightNight e, string regionId)
        {
            var region = Regions.FirstOrDefault(r => r.Id == regionId || r.Country.Equals(regionId, StringComparison.OrdinalIgnoreCase));
            if (region == null) return "No such region.";
            if (region.Id != Player.HomeRegionId && Player.Reputation < AwayShowReputation) return $"Nobody abroad has heard of you yet. Away shows need reputation {AwayShowReputation}.";
            e.RegionId = region.Id == Player.HomeRegionId ? "" : region.Id;
            return null;
        }

        /// <summary>Your events in other regions draw locals when their fighters are on the card, but cost more to stage.</summary>
        private double RegionDraw(FightNight e) =>
            e.RegionId == "" || e.RegionId == PromotionById(e.PromotionId).HomeRegionId ? 1
                : e.Bouts.Where(b => b.Segment == CardSegment.MainCard).Any(b => FighterById(b.AId)!.RegionId == e.RegionId || FighterById(b.BId)!.RegionId == e.RegionId) ? 1.2 : 0.85;
    }
}
