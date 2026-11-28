using DefyMma.Core.Fighters;
using DefyMma.Core.Game;

namespace DefyMma.Cli
{
    /// <summary>Console commands for story arcs, the press and fight histories.</summary>
    public sealed partial class Play
    {
        private void StoriesCmd(string arg)
        {
            bool all = arg.Trim() == "all";
            var mine = _w.Roster(_w.Player).Select(f => f.Id).ToHashSet();
            var arcs = _w.Arcs.Where(a => a.Active && (all || mine.Contains(a.FighterId) || mine.Contains(a.OtherId)))
                .OrderByDescending(a => a.Chapters.Count).ThenByDescending(a => a.StartWeek).Take(15).ToList();
            if (arcs.Count == 0) { Console.WriteLine(all ? "No stories yet. Run some fights." : "No stories on your roster yet. Try `stories all`."); return; }
            Console.WriteLine(_ui.Bold(all ? "Stories around the sport" : "Your fighters' stories"));
            foreach (var a in arcs)
            {
                Console.WriteLine($"  {_ui.Bold(a.Title)}  {_ui.Dim($"({a.Kind}, since week {a.StartWeek % 52 + 1})")}");
                foreach (var c in a.Chapters.Skip(Math.Max(0, a.Chapters.Count - 4))) Console.WriteLine($"    - {c}");
            }
        }

        private void PressCmd(string arg)
        {
            int n = int.TryParse(arg, out var x) ? x : 10;
            var items = _w.Press.AsEnumerable().Reverse().Where(p => p.Mine || p.Kind == PressKind.Recap || p.Kind == PressKind.Callout).Take(n).ToList();
            if (items.Count == 0) { Console.WriteLine("Nothing in the press yet. Book a card; previews come out fight week."); return; }
            foreach (var p in items) Console.WriteLine($"  {p.Id,4}. {_ui.Dim($"Y{p.Week / 52 + 1} W{p.Week % 52 + 1}")}  {p.Headline}");
            Console.WriteLine(_ui.Dim("  Type `read <#>` for the full story."));
        }

        private void ReadCmd(string arg)
        {
            var p = int.TryParse(arg, out var id) ? _w.Press.FirstOrDefault(x => x.Id == id) : _w.Press.LastOrDefault();
            if (p == null) { Console.WriteLine("Usage: read <# from press>"); return; }
            PrintPress(p);
        }

        private void PrintPress(PressItem p)
        {
            Console.WriteLine(_ui.Bold(p.Headline));
            foreach (var para in p.Body) Console.WriteLine($"  {para}");
        }

        private void HistoryCmd(string q)
        {
            var f = Pro(q);
            if (f == null) return;
            Console.WriteLine(_ui.Bold($"{f.FullName}, {f.Record}"));
            if (f.Fights.Count == 0) Console.WriteLine(_ui.Dim("  No fights in this save yet (earlier record came from before the game started)."));
            foreach (var x in f.Fights.AsEnumerable().Reverse())
                Console.WriteLine($"  {x.Result}  {x.OpponentName,-26} {x.Method,-30} R{x.Round}  {x.Event}{(x.Title ? "  TITLE" : "")}{(x.Upset ? "  UPSET" : "")}");
            var done = _w.ArcsOf(f, activeOnly: false).Where(a => !a.Active).ToList();
            if (done.Count > 0)
            {
                Console.WriteLine(_ui.Bold("  Past stories"));
                foreach (var a in done) Console.WriteLine($"    {a.Title}: {a.Ending}");
            }
        }

        private void PrintArcs(Fighter f)
        {
            foreach (var a in _w.ArcsOf(f)) Console.WriteLine($"  Story: {a.Title}. {a.Chapters.Last()}");
            if (_w.Callouts.TryGetValue(f.Id, out var t)) Console.WriteLine($"  Called out {_w.FighterById(t)!.FullName}.");
        }
    }
}
