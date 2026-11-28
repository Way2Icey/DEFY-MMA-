using System.Text.Json;
using System.Text.Json.Serialization;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Cli
{
    /// <summary>Console views for the generated world: the fighter pool and fast-forwarded careers.</summary>
    public static class World
    {
        public static List<Region> LoadRegions(string path)
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            options.Converters.Add(new JsonStringEnumConverter());
            return JsonSerializer.Deserialize<List<Region>>(File.ReadAllText(path), options) ?? new List<Region>();
        }

        public static string Traits(Fighter f) => f.Traits.Count == 0 ? "" : string.Join(", ", f.Traits);

        /// <summary>Generates a world pool and prints what it looks like, with hidden values shown.</summary>
        public static void Pool(List<Region> regions, int count, ulong seed, Ui ui)
        {
            var gen = new FighterGenerator(regions, new Rng(seed));
            var pool = gen.GeneratePool(count);

            Console.WriteLine(ui.Bold($"World pool: {pool.Count} fighters, seed {seed}"));
            Console.WriteLine(ui.Dim("Hidden values (potential, traits) are shown here for testing. In the game, scouts estimate them."));
            Console.WriteLine();

            Console.WriteLine(ui.Bold("Talent tiers"));
            foreach (TalentTier t in Enum.GetValues(typeof(TalentTier)))
            {
                int n = pool.Count(f => FighterGenerator.TierOf(f.Potential) == t);
                Console.WriteLine($"  {t,-13} {n,5}  {100.0 * n / pool.Count,5:0.0}%");
            }
            int gems = pool.Count(FighterGenerator.IsGem);
            var youngAndGood = pool.Where(f => f.Age <= 20 && f.Attributes.Overall >= 65).ToList();
            Console.WriteLine($"  Gems (potential 82+): {gems}. Age 20 or under and already 65+ overall: {youngAndGood.Count}.");
            Console.WriteLine();

            var camps = pool.Where(f => f.Age <= 18).OrderByDescending(f => f.Potential).Take(12).ToList();
            Console.WriteLine(ui.Bold($"Best kids at the camps ({pool.Count(f => f.Age <= 18)} aged 14 to 18)"));
            Table(camps, ui);

            var pros = pool.Where(f => f.Age >= 21).OrderByDescending(f => f.Attributes.Overall).Take(10).ToList();
            Console.WriteLine(ui.Bold("Best active fighters right now"));
            Table(pros, ui);

            if (youngAndGood.Count > 0)
            {
                Console.WriteLine(ui.Bold("Rare: young and already good"));
                Table(youngAndGood.OrderByDescending(f => f.Attributes.Overall).Take(5).ToList(), ui);
            }

            var countries = pool.GroupBy(f => f.Country).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}");
            Console.WriteLine(ui.Dim("By country: " + string.Join(", ", countries)));
        }

        private static void Table(List<Fighter> list, Ui ui)
        {
            Console.WriteLine(ui.Dim($"  {"Name",-26} {"Age",3} {"Country",-15} {"Style",-12} {"Class",-17} {"OVR",3} {"POT",3}  Traits"));
            foreach (var f in list)
            {
                string pot = f.Potential.ToString();
                if (FighterGenerator.IsGem(f)) pot = ui.Bold(pot);
                Console.WriteLine($"  {f.FullName,-26} {f.Age,3} {f.Country,-15} {f.Style,-12} {f.WeightClass,-17} {f.Attributes.Overall,3} {pot,3}  {Traits(f)}");
            }
            Console.WriteLine();
        }

        /// <summary>
        /// Fast-forwards careers: finds a gem and an ordinary kid at age 15 and runs them week by week,
        /// with amateur and pro fights against generated opponents, printing one line a year.
        /// </summary>
        public static void Career(List<Region> regions, ulong seed, int years, Ui ui)
        {
            var rng = new Rng(seed);
            var gen = new FighterGenerator(regions, rng);
            var kids = Enumerable.Range(0, 400).Select(_ => gen.Generate(15)).ToList();
            var gem = kids.OrderByDescending(f => f.Potential).First();
            var ordinary = kids.OrderBy(f => Math.Abs(f.Potential - 58)).First();

            foreach (var f in new[] { gem, ordinary })
            {
                Console.WriteLine(ui.Bold($"{f.FullName}, {f.Country}, {f.Style}"));
                Console.WriteLine(ui.Dim($"  Hidden: potential {f.Potential} ({FighterGenerator.TierOf(f.Potential)}), peak age {f.PeakAge}, traits: {(Traits(f) == "" ? "none" : Traits(f))}"));
                Console.WriteLine(ui.Dim($"  {"Age",3} {"OVR",4} {"Str",4} {"Grp",4} {"Phy",4} {"Men",4} {"Chin",5} {"Pro",8} {"Am",6} {"Hype",5}"));
                Simulate(f, gen, rng, years, ui);
                Console.WriteLine();
            }
        }

        private static void Simulate(Fighter f, FighterGenerator gen, Rng rng, int years, Ui ui)
        {
            Print(f);
            int peakOvr = f.Attributes.Overall;
            for (int week = 1; week <= years * 52; week++)
            {
                Development.AdvanceWeek(f, TrainingFocus.Balanced, 0.6, rng);
                bool amateur = f.Age >= 16 && f.Age < 19;
                bool pro = f.Age >= 19 && f.Age <= 38;
                if ((amateur && week % 12 == 0) || (pro && week % 16 == 0))
                    Fight(f, gen, rng, amateur);
                if (f.WeeksToBirthday == 51) Print(f);
                peakOvr = Math.Max(peakOvr, f.Attributes.Overall);
                if (f.Age > 34 && f.Attributes.Overall < peakOvr - 12)
                {
                    Console.WriteLine(ui.Dim($"  Retires at {f.Age}, peaked at {peakOvr} overall."));
                    return;
                }
            }
        }

        private static void Fight(Fighter f, FighterGenerator gen, Rng rng, bool amateur)
        {
            // Matchmaking: someone close to their level, sometimes a step up.
            int target = f.Attributes.Overall + rng.Range(-6, 5);
            Fighter opp = gen.Generate(amateur ? f.Age : rng.Range(22, 33));
            for (int i = 0; i < 60 && Math.Abs(opp.Attributes.Overall - target) > 3; i++)
                opp = gen.Generate(amateur ? f.Age : rng.Range(22, 33));
            var engine = new FightEngine(f, opp, new FightOptions { Seed = rng.NextUInt() });
            var r = engine.RunToEnd();
            Development.RecordFight(f, opp, r, 0, engine.HeadDamage(0), rng, amateur);
        }

        private static void Print(Fighter f)
        {
            var a = f.Attributes;
            Console.WriteLine($"  {f.Age,3} {a.Overall,4} {a.StrikingOverall,4} {a.GrapplingOverall,4} {a.PhysicalOverall,4} {a.MentalOverall,4} {a.Chin,5} {f.Record,8} {f.AmateurRecord,6} {f.Hype,5}");
        }
    }
}
