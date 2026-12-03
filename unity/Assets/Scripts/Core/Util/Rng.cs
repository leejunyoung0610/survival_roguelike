using System;
using System.Collections.Generic;

namespace LoveSurvival.Core
{
    /// <summary>Random source used by every rule. Never use System.Random/UnityEngine.Random in Core.</summary>
    public interface IRandom
    {
        /// <summary>[min, max) — returns min when max &lt;= min.</summary>
        int Range(int minInclusive, int maxExclusive);
        /// <summary>[0, 1)</summary>
        double NextDouble();
        /// <summary>Full internal state, persisted in saves so a loaded game continues identically.</summary>
        ulong State { get; set; }
    }

    /// <summary>
    /// SplitMix64. Same sequence on .NET, Mono and IL2CPP (System.Random is not guaranteed to be).
    /// </summary>
    public sealed class SeededRandom : IRandom
    {
        ulong _s;

        public SeededRandom(ulong seed) { _s = seed; }

        public ulong State { get { return _s; } set { _s = value; } }

        ulong Next()
        {
            ulong z = (_s += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public double NextDouble()
        {
            return (Next() >> 11) * (1.0 / 9007199254740992.0);
        }

        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            ulong span = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)(Next() % span));
        }

        public static ulong SeedFrom(int seed)
        {
            // Spread small seeds so seed 1 and seed 2 do not start in similar states.
            ulong x = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL;
            return x == 0 ? 1UL : x;
        }
    }

    public static class RandomExt
    {
        public static bool Chance(this IRandom r, double p)
        {
            if (p >= 1.0) return true;
            if (p <= 0.0) return false;
            return r.NextDouble() < p;
        }

        public static T Pick<T>(this IRandom r, IList<T> list)
        {
            if (list == null || list.Count == 0) throw new ArgumentException("empty list");
            return list[r.Range(0, list.Count)];
        }

        /// <summary>1..sides</summary>
        public static int Die(this IRandom r, int sides)
        {
            return r.Range(1, sides + 1);
        }

        public static List<T> PickDistinct<T>(this IRandom r, IList<T> list, int n)
        {
            var copy = new List<T>(list);
            for (int i = copy.Count - 1; i > 0; i--)
            {
                int j = r.Range(0, i + 1);
                T t = copy[i]; copy[i] = copy[j]; copy[j] = t;
            }
            if (n < copy.Count) copy.RemoveRange(n, copy.Count - n);
            return copy;
        }

        /// <summary>Weighted pick. Returns -1 when all weights are &lt;= 0.</summary>
        public static int WeightedIndex(this IRandom r, IList<double> weights)
        {
            double total = 0;
            for (int i = 0; i < weights.Count; i++) if (weights[i] > 0) total += weights[i];
            if (total <= 0) return -1;
            double x = r.NextDouble() * total;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] <= 0) continue;
                x -= weights[i];
                if (x < 0) return i;
            }
            for (int i = weights.Count - 1; i >= 0; i--) if (weights[i] > 0) return i;
            return -1;
        }
    }
}
