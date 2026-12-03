using System;

namespace LoveSurvival.Stage
{
    public enum Prop { None, Phone, PhoneText, Book, Bags, Box, Glass, Pockets }
    public enum Eyes { Dot, Happy, Closed, Half, Angry, Sad, Wide, Dizzy, Away }
    public enum Mouth { Smile, BigSmile, Flat, Frown, O, Wavy, Talk, Grit }

    public static class Palette
    {
        public static readonly Rgba Line = Rgba.Hex("#2B2A33");
        public static readonly Rgba Paper = Rgba.Hex("#FFFDF8");
        public static readonly Rgba Cap = Rgba.Hex("#E5483B");
        public static readonly Rgba HeroHair = Rgba.Hex("#2B2522");
        public static readonly Rgba Blush = Rgba.Hex("#FF7F96");
        public static readonly Rgba Sweat = Rgba.Hex("#5DB8F0");
        public static readonly Rgba Heart = Rgba.Hex("#FF4D6D");
        public static readonly Rgba Lip = Rgba.Hex("#E0314B");
        public static readonly Rgba Nail = Rgba.Hex("#E8436B");
        public static readonly Rgba Gold = Rgba.Hex("#E9B949");
        public static readonly Rgba Anger = Rgba.Hex("#E5483B");

        public static Rgba HairColor(string id)
        {
            switch (id)
            {
                case "dark_brown": return Rgba.Hex("#4A2E22");
                case "ash_brown": return Rgba.Hex("#7A6A5E");
                case "milk_brown": return Rgba.Hex("#B8875F");
                default: return Rgba.Hex("#1F1B1A");
            }
        }

        public static Rgba Outfit(string style)
        {
            switch (style)
            {
                case "feminine": return Rgba.Hex("#F4A6C1");
                case "street": return Rgba.Hex("#3B3B45");
                case "minimal": return Rgba.Hex("#D9CBB4");
                default: return Rgba.Hex("#6FA8DC");
            }
        }
    }

    public sealed class FigureLook
    {
        public bool Her;
        /// <summary>Hero: basic | dandy | twoblock | perm | disaster. Her: long_straight | long_wave | bob | ponytail | short_cut.</summary>
        public string Hair = "basic";
        public Rgba HairColor = Palette.HeroHair;
        /// <summary>Her outfit: casual | feminine | street | minimal.</summary>
        public string Style = "casual";
        /// <summary>none | earring | glasses | hairpin</summary>
        public string Accessory = "none";
        /// <summary>Hero's backwards cap.</summary>
        public bool Cap = true;
        /// <summary>Hero build 0..1 (from looks).</summary>
        public float Build = 0.3f;
        /// <summary>"Did I change something?" — hair | nails | lip | earring, or null.</summary>
        public string Changed;
        public bool Hint;
    }

    public sealed class Face
    {
        public Eyes Eyes = Eyes.Dot;
        public Mouth Mouth = Mouth.Smile;
        public float Blush;
        public bool Sweat;
        public bool Tear;
        public bool Anger;
        /// <summary>Gaze toward the partner, −1..1 in the figure's facing direction.</summary>
        public float Gaze = 0.35f;

        public static Face Make(Eyes e, Mouth m, float blush = 0f)
        {
            return new Face { Eyes = e, Mouth = m, Blush = blush };
        }

        public Face Clone()
        {
            return new Face { Eyes = Eyes, Mouth = Mouth, Blush = Blush, Sweat = Sweat, Tear = Tear, Anger = Anger, Gaze = Gaze };
        }
    }

    /// <summary>Paints one stick figure. Pure function of its inputs (no state), so snapshots are reproducible.</summary>
    public static class FigurePainter
    {
        struct Frame
        {
            public V2 Origin;
            public float Scale;
            public V2 Head;
            public float R;
            public float HeadAngle;
            public int Facing;

            /// <summary>Figure space (y up) → screen.</summary>
            public V2 S(V2 v) { return Origin + new V2(v.X * Scale, -v.Y * Scale); }

            /// <summary>Head-local coordinates in head radii (y up), following head rotation → screen.</summary>
            public V2 H(float lx, float ly)
            {
                var v = new V2(lx, ly).Rotate(-HeadAngle);
                return Head + new V2(v.X * R, -v.Y * R);
            }
        }

        public static void Paint(IPainter p, Joints j, V2 origin, float scale, int facing, FigureLook look, Face face,
                                 Prop prop, float t, float alpha = 1f)
        {
            var f = new Frame
            {
                Origin = origin,
                Scale = scale,
                Head = origin + new V2(j.Head.X * scale, -j.Head.Y * scale),
                R = j.HeadR * scale,
                HeadAngle = j.HeadAngle,
                Facing = facing >= 0 ? 1 : -1,
            };
            float lw = scale * (look.Her ? 0.040f : 0.044f + 0.018f * Draw.Clamp01(look.Build));
            Rgba line = Palette.Line.Fade(alpha);

            if (look.Her) BackHair(p, f, look, t, alpha);
            if (look.Her && look.Style == "street") Hood(p, f, look, alpha);

            // Legs
            Limb(p, f, j.HipL, j.KneeL, j.FootL, lw, line);
            Limb(p, f, j.HipR, j.KneeR, j.FootR, lw, line);

            // Outfit under the stick torso (her), torso, outfit over (dress)
            if (look.Her) Outfit(p, f, j, look, lw, alpha);
            else HeroShirt(p, f, j, look, lw, alpha);
            p.Line(f.S(j.Hip), f.S(j.Neck), lw * (look.Her ? 1f : 1.05f + 0.25f * look.Build), line);
            if (look.Her && look.Style == "feminine") Dress(p, f, j, look, alpha);

            // Arms (sleeves for hoodie)
            Limb(p, f, j.ShoulderL, j.ElbowL, j.HandL, lw, line);
            Limb(p, f, j.ShoulderR, j.ElbowR, j.HandR, lw, line);
            p.Circle(f.S(j.HandL), lw * 0.85f, line);
            p.Circle(f.S(j.HandR), lw * 0.85f, line);
            if (look.Changed == "nails")
            {
                p.Circle(f.S(j.HandL), lw * 0.75f, Palette.Nail.Fade(alpha));
                p.Circle(f.S(j.HandR), lw * 0.75f, Palette.Nail.Fade(alpha));
            }

            if (prop != Prop.Phone && prop != Prop.Glass) Props(p, f, j, prop, lw, t, alpha);

            // Head
            p.Circle(f.Head, f.R, Palette.Paper.Fade(alpha));
            p.Ring(f.Head, f.R, lw, line);

            FacePaint(p, f, look, face, lw, t, alpha);

            if (look.Her) HerHair(p, f, look, t, lw, alpha);
            else HeroHair(p, f, look, lw, alpha);

            Accessories(p, f, look, lw, alpha);
            if (prop == Prop.Phone || prop == Prop.Glass) Props(p, f, j, prop, lw, t, alpha);

            if (look.Hint && look.Changed != null) HintSparkle(p, f, j, look, t, alpha);
        }

        static void Limb(IPainter p, Frame f, V2 a, V2 b, V2 c, float w, Rgba col)
        {
            p.Line(f.S(a), f.S(b), w, col);
            p.Line(f.S(b), f.S(c), w, col);
        }

        // ------------------------------------------------------------------ face

        static void FacePaint(IPainter p, Frame f, FigureLook look, Face face, float lw, float t, float alpha)
        {
            Rgba ink = Palette.Line.Fade(alpha);
            float g = face.Gaze * f.Facing * 0.14f;
            if (face.Eyes == Eyes.Away) g = -f.Facing * 0.22f;
            float ew = lw * 0.75f;

            for (int side = -1; side <= 1; side += 2)
            {
                float ex = side * 0.38f + g, ey = 0.12f;
                switch (face.Eyes)
                {
                    case Eyes.Happy:
                        LocalPoly(p, f, ew, ink, ex - 0.17f, ey - 0.04f, ex, ey + 0.11f, ex + 0.17f, ey - 0.04f);
                        break;
                    case Eyes.Closed:
                        LocalPoly(p, f, ew, ink, ex - 0.17f, ey - 0.02f, ex, ey - 0.08f, ex + 0.17f, ey - 0.02f);
                        break;
                    case Eyes.Half:
                        p.Line(f.H(ex - 0.16f, ey), f.H(ex + 0.16f, ey), ew, ink);
                        p.Circle(f.H(ex, ey - 0.06f), f.R * 0.08f, ink);
                        break;
                    case Eyes.Wide:
                        p.Ring(f.H(ex, ey), f.R * 0.16f, ew * 0.8f, ink);
                        p.Circle(f.H(ex + g * 0.3f, ey), f.R * 0.06f, ink);
                        break;
                    case Eyes.Dizzy:
                        p.Line(f.H(ex - 0.13f, ey - 0.13f), f.H(ex + 0.13f, ey + 0.13f), ew, ink);
                        p.Line(f.H(ex - 0.13f, ey + 0.13f), f.H(ex + 0.13f, ey - 0.13f), ew, ink);
                        break;
                    default:
                        p.Circle(f.H(ex, ey), f.R * 0.12f, ink);
                        break;
                }
                // Brows
                float inner = -side * 0.18f, outer = side * 0.22f;
                if (face.Eyes == Eyes.Angry)
                    p.Line(f.H(ex + inner, ey + 0.22f), f.H(ex + outer, ey + 0.40f), ew, ink);
                else if (face.Eyes == Eyes.Sad)
                    p.Line(f.H(ex + inner, ey + 0.40f), f.H(ex + outer, ey + 0.25f), ew, ink);
            }

            // Mouth
            Rgba mc = look.Changed == "lip" ? Palette.Lip.Fade(alpha) : ink;
            float mw = look.Changed == "lip" ? ew * 1.6f : ew;
            float mx = g * 0.6f;
            Mouth m = face.Mouth;
            if (m == Mouth.Talk) m = Math.Sin(t * 14f) > 0 ? Mouth.O : Mouth.Smile;
            switch (m)
            {
                case Mouth.Smile:
                    LocalArc(p, f, mx, -0.20f, 0.28f, 215f, 325f, mw, mc);
                    break;
                case Mouth.BigSmile:
                {
                    LocalArc(p, f, mx, -0.18f, 0.34f, 200f, 340f, mw, mc);
                    var a = new V2(0.34f, 0).Rotate(200f); var b = new V2(0.34f, 0).Rotate(340f);
                    p.Line(f.H(mx + a.X, -0.18f + a.Y), f.H(mx + b.X, -0.18f + b.Y), mw, mc);
                    break;
                }
                case Mouth.Flat:
                    p.Line(f.H(mx - 0.18f, -0.45f), f.H(mx + 0.18f, -0.45f), mw, mc);
                    break;
                case Mouth.Frown:
                    LocalArc(p, f, mx, -0.70f, 0.26f, 40f, 140f, mw, mc);
                    break;
                case Mouth.O:
                    p.Ring(f.H(mx, -0.47f), f.R * 0.11f, mw * 0.8f, mc);
                    break;
                case Mouth.Wavy:
                    LocalPoly(p, f, mw, mc, mx - 0.24f, -0.45f, mx - 0.12f, -0.39f, mx, -0.47f, mx + 0.12f, -0.39f, mx + 0.24f, -0.45f);
                    break;
                case Mouth.Grit:
                    p.Line(f.H(mx - 0.22f, -0.45f), f.H(mx + 0.22f, -0.45f), mw, mc);
                    p.Line(f.H(mx - 0.08f, -0.39f), f.H(mx - 0.08f, -0.51f), mw * 0.6f, mc);
                    p.Line(f.H(mx + 0.08f, -0.39f), f.H(mx + 0.08f, -0.51f), mw * 0.6f, mc);
                    break;
            }

            if (face.Blush > 0.01f)
            {
                var bc = Palette.Blush.WithAlpha(0.55f * Draw.Clamp01(face.Blush) * alpha);
                p.Box(f.H(-0.6f + g * 0.5f, -0.22f), f.R * 0.32f, f.R * 0.15f, f.R * 0.07f, 0, bc);
                p.Box(f.H(0.6f + g * 0.5f, -0.22f), f.R * 0.32f, f.R * 0.15f, f.R * 0.07f, 0, bc);
            }
            if (face.Sweat) Draw.Drop(p, f.H(-f.Facing * 1.05f, 0.45f), f.R * 0.14f, Palette.Sweat.Fade(alpha));
            if (face.Tear)
            {
                Draw.Drop(p, f.H(-0.38f + g, -0.22f), f.R * 0.09f, Palette.Sweat.Fade(alpha));
                Draw.Drop(p, f.H(0.38f + g, -0.28f), f.R * 0.09f, Palette.Sweat.Fade(alpha));
            }
            if (face.Anger) Draw.AngerMark(p, f.H(f.Facing * 0.95f, 0.95f), f.R * 0.28f, Palette.Anger.Fade(alpha));
        }

        static void LocalPoly(IPainter p, Frame f, float w, Rgba c, params float[] xy)
        {
            for (int i = 0; i + 3 < xy.Length; i += 2)
                p.Line(f.H(xy[i], xy[i + 1]), f.H(xy[i + 2], xy[i + 3]), w, c);
        }

        /// <summary>Arc in head-local units; angles in a y-up frame (0 = right, 90 = up).</summary>
        static void LocalArc(IPainter p, Frame f, float cx, float cy, float r, float a0, float a1, float w, Rgba c, int seg = 8)
        {
            V2 prev = new V2(cx, cy) + V2.Polar(a0, r);
            for (int i = 1; i <= seg; i++)
            {
                V2 cur = new V2(cx, cy) + V2.Polar(a0 + (a1 - a0) * i / seg, r);
                p.Line(f.H(prev.X, prev.Y), f.H(cur.X, cur.Y), w, c);
                prev = cur;
            }
        }

        // ------------------------------------------------------------------ hero

        static void HeroShirt(IPainter p, Frame f, Joints j, FigureLook look, float lw, float alpha)
        {
            // Plain stick hero. Build shows as a shoulder bar (wider with exercise) and a thicker torso.
            if (look.Build > 0.35f) p.Line(f.S(j.ShoulderL), f.S(j.ShoulderR), lw * (0.9f + 0.4f * look.Build), Palette.Line.Fade(alpha));
        }

        static void HeroHair(IPainter p, Frame f, FigureLook look, float lw, float alpha)
        {
            Rgba hair = look.HairColor.Fade(alpha);
            float hw = f.R * 0.16f;
            string style = look.Hair ?? "basic";

            if (look.Cap)
            {
                // Hair peeking out at the sides under the cap
                SideHair(p, f, style, hair, hw);

                // Backwards cap: crown band, snapback opening at the front with hair poking through, brim behind.
                Rgba cap = Palette.Cap.Fade(alpha);
                Rgba capDark = Palette.Cap.Darker(0.25f).Fade(alpha);
                p.Line(f.H(-f.Facing * 0.80f, 0.50f), f.H(-f.Facing * 1.48f, 0.34f), f.R * 0.26f, capDark);
                LocalArc(p, f, 0, 0, 0.78f, 12f, 168f, f.R * 0.52f, cap, 12);
                p.Circle(f.H(0, 0.64f), f.R * 0.17f, hair);
                p.Line(f.H(-0.22f, 0.50f), f.H(0.22f, 0.50f), f.R * 0.09f, capDark);
                p.Circle(f.H(0, 1.03f), f.R * 0.09f, capDark);
                if (style == "disaster")
                {
                    // Even the cap can't hold it down.
                    p.Line(f.H(0.05f, 0.75f), f.H(-0.15f, 1.35f), hw, hair);
                    p.Line(f.H(0.1f, 0.75f), f.H(0.35f, 1.25f), hw, hair);
                }
                return;
            }

            SideHair(p, f, style, hair, hw);
            switch (style)
            {
                case "dandy":
                    LocalArc(p, f, 0, 0, 0.86f, 10f, 170f, f.R * 0.34f, hair, 12);
                    LocalPoly(p, f, f.R * 0.28f, hair, -0.78f, 0.52f, -0.25f, 0.78f, 0.45f, 0.66f, 0.86f, 0.36f);
                    break;
                case "twoblock":
                    p.Box(f.H(0, 0.86f), f.R * 1.55f, f.R * 0.42f, f.R * 0.12f, f.HeadAngle, hair);
                    p.Box(f.H(0.1f, 1.02f), f.R * 1.25f, f.R * 0.22f, f.R * 0.1f, f.HeadAngle - 4f, hair);
                    break;
                case "perm":
                    for (int i = 0; i <= 8; i++)
                    {
                        var v = V2.Polar(10f + 160f * i / 8f, 0.92f);
                        p.Circle(f.H(v.X, v.Y), f.R * 0.22f, hair);
                    }
                    break;
                case "disaster":
                    LocalArc(p, f, 0, 0, 0.86f, 25f, 120f, f.R * 0.3f, hair, 10);
                    for (int i = 0; i < 9; i++)
                    {
                        float a = 15f + i * 19f;
                        float len = 1.25f + ((i * 37) % 5) * 0.09f;
                        var a0 = V2.Polar(a, 0.9f);
                        var a1 = V2.Polar(a + ((i % 2 == 0) ? 12f : -14f), len);
                        p.Line(f.H(a0.X, a0.Y), f.H(a1.X, a1.Y), hw, hair);
                    }
                    break;
                default:
                    LocalArc(p, f, 0, 0, 0.86f, 15f, 165f, f.R * 0.3f, hair, 12);
                    LocalPoly(p, f, hw, hair, -0.25f, 0.95f, -0.32f, 1.2f);
                    LocalPoly(p, f, hw, hair, 0.05f, 1.0f, 0.08f, 1.26f);
                    LocalPoly(p, f, hw, hair, 0.35f, 0.92f, 0.48f, 1.15f);
                    break;
            }
        }

        static void SideHair(IPainter p, Frame f, string style, Rgba hair, float hw)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                switch (style)
                {
                    case "twoblock":
                        p.Circle(f.H(s * 0.95f, 0.18f), f.R * 0.06f, hair);
                        p.Circle(f.H(s * 0.97f, 0.02f), f.R * 0.06f, hair);
                        p.Circle(f.H(s * 0.92f, 0.32f), f.R * 0.06f, hair);
                        break;
                    case "perm":
                        p.Circle(f.H(s * 1.0f, 0.24f), f.R * 0.13f, hair);
                        p.Circle(f.H(s * 0.98f, 0.0f), f.R * 0.12f, hair);
                        break;
                    case "dandy":
                        p.Line(f.H(s * 0.95f, 0.26f), f.H(s * 1.0f, 0.0f), hw * 1.3f, hair);
                        break;
                    case "disaster":
                        for (int i = 0; i < 4; i++)
                        {
                            float a = (s > 0 ? -12f : 192f) + s * i * 12f;
                            var a0 = V2.Polar(s > 0 ? 8f + i * 9f : 172f - i * 9f, 0.95f);
                            var a1 = V2.Polar(a, 1.35f + (i % 2) * 0.12f);
                            p.Line(f.H(a0.X, a0.Y), f.H(a1.X, a1.Y), hw, hair);
                        }
                        break;
                    default:
                        p.Line(f.H(s * 0.92f, 0.28f), f.H(s * 1.10f, 0.04f), hw, hair);
                        p.Line(f.H(s * 0.86f, 0.12f), f.H(s * 0.98f, -0.10f), hw, hair);
                        break;
                }
            }
        }

        // ------------------------------------------------------------------ her

        static void BackHair(IPainter p, Frame f, FigureLook look, float t, float alpha)
        {
            Rgba hair = HerHairColor(look).Fade(alpha);
            switch (look.Hair)
            {
                case "long_straight":
                case "long_wave":
                    p.Box(f.H(0, -0.95f), f.R * 2.3f, f.R * 2.7f, f.R * 0.9f, f.HeadAngle, hair);
                    break;
                case "bob":
                    p.Box(f.H(0, -0.25f), f.R * 2.3f, f.R * 1.9f, f.R * 0.8f, f.HeadAngle, hair);
                    break;
                case "ponytail":
                {
                    float swing = (float)Math.Sin(t * 2.4f) * 0.08f;
                    int b = -f.Facing;
                    LocalPoly(p, f, f.R * 0.36f, hair,
                        b * 0.7f, 0.75f, b * 1.3f, 0.6f + swing, b * 1.52f, 0.05f + swing, b * 1.42f, -0.5f + swing * 0.5f);
                    p.Circle(f.H(b * 0.92f, 0.72f), f.R * 0.13f, Palette.Gold.Fade(alpha));
                    break;
                }
            }
        }

        static Rgba HerHairColor(FigureLook look)
        {
            // Observe card: a new color is the easiest "hair" change to see.
            return look.Changed == "hair" ? look.HairColor.Lighter(0.32f) : look.HairColor;
        }

        static void HerHair(IPainter p, Frame f, FigureLook look, float t, float lw, float alpha)
        {
            Rgba hair = HerHairColor(look).Fade(alpha);
            float band = f.R * 0.44f;
            switch (look.Hair)
            {
                case "short_cut":
                    LocalArc(p, f, 0, 0, 0.84f, -18f, 198f, f.R * 0.38f, hair, 14);
                    break;
                default:
                    LocalArc(p, f, 0, 0, 0.82f, 0f, 180f, band, hair, 12);
                    break;
            }

            // Bangs
            float bw = f.R * 0.16f;
            LocalPoly(p, f, bw, hair, -0.55f, 0.82f, -0.48f, 0.46f);
            LocalPoly(p, f, bw, hair, -0.05f, 0.95f, 0.0f, 0.52f);
            LocalPoly(p, f, bw, hair, 0.45f, 0.86f, 0.40f, 0.50f);

            switch (look.Hair)
            {
                case "long_straight":
                    p.Line(f.H(-0.92f, 0.35f), f.H(-1.02f, -1.6f), f.R * 0.32f, hair);
                    p.Line(f.H(0.92f, 0.35f), f.H(1.02f, -1.6f), f.R * 0.32f, hair);
                    break;
                case "long_wave":
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var pts = new V2[7];
                        for (int i = 0; i < 7; i++)
                        {
                            float y = 0.35f - i * 0.33f;
                            float x = s * (0.95f + 0.12f * (float)Math.Sin(i * 1.6f));
                            pts[i] = f.H(x, y);
                        }
                        Draw.Polyline(p, pts, f.R * 0.3f, hair);
                    }
                    break;
                case "bob":
                    p.Line(f.H(-0.92f, 0.35f), f.H(-0.98f, -0.75f), f.R * 0.34f, hair);
                    p.Line(f.H(0.92f, 0.35f), f.H(0.98f, -0.75f), f.R * 0.34f, hair);
                    break;
                case "short_cut":
                    p.Line(f.H(-0.92f, 0.3f), f.H(-0.96f, -0.15f), f.R * 0.26f, hair);
                    p.Line(f.H(0.92f, 0.3f), f.H(0.96f, -0.15f), f.R * 0.26f, hair);
                    break;
            }

            if (look.Changed == "hair")
            {
                // Fresh highlight streak.
                LocalArc(p, f, 0, 0, 0.82f, 60f, 120f, f.R * 0.1f, look.HairColor.Lighter(0.7f).Fade(alpha), 6);
            }
        }

        static void Hood(IPainter p, Frame f, FigureLook look, float alpha)
        {
            Rgba c = Palette.Outfit("street").Darker(0.1f).Fade(alpha);
            p.Box(f.H(0, -0.85f), f.R * 1.7f, f.R * 0.6f, f.R * 0.3f, f.HeadAngle, c);
        }

        static void Outfit(IPainter p, Frame f, Joints j, FigureLook look, float lw, float alpha)
        {
            Rgba c = Palette.Outfit(look.Style).Fade(alpha);
            V2 shoulder = V2.Lerp(j.ShoulderL, j.ShoulderR, 0.5f);
            float width, below, sleeve;
            switch (look.Style)
            {
                case "street": width = 0.36f; below = 0.10f; sleeve = 1.0f; break;   // hoodie: wide, long sleeves
                case "minimal": width = 0.30f; below = 0.14f; sleeve = 0.55f; break; // tunic: long
                case "feminine": width = 0.26f; below = -0.12f; sleeve = 0.30f; break; // bodice (skirt added by Dress)
                default: width = 0.30f; below = 0.02f; sleeve = 0.45f; break;        // tee
            }
            V2 top = shoulder + new V2(0, 0.03f);
            V2 bottom = j.Hip + (j.Hip - shoulder) * (below / Math.Max(0.01f, (shoulder - j.Hip).Length));
            V2 a = f.S(top), b = f.S(bottom);
            V2 d = b - a;
            float angle = (float)(Math.Atan2(-d.X, d.Y) * 180.0 / Math.PI);
            p.Box(V2.Lerp(a, b, 0.5f), width * f.Scale, d.Length + width * f.Scale * 0.2f, width * f.Scale * 0.28f, angle, c);
            // Sleeves follow the upper arm.
            p.Line(f.S(j.ShoulderL), f.S(V2.Lerp(j.ShoulderL, j.ElbowL, sleeve)), lw * 2.8f, c);
            p.Line(f.S(j.ShoulderR), f.S(V2.Lerp(j.ShoulderR, j.ElbowR, sleeve)), lw * 2.8f, c);
        }

        static void Dress(IPainter p, Frame f, Joints j, FigureLook look, float alpha)
        {
            // A-line skirt as a fan of strokes from the waist.
            Rgba c = Palette.Outfit("feminine").Fade(alpha);
            V2 waist = j.Hip + new V2(0, 0.12f);
            for (int i = 0; i <= 6; i++)
            {
                float x = -0.25f + 0.50f * i / 6f;
                p.Line(f.S(waist), f.S(j.Hip + new V2(x, -0.24f)), f.Scale * 0.11f, c);
            }
        }

        static void Accessories(IPainter p, Frame f, FigureLook look, float lw, float alpha)
        {
            string acc = look.Accessory ?? "none";
            bool earrings = acc == "earring" || look.Changed == "earring";
            if (earrings)
            {
                float r = look.Changed == "earring" ? 0.15f : 0.09f;
                for (int s = -1; s <= 1; s += 2)
                {
                    var ear = f.H(s * 1.0f, -0.22f);
                    p.Circle(ear, f.R * r, Palette.Gold.Fade(alpha));
                    if (look.Changed == "earring")
                    {
                        p.Line(ear, f.H(s * 1.0f, -0.5f), f.R * 0.07f, Palette.Gold.Fade(alpha));
                        p.Circle(f.H(s * 1.0f, -0.55f), f.R * 0.1f, Palette.Gold.Fade(alpha));
                    }
                }
            }
            if (acc == "glasses")
            {
                Rgba ink = Palette.Line.Fade(alpha);
                p.Ring(f.H(-0.38f, 0.12f), f.R * 0.25f, lw * 0.6f, ink);
                p.Ring(f.H(0.38f, 0.12f), f.R * 0.25f, lw * 0.6f, ink);
                p.Line(f.H(-0.13f, 0.14f), f.H(0.13f, 0.14f), lw * 0.6f, ink);
            }
            if (acc == "hairpin")
            {
                p.Box(f.H(0.55f, 0.78f), f.R * 0.36f, f.R * 0.12f, f.R * 0.05f, f.HeadAngle - 30f, Palette.Gold.Fade(alpha));
            }
        }

        static void HintSparkle(IPainter p, Frame f, Joints j, FigureLook look, float t, float alpha)
        {
            float s = f.R * (0.22f + 0.06f * (float)Math.Sin(t * 8f));
            Rgba c = Palette.Gold.Fade(alpha);
            switch (look.Changed)
            {
                case "hair": Draw.Sparkle(p, f.H(0.75f, 1.15f), s, c); break;
                case "lip": Draw.Sparkle(p, f.H(0.55f, -0.55f), s, c); break;
                case "earring": Draw.Sparkle(p, f.H(1.35f, -0.25f), s, c); break;
                case "nails": Draw.Sparkle(p, f.S(j.HandR) + new V2(f.R * 0.4f, -f.R * 0.3f), s, c); break;
            }
        }

        // ------------------------------------------------------------------ props

        static void Props(IPainter p, Frame f, Joints j, Prop prop, float lw, float t, float alpha)
        {
            float u = f.Scale;
            Rgba ink = Palette.Line.Fade(alpha);
            switch (prop)
            {
                case Prop.Phone:
                {
                    var c = f.S(j.HandR) + new V2(0, -u * 0.04f);
                    p.Box(c, u * 0.08f, u * 0.15f, u * 0.02f, 15f, ink);
                    p.Box(c, u * 0.05f, u * 0.10f, u * 0.01f, 15f, Rgba.Hex("#9FD3F7").Fade(alpha));
                    break;
                }
                case Prop.PhoneText:
                {
                    var c = f.S(V2.Lerp(j.HandL, j.HandR, 0.5f)) + new V2(0, -u * 0.03f);
                    p.Box(c, u * 0.10f, u * 0.17f, u * 0.02f, 0, ink);
                    p.Box(c, u * 0.07f, u * 0.12f, u * 0.01f, 0, Rgba.Hex("#9FD3F7").Fade(alpha));
                    break;
                }
                case Prop.Book:
                {
                    var c = f.S(V2.Lerp(j.HandL, j.HandR, 0.5f)) + new V2(0, -u * 0.04f);
                    p.Box(c, u * 0.30f, u * 0.21f, u * 0.02f, 0, Rgba.Hex("#8E6FBF").Fade(alpha));
                    p.Line(c + new V2(0, -u * 0.09f), c + new V2(0, u * 0.09f), lw * 0.5f, Palette.Paper.Fade(alpha));
                    break;
                }
                case Prop.Bags:
                {
                    var colors = new[] { Rgba.Hex("#F28C8C"), Rgba.Hex("#8CC4F2") };
                    var hands = new[] { j.HandL, j.HandR };
                    for (int i = 0; i < 2; i++)
                    {
                        var h = f.S(hands[i]);
                        var c = h + new V2(0, u * 0.16f);
                        p.Line(h, c + new V2(-u * 0.06f, -u * 0.1f), lw * 0.5f, ink);
                        p.Line(h, c + new V2(u * 0.06f, -u * 0.1f), lw * 0.5f, ink);
                        p.Box(c, u * 0.24f, u * 0.22f, u * 0.03f, (float)Math.Sin(t * 5f + i) * 4f, colors[i].Fade(alpha));
                    }
                    break;
                }
                case Prop.Box:
                {
                    var c = f.S(V2.Lerp(j.HandL, j.HandR, 0.5f)) + new V2(0, -u * 0.10f);
                    p.Box(c, u * 0.50f, u * 0.30f, u * 0.03f, 0, Rgba.Hex("#C89B6D").Fade(alpha));
                    p.Line(c + new V2(-u * 0.25f, 0), c + new V2(u * 0.25f, 0), lw * 0.6f, Rgba.Hex("#A07447").Fade(alpha));
                    break;
                }
                case Prop.Pockets:
                {
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        var c = f.S(j.Hip + new V2(sd * 0.15f, -0.07f));
                        p.Box(c, u * 0.11f, u * 0.13f, u * 0.03f, sd * 12f, ink);
                        p.Box(c, u * 0.08f, u * 0.10f, u * 0.02f, sd * 12f, Palette.Paper.Fade(alpha));
                    }
                    break;
                }
                case Prop.Glass:
                {
                    var c = f.S(j.HandR) + new V2(0, -u * 0.06f);
                    p.Box(c, u * 0.08f, u * 0.14f, u * 0.015f, 0, Rgba.Hex("#F2B33D").WithAlpha(0.85f * alpha));
                    p.Box(c + new V2(0, -u * 0.065f), u * 0.085f, u * 0.035f, u * 0.015f, 0, Palette.Paper.Fade(alpha));
                    break;
                }
            }
        }
    }
}
