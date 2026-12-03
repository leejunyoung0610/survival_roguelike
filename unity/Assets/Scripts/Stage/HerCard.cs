using System;

namespace LoveSurvival.Stage
{
    /// <summary>
    /// Her, inside the card frame (visual-novel standing). Two sources:
    ///  1. Illustrated presets (private art repo): one whole image per expression, her_&lt;preset&gt;_&lt;expression&gt;.png,
    ///     aligned by tools/art/import_private.py. Expressions: neutral happy shy pout angry sad surprised cold blink talk,
    ///     plus changed_hair / changed_glasses / changed_earring / changed_lip for the "did I change something?" card.
    ///  2. Placeholder bust parts (public repo) when the preset is missing, so the game always runs.
    /// Life comes from code: breathing, blinking, mouth flaps while talking, closeness by affection.
    /// </summary>
    public static class HerCard
    {
        public static readonly string[] Expressions = { "neutral", "happy", "shy", "pout", "angry", "sad", "surprised", "cold", "blink", "talk" };

        public static string Expression(Face face, string act)
        {
            if (act == "angry" || face.Eyes == Eyes.Angry) return "angry";
            if (act == "pout" || face.Mouth == Mouth.Pout) return "pout";
            if (face.Eyes == Eyes.Sad) return "sad";
            if (face.Eyes == Eyes.Wide) return "surprised";
            if (face.Eyes == Eyes.Love) return "shy";
            if (face.Eyes == Eyes.Happy || face.Mouth == Mouth.BigSmile) return face.Blush >= 0.9f ? "shy" : "happy";
            if (face.Eyes == Eyes.Away || face.Mouth == Mouth.Flat) return "cold";
            if (face.Mouth == Mouth.Talk) return "talk";
            return "neutral";
        }

        public static bool HasPreset(ArtAtlas art, string preset)
        {
            return !string.IsNullOrEmpty(preset) && art.Find("her_" + preset + "_neutral") != null;
        }

        /// <summary>Paints her clipped to <paramref name="card"/>; returns her head position (screen) for particles.</summary>
        public static V2 Paint(IPainter p, ArtAtlas art, RectF card, FigureLook look, Face face, string act, float t, float alpha, float closeness)
        {
            float near = 0.95f + 0.08f * Draw.Clamp01(closeness);
            float bob = (float)Math.Sin(t * 1.7f) * card.H * 0.004f;
            string expr = Expression(face, act);
            if (HasPreset(art, look.Preset))
                return PaintPreset(p, art, card, look, expr, t, alpha, near, bob);
            return PaintParts(p, art, card, look, face, act, t, alpha, near, bob);
        }

        static string Animate(string expr, FigureLook look, float t, Func<string, bool> has)
        {
            if (look.Changed != null && (expr == "neutral" || expr == "talk") && has("changed_" + look.Changed)) return "changed_" + look.Changed;
            if (expr == "talk") return Math.Sin(t * 14f) > 0 && has("talk") ? "talk" : "neutral";
            if (expr == "neutral" && (t % 3.7f) < 0.12f && has("blink")) return "blink";
            return expr;
        }

        static V2 PaintPreset(IPainter p, ArtAtlas art, RectF card, FigureLook look, string expr, float t, float alpha, float near, float bob)
        {
            string pre = "her_" + look.Preset + "_";
            string e = Animate(expr, look, t, x => art.Find(pre + x) != null);
            var s = art.Find(pre + e) ?? art.Find(pre + "neutral");
            float k = card.H / (0.70f * s.H) * near;
            var pivot = new V2(card.X + card.W * 0.60f, card.Y + card.H * 0.02f + bob);
            Draw.ImageClipped(p, s, pivot, k, card, Rgba.White.Fade(alpha), 1f + (float)Math.Sin(t * 1.7f) * 0.003f);
            return pivot + new V2((0.5f * s.W - s.Px) * k, (0.22f * s.H - s.Py) * k);
        }

        static V2 PaintParts(IPainter p, ArtAtlas art, RectF card, FigureLook look, Face face, string act, float t, float alpha, float near, float bob)
        {
            float kb = 0.00125f * card.H * near;
            var head = new V2(card.X + card.W * 0.60f, card.Y + card.H * 0.30f + bob);
            Rgba hair = look.Changed == "hair" ? look.HairColor.Lighter(0.32f) : look.HairColor;
            Rgba white = Rgba.White.Fade(alpha);
            float tilt = act == "angry" ? 4f : act == "pout" ? -6f : (float)Math.Sin(t * 0.9f) * 1.2f;
            bool crossed = act == "angry" || act == "pout";
            string style = look.Style ?? "casual";

            Draw.ImageClipped(p, art.Get("her_hair_" + look.Hair + "_back"), head, kb, card, hair.Fade(alpha));
            Draw.ImageClipped(p, art.Get("bust_" + style + (crossed ? "_crossed" : "")), head, kb, card, white);

            Action<string, float, Rgba?> H = (id, dx, tint) =>
            {
                var sp = art.Get(id);
                if (sp == null) return;
                p.Image(sp, head + new V2(dx * kb, 0).Rotate(tilt), kb, kb, tilt, (tint ?? Rgba.White).Fade(alpha));
            };
            float gaze = face.Eyes == Eyes.Away ? 0 : -5f;   // looks toward the hero, outside the frame on the left
            string eyes = StickHero.EyesId(face.Eyes);
            if (face.Eyes == Eyes.Dot && (t % 3.7f) < 0.12f) eyes = "closed";
            Mouth m = face.Mouth;
            if (m == Mouth.Talk) m = Math.Sin(t * 14f) > 0 ? Mouth.O : Mouth.Smile;
            H("her_face", 0, null);
            H("her_eyes_" + eyes, gaze, null);
            H("her_mouth_" + StickHero.MouthId(m) + (look.Changed == "lip" ? "_lip" : ""), gaze * 0.5f, null);
            if (face.Blush > 0.01f) H("blush", gaze * 0.4f, new Rgba(1, 1, 1, Draw.Clamp01(face.Blush)));
            if (look.Accessory == "glasses" || look.Changed == "glasses") H("acc_glasses", 0, null);
            H("her_hair_" + look.Hair + "_front", 0, hair);
            H("her_hair_highlight", 0, new Rgba(1, 1, 1, 0.85f));
            if (look.Hair == "ponytail") H("her_scrunchie", 0, null);
            if (look.Changed == "earring") H("acc_earring_big", 0, null);
            else if (look.Accessory == "earring") H("acc_earring", 0, null);
            if (look.Accessory == "hairpin") H("acc_hairpin", 0, null);
            H("her_brows_" + eyes, gaze, null);
            if (face.Tear) { H("fx_tear", -40, null); }
            if (look.Hint && look.Changed != null)
            {
                var sp = art.Get("fx_sparkle");
                float pulse = 0.8f + 0.25f * (float)Math.Sin(t * 8f);
                V2 at = look.Changed == "hair" ? new V2(86, -118) : look.Changed == "lip" ? new V2(30, 58) : look.Changed == "earring" ? new V2(120, 50) : new V2(70, 0);
                if (sp != null) p.Image(sp, head + at * kb, kb * pulse, kb * pulse, 0, white);
            }
            return head;
        }

        /// <summary>Side characters text the hero: the card shows a phone with their chat instead of a person.</summary>
        public static void PhoneChat(IPainter p, RectF card, string name, bool unread, float t, Rgba ink)
        {
            p.Box(new V2(card.X + card.W / 2, card.Y + card.H / 2), card.W, card.H, 0, 0, new Rgba(0.16f, 0.12f, 0.14f, 0.32f));
            var c = new V2(card.X + card.W * 0.58f, card.Y + card.H * 0.53f + (float)Math.Sin(t * 2f) * card.H * 0.006f);
            float pw = Math.Min(card.W * 0.40f, card.H * 0.52f), ph = card.H * 0.90f;
            p.Box(c + new V2(card.W * 0.012f, card.H * 0.018f), pw, ph, pw * 0.14f, -4f, new Rgba(0, 0, 0, 0.22f));
            p.Box(c, pw, ph, pw * 0.14f, -4f, ink);
            p.Box(c, pw * 0.90f, ph * 0.92f, pw * 0.10f, -4f, Rgba.Hex("#F4F1FA"));
            var top = c + new V2(0, -ph * 0.37f).Rotate(-4f);
            p.Box(top, pw * 0.90f, ph * 0.10f, 0, -4f, Rgba.Hex("#D9F2E6"));
            p.Text(top, name, ph * 0.055f, ink);
            float[] widths = { 0.62f, 0.44f, 0.70f };
            for (int i = 0; i < 3; i++)
            {
                var at = c + new V2(-pw * 0.40f + pw * widths[i] * 0.45f, -ph * 0.18f + i * ph * 0.14f).Rotate(-4f);
                p.Box(at, pw * widths[i] * 0.9f, ph * 0.08f, ph * 0.03f, -4f, Rgba.White);
            }
            if (unread)
            {
                var at = c + new V2(pw * 0.32f, ph * 0.26f).Rotate(-4f);
                p.Box(at, pw * 0.50f, ph * 0.08f, ph * 0.03f, -4f, Rgba.Hex("#FFE58A"));
                p.Text(at + new V2(-pw * 0.32f, 0), "1", ph * 0.05f, Rgba.Hex("#E5A100"));
            }
        }

        /// <summary>Dating endings: a couple photo where she is a photo shoot and he is a doodle.</summary>
        public static void CouplePhoto(IPainter p, ArtAtlas art, RectF card, FigureLook look, string expr, string caption, float t, Rgba ink)
        {
            p.Box(new V2(card.X + card.W / 2, card.Y + card.H / 2), card.W, card.H, 0, 0, new Rgba(1f, 0.9f, 0.93f, 0.35f));
            float pw = Math.Min(card.W * 0.56f, card.H * 0.72f), ph = card.H * 0.90f;
            var c = new V2(card.X + card.W * 0.58f, card.Y + card.H * 0.5f);
            p.Box(c + new V2(card.W * 0.012f, card.H * 0.02f), pw, ph, pw * 0.03f, 0, new Rgba(0, 0, 0, 0.20f));
            p.Box(c, pw, ph, pw * 0.03f, 0, Rgba.White);
            var win = new RectF(c.X - pw * 0.44f, c.Y - ph * 0.45f, pw * 0.88f, ph * 0.72f);
            p.Box(new V2(win.X + win.W / 2, win.Y + win.H / 2), win.W, win.H, 0, 0, Rgba.Hex("#FBE3EA"));
            var inner = new FigureLook { Her = true, Preset = look.Preset, Hair = look.Hair, HairColor = look.HairColor, Style = look.Style, Accessory = look.Accessory };
            if (HasPreset(art, look.Preset))
            {
                var s = art.Find("her_" + look.Preset + "_" + expr) ?? art.Find("her_" + look.Preset + "_neutral");
                float k = win.H / (0.52f * s.H);
                Draw.ImageClipped(p, s, new V2(win.X + win.W * 0.62f, win.Y + win.H * 0.03f), k, win, Rgba.White);
            }
            else
            {
                var face = expr == "shy" ? Face.Make(Eyes.Love, Mouth.BigSmile, 1f) : Face.Make(Eyes.Happy, Mouth.BigSmile, 0.8f);
                PaintParts(p, art, new RectF(win.X, win.Y + win.H * 0.02f, win.W, win.H * 1.5f), inner, face, "", t, 1f, 0.6f, 0);
                p.Box(new V2(win.X + win.W / 2, win.Bottom + ph * 0.10f), pw, ph * 0.2f, 0, 0, Rgba.White);
            }
            StickHero.Scribble(p, new V2(win.X + win.W * 0.22f, win.Bottom - win.H * 0.04f), win.H * 0.62f, ink, Rgba.Hex("#E5483B"), 7);
            p.Text(new V2(c.X, c.Y + ph * 0.38f), caption, ph * 0.06f, ink);
        }
    }
}
