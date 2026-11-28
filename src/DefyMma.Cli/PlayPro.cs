using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;

namespace DefyMma.Cli
{
    /// <summary>Console commands for the pro side: roster, contracts, booking and fight nights.</summary>
    public sealed partial class Play
    {
        private static WeightClass? ParseClass(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Replace(" ", "").ToLowerInvariant();
            foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
                if (wc.ToString().ToLowerInvariant().StartsWith(s) || (s == "lhw" && wc == WeightClass.LightHeavyweight) || (s == "hw" && wc == WeightClass.Heavyweight))
                    return wc;
            return null;
        }

        private Fighter? Pro(string q)
        {
            var found = _w.FindPro(q.Trim());
            if (found.Count == 1) return found[0];
            var mine = found.Where(f => _w.EmployerOf(f) == _w.Player).ToList();
            if (mine.Count == 1) return mine[0];
            Console.WriteLine(found.Count == 0 ? $"No pro called {q}." : $"Which one? {string.Join(", ", found.Take(8).Select(f => f.FullName))}");
            return null;
        }

        private string ProRow(Fighter f, Promotion? p = null)
        {
            string champ = _w.IsChampion(f) ? " (C)" : "";
            var c = _w.ContractOf(f.Id);
            string contract = c == null ? "free agent" : c.FightsLeft <= 0 ? "contract up" : $"{c.FightsLeft} fights, ${c.ShowPurse:N0}+${c.WinBonus:N0}";
            string avail = _w.Available(f, _w.Week) ? "" : f.UnavailableUntilWeek > _w.Week ? $" out {f.UnavailableUntilWeek - _w.Week}w" : " resting";
            return $"{f.FullName + champ,-28} {f.Age,3} {f.Record,8} {f.Style,-12} OVR {f.Attributes.Overall,2}  hype {f.Hype,3}  {contract}{avail}";
        }

        private void RosterCmd(string cls)
        {
            var wc = ParseClass(cls);
            var roster = _w.Roster(_w.Player).Where(f => wc == null || f.WeightClass == wc).OrderBy(f => f.WeightClass).ThenByDescending(f => f.Elo).ToList();
            if (roster.Count == 0) { Console.WriteLine("Nobody on the roster there. Try `fa` to find free agents."); return; }
            foreach (var g in roster.GroupBy(f => f.WeightClass))
            {
                Console.WriteLine(_ui.Bold(g.Key.ToString()));
                foreach (var f in g) Console.WriteLine($"  {ProRow(f)}");
            }
            Console.WriteLine(_ui.Dim($"  {roster.Count} fighters. Per-fight purses if everyone fights once: ${roster.Sum(f => _w.ContractOf(f.Id)!.ShowPurse):N0} to show."));
        }

        private void RankingsCmd(string arg)
        {
            var parts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var wc = parts.Length > 0 ? ParseClass(parts[0]) : null;
            if (wc == null) { Console.WriteLine("Usage: rankings <weight class> [promotion]"); return; }
            var promos = parts.Length > 1
                ? _w.Promotions.Where(p => p.Name.Contains(string.Join(' ', parts.Skip(1)), StringComparison.OrdinalIgnoreCase) || p.Id == parts[1]).ToList()
                : _w.Promotions.ToList();
            foreach (var p in promos)
            {
                var list = _w.Rankings(p, wc.Value);
                Console.WriteLine(_ui.Bold($"{p.Name} {wc}") + (p.Champions.ContainsKey(wc.Value) ? "" : _ui.Dim("  (title vacant)")));
                for (int i = 0; i < list.Count; i++)
                    Console.WriteLine($"  {(p.Champions.TryGetValue(wc.Value, out var c) && c == list[i].Id ? " C" : $"{i + 1,2}")}. {ProRow(list[i])}");
            }
        }

        private void FreeAgentsCmd(string cls)
        {
            var wc = ParseClass(cls);
            var list = _w.FreeAgents.Where(f => wc == null || f.WeightClass == wc).OrderByDescending(f => f.Attributes.Overall).Take(20).ToList();
            Console.WriteLine(_ui.Dim($"  {"Fighter",-28} {"Age",3} {"Record",8} {"Style",-12}         Asking to show"));
            foreach (var f in list) Console.WriteLine($"  {f.FullName,-28} {f.Age,3} {f.Record,8} {f.Style,-12} {f.WeightClass,-16} OVR {f.Attributes.Overall,2}  hype {f.Hype,3}  ${Agents.AskingShow(f, false):N0}");
        }

        private void FighterCmd(string q)
        {
            var f = Pro(q);
            if (f == null) return;
            var a = f.Attributes;
            var emp = _w.EmployerOf(f);
            Console.WriteLine(_ui.Bold($"{f.DisplayName}, {f.Age}, {f.Hometown}"));
            Console.WriteLine($"  {f.Style}, {f.WeightClass}, {f.Record} ({f.Record.Wins + f.Record.Losses} pro fights), hype {f.Hype}, {(emp == null ? "free agent" : emp.Name)}");
            Console.WriteLine($"  Striking {a.StrikingOverall}  Grappling {a.GrapplingOverall}  Physical {a.PhysicalOverall}  Mental {a.MentalOverall}  Overall {a.Overall}  Chin {a.Chin}");
            var c = _w.ContractOf(f.Id);
            if (c != null) Console.WriteLine($"  Contract: {c.FightsLeft} fights left at ${c.ShowPurse:N0} to show, ${c.WinBonus:N0} to win");
            Console.WriteLine($"  Agent asks ${Agents.AskingShow(f, _w.IsChampion(f)):N0} to show and ${Agents.AskingWin(f, _w.IsChampion(f)):N0} to win.");
            if (!_w.Available(f, _w.Week)) Console.WriteLine($"  Not cleared to fight until week {Math.Max(f.UnavailableUntilWeek, f.LastFightWeek + GameWorld.MinWeeksBetweenFights) % 52 + 1}.");
            var rivals = _w.Pros.Where(o => o != f && _w.HeatBetween(f, o) >= 10).OrderByDescending(o => _w.HeatBetween(f, o)).Take(3).ToList();
            if (rivals.Count > 0) Console.WriteLine($"  Rivalries: {string.Join(", ", rivals.Select(o => $"{o.FullName} (heat {_w.HeatBetween(f, o):0})"))}");
            PrintArcs(f);
            var wants = _w.Wants(f);
            if (wants.Count > 0) Console.WriteLine($"  Wants: {string.Join("; ", wants)}");
            Console.WriteLine($"  Prefers {GameWorld.PreferredLength(f)}-fight deals.{(f.Has(Trait.Mercenary) ? " Follows the money." : f.Has(Trait.FrontRunner) ? " Protective of their record." : f.Has(Trait.Clutch) ? " Wants the big fights." : "")}");
        }

        private void SignCmd(string[] args)
        {
            // sign <name...> <show> <win> <fights>
            if (args.Length < 4) { Console.WriteLine("Usage: sign <name> <show$> <win$> <fights>"); return; }
            var f = Pro(string.Join(' ', args.Take(args.Length - 3)));
            if (f == null) return;
            int show = int.Parse(args[^3].TrimStart('$').Replace(",", "")), win = int.Parse(args[^2].TrimStart('$').Replace(",", "")), fights = int.Parse(args[^1]);
            var n = _w.NegotiateContract(f, show, win, fights);
            Console.WriteLine("  " + n.Message);
            _counter = n.Answer == AgentAnswer.Counter ? (f, n.CounterShow, n.CounterWin, fights) : null;
            if (_counter != null) Console.WriteLine(_ui.Dim("  Type `accept` to take their numbers, or `sign` again with your own."));
        }

        private (Fighter f, int show, int win, int fights)? _counter;
        private BoutProposal? _pending;

        private void AcceptCmd()
        {
            if (_counter == null) { Console.WriteLine("No counter-offer on the table."); return; }
            var (f, show, win, fights) = _counter.Value;
            _counter = null;
            Console.WriteLine("  " + _w.NegotiateContract(f, show, win, fights).Message);
        }

        private string FanLine(FanInterest fi) =>
            $"Fans [{_ui.Bold(fi.Bars())}] {fi.Score,3}  {fi.Label}{(fi.Reasons.Count > 0 ? _ui.Dim("  " + string.Join(", ", fi.Reasons)) : "")}";

        private void WantsCmd(string cls)
        {
            var wc = ParseClass(cls);
            Console.WriteLine(_ui.Bold("Fights the fans want most"));
            foreach (var (a, b, fi) in _w.FanWishlist(_w.Player, wc, 10))
                Console.WriteLine($"  {a.FullName + " vs " + b.FullName,-46} {FanLine(fi)}");
            var asks = _w.Roster(_w.Player).Where(f => wc == null || f.WeightClass == wc)
                .Select(f => (f, w: _w.Wants(f))).Where(x => x.w.Count > 0).OrderByDescending(x => x.f.Hype).Take(8).ToList();
            if (asks.Count == 0) return;
            Console.WriteLine(_ui.Bold("What your fighters are asking for"));
            foreach (var (f, w) in asks) Console.WriteLine($"  {f.FullName,-26} wants {string.Join("; ", w)}");
        }

        private void ReleaseCmd(string q)
        {
            var f = Pro(q);
            if (f != null) Console.WriteLine(_w.Release(f));
        }

        private void VenuesCmd()
        {
            for (int i = 0; i < Venue.All.Length; i++)
            {
                var v = Venue.All[i];
                string ok = v.MinReputation <= _w.Player.Reputation ? "" : _ui.Dim($"  needs reputation {v.MinReputation}");
                Console.WriteLine($"  {i + 1}. {v.Name,-15} {v.Capacity,7:N0} seats   rent ${v.Rent:N0}, production ${v.Production:N0}{ok}");
            }
            Console.WriteLine(_ui.Dim($"  TV rights pay ${_w.TvRightsPerEvent(_w.Player):N0} per event at your reputation. PPV needs reputation 45."));
        }

        private FightNight? Next => _w.Upcoming.OrderBy(e => e.Week).FirstOrDefault();

        private void BookCmd(string[] args)
        {
            if (args.Length < 3) { Console.WriteLine("Usage: book <weeks out> <venue #> <ticket $> [ppv <price>]"); return; }
            int weeks = int.Parse(args[0]), venue = int.Parse(args[1]), price = int.Parse(args[2].TrimStart('$'));
            bool ppv = args.Length >= 4 && args[3] == "ppv";
            int ppvPrice = ppv && args.Length >= 5 ? int.Parse(args[4].TrimStart('$')) : 50;
            var e = _w.NewEvent(weeks, Venue.All[venue - 1], price, ppv, ppvPrice);
            Console.WriteLine($"{e.Name} is set for week {e.Week % 52 + 1} at a {e.Venue.Name}. Add bouts with `bout <a> vs <b>`.");
        }

        private void BoutCmd(string arg)
        {
            var e = Next;
            if (e == null) { Console.WriteLine("Book an event first."); return; }
            bool title = arg.EndsWith(" title");
            if (title) arg = arg[..^6];
            var sides = arg.Split(" vs ", StringSplitOptions.TrimEntries);
            if (sides.Length != 2) { Console.WriteLine("Usage: bout <a> vs <b> [title]"); return; }
            var a = Pro(sides[0]);
            var b = Pro(sides[1]);
            if (a == null || b == null) return;
            var pr = _w.ProposeBout(e, a, b, title, out var err);
            if (err != null) { Console.WriteLine(err); return; }
            Console.WriteLine($"  {FanLine(pr.Fans)}");
            foreach (var ans in new[] { pr.AnswerA, pr.AnswerB })
            {
                string tag = ans.Stance == BoutStance.Accept ? (ans.Wanted ? "WANTS IT" : "in") : ans.Stance == BoutStance.Demand ? $"wants +${ans.ExtraPurse:N0}" : "DECLINES";
                Console.WriteLine($"  {ans.Fighter.FullName,-26} {tag,-14} {ans.Line}");
            }
            _pending = null;
            if (pr.Declined) { Console.WriteLine(_ui.Dim("  Not booked. Try someone else, or ask again another week.")); return; }
            if (pr.ExtraTotal > 0)
            {
                _pending = pr;
                Console.WriteLine(_ui.Dim($"  Type `pay` to meet their demands (${pr.ExtraTotal:N0}), `pay <$a> <$b>` to haggle, or `drop`."));
                return;
            }
            Book(pr, 0, 0);
        }

        private void Book(BoutProposal pr, int payA, int payB)
        {
            var err = _w.ConfirmBout(pr, payA, payB);
            if (err != null) { Console.WriteLine("  " + err); return; }
            _pending = null;
            var e = pr.Event;
            Console.WriteLine($"Booked {pr.A.FullName} vs {pr.B.FullName}{(pr.Title ? " for the title" : "")}{(e.Bouts.Count == 1 ? " as the main event" : "")}. Draw {_w.BoutDraw(pr.A, pr.B, pr.Title):0}{(payA + payB > 0 ? $", ${payA + payB:N0} extra in purses" : "")}.");
        }

        private void PayCmd(string[] args)
        {
            if (_pending == null) { Console.WriteLine("No bout waiting on money."); return; }
            int Parse(string x) => int.Parse(x.TrimStart('$').Replace(",", ""));
            int payA = args.Length >= 2 ? Parse(args[0]) : _pending.AnswerA.ExtraPurse;
            int payB = args.Length >= 2 ? Parse(args[1]) : _pending.AnswerB.ExtraPurse;
            var pr = _pending;
            Book(pr, payA, payB);
            if (_pending != null) { Console.WriteLine(_ui.Dim("  They walked. The bout is off.")); _pending = null; }
        }

        private void CardCmd()
        {
            var e = Next;
            if (e == null) { Console.WriteLine("Nothing booked. Try `venues` then `book`."); return; }
            Console.WriteLine(_ui.Bold($"{e.Name}, week {e.Week % 52 + 1} ({e.Week - _w.Week} weeks out), {e.Venue.Name}, tickets ${e.TicketPrice}{(e.Ppv ? $", PPV ${e.PpvPrice}" : "")}"));
            for (int i = 0; i < e.Bouts.Count; i++)
            {
                var b = e.Bouts[i];
                var a = _w.FighterById(b.AId)!; var c = _w.FighterById(b.BId)!;
                string label = i == 0 ? "Main event" : i == 1 ? "Co-main" : $"Bout {i + 1}";
                Console.WriteLine($"  {label,-10} {a.FullName} ({a.Record}) vs {c.FullName} ({c.Record}), {b.WeightClass}{(b.TitleFight ? ", TITLE" : "")}");
                Console.WriteLine($"             {FanLine(_w.Fans(a, c, b.TitleFight))}{(b.ExtraA + b.ExtraB > 0 ? _ui.Dim($"  (+${b.ExtraA + b.ExtraB:N0} negotiated)") : "")}");
            }
            PrintMoney(_w.Project(e), "Projected", e);
        }

        private void PriceCmd(string[] args)
        {
            var e = Next;
            if (e == null || args.Length == 0) { Console.WriteLine("Usage: price <ticket $> [ppv <price>]"); return; }
            e.TicketPrice = int.Parse(args[0].TrimStart('$'));
            if (args.Length >= 3 && args[1] == "ppv") { e.Ppv = _w.Player.Reputation >= 45; e.PpvPrice = int.Parse(args[2].TrimStart('$')); }
            PrintMoney(_w.Project(e), "Projected", e);
        }

        private void PrintMoney(Finances f, string title, FightNight e)
        {
            Console.WriteLine(_ui.Bold($"  {title} money"));
            Console.WriteLine($"    Gate            ${f.Gate,11:N0}   {f.Attendance:N0} of {e.Venue.Capacity:N0} seats at ${e.TicketPrice}");
            if (e.Ppv) Console.WriteLine($"    PPV             ${f.PpvRevenue,11:N0}   {f.PpvBuys:N0} buys at ${e.PpvPrice}, half to the distributor");
            Console.WriteLine($"    TV rights       ${f.TvRights,11:N0}");
            Console.WriteLine($"    Sponsors        ${f.Sponsors,11:N0}");
            Console.WriteLine($"    Merch           ${f.Merch,11:N0}");
            Console.WriteLine($"    Purses         -${f.Purses,11:N0}");
            Console.WriteLine($"    Win bonuses    -${f.WinBonuses,11:N0}");
            Console.WriteLine($"    Night bonuses  -${f.PerformanceBonuses,11:N0}");
            Console.WriteLine($"    Venue          -${f.VenueRent + f.Production,11:N0}   rent and production");
            Console.WriteLine($"    Travel         -${f.Travel,11:N0}");
            if (f.Refunds > 0) Console.WriteLine($"    Refunds        -${f.Refunds,11:N0}   main event fell through");
            string profit = $"    {(f.Profit >= 0 ? "Profit" : "Loss"),-15} ${Math.Abs(f.Profit),11:N0}";
            Console.WriteLine(f.Profit >= 0 ? _ui.Bold(profit) : _ui.Red(_ui.Bold(profit)));
        }

        private void ResultsCmd()
        {
            var e = _w.LastPlayerEvent;
            if (e == null) { Console.WriteLine("You haven't held an event yet."); return; }
            Console.WriteLine(_ui.Bold($"{e.Name} results"));
            var (fotn, potn) = _w.Awards(e);
            for (int i = 0; i < e.Bouts.Count; i++)
            {
                var b = e.Bouts[i];
                var a = _w.FighterById(b.AId)!; var c = _w.FighterById(b.BId)!;
                if (b.Cancelled) { Console.WriteLine($"  {i + 1}. {a.FullName} vs {c.FullName}: cancelled, {b.CancelReason}"); continue; }
                var r = b.Result!;
                string line = r.Winner < 0 ? $"{a.FullName} and {c.FullName}: {r.MethodText}"
                    : $"{(r.Winner == 0 ? a : c).FullName} def. {(r.Winner == 0 ? c : a).FullName}, {r.MethodText}, R{r.Round} {r.Time}";
                string award = b == fotn ? "  [Fight of the Night]" : b == potn ? "  [Performance of the Night]" : "";
                Console.WriteLine($"  {i + 1}. {(b.TitleFight ? "TITLE  " : "")}{line}{award}");
            }
            if (e.Finances != null) PrintMoney(e.Finances, "Final", e);
        }

        private void WatchCmd(string arg)
        {
            var e = _w.LastPlayerEvent;
            if (e == null || !int.TryParse(arg, out int n) || n < 1 || n > e.Bouts.Count) { Console.WriteLine("Usage: watch <bout # from results>"); return; }
            var b = e.Bouts[n - 1];
            if (b.Cancelled) { Console.WriteLine("That one never happened."); return; }
            foreach (var ev in b.Log.Where(x => x.Importance >= 1 || x.Kind == EventKind.RoundStart))
                Console.WriteLine(ev.Kind == EventKind.FightStart || ev.Kind == EventKind.Scorecards ? ev.Text : ev.Kind == EventKind.RoundStart ? _ui.Bold($"=== {ev.Text} ===") : ev.Kind == EventKind.CornerAdvice ? "         " + _ui.Dim(ev.Text) : $"{_ui.Dim($"R{ev.Round} {ev.Clock}")}  {ev.Text}");
        }

        // ------------------------------------------------------------------ demo season

        /// <summary>A first season on autopilot: sign help, book four cards, read the money.</summary>
        public static void SeasonDemo(GameWorld w, Ui ui)
        {
            var play = new Play(w, ui, debug: false);
            void Cmd(string c) { Console.WriteLine(); Console.WriteLine(ui.Bold("> " + c)); play.Run(c); }
            play.PrintNews();
            Cmd("status");
            Cmd("roster lightweight");
            Cmd("venues");
            Cmd("promotions");
            Cmd("world lightweight");

            for (int ev = 0; ev < 4; ev++)
            {
                int price = 35 + ev * 5;
                int venue = w.Player.Reputation >= 30 ? 2 : 1;
                Cmd($"book 4 {venue} {price}");
                // Auto matchmaking: best available pair per division, main event the biggest draw.
                var e = play.Next!;
                var pairs = new List<(Fighter, Fighter, bool)>();
                foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
                {
                    var avail = w.Rankings(w.Player, wc).Where(f => w.Available(f, e.Week) && w.ContractOf(f.Id)!.FightsLeft > 0).ToList();
                    if (avail.Count >= 2) pairs.Add((avail[0], avail[1], !w.Player.Champions.ContainsKey(wc) && w.Rankings(w.Player, wc).Count >= 3));
                }
                if (ev == 0) Cmd("wants");
                foreach (var (a, b, title) in pairs.OrderByDescending(p => w.BoutDraw(p.Item1, p.Item2, p.Item3)).Take(6))
                {
                    Cmd($"bout {a.FullName} vs {b.FullName}{(title ? " title" : "")}");
                    if (play._pending != null)
                    {
                        // Haggle a little on the first demand of the season, pay in full after that.
                        var pr = play._pending;
                        Cmd(ev == 0 ? $"pay {Agents.RoundMoney(pr.AnswerA.ExtraPurse * 0.85)} {Agents.RoundMoney(pr.AnswerB.ExtraPurse * 0.85)}" : "pay");
                    }
                }
                Cmd("card");
                if (ev >= 1) Cmd("stories");
                // Find the ticket price that makes the most money, like a player would by trying a few.
                int bestPrice = Enumerable.Range(4, 40).Select(x => x * 5)
                    .OrderByDescending(x => { e.TicketPrice = x; return w.Project(e).Profit; }).First();
                e.TicketPrice = price;
                if (bestPrice != price) Cmd($"price {bestPrice}");
                Cmd("week 3");
                // Fight week: the preview and the press conference are out.
                foreach (var item in w.Press.Where(x => x.Mine && x.Week == w.Week && (x.Kind == PressKind.Preview || x.Kind == PressKind.PressConference)).ToList())
                    Cmd($"read {item.Id}");
                Cmd("week 1");
                Cmd("results");
                Cmd("press 6");
                var recap = w.Press.LastOrDefault(x => x.Mine && x.Kind == PressKind.Recap);
                if (recap != null) Cmd($"read {recap.Id}");
                if (ev == 0)
                {
                    var bestBout = w.LastPlayerEvent!.Bouts.FindIndex(b => b.Result?.IsFinish == true);
                    if (bestBout >= 0) Cmd($"watch {bestBout + 1}");
                }
                // Sign a free agent each event to deepen the roster.
                var thin = Enum.GetValues(typeof(WeightClass)).Cast<WeightClass>().OrderBy(c => w.Rankings(w.Player, c).Count).First();
                var fa = w.FreeAgents.Where(f => f.WeightClass == thin).OrderByDescending(f => f.Attributes.Overall).FirstOrDefault(f => Agents.AskingShow(f, false) < 15_000);
                if (fa != null)
                {
                    // Open low, then take the agent's counter if they make one.
                    Cmd($"sign {fa.FullName} {Agents.RoundMoney(Agents.AskingShow(fa, false) * 0.85)} {Agents.RoundMoney(Agents.AskingWin(fa, false) * 0.85)} {GameWorld.PreferredLength(fa)}");
                    if (play._counter != null) Cmd("accept");
                }
                Cmd("week 2");
            }
            Cmd("market");
            // Try to steal someone from a rival: bid for the best fighter whose deal is ending, then price a buyout.
            var target = w.Market.Where(m => m.FromId != "" && m.FromId != w.Player.Id).Select(m => w.FighterById(m.FighterId)!)
                .Where(f => Agents.AskingShow(f, false) < 40_000).OrderByDescending(f => f.Elo).FirstOrDefault();
            if (target != null)
            {
                Cmd($"sign {target.FullName} {Agents.AskingShow(target, false)} {Agents.AskingWin(target, false)} {GameWorld.PreferredLength(target)}");
                if (play._counter != null && play._counter.Value.show < 50_000) Cmd("accept");
            }
            var buy = w.Rankings(w.PromotionById("guerreiro"), WeightClass.Lightweight).FirstOrDefault(f => w.BuyoutFee(f, out _) != null);
            if (buy != null) Cmd($"buyout {buy.FullName}");
            Cmd("stories all");
            Cmd("status");
        }
    }
}
