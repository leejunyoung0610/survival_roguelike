using System;
using System.Collections.Generic;
using System.Text;

namespace LoveSurvival.Core.Analytics
{
    /// <summary>
    /// What happened in one run or test scene, card by card: what she said, what I picked, the result tier on
    /// perspective cards and her first reply. Built from the same game events the view receives, so the phone test
    /// can show it to the interviewer after the run ("고르기 아까웠던 선택이 있었어?") and save it as a text file.
    /// The hidden perspective is included: the record is read after play, never during it.
    /// </summary>
    public sealed class RunRecord
    {
        public sealed class Entry
        {
            public int Week;
            public string CardId;
            public string CardText;
            public int Choice = -1;
            public string ChoiceLabel;
            public string Mode;
            public string Tier;
            public string Reply;
        }

        public readonly List<Entry> Entries = new List<Entry>();
        public string EndingId;
        public string ScenarioEnded;
        /// <summary>True when the record started mid-run (a resumed save): the earlier cards are not in it.</summary>
        public bool Partial;
        Entry _current;

        public void Reset()
        {
            Entries.Clear();
            EndingId = null;
            ScenarioEnded = null;
            Partial = false;
            _current = null;
        }

        public void On(GameSession s, GameEvent e)
        {
            switch (e.Type)
            {
                case GameEventType.RunStarted:
                    Reset();
                    break;
                case GameEventType.CardShown:
                    _current = new Entry { Week = s.State != null ? s.State.Week : 0, CardId = e.Id, CardText = e.Text };
                    Entries.Add(_current);
                    break;
                case GameEventType.ChoiceMade:
                    if (_current == null || _current.CardId != e.Id) break;
                    _current.Choice = e.New;
                    CardDef c;
                    if (s.Data.CardMap.TryGetValue(e.Id, out c) && e.New >= 0 && e.New < c.Choices.Count)
                        _current.ChoiceLabel = s.Text(c.Choices[e.New].Label);
                    break;
                case GameEventType.Outcome:
                    if (_current == null || _current.CardId != e.Id) break;
                    _current.Mode = e.Mode;
                    _current.Tier = e.Extra;
                    break;
                case GameEventType.Reply:
                    if (_current != null && _current.Reply == null) _current.Reply = e.Text;
                    break;
                case GameEventType.Ending:
                    EndingId = e.Id;
                    break;
                case GameEventType.ScenarioEnded:
                    ScenarioEnded = e.Id;
                    break;
            }
        }

        /// <summary>Plain text for the screen and the saved file.</summary>
        public string ToText(GameSession s)
        {
            var sb = new StringBuilder();
            var st = s.State;
            sb.Append("seed ").Append(st != null ? st.Seed : 0);
            if (st != null && st.Scenario != null) sb.Append(" · 지정 장면 ").Append(st.Scenario);
            sb.Append('\n');
            if (Partial) sb.Append("(이어하기로 시작: 그 앞의 카드는 기록에 없음)\n");
            if (st != null && st.Her != null)
            {
                var parts = new List<string>();
                foreach (var cat in new[] { "personality", "situation", "contact", "love", "mine", "sensitive", "asks", "repair" })
                    if (st.Her.Elements.ContainsKey(cat)) parts.Add(s.Text("her." + cat + "." + st.Her.First(cat)));
                sb.Append("그녀: ").Append(st.Her.Name).Append(" · ").Append(string.Join(" · ", parts)).Append('\n');
            }
            foreach (var en in Entries)
            {
                sb.Append('\n').Append(en.Week).Append("주 [").Append(en.CardId).Append("] ").Append(OneLine(en.CardText, 60)).Append('\n');
                if (en.ChoiceLabel != null) sb.Append("  ▶ ").Append(OneLine(en.ChoiceLabel, 60)).Append('\n');
                if (en.Tier != null)
                    sb.Append("  = ").Append(s.Text("tier." + en.Tier)).Append(" (그날의 관점: ").Append(en.Mode).Append(")\n");
                if (en.Reply != null) sb.Append("  💬 ").Append(OneLine(en.Reply, 60)).Append('\n');
            }
            sb.Append('\n');
            if (EndingId != null)
            {
                EndingDef end;
                sb.Append("엔딩: ").Append(s.Data.EndingMap.TryGetValue(EndingId, out end) ? s.Text(end.Title) : EndingId);
            }
            else if (ScenarioEnded != null) sb.Append("지정 장면 끝");
            else sb.Append("(진행 중)");
            sb.Append('\n');
            return sb.ToString();
        }

        static string OneLine(string t, int max)
        {
            if (t == null) return "";
            t = t.Replace("\r", "").Replace("\n", " / ");
            return t.Length > max ? t.Substring(0, max - 1) + "…" : t;
        }
    }
}
