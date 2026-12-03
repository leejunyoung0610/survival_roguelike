using LoveSurvival.Stage;
using UnityEngine;

namespace LoveSurvival.UnityView
{
    /// <summary>
    /// IPainter on top of IMGUI: rounded/rotated GUI.DrawTexture quads give antialiased strokes, circles and boxes
    /// with no materials, shaders or scene objects, so it works in any render pipeline and any scene.
    /// Call only during EventType.Repaint, outside GUILayout areas/scroll views (absolute coordinates).
    /// </summary>
    public sealed class ImguiPainter : IPainter
    {
        Matrix4x4 _base;
        GUIStyle _text;

        public void Begin()
        {
            _base = GUI.matrix;
            if (_text == null)
            {
                _text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow };
            }
        }

        public void End()
        {
            GUI.matrix = _base;
        }

        static Color C(Rgba c) { return new Color(c.R, c.G, c.B, c.A); }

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
    }
}
