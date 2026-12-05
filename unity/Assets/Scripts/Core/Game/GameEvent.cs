namespace LoveSurvival.Core
{
    public enum GameEventType
    {
        RunStarted,
        WeekStarted,
        WeekEnding,
        WeekEnded,
        ActionDone,
        CardShown,
        Reply,
        StatChanged,
        FlagChanged,
        ItemChanged,
        MemoryAdded,
        Roll,
        MinigameRequested,
        MinigameResult,
        Fx,
        Haptic,
        Date,
        MineHit,
        LoveHit,
        RoutineChanged,
        Ending,
        Warning,
        /// <summary>Player picked a choice (Id = card id, New = choice index, Extra = choice type). Emitted before its effects.</summary>
        ChoiceMade,
        /// <summary>A perspective outcome resolved (Id = card id, New = choice index, Mode = perspective, Extra = tier).</summary>
        Outcome,
        /// <summary>The player looked at the forecast (New = rain chance %, Extra = "umbrella" when one was packed).</summary>
        Forecast,
        /// <summary>A designated test scene finished (Id = scenario id). No ending is judged.</summary>
        ScenarioEnded,
    }

    /// <summary>
    /// Everything the view needs to animate. The session appends these; the view drains them each frame.
    /// Fields are used per type (see factory methods). Keys are string-table keys unless noted.
    /// </summary>
    public sealed class GameEvent
    {
        public GameEventType Type;
        /// <summary>stat id, flag, item id, card id, fx/haptic name, ending id, place id, minigame kind …</summary>
        public string Id;
        /// <summary>String-table key for text events (reply, card text).</summary>
        public string TextKey;
        /// <summary>Fully formatted display text (resolved at emit time so tokens like {observed} stay correct).</summary>
        public string Text;
        public int Old;
        public int New;
        public int Delta;
        public double Score;
        public string Extra;
        public RollResult Roll;
        /// <summary>CardShown / Outcome: the perspective drawn for the card (null for cards without modes).</summary>
        public string Mode;
        /// <summary>CardShown: her expression cue for that perspective (null = view decides).</summary>
        public string Face;

        public override string ToString()
        {
            switch (Type)
            {
                case GameEventType.StatChanged: return Type + " " + Id + " " + Old + "→" + New + " (" + (Delta >= 0 ? "+" : "") + Delta + ")";
                case GameEventType.Roll: return Type + " d20=" + Roll.Natural + "+" + Roll.Modifier + " vs " + Roll.Dc + " → " + Roll.Outcome;
                default: return Type + " " + Id + (Text != null ? " \"" + Text + "\"" : TextKey != null ? " [" + TextKey + "]" : "") + (Extra != null ? " " + Extra : "");
            }
        }
    }
}
