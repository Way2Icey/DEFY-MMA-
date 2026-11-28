using DefyMma.Core.Fighters;
using DefyMma.Core.Game;

namespace DefyMma.Cli
{
    /// <summary>Console commands for the wider sport: rival promotions, world rankings, the market, buyouts.</summary>
    public sealed partial class Play
    {
        private string Org(Fighter f) => _w.EmployerOf(f)?.Short ?? "FA";

        private void PromotionsCmd()
        {
            foreach (var p in _w.Promotions.OrderByDescending(p => p.Reputation))
            {
                var roster = _w.Roster(p).ToList();
                int top10 = Enum.GetValues(typeof(WeightClass)).Cast<WeightClass>().Sum(wc => _w.WorldRankings(wc).Take(10).Count(f => _w.EmployerOf(f) == p));
                Console.WriteLine($"  {_ui.Bold($"{p.Name} ({p.Short})")}{(p.IsPlayer ? "  <- you" : "")}");
                Console.WriteLine($"    Reputation {p.Reputation}, {roster.Count} fighters, {p.Champions.Count} champions, {top10} of the world's top-10 spots, {p.EventsHeld} events held");
                if (!p.IsPlayer) Console.WriteLine(_ui.Dim($"    {p.Tagline} Next card around week {p.NextEventWeek % 52 + 1}."));
            }
        }

        private void WorldCmd(string cls)
        {
            var wc = ParseClass(cls);
            if (wc == null) { Console.WriteLine("Usage: world <weight class>"); return; }
            Console.WriteLine(_ui.Bold($"World {wc} rankings"));
            var list = _w.WorldRankings(wc.Value).Take(15).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var f = list[i];
                var c = _w.ContractOf(f.Id);
                string deal = c == null ? "free agent" : c.FightsLeft <= 0 ? "DEAL ENDING" : $"{c.FightsLeft} left";
                Console.WriteLine($"  {i + 1,2}. {f.FullName + (_w.IsChampion(f) ? " (C)" : ""),-28} {Org(f),-4} {f.Record,8}  OVR {f.Attributes.Overall,2}  hype {f.Hype,3}  {deal}");
            }
        }

        private void P4PCmd()
        {
            Console.WriteLine(_ui.Bold("Pound for pound"));
            var list = _w.PoundForPound(15);
            for (int i = 0; i < list.Count; i++)
                Console.WriteLine($"  {i + 1,2}. {list[i].FullName + (_w.IsChampion(list[i]) ? " (C)" : ""),-28} {Org(list[i]),-4} {list[i].WeightClass,-16} {list[i].Record,8}  OVR {list[i].Attributes.Overall}");
        }

        private void MarketCmd()
        {
            var entries = _w.Market.Select(m => (m, f: _w.FighterById(m.FighterId)!))
                .OrderByDescending(x => x.m.FromId == _w.Player.Id).ThenByDescending(x => x.f.Elo).Take(20).ToList();
            if (entries.Count == 0) { Console.WriteLine("Nobody's on the market right now."); return; }
            Console.WriteLine(_ui.Bold("Contract watch and bidding wars"));
            foreach (var (m, f) in entries)
            {
                string from = m.FromId == "" ? "free agent" : _w.PromotionById(m.FromId).IsPlayer ? "YOUR fighter" : $"{_w.PromotionById(m.FromId).Short} deal ending";
                int wr = _w.WorldRank(f);
                var best = _w.BestRivalBid(m, f);
                string bid = best == null ? "no bids yet" : $"best bid {_w.PromotionById(best.PromotionId).Short} ${best.Show:N0}+${best.Win:N0}";
                Console.WriteLine($"  {f.FullName,-26} {f.WeightClass,-16} {f.Record,8} OVR {f.Attributes.Overall,2}{(wr > 0 ? $" world #{wr}" : ""),-10}  {from,-18} {bid}, closes week {m.DecideWeek % 52 + 1}");
            }
            Console.WriteLine(_ui.Dim("  Bid with `sign <name> <show> <win> <fights>`. Beat the best offer and they sign with you."));
        }

        private void BuyoutCmd(string[] args)
        {
            if (args.Length == 0) { Console.WriteLine("Usage: buyout <name> [<show$> <win$> <fights>]"); return; }
            bool terms = args.Length >= 4 && int.TryParse(args[^1], out _);
            var f = Pro(string.Join(' ', terms ? args.Take(args.Length - 3) : args));
            if (f == null) return;
            var fee = _w.BuyoutFee(f, out var why);
            if (fee == null) { Console.WriteLine("  " + why); return; }
            if (!terms)
            {
                var c = _w.ContractOf(f.Id)!;
                Console.WriteLine($"  {_w.EmployerOf(f)!.Name} will release {f.FullName} ({c.FightsLeft} fights left) for ${fee:N0}.");
                Console.WriteLine($"  Their agent wants about ${Agents.AskingShow(f, false):N0} to show and ${Agents.AskingWin(f, false):N0} to win from you. You have ${_w.Player.Money:N0}.");
                Console.WriteLine(_ui.Dim("  To do it: buyout <name> <show$> <win$> <fights>"));
                return;
            }
            int show = int.Parse(args[^3].TrimStart('$').Replace(",", "")), win = int.Parse(args[^2].TrimStart('$').Replace(",", "")), fights = int.Parse(args[^1]);
            Console.WriteLine("  " + _w.Buyout(f, show, win, fights).Message);
        }

        /// <summary>Fast-forwards the sport for a few years with you sitting still, to show the world moving.</summary>
        public static void WorldDemo(GameWorld w, Ui ui, int years)
        {
            var play = new Play(w, ui, debug: false);
            void Cmd(string c) { Console.WriteLine(); Console.WriteLine(ui.Bold("> " + c)); play.Run(c); }
            Cmd("promotions");
            Cmd("world lightweight");
            Cmd("p4p");
            for (int y = 0; y < years; y++)
            {
                int start = w.News.Count;
                for (int i = 0; i < 52; i++) w.AdvanceWeek();
                Console.WriteLine();
                Console.WriteLine(ui.Bold($"=== A year passes (year {w.Year}) ==="));
                var moves = w.News.Skip(start).Where(n => n.Text.StartsWith("POACHED") || n.Text.Contains("wins the bidding") || n.Text.StartsWith("CONTRACT WATCH") || n.Text.Contains("is vacant")).ToList();
                foreach (var n in moves.Where(n => !n.Text.StartsWith("CONTRACT WATCH")).Take(14)) Console.WriteLine($"  Y{n.Week / 52 + 1} W{n.Week % 52 + 1}  {n.Text}");
                Console.WriteLine(ui.Dim($"  {moves.Count(n => n.Text.StartsWith("POACHED"))} poachings, {moves.Count(n => n.Text.Contains("wins the bidding"))} free-agent bidding wars this year."));
                Cmd("promotions");
                Cmd("world lightweight");
                Cmd("market");
            }
            Cmd("p4p");
        }
    }
}
