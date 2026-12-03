using System;
using System.Collections.Generic;
using System.Linq;
using LoveSurvival.Core;
using LoveSurvival.Stage;

namespace LoveSurvival.Sim
{
    /// <summary>Plays real runs through GameSession + StageModel and renders stage frames at key moments.</summary>
    public static class StageSheet
    {
        const float W = 400, H = 210, Pad = 14, Label = 34;

        sealed class Frame { public string Label; public string Svg; }

        public static int Run(GameData data, string outDir, int seed)
        {
            var frames = new List<Action<IPainter, float, float>>();
            var labels = new List<string>();

            void Capture(StageModel st, string label)
            {
                // Freeze a copy of the draw call at this moment by rendering immediately into a recorder.
                var rec = new Recorder();
                st.Paint(rec, 0, 0, W, H);
                frames.Add((p, ox, oy) => rec.Replay(p, ox, oy));
                labels.Add(label);
            }

            // ---- one full run, frames at actions, cards, results, minigames
            var s = new GameSession(data);
            s.StartRun(seed);
            var stage = new StageModel(s, Art.Atlas);
            var pol = new SmartPolicy(seed, "smart", skill: 0.75f);
            void Pump(float dt = 0.45f)
            {
                foreach (var e in s.DrainEvents()) stage.OnEvent(e);
                for (float t = 0; t < dt; t += 1f / 30f) stage.Tick(1f / 30f);
            }
            Pump(1.6f);
            Capture(stage, "1주차 시작 · 그녀 " + s.Her.Name + " 등장");
            int lastWeek = 0, guard = 0;
            while (!s.IsEnded && guard++ < 400 && frames.Count < 45)
            {
                if (s.AwaitingMinigame)
                {
                    var spec = s.PendingMinigameSpec;
                    if (spec.Kind == "tap") { stage.MinigameTap(); Pump(0.12f); Capture(stage, "운동 미니게임 (연타 → 스쿼트)"); }
                    else if (spec.Kind == "cut") { stage.MinigameSnip(0.5f); Pump(0.25f); Capture(stage, "미용실 미니게임 (가위질)"); }
                    else { stage.MinigameHold(0.8f); Pump(0.3f); Capture(stage, "홀드 미니게임 (" + s.State.Pending.CardId + ")"); }
                    s.SubmitMinigame(pol.MinigameScore(s, spec));
                    Pump(0.5f);
                    Capture(stage, "미니게임 결과");
                    continue;
                }
                if (s.State.Phase == Phase.Actions)
                {
                    if (lastWeek != s.State.Week) { lastWeek = s.State.Week; pol.OnWeekStart(s); Pump(0.1f); }
                    var a = pol.PickAction(s);
                    if (a == null || !s.DoAction(a.ActionId, a.OptionId)) { s.EndActions(); Pump(0.3f); continue; }
                    Pump(0.6f);
                    Capture(stage, s.State.Week + "주차 행동: " + s.Text(data.Actions[a.ActionId].Name) + (a.OptionId != null ? " · " + a.OptionId : ""));
                    continue;
                }
                if (s.State.Phase == Phase.Cards)
                {
                    var card = s.CurrentCard;
                    Pump(0.5f);
                    Capture(stage, "카드 " + card.Id + " (" + card.Speaker + ")");
                    int i = pol.PickChoice(s);
                    int before = s.State.Stat("affection");
                    s.Choose(i);
                    Pump(0.55f);
                    int after = s.State.Stat("affection");
                    Capture(stage, "  → 선택 " + i + " · 호감 " + (after - before >= 0 ? "+" : "") + (after - before));
                }
            }
            Pump(1.4f);
            if (s.IsEnded) Capture(stage, "엔딩: " + s.State.EndingId);

            // ---- other endings from other seeds (random play finds the bad ones)
            foreach (var want in new[] { "dating_perfect", "dating_start", "friend_zone", "ghosted", "broke", "burnout", "maybe_later" })
            {
                for (int sd = 1; sd < 4000; sd++)
                {
                    var g = new GameSession(data);
                    g.StartRun(sd);
                    var st = new StageModel(g, Art.Atlas);
                    var rp = new RandomPolicy(sd);
                    int wk = 0, gg = 0;
                    while (!g.IsEnded && gg++ < 400)
                    {
                        foreach (var e in g.DrainEvents()) st.OnEvent(e);
                        if (g.AwaitingMinigame) { g.SubmitMinigame(rp.MinigameScore(g, g.PendingMinigameSpec)); continue; }
                        if (g.State.Phase == Phase.Actions)
                        {
                            if (wk != g.State.Week) { wk = g.State.Week; rp.OnWeekStart(g); }
                            var a = rp.PickAction(g);
                            if (a == null || !g.DoAction(a.ActionId, a.OptionId)) g.EndActions();
                            continue;
                        }
                        if (g.State.Phase == Phase.Cards) g.Choose(rp.PickChoice(g));
                    }
                    if (g.State.EndingId != want) continue;
                    foreach (var e in g.DrainEvents()) st.OnEvent(e);
                    for (int k = 0; k < 60; k++) st.Tick(1f / 30f);
                    Capture(st, "엔딩: " + want + " (seed " + sd + ")");
                    break;
                }
            }

            int cols = 3;
            int rows = (frames.Count + cols - 1) / cols;
            var svg = new SvgPainter(cols * (W + Pad) + Pad, rows * (H + Label + Pad) + Pad, "#FFFFFF", Art.Dir);
            for (int i = 0; i < frames.Count; i++)
            {
                float ox = Pad + (i % cols) * (W + Pad), oy = Pad + (i / cols) * (H + Label + Pad);
                frames[i](svg, ox, oy);
                svg.Text(new V2(ox + W / 2, oy + H + 16), labels[i], 13, Rgba.Hex("#4A4540"));
            }
            return Snapshots.Write(outDir, "stage", svg.Finish());
        }

        /// <summary>Every place with the same couple, at two stage aspect ratios (phone portrait band, landscape band).</summary>
        public static int Places(GameData data, string outDir)
        {
            var places = new[] { "default", "cafe", "restaurant", "movie", "hangang" };
            var sizes = new[] { new V2(400, 210), new V2(400, 150) };
            var labels = new List<string>();
            var ops = new List<Action<IPainter, float, float>>();
            int seedFound = 3;
            foreach (var size in sizes)
            {
                foreach (var place in places)
                {
                    var g = new GameSession(data);
                    g.StartRun(seedFound);
                    var st = new StageModel(g, Art.Atlas);
                    foreach (var e in g.DrainEvents()) st.OnEvent(e);
                    if (place != "default") st.OnEvent(new GameEvent { Type = GameEventType.Date, Id = place, Extra = "liked" });
                    for (int k = 0; k < 75; k++) st.Tick(1f / 30f);
                    var rec = new Recorder();
                    st.Paint(rec, 0, 0, size.X, size.Y);
                    ops.Add((p, ox, oy) => rec.Replay(p, ox, oy));
                    labels.Add(place + "  " + size.X + "×" + size.Y + "  (그녀: " + g.Her.Name + ")");
                }
            }
            int cols = 5;
            float cw = 400, rowH0 = 210, rowH1 = 150;
            var svg = new SvgPainter(cols * (cw + Pad) + Pad, Pad + (rowH0 + Label + Pad) + (rowH1 + Label + Pad), "#FFFFFF", Art.Dir);
            for (int i = 0; i < ops.Count; i++)
            {
                int row = i / cols;
                float ox = Pad + (i % cols) * (cw + Pad);
                float oy = Pad + (row == 0 ? 0 : rowH0 + Label + Pad);
                float hh = row == 0 ? rowH0 : rowH1;
                ops[i](svg, ox, oy);
                svg.Text(new V2(ox + cw / 2, oy + hh + 16), labels[i], 13, Rgba.Hex("#4A4540"));
            }
            return Snapshots.Write(outDir, "places", svg.Finish());
        }

        /// <summary>Records painter calls so a frame can be replayed at an offset later.</summary>
        sealed class Recorder : IPainter
        {
            readonly List<Action<IPainter, V2>> _ops = new List<Action<IPainter, V2>>();
            public void Line(V2 a, V2 b, float w, Rgba c) { _ops.Add((p, o) => p.Line(a + o, b + o, w, c)); }
            public void Circle(V2 c, float r, Rgba col) { _ops.Add((p, o) => p.Circle(c + o, r, col)); }
            public void Ring(V2 c, float r, float w, Rgba col) { _ops.Add((p, o) => p.Ring(c + o, r, w, col)); }
            public void Box(V2 c, float w, float h, float r, float a, Rgba col) { _ops.Add((p, o) => p.Box(c + o, w, h, r, a, col)); }
            public void Text(V2 c, string t, float s, Rgba col) { _ops.Add((p, o) => p.Text(c + o, t, s, col)); }
            public void Image(SpriteInfo sp, V2 c, float sx, float sy, float a, Rgba t) { _ops.Add((p, o) => p.Image(sp, c + o, sx, sy, a, t)); }
            public void ImageRect(SpriteInfo sp, float x, float y, float w, float h, float u0, float v0, float u1, float v1, Rgba t)
            {
                _ops.Add((p, o) => p.ImageRect(sp, x + o.X, y + o.Y, w, h, u0, v0, u1, v1, t));
            }
            public void Replay(IPainter p, float ox, float oy) { var o = new V2(ox, oy); foreach (var op in _ops) op(p, o); }
        }
    }
}
