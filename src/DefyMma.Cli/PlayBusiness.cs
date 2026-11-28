using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;

namespace DefyMma.Cli
{
    /// <summary>Console commands for the inbox, coaches, game plans, sponsors, TV, goals and retirements.</summary>
    public sealed partial class Play
    {
        private void InboxCmd()
        {
            var open = _w.OpenDecisions.ToList();
            if (open.Count == 0) { Console.WriteLine(_ui.Dim("  Nothing waiting on you.")); return; }
            foreach (var d in open)
            {
                Console.WriteLine(_ui.Bold($"  [{d.Id}] {d.Title}") + _ui.Dim($"  (answer by week {d.ExpiresWeek % 52 + 1})"));
                Console.WriteLine($"      {d.Text}");
                Console.WriteLine("      " + string.Join("   ", d.Options.Select((o, i) => $"{i + 1}. {o}{(i == d.Default ? " (default)" : "")}")));
            }
            Console.WriteLine(_ui.Dim("  `decide <#> <option #>`. Unanswered ones take the default when they run out."));
        }

        private void DecideCmd(string[] a)
        {
            if (a.Length < 2 || !int.TryParse(a[0], out int id) || !int.TryParse(a[1], out int opt)) { Console.WriteLine("Usage: decide <#> <option #>"); return; }
            Console.WriteLine(_w.Answer(id, opt - 1));
        }

        private void CoachesCmd(string arg)
        {
            void Line(Coach c, string where)
            {
                var kids = _w.FightersOf(c).Select(f => f.LastName).ToList();
                string former = c.FormerRecord != "" ? _ui.Dim($"  ex-fighter {c.FormerRecord}") : "";
                Console.WriteLine($"  {c.Name,-22} {where,-26} skill {c.Skill * 100,3:0}  corner {c.Tactics * 100,3:0}  {c.Specialty,-9} fame {c.Fame,3}  ${c.WeeklySalary,6:N0}/wk  {kids.Count}/{c.Capacity}{(kids.Count > 0 ? ": " + string.Join(", ", kids) : "")}{former}");
            }
            Console.WriteLine(_ui.Bold("Your team coaches"));
            foreach (var c in _w.TeamCoaches(_w.Player)) Line(c, "your staff");
            Console.WriteLine(_ui.Bold("Coaches for hire"));
            foreach (var c in _w.CoachMarket.OrderByDescending(c => c.Skill + c.Tactics)) Line(c, "free agent");
            Console.WriteLine(_ui.Bold("Gym coaches") + _ui.Dim(" (your fighters can train with them if you're friendly with the gym; you pay half their salary)"));
            foreach (var camp in _w.Camps.Where(c => arg == "" ? _w.Relationship(c, _w.Player) >= 25 || c.CoachFame >= 40 : c.Country.Contains(arg, StringComparison.OrdinalIgnoreCase) || c.Name.Contains(arg, StringComparison.OrdinalIgnoreCase)).Take(15))
                foreach (var c in _w.CoachesAt(camp)) Line(c, camp.Name);
            Console.WriteLine(_ui.Dim("  `hirecoach <name>`, `firecoach <name>`, `assign <fighter> to <coach|none>`."));
        }

        private Coach? FindCoach(string q) =>
            _w.Coaches.FirstOrDefault(c => c.Name.Equals(q, StringComparison.OrdinalIgnoreCase))
            ?? _w.Coaches.FirstOrDefault(c => c.Name.Contains(q, StringComparison.OrdinalIgnoreCase));

        private void HireCoachCmd(string q, bool hire)
        {
            var c = FindCoach(q);
            if (c == null) { Console.WriteLine("No coach by that name."); return; }
            Console.WriteLine(hire ? _w.HireCoach(c) : _w.FireCoach(c));
        }

        private void AssignCmd(string rest)
        {
            var bits = rest.Split(" to ", 2, StringSplitOptions.TrimEntries);
            if (bits.Length < 2) { Console.WriteLine("Usage: assign <fighter> to <coach|none>"); return; }
            var f = Pro(bits[0]);
            if (f == null) { Console.WriteLine("No fighter by that name."); return; }
            Coach? c = null;
            if (!bits[1].Equals("none", StringComparison.OrdinalIgnoreCase) && (c = FindCoach(bits[1])) == null) { Console.WriteLine("No coach by that name."); return; }
            Console.WriteLine(_w.AssignCoach(f, c));
        }

        private void PlanCmd(string[] a)
        {
            var e = Next;
            if (e == null) { Console.WriteLine("No event booked."); return; }
            if (a.Length < 3 || !int.TryParse(a[0], out int n) || (a[1] != "a" && a[1] != "b")
                || !Enum.TryParse<PlanStyle>(a[2], true, out var plan))
            {
                Console.WriteLine("Usage: plan <bout #> a|b <natural|pressure|counter|wrestle|keepitstanding|submissions> [adapt|staythecourse|protectthelead|chasethefinish]");
                return;
            }
            var corner = CornerStrategy.Adapt;
            if (a.Length >= 4 && !Enum.TryParse(a[3], true, out corner)) { Console.WriteLine("Corner: adapt, staythecourse, protectthelead or chasethefinish."); return; }
            int side = a[1] == "a" ? 0 : 1;
            var err = _w.SetGamePlan(e, n - 1, side, plan, corner);
            if (err != null) { Console.WriteLine(err); return; }
            var b = e.Bouts[n - 1];
            var f = _w.FighterById(side == 0 ? b.AId : b.BId)!;
            Console.WriteLine($"{f.FullName} goes in with a {plan} game plan; the corner will {corner switch { CornerStrategy.StayTheCourse => "stick with it no matter what", CornerStrategy.ProtectTheLead => "slow it down once ahead", CornerStrategy.ChaseTheFinish => "push for the finish when behind", _ => "adjust round by round" }}.");
        }

        private void SponsorsCmd()
        {
            Console.WriteLine(_ui.Bold("Promotion sponsors"));
            if (_w.SponsorDeals.Count == 0) Console.WriteLine(_ui.Dim("  None yet. Brands come calling once you've held events; offers land in your inbox."));
            foreach (var d in _w.SponsorDeals)
                Console.WriteLine($"  {d.Brand,-20} {d.Category,-14} ${d.PerEvent,8:N0}/event  {d.EventsLeft} events left  needs {d.ConditionText}{(d.Strikes > 0 ? $"  {d.Strikes} strike" : "")}");
            Console.WriteLine(_ui.Bold("TV"));
            var tv = _w.Tv;
            Console.WriteLine(tv == null ? _ui.Dim("  No TV deal: your events stream for small money. Networks call at reputation 25 after 3 events.")
                : $"  {tv.Network}: ${tv.PerEvent:N0} per event until week {tv.EndWeek % 52 + 1} of year {tv.EndWeek / 52 + 1}, needs {tv.MinEventsPerYear} events a year");
            if (_w.Debt > 0) Console.WriteLine(_ui.Bold($"  You owe {GameWorld.InvestorName} ${_w.Debt:N0}. Half of each event's profit goes to it."));
        }

        private void GoalsCmd()
        {
            foreach (var g in _w.Goals)
                Console.WriteLine($"  {(g.Done ? "[x]" : "[ ]")} {g.Title,-20} {g.Description,-52} {_ui.Dim(g.Done ? $"done week {g.DoneWeek % 52 + 1}, year {g.DoneWeek / 52 + 1}" : "reward: " + g.Reward)}");
        }

        private void RetiredCmd()
        {
            foreach (var f in _w.Retired.OrderByDescending(f => f.RetiredWeek).Take(25))
            {
                var coach = _w.Coaches.FirstOrDefault(c => c.FormerFighterId == f.Id);
                Console.WriteLine($"  {f.FullName,-24} {f.Record,-9} {f.WeightClass,-17} retired at {f.Age}, year {f.RetiredWeek / 52 + 1}{(coach != null ? _ui.Dim("  now coaching") : "")}");
            }
            if (_w.Retired.Count == 0) Console.WriteLine(_ui.Dim("  Nobody has retired yet."));
        }

        private void RegionCmd(string arg)
        {
            var e = Next;
            if (e == null) { Console.WriteLine("No event booked."); return; }
            if (arg == "") { Console.WriteLine("Regions: " + string.Join(", ", _w.Regions.Select(r => r.Country))); return; }
            Console.WriteLine(_w.SetRegion(e, arg) ?? $"{e.Name} will be held in {_w.Regions.First(r => r.Id == (e.RegionId == "" ? _w.Player.HomeRegionId : e.RegionId)).Country}.");
        }
    }
}
