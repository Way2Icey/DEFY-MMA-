using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Core.Game
{
    public sealed class NewsItem
    {
        public int Week { get; set; }
        public string Text { get; set; } = "";
        /// <summary>True when it's about something the player is involved in.</summary>
        public bool Important { get; set; }
    }

    public sealed class OfferResult
    {
        public bool Ok { get; set; }
        public string Message { get; set; } = "";
        public Offer? Offer { get; set; }
        public double Score { get; set; }
        public string Interest { get; set; } = "";
        public List<(string reason, double value)> Reasons { get; set; } = new List<(string, double)>();
    }

    /// <summary>
    /// The living world, one week at a time: camps full of kids who train and fight amateur bouts,
    /// your scouts filing reports, rival promotions recruiting, and kids deciding between offers.
    /// </summary>
    public sealed partial class GameWorld
    {
        private static readonly string[] CampSuffixAllRound = { "Top Team", "Fight Academy", "MMA", "Combat Club", "Fight Factory" };

        private readonly FighterGenerator _gen;
        private readonly Rng _rng;
        private readonly HashSet<string> _boutsThisWeek = new HashSet<string>();
        private readonly HashSet<string> _gemAlerts = new HashSet<string>();

        public int Week { get; private set; }
        public int Year => Week / 52 + 1;
        public int WeekOfYear => Week % 52 + 1;
        public List<Camp> Camps { get; } = new List<Camp>();
        public List<Promotion> Promotions { get; } = new List<Promotion>();
        public Promotion Player => Promotions.First(p => p.IsPlayer);
        public List<Scout> Scouts { get; } = new List<Scout>();
        public List<Scout> ScoutMarket { get; } = new List<Scout>();
        public Dictionary<string, FighterIntel> Intel { get; } = new Dictionary<string, FighterIntel>();
        public List<Offer> Offers { get; } = new List<Offer>();
        /// <summary>Every professional fighter in the world, signed or not.</summary>
        public List<Fighter> Pros { get; } = new List<Fighter>();
        /// <summary>Fighters who have hung up the gloves.</summary>
        public List<Fighter> Retired { get; } = new List<Fighter>();
        public IEnumerable<Fighter> FreeAgents => Pros.Where(f => ContractOf(f.Id) == null);
        /// <summary>Everything paid in weekly running costs since the start.</summary>
        public long RunningCostsPaid { get; private set; }
        public List<NewsItem> News { get; } = new List<NewsItem>();
        /// <summary>Kids the player offered and lost to a rival. Seeds for future grudges.</summary>
        public List<(string fighterId, string promotionId, int week)> LostProspects { get; } = new List<(string, string, int)>();
        public IReadOnlyList<Region> Regions => _gen.Regions;

        private GameWorld(FighterGenerator gen, Rng rng)
        {
            _gen = gen;
            _rng = rng;
        }

        // ------------------------------------------------------------------ setup

        /// <summary>
        /// A new game. You start with nothing but the money your investor puts in; pass
        /// starterRoster to begin with two signed fighters per division and every belt (handy for tests).
        /// </summary>
        /// <summary>A fresh world: every pro starts 0-0 with little fame, and every belt starts vacant.</summary>
        public bool YearZero { get; private set; }

        public static GameWorld Create(IEnumerable<Region> regions, ulong seed, string playerName = "DEFY", string playerRegion = "usa", bool starterRoster = false, bool yearZero = false)
        {
            var rng = new Rng(seed);
            var w = new GameWorld(new FighterGenerator(regions, rng), rng);
            w.YearZero = yearZero;
            w.BuildCamps();
            w.Promotions.Add(new Promotion { Id = "defy", Name = playerName, Short = "YOU", HomeRegionId = playerRegion, Reputation = starterRoster ? 30 : 20, Money = StartingInvestment, IsPlayer = true });
            // The rivals. Original names; each plays a familiar role in the sport.
            w.Promotions.Add(new Promotion
            {
                Id = "monarch", Name = "Monarch Fighting Championship", Short = "MFC", HomeRegionId = "usa", Reputation = 80,
                Tagline = "The giant. The best roster, the biggest cards, the deepest pockets.",
                ScoutingQuality = 0.7, ProspectCap = 16, RosterTarget = 8, Spend = 1.25, KeepRate = 0.9, EventGapMin = 2, EventGapMax = 3,
            });
            w.Promotions.Add(new Promotion
            {
                Id = "bastion", Name = "Bastion Fight League", Short = "BFL", HomeRegionId = "usa", Reputation = 56,
                Tagline = "The established number two. Signs veterans the giant lets go and builds its own stars.",
                ScoutingQuality = 0.55, ProspectCap = 10, RosterTarget = 5, Spend = 1.05, KeepRate = 0.7, EventGapMin = 3, EventGapMax = 5,
            });
            w.Promotions.Add(new Promotion
            {
                Id = "zenith", Name = "Zenith Championship", Short = "ZEN", HomeRegionId = "thailand", Reputation = 58,
                Tagline = "Asia's powerhouse. Spectacle, big TV money, and strikers from across the region.",
                ScoutingQuality = 0.6, ProspectCap = 12, RosterTarget = 5, Spend = 1.1, KeepRate = 0.75, EventGapMin = 3, EventGapMax = 4,
            });
            w.Promotions.Add(new Promotion
            {
                Id = "guerreiro", Name = "Liga Guerreiro", Short = "LGR", HomeRegionId = "brazil", Reputation = 38,
                Tagline = "A tough regional league. Its best fighters tend to get bought by someone bigger.",
                ScoutingQuality = 0.55, ProspectCap = 10, RosterTarget = 4, Spend = 0.9, KeepRate = 0.5, EventGapMin = 4, EventGapMax = 6,
            });
            // Regional feeder leagues: small cards, young fighters, and a pipeline to the big shows.
            void Feeder(string id, string name, string shortName, string region, int rep, string tagline) => w.Promotions.Add(new Promotion
            {
                Id = id, Name = name, Short = shortName, HomeRegionId = region, Reputation = rep, Feeder = true, Tagline = tagline,
                ScoutingQuality = 0.4, ProspectCap = 4, RosterTarget = 2, Spend = 0.8, KeepRate = 0.3, EventGapMin = 5, EventGapMax = 7,
            });
            Feeder("northside", "Northside Combat Series", "NCS", "uk_ireland", 27, "Leisure-centre cards in the north of England. Loud crowds, hungry kids, small purses.");
            Feeder("jaguar", "Jaguar Fight Series", "JFS", "mexico", 24, "Mexico's proving ground. Wars on every card, and scouts from the big shows in the front row.");
            Feeder("kodo", "Kodo Fight Night", "KFN", "japan", 30, "Tokyo's old-school league. Technical, proud, and short of money.");
            Feeder("steppe", "Steppe Combat League", "SCL", "caucasus", 26, "Wrestlers and sambo players from the mountains. Their champions rarely stay long.");
            Feeder("southern", "Southern Cross FC", "SXF", "oceania", 22, "Pub-car-park cards turned TV pilot. Big hitters, thin rosters.");
            foreach (var p in w.Promotions) if (!w.Regions.Any(r => r.Id == p.HomeRegionId)) p.HomeRegionId = w.Regions[0].Id;
            foreach (var p in w.Promotions) { p.StartReputation = p.Reputation; p.ReputationExact = p.Reputation; }

            w.Scouts.Add(w.NewScout(playerRegion, 0.5, null));
            w.Scouts.Add(w.NewScout(w.RandomRegion(), rng.Range(0.35, 0.6), w.RandomSpecialty()));
            for (int i = 0; i < 6; i++) w.ScoutMarket.Add(w.NewScout(w.RandomRegion(), rng.Range(0.3, 0.9), w.RandomSpecialty()));
            w.InitPros(starterRoster);
            foreach (var p in w.Promotions.Where(p => !p.IsPlayer || starterRoster))
                foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass))) p.Belts.Add(wc);
            w.SeedRivalGyms();
            w.BuildCoaches();
            w.SeedPrestige();
            w.BuildGoals();
            if (yearZero) w.Say($"Year Zero: the sport starts today. Every pro is 0-0, nobody has a name yet, and every belt in the world is vacant. The first champions get crowned in the coming months.", true);
            w.Say($"Welcome to {playerName}. {InvestorName}, your investor, has put in ${StartingInvestment:N0}. You have two scouts, no fighters and no belts. Sign some free agents, buy a belt from the {SanctioningShort}, and find the next champion.", true);
            return w;
        }

        /// <summary>The country a region stands for, for display.</summary>
        public string RegionName(string id) => Regions.FirstOrDefault(r => r.Id == id)?.Country ?? id;

        private string RandomRegion() => Regions[_rng.Range(0, Regions.Count)].Id;

        private AttrGroup? RandomSpecialty()
        {
            int r = _rng.Range(0, 6);
            return r < 4 ? (AttrGroup)r : (AttrGroup?)null;
        }

        private Scout NewScout(string regionId, double skill, AttrGroup? specialty)
        {
            var (first, last) = _gen.StaffName(regionId);
            return new Scout
            {
                Id = $"scout-{first}-{last}".ToLowerInvariant().Replace(' ', '-'),
                Name = $"{first} {last}",
                HomeRegionId = regionId,
                Skill = Math.Round(skill, 2),
                Specialty = specialty,
                Optimism = Math.Round(Math.Max(-4, Math.Min(4, _rng.Gaussian() * 2.5)), 1),
                WeeklySalary = (int)Math.Round((300 + skill * 2000) / 50) * 50,
            };
        }

        private void BuildCamps()
        {
            var names = new HashSet<string>();
            foreach (var region in Regions)
            {
                int count = region.Weight >= 1.4 ? 4 : region.Weight >= 0.8 ? 3 : 2;
                for (int i = 0; i < count; i++)
                {
                    var styles = region.Styles.Keys.ToArray();
                    var style = styles.Length == 0 ? Archetype.AllRounder : styles[_rng.Weighted(styles.Select(s => region.Styles[s]).ToArray())];
                    string city = region.Cities[_rng.Range(0, region.Cities.Count)];
                    string name = CampName(city, style);
                    for (int k = 0; k < 20 && !names.Add(name); k++)
                    {
                        city = region.Cities[_rng.Range(0, region.Cities.Count)];
                        name = CampName(city, style);
                    }
                    double quality = Math.Round(Math.Max(0.2, Math.Min(0.95, 0.5 + _rng.Gaussian() * 0.18)), 2);
                    var camp = new Camp
                    {
                        Id = Slug(name),
                        Name = name,
                        RegionId = region.Id,
                        City = city,
                        Country = region.Country,
                        Style = style,
                        Quality = quality,
                        TalentDensity = Math.Round(Math.Max(0, Math.Min(0.5, (quality - 0.3) * 0.4 + _rng.Gaussian() * 0.12)), 2),
                    };
                    int kids = _rng.Range(14, 25);
                    for (int k = 0; k < kids; k++) camp.Kids.Add(NewKid(camp, _rng.Range(13, 19)));
                    Camps.Add(camp);
                }
            }
        }

        private string CampName(string city, Archetype style)
        {
            switch (style)
            {
                case Archetype.Boxer: return $"{city} Boxing Club";
                case Archetype.Kickboxer: return $"{city} Kickboxing";
                case Archetype.MuayThai: return $"{city} Muay Thai";
                case Archetype.Wrestler: return $"{city} Wrestling Club";
                case Archetype.Bjj: return $"{city} Jiu-Jitsu";
                case Archetype.Sambo: return $"{city} Sambo Club";
                case Archetype.Judo: return $"{city} Judo Club";
                case Archetype.Brawler: return $"{city} Fight Club";
                default: return $"{city} {CampSuffixAllRound[_rng.Range(0, CampSuffixAllRound.Length)]}";
            }
        }

        private Fighter NewKid(Camp camp, int age)
        {
            var style = _rng.Chance(0.7) ? camp.Style : (Archetype?)null;
            var kid = _gen.Generate(age, camp.RegionId, style, camp.TalentDensity);
            kid.Hometown = $"{camp.City}, {camp.Country}";
            kid.Persona.HomeGym = camp.Name;
            return kid;
        }

        // ------------------------------------------------------------------ lookups

        public IEnumerable<Fighter> AllKids => Camps.SelectMany(c => c.Kids);

        public Camp? CampOf(Fighter f) => Camps.FirstOrDefault(c => c.Kids.Contains(f));

        // Fighters never leave the world (kids turn pro, pros retire), so an id always finds the same object.
        private readonly Dictionary<string, Fighter> _byId = new Dictionary<string, Fighter>();

        public Fighter? FighterById(string id)
        {
            if (_byId.TryGetValue(id, out var hit)) return hit;
            var f = AllKids.FirstOrDefault(x => x.Id == id) ?? Pros.FirstOrDefault(x => x.Id == id) ?? Retired.FirstOrDefault(x => x.Id == id);
            if (f != null) _byId[id] = f;
            return f;
        }

        /// <summary>Finds kids by id or part of their name.</summary>
        public List<Fighter> Find(string query)
        {
            var exact = AllKids.Where(f => f.Id.Equals(query, StringComparison.OrdinalIgnoreCase) || f.FullName.Equals(query, StringComparison.OrdinalIgnoreCase)).ToList();
            if (exact.Count > 0) return exact;
            return AllKids.Where(f => f.FullName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        public Camp? FindCamp(string query) =>
            Camps.FirstOrDefault(c => c.Id.Equals(query, StringComparison.OrdinalIgnoreCase) || c.Name.Equals(query, StringComparison.OrdinalIgnoreCase))
            ?? Camps.FirstOrDefault(c => c.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);

        public DevelopmentDeal? DealFor(string fighterId) => Promotions.SelectMany(p => p.Deals).FirstOrDefault(d => d.FighterId == fighterId);

        public Promotion PromotionOf(DevelopmentDeal d) => Promotions.First(p => p.Id == d.PromotionId);

        public FighterIntel IntelFor(string fighterId)
        {
            if (!Intel.TryGetValue(fighterId, out var intel))
            {
                intel = new FighterIntel { FighterId = fighterId };
                Intel[fighterId] = intel;
            }
            return intel;
        }

        public int WeeklyCosts => Scouts.Sum(s => s.WeeklySalary) + Player.Deals.Sum(d => d.WeeklyStipend) + SponsorshipCosts
                                + TeamCoachCosts + GymCoachCosts + Overhead;

        // ------------------------------------------------------------------ player actions

        public string AssignScout(Scout s, Camp c)
        {
            s.CampId = c.Id;
            s.WeeksAtCamp = 0;
            return $"{s.Name} is heading to {c.Name} in {c.City}.";
        }

        public string Hire(Scout s)
        {
            ScoutMarket.Remove(s);
            Scouts.Add(s);
            return $"Hired {s.Name} ({s.SkillLabel}, {s.SpecialtyLabel}) for ${s.WeeklySalary:N0} a week.";
        }

        public string Fire(Scout s)
        {
            Scouts.Remove(s);
            return $"{s.Name} has been let go.";
        }

        /// <summary>Previews an offer without making it: how interested the kid would be, and why.</summary>
        public OfferResult Preview(Fighter f, int stipend, Camp? moveTo, Promise promise) => Evaluate(f, stipend, moveTo, promise, Player, false);

        public OfferResult MakeOffer(Fighter f, int stipend, Camp? moveTo, Promise promise) => Evaluate(f, stipend, moveTo, promise, Player, true);

        private OfferResult Evaluate(Fighter f, int stipend, Camp? moveTo, Promise promise, Promotion p, bool commit)
        {
            var camp = CampOf(f);
            if (camp == null) return new OfferResult { Message = $"{f.FullName} isn't at a camp." };
            var deal = DealFor(f.Id);
            if (deal != null) return new OfferResult { Message = $"{f.FullName} is already signed with {PromotionOf(deal).Name}." };
            if (stipend <= 0) return new OfferResult { Message = "The stipend has to be more than $0." };
            if (commit && Offers.Any(o => o.FighterId == f.Id && o.PromotionId == p.Id))
                return new OfferResult { Message = $"You already have an offer out to {f.FullName}. They'll answer soon." };

            var offer = new Offer { PromotionId = p.Id, FighterId = f.Id, WeeklyStipend = stipend, MoveToCampId = moveTo?.Id, Promise = promise, MadeWeek = Week };
            var target = moveTo ?? camp;
            double score = Recruiting.Score(offer, f, camp, target, p);
            var result = new OfferResult
            {
                Ok = true,
                Offer = offer,
                Score = score,
                Interest = Recruiting.InterestLabel(score),
                Reasons = Recruiting.Breakdown(offer, f, camp, target, p),
            };
            if (commit)
            {
                Offers.Add(offer);
                var rivals = Offers.Where(o => o.FighterId == f.Id && o.PromotionId != p.Id).Select(o => PromotionById(o.PromotionId).Name).ToList();
                result.Message = $"Offer sent to {f.FullName}: ${stipend:N0} a week. They'll decide within {Recruiting.DecisionWeeks} weeks."
                                 + (rivals.Count > 0 ? $" Heads up: {string.Join(" and ", rivals)} already made an offer." : "");
            }
            return result;
        }

        public Promotion PromotionById(string id) => Promotions.First(p => p.Id == id);

        // ------------------------------------------------------------------ the week

        public void AdvanceWeek()
        {
            if (Bankrupt) return;
            Week++;
            _boutsThisWeek.Clear();

            foreach (var camp in Camps)
                foreach (var kid in camp.Kids)
                    Development.AdvanceWeek(kid, TrainingFocus.Balanced, camp.Quality, _rng);

            AmateurCards();
            ScoutsWork();
            GymWeek();
            Player.Money -= WeeklyCosts;
            RunningCostsPaid += WeeklyCosts;
            if (Player.Money < 0 && Player.Money + WeeklyCosts >= 0)
                Say("You're in the red. Let a scout go or drop a prospect before the bank does it for you.", true);
            RivalsRecruit();
            ResolveOffers();
            ProWeek();
            if (Week % 52 == 0) NewYear();
        }

        private void AmateurCards()
        {
            foreach (var region in Regions)
            {
                if (!_rng.Chance(0.35)) continue;
                var eligible = Camps.Where(c => c.RegionId == region.Id).SelectMany(c => c.Kids).Where(k => k.Age >= 16).ToList();
                foreach (var group in eligible.GroupBy(k => k.WeightClass))
                {
                    var list = group.ToList();
                    if (list.Count < 2 || !_rng.Chance(0.5)) continue;
                    var a = list[_rng.Range(0, list.Count)];
                    var b = list.Where(x => x != a && Math.Abs(x.Attributes.Overall - a.Attributes.Overall) <= 10).OrderBy(_ => _rng.NextDouble()).FirstOrDefault();
                    if (b == null) continue;
                    var engine = new FightEngine(a, b, new FightOptions { Seed = _rng.NextUInt() });
                    var r = engine.RunToEnd();
                    Development.RecordFight(a, b, r, 0, engine.HeadDamage(0), _rng, amateur: true);
                    Development.RecordFight(b, a, r, 1, engine.HeadDamage(1), _rng, amateur: true);
                    _boutsThisWeek.Add(a.Id);
                    _boutsThisWeek.Add(b.Id);

                    bool aMine = Watched(a), bMine = Watched(b);
                    if (aMine || bMine)
                    {
                        string winner = r.Winner < 0 ? "" : (r.Winner == 0 ? a : b).FullName;
                        string text = r.Winner < 0
                            ? $"Amateur bout: {a.FullName} and {b.FullName} fought to a draw."
                            : $"Amateur bout: {winner} beat {(r.Winner == 0 ? b : a).FullName} by {r.MethodText.ToLowerInvariant()}{(r.IsFinish ? $" in round {r.Round}" : "")}.";
                        Say(text, Player.Deals.Any(d => d.FighterId == a.Id || d.FighterId == b.Id));
                    }
                }
            }
        }

        /// <summary>Kids the player cares about: signed, starred, or already scouted with promise.</summary>
        private bool Watched(Fighter f) =>
            Player.Deals.Any(d => d.FighterId == f.Id)
            || (Intel.TryGetValue(f.Id, out var i) && (i.Starred || (i.Looks > 0 && i.Potential.Mean >= 74)));

        private void ScoutsWork()
        {
            foreach (var scout in Scouts)
            {
                if (scout.CampId == null) continue;
                var camp = Camps.FirstOrDefault(c => c.Id == scout.CampId);
                if (camp == null || camp.Kids.Count == 0) continue;
                scout.WeeksAtCamp++;

                // First passes on kids nobody has seen, then second looks at the interesting ones.
                var picks = camp.Kids
                    .OrderBy(k => Intel.TryGetValue(k.Id, out var i) ? i.Looks * 10 - (i.Potential.Mean / 10) : -100)
                    .ThenBy(_ => _rng.NextDouble())
                    .Take(scout.KidsPerWeek)
                    .ToList();
                // Anyone fighting this week gets watched too.
                picks.AddRange(camp.Kids.Where(k => _boutsThisWeek.Contains(k.Id) && !picks.Contains(k)));

                foreach (var kid in picks)
                {
                    var intel = IntelFor(kid.Id);
                    Scouting.Observe(scout, kid, intel, camp.RegionId, Week, _boutsThisWeek.Contains(kid.Id), _rng);
                    if (intel.Looks >= 3 && intel.Potential.Mean - intel.Potential.Error >= 78 && _gemAlerts.Add(kid.Id))
                        Say($"{scout.Name} calls from {camp.City}: \"You need to see {kid.FullName}. {kid.Age} years old. I think they're special.\"", true);
                }
            }
        }

        private void RivalsRecruit()
        {
            foreach (var p in Promotions.Where(x => !x.IsPlayer))
            {
                if (p.Deals.Count >= p.ProspectCap || !_rng.Chance(0.3)) continue;
                var coverage = new HashSet<string> { p.HomeRegionId };
                while (coverage.Count < 4) coverage.Add(RandomRegion());

                Fighter? best = null;
                double bestSeen = 0;
                foreach (var camp in Camps.Where(c => coverage.Contains(c.RegionId)))
                    foreach (var kid in camp.Kids)
                    {
                        if (kid.Age < 14 || DealFor(kid.Id) != null || Offers.Any(o => o.FighterId == kid.Id && o.PromotionId == p.Id)) continue;
                        double seen = kid.Potential + _rng.Gaussian() * (1 - p.ScoutingQuality) * 14;
                        if (seen > bestSeen) { bestSeen = seen; best = kid; }
                    }
                if (best == null || bestSeen < 72) continue;

                int stipend = (int)(Math.Round(Recruiting.AskingStipend(best) * _rng.Range(1.0, 1.5) / 10) * 10);
                var promise = _rng.Chance(0.15) ? Promise.TitleShotBy25 : Promise.None;
                Offers.Add(new Offer { PromotionId = p.Id, FighterId = best.Id, WeeklyStipend = stipend, Promise = promise, MadeWeek = Week });

                bool playerChasing = Offers.Any(o => o.FighterId == best.Id && o.PromotionId == Player.Id);
                if (playerChasing || Watched(best))
                    Say($"{p.Name} has made an offer to {best.FullName}.", true);
            }
        }

        private void ResolveOffers()
        {
            foreach (var group in Offers.GroupBy(o => o.FighterId).ToList())
            {
                var kid = FighterById(group.Key);
                var camp = kid == null ? null : CampOf(kid);
                if (kid == null || camp == null || DealFor(kid.Id) != null)
                {
                    Offers.RemoveAll(o => o.FighterId == group.Key);
                    continue;
                }

                var scored = group.Select(o =>
                {
                    var target = o.MoveToCampId == null ? camp : Camps.First(c => c.Id == o.MoveToCampId);
                    return (offer: o, score: Recruiting.Score(o, kid, camp, target, PromotionById(o.PromotionId)) + _rng.Gaussian() * 4);
                }).OrderByDescending(x => x.score).ToList();

                var top = scored[0];
                bool waited = Week - group.Min(o => o.MadeWeek) >= Recruiting.DecisionWeeks;
                if (top.score < Recruiting.SignNowThreshold && !waited) continue;

                Offers.RemoveAll(o => o.FighterId == kid.Id);
                bool playerOffered = group.Any(o => o.PromotionId == Player.Id);
                if (top.score < Recruiting.SignThreshold)
                {
                    if (playerOffered) Say($"{kid.FullName} turned down your offer. Their family wants more.", true);
                    continue;
                }

                var winner = PromotionById(top.offer.PromotionId);
                Sign(kid, camp, top.offer, winner);
                if (winner.IsPlayer)
                    Say($"SIGNED: {kid.FullName} ({kid.Age}, {camp.City}) joins {winner.Name} on a development deal at ${top.offer.WeeklyStipend:N0} a week.", true);
                else if (playerOffered)
                {
                    LostProspects.Add((kid.Id, winner.Id, Week));
                    Say($"{kid.FullName} chose {winner.Name} over you. That one might come back to haunt you.", true);
                }
                else if (Watched(kid))
                    Say($"{winner.Name} signed {kid.FullName} to a development deal.", false);
            }
        }

        private void Sign(Fighter kid, Camp camp, Offer offer, Promotion p)
        {
            var target = camp;
            if (offer.MoveToCampId != null && offer.MoveToCampId != camp.Id)
            {
                target = Camps.First(c => c.Id == offer.MoveToCampId);
                camp.Kids.Remove(kid);
                target.Kids.Add(kid);
            }
            p.Deals.Add(new DevelopmentDeal
            {
                FighterId = kid.Id, PromotionId = p.Id, WeeklyStipend = offer.WeeklyStipend,
                CampId = target.Id, Promise = offer.Promise, SignedWeek = Week,
            });
        }

        private void NewYear()
        {
            Say($"Year {Year} begins. A new class of kids walks into the camps.", true);
            foreach (var camp in Camps)
            {
                var leaving = camp.Kids.Where(k => k.Age >= 19).ToList();
                foreach (var kid in leaving)
                {
                    camp.Kids.Remove(kid);
                    var deal = DealFor(kid.Id);
                    TurnPro(kid);
                    if (deal != null)
                    {
                        var p = PromotionOf(deal);
                        p.Deals.Remove(deal);
                        p.Graduates.Add(kid);
                        kid.HomegrownBy = p.Id;
                        // First rights: the development deal becomes a rookie contract.
                        SignContract(kid, p, Agents.RoundMoney(Agents.AskingShow(kid, false) * 0.8), Agents.AskingWin(kid, false), 4);
                        CarryPromise(kid, deal.Promise, p);
                        if (p.IsPlayer) Say($"{kid.FullName} has aged out of camp and signed a rookie contract with you. Time to book their debut.", true);
                    }
                }
                GymGraduates(camp, leaving);
                int intake = _rng.Range(3, 8);
                for (int i = 0; i < intake; i++) camp.Kids.Add(NewKid(camp, _rng.Range(13, 15)));
            }
            // Fresh faces on the scout market.
            if (ScoutMarket.Count < 8) ScoutMarket.Add(NewScout(RandomRegion(), _rng.Range(0.3, 0.9), RandomSpecialty()));
        }

        private void Say(string text, bool important) => News.Add(new NewsItem { Week = Week, Text = text, Important = important });

        private static string Slug(string s) =>
            new string(s.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Replace("--", "-").Trim('-');
    }
}
