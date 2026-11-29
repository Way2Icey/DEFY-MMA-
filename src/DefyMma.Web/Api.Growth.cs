using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;

namespace DefyMma.Web
{
    /// <summary>Growing the promotion: facilities, the TV ladder, the rival watching you, and legacy.</summary>
    [SupportedOSPlatform("browser")]
    public static partial class Api
    {
        private static object LegacyOut(Fighter f)
        {
            var l = W.Legacy(f);
            return new { l.Score, l.Tier, l.TierIndex, l.NextAt, l.NextTier, l.TitleWins, l.Defenses, l.MainEventWins, l.Finishes, l.Upsets, l.BestStreak };
        }

        private static object ReignOut(Reign r) => new
        {
            weightClass = r.WeightClass.ToString(), r.FighterId, r.FighterName, start = WeekLabel(r.StartWeek), end = r.Active ? null : WeekLabel(r.EndWeek),
            weeks = (r.Active ? W.Week : r.EndWeek) - r.StartWeek, r.Defenses, r.Won, r.Ended, r.BuiltHere, r.Interim, r.Active,
        };

        [JSExport]
        public static string Growth() => Guard(() =>
        {
            var p = W.Player;
            var record = W.Proven();
            var n = W.Nemesis;
            return new
            {
                money = p.Money, reputation = p.Reputation, frontOffice = W.FrontOffice, facilityUpkeep = W.FacilityUpkeep, overhead = W.Overhead, weeklyCosts = W.WeeklyCosts,
                officeBase = GameWorld.OfficeOverhead + p.Contracts.Count * GameWorld.OverheadPerFighter,
                facilities = Facility.All.Select(f =>
                {
                    int lv = W.Level(f.Id);
                    bool maxed = lv >= f.MaxLevel;
                    string? why = maxed ? null : p.Reputation < f.MinReputation[lv] ? $"Needs reputation {f.MinReputation[lv]}" : p.Money < f.Cost[lv] ? "Not enough money" : null;
                    return new
                    {
                        f.Id, f.Name, f.Description, level = lv, maxLevel = f.MaxLevel, levels = f.Levels,
                        weekly = lv > 0 ? f.Weekly[lv - 1] : 0,
                        next = maxed ? null : new { cost = f.Cost[lv], weekly = f.Weekly[lv], minReputation = f.MinReputation[lv], does = f.Levels[lv] },
                        canBuild = !maxed && why == null, why,
                    };
                }).ToList(),
                tv = new
                {
                    current = W.Tv == null ? null : new { W.Tv.Network, W.Tv.PerEvent, W.Tv.Tier, endsLabel = WeekLabel(W.Tv.EndWeek), W.Tv.MinEventsPerYear },
                    reach = W.TvReach,
                    rungs = GameWorld.TvTiers.Select((t, i) => new
                    {
                        tier = i + 1, network = GameWorld.TvNetworkName(i + 1), t.Name, met = t.Met(p, record),
                        pays = i == 2 ? 300_000 + p.Reputation * 3_500 : i == 1 ? 70_000 + p.Reputation * 1_300 : 12_000 + p.Reputation * 500,
                        reach = i == 2 ? 6 : i == 1 ? 3 : 1,
                        needs = new[]
                        {
                            new { what = "Reputation", have = (long)p.Reputation, need = (long)t.Reputation },
                            new { what = "Real cards held", have = (long)record.RealCards, need = (long)t.RealCards },
                            new { what = "Ticket and PPV money", have = record.Revenue, need = t.Revenue },
                            new { what = "Biggest crowd", have = (long)record.BestCrowd, need = (long)t.Crowd },
                        }.Where(x => x.need > 0).ToList(),
                    }).ToList(),
                },
                rival = n == null ? null : new
                {
                    n.Id, n.Name, n.Short, n.Tagline, n.Reputation, roster = n.Contracts.Count, champions = n.Champions.Count,
                    nextEvent = n.NextEventWeek - W.Week, gap = n.Reputation - p.Reputation,
                },
                moves = W.RivalMoves.AsEnumerable().Reverse().Take(6).Select(m => new { label = WeekLabel(m.Week), m.Text, promotion = W.PromotionById(m.PromotionId).Short }).ToList(),
                ladder = W.Promotions.Where(x => !x.Feeder).OrderByDescending(x => x.Reputation).Select(x => new { x.Name, x.Short, x.Reputation, x.IsPlayer, rival = x.Id == W.NemesisId }).ToList(),
            };
        });

        [JSExport]
        public static string BuildFacility(string id) => Guard(() =>
        {
            var err = W.BuildFacility(id);
            if (err != null) throw new InvalidOperationException(err);
            var f = Facility.All.First(x => x.Id == id);
            return new { message = $"Built: {f.Name}{(W.Level(id) > 1 ? $", level {W.Level(id)}" : "")}.", money = W.Player.Money };
        });

        [JSExport]
        public static string SetEventMarketing(int spend) => Guard(() => Edit(W.SetMarketing(Sel, spend)));

        [JSExport]
        public static string LegacyPage() => Guard(() =>
        {
            var p = W.Player;
            var mine = W.Roster(p).ToList();
            return new
            {
                tiers = GameWorld.LegacyTiers.Select(t => new { t.name, t.at }).ToList(),
                champions = W.Reigns.Where(r => r.Active).OrderBy(r => r.WeightClass).Select(ReignOut).ToList(),
                lineage = W.Reigns.GroupBy(r => r.WeightClass).OrderBy(g => g.Key).Select(g => new
                {
                    weightClass = g.Key.ToString(), reigns = g.OrderByDescending(r => r.StartWeek).Select(ReignOut).ToList(),
                    mostDefenses = g.Max(r => r.Defenses),
                }).ToList(),
                stars = mine.OrderByDescending(f => W.Legacy(f).Score).Take(10).Select(f => new { row = ProRow(f), legacy = LegacyOut(f), builtHere = W.BuiltHere(f), fightsForYou = W.FightsForYou(f) }).ToList(),
                builtHere = W.Reigns.Where(r => r.BuiltHere && !r.Interim).GroupBy(r => r.FighterId).Select(g => new
                {
                    id = g.Key, name = g.First().FighterName, reigns = g.Count(), defenses = g.Sum(r => r.Defenses),
                    still = W.FighterById(g.Key) is Fighter f && W.EmployerOf(f) == p,
                }).ToList(),
                hallOfFame = W.HallOfFame.AsEnumerable().Reverse().Select(h => new { h.FighterId, h.Name, h.Record, weightClass = h.WeightClass, h.Tier, h.TitleWins, h.Defenses, h.BuiltHere, label = WeekLabel(h.Week) }).ToList(),
            };
        });
    }
}
