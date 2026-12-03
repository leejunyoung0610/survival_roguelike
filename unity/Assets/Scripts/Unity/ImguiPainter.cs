using System.Collections.Generic;
using LoveSurvival.Stage;
using UnityEngine;

namespace LoveSurvival.UnityView
{
    /// <summary>
    /// IPainter on top of IMGUI: rounded/rotated GUI.DrawTexture quads for vector bits (limbs, shoes, hands) and
    /// textured quads for sprites (Resources/Art/&lt;id&gt;.png). No materials, shaders or scene objects, so it
    /// works in any render pipeline and any scene.
    /// Call only during EventType.Repaint, outside GUILayout areas/scroll views (absolute coordinates).
    /// </summary>
    public sealed class ImguiPainter : IPainter
    {
        Matrix4x4 _base;
        GUIStyle _text;
        readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>();
        readonly HashSet<string> _missing = new HashSet<string>();

        /// <summary>Optional font for stage text (zzz, "!") — the UI font.</summary>
        public Font Font;

        public void Begin()
        {
            _base = GUI.matrix;
            if (_text == null)
            {
                _text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow };
                if (Font != null) _text.font = Font;
            }
        }

        public void End()
        {
            GUI.matrix = _base;
        }

        static Color C(Rgba c) { return new Color(c.R, c.G, c.B, c.A); }

        /// <summary>Resources/&lt;folder&gt;/&lt;id&gt; — "Art" (placeholder, public) or "ArtPrivate" (git-ignored).</summary>
        Texture2D Tex(SpriteInfo s)
        {
            string path = (s.Folder ?? "Art") + "/" + s.Id;
            Texture2D t;
            if (_textures.TryGetValue(path, out t)) return t;
            t = Resources.Load<Texture2D>(path);
            if (t == null && _missing.Add(path)) Debug.LogWarning("[Stage] missing sprite texture " + path);
            if (t != null) t.wrapMode = TextureWrapMode.Clamp;
            _textures[path] = t;
            return t;
        }

        public void Line(V2 a, V2 b, float width, Rgba color)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float len = Mathf.Sqrt(dx * dx + dy * dy);
            if (len < 0.01f)
            {
                Circle(a, width * 0.5f, color);
                return;
            }
            float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            var mid = new Vector3((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f, 0f);
            GUI.matrix = _base * Matrix4x4.TRS(mid, Quaternion.Euler(0, 0, angle), Vector3.one);
            GUI.DrawTexture(new Rect(-len * 0.5f - width * 0.5f, -width * 0.5f, len + width, width), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0f, C(color), 0f, width * 0.5f);
            GUI.matrix = _base;
        }

        public void Circle(V2 c, float r, Rgba color)
        {
            GUI.DrawTexture(new Rect(c.X - r, c.Y - r, r * 2f, r * 2f), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, C(color), 0f, r);
        }

        public void Ring(V2 c, float r, float width, Rgba color)
        {
            GUI.DrawTexture(new Rect(c.X - r, c.Y - r, r * 2f, r * 2f), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, C(color), width, r);
        }

        public void Box(V2 c, float w, float h, float radius, float angleDeg, Rgba color)
        {
            float rad = Mathf.Min(radius, Mathf.Min(w, h) * 0.5f);
            if (Mathf.Abs(angleDeg) < 0.01f)
            {
                GUI.DrawTexture(new Rect(c.X - w * 0.5f, c.Y - h * 0.5f, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, C(color), 0f, rad);
                return;
            }
            GUI.matrix = _base * Matrix4x4.TRS(new Vector3(c.X, c.Y, 0f), Quaternion.Euler(0, 0, angleDeg), Vector3.one);
            GUI.DrawTexture(new Rect(-w * 0.5f, -h * 0.5f, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, C(color), 0f, rad);
            GUI.matrix = _base;
        }

        public void Text(V2 c, string text, float size, Rgba color)
        {
            _text.fontSize = Mathf.Max(6, Mathf.RoundToInt(size));
            var old = GUI.color;
            GUI.color = C(color);
            GUI.Label(new Rect(c.X - size * 2f, c.Y - size, size * 4f, size * 2f), text, _text);
            GUI.color = old;
        }

        public void Image(SpriteInfo s, V2 pivot, float sx, float sy, float angleDeg, Rgba tint)
        {
            if (s == null || tint.A <= 0.001f) return;
            var tex = Tex(s);
            if (tex == null) return;
            // Art pixels → screen: translate to the pivot, rotate, scale (negative sx mirrors), then draw the canvas
            // offset so the pivot lands on the origin.
            GUI.matrix = _base * Matrix4x4.TRS(new Vector3(pivot.X, pivot.Y, 0f), Quaternion.Euler(0, 0, angleDeg), new Vector3(sx, sy, 1f));
            GUI.DrawTexture(new Rect(-s.Px, -s.Py, s.W, s.H), tex, ScaleMode.StretchToFill, true, 0f, C(tint), 0f, 0f);
            GUI.matrix = _base;
        }

        public void ImageRect(SpriteInfo s, float x, float y, float w, float h, float u0, float v0, float u1, float v1, Rgba tint)
        {
            if (s == null) return;
            var tex = Tex(s);
            if (tex == null) return;
            var old = GUI.color;
            GUI.color = C(tint);
            // Unity texture coordinates start at the bottom-left.
            GUI.DrawTextureWithTexCoords(new Rect(x, y, w, h), tex, new Rect(u0, 1f - v1, u1 - u0, v1 - v0), true);
            GUI.color = old;
        }
    }
}
