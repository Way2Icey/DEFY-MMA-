using System;

namespace DefyMma.Core.Util
{
    /// <summary>
    /// Small deterministic random generator (xoshiro128**). We use our own instead of
    /// System.Random so a seed gives the exact same fight on every platform and engine.
    /// </summary>
    public sealed class Rng
    {
        private uint _s0, _s1, _s2, _s3;

        public Rng(ulong seed)
        {
            // Expand the seed with splitmix64 so nearby seeds give unrelated streams.
            ulong x = seed;
            ulong a = SplitMix(ref x), b = SplitMix(ref x);
            _s0 = (uint)a; _s1 = (uint)(a >> 32); _s2 = (uint)b; _s3 = (uint)(b >> 32);
            if ((_s0 | _s1 | _s2 | _s3) == 0) _s0 = 1;
        }

        private static ulong SplitMix(ref ulong x)
        {
            ulong z = x += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        private static uint Rotl(uint v, int k) => (v << k) | (v >> (32 - k));

        public uint NextUInt()
        {
            uint result = Rotl(_s1 * 5, 7) * 9;
            uint t = _s1 << 9;
            _s2 ^= _s0; _s3 ^= _s1; _s1 ^= _s2; _s0 ^= _s3;
            _s2 ^= t;
            _s3 = Rotl(_s3, 11);
            return result;
        }

        /// <summary>Uniform double in [0, 1).</summary>
        public double NextDouble() => (NextUInt() >> 8) * (1.0 / (1u << 24));

        /// <summary>Uniform int in [min, maxExclusive).</summary>
        public int Range(int min, int maxExclusive)
        {
            if (maxExclusive <= min) return min;
            return min + (int)(NextDouble() * (maxExclusive - min));
        }

        public double Range(double min, double max) => min + NextDouble() * (max - min);

        public bool Chance(double p) => NextDouble() < p;

        /// <summary>Roughly normal value (mean 0, sd 1) from the sum of uniforms.</summary>
        public double Gaussian()
        {
            double sum = 0;
            for (int i = 0; i < 6; i++) sum += NextDouble();
            return (sum - 3.0) * Math.Sqrt(2.0);
        }

        public T Pick<T>(T[] items) => items[Range(0, items.Length)];

        /// <summary>Picks an index with probability proportional to its weight.</summary>
        public int Weighted(double[] weights)
        {
            double total = 0;
            foreach (var w in weights) total += Math.Max(0, w);
            if (total <= 0) return 0;
            double roll = NextDouble() * total;
            for (int i = 0; i < weights.Length; i++)
            {
                roll -= Math.Max(0, weights[i]);
                if (roll < 0) return i;
            }
            return weights.Length - 1;
        }
    }
}
