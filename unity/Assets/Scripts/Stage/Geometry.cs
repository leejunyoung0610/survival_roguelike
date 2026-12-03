using System;
using System.Collections.Generic;

// Engine-free 2D drawing vocabulary. The Unity view paints with IMGUI (ImguiPainter); the simulator paints SVG
// snapshots (SvgPainter) so the same figure code can be reviewed without the editor.
// All painter coordinates are screen space: x right, y DOWN, in "virtual pixels".
namespace LoveSurvival.Stage
{
    public struct V2
    {
        public float X, Y;
        public V2(float x, float y) { X = x; Y = y; }

        public static V2 operator +(V2 a, V2 b) { return new V2(a.X + b.X, a.Y + b.Y); }
        public static V2 operator -(V2 a, V2 b) { return new V2(a.X - b.X, a.Y - b.Y); }
        public static V2 operator -(V2 a) { return new V2(-a.X, -a.Y); }
        public static V2 operator *(V2 a, float s) { return new V2(a.X * s, a.Y * s); }
        public static V2 operator *(float s, V2 a) { return new V2(a.X * s, a.Y * s); }
        public static V2 operator /(V2 a, float s) { return new V2(a.X / s, a.Y / s); }

        public float Length { get { return (float)Math.Sqrt(X * X + Y * Y); } }
        public static V2 Lerp(V2 a, V2 b, float t) { return new V2(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t); }

        /// <summary>Unit vector at angle (degrees, 0 = +x, counter-clockwise in a y-up frame).</summary>
        public static V2 Polar(float deg, float len)
        {
            double r = deg * Math.PI / 180.0;
            return new V2((float)(Math.Cos(r) * len), (float)(Math.Sin(r) * len));
        }

        public V2 Rotate(float deg)
        {
            double r = deg * Math.PI / 180.0;
            float c = (float)Math.Cos(r), s = (float)Math.Sin(r);
            return new V2(X * c - Y * s, X * s + Y * c);
        }

        public override string ToString() { return "(" + X.ToString("0.##") + "," + Y.ToString("0.##") + ")"; }
    }

    public struct Rgba
    {
        public float R, G, B, A;
        public Rgba(float r, float g, float b, float a = 1f) { R = r; G = g; B = b; A = a; }

        public static Rgba Hex(string hex)
        {
            if (hex.StartsWith("#")) hex = hex.Substring(1);
            int v = Convert.ToInt32(hex.Substring(0, 6), 16);
            float a = hex.Length >= 8 ? Convert.ToInt32(hex.Substring(6, 2), 16) / 255f : 1f;
            return new Rgba(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, a);
        }

        public Rgba WithAlpha(float a) { return new Rgba(R, G, B, a); }
        public Rgba Fade(float k) { return new Rgba(R, G, B, A * k); }

        public static readonly Rgba White = new Rgba(1, 1, 1, 1);

        public static Rgba Lerp(Rgba a, Rgba b, float t)
        {
            return new Rgba(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);
        }

        public Rgba Lighter(float t) { return Lerp(this, new Rgba(1, 1, 1, A), t); }
        public Rgba Darker(float t) { return Lerp(this, new Rgba(0, 0, 0, A), t); }

        public string ToHex()
        {
            int r = Clamp255(R), g = Clamp255(G), b = Clamp255(B);
            return "#" + r.ToString("x2") + g.ToString("x2") + b.ToString("x2");
        }

        static int Clamp255(float f) { int v = (int)Math.Round(f * 255); return v < 0 ? 0 : v > 255 ? 255 : v; }
    }

    /// <summary>Axis-aligned screen rectangle.</summary>
    public struct RectF
    {
        public float X, Y, W, H;
        public RectF(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public float Right { get { return X + W; } }
        public float Bottom { get { return Y + H; } }
    }

    /// <summary>One sprite from the art manifest: canvas size and pivot in art pixels (see tools/art/build_art.py).</summary>
    public sealed class SpriteInfo
    {
        public string Id;
        /// <summary>Resources folder the PNG lives in: "Art" (placeholder, public) or "ArtPrivate" (real art, private repo).</summary>
        public string Folder = "Art";
        public float W, H, Px, Py;
        /// <summary>Authored in white/grey to be multiplied by a runtime color (hair).</summary>
        public bool Tint;
        /// <summary>Backgrounds: floor line as a fraction of the image height (0 = top).</summary>
        public float Ground;
    }

    /// <summary>
    /// Minimal immediate-mode painter: a few vector primitives (limbs, UI-ish shapes) plus sprites.
    /// Implementations: ImguiPainter (Unity), SvgPainter (simulator snapshots), test doubles.
    /// </summary>
    public interface IPainter
    {
        /// <summary>
        /// Draw a sprite with its pivot at <paramref name="pivot"/>. sx/sy = screen px per art px (negative sx mirrors),
        /// angle = degrees clockwise on screen, applied around the pivot. Tint multiplies the sprite color (alpha = opacity).
        /// </summary>
        void Image(SpriteInfo sprite, V2 pivot, float sx, float sy, float angleDeg, Rgba tint);

        /// <summary>Draw the sub-rectangle (u0,v0)–(u1,v1) of a sprite (normalized, v down) into an axis-aligned screen rect.</summary>
        void ImageRect(SpriteInfo sprite, float x, float y, float w, float h, float u0, float v0, float u1, float v1, Rgba tint);

        /// <summary>Stroke with round caps.</summary>
        void Line(V2 a, V2 b, float width, Rgba color);
        void Circle(V2 center, float radius, Rgba color);
        void Ring(V2 center, float radius, float width, Rgba color);
        /// <summary>Filled rounded rectangle centered at <paramref name="center"/>, rotated (degrees, clockwise on screen).</summary>
        void Box(V2 center, float width, float height, float radius, float angleDeg, Rgba color);
        void Text(V2 center, string text, float size, Rgba color);
    }

    /// <summary>Shapes built from the primitives.</summary>
    public static class Draw
    {
        public static void Polyline(IPainter p, IList<V2> pts, float width, Rgba color)
        {
            for (int i = 0; i + 1 < pts.Count; i++) p.Line(pts[i], pts[i + 1], width, color);
        }

        /// <summary>Arc in screen space. Angles in degrees, 0 = right, 90 = DOWN (screen), sweeping from a0 to a1.</summary>
        public static void Arc(IPainter p, V2 c, float r, float a0, float a1, float width, Rgba color, int segments = 10)
        {
            V2 prev = c + V2.Polar(a0, r);
            for (int i = 1; i <= segments; i++)
            {
                float a = a0 + (a1 - a0) * i / segments;
                V2 cur = c + V2.Polar(a, r);
                p.Line(prev, cur, width, color);
                prev = cur;
            }
        }

        /// <summary>Heart centered at c, s ≈ half width.</summary>
        public static void Heart(IPainter p, V2 c, float s, Rgba color)
        {
            p.Circle(c + new V2(-s * 0.48f, -s * 0.15f), s * 0.55f, color);
            p.Circle(c + new V2(s * 0.48f, -s * 0.15f), s * 0.55f, color);
            p.Box(c + new V2(0, s * 0.32f), s * 1.12f, s * 1.12f, s * 0.12f, 45f, color);
        }

        public static void CrackedHeart(IPainter p, V2 c, float s, Rgba color, Rgba crack)
        {
            Heart(p, c, s, color);
            var pts = new[] { c + new V2(0, -s * 0.55f), c + new V2(-s * 0.2f, -s * 0.1f), c + new V2(s * 0.15f, s * 0.25f), c + new V2(-s * 0.05f, s * 0.8f) };
            Polyline(p, pts, s * 0.16f, crack);
        }

        /// <summary>Four-point twinkle.</summary>
        public static void Sparkle(IPainter p, V2 c, float s, Rgba color)
        {
            p.Box(c, s * 0.28f, s * 2f, s * 0.14f, 0, color);
            p.Box(c, s * 2f, s * 0.28f, s * 0.14f, 0, color);
            p.Box(c, s * 0.2f, s * 1.1f, s * 0.1f, 45, color);
            p.Box(c, s * 0.2f, s * 1.1f, s * 0.1f, -45, color);
        }

        /// <summary>Tear/sweat drop pointing up.</summary>
        public static void Drop(IPainter p, V2 c, float s, Rgba color)
        {
            p.Circle(c, s, color);
            p.Box(c + new V2(0, -s * 0.75f), s * 1.05f, s * 1.05f, s * 0.15f, 45, color);
        }

        public static void AngerMark(IPainter p, V2 c, float s, Rgba color)
        {
            float w = s * 0.32f;
            Arc(p, c + new V2(-s * 0.5f, -s * 0.5f), s * 0.45f, 0, 90, w, color, 4);
            Arc(p, c + new V2(s * 0.5f, -s * 0.5f), s * 0.45f, 90, 180, w, color, 4);
            Arc(p, c + new V2(s * 0.5f, s * 0.5f), s * 0.45f, 180, 270, w, color, 4);
            Arc(p, c + new V2(-s * 0.5f, s * 0.5f), s * 0.45f, 270, 360, w, color, 4);
        }

        /// <summary>
        /// Unrotated sprite at uniform scale <paramref name="k"/> (screen px per art px), clipped to a rectangle by
        /// drawing only the visible part of the texture (no clip stack needed, works in IMGUI and SVG alike).
        /// </summary>
        public static void ImageClipped(IPainter p, SpriteInfo s, V2 pivot, float k, RectF clip, Rgba tint, float stretchY = 1f)
        {
            if (s == null) return;
            float rw = s.W * k, rh = s.H * k * stretchY;
            float rx = pivot.X - s.Px * k, ry = pivot.Y - s.Py * k * stretchY;
            float x0 = Math.Max(rx, clip.X), y0 = Math.Max(ry, clip.Y);
            float x1 = Math.Min(rx + rw, clip.Right), y1 = Math.Min(ry + rh, clip.Bottom);
            if (x1 - x0 < 0.5f || y1 - y0 < 0.5f) return;
            p.ImageRect(s, x0, y0, x1 - x0, y1 - y0, (x0 - rx) / rw, (y0 - ry) / rh, (x1 - rx) / rw, (y1 - ry) / rh, tint);
        }

        /// <summary>A pen stroke that thins toward its end (w0 → w1): a few overlapping round-capped segments.</summary>
        public static void Taper(IPainter p, V2 a, V2 b, float w0, float w1, Rgba c, int steps = 4)
        {
            V2 prev = a;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                V2 cur = V2.Lerp(a, b, t);
                p.Line(prev, cur, Lerp(w0, w1, t - 0.5f / steps), c);
                prev = cur;
            }
        }

        public static float Clamp01(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        public static float Smooth(float t) { t = Clamp01(t); return t * t * (3 - 2 * t); }
    }
}
