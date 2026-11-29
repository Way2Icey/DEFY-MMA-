using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>One season of an autopilot run, for balance checks.</summary>
    public sealed class SeasonReport
    {
        public int Year { get; set; }
        public long MoneyEnd { get; set; }
        public long LowestMoney { get; set; }
        public int Reputation { get; set; }
        public int Events { get; set; }
        public long EventProfit { get; set; }
        public long RunningCosts { get; set; }
        public int Roster { get; set; }
        public int Belts { get; set; }
        public int Champions { get; set; }
        public int Decisions { get; set; }
        public int BigDecisions { get; set; }
        public string Tv { get; set; } = "";
        public int Sponsors { get; set; }
        public int GoalsDone { get; set; }
        public Dictionary<string, int> DecisionKinds { get; } = new Dictionary<string, int>();
        public string Facilities { get; set; } = "";
        public string Nemesis { get; set; } = "";
        public string BestLegacy { get; set; } = "";
        public int Reigns { get; set; }
        public int MaxDefenses { get; set; }
    }

    public sealed class AutopilotRun
    {
        public ulong Seed { get; set; }
        public List<SeasonReport> Seasons { get; } = new List<SeasonReport>();
        public bool TookBailout { get; set; }
        public int BailoutWeek { get; set; } = -1;
        public bool Bankrupt { get; set; }
        public int WeeksInRed { get; set; }
        public long FinalMoney { get; set; }
        public long Debt { get; set; }
        /// <summary>One line per event: the money in and out.</summary>
        public List<string> EventLines { get; } = new List<string>();
    }

    /// <summary>
    /// Plays the business side like a sensible owner, for balance testing: signs cheap free agents,
    /// buys belts it can afford, books a card every five or six weeks at the most profitable venue and
    /// ticket price, pays reasonable demands, re-signs good fighters, and takes the obvious money in the
    /// inbox. It plays fair: only the public game API, no hidden values.
    /// </summary>
    public sealed class Autopilot
    {
        private readonly GameWorld _w;
        private readonly bool _careful;

        /// <param name="careful">True for a careful owner. False skips the extras (no gym, no coach, pays every demand).</param>
        public Autopilot(GameWorld w, bool careful = true) { _w = w; _careful = careful; }

        public static AutopilotRun Play(IEnumerable<Region> regions, ulong seed, int seasons, bool careful = true)
        {
            var w = GameWorld.Create(regions, seed);
            var bot = new Autopilot(w, careful);
            return bot.Run(seasons);
        }

        public AutopilotRun Run(int seasons)
        {
            var run = new AutopilotRun { Seed = 0 };
            var p = _w.Player;
            Opening();
            SeasonReport? season = null;
            int decisionsSeen = 0;
            for (int week = 0; week < seasons * 52 && !_w.Bankrupt; week++)
            {
                if (season == null || _w.Year != season.Year)
                {
                    season = new SeasonReport { Year = _w.Year, LowestMoney = p.Money };
                    run.Seasons.Add(season);
                }
                int eventsBefore = p.EventsHeld;
                Manage();
                long before = p.Money;
                _w.AdvanceWeek();
                if (p.EventsHeld > eventsBefore)
                {
                    var e = _w.LastPlayerEvent!;
                    season.Events++;
                    season.EventProfit += e.Finances!.Profit;
                    var f = e.Finances;
                    run.EventLines.Add($"W{_w.Week} {e.Venue.Name} ${e.TicketPrice} ppv:{e.Ppv} bouts {e.Bouts.Count(b => !b.Cancelled)} draw {_w.CardDraw(e):F0} main {MainHype(e)} rep {p.Reputation} | att {f.Attendance} gate {f.Gate:N0} ppv {f.PpvRevenue:N0} tv {f.TvRights:N0} spons {f.Sponsors:N0} merch {f.Merch:N0} | purses {f.Purses + f.WinBonuses:N0} bonus {f.PerformanceBonuses:N0} venue {f.VenueRent + f.Production:N0} travel {f.Travel:N0} med+sanc {f.Medicals + f.Sanctioning:N0} | profit {f.Profit:N0}");
                }
                season.RunningCosts += _w.WeeklyCosts;
                if (p.Money < 0) run.WeeksInRed++;
                season.LowestMoney = Math.Min(season.LowestMoney, p.Money);
                foreach (var d in _w.Inbox.Skip(decisionsSeen))
                {
                    season.Decisions++;
                    if (d.Big) season.BigDecisions++;
                    season.DecisionKinds[d.Kind] = season.DecisionKinds.TryGetValue(d.Kind, out var dk) ? dk + 1 : 1;
                    if (d.Kind == "Bailout" && run.BailoutWeek < 0) run.BailoutWeek = d.Week;
                }
                decisionsSeen = _w.Inbox.Count;
                AnswerInbox(run);
                season.MoneyEnd = p.Money;
                season.Reputation = p.Reputation;
                season.Roster = p.Contracts.Count;
                season.Belts = p.Belts.Count;
                season.Champions = p.Champions.Count;
                season.Tv = _w.Tv?.Network ?? "";
                season.Sponsors = _w.SponsorDeals.Count;
                season.GoalsDone = _w.Goals.Count(g => g.Done);
                season.Facilities = string.Join(",", _w.Facilities.Select(x => x.Key + x.Value));
                season.Nemesis = _w.Nemesis?.Short ?? "";
                var star = _w.Roster(p).OrderByDescending(f => _w.Legacy(f).Score).FirstOrDefault();
                season.BestLegacy = star == null ? "" : $"{_w.Legacy(star).Tier}({_w.Legacy(star).Score})";
                season.Reigns = _w.Reigns.Count;
                season.MaxDefenses = _w.Reigns.Count == 0 ? 0 : _w.Reigns.Max(r => r.Defenses);
            }
            run.Bankrupt = _w.Bankrupt;
            run.FinalMoney = p.Money;
            run.Debt = _w.Debt;
            return run;
        }

        private string MainHype(FightNight e)
        {
            var b = e.Bouts.FirstOrDefault(x => !x.Cancelled);
            if (b == null) return "-";
            return $"{_w.FighterById(b.AId)!.Hype:F0}/{_w.FighterById(b.BId)!.Hype:F0}{(b.TitleFight ? "T" : "")} heat {_w.HeatBetween(_w.FighterById(b.AId)!, _w.FighterById(b.BId)!):F0}";
        }

        // ------------------------------------------------------------------ the opening

        private void Opening()
        {
            // Two to three cheap, decent fighters in four divisions to start.
            foreach (var wc in Divisions) SignCheap(wc, 3, 3_500);
            _w.BuyBelt(WeightClass.Lightweight);
            if (_careful)
            {
                var gym = _w.Camps.Where(c => c.RegionId == _w.Player.HomeRegionId).OrderByDescending(c => c.Quality).First();
                _w.Sponsor(gym, GameWorld.SponsorRate(gym));
            }
        }

        private static readonly WeightClass[] Divisions = { WeightClass.Lightweight, WeightClass.Welterweight, WeightClass.Featherweight, WeightClass.Middleweight };

        private void SignCheap(WeightClass wc, int count, int maxShow)
        {
            var picks = _w.FreeAgents.Where(f => f.WeightClass == wc && f.Attributes.Overall >= 42 && Agents.AskingShow(f, false, _w.Player.Reputation) <= maxShow && _w.MarketFor(f) == null)
                .OrderByDescending(f => f.Attributes.Overall + f.Hype / 3.0).Take(count).ToList();
            foreach (var f in picks) Sign(f);
        }

        private bool Sign(Fighter f)
        {
            int len = GameWorld.PreferredLength(f);
            int show = Agents.RoundMoney(Agents.AskingShow(f, _w.IsChampion(f), _w.Player.Reputation) * 0.9), win = show;
            var n = _w.NegotiateContract(f, show, win, len);
            if (n.Answer == AgentAnswer.Counter) n = _w.NegotiateContract(f, n.CounterShow, n.CounterWin, len);
            return n.Answer == AgentAnswer.Accepted;
        }

        // ------------------------------------------------------------------ every week

        private void Manage()
        {
            var p = _w.Player;
            // Re-sign fighters whose deals are up if they're worth it.
            foreach (var f in _w.Roster(p).ToList())
            {
                var c = _w.ContractOf(f.Id)!;
                if (c.FightsLeft > 0) continue;
                bool keep = _w.IsChampion(f) || f.Attributes.Overall >= 50 || f.Hype >= 30;
                if (keep && Agents.AskingShow(f, _w.IsChampion(f), p.Reputation) <= Math.Max(6_000, p.Money / 40)) Sign(f);
            }
            // Keep at least three fighters in each division you work in.
            if (_w.Week % 2 == 0 && p.Money > 40_000)
                foreach (var wc in Divisions)
                    if (_w.Rankings(p, wc).Count(f => _w.ContractOf(f.Id)!.FightsLeft > 0) < 4) SignCheap(wc, 1, Math.Max(3_500, (int)Math.Min(20_000, p.Money / 60)));
            // Buy belts while keeping a cushion.
            if (_careful && _w.Week > 8)
                foreach (var wc in new[] { WeightClass.Welterweight, WeightClass.Featherweight, WeightClass.Middleweight })
                    if (!p.Belts.Contains(wc) && _w.Rankings(p, wc).Count >= 3 && p.Money > GameWorld.BeltPrice(wc) + 200_000 && p.EventsHeld >= 3) { _w.BuyBelt(wc); break; }
            // Build when there's plenty of money to spare, cheapest first.
            if (_careful && _w.Week % 4 == 0)
                foreach (var fac in Facility.All.Where(x => _w.Level(x.Id) < x.MaxLevel).OrderBy(x => x.Cost[_w.Level(x.Id)]))
                {
                    int lv = _w.Level(fac.Id);
                    if (p.Reputation >= fac.MinReputation[lv] && p.Money > fac.Cost[lv] * 1.5 + 300_000) { _w.BuildFacility(fac.Id); break; }
                }
            // Book the next card once nothing is on the calendar.
            if (!_w.Upcoming.Any() && _w.Roster(p).Count() >= 4) Book();
        }

        private void Book()
        {
            var p = _w.Player;
            var e = _w.NewEvent(5, Venue.All[0], 40, false);
            var used = new HashSet<string>();
            var pairs = new List<(Fighter a, Fighter b, bool title)>();
            foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
            {
                var avail = _w.Rankings(p, wc).Where(f => _w.Available(f, e.Week) && _w.ContractOf(f.Id)!.FightsLeft > 0).ToList();
                for (int i = 0; i + 1 < avail.Count && pairs.Count(x => x.a.WeightClass == wc) < 3; i += 2)
                {
                    bool title = i == 0 && _w.OwnsBelt(p, wc) && (p.Champions.TryGetValue(wc, out var champ) ? champ == avail[0].Id || champ == avail[1].Id : _w.Rankings(p, wc).Count >= 3);
                    pairs.Add((avail[i], avail[i + 1], title));
                }
            }
            foreach (var (a, b, title) in pairs.OrderByDescending(x => _w.BoutDraw(x.a, x.b, x.title)).Take(8))
            {
                var pr = _w.ProposeBout(e, a, b, title, out var err);
                if (err != null || pr.Declined) continue;
                int payA = pr.AnswerA.Stance == BoutStance.Demand ? pr.AnswerA.ExtraPurse : 0;
                int payB = pr.AnswerB.Stance == BoutStance.Demand ? pr.AnswerB.ExtraPurse : 0;
                // A careful owner skips demands that cost more than the bout is likely to sell.
                if (_careful && payA + payB > 2_000 + _w.BoutDraw(a, b, title) * 120 && e.Bouts.Count >= 3) continue;
                _w.ConfirmBout(pr, payA, payB);
            }
            if (e.Bouts.Count == 0) { _w.CancelEvent(e); return; }
            if (_careful && e.Bouts.Count > 0)
            {
                var main = _w.FighterById(e.Bouts[0].AId)!;
                _w.SetGamePlan(e, 0, 0, main.Attributes.GrapplingOverall > main.Attributes.StrikingOverall ? PlanStyle.Wrestle : PlanStyle.Natural, CornerStrategy.Adapt);
            }
            // Pick the venue, TV/PPV and price that make the most money.
            Finances best = _w.Project(e);
            Venue bestVenue = e.Venue; int bestPrice = e.TicketPrice; bool bestPpv = false;
            foreach (var v in _w.VenuesAvailable)
                foreach (bool ppv in p.Reputation >= 45 ? new[] { false, true } : new[] { false })
                {
                    _w.SetVenue(e, v);
                    foreach (int price in Enumerable.Range(4, 40).Select(x => x * 5))
                    {
                        _w.SetPrices(e, price, ppv, 50);
                        var f = _w.Project(e);
                        if (f.Profit > best.Profit) { best = f; bestVenue = v; bestPrice = price; bestPpv = ppv; }
                    }
                }
            _w.SetVenue(e, bestVenue);
            _w.SetPrices(e, bestPrice, bestPpv, 50);
            // Then the marketing budget that pays for itself best (a lean owner doesn't bother).
            int bestSpend = 0;
            foreach (int spend in _careful ? GameWorld.MarketingLevels : new[] { 0 })
            {
                if (spend > p.Money / 4) break;
                _w.SetMarketing(e, spend);
                var f = _w.Project(e);
                if (f.Profit > best.Profit) { best = f; bestSpend = spend; }
            }
            _w.SetMarketing(e, bestSpend);
        }

        // ------------------------------------------------------------------ the inbox

        private void AnswerInbox(AutopilotRun run)
        {
            foreach (var d in _w.OpenDecisions.ToList())
            {
                int pick = d.Default;
                switch (d.Kind)
                {
                    case "Sponsor": pick = 0; break;
                    case "TvDeal": pick = 0; break;
                    case "Bailout": pick = 0; run.TookBailout = true; break;
                    case "Tampering": pick = _careful && _w.Player.Money > 100_000 ? 0 : 1; break;
                    case "Raise": pick = _careful ? 1 : d.Default; break;
                    case "Injury": pick = 0; break;
                    case "ShortCard": pick = 1; break; // keep the schedule
                    case "Raid": pick = 1; break; // keep the roster together
                }
                _w.Answer(d.Id, Math.Min(pick, d.Options.Count - 1));
            }
        }
    }
}
