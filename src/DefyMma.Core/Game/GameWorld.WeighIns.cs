using System;
using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fight;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Core.Game
{
    /// <summary>One fighter on the scale the day before the fight.</summary>
    public sealed class WeighIn
    {
        public string FighterId { get; set; } = "";
        /// <summary>What the scale said, in pounds.</summary>
        public double Pounds { get; set; }
        /// <summary>The most they were allowed to weigh.</summary>
        public double Limit { get; set; }
        /// <summary>"On weight", "Drained" (made it, barely, after a brutal cut) or "Missed".</summary>
        public string Status { get; set; } = "On weight";
        public bool Missed => Status == "Missed";
        public bool Drained => Status == "Drained";
        public double Over => Math.Round(Math.Max(0, Pounds - Limit), 1);
    }

    /// <summary>
    /// Weigh-ins. Every fighter steps on the scale the day before. Disciplined fighters make weight;
    /// undisciplined ones sometimes come in drained from a desperate cut, or miss and pay for it:
    /// part of their purse goes to the opponent, title fights stop being title fights, a champion who
    /// misses is stripped, and the opponent can refuse the fight.
    /// </summary>
    public sealed partial class GameWorld
    {
        /// <summary>The division limit in pounds.</summary>
        public static int WeightLimit(WeightClass wc) => wc switch
        {
            WeightClass.Flyweight => 125,
            WeightClass.Bantamweight => 135,
            WeightClass.Featherweight => 145,
            WeightClass.Lightweight => 155,
            WeightClass.Welterweight => 170,
            WeightClass.Middleweight => 185,
            WeightClass.LightHeavyweight => 205,
            _ => 265,
        };

        /// <summary>
        /// How seriously a fighter takes their weight and their camp, 0 to 100. Gym rats are strict,
        /// party animals and hotheads aren't; composure, fight IQ and experience help; an unhappy
        /// fighter lets things slide.
        /// </summary>
        public int Discipline(Fighter f)
        {
            var a = f.Attributes;
            double d = 30 + a.Composure * 0.25 + a.FightIQ * 0.15 + (int)(Hash(f.Id, "discipline", 0) % 21) - 10;
            if (f.Has(Trait.GymRat)) d += 18;
            if (f.Has(Trait.Grinder)) d += 8;
            if (f.Has(Trait.PartyAnimal)) d -= 22;
            if (f.Has(Trait.Hothead)) d -= 6;
            if (f.Age >= 30) d += 4;
            if (EmployerOf(f)?.IsPlayer == true && f.Persona.Morale < 30) d -= 8;
            return (int)Math.Round(Math.Max(5, Math.Min(98, d)));
        }

        /// <summary>Chance of missing weight outright, from discipline. Heavyweights rarely have to cut.</summary>
        public double MissChance(Fighter f)
        {
            double k = 0.13 * Math.Pow((100 - Discipline(f)) / 100.0, 2.5);
            return f.WeightClass == WeightClass.Heavyweight ? k * 0.2 : k;
        }

        /// <summary>Chance of making weight but only after a cut that leaves them drained.</summary>
        public double DrainChance(Fighter f)
        {
            double k = 0.35 * Math.Pow((100 - Discipline(f)) / 100.0, 2);
            return f.WeightClass == WeightClass.Heavyweight ? k * 0.3 : k;
        }

        /// <summary>A plain label for how a fighter handles the scale.</summary>
        public string CutLabel(Fighter f)
        {
            double m = MissChance(f) + DrainChance(f) * 0.5;
            return m < 0.025 ? "Always on weight" : m < 0.05 ? "Usually fine" : m < 0.09 ? "Risky cut" : "Unreliable";
        }

        private void WeighIns(FightNight e)
        {
            var p = PromotionById(e.PromotionId);
            var lines = new List<string>();
            bool drama = false;
            foreach (var b in e.Bouts.Where(b => !b.Cancelled).ToList())
            {
                var a = FighterById(b.AId)!; var c = FighterById(b.BId)!;
                b.WeighA = Weigh(a, b, e);
                b.WeighB = Weigh(c, b, e);
                lines.Add($"{a.LastName} {b.WeighA.Pounds:0.#} vs {c.LastName} {b.WeighB.Pounds:0.#}" +
                    (b.WeighA.Missed || b.WeighB.Missed ? $" (limit {b.WeighA.Limit:0.#})" : ""));
                foreach (var (f, w, opp) in new[] { (a, b.WeighA, c), (c, b.WeighB, a) })
                {
                    if (!w.Missed) continue;
                    drama = true;
                    f.Hype = Math.Max(0, f.Hype - 3);
                    var rng = new Rng(Hash(opp.Id, "refuse" + e.Id, e.Week));
                    double refuse = 0.06 + (opp.Has(Trait.FrontRunner) ? 0.25 : 0) + (w.Over >= 3 ? 0.2 : 0) + (IsChampion(opp) ? 0.1 : 0);
                    if (rng.Chance(refuse))
                    {
                        b.Cancelled = true;
                        b.CancelReason = $"{f.FullName} missed weight by {w.Over:0.#} lb and {opp.FullName} refused to fight";
                        lines.Add($"{f.LastName} missed by {w.Over:0.#} lb. {opp.LastName} won't take the fight. Bout off.");
                        break;
                    }
                    string extra = "";
                    if (b.TitleFight)
                    {
                        b.TitleFight = false;
                        b.AdvertisedTitle = true;
                        var champs = PromotionById(e.PromotionId).Champions;
                        if (champs.TryGetValue(b.WeightClass, out var cid) && cid == f.Id)
                        {
                            champs.Remove(b.WeightClass);
                            extra = $" {f.LastName} is stripped of the {b.WeightClass} title, and the fight goes on as a non-title bout.";
                        }
                        else extra = " The title is no longer on the line.";
                    }
                    lines.Add($"{f.LastName} missed by {w.Over:0.#} lb and gives up 20% of the purse to {opp.LastName}.{extra}");
                    if (p.IsPlayer) Say($"MISSED WEIGHT: {f.FullName} came in at {w.Pounds:0.#} lb for a {w.Limit:0.#} lb fight on {e.Name}. 20% of their purse goes to {opp.LastName}.{extra}", true);
                }
                if (!b.Cancelled)
                    foreach (var (f, w) in new[] { (a, b.WeighA), (c, b.WeighB) })
                        if (w.Drained) lines.Add($"{f.LastName} made it on the last try and looked drained.");
            }
            if (p.IsPlayer || drama)
                AddPress(new PressItem
                {
                    Kind = PressKind.WeighIn, Mine = p.IsPlayer, Headline = $"{e.Name} weigh-ins{(drama ? ": weight drama" : "")}",
                    Body = lines, FighterIds = e.Bouts.SelectMany(x => new[] { x.AId, x.BId }).Distinct().Take(6).ToList(),
                });
            if (p.IsPlayer && !drama) Say($"WEIGH-INS: everyone on {e.Name} made weight.", false);
        }

        private WeighIn Weigh(Fighter f, Bout b, FightNight e)
        {
            var rng = new Rng(Hash(f.Id, "weigh" + e.Id, e.Week));
            double limit = WeightLimit(b.WeightClass) + (b.TitleFight || b.WeightClass == WeightClass.Heavyweight ? 0 : 1);
            double miss = MissChance(f), drain = DrainChance(f), roll = rng.NextDouble();
            var w = new WeighIn { FighterId = f.Id, Limit = limit };
            if (roll < miss)
            {
                w.Status = "Missed";
                w.Pounds = Math.Round((limit + 0.5 + rng.NextDouble() * (1 + (100 - Discipline(f)) / 25.0)) * 2) / 2;
            }
            else if (roll < miss + drain)
            {
                w.Status = "Drained";
                w.Pounds = limit;
            }
            else
            {
                double under = b.WeightClass == WeightClass.Heavyweight ? rng.Range(0, 30) : rng.Range(0, 1.5);
                w.Pounds = Math.Round((limit - under) * 2) / 2;
            }
            return w;
        }

        /// <summary>How the scale shows up in the fight.</summary>
        private void WeightCutMind(Fighter f, Bout b, FightMind m)
        {
            var w = b.AId == f.Id ? b.WeighA : b.BId == f.Id ? b.WeighB : null;
            if (w == null) return;
            if (w.Missed) { m.Cardio -= 8; m.Heart -= 2; m.Notes.Add($"{f.LastName} missed weight by {w.Over:0.#} lb and looked sluggish"); }
            else if (w.Drained) { m.Cardio -= 4; m.Composure -= 1; m.Notes.Add($"{f.LastName} was drained from a hard weight cut"); }
        }
    }
}
