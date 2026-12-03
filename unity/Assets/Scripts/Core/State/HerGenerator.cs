using System.Collections.Generic;

namespace LoveSurvival.Core
{
    /// <summary>Builds a random girlfriend from her_gen.json. Deterministic for a given RNG state.</summary>
    public static class HerGenerator
    {
        public static HerProfile Generate(GameData data, IRandom rng)
        {
            var g = data.HerGen;
            var her = new HerProfile();
            her.Name = g.Names.Count > 0 ? rng.Pick(g.Names) : "그녀";

            // Iterate categories in a fixed order so the same seed gives the same girl on every platform.
            var cats = new List<string>(g.Elements.Keys);
            cats.Sort(System.StringComparer.Ordinal);
            foreach (var cat in cats)
            {
                var pool = g.Elements[cat];
                int n;
                if (!g.Pick.TryGetValue(cat, out n)) n = 1;
                her.Elements[cat] = PickWeighted(pool, n, rng);
            }

            var places = g.Taste.Places;
            if (places.Pool.Count > 0)
            {
                var shuffled = rng.PickDistinct(places.Pool, places.Pool.Count);
                int like = System.Math.Min(places.Like, shuffled.Count);
                her.LikedPlaces.AddRange(shuffled.GetRange(0, like));
                int dislike = System.Math.Min(places.Dislike, shuffled.Count - like);
                her.DislikedPlaces.AddRange(shuffled.GetRange(like, dislike));
            }

            var food = g.Taste.Food;
            if (food.Pool.Count > 0)
            {
                var shuffled = rng.PickDistinct(food.Pool, food.Pool.Count);
                int like = System.Math.Min(food.Like, shuffled.Count);
                her.LikedFoods.AddRange(shuffled.GetRange(0, like));
                int dislike = System.Math.Min(food.Dislike, shuffled.Count - like);
                her.DislikedFoods.AddRange(shuffled.GetRange(like, dislike));
            }

            var parts = new List<string>(g.Looks.Keys);
            parts.Sort(System.StringComparer.Ordinal);
            foreach (var part in parts)
            {
                var variants = g.Looks[part];
                if (variants.Count > 0) her.Look[part] = rng.Pick(variants);
            }
            return her;
        }

        static List<string> PickWeighted(List<HerElementDef> pool, int n, IRandom rng)
        {
            var result = new List<string>();
            var remaining = new List<HerElementDef>(pool);
            while (result.Count < n && remaining.Count > 0)
            {
                var weights = new List<double>(remaining.Count);
                foreach (var e in remaining) weights.Add(e.Weight);
                int i = rng.WeightedIndex(weights);
                if (i < 0) break;
                result.Add(remaining[i].Id);
                remaining.RemoveAt(i);
            }
            return result;
        }
    }
}
