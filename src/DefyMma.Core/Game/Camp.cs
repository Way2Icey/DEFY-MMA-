using System.Collections.Generic;
using DefyMma.Core.Fighters;

namespace DefyMma.Core.Game
{
    /// <summary>
    /// A youth training camp. Kids aged 13 to 18 train here, fight amateur bouts, and wait to be
    /// discovered. Better camps grow kids faster; some camps simply attract more talent.
    /// </summary>
    public sealed class Camp
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string RegionId { get; set; } = "";
        public string City { get; set; } = "";
        public string Country { get; set; } = "";
        /// <summary>The style the head coach teaches. Most kids here train it.</summary>
        public Archetype Style { get; set; }
        /// <summary>Coaching and facilities, 0.2 (garage) to 0.95 (world class).</summary>
        public double Quality { get; set; } = 0.5;
        /// <summary>Hidden. How often the camp turns up real talent, 0 to 0.5.</summary>
        public double TalentDensity { get; set; }
        public List<Fighter> Kids { get; set; } = new List<Fighter>();
        /// <summary>How each promotion stands with this gym, 0 to 100, by promotion id.</summary>
        public Dictionary<string, double> Relationships { get; set; } = new Dictionary<string, double>();
        /// <summary>The fame of the best-known coach here, 0 to 100. Famous coaches draw kids' families.</summary>
        public int CoachFame { get; set; }

        public string QualityLabel =>
            Quality >= 0.85 ? "World class" : Quality >= 0.7 ? "Strong" : Quality >= 0.5 ? "Decent" : Quality >= 0.35 ? "Basic" : "Garage gym";
    }
}
