using System.Globalization;
using System.Text;
using LoveSurvival.Stage;

namespace LoveSurvival.Sim
{
    /// <summary>Paints the stage to SVG so figure code can be reviewed without Unity (rsvg-convert → PNG).</summary>
    public sealed class SvgPainter : IPainter
    {
        readonly StringBuilder _sb = new StringBuilder();
        readonly float _w, _h;

        public SvgPainter(float width, float height, string background = "#FFFFFF")
        {
            _w = width; _h = height;
            _sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(F(width)).Append("\" height=\"").Append(F(height))
               .Append("\" viewBox=\"0 0 ").Append(F(width)).Append(' ').Append(F(height)).Append("\">\n");
            _sb.Append("<rect width=\"100%\" height=\"100%\" fill=\"").Append(background).Append("\"/>\n");
        }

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
               .Append("\" font-family=\"sans-serif\" font-weight=\"bold\" text-anchor=\"middle\" dominant-baseline=\"middle\" ").Append(Fill(col)).Append('>')
               .Append(System.Security.SecurityElement.Escape(text)).Append("</text>\n");
        }

        public string Finish()
        {
            return _sb.ToString() + "</svg>\n";
        }
    }
}
