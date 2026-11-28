using DefyMma.Core.Fighters;
using DefyMma.Core.Game;

namespace DefyMma.Cli
{
    /// <summary>Console commands for belts and gym sponsorships.</summary>
    public sealed partial class Play
    {
        private void BeltsCmd()
        {
            Console.WriteLine(_ui.Bold($"Title belts ({GameWorld.SanctioningBody})"));
            foreach (WeightClass wc in Enum.GetValues(typeof(WeightClass)))
            {
                bool owned = _w.OwnsBelt(_w.Player, wc);
                string champ = _w.Player.Champions.TryGetValue(wc, out var id) ? $"champion: {_w.FighterById(id)!.FullName}" : owned ? "vacant: book a title fight to crown someone" : "";
                Console.WriteLine($"  {wc,-17} {(owned ? "OWNED" : $"${GameWorld.BeltPrice(wc):N0}"),-10} {champ}");
            }
            Console.WriteLine(_ui.Dim($"  Buy one with `buybelt <class>`. It's yours forever. You have ${_w.Player.Money:N0}."));
        }

        private void BuyBeltCmd(string cls)
        {
            var wc = ParseClass(cls);
            if (wc == null) { Console.WriteLine("Usage: buybelt <weight class>"); return; }
            Console.WriteLine(_w.BuyBelt(wc.Value) ?? $"The {wc} belt is yours. Book a title fight to crown your first champion.");
        }

        private void GymsCmd(string arg)
        {
            var list = _w.Camps.Where(c => arg == "" || c.Country.Contains(arg, StringComparison.OrdinalIgnoreCase) || (arg == "mine" && _w.SponsorshipOf(c) != null))
                .OrderByDescending(c => _w.SponsorshipOf(c) != null).ThenByDescending(c => _w.Relationship(c, _w.Player)).ThenByDescending(c => c.Quality).Take(25).ToList();
            Console.WriteLine(_ui.Dim($"  {"Gym",-28} {"Where",-22} {"Coaching",-12} {"Going rate",10}  Relationship"));
            foreach (var c in list)
            {
                var s = _w.SponsorshipOf(c);
                double r = _w.Relationship(c, _w.Player);
                var rival = _w.Promotions.Where(p => !p.IsPlayer && c.Relationships.TryGetValue(p.Id, out var rr) && rr >= 25).Select(p => p.Short).ToList();
                Console.WriteLine($"  {c.Name,-28} {c.City + ", " + c.Country,-22} {c.QualityLabel,-12} ${GameWorld.SponsorRate(c),8:N0}/wk  {GameWorld.RelationshipLabel(r)} ({r:0}){(s != null ? $"  you pay ${s.Weekly:N0}/wk" : "")}{(rival.Count > 0 ? _ui.Dim($"  close to {string.Join(", ", rival)}") : "")}");
            }
            Console.WriteLine(_ui.Dim("  `sponsor <gym> <$ per week>` (0 to stop). Friendly gyms tip you off about kids; close ones steer graduates to you; family sends you pro-ready fighters."));
        }

        private void SponsorCmd(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("Usage: sponsor <gym> <$ per week>"); return; }
            var c = _w.FindCamp(string.Join(' ', args.Take(args.Length - 1)));
            if (c == null) { Console.WriteLine("No gym by that name. Try `gyms`."); return; }
            Console.WriteLine(_w.Sponsor(c, Money(args[^1])));
        }

        private void ReferralsCmd()
        {
            if (_w.Referrals.Count == 0) { Console.WriteLine("No gym has sent you anyone yet. Sponsor a gym and build the relationship."); return; }
            foreach (var x in _w.Referrals)
            {
                var f = _w.FighterById(x.FighterId)!;
                Console.WriteLine($"  {f.FullName,-26} {f.Age,3} {f.Style,-12} {f.WeightClass,-16} OVR {f.Attributes.Overall,2}  from {_w.Camps.First(c => c.Id == x.CampId).Name}, waiting {x.ExpiresWeek - _w.Week} more weeks, asks ${Agents.AskingShow(f, false):N0}");
            }
            Console.WriteLine(_ui.Dim("  They'll take about 20% less from you than they would from anyone else. Use `sign`."));
        }
    }
}
