using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Data definitions (schema v1). Field names match the JSON keys (Newtonsoft matches case-insensitively).
// Conditions and effects stay as JToken/JObject and are interpreted by Conditions / GameSession.ApplyEffects,
// so new condition/effect types never require a schema class change.
namespace LoveSurvival.Core
{
    public sealed class ManifestDef
    {
        public int Schema;
        public string Config = "config.json";
        public string HerGen = "her_gen.json";
        public string Actions = "actions.json";
        public string Routines = "routines.json";
        public string Places = "places.json";
        public string Items = "items.json";
        public string Endings = "endings.json";
        public string Beats = "beats.json";
        public string Haptics = "haptics.json";
        /// <summary>Designated test scenes (optional file).</summary>
        public string Scenarios = "scenarios.json";
        public List<string> Cards = new List<string>();
        public Dictionary<string, List<string>> Strings = new Dictionary<string, List<string>>();

        /// <summary>Every file referenced by the manifest for one language (used by loaders that must prefetch).</summary>
        public List<string> AllFiles(string lang)
        {
            var list = new List<string> { Config, HerGen, Actions, Routines, Places, Items, Endings, Beats };
            if (!string.IsNullOrEmpty(Haptics)) list.Add(Haptics);
            if (!string.IsNullOrEmpty(Scenarios)) list.Add(Scenarios);
            list.AddRange(Cards);
            List<string> s;
            if (Strings != null && Strings.TryGetValue(lang, out s)) list.AddRange(s);
            return list;
        }
    }

    // ---------------------------------------------------------------- config

    public sealed class ConfigDef
    {
        public int Schema;
        public string Mode;
        public int Weeks = 4;
        public int ActionsPerWeek = 2;
        public int CardsPerWeek = 2;
        public string StartStage = "some";
        public List<StageDef> Stages = new List<StageDef>();
        public Dictionary<string, int> StartStats = new Dictionary<string, int>();
        public Dictionary<string, int[]> StatBounds = new Dictionary<string, int[]>();
        /// <summary>+1 = higher is better (default), -1 = lower is better (stress). Used by crit scaling.</summary>
        public Dictionary<string, int> StatPolarity = new Dictionary<string, int>();
        public Dictionary<string, int> MaxDeltaPerEffect = new Dictionary<string, int>();
        public WeeklyDef Weekly = new WeeklyDef();
        public Dictionary<string, double> StageAffectionMultiplier = new Dictionary<string, double>();
        public DiceDef Dice = new DiceDef();
        /// <summary>[[stressAtLeast, penalty], ...] — the highest matching row applies.</summary>
        public List<int[]> StressPenalty = new List<int[]>();
        /// <summary>Extra factor on affection losses from cards (after the stage multiplier). 1 = same as gains.
        /// Above 1: one bad moment undoes more than one good moment builds (썸 is fragile).</summary>
        public double AffectionLossMultiplier = 1.0;
        public double LoveMultiplier = 1.5;
        public double MineMultiplier = 2.0;
        public int ObserveSenseHint = 3;
        public MemoryDef Memory = new MemoryDef();
        public TensionDef Tension = new TensionDef();
        public DirectorDef Director = new DirectorDef();
        public WeatherDef Weather = new WeatherDef();
        /// <summary>Stress topic ids cards may tag themselves with (기획서 0-1).</summary>
        public List<string> Topics = new List<string>();
    }

    /// <summary>Weekly rain: a forecast chance is rolled each week and it rains with that chance.</summary>
    public sealed class WeatherDef
    {
        /// <summary>Possible forecast percentages and how often each comes up.</summary>
        public int[] Chances = { 10, 30, 60 };
        public double[] ChanceWeights = { 0.6, 0.3, 0.1 };
        /// <summary>Carrying an umbrella costs this much stamina (a heavier bag).</summary>
        public int UmbrellaStamina = 2;
    }

    public sealed class StageDef
    {
        public string Id;
        public int[] Weeks;
    }

    public sealed class WeeklyDef
    {
        public int Allowance;
        public int FixedCost;
        public int StaminaRecovery;
        /// <summary>Any other weekly upkeep (life stress, affection drift…), applied unscaled.</summary>
        public JObject Effects;
    }

    public sealed class DiceDef
    {
        public int Sides = 20;
        public int CritMargin = 5;
        public double CritMultiplier = 2.0;
        public double CritFailMultiplier = 1.5;
        /// <summary>When true a natural 20 is a crit only if the total also reaches the DC; below it, it is a plain success.
        /// Stops a hopeless roll from landing the best outcome on luck alone.</summary>
        public bool NatCritNeedsDc;
    }

    public sealed class MemoryDef
    {
        public int Recent = 10;
        public int Permanent = 3;
    }

    public sealed class TensionDef
    {
        public int Start = 30;
        public int Negative = 15;
        public int Positive = -10;
        public int High = 60;
        public int Low = 20;
        public double HighPositiveWeight = 2.0;
        public double LowNegativeWeight = 1.5;
    }

    public sealed class DirectorDef
    {
        public int MaxSameCategoryInRow = 2;
        public double EarlyBeatChance = 0.6;
        public int SideSpacingWeeks = 4;
        public double DefaultWeight = 10;
        public List<string> NonSideSpeakers = new List<string> { "her", "me" };
        /// <summary>After a "worse" outcome, cards sharing a topic tag are drawn less for this many weeks…</summary>
        public int TopicCooldownWeeks = 1;
        /// <summary>…with their weight multiplied by this.</summary>
        public double TopicCooldownFactor = 0.3;
        /// <summary>Setbacks (억까): from this week on, at least this many negative-tone cards a week. The pool draws one
        /// when the week has none yet (scheduled negative cards count). 0 = off.</summary>
        public int MinNegativePerWeek;
        public int NegativeFromWeek = 1;
    }

    // ---------------------------------------------------------------- her generation

    public sealed class HerGenDef
    {
        public int Schema;
        public List<string> Names = new List<string>();
        public Dictionary<string, List<HerElementDef>> Elements = new Dictionary<string, List<HerElementDef>>();
        public Dictionary<string, int> Pick = new Dictionary<string, int>();
        /// <summary>Element categories the player does not see at the start (discovered through play).</summary>
        public List<string> Hidden = new List<string>();
        public TasteDef Taste = new TasteDef();
        public Dictionary<string, List<string>> Looks = new Dictionary<string, List<string>>();
        public List<string> ObserveParts = new List<string>();
    }

    public sealed class HerElementDef
    {
        public string Id;
        public string Name;
        public string Desc;
        public double Weight = 1.0;
    }

    public sealed class TasteDef
    {
        public TastePoolDef Places = new TastePoolDef();
        public TastePoolDef Food = new TastePoolDef();
    }

    public sealed class TastePoolDef
    {
        public int Like;
        public int Dislike;
        public List<string> Pool = new List<string>();
    }

    // ---------------------------------------------------------------- actions / routines / places / items

    public sealed class MinigameDef
    {
        public string Kind;
        public JObject Params;
        /// <summary>score (0..1) &gt;= threshold → onSuccess.</summary>
        public double Threshold;
        public JObject OnSuccess;
        public JObject OnFail;
        /// <summary>stat → [atScore0, atScore1], linearly interpolated and applied on top of the outcome.</summary>
        public Dictionary<string, double[]> Scale;
    }

    public sealed class ActionDef
    {
        public string Id;
        public string Name;
        public string Desc;
        public string Category;
        public JToken Requires;
        public JObject Effects;
        /// <summary>Weeks before the action can be used again (0 = no limit).</summary>
        public int Cooldown;
        public MinigameDef Minigame;
        public List<ActionOptionDef> Options;
        /// <summary>"places" → one option per place (date).</summary>
        public string OptionsFrom;
    }

    public sealed class ActionOptionDef
    {
        public string Id;
        public string Name;
        public int Cost;
        public JToken Requires;
        public JObject Effects;
        public MinigameDef Minigame;
    }

    public sealed class RoutineDef
    {
        public string Id;
        public string Name;
        public string Default;
        public List<string> Stages;
        public List<RoutineOptionDef> Options = new List<RoutineOptionDef>();
    }

    public sealed class RoutineOptionDef
    {
        public string Id;
        public string Name;
        public JObject Weekly;
        /// <summary>{ category: { elementId: { effects } } } — added on top of Weekly/DateEffects for matching her.</summary>
        public JObject HerMods;
        public double CostMult = 1.0;
        public JObject DateEffects;
    }

    public sealed class PlaceDef
    {
        public string Id;
        public string Name;
        public int Cost;
        /// <summary>Base affection; taste bonus, love language "time" and the stage multiplier apply to it.</summary>
        public int Affection;
        /// <summary>Legacy shortcut for effects.stamina.</summary>
        public int Stamina;
        /// <summary>Other effects of going there (stamina, stress…).</summary>
        public JObject Effects;
        public List<string> Stages;
    }

    public sealed class TasteBonusDef
    {
        public int Like = 2;
        public int Dislike = -2;
    }

    public sealed class ItemDef
    {
        public string Id;
        public string Name;
        public string Desc;
        public int Price;
        public int Stack = 1;
        public bool Consumable = true;
        public JObject OnBuy;
        public JObject Weekly;
        public List<string> Stages;
    }

    public sealed class EndingDef
    {
        public string Id;
        /// <summary>instant (checked after every resolution) | final (checked at run end) | triggered (only via effect)</summary>
        public string Kind;
        public int Priority;
        public JToken When;
        public string Title;
        public string Text;
        public string Tone;
    }

    /// <summary>
    /// A designated test scene: one card opened in a fixed situation, apart from natural play, so every tester sees
    /// the same scene. Only the situation is fixed — her profile and the day's perspective are still drawn from the seed.
    /// </summary>
    public sealed class ScenarioDef
    {
        public string Id;
        /// <summary>String key of the title shown in the test menu.</summary>
        public string Title;
        public string Card;
        public int Week = 1;
        /// <summary>Optional stage override (default: the stage config gives that week).</summary>
        public string Stage;
        /// <summary>Stat values to set after the normal start values (absolute, not deltas).</summary>
        public Dictionary<string, int> Stats;
        public List<string> Flags;
        /// <summary>Counters to preset — facts and impressions too, e.g. {"fact.put_off_her": 1}.</summary>
        public Dictionary<string, int> Counters;
        public string Place;
        public ScenarioWeatherDef Weather;
        public string Note;
    }

    public sealed class ScenarioWeatherDef
    {
        public int Chance;
        public bool Rain = true;
        public bool Checked;
        public bool Umbrella;
    }

    public sealed class BeatDef
    {
        public string Id;
        public string Card;
        public int[] Weeks;
        public bool Required = true;
        public string DoneFlag;
        /// <summary>"last" → shown as the final card of its week.</summary>
        public string Position;
    }

    public sealed class HapticsDef
    {
        public Dictionary<string, HapticPatternDef> Patterns = new Dictionary<string, HapticPatternDef>();
        public Dictionary<string, string> Auto = new Dictionary<string, string>();
        public Dictionary<string, int> Thresholds = new Dictionary<string, int>();
    }

    public sealed class HapticPatternDef
    {
        public string Ios;
        public long[] Android;
        public int[] Amp;
    }

    // ---------------------------------------------------------------- cards

    public sealed class CardDef
    {
        public string Id;
        public int Schema;
        public string Category;
        public List<string> Stage;
        public string Tone = "neutral";
        public JObject Trigger;
        public string Speaker = "her";
        public string Text;
        public List<TextVariantDef> Variants;
        public JObject OnShow;
        /// <summary>false → only via schedule or beat.</summary>
        public bool Pool = true;
        public bool Repeatable;
        public ObserveDef Observe;
        public List<ChoiceDef> Choices = new List<ChoiceDef>();
        public string Source;
        public string Note;
        /// <summary>Optional place id the stage shows while this card is up (e.g. the confession bench at the river).</summary>
        public string Scene;
        /// <summary>
        /// Perspectives: what catches her eye that day. One is drawn (seeded, saved) when the card opens, before the
        /// player answers; each choice's outcome is then looked up in <see cref="ChoiceDef.ByMode"/>.
        /// </summary>
        public List<ModeDef> Modes;
        /// <summary>Stress topics (contact, money, time, jealousy, weather, …): used by the topic cooldown and reports.</summary>
        public List<string> Topics;
        /// <summary>"core" for cards written with a full perspective × choice table; empty for ordinary cards.</summary>
        public string Tier;

        // Derived at load time from Trigger.
        [JsonIgnore] public double Weight;
        [JsonIgnore] public int Cooldown;
        [JsonIgnore] public double Chance = 1.0;
        [JsonIgnore] public string Pack;
    }

    public sealed class ModeDef
    {
        public string Id;
        /// <summary>Base weight before modifiers.</summary>
        public double Weight = 1;
        /// <summary>Eligible only when this condition holds (e.g. "again" needs a past "whatever").</summary>
        public JToken Requires;
        /// <summary>Weight multipliers: her profile, past facts and impressions.</summary>
        public List<ModeModDef> Mods;
        /// <summary>Her expression while the card is up: the visible clue (happy, cold, sad, neutral, …).</summary>
        public string Face;
        /// <summary>A "no hidden test" perspective: nothing much rides on the answer.</summary>
        public bool Plain;
        public string Note;
    }

    public sealed class ModeModDef
    {
        public JToken If;
        public double X = 1;
    }

    public sealed class TextVariantDef
    {
        public JToken If;
        public string Text;
    }

    public sealed class ObserveDef
    {
        public List<string> Parts;
        public JObject OnCorrect;
        public JObject OnWrong;
    }

    public sealed class BranchDef
    {
        public JToken If;
        public JObject Effects;
    }

    public sealed class ChoiceDef
    {
        public string Label;
        /// <summary>safe | roll | observe | minigame | branch</summary>
        public string Type = "safe";
        public JToken Requires;
        /// <summary>safe: the outcome. Other types: applied first, before the outcome.</summary>
        public JObject Effects;
        public int Dc;
        public JObject Mods;
        public Dictionary<string, double> StatMods;
        public int? CritMargin;
        public JObject OnSuccess;
        public JObject OnFail;
        public JObject OnCrit;
        public JObject OnCritFail;
        public string Reply;
        /// <summary>{ category: { elementId: delta } } added to the outcome's affection.</summary>
        public JObject AffectionBy;
        /// <summary>Love language this choice speaks: positive affection × loveMultiplier when it matches hers.</summary>
        public string Love;
        /// <summary>Mine this choice steps on: negative affection × mineMultiplier when it matches hers.</summary>
        public string Mine;
        public MinigameDef Minigame;
        public string Answer;
        public List<BranchDef> Branches;
        /// <summary>
        /// Outcome per perspective id (cards with <see cref="CardDef.Modes"/>): an effects object (with "tier" and
        /// "reply"), or a list of {"if": condition, "then": effects} checked in order (last may omit "if").
        /// <see cref="Effects"/> are applied first, whatever the perspective (world effects: money, facts).
        /// </summary>
        public Dictionary<string, JToken> ByMode;
        /// <summary>Which way this answer leans, for simulator strategies: "her" (go along with her), "keep" (keep my
        /// plan / prior promise), "own" (my own way), "" (neutral).</summary>
        public string Stance;
    }
}
