using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Stage
{
    /// <summary>
    /// Sprite manifests: Resources/Art/sprites.json (placeholder art made by tools/art/build_art.py, public repo) and,
    /// when present, Resources/ArtPrivate/sprites.json (real art from the private art repo, imported by
    /// tools/art/import_private.py). Private sprites extend or replace placeholder ones with the same id, so the game
    /// runs either way and swapping art never touches code.
    /// </summary>
    public sealed class ArtAtlas
    {
        readonly Dictionary<string, SpriteInfo> _sprites = new Dictionary<string, SpriteInfo>();
        readonly Dictionary<string, Rgba> _hairColors = new Dictionary<string, Rgba>();
        readonly Dictionary<string, Rgba> _sleeves = new Dictionary<string, Rgba>();
        readonly HashSet<string> _missing = new HashSet<string>();

        /// <summary>Art pixels per rig unit (placeholder art).</summary>
        public float Ppu { get; private set; } = 300f;
        public Rgba Line { get; private set; } = Rgba.Hex("#2A2321");
        public int Count { get { return _sprites.Count; } }
        public IEnumerable<string> Ids { get { return _sprites.Keys; } }
        /// <summary>Ids the stage asked for that no manifest has (checked by the simulator self-test).</summary>
        public IEnumerable<string> Missing { get { return _missing; } }

        public static ArtAtlas FromJson(string json, string privateJson = null)
        {
            var a = new ArtAtlas();
            a.Merge(json, "Art");
            if (!string.IsNullOrEmpty(privateJson)) a.Merge(privateJson, "ArtPrivate");
            return a;
        }

        public void Merge(string json, string folder)
        {
            var root = JObject.Parse(string.IsNullOrEmpty(json) ? "{}" : json);
            if (root["ppu"] != null && folder == "Art") Ppu = (float)root["ppu"];
            var pal = root["palette"] as JObject;
            if (pal != null && pal["line"] != null) Line = Rgba.Hex((string)pal["line"]);
            var sprites = root["sprites"] as JObject;
            if (sprites != null)
            {
                foreach (var kv in sprites)
                {
                    var o = (JObject)kv.Value;
                    _sprites[kv.Key] = new SpriteInfo
                    {
                        Id = kv.Key, Folder = folder,
                        W = (float)o["w"], H = (float)o["h"], Px = (float)o["px"], Py = (float)o["py"],
                        Tint = (bool?)o["tint"] ?? false,
                        Ground = (float?)o["ground"] ?? 0.86f,
                    };
                }
            }
            var hair = root["hairColors"] as JObject;
            if (hair != null) foreach (var kv in hair) _hairColors[kv.Key] = Rgba.Hex((string)kv.Value);
            var sleeves = root["sleeves"] as JObject;
            // "style": null means bare arms (no sleeve tint); the key is still listed so coverage checks see it.
            if (sleeves != null) foreach (var kv in sleeves) if (kv.Value.Type == JTokenType.String) _sleeves[kv.Key] = Rgba.Hex((string)kv.Value);
        }

        public SpriteInfo Get(string id)
        {
            SpriteInfo s;
            if (id != null && _sprites.TryGetValue(id, out s)) return s;
            if (id != null) _missing.Add(id);
            return null;
        }

        /// <summary>Like Get, but a miss is expected (optional art such as preset images) and is not recorded.</summary>
        public SpriteInfo Find(string id)
        {
            SpriteInfo s;
            return id != null && _sprites.TryGetValue(id, out s) ? s : null;
        }

        public bool Has(string id) { return id != null && _sprites.ContainsKey(id); }

        public Rgba HairColor(string id)
        {
            Rgba c;
            if (id != null && _hairColors.TryGetValue(id, out c)) return c;
            return Palette.HairColor(id);
        }

        /// <summary>Sleeve color of an outfit (tints the crossed-arms layer); null = bare arms.</summary>
        public Rgba? Sleeve(string style)
        {
            Rgba c;
            return style != null && _sleeves.TryGetValue(style, out c) ? c : (Rgba?)null;
        }
    }
}
