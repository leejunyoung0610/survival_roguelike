using UnityEngine;

namespace LoveSurvival.UnityView
{
    /// <summary>
    /// The IMGUI look: Korean UI fonts (Pretendard for text, Jua for the logo — both SIL OFL, Resources/Fonts) and
    /// soft rounded pastel surfaces generated at runtime (no texture assets to import). One place to restyle.
    /// </summary>
    public sealed class UiSkin
    {
        // ---------------------------------------------------------------- palette
        public static readonly Color Page = Hex("#FFF6EF");
        public static readonly Color Outside = Hex("#F1E2D8");
        public static readonly Color Ink = Hex("#4A3230");
        public static readonly Color Muted = Hex("#9A817A");
        public static readonly Color Pink = Hex("#FF8FAB");
        public static readonly Color PinkDark = Hex("#E8728F");
        public static readonly Color PinkSoft = Hex("#FFE3EA");
        public static readonly Color Line = Hex("#F0D4CB");
        public static readonly Color Track = Hex("#F3E6DF");

        public static readonly Color Affection = Hex("#FF7C9C");
        public static readonly Color Stress = Hex("#FFA25C");
        public static readonly Color Stamina = Hex("#6CC3A0");
        public static readonly Color Looks = Hex("#7FA7F0");

        public Font Text, TextBold, Display;
        public GUIStyle Logo, Title, Body, Small, Button, Primary, Choice, Bubble, BubbleSide, Chip, Tag, Tab, TabOn, Frame, Card, Money;

        public static Color Hex(string hex)
        {
            Color c;
            ColorUtility.TryParseHtmlString(hex, out c);
            return c;
        }

        public static UiSkin Build()
        {
            var k = new UiSkin();
            k.Text = Resources.Load<Font>("Fonts/Pretendard-Regular");
            k.TextBold = Resources.Load<Font>("Fonts/Pretendard-Bold") ?? k.Text;
            k.Display = Resources.Load<Font>("Fonts/Jua-Regular") ?? k.TextBold;
            if (k.Text == null) Debug.LogWarning("[UiSkin] Resources/Fonts/Pretendard-Regular missing; using the default font.");

            var white = Rounded(Color.white, Line, 18, 2f);
            var whiteHover = Rounded(Hex("#FFF7F9"), Hex("#F5C2CF"), 18, 2f);
            var whiteDown = Rounded(PinkSoft, Hex("#F2A9BB"), 18, 2f);
            var pink = Rounded(Pink, PinkDark, 18, 2f);
            var pinkHover = Rounded(Hex("#FF9DB6"), PinkDark, 18, 2f);
            var pinkDown = Rounded(Hex("#F27A98"), Hex("#D9607E"), 18, 2f);

            // Jua is only for fixed text (the logo): its subset has no '·', '→', '…', which titles built from strings use.
            k.Title = Label(k.TextBold, 22, Ink);
            k.Logo = Label(k.Display, 40, Ink);
            k.Body = Label(k.Text, 17, Ink);
            k.Body.richText = true;
            k.Small = Label(k.Text, 13, Muted);
            k.Small.richText = true;
            k.Money = Label(k.TextBold, 16, Ink);
            k.Money.alignment = TextAnchor.MiddleRight;
            k.Tag = Label(k.Text, 12, Muted);
            k.Tag.alignment = TextAnchor.MiddleRight;

            k.Button = Btn(k.TextBold, 16, Ink, white, whiteHover, whiteDown, new RectOffset(12, 12, 9, 9));
            k.Button.alignment = TextAnchor.MiddleCenter;
            k.Primary = Btn(k.TextBold, 17, Color.white, pink, pinkHover, pinkDown, new RectOffset(12, 12, 10, 10));
            k.Primary.alignment = TextAnchor.MiddleCenter;
            k.Choice = Btn(k.Text, 17, Ink, white, whiteHover, whiteDown, new RectOffset(16, 16, 13, 13));
            k.Choice.alignment = TextAnchor.MiddleLeft;
            k.Choice.richText = true;
            k.Button.richText = true;
            k.Tab = Btn(k.TextBold, 15, Muted, Rounded(Color.white, Line, 16, 2f), whiteHover, whiteDown, new RectOffset(6, 6, 8, 8));
            k.Tab.alignment = TextAnchor.MiddleCenter;
            k.TabOn = Btn(k.TextBold, 15, Color.white, pink, pinkHover, pinkDown, new RectOffset(6, 6, 8, 8));
            k.TabOn.alignment = TextAnchor.MiddleCenter;
            // Toggles (log tab) show their "on" state with the pink fill.
            k.Button.onNormal.background = pink; k.Button.onNormal.textColor = Color.white;
            k.Button.onHover.background = pinkHover; k.Button.onHover.textColor = Color.white;
            k.Button.onActive.background = pinkDown; k.Button.onActive.textColor = Color.white;

            k.Bubble = Box(k.Text, 18, Ink, Rounded(Color.white, Hex("#F5BFCD"), 22, 2.5f), new RectOffset(18, 18, 16, 16));
            k.BubbleSide = Box(k.Text, 17, Ink, Rounded(Hex("#F4F1FA"), Hex("#D8D0EA"), 22, 2f), new RectOffset(18, 18, 14, 14));
            k.Chip = Box(k.TextBold, 13, Color.white, Rounded(Pink, Pink, 12, 0f), new RectOffset(10, 10, 4, 4));
            k.Chip.stretchWidth = false;
            k.Card = Box(k.Text, 15, Ink, Rounded(Color.white, Line, 20, 2f), new RectOffset(12, 12, 10, 8));

            k.Frame = new GUIStyle { border = new RectOffset(22, 22, 22, 22) };
            k.Frame.normal.background = FrameMask(Page, Line, 20, 2.5f);
            return k;
        }

        static GUIStyle Label(Font f, int size, Color c)
        {
            var s = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true };
            if (f != null) s.font = f;
            s.normal.textColor = c;
            return s;
        }

        static GUIStyle Btn(Font f, int size, Color text, Texture2D normal, Texture2D hover, Texture2D down, RectOffset pad)
        {
            var s = new GUIStyle(GUI.skin.button) { fontSize = size, wordWrap = true, padding = pad, border = new RectOffset(20, 20, 20, 20), margin = new RectOffset(2, 2, 4, 4) };
            if (f != null) s.font = f;
            s.normal.background = normal; s.normal.textColor = text;
            s.hover.background = hover; s.hover.textColor = text;
            s.active.background = down; s.active.textColor = text;
            s.focused.background = normal; s.focused.textColor = text;
            return s;
        }

        static GUIStyle Box(Font f, int size, Color text, Texture2D bg, RectOffset pad)
        {
            var s = new GUIStyle(GUI.skin.box) { fontSize = size, wordWrap = true, richText = true, alignment = TextAnchor.UpperLeft, padding = pad, border = new RectOffset(24, 24, 24, 24) };
            if (f != null) s.font = f;
            s.normal.background = bg; s.normal.textColor = text;
            return s;
        }

        // ---------------------------------------------------------------- drawing helpers

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>Rounded progress bar (stat gauges).</summary>
        public static void Bar(Rect r, float value01, Color c)
        {
            float rad = r.height * 0.5f;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Track, 0f, rad);
            float w = Mathf.Max(r.height, r.width * Mathf.Clamp01(value01));
            if (value01 > 0.001f) GUI.DrawTexture(new Rect(r.x, r.y, w, r.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, rad);
        }

        // ---------------------------------------------------------------- generated textures

        /// <summary>Anti-aliased rounded rectangle (9-sliced by the style border).</summary>
        static Texture2D Rounded(Color fill, Color border, int radius, float borderWidth)
        {
            int size = radius * 2 + 8;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            var px = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedSdf(x + 0.5f - half, y + 0.5f - half, half - 1f, half - 1f, radius);
                    float a = Mathf.Clamp01(0.5f - d);
                    float inner = Mathf.Clamp01(0.5f - (d + borderWidth));
                    var c = Color.Lerp(border, fill, inner);
                    c.a *= a;
                    px[y * size + x] = c;
                }
            }
            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>Page-colored corners, a thin border, transparent middle: laid over the stage to round its corners.</summary>
        static Texture2D FrameMask(Color outside, Color border, int radius, float borderWidth)
        {
            int size = radius * 2 + 8;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            var px = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedSdf(x + 0.5f - half, y + 0.5f - half, half, half, radius);
                    float outsideA = Mathf.Clamp01(d + 0.5f);                    // 1 outside the shape
                    float ring = Mathf.Clamp01(0.5f - Mathf.Abs(d + borderWidth * 0.5f) + borderWidth * 0.5f);
                    var c = Color.Lerp(new Color(border.r, border.g, border.b, ring), outside, outsideA);
                    px[y * size + x] = c;
                }
            }
            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        static float RoundedSdf(float px, float py, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(px) - hx + r, qy = Mathf.Abs(py) - hy + r;
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }
    }
}
