using System;

namespace LoveSurvival.Stage
{
    public enum Prop { None, Phone, PhoneText, Book, Bags, Box, Glass, Pockets }
    public enum Eyes { Dot, Happy, Closed, Half, Angry, Sad, Wide, Dizzy, Away, Love }
    public enum Mouth { Smile, BigSmile, Flat, Frown, O, Wavy, Talk, Grit, Pout }

    public static class Palette
    {
        public static readonly Rgba Line = Rgba.Hex("#2B2A33");
        public static readonly Rgba Paper = Rgba.Hex("#FFFDF8");
        public static readonly Rgba Cap = Rgba.Hex("#E5483B");
        public static readonly Rgba HeroHair = Rgba.Hex("#2A2220");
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
                case "dark_brown": return Rgba.Hex("#4E3226");
                case "ash_brown": return Rgba.Hex("#7D6D63");
                case "milk_brown": return Rgba.Hex("#B98B66");
                default: return Rgba.Hex("#2A2220");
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

    /// <summary>
    /// Paints one SD character from sprite parts on the rig (cut-out animation): code draws outlined limbs,
    /// sprites give the torso (outfit), the layered head (face, eyes, mouth, hair, accessories) and props.
    /// Pure function of its inputs, so snapshots are reproducible. Sprites are authored facing right (+x);
    /// facing = -1 mirrors them.
    /// </summary>
    public static class SpriteFigure
    {
        public static void Paint(IPainter p, ArtAtlas art, Joints j, V2 origin, float scale, int facing, FigureLook look,
                                 Face face, Prop prop, float t, float alpha = 1f)
        {
            var c = new Ctx(p, art, j, origin, scale, facing, alpha);
            string who = look.Her ? "her" : "hero";
            string outfitId = look.Her ? (look.Style ?? "casual") : "hero_hoodie";
            var outfit = art.Outfit(outfitId);
            Rgba hairColor = look.Her ? (look.Changed == "hair" ? look.HairColor.Lighter(0.32f) : look.HairColor) : look.HairColor;

            bool raisedL = j.HandL.Y > j.ShoulderL.Y - 0.02f;
            bool raisedR = j.HandR.Y > j.ShoulderR.Y - 0.02f;

            // 1. hair behind the body
            if (look.Her) c.Head("her_hair_" + look.Hair + "_back", 0, 0, hairColor);

            // 2. legs and shoes
            c.Leg(j.HipL, j.KneeL, j.FootL, outfit);
            c.Leg(j.HipR, j.KneeR, j.FootR, outfit);

            // 3. torso (neck under the collar)
            float build = look.Her ? 1f : 1f + 0.18f * Draw.Clamp01(look.Build);
            c.Torso("neck", 1f);
            c.Torso("torso_" + outfitId, build);

            // 4. arms at the sides, hand props in front of the chest
            if (!raisedL) c.Arm(j.ShoulderL, j.ElbowL, j.HandL, outfit, look.Changed == "nails");
            if (!raisedR) c.Arm(j.ShoulderR, j.ElbowR, j.HandR, outfit, look.Changed == "nails");
            if (prop != Prop.Phone && prop != Prop.Glass) Props(c, j, prop, t);

            // 5. head stack
            if (!look.Her && look.Cap) c.Head("hero_cap_brim");
            c.Head(who + "_face");
            FaceLayers(c, who, look, face, t);
            if (look.Her)
            {
                if (look.Accessory == "glasses") c.Head("acc_glasses");
                c.Head("her_hair_" + look.Hair + "_front", 0, 0, hairColor);
                c.Head("her_hair_highlight", 0, 0, new Rgba(1, 1, 1, look.Changed == "hair" ? 1f : 0.85f));
                if (look.Hair == "ponytail") c.Head("her_scrunchie");
                if (look.Changed == "earring") c.Head("acc_earring_big");
                else if (look.Accessory == "earring") c.Head("acc_earring");
                if (look.Accessory == "hairpin") c.Head("acc_hairpin");
            }
            else
            {
                c.Head("hero_hair_" + (look.Hair ?? "basic"), 0, 0, hairColor);
                if (look.Cap) c.Head("hero_cap");
            }
            c.Head(who + "_brows_" + EyesId(face.Eyes));
            if (face.Sweat) c.Head("fx_sweat", -112, -64);
            if (face.Tear) { c.Head("fx_tear", -40, 40); c.Head("fx_tear", 40, 44); }
            if (face.Anger) c.Head("fx_anger", 96, -104);

            // 6. raised arms go in front of the head (phone at the ear, cheering)
            if (raisedL) c.Arm(j.ShoulderL, j.ElbowL, j.HandL, outfit, look.Changed == "nails");
            if (raisedR) c.Arm(j.ShoulderR, j.ElbowR, j.HandR, outfit, look.Changed == "nails");
            if (prop == Prop.Phone || prop == Prop.Glass) Props(c, j, prop, t);

            if (look.Hint && look.Changed != null) HintSparkle(c, j, look, t);
        }

        static void FaceLayers(Ctx c, string who, FigureLook look, Face face, float t)
        {
            float gaze = face.Eyes == Eyes.Away ? 0f : face.Gaze * 7f;
            c.Head(who + "_eyes_" + EyesId(face.Eyes), gaze, 0);
            Mouth m = face.Mouth;
            if (m == Mouth.Talk) m = Math.Sin(t * 14f) > 0 ? Mouth.O : Mouth.Smile;
            string mid = who + "_mouth_" + MouthId(m) + (look.Her && look.Changed == "lip" ? "_lip" : "");
            c.Head(mid, gaze * 0.5f, 0);
            if (face.Blush > 0.01f) c.Head("blush", gaze * 0.4f, 0, new Rgba(1, 1, 1, Draw.Clamp01(face.Blush)));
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

        static void HintSparkle(Ctx c, Joints j, FigureLook look, float t)
        {
            float pulse = 0.85f + 0.25f * (float)Math.Sin(t * 8f);
            switch (look.Changed)
            {
                case "hair": c.Head("fx_sparkle", 86, -118, null, pulse); break;
                case "lip": c.Head("fx_sparkle", 34, 58, null, pulse * 0.7f); break;
                case "earring": c.Head("fx_sparkle", 128, 52, null, pulse * 0.7f); break;
                case "nails": c.Sprite("fx_sparkle", c.S(j.HandR) + new V2(c.Facing * c.U(0.05f), -c.U(0.05f)), 0, pulse * 0.7f); break;
            }
        }

        // ------------------------------------------------------------------ props
        static void Props(Ctx c, Joints j, Prop prop, float t)
        {
            switch (prop)
            {
                case Prop.Phone: c.Sprite("prop_phone", c.S(j.HandR) + new V2(0, -c.U(0.02f)), c.Facing * 12f); break;
                case Prop.PhoneText: c.Sprite("prop_phone_text", c.S(V2.Lerp(j.HandL, j.HandR, 0.5f)) + new V2(0, -c.U(0.035f)), 0); break;
                case Prop.Book: c.Sprite("prop_book", c.S(V2.Lerp(j.HandL, j.HandR, 0.5f)) + new V2(0, -c.U(0.03f)), 0); break;
                case Prop.Box: c.Sprite("prop_box", c.S(V2.Lerp(j.HandL, j.HandR, 0.5f)) + new V2(0, -c.U(0.04f)), 0); break;
                case Prop.Bags:
                    c.Sprite("prop_bag_a", c.S(j.HandL), (float)Math.Sin(t * 5f) * 4f);
                    c.Sprite("prop_bag_b", c.S(j.HandR), (float)Math.Sin(t * 5f + 1f) * 4f);
                    break;
                case Prop.Glass: c.Sprite("prop_glass", c.S(j.HandR) + new V2(0, -c.U(0.03f)), 0); break;
                case Prop.Pockets:
                    c.Sprite("prop_pocket", c.S(j.Hip + new V2(-0.075f, -0.02f)), -10f);
                    c.Sprite("prop_pocket", c.S(j.Hip + new V2(0.075f, -0.02f)), 10f, 1f, true);
                    break;
            }
        }

        /// <summary>Per-figure drawing context: rig → screen transforms and layer helpers.</summary>
        sealed class Ctx
        {
            readonly IPainter _p;
            readonly ArtAtlas _art;
            readonly Joints _j;
            readonly V2 _origin;
            readonly float _scale, _k, _alpha;
            public readonly int Facing;
            readonly V2 _head;
            readonly float _headAngle;
            readonly Rgba _line;
            readonly float _ol;

            public Ctx(IPainter p, ArtAtlas art, Joints j, V2 origin, float scale, int facing, float alpha)
            {
                _p = p; _art = art; _j = j; _origin = origin; _scale = scale; _alpha = alpha;
                _k = scale / art.Ppu;
                Facing = facing >= 0 ? 1 : -1;
                _head = S(j.Head);
                _headAngle = j.HeadAngle;
                _line = art.Line.Fade(alpha);
                _ol = art.LineWidth * _k;
            }

            /// <summary>Rig space (y up) → screen.</summary>
            public V2 S(V2 v) { return _origin + new V2(v.X * _scale, -v.Y * _scale); }
            /// <summary>Rig units → screen px.</summary>
            public float U(float units) { return units * _scale; }

            /// <summary>Head-anchored layer; (dx, dy) = offset in head art px (authored facing right).</summary>
            public void Head(string id, float dx = 0, float dy = 0, Rgba? tint = null, float size = 1f)
            {
                var s = _art.Get(id);
                if (s == null) return;
                var off = new V2(dx * Facing * _k, dy * _k).Rotate(_headAngle);
                var col = (tint ?? Rgba.White);
                _p.Image(s, _head + off, Facing * _k * size, _k * size, _headAngle, col.Fade(_alpha));
            }

            public void Sprite(string id, V2 at, float angle, float size = 1f, bool mirror = false)
            {
                var s = _art.Get(id);
                if (s == null) return;
                int f = mirror ? -Facing : Facing;
                _p.Image(s, at, f * _k * size, _k * size, angle, Rgba.White.Fade(_alpha));
            }

            public void Torso(string id, float widthScale)
            {
                var s = _art.Get(id);
                if (s == null) return;
                V2 hip = S(_j.Hip), neck = S(_j.Neck);
                V2 d = neck - hip;
                float len = d.Length;
                float angle = (float)(Math.Atan2(d.X, -d.Y) * 180.0 / Math.PI);
                float sy = len / (Rig.Torso * _art.Ppu);   // art neck joint sits 0.36u above the hip
                _p.Image(s, hip, Facing * _k * widthScale, sy, angle, Rgba.White.Fade(_alpha));
            }

            void Capsule(V2 a, V2 b, float w, Rgba fill)
            {
                _p.Line(a, b, w, fill);
            }

            public void Arm(V2 shoulder, V2 elbow, V2 hand, ArtAtlas.OutfitColors o, bool nails)
            {
                V2 a = S(shoulder), e = S(elbow), h = S(hand);
                float w = U(0.062f);
                Rgba skin = _art.Skin.Fade(_alpha);
                // outline pass for both segments, then fills: the elbow joint stays seamless
                Capsule(a, e, w + 2 * _ol, _line);
                Capsule(e, h, w + 2 * _ol, _line);
                Capsule(a, e, w, skin);
                Capsule(e, h, w, skin);
                Rgba sleeve = o.Sleeve.Fade(_alpha);
                float s = o.SleeveTo;
                V2 end;
                if (s >= 1f) { Capsule(a, e, w, sleeve); end = V2.Lerp(e, h, Math.Min(1f, s - 1f)); Capsule(e, end, w, sleeve); }
                else { end = V2.Lerp(a, e, s); Capsule(a, end, w * 1.12f, sleeve); }
                // cuff band at the sleeve end
                V2 dir = (s >= 1f ? h - e : e - a);
                float dl = dir.Length;
                if (dl > 0.01f)
                {
                    V2 u = dir / dl;
                    V2 c0 = end - u * U(0.012f), c1 = end - u * U(0.034f);
                    Capsule(c0, c1, w * 1.18f + 2 * _ol, _line);
                    Capsule(c0, c1, w * 1.18f, o.Cuff.Fade(_alpha));
                }
                // hand
                float r = U(0.044f);
                _p.Circle(h, r + _ol, _line);
                _p.Circle(h, r, skin);
                if (nails) _p.Circle(h + new V2(Facing * r * 0.35f, -r * 0.2f), r * 0.42f, Palette.Nail.Fade(_alpha));
            }

            public void Leg(V2 hip, V2 knee, V2 foot, ArtAtlas.OutfitColors o)
            {
                V2 a = S(hip), k = S(knee), f = S(foot);
                float w = U(0.08f);
                Capsule(a, k, w + 2 * _ol, _line);
                Capsule(k, f, w + 2 * _ol, _line);
                Rgba legs = o.Legs.Fade(_alpha);
                Capsule(a, k, w, legs);
                Capsule(k, f, w, legs);
                if (o.Sock.HasValue)
                {
                    V2 s0 = V2.Lerp(f, k, 0.12f), s1 = V2.Lerp(f, k, 0.34f);
                    Capsule(s0, s1, w + 2 * _ol, _line);
                    Capsule(s0, s1, w, o.Sock.Value.Fade(_alpha));
                }
                // shoe: a rounded blob around the ankle, toe slightly toward the facing side
                float sw = U(0.13f), sh = U(0.075f);
                V2 c = f + new V2(Facing * U(0.012f), -U(0.005f));
                _p.Box(c, sw + 2 * _ol, sh + 2 * _ol, (sh + 2 * _ol) * 0.5f, 0, _line);
                _p.Box(c, sw, sh, sh * 0.5f, 0, o.Shoe.Fade(_alpha));
                _p.Box(c + new V2(0, sh * 0.32f), sw * 0.92f, sh * 0.32f, sh * 0.16f, 0, o.Sole.Fade(_alpha));
            }
        }
    }
}
