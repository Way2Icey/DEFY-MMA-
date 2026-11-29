using System.Collections.Generic;
using System.Linq;
using DefyMma.Core.Fighters;
using DefyMma.Core.Util;

namespace DefyMma.Core.Game
{
    /// <summary>Writes the short text of a scout report from what the scout believes, never the truth.</summary>
    public static class ReportWriter
    {
        public static string Write(Fighter f, FighterIntel intel, Rng rng)
        {
            var parts = new List<string>();
            double pot = intel.Potential.Mean;

            parts.Add(pot >= 88 ? Pick(rng, "This is the one. I haven't seen a kid like this in years.", "Generational. Sign them before anyone else sees what I saw.")
                : pot >= 82 ? Pick(rng, "Special talent. Could be a champion one day.", "A real gem. Everything's there.")
                : pot >= 74 ? Pick(rng, "Legit prospect. Will make a good pro, maybe more.", "Plenty to like. Could be a contender with the right camp.")
                : pot >= 64 ? Pick(rng, "Decent tools. Could carve out a pro career.", "Solid kid. Nothing that jumps off the page yet.")
                : Pick(rng, "Hard worker, but I don't see a big ceiling.", "Probably a journeyman. Fine for building a roster."));

            var groups = new[] { AttrGroup.Striking, AttrGroup.Grappling, AttrGroup.Physical };
            var best = groups.OrderByDescending(g => intel.Group(g).Mean).First();
            var worst = groups.OrderBy(g => intel.Group(g).Mean).First();
            parts.Add(best switch
            {
                AttrGroup.Striking => Pick(rng, "Hands are sharp for their age.", "Strikes with real snap and timing."),
                AttrGroup.Grappling => Pick(rng, "A natural on the mat.", "Takes kids down at will in practice."),
                _ => Pick(rng, "Physically ahead of everyone in the room.", "Strong, fast, and doesn't get tired."),
            });
            if (worst != best && intel.Group(best).Mean - intel.Group(worst).Mean > 8)
                parts.Add(worst switch
                {
                    AttrGroup.Striking => "Stand-up needs a lot of work.",
                    AttrGroup.Grappling => "Lost on their back. Needs wrestling and jiu-jitsu.",
                    _ => "Needs to fill out physically.",
                });

            foreach (var t in intel.KnownTraits.OrderBy(t => t))
                parts.Add(TraitLine(t));

            if (intel.Confidence < 0.3)
                parts.Add("Only seen them a couple of times, so take this with a grain of salt.");
            return string.Join(" ", parts);
        }

        public static string TraitLine(Trait t) => t switch
        {
            Trait.GymRat => "Coaches say they're first in and last out.",
            Trait.PartyAnimal => "Heard they like the nightlife a bit too much.",
            Trait.FastLearner => "Picks things up after being shown once.",
            Trait.EarlyBloomer => "Grew up fast. Might not have much more to give.",
            Trait.LateBloomer => "Still growing into their body. Could take years to click.",
            Trait.IronChin => "Took a clean shot in sparring and didn't blink.",
            Trait.GlassChin => "Gets wobbled in sparring more than I'd like.",
            Trait.Clutch => "Loves the big moment.",
            Trait.FrontRunner => "Fades when things go wrong.",
            Trait.Showman => "A natural in front of a crowd.",
            Trait.Loyal => "Very tied to their coach and home gym.",
            Trait.Mercenary => "Family is already asking about money.",
            Trait.InjuryProne => "Always taped up somewhere.",
            Trait.Durable => "Never misses a session.",
            Trait.Hothead => "Short fuse. Got into it with a sparring partner while I was there.",
            Trait.Grinder => "Quiet kid. Just keeps working.",
            _ => "",
        };

        public static string TraitName(Trait t) => t switch
        {
            Trait.GymRat => "Gym rat", Trait.PartyAnimal => "Party animal", Trait.FastLearner => "Fast learner",
            Trait.EarlyBloomer => "Early bloomer", Trait.LateBloomer => "Late bloomer", Trait.IronChin => "Iron chin",
            Trait.GlassChin => "Glass chin", Trait.Clutch => "Clutch", Trait.FrontRunner => "Front runner",
            Trait.Showman => "Showman", Trait.Loyal => "Loyal", Trait.Mercenary => "Mercenary",
            Trait.InjuryProne => "Injury prone", Trait.Durable => "Durable",
            Trait.Hothead => "Hothead", Trait.Grinder => "Quiet grinder", _ => t.ToString(),
        };

        private static string Pick(Rng rng, params string[] options) => options[rng.Range(0, options.Length)];
    }
}
