using System;

namespace LoveSurvival.Stage
{
    /// <summary>
    /// The hero: a pen-drawn stick figure (졸라맨) — black tapered strokes, white round head, red backwards snapback.
    /// Body type is line weight (5 stages); hairstyles read outside the cap (art guide). Emotion is mostly body
    /// language: poses come from Rig/Poses, the face only adds dots and a mouth.
    /// </summary>
    public static class StickHero
    {
        /// <summary>1 (thin) … 5 (very broad) from the looks-driven build value.</summary>
        public static int BodyStage(float build)
        {
            return 1 + (int)Math.Min(4f, Math.Max(0f, build) * 5f);
        }

        public static void Paint(IPainter p, ArtAtlas art, Joints j, V2 origin, float scale, int facing, FigureLook look,
                                 Face face, Prop prop, float t, float alpha = 1f)
        {
            int f = facing >= 0 ? 1 : -1;
            Rgba ink = art.Line.Fade(alpha);
            Func<V2, V2> S = v => origin + new V2(v.X * scale, -v.Y * scale);
            int stage = BodyStage(look.Build);
            float w = scale * (0.042f + 0.009f * (stage - 1));
            float k = scale / art.Ppu;

            bool raisedL = j.HandL.Y > j.ShoulderL.Y - 0.02f;
            bool raisedR = j.HandR.Y > j.ShoulderR.Y - 0.02f;

            // Legs with a small forward toe stroke, torso, shoulder bar for broader stages
            Leg(p, S(j.HipL), S(j.KneeL), S(j.FootL), w, f, ink);
            Leg(p, S(j.HipR), S(j.KneeR), S(j.FootR), w, f, ink);
            Draw.Taper(p, S(j.Neck), S(j.Hip), w * 1.18f, w * 1.0f, ink);
            if (stage >= 3)
            {
                float bar = w * (0.85f + 0.22f * (stage - 3));
                p.Line(S(j.ShoulderL), S(j.ShoulderR), bar, ink);
            }
            if (!raisedL) Arm(p, S(j.ShoulderL), S(j.ElbowL), S(j.HandL), w, ink);
            if (!raisedR) Arm(p, S(j.ShoulderR), S(j.ElbowR), S(j.HandR), w, ink);
            if (prop != Prop.Phone && prop != Prop.Glass) Props(p, art, j, S, k, prop, t, alpha, f);

            // Head (art radius 100 px → Rig.HeadRadius)
            V2 head = S(j.Head);
            float hk = Rig.HeadRadius * scale / 100f;
            float ang = j.HeadAngle;
            Action<string, float, float> H = (id, dx, dy) =>
            {
                var sp = art.Get(id);
                if (sp == null) return;
                var off = new V2(dx * f * hk, dy * hk).Rotate(ang);
                p.Image(sp, head + off, f * hk, hk, ang, Rgba.White.Fade(alpha));
            };
            if (look.Cap) H("hero_cap_brim", 0, 0);
            H("hero_head", 0, 0);
            float gaze = face.Eyes == Eyes.Away ? 0 : face.Gaze * 8f;
            H("hero_eyes_" + EyesId(face.Eyes), gaze, 0);
            Mouth m = face.Mouth;
            if (m == Mouth.Talk) m = Math.Sin(t * 14f) > 0 ? Mouth.O : Mouth.Smile;
            H("hero_mouth_" + MouthId(m), gaze * 0.5f, 0);
            if (face.Blush > 0.3f) H("hero_blush", gaze * 0.4f, 0);
            H("hero_hair_" + (look.Hair ?? "basic"), 0, 0);
            if (look.Cap) H("hero_cap", 0, 0);
            H("hero_brows_" + EyesId(face.Eyes), gaze, 0);
            if (face.Sweat) Fx(p, art, head + new V2(-f * 112 * hk, -70 * hk), hk * 0.9f, "fx_sweat", alpha);
            if (face.Tear) { Fx(p, art, head + new V2(-34 * hk, 30 * hk), hk, "fx_tear", alpha); Fx(p, art, head + new V2(34 * hk, 34 * hk), hk, "fx_tear", alpha); }
            if (face.Anger) Fx(p, art, head + new V2(f * 96 * hk, -110 * hk), hk, "fx_anger", alpha);

            if (raisedL) Arm(p, S(j.ShoulderL), S(j.ElbowL), S(j.HandL), w, ink);
            if (raisedR) Arm(p, S(j.ShoulderR), S(j.ElbowR), S(j.HandR), w, ink);
            if (prop == Prop.Phone || prop == Prop.Glass) Props(p, art, j, S, k, prop, t, alpha, f);
        }

        static void Arm(IPainter p, V2 sh, V2 el, V2 hand, float w, Rgba ink)
        {
            Draw.Taper(p, sh, el, w, w * 0.88f, ink, 3);
            Draw.Taper(p, el, hand, w * 0.88f, w * 0.5f, ink, 4);
        }

        static void Leg(IPainter p, V2 hip, V2 knee, V2 foot, float w, int f, Rgba ink)
        {
            Draw.Taper(p, hip, knee, w * 1.05f, w * 0.92f, ink, 3);
            Draw.Taper(p, knee, foot, w * 0.92f, w * 0.7f, ink, 4);
            Draw.Taper(p, foot, foot + new V2(f * w * 1.6f, -w * 0.1f), w * 0.7f, w * 0.45f, ink, 2);
        }

        static void Fx(IPainter p, ArtAtlas art, V2 at, float k, string id, float alpha)
        {
            var s = art.Get(id);
            if (s != null) p.Image(s, at, k, k, 0, Rgba.White.Fade(alpha));
        }

        static void Props(IPainter p, ArtAtlas art, Joints j, Func<V2, V2> S, float k, Prop prop, float t, float alpha, int f)
        {
            Action<string, V2, float, int> put = (id, at, angle, flip) =>
            {
                var s = art.Get(id);
                if (s != null) p.Image(s, at, flip * k, k, angle, Rgba.White.Fade(alpha));
            };
            float u = k * art.Ppu;   // screen px per rig unit
            switch (prop)
            {
                case Prop.Phone: put("prop_phone", S(j.HandR) + new V2(0, -u * 0.03f), f * 12f, f); break;
                case Prop.PhoneText: put("prop_phone_text", S(V2.Lerp(j.HandL, j.HandR, 0.5f)) + new V2(0, -u * 0.04f), 0, 1); break;
                case Prop.Book: put("prop_book", S(V2.Lerp(j.HandL, j.HandR, 0.5f)) + new V2(0, -u * 0.04f), 0, 1); break;
                case Prop.Box: put("prop_box", S(V2.Lerp(j.HandL, j.HandR, 0.5f)) + new V2(0, -u * 0.06f), 0, 1); break;
                case Prop.Bags:
                    put("prop_bag_a", S(j.HandL), (float)Math.Sin(t * 5f) * 4f, 1);
                    put("prop_bag_b", S(j.HandR), (float)Math.Sin(t * 5f + 1f) * 4f, 1);
                    break;
                case Prop.Glass: put("prop_glass", S(j.HandR) + new V2(0, -u * 0.04f), 0, f); break;
                case Prop.Pockets:
                    put("prop_pocket", S(j.Hip + new V2(-0.09f, -0.03f)), -10f, 1);
                    put("prop_pocket", S(j.Hip + new V2(0.09f, -0.03f)), 10f, -1);
                    break;
            }
        }

        public static string EyesId(Eyes e)
        {
            switch (e)
            {
                case Eyes.Happy: return "happy";
                case Eyes.Closed: return "closed";
                case Eyes.Half: return "half";
                case Eyes.Angry: return "angry";
                case Eyes.Sad: return "sad";
                case Eyes.Wide: return "wide";
                case Eyes.Dizzy: return "dizzy";
                case Eyes.Away: return "away";
                case Eyes.Love: return "love";
                default: return "dot";
            }
        }

        public static string MouthId(Mouth m)
        {
            switch (m)
            {
                case Mouth.BigSmile: return "bigsmile";
                case Mouth.Flat: return "flat";
                case Mouth.Frown: return "frown";
                case Mouth.O: return "o";
                case Mouth.Wavy: return "wavy";
                case Mouth.Grit: return "grit";
                case Mouth.Pout: return "pout";
                default: return "smile";
            }
        }

        /// <summary>A deliberately bad doodle of the hero (couple photo gag: "she's a photo shoot, I'm a scribble").</summary>
        public static void Scribble(IPainter p, V2 foot, float size, Rgba ink, Rgba cap, int seed)
        {
            var r = new Random(seed);
            Func<float> j = () => (float)(r.NextDouble() - 0.5) * size * 0.05f;
            float lw = size * 0.022f;
            V2 head = foot + new V2(0, -size * 0.80f);
            float hr = size * 0.13f;
            V2 prev = head + new V2(hr, 0);
            for (int i = 1; i <= 14; i++)
            {
                double a = i / 14.0 * Math.PI * 2.1;
                V2 cur = head + new V2((float)Math.Cos(a) * (hr + j()), (float)Math.Sin(a) * (hr + j()));
                p.Line(prev, cur, lw, ink);
                prev = cur;
            }
            p.Line(head + new V2(-hr * 1.05f, -hr * 0.35f), head + new V2(hr * 1.05f, -hr * 0.55f), lw * 3.2f, cap);   // the cap, roughly
            V2 neck = head + new V2(j(), hr), hip = foot + new V2(j(), -size * 0.38f);
            p.Line(neck, hip, lw, ink);
            p.Line(neck + new V2(0, size * 0.08f), neck + new V2(-size * 0.2f + j(), size * 0.02f + j()), lw, ink);
            p.Line(neck + new V2(0, size * 0.08f), neck + new V2(size * 0.18f + j(), -size * 0.1f + j()), lw, ink);   // V sign arm
            p.Line(hip, foot + new V2(-size * 0.12f + j(), 0), lw, ink);
            p.Line(hip, foot + new V2(size * 0.12f + j(), 0), lw, ink);
            p.Circle(head + new V2(-hr * 0.35f, 0), lw * 0.9f, ink);
            p.Circle(head + new V2(hr * 0.35f, 0), lw * 0.9f, ink);
        }
    }
}
