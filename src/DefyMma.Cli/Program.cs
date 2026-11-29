using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using DefyMma.Cli;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;

// DEFY MMA prototype console.
//
//   dotnet run --project src/DefyMma.Cli -- fight okafor silva --speed live --seed 42
//   dotnet run --project src/DefyMma.Cli -- batch okafor silva --count 2000
//   dotnet run --project src/DefyMma.Cli -- list
//   dotnet run --project src/DefyMma.Cli -- pool --count 500 --seed 3
//   dotnet run --project src/DefyMma.Cli -- career --seed 3
//   dotnet run --project src/DefyMma.Cli -- play            (camps, scouts, recruiting)
//   dotnet run --project src/DefyMma.Cli -- scout-demo --seed 4

var opts = Args.Parse(args);

if (opts.Command == "play" || opts.Command == "scout-demo" || opts.Command == "season-demo" || opts.Command == "world-demo")
{
    var regions = World.LoadRegions(FindData("regions.json"));
    ulong seed = opts.SeedGiven ? opts.Seed : (ulong)Environment.TickCount64;
    var world = DefyMma.Core.Game.GameWorld.Create(regions, seed);
    var ui = new Ui(opts.Color);
    if (opts.Command == "play") new Play(world, ui, opts.Debug).Loop();
    else if (opts.Command == "season-demo") Play.SeasonDemo(world, ui);
    else if (opts.Command == "world-demo") Play.WorldDemo(world, ui, opts.YearsGiven ? opts.Years : 3);
    else Play.Demo(world, ui);
    return 0;
}

if (opts.Command == "balance")
{
    var regions = World.LoadRegions(FindData("regions.json"));
    int seasons = opts.YearsGiven ? opts.Years : 3, count = opts.CountGiven ? opts.Count : 8;
    int bailouts = 0, broke = 0;
    for (int i = 0; i < count; i++)
    {
        ulong seed = (opts.SeedGiven ? opts.Seed : 1) + (ulong)i;
        var run = DefyMma.Core.Game.Autopilot.Play(regions, seed, seasons, careful: !opts.Lean);
        if (run.TookBailout) bailouts++;
        if (run.Bankrupt) broke++;
        Console.WriteLine($"seed {seed}: {(run.Bankrupt ? "BANKRUPT" : "survived")}, final ${run.FinalMoney:N0}, debt ${run.Debt:N0}, bailout {(run.TookBailout ? $"week {run.BailoutWeek}" : "no")}, {run.WeeksInRed} weeks in the red");
        if (Environment.GetEnvironmentVariable("DEFY_EVENTS") == "1") foreach (var l in run.EventLines) Console.WriteLine("      " + l);
        foreach (var s in run.Seasons)
            Console.WriteLine($"   Y{s.Year}: end ${s.MoneyEnd,11:N0}  low ${s.LowestMoney,11:N0}  rep {s.Reputation,3}  events {s.Events,2}  event profit ${s.EventProfit,11:N0}  running ${s.RunningCosts,9:N0}  roster {s.Roster,2}  belts {s.Belts}  champs {s.Champions}  tv {(s.Tv == "" ? "-" : s.Tv)}  sponsors {s.Sponsors}  goals {s.GoalsDone}  inbox {s.Decisions} ({s.BigDecisions} big)  fac [{s.Facilities}]  rival {s.Nemesis}  star {s.BestLegacy}  reigns {s.Reigns} maxdef {s.MaxDefenses}");
        if (Environment.GetEnvironmentVariable("DEFY_KINDS") == "1") foreach (var s in run.Seasons) Console.WriteLine($"      Y{s.Year} inbox: " + string.Join(", ", s.DecisionKinds.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value}")));
    }
    Console.WriteLine($"{count} runs: {bailouts} needed the bailout, {broke} went bankrupt.");
    return 0;
}

if (opts.Command == "pool" || opts.Command == "career")
{
    var regions = World.LoadRegions(FindData("regions.json"));
    var ui = new Ui(opts.Color);
    ulong seed = opts.SeedGiven ? opts.Seed : (ulong)Environment.TickCount64;
    if (opts.Command == "pool") World.Pool(regions, opts.CountGiven ? opts.Count : 500, seed, ui);
    else World.Career(regions, seed, opts.Years, ui);
    return 0;
}

var fighters = LoadFighters(opts.DataPath);

switch (opts.Command)
{
    case "list":
        foreach (var f in fighters.Values)
            Console.WriteLine($"{f.Id,-10} {f.DisplayName,-34} {f.Record,-6} {f.Style,-18} OVR {f.Attributes.Overall}");
        return 0;

    case "batch":
    {
        var (a, b) = PickPair(fighters, opts);
        Batch.Run(a, b, opts.Count, opts.Rounds, opts.Seed);
        return 0;
    }

    case "fight":
    {
        var (a, b) = PickPair(fighters, opts);
        var seed = opts.SeedGiven ? opts.Seed : (ulong)Environment.TickCount64;
        Feed.Run(a, b, new FightOptions { Rounds = opts.Rounds, Seed = seed }, opts.Speed, opts.Color);
        return 0;
    }

    default:
        Console.WriteLine("Commands: fight [a] [b] [--speed live|fast|instant] [--seed N] [--rounds 3|5]");
        Console.WriteLine("          batch [a] [b] [--count N]");
        Console.WriteLine("          list");
        Console.WriteLine("          pool [--count N] [--seed N]     generate a world of fighters");
        Console.WriteLine("          career [--seed N] [--years N]   fast-forward a gem and an ordinary kid");
        Console.WriteLine("          play [--seed N] [--debug]       scout camps and recruit kids");
        Console.WriteLine("          scout-demo [--seed N]           the opening months on autopilot");
        Console.WriteLine("          season-demo [--seed N]          four fight nights on autopilot, with the money");
        Console.WriteLine("          balance [--years N] [--count N] [--lean]  play whole seasons on autopilot over several seeds and report the money");
        Console.WriteLine("          world-demo [--seed N] [--years N]  watch rival promotions run the sport for a few years");
        return 1;
}

static (Fighter, Fighter) PickPair(Dictionary<string, Fighter> all, Args o)
{
    var ids = all.Keys.ToList();
    string a = o.Positional.Count > 0 ? o.Positional[0] : ids[0];
    string b = o.Positional.Count > 1 ? o.Positional[1] : ids[1];
    if (!all.ContainsKey(a) || !all.ContainsKey(b))
    {
        Console.Error.WriteLine($"Unknown fighter. Try one of: {string.Join(", ", ids)}");
        Environment.Exit(1);
    }
    return (all[a], all[b]);
}

static Dictionary<string, Fighter> LoadFighters(string? path)
{
    path ??= FindData("fighters.json");
    var json = File.ReadAllText(path);
    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
    options.Converters.Add(new JsonStringEnumConverter());
    var list = JsonSerializer.Deserialize<List<Fighter>>(json, options) ?? new List<Fighter>();
    return list.ToDictionary(f => f.Id);
}

static string FindData(string file)
{
    // Walk up from the working directory and the binary so `dotnet run` works from anywhere in the repo.
    foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
    {
        var dir = new DirectoryInfo(start);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "data", file);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
    }
    throw new FileNotFoundException($"Could not find data/{file}. Pass --data <path>.");
}

namespace DefyMma.Cli
{
    public enum Speed { Live, Fast, Instant }

    public sealed class Args
    {
        public string Command = "fight";
        public List<string> Positional = new();
        public Speed Speed = Speed.Live;
        public ulong Seed = 1;
        public bool SeedGiven;
        public int Rounds = 3;
        public int Count = 1000;
        public bool CountGiven;
        public int Years = 22;
        public bool Lean;
        public bool YearsGiven;
        public bool Debug;
        public string? DataPath;
        public bool Color = !Console.IsOutputRedirected;

        public static Args Parse(string[] argv)
        {
            var a = new Args();
            int i = 0;
            if (argv.Length > 0 && !argv[0].StartsWith("--")) a.Command = argv[i++];
            for (; i < argv.Length; i++)
            {
                string Next() => i + 1 < argv.Length ? argv[++i] : throw new ArgumentException($"{argv[i]} needs a value");
                switch (argv[i])
                {
                    case "--speed": a.Speed = Enum.Parse<Speed>(Next(), true); break;
                    case "--seed": a.Seed = ulong.Parse(Next()); a.SeedGiven = true; break;
                    case "--rounds": a.Rounds = int.Parse(Next()); break;
                    case "--count": a.Count = int.Parse(Next()); a.CountGiven = true; break;
                    case "--years": a.Years = int.Parse(Next()); a.YearsGiven = true; break;
                    case "--data": a.DataPath = Next(); break;
                    case "--no-color": a.Color = false; break;
                    case "--debug": a.Debug = true; break;
                    case "--lean": a.Lean = true; break;
                    default: a.Positional.Add(argv[i]); break;
                }
            }
            return a;
        }
    }

    public static class Feed
    {
        public static void Run(Fighter a, Fighter b, FightOptions options, Speed speed, bool color)
        {
            var ui = new Ui(color);
            var engine = new FightEngine(a, b, options);

            Console.WriteLine();
            TaleOfTheTape.Print(a, b, ui);
            Console.WriteLine();
            if (speed != Speed.Instant) Pause(speed, 1500);

            while (!engine.IsOver)
            {
                var events = engine.Step();
                int routineShown = 0;
                foreach (var e in events)
                {
                    if (!ShouldShow(e, speed, ref routineShown)) continue;
                    PrintEvent(e, ui);
                    Pause(speed, e.Importance >= 2 ? 1400 : e.Importance == 1 ? 750 : 450);
                    if (e.Kind == EventKind.RoundEnd)
                    {
                        PrintRoundSummary(engine, ui);
                        Pause(speed, 1500);
                    }
                }
            }

            PrintResult(engine, ui);
            Console.WriteLine(ui.Dim($"Seed {options.Seed}. Run again with --seed {options.Seed} to replay this exact fight."));
        }

        private static bool ShouldShow(FightEvent e, Speed speed, ref int routineShown)
        {
            if (speed == Speed.Instant) return e.Kind == EventKind.FightEnd || e.Kind == EventKind.Scorecards;
            if (e.Importance >= 1) return true;
            if (speed == Speed.Fast) return false;
            // Keep the feed readable: at most one routine line per 5-second tick.
            return routineShown++ < 1;
        }

        private static void PrintEvent(FightEvent e, Ui ui)
        {
            switch (e.Kind)
            {
                case EventKind.FightStart:
                    Console.WriteLine(ui.Bold(e.Text));
                    return;
                case EventKind.RoundStart:
                    Console.WriteLine();
                    Console.WriteLine(ui.Bold($"=== {e.Text} ==="));
                    return;
                case EventKind.RoundEnd:
                    Console.WriteLine(ui.Bold($"=== {e.Text} ==="));
                    return;
                case EventKind.CornerAdvice:
                    Console.WriteLine("         " + ui.Dim(e.Text));
                    return;
            }
            string clock = $"R{e.Round} {e.Clock}";
            string text = e.Importance >= 2 ? ui.Red(ui.Bold(e.Text)) : e.Importance == 1 ? ui.Bold(e.Text) : e.Text;
            Console.WriteLine($"{ui.Dim(clock)}  {text}");
        }

        private static void PrintRoundSummary(FightEngine engine, Ui ui)
        {
            int r = engine.RoundStats(0).Count - 1;
            if (r < 0) return;
            Console.WriteLine(ui.Dim($"   Round {r + 1} stats"));
            for (int i = 0; i < 2; i++)
            {
                var f = i == 0 ? engine.FighterA : engine.FighterB;
                var s = engine.RoundStats(i)[r];
                Console.WriteLine(ui.Dim($"   {f.LastName,-10} sig strikes {s.SigLanded,2}/{s.SigAttempted,-3} TD {s.Takedowns}/{s.TakedownAttempts}  control {s.ControlSeconds / 60}:{s.ControlSeconds % 60:00}  gas {Bar(engine.Stamina(i), 10)}"));
            }
        }

        private static void PrintResult(FightEngine engine, Ui ui)
        {
            var r = engine.Result!;
            Console.WriteLine();
            Console.WriteLine(ui.Bold("RESULT"));
            string winner = r.Winner < 0 ? "Draw" : (r.Winner == 0 ? engine.FighterA : engine.FighterB).FullName;
            Console.WriteLine($"  {winner}  def.  {(r.Winner < 0 ? "" : (r.Winner == 0 ? engine.FighterB : engine.FighterA).FullName)}".TrimEnd());
            Console.WriteLine($"  {r.MethodText}, round {r.Round}, {r.Time}");
            if (r.Scorecards.Length > 0)
            {
                for (int j = 0; j < r.Scorecards.Length; j++)
                    Console.WriteLine($"  {engine.Judges[j].Name,-14} {r.Scorecards[j][0]}-{r.Scorecards[j][1]}");
            }
            Console.WriteLine();
            Console.WriteLine($"  {"",-22}{engine.FighterA.LastName,10}{engine.FighterB.LastName,10}");
            var t = r.Totals;
            Row("Significant strikes", $"{t[0].SigLanded}/{t[0].SigAttempted}", $"{t[1].SigLanded}/{t[1].SigAttempted}");
            Row("Head / body / legs", $"{t[0].HeadLanded}/{t[0].BodyLanded}/{t[0].LegsLanded}", $"{t[1].HeadLanded}/{t[1].BodyLanded}/{t[1].LegsLanded}");
            Row("Knockdowns", t[0].Knockdowns.ToString(), t[1].Knockdowns.ToString());
            Row("Takedowns", $"{t[0].Takedowns}/{t[0].TakedownAttempts}", $"{t[1].Takedowns}/{t[1].TakedownAttempts}");
            Row("Submission attempts", t[0].SubAttempts.ToString(), t[1].SubAttempts.ToString());
            Row("Control time", $"{t[0].ControlSeconds / 60}:{t[0].ControlSeconds % 60:00}", $"{t[1].ControlSeconds / 60}:{t[1].ControlSeconds % 60:00}");
            Console.WriteLine();
        }

        private static void Row(string label, string a, string b) => Console.WriteLine($"  {label,-22}{a,10}{b,10}");

        public static string Bar(double value, int width)
        {
            int filled = (int)Math.Round(Math.Clamp(value, 0, 100) / 100.0 * width);
            return new string('#', filled) + new string('.', width - filled);
        }

        private static void Pause(Speed speed, int ms)
        {
            if (speed == Speed.Live) Thread.Sleep(ms);
            else if (speed == Speed.Fast) Thread.Sleep(ms / 5);
        }
    }

    public static class TaleOfTheTape
    {
        public static void Print(Fighter a, Fighter b, Ui ui)
        {
            const int w = 24;
            string Line(string label, string left, string right) => $"  {left,w}  {ui.Dim(label.PadLeft(8).PadRight(12))}  {right}";

            Console.WriteLine(ui.Bold("  " + "TALE OF THE TAPE".PadLeft(w + 14)));
            Console.WriteLine();
            Console.WriteLine($"  {ui.Bold(a.FullName.ToUpper().PadLeft(w))}  {"     vs     "}  {ui.Bold(b.FullName.ToUpper())}");
            Console.WriteLine($"  {('"' + a.Nickname + '"').PadLeft(w)}  {"",12}  \"{b.Nickname}\"");
            Console.WriteLine();
            Console.WriteLine(Line("Record", a.Record.ToString(), b.Record.ToString()));
            Console.WriteLine(Line("Age", a.Age.ToString(), b.Age.ToString()));
            Console.WriteLine(Line("Height", Height(a.HeightCm), Height(b.HeightCm)));
            Console.WriteLine(Line("Reach", $"{a.ReachCm / 2.54:0}\"", $"{b.ReachCm / 2.54:0}\""));
            Console.WriteLine(Line("Stance", a.Stance.ToString(), b.Stance.ToString()));
            Console.WriteLine(Line("Style", a.Style, b.Style));
            Console.WriteLine(Line("From", a.Hometown, b.Hometown));
            Console.WriteLine();
            Console.WriteLine(Line("Striking", Feed.Bar(a.Attributes.StrikingOverall, 10), Feed.Bar(b.Attributes.StrikingOverall, 10)));
            Console.WriteLine(Line("Grappling", Feed.Bar(a.Attributes.GrapplingOverall, 10), Feed.Bar(b.Attributes.GrapplingOverall, 10)));
            Console.WriteLine(Line("Physical", Feed.Bar(a.Attributes.PhysicalOverall, 10), Feed.Bar(b.Attributes.PhysicalOverall, 10)));
            Console.WriteLine(Line("Mental", Feed.Bar(a.Attributes.MentalOverall, 10), Feed.Bar(b.Attributes.MentalOverall, 10)));
            Console.WriteLine(Line("Hype", Feed.Bar(a.Hype, 10), Feed.Bar(b.Hype, 10)));
        }

        private static string Height(int cm)
        {
            int inches = (int)Math.Round(cm / 2.54);
            return $"{inches / 12}'{inches % 12}\"";
        }
    }

    public static class Batch
    {
        public static void Run(Fighter a, Fighter b, int count, int rounds, ulong seed)
        {
            var sw = Stopwatch.StartNew();
            int winsA = 0, winsB = 0, draws = 0, ko = 0, tko = 0, sub = 0, dec = 0;
            for (int i = 0; i < count; i++)
            {
                var r = new FightEngine(a, b, new FightOptions { Rounds = rounds, Seed = seed + (ulong)i }).RunToEnd();
                if (r.Winner == 0) winsA++; else if (r.Winner == 1) winsB++; else draws++;
                switch (r.Method)
                {
                    case FinishMethod.KO: ko++; break;
                    case FinishMethod.TKO: tko++; break;
                    case FinishMethod.Submission: sub++; break;
                    default: dec++; break;
                }
            }
            double P(int n) => 100.0 * n / count;
            Console.WriteLine($"{count} fights, {a.LastName} vs {b.LastName}, {rounds} rounds ({sw.ElapsedMilliseconds} ms)");
            Console.WriteLine($"  {a.LastName} wins {P(winsA),5:0.0}%   {b.LastName} wins {P(winsB),5:0.0}%   draws {P(draws):0.0}%");
            Console.WriteLine($"  KO {P(ko):0.0}%   TKO {P(tko):0.0}%   Sub {P(sub):0.0}%   Decision/draw {P(dec):0.0}%");
        }
    }

    public sealed class Ui
    {
        private readonly bool _color;
        public Ui(bool color) { _color = color; }
        private string Wrap(string code, string s) => _color ? $"\u001b[{code}m{s}\u001b[0m" : s;
        public string Bold(string s) => Wrap("1", s);
        public string Dim(string s) => Wrap("2", s);
        public string Red(string s) => Wrap("31", s);
    }
}
