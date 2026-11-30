using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Game;

namespace DefyMma.Web
{
    /// <summary>
    /// The browser's window into the game. Every call takes plain values and returns JSON, so the
    /// web UI never touches engine types. The world is deterministic: the same seed and the same
    /// calls in the same order always give the same game, which is how the UI saves and loads.
    /// </summary>
    [SupportedOSPlatform("browser")]
    public static partial class Api
    {
        private static GameWorld? _w;
        private static List<Region>? _regions;
        private static BoutProposal? _pending;
        private static (string id, int show, int win, int fights)? _counter;

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() },
        };

        private static GameWorld W => _w ?? throw new InvalidOperationException("Start a new game first.");

        private static string Ok(object o) => JsonSerializer.Serialize(o, Json);
        private static string Err(string msg) => JsonSerializer.Serialize(new { error = msg }, Json);

        private static string Guard(Func<object> f)
        {
            try { return Ok(f()); }
            catch (Exception e) { return Err(e.Message); }
        }

        private static List<Region> Regions()
        {
            if (_regions != null) return _regions;
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("regions.json")!;
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            options.Converters.Add(new JsonStringEnumConverter());
            _regions = JsonSerializer.Deserialize<List<Region>>(s, options)!;
            return _regions;
        }

        // ------------------------------------------------------------------ game

        [JSExport]
        public static string NewGame(int seed, string name, string region, bool yearZero) => Guard(() =>
        {
            var regions = Regions();
            if (!regions.Any(r => r.Id == region)) region = regions[0].Id;
            _w = GameWorld.Create(regions, (ulong)seed, string.IsNullOrWhiteSpace(name) ? "DEFY" : name.Trim(), region, yearZero: yearZero);
            _pending = null;
            _counter = null;
            return State();
        });

        [JSExport]
        public static string RegionList() => Guard(() => Regions().Select(r => new { r.Id, r.Country }).ToList());

        [JSExport]
        public static string GetState() => Guard(State);

        private static object State()
        {
            var w = W; var p = w.Player;
            var next = w.Upcoming.OrderBy(e => e.Week).FirstOrDefault();
            return new
            {
                name = p.Name,
                week = w.Week,
                year = w.Year,
                weekOfYear = w.WeekOfYear,
                money = p.Money, payScale = Math.Round((p.PayScale - 1) * 100),
                weeklyCosts = w.WeeklyCosts,
                reputation = p.Reputation,
                eventsHeld = p.EventsHeld, realCards = W.Proven().RealCards, fullCard = GameWorld.FullCardBouts,
                champions = p.Champions.Count,
                prospects = p.Deals.Count,
                roster = p.Contracts.Count,
                scouts = w.Scouts.Count,
                ppvUnlocked = p.Reputation >= 45,
                nextEvent = next == null || w.Bankrupt ? null : new { next.Name, weeksOut = next.Week - w.Week, bouts = next.Bouts.Count },
                readyWeek = w.Bankrupt ? -1 : w.ReadyWeek(GameWorld.FullCardBouts),
                eventProfitTotal = w.Events.Where(x => x.PromotionId == p.Id && x.Done && x.Finances != null).Sum(x => x.Finances!.Profit),
                runningCostsPaid = w.RunningCostsPaid,
                hasResults = w.LastPlayerEvent != null,
                news = w.News.Skip(Math.Max(0, w.News.Count - 60)).Reverse().Select(n => new { n.Week, n.Text, n.Important, label = $"Y{n.Week / 52 + 1} W{n.Week % 52 + 1}" }).ToList(),
                investor = GameWorld.InvestorName, investment = GameWorld.StartingInvestment,
                belts = p.Belts.Select(b => b.ToString()).ToList(),
                sponsorships = w.Sponsorships.Count, sponsorshipCosts = w.SponsorshipCosts, referrals = w.Referrals.Count,
                overhead = w.Overhead, debt = w.Debt, bankrupt = w.Bankrupt, inbox = w.OpenDecisions.Count(),
                tv = w.Tv == null ? null : new { w.Tv.Network, w.Tv.PerEvent, w.Tv.EndWeek, w.Tv.MinEventsPerYear },
                teamCoaches = w.TeamCoaches(p).Count(), coachedFighters = w.Roster(p).Count(f => f.CoachId != ""),
                runwayWeeks = w.WeeklyCosts <= 0 ? 999 : (int)Math.Max(0, p.Money / w.WeeklyCosts),
                theaterAt = Venue.All[1].MinReputation, arenaAt = Venue.All[2].MinReputation, ppvAt = 45,
                rival = w.Nemesis == null ? null : new { w.Nemesis.Name, w.Nemesis.Short, w.Nemesis.Reputation },
                facilities = w.Facilities.Values.Sum(), frontOffice = w.FrontOffice,
                brandSponsors = w.SponsorDeals.Count, goalsDone = w.Goals.Count(g => g.Done), goalsTotal = w.Goals.Count,
                promotions = w.Promotions.Select(x => new { x.Id, x.Name, x.Short, x.Tagline, x.Reputation, x.IsPlayer, x.Feeder, home = W.RegionName(x.HomeRegionId), roster = x.Contracts.Count, prospects = x.Deals.Count, champions = x.Champions.Count, x.EventsHeld }).ToList(),
            };
        }

        [JSExport]
        public static string Advance(int weeks) => Guard(() =>
        {
            int before = W.News.Count;
            var last = W.LastPlayerEvent;
            for (int i = 0; i < Math.Max(1, Math.Min(52, weeks)); i++)
            {
                W.AdvanceWeek();
                if (W.LastPlayerEvent != last) break; // stop so the player can watch their card
            }
            var night = W.LastPlayerEvent != last ? W.LastPlayerEvent : null;
            return new { state = State(), fresh = W.News.Skip(before).Select(n => new { n.Week, n.Text, n.Important }).ToList(), night = night?.Id };
        });

        // ------------------------------------------------------------------ camps and scouts

        private static string CampName(string? id) => id == null ? "Home office" : W.Camps.First(c => c.Id == id).Name;

        [JSExport]
        public static string Camps() => Guard(() => W.Camps.Select(c => new
        {
            c.Id, c.Name, c.City, c.Country, style = FighterGenerator.StyleName(c.Style), coaching = c.QualityLabel,
            kids = c.Kids.Count,
            scout = W.Scouts.FirstOrDefault(s => s.CampId == c.Id)?.Name,
            relationship = Math.Round(W.Relationship(c, W.Player)), relationshipLabel = GameWorld.RelationshipLabel(W.Relationship(c, W.Player)),
            sponsorRate = GameWorld.SponsorRate(c), sponsoring = W.SponsorshipOf(c)?.Weekly,
            seen = c.Kids.Count(k => W.Intel.TryGetValue(k.Id, out var i) && i.Looks > 0),
        }).ToList());

        private static object KidRow(Fighter k, bool debug)
        {
            W.Intel.TryGetValue(k.Id, out var i);
            var deal = W.DealFor(k.Id);
            var camp = W.CampOf(k);
            return new
            {
                k.Id, name = k.FullName, k.Age, style = k.Style, weightClass = k.WeightClass.ToString(), amateur = k.AmateurRecord.ToString(),
                country = k.Country, camp = camp?.Name, campId = camp?.Id,
                potential = i == null || i.Looks == 0 ? null : Scouting.PotentialText(i),
                potMean = i == null || i.Looks == 0 ? (double?)null : Math.Round(i.Potential.Mean, 1),
                potLo = i == null || i.Looks == 0 ? (int?)null : i.Potential.Range().lo,
                potHi = i == null || i.Looks == 0 ? (int?)null : i.Potential.Range().hi,
                confidence = i?.ConfidenceLabel ?? "None",
                looks = i?.Looks ?? 0,
                starred = i?.Starred ?? false,
                signedWith = deal == null ? null : W.PromotionOf(deal).Name,
                mine = deal != null && deal.PromotionId == W.Player.Id,
                offerPending = W.Offers.Any(o => o.FighterId == k.Id && o.PromotionId == W.Player.Id),
                rivalOffers = W.Offers.Count(o => o.FighterId == k.Id && o.PromotionId != W.Player.Id),
                truePotential = debug ? k.Potential : (int?)null,
                trueTraits = debug ? k.Traits.Select(ReportWriter.TraitName).ToList() : null,
                ovr = debug ? k.Attributes.Overall : (int?)null,
            };
        }

        [JSExport]
        public static string Camp(string id, bool debug) => Guard(() =>
        {
            var c = W.Camps.First(x => x.Id == id);
            return new
            {
                c.Id, c.Name, c.City, c.Country, style = FighterGenerator.StyleName(c.Style), coaching = c.QualityLabel,
                scout = W.Scouts.FirstOrDefault(s => s.CampId == c.Id)?.Name,
            relationship = Math.Round(W.Relationship(c, W.Player)), relationshipLabel = GameWorld.RelationshipLabel(W.Relationship(c, W.Player)),
            sponsorRate = GameWorld.SponsorRate(c), sponsoring = W.SponsorshipOf(c)?.Weekly,
                kids = c.Kids.OrderByDescending(k => W.Intel.TryGetValue(k.Id, out var i) ? i.Potential.Mean : -1).ThenByDescending(k => k.Age).Select(k => KidRow(k, debug)).ToList(),
            };
        });

        private static object ScoutRow(Scout s, int index) => new
        {
            index, s.Id, s.Name, skill = s.SkillLabel, skillPct = (int)Math.Round(s.Skill * 100), ovr = (int)Math.Round(s.Skill * 100), specialty = s.SpecialtyLabel, salary = s.WeeklySalary,
            home = W.Regions.First(r => r.Id == s.HomeRegionId).Country, kidsPerWeek = s.KidsPerWeek,
            campId = s.CampId, camp = s.CampId == null ? null : CampName(s.CampId), s.WeeksAtCamp,
        };

        [JSExport]
        public static string Scouts() => Guard(() => new
        {
            mine = W.Scouts.Select((s, i) => ScoutRow(s, i)).ToList(),
            market = W.ScoutMarket.Select((s, i) => ScoutRow(s, i)).ToList(),
        });

        [JSExport]
        public static string Hire(int index) => Guard(() => new { message = W.Hire(W.ScoutMarket[index]) });

        [JSExport]
        public static string Fire(int index) => Guard(() => new { message = W.Fire(W.Scouts[index]) });

        [JSExport]
        public static string Send(int scoutIndex, string campId) => Guard(() => new { message = W.AssignScout(W.Scouts[scoutIndex], W.Camps.First(c => c.Id == campId)) });

        [JSExport]
        public static string Prospects(bool debug) => Guard(() => new
        {
            top = W.Intel.Values.Where(i => i.Looks > 0).OrderByDescending(i => i.Potential.Mean).Take(40)
                .Select(i => W.FighterById(i.FighterId)).Where(k => k != null && W.CampOf(k!) != null).Select(k => KidRow(k!, debug)).ToList(),
            signed = W.Player.Deals.Select(d => new { deal = new { d.WeeklyStipend, promise = d.Promise.ToString() }, kid = W.FighterById(d.FighterId) })
                .Where(x => x.kid != null).Select(x => new { x.deal, row = KidRow(x.kid!, debug) }).ToList(),
            graduates = W.Player.Graduates.Select(f => new { f.Id, name = f.FullName, f.Age }).ToList(),
        });

        [JSExport]
        public static string Report(string id, bool debug) => Guard(() =>
        {
            var k = W.FighterById(id)!;
            var camp = W.CampOf(k);
            var i = W.IntelFor(k.Id);
            var deal = W.DealFor(k.Id);
            return new
            {
                row = KidRow(k, debug),
                k.Stance, heightCm = k.HeightCm, campCity = camp?.City,
                groups = Enum.GetValues(typeof(AttrGroup)).Cast<AttrGroup>().Select(g => new
                {
                    name = g.ToString(), lo = i.Looks == 0 ? (int?)null : i.Group(g).Range().lo, hi = i.Looks == 0 ? (int?)null : i.Group(g).Range().hi,
                    truth = debug ? Scouting.GroupValue(k.Attributes, g) : (int?)null,
                }).ToList(),
                traits = i.KnownTraits.Select(t => new { name = ReportWriter.TraitName(t), line = ReportWriter.TraitLine(t) }).ToList(),
                report = i.LastReport, lastScout = i.LastScout, lastSeen = i.LastSeenWeek < 0 ? null : $"Y{i.LastSeenWeek / 52 + 1} W{i.LastSeenWeek % 52 + 1}",
                asking = Recruiting.AskingStipend(k),
                deal = deal == null ? null : new { promotion = W.PromotionOf(deal).Name, deal.WeeklyStipend },
                offers = W.Offers.Where(o => o.FighterId == k.Id).Select(o => new { promotion = W.PromotionById(o.PromotionId).Name, mine = o.PromotionId == W.Player.Id, stipend = o.PromotionId == W.Player.Id ? o.WeeklyStipend : (int?)null }).ToList(),
            };
        });

        [JSExport]
        public static string Star(string id) => Guard(() => { var i = W.IntelFor(id); i.Starred = !i.Starred; return new { starred = i.Starred }; });

        private static Promise ParsePromise(string p) => p == "title" ? Promise.TitleShotBy25 : p == "main" ? Promise.MainEventBy23 : Promise.None;

        private static object OfferOut(OfferResult r) => new
        {
            ok = r.Ok, message = r.Message, interest = r.Interest, score = Math.Round(r.Score, 1),
            reasons = r.Reasons.OrderByDescending(x => Math.Abs(x.value)).Select(x => new { reason = x.reason, value = Math.Round(x.value, 1) }).ToList(),
        };

        [JSExport]
        public static string PreviewOffer(string id, int stipend, string moveCampId, string promise) => Guard(() =>
            OfferOut(W.Preview(W.FighterById(id)!, stipend, string.IsNullOrEmpty(moveCampId) ? null : W.Camps.First(c => c.Id == moveCampId), ParsePromise(promise))));

        [JSExport]
        public static string MakeOffer(string id, int stipend, string moveCampId, string promise) => Guard(() =>
            OfferOut(W.MakeOffer(W.FighterById(id)!, stipend, string.IsNullOrEmpty(moveCampId) ? null : W.Camps.First(c => c.Id == moveCampId), ParsePromise(promise))));

        // ------------------------------------------------------------------ pros

        private static object ProRow(Fighter f)
        {
            var c = W.ContractOf(f.Id);
            var emp = W.EmployerOf(f);
            return new
            {
                f.Id, name = f.FullName, f.FirstName, f.LastName, f.Nickname, f.Age, record = f.Record.ToString(), f.Style, weightClass = f.WeightClass.ToString(),
                f.Country, f.Hometown, finishes = f.Fights.Count(x => x.Result == "W" && x.Finish),
                form = string.Concat(f.Fights.Skip(Math.Max(0, f.Fights.Count - 5)).Select(x => x.Result)),
                recent = RecentForm(f),
                wants = emp == W.Player ? W.Wants(f) : null,
                striking = f.Attributes.StrikingOverall, grappling = f.Attributes.GrapplingOverall,
                discipline = W.Discipline(f), cut = W.CutLabel(f),
                ovr = f.Attributes.Overall, f.Hype, elo = Math.Round(f.Elo), champion = W.IsChampion(f),
                styleText = Personas.PlainStyle(f), mood = emp == W.Player ? f.Persona.MoodLabel : null,
                traits = Personas.Personality.Where(f.Has).Select(ReportWriter.TraitName).ToList(),
                promotion = emp?.Name, promotionShort = emp?.Short, mine = emp == W.Player,
                worldRank = W.WorldRank(f), promoRank = PromoRank(f, emp), onMarket = W.MarketFor(f) != null,
                contract = c == null ? null : new { show = c.ShowPurse, win = c.WinBonus, c.FightsLeft },
                available = W.Available(f, W.Week),
                coachId = f.CoachId, bookedOn = Booked(f) ? W.Events.First(e => !e.Done && e.Bouts.Any(b => !b.Cancelled && (b.AId == f.Id || b.BId == f.Id))).Name : null,
                outWeeks = Math.Max(0, Math.Max(f.UnavailableUntilWeek, f.LastFightWeek < 0 ? 0 : f.LastFightWeek + GameWorld.MinWeeksBetweenFights) - W.Week),
                asking = W.AskFor(f, GameWorld.PreferredLength(f)),
                legacy = new { score = W.Legacy(f).Score, tier = W.Legacy(f).Tier, tierIndex = W.Legacy(f).TierIndex },
                builtHere = emp == W.Player && W.BuiltHere(f),
            };
        }

        /// <summary>
        /// The last five fights, newest first. Fights in this save carry the opponent and method; for a
        /// fighter with a record from before the game started, the rest is filled from that record.
        /// </summary>
        private static List<object> RecentForm(Fighter f)
        {
            var list = new List<object>();
            for (int i = f.Fights.Count - 1; i >= 0 && list.Count < 5; i--)
            {
                var x = f.Fights[i];
                var m = x.Method ?? "";
                string how = m.IndexOf("Sub", StringComparison.OrdinalIgnoreCase) >= 0 ? "SUB"
                    : m.IndexOf("KO", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("Stoppage", StringComparison.OrdinalIgnoreCase) >= 0 ? "KO"
                    : m.IndexOf("Decision", StringComparison.OrdinalIgnoreCase) >= 0 ? "DEC" : x.Finish ? "FIN" : "DEC";
                list.Add(new { r = x.Result, how, vs = x.OpponentName, rd = x.Round, title = x.Title });
            }
            // What's left of the record from before the game started.
            int w = f.Record.Wins - f.Fights.Count(x => x.Result == "W"), l = f.Record.Losses - f.Fights.Count(x => x.Result == "L");
            uint h = 2166136261;
            foreach (char ch in f.Id) h = (h ^ ch) * 16777619;
            while (list.Count < 5 && w + l > 0)
            {
                h = h * 1103515245 + 12345;
                bool win = (h >> 8) % (uint)(w + l) < (uint)w;
                if (win) w--; else l--;
                list.Add(new { r = win ? "W" : "L", how = (string?)null, vs = (string?)null, rd = 0, title = false });
            }
            return list;
        }

        private static WeightClass? Wc(string s) => Enum.TryParse<WeightClass>(s, true, out var wc) ? wc : (WeightClass?)null;

        /// <summary>Every time two fighters have met, newest first, told from the first fighter's side.</summary>
        private static List<object> Meetings(Fighter a, Fighter c) =>
            a.Fights.Where(x => x.OpponentId == c.Id).OrderByDescending(x => x.Week)
                .Select(x => (object)new { label = WeekLabel(x.Week), weeksAgo = W.Week - x.Week, winner = x.Result == "W" ? a.LastName : x.Result == "L" ? c.LastName : null, x.Method, x.Round, x.Event, x.Title }).ToList();

        [JSExport]
        public static string History(string aId, string bId) => Guard(() => Meetings(W.FighterById(aId)!, W.FighterById(bId)!));

        [JSExport]
        public static string Roster() => Guard(() => W.Roster(W.Player).OrderBy(f => f.WeightClass).ThenByDescending(f => f.Elo).Select(ProRow).ToList());

        static int? PromoRank(Fighter f, Promotion? emp)
        {
            if (emp == null || W.IsChampion(f)) return null;
            emp.Champions.TryGetValue(f.WeightClass, out var champ);
            int i = W.Rankings(emp, f.WeightClass).Where(x => x.Id != champ).ToList().IndexOf(f);
            return i < 0 ? null : i + 1;
        }

        [JSExport]
        public static string Rankings(string weightClass) => Guard(() =>
        {
            var wc = Wc(weightClass) ?? WeightClass.Lightweight;
            return W.Promotions.Select(p => new
            {
                p.Id, p.Name, p.IsPlayer,
                champion = p.Champions.TryGetValue(wc, out var cid) ? cid : null,
                // The champion heads the list; everyone else is ranked below them.
                fighters = W.Rankings(p, wc).OrderByDescending(f => p.Champions.TryGetValue(wc, out var c) && c == f.Id).Select(ProRow).ToList(),
            }).ToList();
        });

        [JSExport]
        public static string FreeAgents(string weightClass) => Guard(() =>
        {
            var wc = Wc(weightClass);
            return W.FreeAgents.Where(f => wc == null || f.WeightClass == wc).OrderByDescending(f => f.Attributes.Overall).Take(40).Select(ProRow).ToList();
        });

        [JSExport]
        public static string Fighter(string id) => Guard(() =>
        {
            var f = W.FighterById(id)!;
            var a = f.Attributes;
            var attrs = Attributes.All.Select(x => new { id = x.ToString(), group = Attributes.GroupOf(x).ToString(), value = a[x] }).ToList();
            return new
            {
                row = ProRow(f), display = f.DisplayName, f.Hometown, f.Country, stance = f.Stance.ToString(), heightCm = f.HeightCm, reachCm = f.ReachCm,
                weightLb = GameWorld.WeightLimit(f.WeightClass), coach = W.CoachOf(f)?.Name, missChance = Math.Round(W.MissChance(f) * 100, 1),
                groups = new { striking = a.StrikingOverall, grappling = a.GrapplingOverall, physical = a.PhysicalOverall, mental = a.MentalOverall },
                attrs,
                rivals = W.Pros.Where(o => o != f && W.HeatBetween(f, o) >= 10).OrderByDescending(o => W.HeatBetween(f, o)).Take(4)
                    .Select(o => new { o.Id, name = o.FullName, heat = Math.Round(W.HeatBetween(f, o)) }).ToList(),
                wants = W.Wants(f),
                preferredLength = GameWorld.PreferredLength(f),
                mismatches = f.Attributes.Overall >= 65 ? GameWorld.MismatchStreak(f) : 0,
                fights = f.Fights.AsEnumerable().Reverse().Take(20).Select(x => new { x.Result, opponent = x.OpponentName, x.OpponentId, x.Method, x.Round, x.Event, x.Title, x.Upset, x.Statement, label = $"Y{x.Week / 52 + 1} W{x.Week % 52 + 1}" }).ToList(),
                arcs = W.ArcsOf(f, activeOnly: false).OrderByDescending(a => a.Active).ThenByDescending(a => a.StartWeek).Take(6).Select(ArcOut).ToList(),
                calledOut = W.Callouts.TryGetValue(f.Id, out var co) ? W.FighterById(co)?.FullName : null,
                person = PersonOut(f),
                legacy = LegacyOut(f),
                reigns = W.Reigns.Where(r => r.FighterId == f.Id).OrderByDescending(r => r.StartWeek).Select(ReignOut).ToList(),
                builtHere = W.EmployerOf(f) == W.Player && W.BuiltHere(f), fightsForYou = W.FightsForYou(f),
                attitude = f.Has(Trait.Mercenary) ? "Follows the money." : f.Has(Trait.FrontRunner) ? "Protective of their record." : f.Has(Trait.Clutch) ? "Wants the big fights." : "",
            };
        });

        private static object WeighOut(Fighter f, WeighIn w) => new { name = f.LastName, pounds = w.Pounds, limit = w.Limit, status = w.Status, over = w.Over };

        private static int CardWeek => Next?.Week ?? W.Week + 4;
        private static int ReadyWeek(Fighter f) => Math.Max(f.UnavailableUntilWeek, f.LastFightWeek < 0 ? 0 : f.LastFightWeek + GameWorld.MinWeeksBetweenFights);
        private static bool Ready(Fighter f) => W.Available(f, CardWeek) && !(Next?.Bouts.Any(b => !b.Cancelled && (b.AId == f.Id || b.BId == f.Id)) ?? false);

        private static string WeekLabel(int week) => week < 0 ? "Before" : $"Y{week / 52 + 1} W{week % 52 + 1}";

        /// <summary>Who they are: the person-first part of a profile.</summary>
        private static object PersonOut(Fighter f)
        {
            var p = f.Persona;
            var emp = W.EmployerOf(f);
            bool mine = emp == W.Player;
            return new
            {
                nickname = f.Nickname, f.Hometown, homeGym = p.HomeGym, style = Personas.PlainStyle(f), bio = W.Bio(f),
                loyalTo = f.Has(Trait.Loyal) ? W.LoyalTo(f) : null,
                traits = Personas.Personality.Where(f.Has).Select(t => new { name = ReportWriter.TraitName(t), line = Personas.TraitLine(t), effect = Personas.TraitEffect(t) }).ToList(),
                mood = mine ? new { value = Math.Round(p.Morale), label = p.MoodLabel, reasons = W.MoodReasons(f) } : null,
                walkout = p.WalkoutSong, celebration = p.Celebration, catchphrase = p.Catchphrase, viral = p.ViralMoments,
                friends = W.Friends(f).Take(5).Select(x => new { x.f.Id, name = x.f.FullName, why = x.why, mine = W.EmployerOf(x.f) == W.Player }).ToList(),
                enemies = W.Enemies(f).Select(x => new { x.f.Id, name = x.f.FullName, why = x.why, heat = Math.Round(W.HeatBetween(f, x.f)) }).ToList(),
                timeline = p.Timeline.Select((m, i) => (m, i)).OrderByDescending(x => x.m.Week).ThenBy(x => x.m.Week < 0 ? x.i : -x.i).Select(x => x.m).Take(25).Select(m => new { label = WeekLabel(m.Week), kind = m.Kind.ToString(), m.Text, m.Big }).ToList(),
                memories = W.MemoriesOf(f, W.Player).AsEnumerable().Reverse().Select(m => new { label = WeekLabel(m.Week), m.Text, m.Good, kind = m.Kind.ToString() }).ToList(),
                promises = W.Promises.Where(x => x.FighterId == f.Id).Select(x => new { x.Text, due = WeekLabel(x.DeadlineWeek) }).ToList(),
            };
        }

        [JSExport]
        public static string Sign(string id, int show, int win, int fights) => Guard(() =>
        {
            var f = W.FighterById(id)!;
            var n = W.NegotiateContract(f, show, win, fights);
            _counter = n.Answer == AgentAnswer.Counter ? (id, n.CounterShow, n.CounterWin, fights) : null;
            return new { answer = n.Answer.ToString(), n.Message, counterShow = n.CounterShow, counterWin = n.CounterWin };
        });

        [JSExport]
        public static string AcceptCounter() => Guard(() =>
        {
            if (_counter == null) throw new InvalidOperationException("No counter-offer on the table.");
            var (id, show, win, fights) = _counter.Value;
            _counter = null;
            var n = W.NegotiateContract(W.FighterById(id)!, show, win, fights);
            return new { answer = n.Answer.ToString(), n.Message };
        });

        [JSExport]
        public static string Release(string id) => Guard(() => new { message = W.Release(W.FighterById(id)!) });

        // ------------------------------------------------------------------ stories and press

        private static object ArcOut(Arc a) => new
        {
            a.Id, kind = a.Kind.ToString(), a.Title, a.Active, a.Ending, chapters = a.Chapters, a.FighterId, a.OtherId,
            since = $"Y{a.StartWeek / 52 + 1} W{a.StartWeek % 52 + 1}",
            fighter = W.FighterById(a.FighterId)?.FullName, other = string.IsNullOrEmpty(a.OtherId) ? null : W.FighterById(a.OtherId)?.FullName,
        };

        [JSExport]
        public static string Stories(bool all) => Guard(() =>
        {
            var mine = W.Roster(W.Player).Select(f => f.Id).ToHashSet();
            return W.Arcs.Where(a => a.Active && (all || mine.Contains(a.FighterId) || mine.Contains(a.OtherId)))
                .OrderByDescending(a => a.Chapters.Count).ThenByDescending(a => a.StartWeek).Take(30).Select(ArcOut).ToList();
        });

        [JSExport]
        public static string PressList(bool all) => Guard(() => W.Press.AsEnumerable().Reverse()
            .Where(p => all || p.Mine || p.Kind == PressKind.Recap || p.Kind == PressKind.Callout).Take(40)
            .Select(p => new { p.Id, kind = p.Kind.ToString(), p.Headline, p.Body, p.Mine, p.FighterIds, label = $"Y{p.Week / 52 + 1} W{p.Week % 52 + 1}" }).ToList());

        // ------------------------------------------------------------------ booking

        [JSExport]
        public static string Venues() => Guard(() => Venue.All.Select((v, i) => new
        {
            index = i, v.Name, v.Capacity, v.Rent, v.Production, v.MinReputation, unlocked = W.VenueOpen(v), ownedLevel = v.OwnedLevel,
        }).ToList());

        private static int _selected;
        /// <summary>The event the UI is working on: the one picked with SelectEvent, or the next one.</summary>
        private static FightNight? Next => W.Upcoming.FirstOrDefault(e => e.Id == _selected) ?? W.Upcoming.OrderBy(e => e.Week).FirstOrDefault();
        private static FightNight Sel => Next ?? throw new InvalidOperationException("Book an event first.");
        private static string Label(int week) => $"Y{week / 52 + 1} W{week % 52 + 1}";
        private static object Edit(string? err) => err != null ? throw new InvalidOperationException(err) : Card();

        /// <summary>Your booked events, soonest first.</summary>
        [JSExport]
        public static string ListEvents() => Guard(() => W.Upcoming.OrderBy(e => e.Week).Select(e => new
        {
            e.Id, e.Name, week = e.Week, label = Label(e.Week), weeksOut = e.Week - W.Week, venue = e.Venue.Name, bouts = e.Bouts.Count, selected = e == Next,
        }).ToList());

        [JSExport]
        public static string SelectEvent(int id) => Guard(() =>
        {
            if (W.EventById(id) is not FightNight e || e.Done) throw new InvalidOperationException("No upcoming event with that id.");
            _selected = id;
            return Card();
        });

        /// <summary>Books an event on an exact week (absolute: current week + weeks out). Name is optional.</summary>
        [JSExport]
        public static string BookOn(int week, int venue, int ticket, bool ppv, int ppvPrice, string name) => Guard(() =>
        {
            var e = W.NewEventOn(week, Venue.All[venue], ticket, ppv, ppvPrice, string.IsNullOrWhiteSpace(name) ? null : name);
            _selected = e.Id;
            return Card();
        });

        [JSExport]
        public static string RenameEvent(string name) => Guard(() => Edit(W.Rename(Sel, name)));

        /// <summary>Moves the selected event. With dropConflicts false, bouts that can't make the date come back as an error.</summary>
        [JSExport]
        public static string RescheduleEvent(int week, bool dropConflicts) => Guard(() => Edit(W.Reschedule(Sel, week, dropConflicts)));

        [JSExport]
        public static string SetEventVenue(int venue) => Guard(() => Edit(W.SetVenue(Sel, Venue.All[venue])));

        [JSExport]
        public static string SetBonuses(int fotn, int potn, int potnCount) => Guard(() => Edit(W.SetBonuses(Sel, fotn, potn, potnCount)));

        /// <summary>Moves a bout to a new position on the card (0 is the main event).</summary>
        [JSExport]
        public static string MoveBout(int from, int to) => Guard(() => Edit(W.MoveBout(Sel, from, to)));

        /// <summary>segment: MainCard, Prelims or EarlyPrelims.</summary>
        [JSExport]
        public static string SetBoutSegment(int index, string segment) => Guard(() =>
            Edit(Enum.TryParse<CardSegment>(segment, true, out var seg) ? W.SetSegment(Sel, index, seg) : "Segment is MainCard, Prelims or EarlyPrelims."));

        /// <summary>kind 0 no title, 1 title fight, 2 interim title fight.</summary>
        [JSExport]
        public static string SetBoutTitle(int index, int kind) => Guard(() => Edit(W.SetBoutTitle(Sel, index, kind)));

        /// <summary>Hands out the last fight night's bonuses: a Fight of the Night bout index (-1 for none) and Performance bouts as "1,4".</summary>
        [JSExport]
        public static string ChooseAwards(int fotn, string potn) => Guard(() =>
        {
            var e = W.LastPlayerEvent ?? throw new InvalidOperationException("No fight night yet.");
            var list = (potn ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
            var err = W.ChooseAwards(e, fotn, list);
            if (err != null) throw new InvalidOperationException(err);
            return new { ok = true, state = State() };
        });

        [JSExport]
        public static string SetBoutRounds(int index, int rounds) => Guard(() => Edit(W.SetRounds(Sel, index, rounds)));

        /// <summary>side 0 is fighter A, 1 is fighter B. Can't go below the contract.</summary>
        [JSExport]
        public static string SetBoutPurse(int index, int side, int show, int win) => Guard(() => Edit(W.SetPurse(Sel, index, side, show, win)));

        [JSExport]
        public static string RemoveBout(int index) => Guard(() => Edit(W.RemoveBout(Sel, index)));

        [JSExport]
        public static string CancelEvent() => Guard(() =>
        {
            var e = Sel;
            var err = W.CancelEvent(e);
            if (err != null) throw new InvalidOperationException(err);
            _selected = 0;
            return new { message = $"{e.Name} is cancelled.", state = State() };
        });

        /// <summary>Like ProposeBout, but you choose where it goes: MainCard, Prelims or EarlyPrelims.</summary>
        [JSExport]
        public static string ProposeBoutOn(string aId, string bId, bool title, string segment) => Guard(() =>
            Propose(aId, bId, title, Enum.TryParse<CardSegment>(segment, true, out var seg) ? seg : (CardSegment?)null));

        [JSExport]
        public static string Book(int weeksOut, int venue, int ticket, bool ppv, int ppvPrice) => Guard(() =>
        {
            var e = W.NewEventOn(W.Week + weeksOut, Venue.All[venue], ticket, ppv, ppvPrice);
            _selected = e.Id;
            return new { message = $"{e.Name} is set for week {e.Week % 52 + 1} at the {e.Venue.Name.ToLowerInvariant()}." };
        });

        [JSExport]
        public static string Price(int ticket, bool ppv, int ppvPrice) => Guard(() =>
        {
            var e = Sel;
            var err = W.SetPrices(e, ticket, ppv && W.Player.Reputation >= 45, ppvPrice);
            if (err != null) throw new InvalidOperationException(err);
            return Card();
        });

        private static object Fans(FanInterest fi) => new { score = fi.Score, label = fi.Label, reasons = fi.Reasons };

        [JSExport]
        public static string Wants(string weightClass) => Guard(() => new
        {
            // Fights that can actually go on the card you're building come first; the rest say when they'd be ready.
            fights = W.FanWishlist(W.Player, Wc(weightClass), 16).Where(x => x.fans.Score >= 30 && !Booked(x.a) && !Booked(x.b))
                .Select(x => new { x, ready = Ready(x.a) && Ready(x.b), readyWeek = Math.Max(ReadyWeek(x.a), ReadyWeek(x.b)) })
                .OrderByDescending(y => y.ready).Take(12)
                .Select(y => new { a = ProRow(y.x.a), b = ProRow(y.x.b), fans = Fans(y.x.fans), y.ready, readyLabel = y.ready ? null : WeekLabel(y.readyWeek) }).ToList(),
            asks = W.Roster(W.Player).Select(f => new { f, w = W.Wants(f) }).Where(x => x.w.Count > 0).OrderByDescending(x => x.f.Hype).Take(10)
                .Select(x => new { x.f.Id, name = x.f.FullName, wants = x.w }).ToList(),
        });

        /// <summary>Already in a bout on one of your upcoming cards.</summary>
        private static bool Booked(Fighter f) => W.Events.Any(e => !e.Done && e.Bouts.Any(b => !b.Cancelled && (b.AId == f.Id || b.BId == f.Id)));

        private static object AnswerOut(BoutAnswer a) => new { a.Fighter.Id, name = a.Fighter.FullName, stance = a.Stance.ToString(), extra = a.ExtraPurse, line = a.Line, wanted = a.Wanted, mercenary = a.Fighter.Has(Trait.Mercenary) };

        [JSExport]
        public static string ProposeBout(string aId, string bId, bool title) => Guard(() => Propose(aId, bId, title, null));

        private static object Propose(string aId, string bId, bool title, CardSegment? segment)
        {
            var e = Sel;
            var pr = W.ProposeBout(e, W.FighterById(aId)!, W.FighterById(bId)!, title, out var err, segment);
            if (err != null) throw new InvalidOperationException(err);
            _pending = null;
            object? booked = null;
            int holdouts = 0;
            if (!pr.Declined)
            {
                // Booked at contract terms. Anyone who wanted more calls later through the inbox.
                var e2 = W.BookWithHoldouts(pr);
                booked = e2 == null ? (object)true : e2;
                if (e2 == null) holdouts = new[] { pr.AnswerA, pr.AnswerB }.Count(x => x.Stance == BoutStance.Demand && x.ExtraPurse > 0);
            }
            return new { fans = Fans(pr.Fans), a = AnswerOut(pr.AnswerA), b = AnswerOut(pr.AnswerB), declined = pr.Declined, pending = false, booked, holdouts, segment = pr.Segment.ToString() };
        }

        [JSExport]
        public static string PayDemands(int payA, int payB) => Guard(() =>
        {
            var pr = _pending ?? throw new InvalidOperationException("No bout waiting on money.");
            _pending = null;
            var err = W.ConfirmBout(pr, payA, payB);
            return new { booked = err == null, message = err ?? $"Booked {pr.A.FullName} vs {pr.B.FullName}." };
        });

        [JSExport]
        public static string DropBout() => Guard(() => { _pending = null; return new { ok = true }; });

        private static object Money(Finances f) => new
        {
            f.Attendance, f.Gate, f.PpvBuys, f.PpvRevenue, f.TvRights, f.Sponsors, f.Merch,
            f.Purses, f.WinBonuses, f.PerformanceBonuses, f.VenueRent, f.Production, f.Travel, f.Refunds, f.Medicals, f.Sanctioning,
            f.PpvPoints, f.Marketing,
            f.Income, f.Costs, f.Profit,
        };

        [JSExport]
        public static string GetCard() => Guard(Card);

        private static object Card()
        {
            var e = Next;
            if (e == null) return new { none = true };
            var proj = W.Project(e);
            var shares = W.BoutIncome(e, proj);
            return new
            {
                none = false, e.Id, e.Name, week = e.Week % 52 + 1, absoluteWeek = e.Week, postponed = e.Postponed, label = Label(e.Week), weeksOut = e.Week - W.Week, venue = e.Venue.Name, capacity = e.Venue.Capacity, ticketsSold = e.TicketsSold, presaleGate = e.PresaleGate,
                venueIndex = Array.IndexOf(Venue.All, e.Venue),
                region = e.RegionId == "" ? W.Player.HomeRegionId : e.RegionId, competition = Math.Round(W.Competition(e), 2),
                ticket = e.TicketPrice, ppv = e.Ppv, ppvPrice = e.PpvPrice, draw = Math.Round(W.CardDraw(e)),
                marketing = e.Marketing, marketingLevels = GameWorld.MarketingLevels, buzz = Math.Round((W.Buzz(e) - 1) * 100), mediaLevel = W.Level("media"),
                fotnBonus = e.FotnBonus, potnBonus = e.PotnBonus, potnCount = e.PotnCount, generousBonuses = W.GenerousBonuses(e),
                normalBonus = W.PerformanceBonus(W.Player), maxBouts = GameWorld.MaxBouts, maxMainCard = GameWorld.MaxMainCard,
                bouts = e.Bouts.Select((b, i) =>
                {
                    var a = W.FighterById(b.AId)!; var c = W.FighterById(b.BId)!;
                    var odds = W.Odds(a, c);
                    var (sa, wa) = W.PurseFor(b, 0); var (sc, wc) = W.PurseFor(b, 1);
                    var ca = W.ContractOf(a.Id); var cc = W.ContractOf(c.Id);
                    return new
                    {
                        index = i, a = ProRow(a), b = ProRow(c), meetings = Meetings(a, c), oddsA = odds.a, oddsB = odds.b, chanceA = Math.Round(W.WinChance(a, c) * 100), edges = DefyMma.Core.Fight.Matchup.Edges(a, c).Take(3).Select(x => new { area = x.Area, points = x.Points, note = x.Note }).ToList(), weightClass = b.WeightClass.ToString(), title = b.TitleFight, interim = b.Interim,
                        rounds = b.Rounds, roundsLocked = b.TitleFight || b.Interim, segment = b.Segment.ToString(), mainEvent = b.IsMainEvent,
                        extra = b.ExtraA + b.ExtraB,
                        purseA = new { show = sa, win = wa, minShow = ca?.ShowPurse ?? 0, minWin = ca?.WinBonus ?? 0 },
                        purseB = new { show = sc, win = wc, minShow = cc?.ShowPurse ?? 0, minWin = cc?.WinBonus ?? 0 },
                        fans = Fans(W.Fans(a, c, b.TitleFight)),
                        planA = b.PlanA.ToString(), planB = b.PlanB.ToString(), cornerA = b.CornerA.ToString(), cornerB = b.CornerB.ToString(),
                        coachA = W.CoachOf(a)?.Name, coachB = W.CoachOf(c)?.Name,
                        // What this fight costs (purses, expected win bonus, extras) and roughly what it brings in.
                        cost = sa + sc + (long)(wa * W.WinChance(a, c) + wc * (1 - W.WinChance(a, c))) + b.ExtraA + b.ExtraB,
                        earns = shares[i],
                    };
                }).ToList(),
                money = Money(proj),
            };
        }

        [JSExport]
        public static string Results() => Guard(() => ResultsFor(W.LastPlayerEvent));

        /// <summary>The full results of any of your past cards (or the last one, for id below 0).</summary>
        [JSExport]
        public static string ResultsOf(int id) => Guard(() => ResultsFor(id < 0 ? W.LastPlayerEvent : PastEvent(id)));

        private static FightNight PastEvent(int id) =>
            W.EventById(id) is FightNight e && e.Done && e.PromotionId == W.Player.Id ? e : throw new InvalidOperationException("No past card of yours with that id.");

        private static object ResultsFor(FightNight? e)
        {
            if (e == null) return new { none = true };
            var (fotn, potn) = W.AwardsAll(e);
            bool last = e == W.LastPlayerEvent;
            return new
            {
                none = false, e.Id, e.Name, week = e.Week % 52 + 1, label = Label(e.Week), venue = e.Venue.Name, last,
                fotnBonus = e.FotnBonus, potnBonus = e.PotnBonus, potnCount = e.PotnCount,
                canChoose = last && W.Week <= e.Week + 3, chosen = e.ChosenFotn != null || e.ChosenPotn != null,
                fotnIndex = fotn == null ? -1 : e.Bouts.IndexOf(fotn), potnIndexes = potn.Select(x => e.Bouts.IndexOf(x)).ToList(),
                bouts = e.Bouts.Select((b, i) =>
                {
                    var a = W.FighterById(b.AId)!; var c = W.FighterById(b.BId)!;
                    var r = b.Result;
                    return new
                    {
                        index = i, a = new { a.Id, name = a.FullName, a.LastName }, b = new { c.Id, name = c.FullName, c.LastName }, title = b.TitleFight, interim = b.Interim,
                        cancelled = b.Cancelled, reason = b.CancelReason,
                        weighIn = b.WeighA == null || b.WeighB == null ? null : new[] { WeighOut(a, b.WeighA), WeighOut(c, b.WeighB) },
                        winner = r?.Winner, method = r?.MethodText, round = r?.Round, time = r?.Time,
                        award = b == fotn ? "Fight of the Night" : potn.Contains(b) ? "Performance of the Night" : null,
                        segment = b.Segment.ToString(),
                        drama = r == null ? null : DramaOut(e, b, 3),
                        insights = r == null ? null : W.Insights(b).Where(x => x.Kind != "Coach" && (x.Verdict != 0 || !x.Text.StartsWith("Natural game"))).Take(3).Select(InsightOut).ToList(),
                    };
                }).ToList(),
                money = e.Finances == null ? null : Money(e.Finances),
            };
        }

        private static object InsightOut(Insight x) => new { kind = x.Kind, side = x.Side, text = x.Text, verdict = x.Verdict };

        private static object DramaOut(FightNight e, Bout b, int highlights)
        {
            var d = W.DramaOf(e, b);
            return new
            {
                excitement = d.Excitement, swings = d.Swings, rounds = d.RoundMomentum,
                highlights = d.Highlights.Where(h => h.Kind != "finish").Take(highlights).Select(h => new { r = h.Round, t = h.SecondsLeft, a = h.Actor, text = h.Text, kind = h.Kind }).ToList(),
            };
        }

        private static object Ev(FightEvent x) => new { r = x.Round, t = x.SecondsLeft, k = x.Kind.ToString(), a = x.Actor, i = x.Importance, d = x.Detail, x = x.Text, s = x.State, p = x.Pos, st = x.Stats };

        /// <summary>A fighter's record as it stood before (or right after) a given fight, so a replay doesn't give the result away.</summary>
        private static string RecordAt(Fighter f, string eventName, string oppId, bool after)
        {
            int i = f.Fights.FindLastIndex(x => x.Event == eventName && x.OpponentId == oppId);
            if (i < 0) return f.Record.ToString();
            int w = f.Record.Wins, l = f.Record.Losses, d = f.Record.Draws;
            for (int k = after ? i + 1 : i; k < f.Fights.Count; k++)
            {
                var r = f.Fights[k].Result;
                if (r == "W") w--; else if (r == "L") l--; else d--;
            }
            return d > 0 ? $"{w}-{l}-{d}" : $"{w}-{l}";
        }

        private static object Tape(Fighter f, FightNight? e = null, Fighter? opp = null, bool title = false) => new
        {
            f.Id, first = f.FirstName, last = f.LastName, nick = f.Nickname,
            rec = e == null ? f.Record.ToString() : RecordAt(f, e.Name, opp!.Id, false),
            recAfter = e == null ? null : RecordAt(f, e.Name, opp!.Id, true), f.Age, h = f.HeightCm, reach = f.ReachCm,
            stance = f.Stance.ToString(), style = f.Style, home = f.Hometown, f.Hype, rank = W.WorldRank(f), champ = W.IsChampion(f) && !title,
            ovr = new[] { f.Attributes.StrikingOverall, f.Attributes.GrapplingOverall, f.Attributes.PhysicalOverall, f.Attributes.MentalOverall },
        };

        private static object ResultOut(FightResult r) => new
        {
            w = r.Winner, m = r.MethodText, rd = r.Round, tm = r.Time,
            cards = r.Scorecards.Select(c => c).ToList(), rounds = r.RoundScores,
            tot = r.Totals.Select(t => new[] { t.SigLanded, t.SigAttempted, t.HeadLanded, t.BodyLanded, t.LegsLanded, t.Knockdowns, t.Takedowns, t.TakedownAttempts, t.SubAttempts, t.ControlSeconds }).ToList(),
        };

        /// <summary>The full play-by-play of a bout from the last fight night.</summary>
        [JSExport]
        public static string Watch(int boutIndex) => Guard(() => WatchFor(W.LastPlayerEvent ?? throw new InvalidOperationException("No fight night yet."), boutIndex));

        /// <summary>The play-by-play of a bout from any of your past cards.</summary>
        [JSExport]
        public static string WatchIn(int eventId, int boutIndex) => Guard(() => WatchFor(PastEvent(eventId), boutIndex));

        private static object WatchFor(FightNight e, int boutIndex)
        {
            var b = e.Bouts[boutIndex];
            if (b.Cancelled || b.Result == null) throw new InvalidOperationException("That bout never happened.");
            var a = W.FighterById(b.AId)!; var c = W.FighterById(b.BId)!;
            var d = W.DramaOf(e, b);
            var rs = Enumerable.Range(0, Math.Min(b.RoundsA.Count, b.RoundsB.Count)).Select(r => new[] { b.RoundsA[r], b.RoundsB[r] }.Select(st => new[] { st.SigLanded, st.SigAttempted, st.Takedowns, st.TakedownAttempts, st.ControlSeconds }).ToList()).ToList();
            return new
            {
                a = Tape(a, e, c, b.TitleFight || b.Interim), b = Tape(c, e, a, b.TitleFight || b.Interim), rounds = b.Rounds, ev = b.Log.Select(Ev).ToList(), res = ResultOut(b.Result), live = false, rs,
                stamped = b.Log.Count > 0 && b.Log[^1].State != null, title = b.TitleFight, interim = b.Interim, index = boutIndex, segment = b.Segment.ToString(), eventName = e.Name,
                weighIn = b.WeighA == null || b.WeighB == null ? null : new[] { WeighOut(a, b.WeighA), WeighOut(c, b.WeighB) },
                mo = d.Momentum, crowd = d.Crowd, excitement = d.Excitement, swings = d.Swings,
                hl = d.Highlights.Select(h => new { r = h.Round, t = h.SecondsLeft, a = h.Actor, text = h.Text, kind = h.Kind }).ToList(),
                insights = W.Insights(b).Select(InsightOut).ToList(),
            };
        }

        /// <summary>
        /// An exhibition between any two pros, stepped tick by tick so the UI gets live gas and damage.
        /// Runs on its own seed and changes nothing in the world.
        /// </summary>
        [JSExport]
        public static string Exhibition(string aId, string bId, int rounds, int seed) => Guard(() =>
        {
            var a = W.FighterById(aId)!; var c = W.FighterById(bId)!;
            var engine = new FightEngine(a, c, new FightOptions { Seed = (ulong)seed, Rounds = rounds == 5 ? 5 : 3 });
            var evs = new List<object>();
            while (!engine.IsOver && evs.Count < 6000)
            {
                var step = engine.Step();
                var s = new[] { (int)Math.Round(engine.Stamina(0)), (int)Math.Round(engine.Stamina(1)), (int)Math.Round(engine.HeadDamage(0) + engine.BodyDamage(0) * 0.5), (int)Math.Round(engine.HeadDamage(1) + engine.BodyDamage(1) * 0.5) };
                string p = engine.Position == Position.Distance ? "D" : engine.Position == Position.Clinch ? "C" : $"G{engine.TopIndex}{engine.GroundPosition}";
                var st = engine.LiveStats();
                foreach (var x in step) evs.Add(new { r = x.Round, t = x.SecondsLeft, k = x.Kind.ToString(), a = x.Actor, i = x.Importance, d = x.Detail, x = x.Text, s, p, st });
            }
            var rs = Enumerable.Range(0, engine.RoundStats(0).Count).Select(r => new[] { 0, 1 }.Select(cn => { var st = engine.RoundStats(cn)[r]; return new[] { st.SigLanded, st.SigAttempted, st.Takedowns, st.TakedownAttempts, st.ControlSeconds }; }).ToList()).ToList();
            return new { a = Tape(a), b = Tape(c), rounds, ev = evs, rs, res = ResultOut(engine.Result!), live = true };
        });

        // ------------------------------------------------------------------ the living world

        /// <summary>Every promotion with its role, size, belts and share of the world's top 10.</summary>
        [JSExport]
        public static string PromotionsInfo() => Guard(() => W.Promotions.OrderByDescending(p => p.Reputation).Select(p => new
        {
            p.Id, p.Name, p.Short, p.Tagline, p.Reputation, p.IsPlayer, p.EventsHeld, p.Feeder, home = W.RegionName(p.HomeRegionId),
            roster = p.Contracts.Count,
            champions = p.Champions.Select(c => new { weightClass = c.Key.ToString(), id = c.Value, name = W.FighterById(c.Value)?.FullName }).ToList(),
            worldTop10 = Enum.GetValues(typeof(WeightClass)).Cast<WeightClass>().Sum(wc => W.WorldRankings(wc).Take(10).Count(f => W.EmployerOf(f) == p)),
            nextEventWeek = p.IsPlayer ? (int?)null : p.NextEventWeek,
        }).ToList());

        /// <summary>World rankings for a division, across every promotion.</summary>
        [JSExport]
        public static string WorldRankings(string weightClass) => Guard(() =>
            W.WorldRankings(Wc(weightClass) ?? WeightClass.Lightweight).Take(15).Select(ProRow).ToList());

        [JSExport]
        public static string PoundForPound() => Guard(() => W.PoundForPound(15).Select(ProRow).ToList());

        /// <summary>Contract watch: deals ending, free agents in demand, the best rival bid, and the deadline.</summary>
        [JSExport]
        public static string MarketList() => Guard(() => W.Market
            .Select(m => (m, f: W.FighterById(m.FighterId)!))
            .OrderByDescending(x => x.m.FromId == W.Player.Id).ThenByDescending(x => x.f.Elo)
            .Select(x =>
            {
                var best = W.BestRivalBid(x.m, x.f);
                var from = x.m.FromId == "" ? null : W.PromotionById(x.m.FromId);
                return new
                {
                    fighter = ProRow(x.f),
                    from = from?.Name, fromShort = from?.Short, yours = from?.IsPlayer == true, freeAgent = from == null,
                    closesWeek = x.m.DecideWeek, closesIn = x.m.DecideWeek - W.Week, closesLabel = $"Y{x.m.DecideWeek / 52 + 1} W{x.m.DecideWeek % 52 + 1}",
                    bids = x.m.Bids.Count,
                    bestBid = best == null ? null : new { promotion = W.PromotionById(best.PromotionId).Name, promotionShort = W.PromotionById(best.PromotionId).Short, best.Show, best.Win, best.Fights },
                };
            }).ToList());

        /// <summary>The price to buy a fighter out of a rival contract, or why they're not for sale. Bid on market fighters with Sign.</summary>
        [JSExport]
        public static string BuyoutQuote(string id) => Guard(() =>
        {
            var f = W.FighterById(id)!;
            var fee = W.BuyoutFee(f, out var why);
            return new
            {
                forSale = fee != null, fee, reason = why,
                from = W.EmployerOf(f)?.Name, fightsLeft = W.ContractOf(f.Id)?.FightsLeft,
                askingShow = Agents.AskingShow(f, false, W.Player.Reputation), askingWin = Agents.AskingWin(f, false, W.Player.Reputation),
                money = W.Player.Money, preferredLength = GameWorld.PreferredLength(f),
            };
        });

        [JSExport]
        public static string Buyout(string id, int show, int win, int fights) => Guard(() =>
        {
            var n = W.Buyout(W.FighterById(id)!, show, win, fights);
            return new { answer = n.Answer.ToString(), n.Message, counterShow = n.CounterShow, counterWin = n.CounterWin, money = W.Player.Money };
        });

        // ------------------------------------------------------------------ belts and gyms

        /// <summary>Every division's belt: owned or its price, and the champion if there is one.</summary>
        [JSExport]
        public static string Belts() => Guard(() => new
        {
            body = GameWorld.SanctioningBody, bodyShort = GameWorld.SanctioningShort, money = W.Player.Money,
            belts = Enum.GetValues(typeof(WeightClass)).Cast<WeightClass>().Select(wc => new
            {
                weightClass = wc.ToString(), owned = W.OwnsBelt(W.Player, wc), price = GameWorld.BeltPrice(wc),
                champion = W.Player.Champions.TryGetValue(wc, out var id) ? new { id, name = W.FighterById(id)?.FullName } : null,
            }).ToList(),
        });

        [JSExport]
        public static string BuyBelt(string weightClass) => Guard(() =>
        {
            var wc = Wc(weightClass) ?? throw new InvalidOperationException("Which weight class?");
            var err = W.BuyBelt(wc);
            if (err != null) throw new InvalidOperationException(err);
            return new { message = $"The {wc} belt is yours. Book a title fight to crown your first champion.", money = W.Player.Money };
        });

        /// <summary>Gyms with their sponsorship rate and how they feel about you and the rivals. filter: "", a country, or "mine".</summary>
        [JSExport]
        public static string Gyms(string filter) => Guard(() => W.Camps
            .Where(c => string.IsNullOrEmpty(filter) || c.Country.Contains(filter, StringComparison.OrdinalIgnoreCase) || (filter == "mine" && W.SponsorshipOf(c) != null))
            .OrderByDescending(c => W.SponsorshipOf(c) != null).ThenByDescending(c => W.Relationship(c, W.Player)).ThenByDescending(c => c.Quality)
            .Select(c => new
            {
                c.Id, c.Name, c.City, c.Country, coaching = c.QualityLabel, best = BestClass(c), quality = (int)Math.Round(c.Quality * 100), ovr = (int)Math.Round(c.Quality * 80 + Math.Min(100, c.Kids.Count * 4) * 0.2), style = FighterGenerator.StyleName(c.Style), kids = c.Kids.Count,
                rate = GameWorld.SponsorRate(c), sponsoring = W.SponsorshipOf(c)?.Weekly,
                relationship = Math.Round(W.Relationship(c, W.Player)), label = GameWorld.RelationshipLabel(W.Relationship(c, W.Player)),
                rivals = W.Promotions.Where(p => !p.IsPlayer && c.Relationships.TryGetValue(p.Id, out var r) && r >= 25).Select(p => p.Short).ToList(),
            }).ToList());

        /// <summary>Starts, changes or (weekly 0) ends a gym sponsorship.</summary>
        [JSExport]
        public static string Sponsor(string campId, int weekly) => Guard(() =>
            new { message = W.Sponsor(W.Camps.First(c => c.Id == campId), weekly), weeklyCosts = W.WeeklyCosts });

        /// <summary>Fighters gyms have sent you. Sign them with Sign; they take about 20% less from you.</summary>
        [JSExport]
        public static string Referrals() => Guard(() => W.Referrals.Select(x => new
        {
            fighter = ProRow(W.FighterById(x.FighterId)!), gym = W.Camps.First(c => c.Id == x.CampId).Name, weeksLeft = x.ExpiresWeek - W.Week,
        }).ToList());
    
        // ------------------------------------------------------------------ inbox, coaches, plans, business, goals

        /// <summary>Decisions waiting on you. Answer with Answer(id, option); unanswered ones take their default when they expire.</summary>
        [JSExport]
        public static string Inbox() => Guard(() => new
        {
            open = W.OpenDecisions.OrderByDescending(d => d.Big).ThenBy(d => d.ExpiresWeek).Select(d => new { d.Id, d.Kind, d.Title, d.Text, d.Options, d.Default, d.ExpiresWeek, expiresIn = d.ExpiresWeek - W.Week, d.FighterIds, d.Big }).ToList(),
            recent = W.Inbox.Where(d => d.Resolved).Reverse().Take(15).Select(d => new { d.Id, d.Kind, d.Title, d.Chosen, choice = d.Chosen >= 0 && d.Chosen < d.Options.Count ? d.Options[d.Chosen] : null, d.Outcome, d.Week }).ToList(),
        });

        [JSExport]
        public static string Answer(int id, int option) => Guard(() => new { message = W.Answer(id, option), money = W.Player.Money });

        private static object CoachRow(Coach c) => new
        {
            c.Id, c.Name, c.Age, skill = Math.Round(c.Skill * 100), corner = Math.Round(c.Tactics * 100), ovr = Math.Round((c.Skill * 0.6 + c.Tactics * 0.4) * 100), specialty = c.Specialty.ToString(),
            c.Fame, c.Capacity, c.WeeklySalary, gymFee = GameWorld.GymCoachFee(c), c.FormerRecord, c.ChampionsCoached,
            gym = c.CampId == null ? null : W.Camps.First(x => x.Id == c.CampId).Name, c.CampId, staff = c.PromotionId == W.Player.Id,
            fighters = W.FightersOf(c).Select(f => new { f.Id, name = f.FullName, mine = W.EmployerOf(f)?.IsPlayer == true }).ToList(),
        };

        /// <summary>Your staff, coaches for hire, and gym coaches (at gyms you're friendly with, or every gym with filter "all").</summary>
        [JSExport]
        public static string Coaches(string filter) => Guard(() => new
        {
            staff = W.TeamCoaches(W.Player).Select(CoachRow).ToList(),
            market = W.CoachMarket.OrderByDescending(c => c.Skill + c.Tactics).Select(CoachRow).ToList(),
            gyms = W.Camps.Where(c => filter == "all" || W.Relationship(c, W.Player) >= 25 || c.CoachFame >= 40).SelectMany(W.CoachesAt).Select(CoachRow).ToList(),
        });

        [JSExport]
        public static string HireCoach(string id) => Guard(() => new { message = W.HireCoach(W.Coaches.First(c => c.Id == id)), weeklyCosts = W.WeeklyCosts });

        [JSExport]
        public static string FireCoach(string id) => Guard(() => new { message = W.FireCoach(W.Coaches.First(c => c.Id == id)), weeklyCosts = W.WeeklyCosts });

        /// <summary>Who trains a fighter and works their corner. coachId "" removes the coach.</summary>
        [JSExport]
        public static string AssignCoach(string fighterId, string coachId) => Guard(() => new
        {
            message = W.AssignCoach(W.FighterById(fighterId)!, coachId == "" ? null : W.Coaches.First(c => c.Id == coachId)), weeklyCosts = W.WeeklyCosts,
        });

        /// <summary>Game plan and corner strategy for one side of a bout on the selected card.
        /// plan: Natural, Pressure, Counter, Wrestle, KeepItStanding, Submissions. corner: Adapt, StayTheCourse, ProtectTheLead, ChaseTheFinish.</summary>
        [JSExport]
        public static string SetGamePlan(int index, int side, string plan, string corner) => Guard(() =>
        {
            if (!Enum.TryParse<PlanStyle>(plan, true, out var p)) throw new InvalidOperationException("Unknown game plan.");
            if (!Enum.TryParse<CornerStrategy>(corner, true, out var c)) throw new InvalidOperationException("Unknown corner strategy.");
            return Edit(W.SetGamePlan(Sel, index, side, p, c));
        });

        /// <summary>Take the selected event on the road (a region id). Needs reputation 35 away from home.</summary>
        [JSExport]
        public static string SetEventRegion(string regionId) => Guard(() => Edit(W.SetRegion(Sel, regionId)));

        /// <summary>Brand sponsors, the TV deal and what you owe the investor.</summary>
        private static object Proven() { var r = W.Proven(); return new { r.RealCards, r.Revenue, r.BestCrowd, fullCard = GameWorld.FullCardBouts }; }

        /// <summary>One unlock tier: what it needs and how close you are.</summary>
        private static object Tier(GameWorld.Threshold t)
        {
            var r = W.Proven(); var p = W.Player;
            return new
            {
                t.Name, met = t.Met(p, r),
                needs = new[]
                {
                    new { what = "Reputation", have = (long)p.Reputation, need = (long)t.Reputation },
                    new { what = "Real cards held", have = (long)r.RealCards, need = (long)t.RealCards },
                    new { what = "Ticket and PPV money", have = r.Revenue, need = t.Revenue },
                    new { what = "Biggest crowd", have = (long)r.BestCrowd, need = (long)t.Crowd },
                }.Where(x => x.need > 0).ToList(),
            };
        }

        [JSExport]
        public static string Business() => Guard(() => new
        {
            sponsors = W.SponsorDeals.Select(d => new { d.Brand, d.Category, d.PerEvent, d.EventsLeft, condition = d.Condition.ToString(), d.ConditionText, d.Strikes }).ToList(),
            tv = W.Tv == null ? null : new { W.Tv.Network, W.Tv.PerEvent, W.Tv.StartWeek, W.Tv.EndWeek, W.Tv.MinEventsPerYear, W.Tv.Tier },
            debt = W.Debt, bankrupt = W.Bankrupt, overhead = W.Overhead, weeklyCosts = W.WeeklyCosts, money = W.Player.Money,
            beltPrestige = W.Player.Belts.Select(wc => new { weightClass = wc.ToString(), prestige = Math.Round(W.Prestige(W.Player, wc)), stakes = Math.Round(W.TitleStakes(W.Player, wc), 2) }).ToList(),
            proven = Proven(),
            sponsorTiers = GameWorld.SponsorTiers.Select(t => Tier(t)).ToList(),
            tvTiers = GameWorld.TvTiers.Select(t => Tier(t)).ToList(),
        });

        [JSExport]
        public static string Goals() => Guard(() => W.Goals.Select(g => new { g.Id, g.Title, g.Description, g.Reward, g.Done, g.DoneWeek }).ToList());

        [JSExport]
        public static string Retired() => Guard(() => W.Retired.OrderByDescending(f => f.RetiredWeek).Select(f => new
        {
            f.Id, name = f.FullName, record = f.Record.ToString(), weightClass = f.WeightClass.ToString(), f.Age, f.RetiredWeek,
            coaching = W.Coaches.Any(c => c.FormerFighterId == f.Id),
        }).ToList());
    }
}
