using DefyMma.Core.Fighters;
using DefyMma.Core.Game;

namespace DefyMma.Cli
{
    /// <summary>
    /// A playable console mode for camps, scouts and recruiting. Type `help` for commands.
    /// Also drives the scripted demo used for the sample output.
    /// </summary>
    public sealed partial class Play
    {
        private readonly GameWorld _w;
        private readonly Ui _ui;
        private readonly bool _debug;
        private int _newsShown;

        public Play(GameWorld world, Ui ui, bool debug)
        {
            _w = world;
            _ui = ui;
            _debug = debug;
        }

        public void Loop()
        {
            Console.WriteLine(_ui.Bold("DEFY MMA: camps, scouts and recruiting"));
            Console.WriteLine("Type help for commands.");
            PrintNews();
            Status();
            while (true)
            {
                Console.Write($"\n[Y{_w.Year} W{_w.WeekOfYear}] > ");
                var line = Console.ReadLine();
                if (line == null) return;
                line = line.Trim();
                if (line.Length == 0) continue;
                if (line == "quit" || line == "exit") return;
                try { Run(line); }
                catch (Exception e) { Console.WriteLine($"That didn't work: {e.Message}"); }
            }
        }

        public void Run(string line)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string cmd = parts[0].ToLowerInvariant();
            string rest = string.Join(' ', parts.Skip(1));
            switch (cmd)
            {
                case "help": Help(); break;
                case "status": Status(); break;
                case "camps": Camps(rest); break;
                case "camp": Camp(rest); break;
                case "scouts": ScoutList(); break;
                case "hire": Hire(rest); break;
                case "fire": Fire(rest); break;
                case "send": Send(parts.Skip(1).ToArray()); break;
                case "week": case "next": Advance(parts.Length > 1 ? int.Parse(parts[1]) : 1); break;
                case "top": Top(); break;
                case "report": Report(rest); break;
                case "star": Star(rest); break;
                case "offer": OfferCmd(parts.Skip(1).ToArray(), confirm: true); break;
                case "offer-preview": OfferCmd(parts.Skip(1).ToArray(), confirm: false, send: false); break;
                case "prospects": Prospects(); break;
                case "news": AllNews(parts.Length > 1 ? int.Parse(parts[1]) : 15); break;
                case "roster": RosterCmd(rest); break;
                case "rankings": RankingsCmd(rest); break;
                case "fa": FreeAgentsCmd(rest); break;
                case "fighter": FighterCmd(rest); break;
                case "sign": SignCmd(parts.Skip(1).ToArray()); break;
                case "release": ReleaseCmd(rest); break;
                case "venues": VenuesCmd(); break;
                case "book": BookCmd(parts.Skip(1).ToArray()); break;
                case "bout": BoutCmd(rest); break;
                case "card": CardCmd(); break;
                case "events": EventsCmd(); break;
                case "event": EventCmd(rest); break;
                case "name": case "date": case "venue": case "bonuses": case "move": case "segment":
                case "rounds": case "purse": case "remove": case "cancel":
                    EditCmd(cmd, parts.Skip(1).ToArray()); break;
                case "pay": PayCmd(parts.Skip(1).ToArray()); break;
                case "drop": _pending = null; Console.WriteLine("Dropped."); break;
                case "accept": AcceptCmd(); break;
                case "wants": WantsCmd(rest); break;
                case "stories": StoriesCmd(rest); break;
                case "belts": BeltsCmd(); break;
                case "buybelt": BuyBeltCmd(rest); break;
                case "gyms": GymsCmd(rest); break;
                case "sponsor": SponsorCmd(parts.Skip(1).ToArray()); break;
                case "referrals": ReferralsCmd(); break;
                case "promotions": PromotionsCmd(); break;
                case "world": WorldCmd(rest); break;
                case "p4p": P4PCmd(); break;
                case "market": MarketCmd(); break;
                case "buyout": BuyoutCmd(parts.Skip(1).ToArray()); break;
                case "press": PressCmd(rest); break;
                case "read": ReadCmd(rest); break;
                case "history": HistoryCmd(rest); break;
                case "price": PriceCmd(parts.Skip(1).ToArray()); break;
                case "results": ResultsCmd(); break;
                case "watch": WatchCmd(rest); break;
                case "inbox": InboxCmd(); break;
                case "decide": DecideCmd(parts.Skip(1).ToArray()); break;
                case "coaches": CoachesCmd(rest); break;
                case "hirecoach": HireCoachCmd(rest, true); break;
                case "firecoach": HireCoachCmd(rest, false); break;
                case "assign": AssignCmd(rest); break;
                case "plan": PlanCmd(parts.Skip(1).ToArray()); break;
                case "sponsors": case "tv": SponsorsCmd(); break;
                case "goals": GoalsCmd(); break;
                case "retired": RetiredCmd(); break;
                case "region": RegionCmd(rest); break;
                default: Console.WriteLine("Unknown command. Type help."); break;
            }
        }

        private void Help()
        {
            Console.WriteLine(@"  status                     money, costs, scouts and prospects
  camps [country]            list training camps
  camp <name>                kids at a camp and what you know about them
  scouts                     your scouts and scouts for hire
  hire <number>              hire a scout from the market list
  fire <scout name>          let a scout go
  send <scout #> <camp>      send one of your scouts to a camp
  week [n]                   advance n weeks (default 1)
  top                        best prospects your scouts have seen
  report <kid>               full scouting report on a kid
  star <kid>                 add a kid to your watch list
  offer <kid> <$/week> [move <camp>] [promise title|main]
                             preview a development deal, then send it
  prospects                  kids signed to you
  news [n]                   recent news

  roster [class]             your pro fighters
  rankings <class> [promo]   division rankings and champion
  fa [class]                 free agents
  fighter <name>             a pro's profile, contract and asking price
  sign <name> <show$> <win$> <fights>   offer a pro contract (agents counter; lowball too often and they hang up)
  accept                     take the agent's last counter-offer
  release <name>             cut a fighter
  venues                     where you can hold events
  book <weeks out | Y2W10> <venue #> <ticket $> [ppv <price>]   announce a fight night on a date
  wants [class]              the fights fans want most, and what your fighters are asking for
  events / event <#>         your booked events; pick which one you're working on
  name <text>                name the event
  date <weeks out | Y2W10> [drop]   move the event (drop bouts whose fighters can't make it)
  venue <#>                  change venue
  bonuses <fotn$> <potn$> [count]   night bonuses: Fight of the Night (each fighter), Performance of the Night
  bout <a> vs <b> [title] [prelims|early]   offer a bout; each fighter accepts, asks for more money, or ducks it
  move <bout #> <position #> reorder the card (top is the main event)
  segment <bout #> main|prelims|early   move a bout between main card and prelims
  rounds <bout #> 3|5        set the rounds for a non-title bout
  purse <bout #> a|b <show$> <win$>   pay a fighter more than their contract for this bout
  remove <bout #>            take a bout off the card
  cancel                     cancel the event (costs you inside 3 weeks)
  pay [<$a> <$b>]            meet (or haggle) their purse demands to close the bout
  drop                       walk away from a bout waiting on money
  belts / buybelt <class>    title belts from the sanctioning body: buy one per division, yours forever
  gyms [country|mine]        gyms, what sponsoring them costs, and how they feel about you
  sponsor <gym> <$/week>     sponsor a gym (0 to stop)
  referrals                  fighters gyms have sent you
  promotions                 you and the rival promotions
  world <class>              world rankings across every promotion
  p4p                        pound-for-pound list
  market                     contract watch: deals ending, free agents, rival bids
  buyout <name> [terms]      buy a fighter out of a rival contract (quote first, then terms)
  stories [all]              storylines on your roster (or around the sport)
  press [n]                  latest headlines: previews, press conferences, recaps, callouts
  read [#]                   read a press story in full
  history <name>             a fighter's pro fights and past stories
  card                       the upcoming card and projected money
  price <ticket $> [ppv <price>]   change prices for the upcoming card
  results                    last fight night: results, awards, money
  watch <bout #>             replay a bout from the last fight night

  inbox / decide <#> <opt>   decisions waiting on you: fighter asks, injuries, media, sponsor and TV offers
  coaches [country|gym]      your team coaches, coaches for hire, and gym coaches
  hirecoach / firecoach <name>   put a coach on (or off) your staff
  assign <fighter> to <coach|none>   who trains a fighter and works their corner
  plan <bout #> a|b <style> [corner]   game plan (natural, pressure, counter, wrestle, keepitstanding, submissions)
                             and corner (adapt, staythecourse, protectthelead, chasethefinish)
  sponsors / tv              brand deals, your TV deal, and what you owe Rubio
  goals                      long-term goals and their rewards
  retired                    fighters who have hung up the gloves
  region [country]           take the upcoming event on the road
  quit");
        }

        // ------------------------------------------------------------------ views

        public void Status()
        {
            var p = _w.Player;
            Console.WriteLine(_ui.Bold($"\n{p.Name}  Year {_w.Year}, week {_w.WeekOfYear}"));
            Console.WriteLine($"  Bank ${p.Money:N0} (backed by {GameWorld.InvestorName})   costs ${_w.WeeklyCosts:N0}/week   reputation {p.Reputation}");
            Console.WriteLine($"  Belts owned: {(p.Belts.Count == 0 ? "none yet (see `belts`)" : string.Join(", ", p.Belts))}   gyms sponsored: {_w.Sponsorships.Count}");
            Console.WriteLine($"  Scouts: {string.Join("; ", _w.Scouts.Select((s, i) => $"{i + 1}. {s.Name} at {CampName(s.CampId)}"))}");
            Console.WriteLine($"  Prospects signed: {p.Deals.Count}   pro roster: {p.Contracts.Count}   champions: {p.Champions.Count} of 8   events held: {p.EventsHeld}");
            Console.WriteLine($"  Overhead ${_w.Overhead:N0}/week   sponsors {_w.SponsorDeals.Count}   TV: {(_w.Tv?.Network ?? "none (streaming only)")}{(_w.Debt > 0 ? $"   owe {GameWorld.InvestorName} ${_w.Debt:N0}" : "")}   inbox {_w.OpenDecisions.Count()}");
            if (_w.Bankrupt) Console.WriteLine(_ui.Bold("  BANKRUPT. Game over."));
            var next = _w.Upcoming.OrderBy(e => e.Week).FirstOrDefault();
            if (next != null) Console.WriteLine($"  Next event: {next.Name} in {next.Week - _w.Week} weeks, {next.Bouts.Count} bouts booked");
        }

        private string CampName(string? id) => id == null ? "home (unassigned)" : _w.Camps.First(c => c.Id == id).Name;

        private void Camps(string country)
        {
            var list = _w.Camps.Where(c => country.Length == 0 || c.Country.Contains(country, StringComparison.OrdinalIgnoreCase)).ToList();
            Console.WriteLine(_ui.Dim($"  {"Camp",-30} {"Country",-15} {"Teaches",-12} {"Coaching",-12} {"Kids",4}  Your scout"));
            foreach (var c in list)
            {
                var scout = _w.Scouts.FirstOrDefault(s => s.CampId == c.Id);
                Console.WriteLine($"  {c.Name,-30} {c.Country,-15} {FighterGenerator.StyleName(c.Style),-12} {c.QualityLabel,-12} {c.Kids.Count,4}  {scout?.Name}");
            }
        }

        private void Camp(string q)
        {
            var c = _w.FindCamp(q);
            if (c == null) { Console.WriteLine("No camp by that name. Try `camps`."); return; }
            Console.WriteLine(_ui.Bold($"{c.Name}, {c.City}, {c.Country}"));
            Console.WriteLine($"  Teaches {FighterGenerator.StyleName(c.Style)}. Coaching: {c.QualityLabel}.");
            Console.WriteLine(_ui.Dim($"  {"Kid",-26} {"Age",3} {"Style",-12} {"Class",-16} {"Amateur",7}  {"Potential",-11} {"Seen",-5} Status"));
            foreach (var k in c.Kids.OrderByDescending(k => _w.Intel.TryGetValue(k.Id, out var i) ? i.Potential.Mean : -1).ThenByDescending(k => k.Age))
                Console.WriteLine($"  {Row(k)}");
        }

        private string Row(Fighter k)
        {
            _w.Intel.TryGetValue(k.Id, out var i);
            string pot = i == null || i.Looks == 0 ? "?" : Scouting.PotentialText(i);
            string seen = i == null ? "" : i.ConfidenceLabel;
            var deal = _w.DealFor(k.Id);
            string status = deal != null ? $"signed: {_w.PromotionOf(deal).Name}" : _w.Offers.Any(o => o.FighterId == k.Id) ? "offers pending" : "";
            if (i?.Starred == true) status = "* " + status;
            string truth = _debug ? _ui.Dim($"  [true POT {k.Potential}]") : "";
            return $"{k.FullName,-26} {k.Age,3} {k.Style,-12} {k.WeightClass,-16} {k.AmateurRecord,7}  {pot,-11} {seen,-5} {status}{truth}";
        }

        private void ScoutList()
        {
            Console.WriteLine(_ui.Bold("Your scouts"));
            for (int i = 0; i < _w.Scouts.Count; i++) Console.WriteLine($"  {i + 1}. {ScoutRow(_w.Scouts[i])}  at {CampName(_w.Scouts[i].CampId)}");
            Console.WriteLine(_ui.Bold("For hire"));
            for (int i = 0; i < _w.ScoutMarket.Count; i++) Console.WriteLine($"  {i + 1}. {ScoutRow(_w.ScoutMarket[i])}");
        }

        private string ScoutRow(Scout s)
        {
            string home = _w.Regions.First(r => r.Id == s.HomeRegionId).Country;
            return $"{s.Name,-24} {s.SkillLabel,-6} {s.SpecialtyLabel,-14} knows {home,-15} ${s.WeeklySalary,5:N0}/wk";
        }

        private void Top()
        {
            var seen = _w.Intel.Values.Where(i => i.Looks > 0).OrderByDescending(i => i.Potential.Mean).Take(15).ToList();
            if (seen.Count == 0) { Console.WriteLine("Your scouts haven't filed any reports yet. Send them to a camp and advance a week."); return; }
            Console.WriteLine(_ui.Dim($"  {"Kid",-26} {"Age",3} {"Style",-12} {"Class",-16} {"Amateur",7}  {"Potential",-11} {"Seen",-5} Status"));
            foreach (var i in seen)
            {
                var k = _w.FighterById(i.FighterId);
                if (k != null) Console.WriteLine($"  {Row(k)}");
            }
        }

        private Fighter? Kid(string q)
        {
            var found = _w.Find(q);
            if (found.Count == 1) return found[0];
            Console.WriteLine(found.Count == 0 ? "No kid by that name." : $"Which one? {string.Join(", ", found.Take(8).Select(f => f.FullName))}");
            return null;
        }

        public void Report(string q)
        {
            var k = Kid(q);
            if (k == null) return;
            var camp = _w.CampOf(k)!;
            var i = _w.IntelFor(k.Id);
            Console.WriteLine(_ui.Bold($"{k.FullName}, {k.Age}, {camp.Name} ({camp.City})"));
            Console.WriteLine($"  {k.Style}, {k.WeightClass}, {k.Stance}, {Height(k.HeightCm)}{(k.Age < 18 ? " (projected)" : "")}, amateur record {k.AmateurRecord}");
            if (i.Looks == 0) { Console.WriteLine("  None of your scouts have seen this kid yet."); return; }
            Console.WriteLine($"  Potential: {_ui.Bold(Scouting.PotentialText(i))}   confidence: {i.ConfidenceLabel} ({i.Looks} looks, last by {i.LastScout} in week {i.LastSeenWeek % 52 + 1})");
            foreach (AttrGroup g in Enum.GetValues(typeof(AttrGroup)))
            {
                var (lo, hi) = i.Group(g).Range();
                Console.WriteLine($"  {g,-10} {lo,3} to {hi,-3}" + (_debug ? _ui.Dim($"  [true {Scouting.GroupValue(k.Attributes, g)}]") : ""));
            }
            Console.WriteLine($"  Traits spotted: {(i.KnownTraits.Count == 0 ? "none yet" : string.Join(", ", i.KnownTraits.Select(ReportWriter.TraitName)))}");
            Console.WriteLine($"  \"{i.LastReport}\"");
            Console.WriteLine($"  Family is asking about ${Recruiting.AskingStipend(k):N0} a week.");
            var deal = _w.DealFor(k.Id);
            if (deal != null) Console.WriteLine($"  Signed with {_w.PromotionOf(deal).Name} at ${deal.WeeklyStipend:N0}/week.");
            foreach (var o in _w.Offers.Where(o => o.FighterId == k.Id))
                Console.WriteLine($"  Offer on the table from {_w.PromotionById(o.PromotionId).Name}" + (o.PromotionId == _w.Player.Id ? $": ${o.WeeklyStipend:N0}/week" : ""));
            if (_debug) Console.WriteLine(_ui.Dim($"  [true potential {k.Potential}, traits {World.Traits(k)}]"));
        }

        private static string Height(int cm) { int i = (int)Math.Round(cm / 2.54); return $"{i / 12}'{i % 12}\""; }

        private void Star(string q)
        {
            var k = Kid(q);
            if (k == null) return;
            var i = _w.IntelFor(k.Id);
            i.Starred = !i.Starred;
            Console.WriteLine(i.Starred ? $"Watching {k.FullName}. You'll hear about their bouts and any offers." : $"Stopped watching {k.FullName}.");
        }

        private void Prospects()
        {
            var p = _w.Player;
            if (p.Deals.Count == 0) { Console.WriteLine("No prospects signed yet."); return; }
            foreach (var d in p.Deals)
            {
                var k = _w.FighterById(d.FighterId);
                if (k == null) continue;
                Console.WriteLine($"  {Row(k)}   ${d.WeeklyStipend:N0}/wk{(d.Promise == Promise.None ? "" : $", promised {d.Promise}")}");
            }
        }

        // ------------------------------------------------------------------ actions

        private void Hire(string arg)
        {
            if (!int.TryParse(arg, out int n) || n < 1 || n > _w.ScoutMarket.Count) { Console.WriteLine("Use the number from the `scouts` list."); return; }
            Console.WriteLine(_w.Hire(_w.ScoutMarket[n - 1]));
        }

        private void Fire(string q)
        {
            var s = _w.Scouts.FirstOrDefault(x => x.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
            Console.WriteLine(s == null ? "No scout by that name." : _w.Fire(s));
        }

        private void Send(string[] args)
        {
            if (args.Length < 2 || !int.TryParse(args[0], out int n) || n < 1 || n > _w.Scouts.Count) { Console.WriteLine("Usage: send <scout #> <camp>"); return; }
            var camp = _w.FindCamp(string.Join(' ', args.Skip(1)));
            Console.WriteLine(camp == null ? "No camp by that name. Type camps to see them all." : _w.AssignScout(_w.Scouts[n - 1], camp));
        }

        public void OfferCmd(string[] args, bool confirm, bool send = true)
        {
            int numAt = Array.FindIndex(args, a => int.TryParse(a.TrimStart('$'), out _));
            if (numAt < 1) { Console.WriteLine("Usage: offer <kid> <$/week> [move <camp>] [promise title|main]"); return; }
            var k = Kid(string.Join(' ', args.Take(numAt)));
            if (k == null) return;
            int stipend = int.Parse(args[numAt].TrimStart('$'));
            DefyMma.Core.Game.Camp? move = null;
            var promise = Promise.None;
            for (int i = numAt + 1; i < args.Length; i++)
            {
                if (args[i] == "promise" && i + 1 < args.Length)
                    promise = args[++i].StartsWith("t") ? Promise.TitleShotBy25 : Promise.MainEventBy23;
                else if (args[i] == "move")
                {
                    var name = string.Join(' ', args.Skip(i + 1).TakeWhile(a => a != "promise"));
                    move = _w.FindCamp(name);
                    i += name.Split(' ').Length;
                    if (move == null) { Console.WriteLine($"No camp called {name}."); return; }
                }
            }

            var preview = _w.Preview(k, stipend, move, promise);
            if (!preview.Ok) { Console.WriteLine(preview.Message); return; }
            Console.WriteLine($"  {k.FullName} would be: {_ui.Bold(preview.Interest)}");
            foreach (var (reason, value) in preview.Reasons.OrderByDescending(r => Math.Abs(r.value)))
                Console.WriteLine($"    {(value >= 0 ? "+" : "-")} {reason}");
            if (!send) return;
            if (confirm)
            {
                Console.Write("  Send it? (y/n) ");
                var answer = Console.ReadLine();
                if (answer == null || !answer.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("  Offer not sent."); return; }
            }
            Console.WriteLine("  " + _w.MakeOffer(k, stipend, move, promise).Message);
        }

        public void Advance(int weeks)
        {
            for (int i = 0; i < weeks; i++) _w.AdvanceWeek();
            PrintNews();
        }

        private void PrintNews()
        {
            foreach (var n in _w.News.Skip(_newsShown))
                Console.WriteLine($"  {_ui.Dim($"Y{n.Week / 52 + 1} W{n.Week % 52 + 1}")}  {(n.Important ? _ui.Bold(n.Text) : n.Text)}");
            _newsShown = _w.News.Count;
        }

        private void AllNews(int n)
        {
            foreach (var item in _w.News.Skip(Math.Max(0, _w.News.Count - n)))
                Console.WriteLine($"  {_ui.Dim($"Y{item.Week / 52 + 1} W{item.Week % 52 + 1}")}  {item.Text}");
        }

        // ------------------------------------------------------------------ scripted demo

        /// <summary>Plays the opening months on autopilot and prints what a player would see.</summary>
        public static void Demo(GameWorld w, Ui ui)
        {
            var play = new Play(w, ui, debug: false);
            void Cmd(string c) { Console.WriteLine(); Console.WriteLine(ui.Bold("> " + c)); play.Run(c); }

            play.PrintNews();
            Cmd("status");
            Cmd("scouts");
            var targets = w.Camps.OrderByDescending(c => c.Quality).Take(2).ToList();
            Cmd($"send 1 {targets[0].Name}");
            Cmd($"send 2 {targets[1].Name}");
            Cmd("week 4");
            Cmd($"camp {targets[0].Name}");
            Cmd("week 4");
            Cmd("top");

            var best = w.Intel.Values.Where(i => i.Looks > 0 && w.DealFor(i.FighterId) == null && !w.Offers.Any(o => o.FighterId == i.FighterId))
                .OrderByDescending(i => i.Potential.Mean).Select(i => w.FighterById(i.FighterId)).FirstOrDefault(f => f != null);
            if (best != null)
            {
                Cmd($"report {best.FullName}");
                int ask = Recruiting.AskingStipend(best);
                Cmd($"offer-preview {best.FullName} {ask / 2}");
                Console.WriteLine();
                Console.WriteLine(ui.Bold($"> offer {best.FullName} {ask * 13 / 10 / 10 * 10} promise title"));
                play.OfferCmd($"{best.FullName} {ask * 13 / 10 / 10 * 10} promise title".Split(' '), confirm: false);
            }
            Cmd("week 3");
            Cmd("prospects");
            Cmd("week 20");
            Cmd("status");

            // Show how close the scouts were. The game never shows this; it's here to check the fog.
            Console.WriteLine();
            Console.WriteLine(ui.Bold("Behind the curtain: what your scouts think vs the hidden truth"));
            foreach (var i in w.Intel.Values.Where(i => i.Looks > 0).OrderByDescending(i => i.Potential.Mean).Take(10))
            {
                var k = w.FighterById(i.FighterId);
                if (k == null) continue;
                Console.WriteLine($"  {k.FullName,-26} scouts say {Scouting.PotentialText(i),-10} ({i.Looks} looks)   truth {Scouting.Grade(k.Potential),-2} ({k.Potential})   traits found {i.KnownTraits.Count} of {k.Traits.Count}");
            }
        }
    }
}
