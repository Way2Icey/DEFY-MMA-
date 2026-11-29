using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>A sponsorship deal with a gym: weekly money for a relationship.</summary>
    public sealed class Sponsorship
    {
        public string CampId { get; set; } = "";
        public int Weekly { get; set; }
        public int SinceWeek { get; set; }
    }

    /// <summary>A fighter a gym sent your way. They'll sign with you at a discount until the offer runs out.</summary>
    public sealed class Referral
    {
        public string FighterId { get; set; } = "";
        public string CampId { get; set; } = "";
        public int ExpiresWeek { get; set; }
    }

    /// <summary>
    /// Belts and gyms. Title belts are bought once per division from the sanctioning body and are
    /// yours forever. Gyms warm up to promotions that sponsor them: their coaches point out the kids
    /// worth watching, steer graduates your way, and send over fighters who are ready to turn pro.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const string SanctioningBody = "World Combat Sanctioning Council";
        public const string SanctioningShort = "WCSC";
        public const string InvestorName = "Rubio";
        public const int StartingInvestment = 350_000;

        public List<Sponsorship> Sponsorships { get; } = new List<Sponsorship>();
        public List<Referral> Referrals { get; } = new List<Referral>();

        // ------------------------------------------------------------------ belts

        /// <summary>What the sanctioning body charges for a division's title. Heavier, busier divisions cost more.</summary>
        public static int BeltPrice(WeightClass wc)
        {
            switch (wc)
            {
                case WeightClass.Heavyweight: return 90_000;
                case WeightClass.Lightweight: return 80_000;
                case WeightClass.Welterweight: return 75_000;
                case WeightClass.Middleweight: return 70_000;
                case WeightClass.LightHeavyweight: return 65_000;
                case WeightClass.Featherweight: return 60_000;
                case WeightClass.Bantamweight: return 50_000;
                default: return 40_000;
            }
        }

        public bool OwnsBelt(Promotion p, WeightClass wc) => p.Belts.Contains(wc);

        public string? BuyBelt(WeightClass wc)
        {
            if (Player.Belts.Contains(wc)) return $"You already own the {wc} belt.";
            int price = BeltPrice(wc);
            if (Player.Money < price) return $"The {SanctioningShort} wants ${price:N0} for the {wc} title. You have ${Player.Money:N0}.";
            Player.Money -= price;
            Player.Belts.Add(wc);
            Say($"BELT: you buy the {wc} title from the {SanctioningBody} for ${price:N0}. It's yours for good. Now crown someone.", true);
            return null;
        }

        // ------------------------------------------------------------------ gym relationships

        /// <summary>The going weekly rate to sponsor a gym. Better gyms cost more.</summary>
        public static int SponsorRate(Camp c) => Agents.RoundMoney(250 + c.Quality * 1_500);

        public double Relationship(Camp c, Promotion p) => c.Relationships.TryGetValue(p.Id, out var r) ? r : 0;

        public static string RelationshipLabel(double r) =>
            r >= 75 ? "Family" : r >= 50 ? "Close" : r >= 25 ? "Friendly" : r >= 8 ? "Getting to know you" : "Strangers";

        public Sponsorship? SponsorshipOf(Camp c) => Sponsorships.FirstOrDefault(s => s.CampId == c.Id);

        /// <summary>Starts, changes or (with 0) ends a weekly sponsorship.</summary>
        public string Sponsor(Camp c, int weekly)
        {
            var s = SponsorshipOf(c);
            if (weekly <= 0)
            {
                if (s == null) return $"You don't sponsor {c.Name}.";
                Sponsorships.Remove(s);
                return $"You've stopped sponsoring {c.Name}. They'll remember the help, for a while.";
            }
            if (weekly < SponsorRate(c) / 4) return $"{c.Name} won't put your name on the wall for ${weekly:N0} a week. The going rate is about ${SponsorRate(c):N0}.";
            if (s == null) Sponsorships.Add(new Sponsorship { CampId = c.Id, Weekly = weekly, SinceWeek = Week });
            else s.Weekly = weekly;
            return $"{c.Name} now carries your name: ${weekly:N0} a week (the going rate is ${SponsorRate(c):N0}).";
        }

        public int SponsorshipCosts => Sponsorships.Sum(s => s.Weekly);

        /// <summary>Gives the rivals a few gyms they already have history with.</summary>
        private void SeedRivalGyms()
        {
            foreach (var p in Promotions.Where(p => !p.IsPlayer))
                foreach (var c in Camps.OrderByDescending(c => (c.RegionId == p.HomeRegionId ? 1 : 0) + c.Quality * 0.5 + _rng.NextDouble() * 0.4).Take(p.Spend >= 1.2 ? 5 : 3))
                    c.Relationships[p.Id] = _rng.Range(25.0, 65.0);
        }

        /// <summary>Weekly: relationships grow with sponsorship money and fade without it; coaches send tips and fighters.</summary>
        private void GymWeek()
        {
            if (Week % 4 == 0) AiCoaching();
            foreach (var c in Camps)
            {
                c.CoachFame = GymFame(c);
                var s = SponsorshipOf(c);
                double r = Relationship(c, Player);
                if (s != null)
                {
                    // Paying the going rate settles around 60; paying double gets you toward family.
                    double target = Math.Min(100, 60.0 * s.Weekly / SponsorRate(c));
                    r += (target - r) * 0.06;
                }
                else r *= 0.985;
                if (r > 0.5 || c.Relationships.ContainsKey(Player.Id)) c.Relationships[Player.Id] = r;
                foreach (var p in Promotions.Where(p => !p.IsPlayer).Where(p => c.Relationships.ContainsKey(p.Id)))
                    c.Relationships[p.Id] = Math.Max(10, c.Relationships[p.Id] * 0.999);

                if (r >= 20 && (Week + c.Id.Length) % 6 == 0) CoachTip(c, r);
                if (r >= 75 && (Week + c.Id.Length) % 13 == 0) SendRecruit(c);
            }
            foreach (var x in Referrals.Where(x => Week >= x.ExpiresWeek).ToList())
            {
                Referrals.Remove(x);
                var f = FighterById(x.FighterId);
                if (f != null && ContractOf(f.Id) == null) Say($"{f.FullName}, the fighter {CampById(x.CampId).Name} sent you, has stopped waiting and is talking to other promotions.", true);
            }
        }

        private Camp CampById(string id) => Camps.First(c => c.Id == id);

        /// <summary>The head coach points out the kid they rate highest, and you get a free look at them.</summary>
        private readonly HashSet<string> _tipped = new HashSet<string>();

        private void CoachTip(Camp c, double relationship)
        {
            var kid = c.Kids.Where(k => DealFor(k.Id) == null)
                .OrderByDescending(k => k.Potential + _rng.Gaussian() * (1 - c.Quality) * 12).FirstOrDefault();
            if (kid == null) return;
            // A coach doesn't tip you about the same kid twice: a repeat is a quiet extra look instead.
            bool repeat = !_tipped.Add(kid.Id);
            var coach = new Scout { Id = "coach-" + c.Id, Name = $"the {c.Name} head coach", HomeRegionId = c.RegionId, Skill = Math.Min(0.85, 0.35 + c.Quality * 0.5) };
            var intel = IntelFor(kid.Id);
            Scouting.Observe(coach, kid, intel, c.RegionId, Week, false, _rng);
            intel.Starred = true;
            if (repeat) return;
            Say($"GYM TIP: the head coach at {c.Name} says keep an eye on {kid.FullName} ({kid.Age}). You've added them to your watch list.", true);
        }

        /// <summary>A gym that considers you family sends a fighter who's ready for the pros.</summary>
        private void SendRecruit(Camp c)
        {
            if (Referrals.Count(x => x.CampId == c.Id) > 0) return;
            var f = _gen.Generate(_rng.Range(20, 24), c.RegionId, c.Style, Math.Min(0.5, c.TalentDensity + c.Quality * 0.2));
            f.HomegrownBy = Player.Id;
            Pros.Add(f);
            Touch();
            TurnPro(f);
            Referrals.Add(new Referral { FighterId = f.Id, CampId = c.Id, ExpiresWeek = Week + 6 });
            Say($"RECRUIT: {c.Name} is sending you {f.FullName} ({f.Age}, {f.Style}, {f.WeightClass}, {f.Record} amateur-to-pro). They'll sign with you at a discount for the next 6 weeks. Their agent asks ${AskFor(f, PreferredLength(f)):N0} to show.", true);
        }

        /// <summary>How much a gym referral knocks off what the fighter wants from you.</summary>
        private double ReferralDiscount(Fighter f) => Referrals.Any(x => x.FighterId == f.Id) ? 0.2 : 0;

        /// <summary>
        /// At graduation, gyms that are close to you steer their best unsigned graduate your way:
        /// a rookie contract with you instead of open free agency.
        /// </summary>
        private void GymGraduates(Camp c, List<Fighter> leaving)
        {
            if (Relationship(c, Player) < 50) return;
            var best = leaving.Where(k => ContractOf(k.Id) == null).OrderByDescending(k => k.Potential).FirstOrDefault();
            if (best == null) return;
            SignContract(best, Player, Agents.RoundMoney(Agents.AskingShow(best, false) * 0.8), Agents.AskingWin(best, false), 4);
            best.HomegrownBy = Player.Id;
            Say($"GYM GRADUATE: {c.Name} steers {best.FullName} to you. They sign a rookie contract.", true);
        }
    }
}
