using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Stage
{
    /// <summary>
    /// The sprite manifest (Resources/Art/sprites.json, written by tools/art/build_art.py): sprite canvases and pivots,
    /// per-outfit limb colors, and the art scale. Swapping a PNG for commissioned art keeps the same id and pivot,
    /// so nothing here or in the stage code changes.
    /// </summary>
    public sealed class ArtAtlas
    {
        public sealed class OutfitColors
        {
            public Rgba Sleeve, Cuff, Legs, Shoe, Sole;
            public Rgba? Sock;
            /// <summary>Sleeve coverage along the arm: 0..1 = part of the upper arm, 1..2 = elbow to wrist.</summary>
            public float SleeveTo = 1.85f;
        }

        readonly Dictionary<string, SpriteInfo> _sprites = new Dictionary<string, SpriteInfo>();
        readonly Dictionary<string, OutfitColors> _outfits = new Dictionary<string, OutfitColors>();
        readonly Dictionary<string, Rgba> _hairColors = new Dictionary<string, Rgba>();

        /// <summary>Art pixels per rig unit.</summary>
        public float Ppu { get; private set; } = 300f;
        public Rgba Line { get; private set; } = Rgba.Hex("#4A3230");
        public Rgba Skin { get; private set; } = Rgba.Hex("#FFE9DD");
        /// <summary>Outline width in art pixels (code-drawn limbs match the sprites).</summary>
        public float LineWidth { get; private set; } = 6f;
        public int Count { get { return _sprites.Count; } }

        public static ArtAtlas FromJson(string json)
        {
            var a = new ArtAtlas();
            var root = JObject.Parse(json);
            a.Ppu = (float?)root["ppu"] ?? 300f;
            var pal = root["palette"] as JObject;
            if (pal != null)
            {
                if (pal["line"] != null) a.Line = Rgba.Hex((string)pal["line"]);
                if (pal["skin"] != null) a.Skin = Rgba.Hex((string)pal["skin"]);
                if (pal["lineWidth"] != null) a.LineWidth = (float)pal["lineWidth"];
            }
            var sprites = root["sprites"] as JObject;
            if (sprites != null)
            {
                foreach (var kv in sprites)
                {
                    var o = (JObject)kv.Value;
                    a._sprites[kv.Key] = new SpriteInfo
                    {
                        Id = kv.Key,
                        W = (float)o["w"], H = (float)o["h"], Px = (float)o["px"], Py = (float)o["py"],
                        Tint = (bool?)o["tint"] ?? false,
                        Ground = (float?)o["ground"] ?? 0.86f,
                    };
                }
            }
            var hair = root["hairColors"] as JObject;
            if (hair != null)
                foreach (var kv in hair) a._hairColors[kv.Key] = Rgba.Hex((string)kv.Value);
            var outfits = root["outfits"] as JObject;
            if (outfits != null)
            {
                foreach (var kv in outfits)
                {
                    var o = (JObject)kv.Value;
                    a._outfits[kv.Key] = new OutfitColors
                    {
                        Sleeve = Rgba.Hex((string)o["sleeve"]), Cuff = Rgba.Hex((string)o["cuff"]),
                        Legs = Rgba.Hex((string)o["legs"]), Shoe = Rgba.Hex((string)o["shoe"]), Sole = Rgba.Hex((string)o["sole"]),
                        Sock = o["sock"] != null ? Rgba.Hex((string)o["sock"]) : (Rgba?)null,
                        SleeveTo = (float?)o["sleeveTo"] ?? 1.85f,
                    };
                }
            }
            return a;
        }

        public SpriteInfo Get(string id)
        {
            SpriteInfo s;
            if (id != null && _sprites.TryGetValue(id, out s)) return s;
            if (id != null) _missing.Add(id);
            return null;
        }

        readonly HashSet<string> _missing = new HashSet<string>();
        /// <summary>Ids the stage asked for that the manifest lacks (art gaps; checked by the simulator self-test).</summary>
        public IEnumerable<string> Missing { get { return _missing; } }

        public bool Has(string id) { return id != null && _sprites.ContainsKey(id); }

        public OutfitColors Outfit(string id)
        {
            OutfitColors o;
            if (id != null && _outfits.TryGetValue(id, out o)) return o;
            return _outfits.TryGetValue("casual", out o) ? o : new OutfitColors
            {
                Sleeve = Rgba.Hex("#C8B8F2"), Cuff = Rgba.Hex("#A996DE"), Legs = Rgba.Hex("#8DB0D6"),
                Shoe = Rgba.White, Sole = Rgba.Hex("#D6D2CC"),
            };
        }

        public IEnumerable<string> Ids { get { return _sprites.Keys; } }

        /// <summary>Hair color for a her_gen hairColor id (art data, so new colors need no code).</summary>
        public Rgba HairColor(string id)
        {
            Rgba c;
            if (id != null && _hairColors.TryGetValue(id, out c)) return c;
            return Palette.HairColor(id);
        }
    }
}
