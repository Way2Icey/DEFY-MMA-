using System.Collections.Generic;

namespace DefyMma.Core.Fighters
{
    /// <summary>
    /// A part of the world fighters come from: its names, cities, and the styles its gyms teach.
    /// Loaded from data/regions.json by the frontend.
    /// </summary>
    public sealed class Region
    {
        public string Id { get; set; } = "";
        public string Country { get; set; } = "";
        /// <summary>How many of the world's fighters come from here, relative to other regions.</summary>
        public double Weight { get; set; } = 1;
        public List<string> Cities { get; set; } = new List<string>();
        public Dictionary<Archetype, double> Styles { get; set; } = new Dictionary<Archetype, double>();
        public List<string> FirstNames { get; set; } = new List<string>();
        public List<string> LastNames { get; set; } = new List<string>();
    }
}
