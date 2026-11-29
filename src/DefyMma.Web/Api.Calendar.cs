using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;

namespace DefyMma.Web
{
    /// <summary>Past results, the fight calendar, and what each gym is best at.</summary>
    [SupportedOSPlatform("browser")]
    public static partial class Api
    {
        private static object? BoutLine(Bout b)
        {
            var a = W.FighterById(b.AId); var c = W.FighterById(b.BId);
            if (a == null || c == null) return null;
            var r = b.Result;
            var win = r == null || r.Winner < 0 ? null : r.Winner == 0 ? a : c;
            var lose = win == null ? null : win == a ? c : a;
            return new
            {
                a = a.FullName, b = c.FullName, winner = win?.FullName, loser = lose?.FullName, draw = r != null && r.Winner < 0,
                method = r?.MethodText, round = r?.Round, title = b.TitleFight, cancelled = b.Cancelled, weightClass = b.WeightClass.ToString(),
            };
        }

        /// <summary>Every card you have run, newest first, with the main event's result.</summary>
        [JSExport]
        public static string PastResults() => Guard(() => W.Events.Where(e => e.Done && e.PromotionId == W.Player.Id).Reverse().Select(e =>
        {
            var main = e.Bouts.FirstOrDefault(b => !b.Cancelled && b.Result != null);
            return new
            {
                e.Id, e.Name, label = Label(e.Week), venue = e.Venue.Name, bouts = e.Bouts.Count(b => !b.Cancelled && b.Result != null),
                titles = e.Bouts.Count(b => b.TitleFight && b.Result != null), attendance = e.Finances?.Attendance ?? 0, profit = e.Finances?.Profit ?? 0,
                finishes = e.Bouts.Count(b => b.Result != null && b.Result.Winner >= 0 && !b.Result.MethodText.Contains("decision", StringComparison.OrdinalIgnoreCase)),
                main = main == null ? null : BoutLine(main), last = e == W.LastPlayerEvent,
            };
        }).ToList());

        /// <summary>The next half year, week by week: your cards and everyone else's.</summary>
        [JSExport]
        public static string Calendar() => Guard(() =>
        {
            var weeks = Enumerable.Range(W.Week, 27).Select(w => new
            {
                week = w, label = Label(w), weeksOut = w - W.Week, bookable = w >= W.Week + 2,
                mine = W.Events.Where(e => !e.Done && e.Week == w && e.PromotionId == W.Player.Id).Select(e =>
                {
                    var main = e.Bouts.FirstOrDefault();
                    return new { e.Id, e.Name, venue = e.Venue.Name, region = e.RegionId == "" ? W.RegionName(W.Player.HomeRegionId) : W.RegionName(e.RegionId), bouts = e.Bouts.Count, main = main == null ? null : BoutLine(main) };
                }).ToList(),
                rivals = W.Events.Where(e => !e.Done && e.Week == w && e.PromotionId != W.Player.Id).Select(e =>
                {
                    var p = W.PromotionById(e.PromotionId);
                    var main = e.Bouts.FirstOrDefault();
                    return new { promotion = p.Short, name = e.Name, feeder = p.Feeder, rival = p.Id == W.NemesisId, main = main == null ? null : BoutLine(main) };
                }).Concat(W.Promotions.Where(p => !p.IsPlayer && !p.Feeder && p.NextEventWeek == w && !W.Events.Any(e => !e.Done && e.PromotionId == p.Id))
                    .Select(p => new { promotion = p.Short, name = $"{p.Short} card (planned)", feeder = false, rival = p.Id == W.NemesisId, main = (object?)null }))
                    .ToList(),
            }).ToList();
            return new { week = W.Week, label = Label(W.Week), weeks };
        });

        /// <summary>The weight class a gym is best in: where its best kids are.</summary>
        private static object? BestClass(Camp c)
        {
            var best = c.Kids.GroupBy(k => k.WeightClass)
                .Select(g => new { wc = g.Key, n = g.Count(), score = g.OrderByDescending(k => k.Attributes.Overall).Take(2).Average(k => k.Attributes.Overall) + g.Count() })
                .OrderByDescending(x => x.score).FirstOrDefault();
            return best == null ? null : new { weightClass = best.wc.ToString(), kids = best.n, score = (int)System.Math.Round(best.score) };
        }
    }
}
