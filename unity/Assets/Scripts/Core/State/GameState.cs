using System.Collections.Generic;

namespace LoveSurvival.Core
{
    public enum Phase
    {
        NotStarted = 0,
        Actions = 1,
        Cards = 2,
        Ended = 3,
    }

    /// <summary>
    /// Complete mutable state of one run. Plain data: serializable with Newtonsoft for save/load,
    /// and the only thing a save file needs (together with the data version).
    /// </summary>
    public sealed class GameState
    {
        public int SaveVersion = 1;
        public int Seed;
        public ulong RngState;

        public Phase Phase = Phase.NotStarted;
        public int Week;
        public string Stage;

        public Dictionary<string, int> Stats = new Dictionary<string, int>();
        public HashSet<string> Flags = new HashSet<string>();
        public Dictionary<string, int> Items = new Dictionary<string, int>();
        public HashSet<string> Traits = new HashSet<string>();
        public Dictionary<string, int> Counters = new Dictionary<string, int>();
        public Dictionary<string, string> Routines = new Dictionary<string, string>();

        /// <summary>Most recent last. Capped by config.memory.recent (oldest dropped).</summary>
        public List<string> MemoryRecent = new List<string>();
        /// <summary>Capped by config.memory.permanent (oldest dropped).</summary>
        public List<string> MemoryPermanent = new List<string>();

        public HerProfile Her;

        // Director bookkeeping
        public int Tension;
        public List<ScheduledCard> Scheduled = new List<ScheduledCard>();
        public List<string> CardHistory = new List<string>();
        public List<string> CategoryHistory = new List<string>();
        public Dictionary<string, int> CardLastWeek = new Dictionary<string, int>();
        public Dictionary<string, int> SpeakerLastWeek = new Dictionary<string, int>();
        public HashSet<string> BeatsDone = new HashSet<string>();
        /// <summary>Optional-beat chance already rolled this week: beatId → passed.</summary>
        public Dictionary<string, bool> BeatRollsThisWeek = new Dictionary<string, bool>();
        public int CardSlotsLeft;
        public int CardsThisWeek;

        // Actions
        public int ActionsLeft;
        public List<string> ActionsThisWeek = new List<string>();
        public Dictionary<string, int> ActionLastWeek = new Dictionary<string, int>();
        public string LastPlace;
        /// <summary>Designated test scene being played (null in a normal run). Ends after that week's cards; no ending.</summary>
        public string Scenario;

        /// <summary>topic → last week its cooldown applies (after a "worse" outcome on a card with that topic).</summary>
        public Dictionary<string, int> TopicCooldownUntil = new Dictionary<string, int>();

        // Weather (rolled at the start of each week)
        public int RainChance;
        public bool Rain;
        public bool ForecastChecked;
        public bool Umbrella;

        public CardInstance Current;
        public PendingMinigame Pending;

        public string EndingId;

        public int Stat(string id)
        {
            int v;
            return Stats.TryGetValue(id, out v) ? v : 0;
        }

        public int Counter(string id)
        {
            int v;
            return Counters.TryGetValue(id, out v) ? v : 0;
        }

        public int ItemCount(string id)
        {
            int v;
            return Items.TryGetValue(id, out v) ? v : 0;
        }

        /// <summary>Things I actually did (counted): fact.&lt;id&gt; counters.</summary>
        public int Fact(string id) { return Counter("fact." + id); }

        /// <summary>What she was left feeling (counted): imp.&lt;id&gt; counters.</summary>
        public int Impression(string id) { return Counter("imp." + id); }

        public bool HasMemory(string id)
        {
            return MemoryRecent.Contains(id) || MemoryPermanent.Contains(id);
        }
    }

    public sealed class HerProfile
    {
        public string Name;
        /// <summary>category → picked element ids (personality, situation, contact, love, mine, …).</summary>
        public Dictionary<string, List<string>> Elements = new Dictionary<string, List<string>>();
        public List<string> LikedPlaces = new List<string>();
        public List<string> DislikedPlaces = new List<string>();
        public List<string> LikedFoods = new List<string>();
        public List<string> DislikedFoods = new List<string>();
        /// <summary>look part → variant id (hair, hairColor, style, accessory). Read by the view layer.</summary>
        public Dictionary<string, string> Look = new Dictionary<string, string>();

        public bool Has(string category, string id)
        {
            List<string> l;
            return Elements.TryGetValue(category, out l) && l.Contains(id);
        }

        public string First(string category)
        {
            List<string> l;
            return Elements.TryGetValue(category, out l) && l.Count > 0 ? l[0] : null;
        }
    }

    public sealed class ScheduledCard
    {
        public string CardId;
        public int DueWeek;
    }

    public sealed class CardInstance
    {
        public string CardId;
        public string TextKey;
        /// <summary>Indices into CardDef.Choices that passed "requires" when the card was shown.</summary>
        public List<int> Visible = new List<int>();
        public string ObservedPart;
        public bool ObserveHint;
        /// <summary>true when the card took one of the week's card slots.</summary>
        public bool UsedSlot;
        public int ChosenIndex = -1;
        /// <summary>Perspective drawn when the card opened (cards with modes); saved so a reload continues the same scene.</summary>
        public string Mode;
    }

    public sealed class PendingMinigame
    {
        /// <summary>"card" or "action"</summary>
        public string Source;
        public string CardId;
        public int ChoiceIndex = -1;
        public string ActionId;
        public string OptionId;
    }
}
