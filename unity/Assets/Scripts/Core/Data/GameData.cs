using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Core
{
    /// <summary>Supplies raw JSON text by path relative to the data root (e.g. "cards/slice.json").</summary>
    public interface IDataSource
    {
        /// <summary>Returns null when the file does not exist.</summary>
        string Read(string relativePath);
    }

    /// <summary>In-memory source: Unity prefetches StreamingAssets into this (Android cannot read them synchronously).</summary>
    public sealed class DictionarySource : IDataSource
    {
        readonly Dictionary<string, string> _files;
        public DictionarySource(Dictionary<string, string> files) { _files = files; }
        public string Read(string relativePath)
        {
            string s;
            return _files.TryGetValue(relativePath, out s) ? s : null;
        }
    }

    /// <summary>File-system source (simulator, tests, editor tools).</summary>
    public sealed class FolderSource : IDataSource
    {
        readonly string _root;
        public FolderSource(string root) { _root = root; }
        public string Read(string relativePath)
        {
            string p = System.IO.Path.Combine(_root, relativePath);
            return System.IO.File.Exists(p) ? System.IO.File.ReadAllText(p) : null;
        }
    }

    public sealed class GameDataException : Exception
    {
        public GameDataException(string msg) : base(msg) { }
    }

    /// <summary>All static game data. Immutable after Load.</summary>
    public sealed class GameData
    {
        public const int SupportedSchema = 1;

        public ManifestDef Manifest;
        public ConfigDef Config;
        public HerGenDef HerGen;
        public List<ActionDef> ActionList = new List<ActionDef>();
        public Dictionary<string, ActionDef> Actions = new Dictionary<string, ActionDef>();
        public List<RoutineDef> RoutineList = new List<RoutineDef>();
        public Dictionary<string, RoutineDef> Routines = new Dictionary<string, RoutineDef>();
        public List<PlaceDef> PlaceList = new List<PlaceDef>();
        public Dictionary<string, PlaceDef> Places = new Dictionary<string, PlaceDef>();
        public TasteBonusDef TasteBonus = new TasteBonusDef();
        public List<ItemDef> ItemList = new List<ItemDef>();
        public Dictionary<string, ItemDef> Items = new Dictionary<string, ItemDef>();
        public List<EndingDef> Endings = new List<EndingDef>();
        public Dictionary<string, EndingDef> EndingMap = new Dictionary<string, EndingDef>();
        public List<BeatDef> Beats = new List<BeatDef>();
        public List<CardDef> Cards = new List<CardDef>();
        public Dictionary<string, CardDef> CardMap = new Dictionary<string, CardDef>();
        public HapticsDef Haptics = new HapticsDef();
        public List<ScenarioDef> Scenarios = new List<ScenarioDef>();
        public Dictionary<string, ScenarioDef> ScenarioMap = new Dictionary<string, ScenarioDef>();
        public Strings Strings = new Strings();
        public string Language;
        public readonly List<string> Warnings = new List<string>();

        static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Ignore,
            NullValueHandling = NullValueHandling.Ignore,
        });

        public bool IsStat(string key)
        {
            return Config.StartStats.ContainsKey(key);
        }

        public static GameData Load(IDataSource src, string lang = "ko")
        {
            var d = new GameData { Language = lang };
            string manifestText = src.Read("manifest.json");
            d.Manifest = manifestText != null ? Parse<ManifestDef>(manifestText, "manifest.json") : new ManifestDef();

            d.Config = Parse<ConfigDef>(Require(src, d.Manifest.Config), d.Manifest.Config);
            CheckSchema(d.Config.Schema, d.Manifest.Config);
            d.HerGen = Parse<HerGenDef>(Require(src, d.Manifest.HerGen), d.Manifest.HerGen);

            d.ActionList = ParseList<ActionDef>(Require(src, d.Manifest.Actions), "actions", d.Manifest.Actions);
            d.RoutineList = ParseList<RoutineDef>(Require(src, d.Manifest.Routines), "routines", d.Manifest.Routines);

            var placesRoot = ParseRoot(Require(src, d.Manifest.Places), d.Manifest.Places);
            d.PlaceList = ToList<PlaceDef>(placesRoot, "places");
            if (placesRoot["tasteBonus"] != null) d.TasteBonus = placesRoot["tasteBonus"].ToObject<TasteBonusDef>(Serializer);

            d.ItemList = ParseList<ItemDef>(Require(src, d.Manifest.Items), "items", d.Manifest.Items);
            d.Endings = ParseList<EndingDef>(Require(src, d.Manifest.Endings), "endings", d.Manifest.Endings);
            d.Beats = ParseList<BeatDef>(Require(src, d.Manifest.Beats), "beats", d.Manifest.Beats);

            if (!string.IsNullOrEmpty(d.Manifest.Haptics))
            {
                string h = src.Read(d.Manifest.Haptics);
                if (h != null) d.Haptics = Parse<HapticsDef>(h, d.Manifest.Haptics);
            }

            if (!string.IsNullOrEmpty(d.Manifest.Scenarios))
            {
                string sc = src.Read(d.Manifest.Scenarios);
                if (sc != null) d.Scenarios = ParseList<ScenarioDef>(sc, "scenarios", d.Manifest.Scenarios);
            }

            foreach (var path in d.Manifest.Cards)
            {
                var root = ParseRoot(Require(src, path), path);
                CheckSchema(root.Value<int?>("schema") ?? 0, path);
                string pack = root.Value<string>("pack") ?? path;
                foreach (var c in ToList<CardDef>(root, "cards"))
                {
                    c.Pack = pack;
                    d.Cards.Add(c);
                }
            }

            List<string> stringFiles;
            if (d.Manifest.Strings != null && d.Manifest.Strings.TryGetValue(lang, out stringFiles))
            {
                foreach (var path in stringFiles)
                {
                    var dict = JsonConvert.DeserializeObject<Dictionary<string, string>>(Require(src, path));
                    d.Strings.Merge(dict);
                }
            }
            else
            {
                d.Warnings.Add("no strings for language '" + lang + "'");
            }

            d.Index();
            return d;
        }

        void Index()
        {
            foreach (var a in ActionList) AddUnique(Actions, a.Id, a, "action");
            foreach (var r in RoutineList) AddUnique(Routines, r.Id, r, "routine");
            foreach (var p in PlaceList) AddUnique(Places, p.Id, p, "place");
            foreach (var i in ItemList) AddUnique(Items, i.Id, i, "item");
            foreach (var e in Endings) AddUnique(EndingMap, e.Id, e, "ending");
            foreach (var c in Cards)
            {
                AddUnique(CardMap, c.Id, c, "card");
                PrepareCard(c);
            }
            foreach (var b in Beats)
            {
                if (!CardMap.ContainsKey(b.Card)) throw new GameDataException("beat '" + b.Id + "' references missing card '" + b.Card + "'");
                if (b.Weeks == null || b.Weeks.Length != 2) throw new GameDataException("beat '" + b.Id + "' needs weeks [from, to]");
            }
            foreach (var sc in Scenarios)
            {
                AddUnique(ScenarioMap, sc.Id, sc, "scenario");
                if (sc.Card == null || !CardMap.ContainsKey(sc.Card)) throw new GameDataException("scenario '" + sc.Id + "' references missing card '" + sc.Card + "'");
            }
            // Endings are evaluated by priority; sort once.
            Endings.Sort((x, y) => y.Priority.CompareTo(x.Priority));
        }

        void PrepareCard(CardDef c)
        {
            if (c.Choices == null || c.Choices.Count == 0) throw new GameDataException("card '" + c.Id + "' has no choices");
            c.Weight = Config.Director.DefaultWeight;
            if (c.Trigger != null)
            {
                var w = c.Trigger["weight"];
                if (w != null) c.Weight = JsonUtil.AsDouble(w, c.Weight);
                var cd = c.Trigger["cooldown"];
                if (cd != null) c.Cooldown = (int)JsonUtil.AsDouble(cd);
                var ch = c.Trigger["chance"];
                if (ch != null) c.Chance = JsonUtil.AsDouble(ch, 1.0);
            }
        }

        static void AddUnique<T>(Dictionary<string, T> map, string id, T v, string kind)
        {
            if (string.IsNullOrEmpty(id)) throw new GameDataException(kind + " without id");
            if (map.ContainsKey(id)) throw new GameDataException("duplicate " + kind + " id '" + id + "'");
            map[id] = v;
        }

        static void CheckSchema(int schema, string file)
        {
            if (schema != SupportedSchema)
                throw new GameDataException(file + ": schema " + schema + " is not supported (expected " + SupportedSchema + ")");
        }

        static string Require(IDataSource src, string path)
        {
            string s = src.Read(path);
            if (s == null) throw new GameDataException("missing data file: " + path);
            return s;
        }

        static JObject ParseRoot(string text, string file)
        {
            try { return JObject.Parse(text); }
            catch (JsonException e) { throw new GameDataException(file + ": " + e.Message); }
        }

        static T Parse<T>(string text, string file)
        {
            return ParseRoot(text, file).ToObject<T>(Serializer);
        }

        static List<T> ParseList<T>(string text, string key, string file)
        {
            return ToList<T>(ParseRoot(text, file), key);
        }

        static List<T> ToList<T>(JObject root, string key)
        {
            var arr = root[key] as JArray;
            if (arr == null) return new List<T>();
            return arr.ToObject<List<T>>(Serializer);
        }
    }
}
