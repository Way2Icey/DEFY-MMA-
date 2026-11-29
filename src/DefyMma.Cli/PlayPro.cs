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
            Console.WriteLine("  " + _w.Bio(f));
            var traits = Personas.Personality.Where(f.Has).ToList();
            if (traits.Count > 0) Console.WriteLine($"  Personality: {string.Join(", ", traits.Select(ReportWriter.TraitName))}");
            Console.WriteLine($"  Walks out to {f.Persona.WalkoutSong}. After a win, {f.Persona.Celebration}. \"{f.Persona.Catchphrase}\"");
            if (emp == _w.Player)
            {
                var why = _w.MoodReasons(f);
                Console.WriteLine($"  Mood: {f.Persona.MoodLabel} ({f.Persona.Morale:0}/100){(why.Count > 0 ? ": " + string.Join("; ", why) : "")}");
            }
            var friends = _w.Friends(f);
            if (friends.Count > 0) Console.WriteLine($"  Friends: {string.Join(", ", friends.Take(3).Select(x => $"{x.f.FullName} ({x.why.ToLowerInvariant()})"))}");
            foreach (var m in f.Persona.Timeline.AsEnumerable().Reverse().Take(5)) Console.WriteLine(_ui.Dim($"    {(m.Week < 0 ? "Before" : $"Y{m.Week / 52 + 1} W{m.Week % 52 + 1}")}  {m.Text}"));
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
            Console.WriteLine(_ui.Dim(_w.Tv == null ? $"  No TV deal yet: events stream for a few thousand dollars. Networks start calling at reputation 25 after 3 events. PPV needs reputation 45." : $"  {_w.Tv.Network} pays ${_w.Tv.PerEvent:N0} per event. PPV needs reputation 45."));
        }

        private int _selected;
        /// <summary>The event you're working on: the one picked with `event`, or the next one.</summary>
        private FightNight? Next => _w.Upcoming.FirstOrDefault(e => e.Id == _selected) ?? _w.Upcoming.OrderBy(e => e.Week).FirstOrDefault();

        private void BookCmd(string[] args)
        {
            if (args.Length < 3) { Console.WriteLine("Usage: book <weeks out | Y2W10> <venue #> <ticket $> [ppv <price>]"); return; }
            int week = ParseWhen(args[0]), venue = int.Parse(args[1]), price = int.Parse(args[2].TrimStart('$'));
            bool ppv = args.Length >= 4 && args[3] == "ppv";
            int ppvPrice = ppv && args.Length >= 5 ? int.Parse(args[4].TrimStart('$')) : 50;
            var e = _w.NewEventOn(week, Venue.All[venue - 1], price, ppv, ppvPrice);
            _selected = e.Id;
            Console.WriteLine($"{e.Name} is set for {WhenText(e.Week)} at a {e.Venue.Name.ToLowerInvariant()}. Add bouts with `bout <a> vs <b>`; name it with `name`.");
        }

        private void BoutCmd(string arg)
        {
            var e = Next;
            if (e == null) { Console.WriteLine("Book an event first."); return; }
            CardSegment? seg = null;
            if (arg.EndsWith(" early")) { seg = CardSegment.EarlyPrelims; arg = arg[..^6]; }
            else if (arg.EndsWith(" prelims") || arg.EndsWith(" prelim")) { seg = CardSegment.Prelims; arg = arg[..arg.LastIndexOf(' ')]; }
            bool title = arg.EndsWith(" title");
            if (title) arg = arg[..^6];
            var sides = arg.Split(" vs ", StringSplitOptions.TrimEntries);
            if (sides.Length != 2) { Console.WriteLine("Usage: bout <a> vs <b> [title]"); return; }
            var a = Pro(sides[0]);
            var b = Pro(sides[1]);
            if (a == null || b == null) return;
            var pr = _w.ProposeBout(e, a, b, title, out var err, seg);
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
            var booked = e.Bouts.First(x => x.AId == pr.A.Id && x.BId == pr.B.Id);
            Console.WriteLine($"Booked {pr.A.FullName} vs {pr.B.FullName}{(pr.Title ? " for the title" : "")}{(booked.IsMainEvent ? " as the main event" : $" on the {SegName(booked.Segment).ToLowerInvariant()}")}. Draw {_w.BoutDraw(pr.A, pr.B, pr.Title):0}{(payA + payB > 0 ? $", ${payA + payB:N0} extra in purses" : "")}.");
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

        private static string SegName(CardSegment s) => s == CardSegment.MainCard ? "Main card" : s == CardSegment.Prelims ? "Prelims" : "Early prelims";

        private void CardCmd()
        {
            var e = Next;
            if (e == null) { Console.WriteLine("Nothing booked. Try `venues` then `book`."); return; }
            Console.WriteLine(_ui.Bold($"{e.Name}, {WhenText(e.Week)} ({e.Week - _w.Week} weeks out), {e.Venue.Name}, tickets ${e.TicketPrice}{(e.Ppv ? $", PPV ${e.PpvPrice}" : "")}"));
            Console.WriteLine(_ui.Dim($"  Bonuses: Fight of the Night ${e.FotnBonus:N0} each, {e.PotnCount} x Performance of the Night ${e.PotnBonus:N0}{(_w.GenerousBonuses(e) ? " (generous: fighters will chase finishes)" : "")}"));
            CardSegment? seg = null;
            for (int i = 0; i < e.Bouts.Count; i++)
            {
                var b = e.Bouts[i];
                if (b.Segment != seg) { seg = b.Segment; Console.WriteLine(_ui.Bold($"  {SegName(b.Segment)}")); }
                var a = _w.FighterById(b.AId)!; var c = _w.FighterById(b.BId)!;
                var (sa, wa) = _w.PurseFor(b, 0); var (sc, wc) = _w.PurseFor(b, 1);
                string label = b.IsMainEvent ? "Main event" : i == 1 && b.Segment == CardSegment.MainCard ? "Co-main" : "";
                Console.WriteLine($"  {i + 1,2}. {label,-10} {a.FullName} ({a.Record}) vs {c.FullName} ({c.Record}), {b.WeightClass}, {b.Rounds} rounds{(b.TitleFight ? ", TITLE" : "")}");
                Console.WriteLine($"                 {FanLine(_w.Fans(a, c, b.TitleFight))}");
                Console.WriteLine(_ui.Dim($"                 Purses: {a.LastName} ${sa:N0} + ${wa:N0} to win, {c.LastName} ${sc:N0} + ${wc:N0} to win"));
            }
            PrintMoney(_w.Project(e), "Projected", e);
        }

        private string WhenText(int week) => $"year {week / 52 + 1}, week {week % 52 + 1}";

        /// <summary>Parses "6" (weeks out) or "Y2W10" / "w10" (a date) into an absolute week.</summary>
        private int ParseWhen(string s)
        {
            s = s.Trim().ToLowerInvariant();
            if (s.StartsWith("+")) s = s[1..];
            if (int.TryParse(s, out int weeksOut)) return _w.Week + weeksOut;
            int year = _w.Year, wk;
            var parts = s.Split('w', StringSplitOptions.RemoveEmptyEntries);
            if (s.StartsWith("y")) { year = int.Parse(parts[0].TrimStart('y')); wk = int.Parse(parts[1]); }
            else wk = int.Parse(parts[0]);
            int abs = (year - 1) * 52 + (wk - 1);
            if (abs <= _w.Week && !s.StartsWith("y")) abs += 52; // "w10" means the next week 10
            return abs;
        }

        private void EventsCmd()
        {
            var list = _w.Upcoming.OrderBy(e => e.Week).ToList();
            if (list.Count == 0) { Console.WriteLine("No events booked. Try `book`."); return; }
            foreach (var e in list)
                Console.WriteLine($"  #{e.Id,-3} {e.Name,-24} {WhenText(e.Week)} ({e.Week - _w.Week} weeks out)  {e.Venue.Name,-15} {e.Bouts.Count,2} bouts{(e == Next ? "  <- working on this one" : "")}");
            Console.WriteLine(_ui.Dim("  Switch with `event <#>`."));
        }

        private void EventCmd(string arg)
        {
            var e = int.TryParse(arg.TrimStart('#'), out int id) ? _w.Upcoming.FirstOrDefault(x => x.Id == id) : null;
            if (e == null) { Console.WriteLine("Usage: event <# from events>"); return; }
            _selected = e.Id;
            CardCmd();
        }

        private void Done(string? err, string ok) => Console.WriteLine(err ?? ok);

        private bool BoutIndex(string s, out int i) { i = (int.TryParse(s.TrimStart('#'), out int n) ? n : 0) - 1; return i >= 0; }

        private void EditCmd(string cmd, string[] args)
        {
            var e = Next;
            if (e == null) { Console.WriteLine("Book an event first."); return; }
            try
            {
                switch (cmd)
                {
                    case "name": Done(_w.Rename(e, string.Join(' ', args)), $"The event is now called {e.Name}."); break;
                    case "date":
                        int week = ParseWhen(args[0]);
                        Done(_w.Reschedule(e, week, args.Length > 1 && args[1] == "drop"), $"{e.Name} is now {WhenText(e.Week)}.");
                        break;
                    case "venue": Done(_w.SetVenue(e, Venue.All[int.Parse(args[0]) - 1]), $"{e.Name} is now at a {e.Venue.Name.ToLowerInvariant()}."); break;
                    case "bonuses":
                        int count = args.Length > 2 ? int.Parse(args[2]) : e.PotnCount;
                        Done(_w.SetBonuses(e, Money(args[0]), Money(args[1]), count), $"Bonuses set: ${e.FotnBonus:N0} Fight of the Night each, {e.PotnCount} x ${e.PotnBonus:N0} Performance of the Night.");
                        break;
                    case "move":
                        if (!BoutIndex(args[0], out int from) || !BoutIndex(args[1], out int to)) { Console.WriteLine("Usage: move <bout #> <new position #>"); return; }
                        Done(_w.MoveBout(e, from, to), "Moved."); CardOrder(e);
                        break;
                    case "segment":
                        if (!BoutIndex(args[0], out int si)) { Console.WriteLine("Usage: segment <bout #> main|prelims|early"); return; }
                        var seg = args[1].StartsWith("m") ? CardSegment.MainCard : args[1].StartsWith("e") ? CardSegment.EarlyPrelims : CardSegment.Prelims;
                        Done(_w.SetSegment(e, si, seg), $"Moved to the {SegName(seg).ToLowerInvariant()}."); CardOrder(e);
                        break;
                    case "rounds":
                        if (!BoutIndex(args[0], out int ri)) { Console.WriteLine("Usage: rounds <bout #> 3|5"); return; }
                        Done(_w.SetRounds(e, ri, int.Parse(args[1])), $"That bout is now {args[1]} rounds.");
                        break;
                    case "purse":
                        // purse <bout #> <a|b> <show> <win>
                        if (args.Length < 4 || !BoutIndex(args[0], out int pi)) { Console.WriteLine("Usage: purse <bout #> a|b <show$> <win$>"); return; }
                        int side = args[1].ToLowerInvariant() == "b" ? 1 : 0;
                        Done(_w.SetPurse(e, pi, side, Money(args[2]), Money(args[3])), "Purse set.");
                        break;
                    case "remove":
                        if (!BoutIndex(args[0], out int di)) { Console.WriteLine("Usage: remove <bout #>"); return; }
                        Done(_w.RemoveBout(e, di), "Bout removed."); CardOrder(e);
                        break;
                    case "cancel":
                        string name = e.Name;
                        Done(_w.CancelEvent(e), $"{name} is cancelled.");
                        break;
                }
            }
            catch (Exception ex) when (ex is FormatException || ex is IndexOutOfRangeException || ex is ArgumentException)
            {
                Console.WriteLine("That didn't work. Type help for the command format.");
            }
        }

        private static int Money(string s) => int.Parse(s.TrimStart('$').Replace(",", "").Replace("k", "000"));

        private void CardOrder(FightNight e)
        {
            for (int i = 0; i < e.Bouts.Count; i++)
            {
                var b = e.Bouts[i];
                Console.WriteLine($"  {i + 1,2}. {SegName(b.Segment),-13} {_w.FighterById(b.AId)!.LastName} vs {_w.FighterById(b.BId)!.LastName}{(b.IsMainEvent ? "  (main event)" : "")}");
            }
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
            Console.WriteLine($"    Medicals       -${f.Medicals,11:N0}   commission medicals");
            Console.WriteLine($"    Sanctioning    -${f.Sanctioning,11:N0}");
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
                var drama = _w.DramaOf(e, b);
                var top = drama.Highlights.Where(h => h.Kind != "finish").Take(2).Select(h => $"R{h.Round} {h.Clock} {h.Text}").ToList();
                if (drama.Excitement > 0 || top.Count > 0)
                    Console.WriteLine(_ui.Dim($"       Excitement {drama.Excitement}/100, {drama.Swings} momentum swing{(drama.Swings == 1 ? "" : "s")}{(top.Count > 0 ? ". " + string.Join("  ", top) : "")}"));
                // Only the choices that visibly changed something; `watch` has the full breakdown.
                foreach (var x in _w.Insights(b).Where(x => x.Kind != "Coach" && (x.Verdict != 0 || !x.Text.StartsWith("Natural game"))).Take(3))
                    Console.WriteLine(_ui.Dim($"       {(x.Verdict > 0 ? "+" : x.Verdict < 0 ? "-" : "·")} {x.Text}"));
            }
            if (e.Finances != null) PrintMoney(e.Finances, "Final", e);
        }

        private void WatchCmd(string arg)
        {
            var e = _w.LastPlayerEvent;
            if (e == null || !int.TryParse(arg, out int n) || n < 1 || n > e.Bouts.Count) { Console.WriteLine("Usage: watch <bout # from results>"); return; }
            var b = e.Bouts[n - 1];
            if (b.Cancelled) { Console.WriteLine("That one never happened."); return; }
            var a = _w.FighterById(b.AId)!; var c = _w.FighterById(b.BId)!;
            var drama = _w.DramaOf(e, b);
            for (int k = 0; k < b.Log.Count; k++)
            {
                var ev = b.Log[k];
                if (ev.Importance < 1 && ev.Kind != EventKind.RoundStart && drama.Crowd[k] == null) continue;
                if (ev.Importance >= 1 || ev.Kind == EventKind.RoundStart)
                    Console.WriteLine(ev.Kind == EventKind.FightStart || ev.Kind == EventKind.Scorecards ? ev.Text : ev.Kind == EventKind.RoundStart ? _ui.Bold($"=== {ev.Text} ===") : ev.Kind == EventKind.CornerAdvice ? "         " + _ui.Dim(ev.Text) : $"{_ui.Dim($"R{ev.Round} {ev.Clock}")}  {ev.Text}");
                if (drama.Crowd[k] != null) Console.WriteLine("         " + _ui.Dim("CROWD: " + drama.Crowd[k]));
                if (ev.Kind == EventKind.RoundEnd) Console.WriteLine($"         Momentum  {a.LastName} {Drama.Bar(drama.Momentum[k])} {c.LastName}");
            }
            if (drama.Highlights.Count > 0)
            {
                Console.WriteLine(_ui.Bold("Highlights"));
                foreach (var h in drama.Highlights) Console.WriteLine($"  R{h.Round} {h.Clock}  {h.Text}");
            }
            Console.WriteLine(_ui.Bold("Why it went this way"));
            foreach (var x in _w.Insights(b)) Console.WriteLine($"  {(x.Verdict > 0 ? "+" : x.Verdict < 0 ? "-" : "·")} {x.Text}");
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

            // You start with nothing: sign a roster from free agency, buy a belt, sponsor a gym.
            Cmd("fa lightweight");
            foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
            {
                var picks = w.FreeAgents.Where(f => f.WeightClass == wc && f.Attributes.Overall >= 42 && Agents.AskingShow(f, false) <= 3_500)
                    .OrderByDescending(f => f.Attributes.Overall).Take(wc == WeightClass.Lightweight ? 3 : 2).ToList();
                foreach (var f in picks)
                {
                    Cmd($"sign {f.FullName} {Agents.RoundMoney(Agents.AskingShow(f, false) * 0.9)} {Agents.RoundMoney(Agents.AskingWin(f, false) * 0.9)} {GameWorld.PreferredLength(f)}");
                    if (play._counter != null) Cmd("accept");
                }
            }
            Cmd("belts");
            Cmd("buybelt lightweight");
            var gym = w.Camps.Where(c => c.RegionId == w.Player.HomeRegionId).OrderByDescending(c => c.Quality).First();
            Cmd("gyms mine");
            Cmd($"sponsor {gym.Name} {GameWorld.SponsorRate(gym)}");
            Cmd("status");

            for (int ev = 0; ev < 4; ev++)
            {
                int price = 35 + ev * 5;
                int venue = 1;
                // Book on a date, give it a name; the first card gets generous bonuses to see what they do.
                Cmd(ev == 0 ? $"book Y{w.Year}W{(w.Week + 4) % 52 + 1} {venue} {price}" : $"book 4 {venue} {price}");
                Cmd($"name {new[] { "DEFY 1: Genesis", "DEFY 2: Bad Blood", "DEFY 3: Rising", "DEFY 4: Reckoning" }[ev]}");
                if (ev == 0) Cmd($"bonuses {w.PerformanceBonus(w.Player) / 2} {w.PerformanceBonus(w.Player) / 2} 1");
                // Auto matchmaking: best available pair per division, main event the biggest draw.
                var e = play.Next!;
                var pairs = new List<(Fighter, Fighter, bool)>();
                foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
                {
                    var avail = w.Rankings(w.Player, wc).Where(f => w.Available(f, e.Week) && w.ContractOf(f.Id)!.FightsLeft > 0).ToList();
                    if (avail.Count >= 2) pairs.Add((avail[0], avail[1], w.OwnsBelt(w.Player, wc) && !w.Player.Champions.ContainsKey(wc) && w.Rankings(w.Player, wc).Count >= 3));
                }
                if (ev == 0) Cmd("wants");
                int n = 0;
                foreach (var (a, b, title) in pairs.OrderByDescending(p => w.BoutDraw(p.Item1, p.Item2, p.Item3)).Take(5))
                {
                    // Biggest draws on the main card, the rest on the prelims.
                    Cmd($"bout {a.FullName} vs {b.FullName}{(title ? " title" : "")}{(n++ >= 4 && !title ? " prelims" : "")}");
                    if (play._pending != null)
                    {
                        // Haggle a little on the first demand of the season, pay in full after that.
                        var pr = play._pending;
                        Cmd(ev == 0 ? $"pay {Agents.RoundMoney(pr.AnswerA.ExtraPurse * 0.85)} {Agents.RoundMoney(pr.AnswerB.ExtraPurse * 0.85)}" : "pay");
                    }
                }
                if (ev == 1 && e.Bouts.Count >= 3)
                {
                    // Swap the co-main and the third bout, give the main event a raise, make bout 3 a five-rounder.
                    Cmd("move 3 2");
                    var (show, win) = w.PurseFor(e.Bouts[0], 0);
                    Cmd($"purse 1 a {show + 2000} {win + 2000}");
                    Cmd("rounds 3 5");
                }
                // Corner and game plan for the main event: the bigger puncher stands and bangs, the corner chases the finish.
                if (e.Bouts.Count > 0)
                {
                    var mainA = w.FighterById(e.Bouts[0].AId)!;
                    Cmd($"plan 1 a {(mainA.Attributes.GrapplingOverall > mainA.Attributes.StrikingOverall ? "wrestle" : "keepitstanding")} {(ev % 2 == 0 ? "chasethefinish" : "protectthelead")}");
                }
                // A bigger room only if it would make more money than the hall.
                if (w.Player.Reputation >= 30)
                {
                    long hall = w.Project(e).Profit;
                    w.SetVenue(e, Venue.All[1]);
                    long theater = w.Project(e).Profit;
                    w.SetVenue(e, Venue.All[0]);
                    if (theater > hall) Cmd("venue 2");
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
                var fa = w.FreeAgents.Where(f => f.WeightClass == thin).OrderByDescending(f => f.Attributes.Overall).FirstOrDefault(f => Agents.AskingShow(f, false) < 4_000);
                if (fa != null)
                {
                    // Open low, then take the agent's counter if they make one.
                    Cmd($"sign {fa.FullName} {Agents.RoundMoney(Agents.AskingShow(fa, false) * 0.85)} {Agents.RoundMoney(Agents.AskingWin(fa, false) * 0.85)} {GameWorld.PreferredLength(fa)}");
                    if (play._counter != null) Cmd("accept");
                }
                Cmd("week 2");
                // Answer the inbox like a careful owner: take money offers, protect stars, skip the extras.
                if (w.OpenDecisions.Any())
                {
                    Cmd("inbox");
                    foreach (var d in w.OpenDecisions.ToList())
                        Cmd($"decide {d.Id} {(d.Kind == "Sponsor" || d.Kind == "TvDeal" || d.Kind == "Tampering" || d.Kind == "Bailout" ? 1 : d.Default + 1)}");
                }
            }
            Cmd("sponsors");
            Cmd("goals");
            Cmd("coaches");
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
            Cmd("gyms mine");
            Cmd("referrals");
            Cmd("stories all");
            Cmd("status");
        }
    }
}
