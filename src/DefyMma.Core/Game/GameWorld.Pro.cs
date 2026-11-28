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
        public const int MinWeeksBetweenFights = 6;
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
            Heat[k] = Math.Min(100, (Heat.TryGetValue(k, out var h) ? h : 0) + amount);
        }

        // ------------------------------------------------------------------ setup

        private void InitPros()
        {
            const int perClass = 30;
            var buckets = Enum.GetValues(typeof(WeightClass)).Cast<WeightClass>().ToDictionary(c => c, c => new List<Fighter>());
            for (int guard = 0; guard < 20000 && buckets.Values.Any(b => b.Count < perClass); guard++)
            {
                var f = _gen.Generate(_rng.Range(21, 36));
                if (buckets[f.WeightClass].Count < perClass) buckets[f.WeightClass].Add(f);
            }

            var crown = PromotionById("crown");
            var pcl = PromotionById("pcl");
            var guerreiro = PromotionById("guerreiro");
            foreach (var (wc, list) in buckets)
            {
                foreach (var f in list) TurnPro(f);
                var byOvr = list.OrderByDescending(f => f.Attributes.Overall).ToList();
                var pool = new List<Fighter>(byOvr);

                // The big promotion gets most of the elite; the others split the next tier.
                foreach (var f in byOvr.Take(12).OrderBy(_ => _rng.NextDouble()).Take(7).ToList()) { SignAtAsking(f, crown); pool.Remove(f); }
                foreach (var f in pool.Take(10).OrderBy(_ => _rng.NextDouble()).Take(4).ToList()) { SignAtAsking(f, pcl); pool.Remove(f); }
                foreach (var f in pool.Take(10).OrderBy(_ => _rng.NextDouble()).Take(4).ToList()) { SignAtAsking(f, guerreiro); pool.Remove(f); }
                // You start small: two mid-level fighters per division.
                foreach (var f in pool.Where(f => f.Attributes.Overall >= 45 && f.Attributes.Overall <= 62).OrderBy(_ => _rng.NextDouble()).Take(2).ToList())
                {
                    SignAtAsking(f, Player);
                    pool.Remove(f);
                }
            }

            foreach (var p in Promotions.Where(p => !p.IsPlayer))
            {
                foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
                {
                    var top = Rankings(p, wc).FirstOrDefault();
                    if (top != null) p.Champions[wc] = top.Id;
                }
                p.NextEventWeek = _rng.Range(2, 7);
            }
        }

        /// <summary>Sets up a fighter's pro rating from their ability and record.</summary>
        private void TurnPro(Fighter f)
        {
            f.Elo = 1000 + f.Attributes.Overall * 10 + (f.Record.Wins - f.Record.Losses) * 6;
            if (!Pros.Contains(f)) Pros.Add(f);
        }

        private void SignAtAsking(Fighter f, Promotion p) =>
            SignContract(f, p, Agents.AskingShow(f, false), Agents.AskingWin(f, false), _rng.Range(3, 7));

        private Contract SignContract(Fighter f, Promotion p, int show, int win, int fights)
        {
            foreach (var other in Promotions) other.Contracts.RemoveAll(c => c.FighterId == f.Id);
            var c = new Contract { FighterId = f.Id, PromotionId = p.Id, ShowPurse = show, WinBonus = win, FightsLeft = fights, SignedWeek = Week };
            p.Contracts.Add(c);
            return c;
        }

        // ------------------------------------------------------------------ lookups

        public Contract? ContractOf(string fighterId) => Promotions.SelectMany(p => p.Contracts).FirstOrDefault(c => c.FighterId == fighterId);

        public Promotion? EmployerOf(Fighter f)
        {
            var c = ContractOf(f.Id);
            return c == null ? null : PromotionById(c.PromotionId);
        }

        public IEnumerable<Fighter> Roster(Promotion p) => p.Contracts.Select(c => Pros.First(f => f.Id == c.FighterId));

        public List<Fighter> Rankings(Promotion p, WeightClass wc) =>
            Roster(p).Where(f => f.WeightClass == wc).OrderByDescending(f => f.Elo).ToList();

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
            foreach (var wc in Player.Champions.Where(x => x.Value == f.Id).Select(x => x.Key).ToList()) Player.Champions.Remove(wc);
            return n > 0 ? $"{f.FullName} has been released." : $"{f.FullName} isn't on your roster.";
        }

        // ------------------------------------------------------------------ booking

        public Venue[] VenuesAvailable => Venue.All.Where(v => v.MinReputation <= Player.Reputation).ToArray();

        public FightNight NewEvent(int weeksOut, Venue venue, int ticketPrice, bool ppv, int ppvPrice = 50)
        {
            if (weeksOut < 2) throw new ArgumentException("Give it at least 2 weeks to sell tickets.");
            if (venue.MinReputation > Player.Reputation) throw new ArgumentException($"The {venue.Name} won't book a promotion with reputation under {venue.MinReputation}.");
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
            };
            Events.Add(e);
            return e;
        }

        /// <summary>Adds a bout to a card. The first bout added is the main event. Returns an error, or null.</summary>
        public string? AddBout(FightNight e, Fighter a, Fighter b, bool title)
        {
            var err = CheckBout(e, a, b, title);
            if (err != null) return err;
            e.Bouts.Add(new Bout { AId = a.Id, BId = b.Id, WeightClass = a.WeightClass, TitleFight = title, IsMainEvent = e.Bouts.Count == 0 });
            return null;
        }

        /// <summary>Why a bout can't be booked, or null if it can.</summary>
        public string? CheckBout(FightNight e, Fighter a, Fighter b, bool title)
        {
            if (a == b) return "A fighter can't fight themselves.";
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
                if (vacant && Rankings(p, a.WeightClass).Count < 3) return "You need at least 3 fighters in a division to crown a champion.";
            }
            return null;
        }

        // ------------------------------------------------------------------ money

        /// <summary>How much a single bout sells, from hype, stakes and rivalry heat.</summary>
        public double BoutDraw(Fighter a, Fighter b, bool title)
        {
            double hype = (a.Hype + b.Hype) / 2.0 + Math.Min(a.Hype, b.Hype) * 0.3;
            var p = EmployerOf(a);
            bool contenders = p != null && Rankings(p, a.WeightClass).Take(5).Contains(a) && Rankings(p, a.WeightClass).Take(5).Contains(b);
            double stakes = title ? 1.6 : contenders ? 1.2 : 1.0;
            return (hype + 3) * stakes * (1 + HeatBetween(a, b) / 100);
        }

        public double CardDraw(FightNight e)
        {
            double total = 0;
            var live = e.Bouts.Where(b => !b.Cancelled).ToList();
            for (int i = 0; i < live.Count; i++)
            {
                double weight = i == 0 ? 1.0 : i == 1 ? 0.6 : 0.25;
                total += BoutDraw(FighterById(live[i].AId)!, FighterById(live[i].BId)!, live[i].TitleFight) * weight;
            }
            return total;
        }

        private double RepFactor(Promotion p) => 0.5 + p.Reputation / 100.0;

        public long TvRightsPerEvent(Promotion p) => 20_000 + (long)p.Reputation * p.Reputation * 25;

        /// <summary>Expected money for a card as booked: no injuries, average luck.</summary>
        public Finances Project(FightNight e) => Money(e, 1.0, null);

        private Finances Money(FightNight e, double luck, Func<Bout, int>? winnerOf)
        {
            var p = PromotionById(e.PromotionId);
            var f = new Finances();
            double draw = CardDraw(e) * luck;
            var live = e.Bouts.Where(b => !b.Cancelled).ToList();

            double demand = (500 + draw * 80) * RepFactor(p) * Math.Exp(-e.TicketPrice / (25 + draw * 0.6));
            f.Attendance = (int)Math.Min(e.Venue.Capacity, demand);
            f.Gate = (long)f.Attendance * e.TicketPrice;

            if (e.Ppv && live.Count > 0)
            {
                var main = live[0];
                double mainDraw = BoutDraw(FighterById(main.AId)!, FighterById(main.BId)!, main.TitleFight) * luck;
                f.PpvBuys = (long)((mainDraw * mainDraw * 6 + draw * 150) * (0.4 + p.Reputation / 100.0) * Math.Exp(-(e.PpvPrice - 50) / 40.0));
                f.PpvRevenue = (long)(f.PpvBuys * e.PpvPrice * 0.5);
            }
            f.TvRights = TvRightsPerEvent(p);
            f.Sponsors = 5_000 + (long)(draw * 400);
            f.Merch = f.Attendance * 6L + f.PpvBuys / 2;

            foreach (var b in live)
            {
                var ca = ContractOf(b.AId);
                var cb = ContractOf(b.BId);
                f.Purses += (ca?.ShowPurse ?? 0) + (cb?.ShowPurse ?? 0) + b.ExtraA + b.ExtraB;
                int w = winnerOf == null ? -2 : winnerOf(b);
                if (w == -2) f.WinBonuses += ((ca?.WinBonus ?? 0) + (cb?.WinBonus ?? 0)) / 2;
                else if (w == 0) f.WinBonuses += ca?.WinBonus ?? 0;
                else if (w == 1) f.WinBonuses += cb?.WinBonus ?? 0;
            }
            int bonus = PerformanceBonus(p);
            f.PerformanceBonuses = live.Count >= 2 ? bonus * 3 : 0; // fight of the night (both fighters) + performance of the night
            f.VenueRent = e.Venue.Rent;
            f.Production = e.Venue.Production;
            f.Travel = (long)live.Count * 2 * e.Venue.TravelPerFighter;
            return f;
        }

        public int PerformanceBonus(Promotion p) => Agents.RoundMoney(1_000 + p.Reputation * p.Reputation * 6);

        // ------------------------------------------------------------------ the pro week

        private void ProWeek()
        {
            foreach (var f in Pros)
            {
                var emp = EmployerOf(f);
                Development.AdvanceWeek(f, TrainingFocus.Balanced, emp == null ? 0.45 : emp.IsPlayer ? 0.55 : 0.6, _rng);
            }
            foreach (var h in Heat.Keys.ToList()) Heat[h] *= 0.99;

            FightWeekPress();
            foreach (var e in Events.Where(x => !x.Done && x.Week <= Week).ToList()) RunEvent(e);

            // Rival promotions announce their cards two weeks out, so the press can cover them.
            foreach (var p in Promotions.Where(p => !p.IsPlayer))
                if (Week >= p.NextEventWeek - 2 && !Events.Any(x => !x.Done && x.PromotionId == p.Id))
                {
                    var e = AiCard(p, Math.Max(Week + 1, p.NextEventWeek));
                    p.NextEventWeek = e == null ? Week + 1 : e.Week + _rng.Range(4, 7);
                }

            Contracts();
        }

        private void Contracts()
        {
            foreach (var p in Promotions)
            {
                foreach (var c in p.Contracts.Where(c => c.FightsLeft <= 0).ToList())
                {
                    var f = FighterById(c.FighterId)!;
                    if (c.ExpiresWeek == int.MaxValue)
                    {
                        c.ExpiresWeek = Week + ContractGraceWeeks;
                        if (p.IsPlayer)
                            Say($"{f.FullName}'s contract is up. You have {ContractGraceWeeks} weeks to re-sign them before they hit free agency. Their agent wants ${Agents.AskingShow(f, IsChampion(f)):N0} to show.", true);
                        else if (Rankings(p, f.WeightClass).IndexOf(f) < 6 || IsChampion(f))
                        {
                            c.FightsLeft = _rng.Range(3, 6);
                            c.ShowPurse = Agents.AskingShow(f, IsChampion(f));
                            c.WinBonus = Agents.AskingWin(f, IsChampion(f));
                            c.ExpiresWeek = int.MaxValue;
                        }
                    }
                    else if (Week >= c.ExpiresWeek)
                    {
                        p.Contracts.Remove(c);
                        foreach (var wc in p.Champions.Where(x => x.Value == f.Id).Select(x => x.Key).ToList()) p.Champions.Remove(wc);
                        Say($"{f.FullName} is now a free agent{(p.IsPlayer ? $", after leaving {p.Name}" : "")}.", p.IsPlayer || f.Hype >= 50);
                    }
                }
            }

            // AI promotions fill holes from free agency.
            foreach (var p in Promotions.Where(p => !p.IsPlayer))
            {
                if (!_rng.Chance(0.25)) continue;
                var wc = (WeightClass)_rng.Range(0, 8);
                if (Rankings(p, wc).Count >= (p.Id == "crown" ? 7 : 4)) continue;
                var fa = FreeAgents.Where(f => f.WeightClass == wc).OrderByDescending(f => f.Elo).FirstOrDefault();
                if (fa != null && fa.Attributes.Overall >= 55)
                {
                    SignAtAsking(fa, p);
                    if (fa.Hype >= 40) Say($"{p.Name} signed free agent {fa.FullName}.", false);
                }
            }
        }

        private FightNight? AiCard(Promotion p, int week)
        {
            var e = new FightNight { Name = $"{p.Name} {p.EventsHeld + 1}", PromotionId = p.Id, Week = week, Venue = Venue.All[Math.Min(3, p.Reputation / 30)], TicketPrice = 60 + p.Reputation, Ppv = p.Reputation >= 45 };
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
                if (champ != null && e.Bouts.Count < 2 && _rng.Chance(0.6))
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
                e.Bouts.Add(new Bout { AId = a.Id, BId = b.Id, WeightClass = wc, TitleFight = title, IsMainEvent = e.Bouts.Count == 0 });
                if (e.Bouts.Count >= 8) break;
            }
            if (e.Bouts.Count == 0) { Events.Remove(e); return null; }
            // Title fights headline.
            e.Bouts = e.Bouts.OrderByDescending(b => b.TitleFight).ToList();
            for (int i = 0; i < e.Bouts.Count; i++) e.Bouts[i].IsMainEvent = i == 0;
            return e;
        }

        // ------------------------------------------------------------------ fight night

        private void RunEvent(FightNight e)
        {
            var p = PromotionById(e.PromotionId);
            e.Done = true;
            p.EventsHeld++;

            // Fight week: someone always gets hurt in camp.
            foreach (var b in e.Bouts)
            {
                foreach (var id in new[] { b.AId, b.BId })
                {
                    var f = FighterById(id)!;
                    double risk = f.Has(Trait.InjuryProne) ? 0.1 : f.Has(Trait.Durable) ? 0.02 : 0.04;
                    if (!b.Cancelled && _rng.Chance(risk))
                    {
                        b.Cancelled = true;
                        b.CancelReason = $"{f.FullName} pulled out injured";
                        f.UnavailableUntilWeek = Week + _rng.Range(4, 13);
                    }
                }
            }

            var live = e.Bouts.Where(b => !b.Cancelled).ToList();
            foreach (var b in live)
            {
                var a = FighterById(b.AId)!;
                var c = FighterById(b.BId)!;
                var engine = new FightEngine(a, c, new FightOptions { Seed = _rng.NextUInt(), Rounds = b.Rounds, TitleFight = b.TitleFight });
                b.Result = engine.RunToEnd();
                b.Log = engine.Log.ToList();
                AfterFight(p, e, b, a, c, engine);
            }

            Recap(p, e);
            e.Finances = Money(e, _rng.Range(0.9, 1.1), b => b.Result?.Winner ?? -1);
            if (e.Bouts.Count > 0 && e.Bouts[0].Cancelled) e.Finances.Refunds = e.Finances.Gate / 6;
            if (live.Count < 2) e.Finances.PerformanceBonuses = 0;

            if (p.IsPlayer)
            {
                p.Money += e.Finances.Profit;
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
            bool wasChampA = p.Champions.TryGetValue(b.WeightClass, out var champBefore) && champBefore == a.Id;
            bool wasChampC = champBefore == c.Id;
            Development.RecordFight(a, c, r, 0, engine.HeadDamage(0), _rng);
            Development.RecordFight(c, a, r, 1, engine.HeadDamage(1), _rng);

            // Ratings.
            double expA = 1 / (1 + Math.Pow(10, (c.Elo - a.Elo) / 400));
            double scoreA = r.Winner == 0 ? 1 : r.Winner == 1 ? 0 : 0.5;
            double k = 40 * (r.IsFinish ? 1.25 : 1);
            a.Elo += k * (scoreA - expA);
            c.Elo -= k * (scoreA - expA);

            foreach (var (f, i) in new[] { (a, 0), (c, 1) })
            {
                f.LastFightWeek = Week;
                bool lost = r.Winner == 1 - i;
                f.UnavailableUntilWeek = Week + (lost && r.Method == FinishMethod.KO ? 9 : lost && r.Method == FinishMethod.TKO ? 6 : 3);
                var con = ContractOf(f.Id);
                if (con != null) con.FightsLeft--;
            }

            if (b.TitleFight)
            {
                a.TitleFights++; c.TitleFights++;
                if (r.Winner >= 0)
                {
                    var w = r.Winner == 0 ? a : c;
                    bool newChamp = !p.Champions.TryGetValue(b.WeightClass, out var old) || old != w.Id;
                    p.Champions[b.WeightClass] = w.Id;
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
        }

        private void UpdateReputation(Promotion p, FightNight e, List<Bout> live)
        {
            if (live.Count == 0) { p.Reputation = Math.Max(0, p.Reputation - 3); return; }
            double avgOvr = live.SelectMany(b => new[] { b.AId, b.BId }).Average(id => FighterById(id)!.Attributes.Overall);
            double target = Math.Max(5, Math.Min(100, (avgOvr - 40) * 2));
            int finishes = live.Count(b => b.Result!.IsFinish);
            double change = (target - p.Reputation) * 0.12 + finishes * 0.4
                            + (e.Finances!.Attendance >= e.Venue.Capacity * 0.95 ? 1 : 0)
                            + CardDraw(e) / 200
                            - (e.Bouts[0].Cancelled ? 3 : 0)
                            - (e.Finances.Profit < -200_000 ? 1 : 0);
            p.Reputation = (int)Math.Max(0, Math.Min(100, Math.Round(p.Reputation + change)));
        }

        /// <summary>Fight of the night and performance of the night, for the report.</summary>
        public (Bout? fotn, Bout? potn) Awards(FightNight e)
        {
            var live = e.Bouts.Where(b => b.Result != null).ToList();
            var fotn = live.OrderByDescending(b =>
            {
                var t = b.Result!.Totals;
                return t[0].SigLanded + t[1].SigLanded + (t[0].Knockdowns + t[1].Knockdowns) * 20 + (t[0].SubAttempts + t[1].SubAttempts) * 5
                       + (b.Result.Decision == DecisionType.Split ? 15 : 0);
            }).FirstOrDefault();
            var potn = live.Where(b => b.Result!.IsFinish && b != fotn)
                .OrderBy(b => (b.Result!.Round - 1) * 300 + b.Result.TimeInRound).FirstOrDefault();
            return (fotn, potn);
        }
    }
}
