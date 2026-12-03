using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LoveSurvival.Stage;

namespace LoveSurvival.Sim
{
    /// <summary>
    /// Paints the stage to SVG so the stage code can be reviewed without Unity (rsvg-convert → PNG).
    /// Sprites are the same PNGs Unity loads (embedded once in &lt;defs&gt;); tint is a multiply color matrix,
    /// matching GUI.DrawTexture's color multiply.
    /// </summary>
    public sealed class SvgPainter : IPainter
    {
        readonly StringBuilder _sb = new StringBuilder();
        readonly StringBuilder _defs = new StringBuilder();
        readonly HashSet<string> _defined = new HashSet<string>();
        readonly HashSet<string> _filters = new HashSet<string>();
        readonly string _artRoot;   // unity/Assets/Resources — sprites live in <root>/<SpriteInfo.Folder>/<id>.png
        int _clip;

        public SvgPainter(float width, float height, string background = "#FFFFFF", string artRoot = null)
        {
            _artRoot = artRoot;
            _sb.Append("<rect width=\"100%\" height=\"100%\" fill=\"").Append(background).Append("\"/>\n");
            Width = width; Height = height;
        }

        public float Width { get; }
        public float Height { get; }

        static string F(float v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        static string Fill(Rgba c) { return "fill=\"" + c.ToHex() + "\" fill-opacity=\"" + F(c.A) + "\""; }

        public void Line(V2 a, V2 b, float width, Rgba c)
        {
            _sb.Append("<line x1=\"").Append(F(a.X)).Append("\" y1=\"").Append(F(a.Y)).Append("\" x2=\"").Append(F(b.X)).Append("\" y2=\"").Append(F(b.Y))
               .Append("\" stroke=\"").Append(c.ToHex()).Append("\" stroke-opacity=\"").Append(F(c.A)).Append("\" stroke-width=\"").Append(F(width))
               .Append("\" stroke-linecap=\"round\"/>\n");
        }

        public void Circle(V2 c, float r, Rgba col)
        {
            _sb.Append("<circle cx=\"").Append(F(c.X)).Append("\" cy=\"").Append(F(c.Y)).Append("\" r=\"").Append(F(r)).Append("\" ").Append(Fill(col)).Append("/>\n");
        }

        public void Ring(V2 c, float r, float width, Rgba col)
        {
            // IMGUI draws the border inside the radius; match that.
            float rr = r - width / 2f;
            _sb.Append("<circle cx=\"").Append(F(c.X)).Append("\" cy=\"").Append(F(c.Y)).Append("\" r=\"").Append(F(rr)).Append("\" fill=\"none\" stroke=\"")
               .Append(col.ToHex()).Append("\" stroke-opacity=\"").Append(F(col.A)).Append("\" stroke-width=\"").Append(F(width)).Append("\"/>\n");
        }

        public void Box(V2 c, float w, float h, float radius, float angle, Rgba col)
        {
            _sb.Append("<rect x=\"").Append(F(-w / 2)).Append("\" y=\"").Append(F(-h / 2)).Append("\" width=\"").Append(F(w)).Append("\" height=\"").Append(F(h))
               .Append("\" rx=\"").Append(F(radius)).Append("\" transform=\"translate(").Append(F(c.X)).Append(' ').Append(F(c.Y)).Append(") rotate(").Append(F(angle))
               .Append(")\" ").Append(Fill(col)).Append("/>\n");
        }

        public void Text(V2 c, string text, float size, Rgba col)
        {
            _sb.Append("<text x=\"").Append(F(c.X)).Append("\" y=\"").Append(F(c.Y)).Append("\" font-size=\"").Append(F(size))
               .Append("\" font-family=\"Pretendard, sans-serif\" font-weight=\"600\" text-anchor=\"middle\" dominant-baseline=\"middle\" ").Append(Fill(col)).Append('>')
               .Append(System.Security.SecurityElement.Escape(text)).Append("</text>\n");
        }

        bool Define(SpriteInfo s)
        {
            if (_defined.Contains(s.Id)) return true;
            if (_artRoot == null) return false;
            string png = Path.Combine(_artRoot, s.Folder ?? "Art", s.Id + ".png");
            if (!File.Exists(png)) return false;
            string b64 = Convert.ToBase64String(File.ReadAllBytes(png));
            _defs.Append("<image id=\"s_").Append(s.Id).Append("\" x=\"").Append(F(-s.Px)).Append("\" y=\"").Append(F(-s.Py))
                 .Append("\" width=\"").Append(F(s.W)).Append("\" height=\"").Append(F(s.H)).Append("\" href=\"data:image/png;base64,").Append(b64).Append("\"/>\n");
            _defined.Add(s.Id);
            return true;
        }

        string Filter(Rgba tint)
        {
            if (Math.Abs(tint.R - 1) < 0.002f && Math.Abs(tint.G - 1) < 0.002f && Math.Abs(tint.B - 1) < 0.002f) return null;
            string id = "t" + tint.ToHex().Substring(1);
            if (_filters.Add(id))
            {
                _defs.Append("<filter id=\"").Append(id).Append("\" color-interpolation-filters=\"sRGB\"><feColorMatrix type=\"matrix\" values=\"")
                     .Append(F(tint.R)).Append(" 0 0 0 0 0 ").Append(F(tint.G)).Append(" 0 0 0 0 0 ").Append(F(tint.B)).Append(" 0 0 0 0 0 1 0\"/></filter>\n");
            }
            return id;
        }

        public void Image(SpriteInfo s, V2 pivot, float sx, float sy, float angle, Rgba tint)
        {
            if (s == null || tint.A <= 0.001f || !Define(s)) return;
            string f = Filter(tint);
            _sb.Append("<use href=\"#s_").Append(s.Id).Append("\" transform=\"translate(").Append(F(pivot.X)).Append(' ').Append(F(pivot.Y))
               .Append(") rotate(").Append(F(angle)).Append(") scale(").Append(sx.ToString("0.####", CultureInfo.InvariantCulture)).Append(' ')
               .Append(sy.ToString("0.####", CultureInfo.InvariantCulture)).Append(")\"");
            if (tint.A < 0.999f) _sb.Append(" opacity=\"").Append(F(tint.A)).Append('"');
            if (f != null) _sb.Append(" filter=\"url(#").Append(f).Append(")\"");
            _sb.Append("/>\n");
        }

        public void ImageRect(SpriteInfo s, float x, float y, float w, float h, float u0, float v0, float u1, float v1, Rgba tint)
        {
            if (s == null || tint.A <= 0.001f || !Define(s)) return;
            string f = Filter(tint);
            // Clip to the target rect and place the whole image so that (u0,v0)-(u1,v1) fills it.
            float sx = w / ((u1 - u0) * s.W), sy = h / ((v1 - v0) * s.H);
            float ix = x - u0 * s.W * sx, iy = y - v0 * s.H * sy;
            string cid = "c" + (_clip++);
            _defs.Append("<clipPath id=\"").Append(cid).Append("\"><rect x=\"").Append(F(x)).Append("\" y=\"").Append(F(y)).Append("\" width=\"").Append(F(w))
                 .Append("\" height=\"").Append(F(h)).Append("\"/></clipPath>\n");
            _sb.Append("<g clip-path=\"url(#").Append(cid).Append(")\"><use href=\"#s_").Append(s.Id).Append("\" transform=\"translate(")
               .Append(F(ix + s.Px * sx)).Append(' ').Append(F(iy + s.Py * sy)).Append(") scale(").Append(sx.ToString("0.####", CultureInfo.InvariantCulture))
               .Append(' ').Append(sy.ToString("0.####", CultureInfo.InvariantCulture)).Append(")\"");
            if (tint.A < 0.999f) _sb.Append(" opacity=\"").Append(F(tint.A)).Append('"');
            if (f != null) _sb.Append(" filter=\"url(#").Append(f).Append(")\"");
            _sb.Append("/></g>\n");
        }

        public string Finish()
        {
            var doc = new StringBuilder();
            doc.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"").Append(F(Width)).Append("\" height=\"").Append(F(Height))
               .Append("\" viewBox=\"0 0 ").Append(F(Width)).Append(' ').Append(F(Height)).Append("\">\n");
            doc.Append("<defs>\n").Append(_defs).Append("</defs>\n");
            doc.Append(_sb);
            doc.Append("</svg>\n");
            return doc.ToString();
        }
    }
}
