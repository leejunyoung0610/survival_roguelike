using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using LoveSurvival.Stage;

namespace LoveSurvival.Sim
{
    /// <summary>Renders figure contact sheets to SVG + PNG for visual review without Unity.</summary>
    public static class Snapshots
    {
        sealed class Cell
        {
            public string Label;
            public Action<IPainter, RectF> Paint;
        }

        const float CellW = 170, CellH = 215;

        static FigureLook Hero(string hair = "basic", bool cap = true, float build = 0.3f)
        {
            return new FigureLook { Her = false, Hair = hair, Cap = cap, Build = build, HairColor = Palette.HeroHair };
        }

        static FigureLook Her(string hair, string color, string style, string acc = "none", string changed = null, bool hint = false, string preset = null)
        {
            return new FigureLook { Her = true, Hair = hair, HairColor = Art.Atlas.HairColor(color), Style = style, Accessory = acc, Changed = changed, Hint = hint, Preset = preset };
        }

        static Cell C(string label, Pose pose, FigureLook look, Face face, Prop prop = Prop.None, int facing = 1, float t = 0.4f, float build = 0.3f)
        {
            if (look.Her)
            {
                string act = face.Eyes == Eyes.Angry ? "angry" : face.Mouth == Mouth.Pout ? "pout" : "";
                return new Cell
                {
                    Label = label,
                    Paint = (p, r) =>
                    {
                        var card = new RectF(r.X + 6, r.Y + 6, r.W - 12, r.H - 40);
                        p.Box(new V2(card.X + card.W / 2, card.Y + card.H / 2), card.W, card.H, 8, 0, Rgba.Hex("#F3E6DA"));
                        HerCard.Paint(p, Art.Atlas, card, look, face, act, t, 1f, 0.5f);
                    }
                };
            }
            return new Cell
            {
                Label = label,
                Paint = (p, r) =>
                {
                    var ground = new V2(r.X + r.W * 0.5f, r.Y + r.H - 34);
                    p.Line(new V2(r.X + 18, ground.Y), new V2(r.Right - 18, ground.Y), 1.5f, Rgba.Hex("#CFC6B8"));
                    float s = (r.H - 50) / Rig.StandingHeight;
                    var j = Rig.Solve(pose, look.Build);
                    StickHero.Paint(p, Art.Atlas, j, ground, s, facing, look, face, prop, t);
                }
            };
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var cells = new List<Cell>
            {
                // Hero
                C("hero idle", Poses.Idle(0.4f, 0), Hero(), Face.Make(Eyes.Dot, Mouth.Smile)),
                C("cheer", Poses.Cheer(0.17f), Hero(), Face.Make(Eyes.Happy, Mouth.BigSmile)),
                C("slump", Poses.Slump(0), Hero(), new Face { Eyes = Eyes.Half, Mouth = Mouth.Wavy, Sweat = true }),
                C("squat 50%", Poses.Squat(0.5f), Hero(), Face.Make(Eyes.Dot, Mouth.Grit)),
                C("squat 100%", Poses.Squat(1f), Hero(), new Face { Eyes = Eyes.Closed, Mouth = Mouth.Grit, Sweat = true }),
                C("phone", Poses.Phone(0), Hero(), Face.Make(Eyes.Dot, Mouth.Talk), Prop.Phone),
                C("texting", Poses.HoldFront(0), Hero(), Face.Make(Eyes.Dot, Mouth.Flat), Prop.PhoneText),
                C("study", Poses.HoldFront(0), Hero(), Face.Make(Eyes.Half, Mouth.Flat), Prop.Book),

                C("carry 20%", Poses.Carry(0, 0.2f), Hero(), Face.Make(Eyes.Dot, Mouth.Smile), Prop.Bags),
                C("carry 90%", Poses.Carry(0.05f, 0.9f), Hero(), new Face { Eyes = Eyes.Closed, Mouth = Mouth.Grit, Sweat = true }, Prop.Bags),
                C("part-time box", Poses.BoxCarry(0), Hero(), new Face { Eyes = Eyes.Dot, Mouth = Mouth.Grit, Sweat = true }, Prop.Box),
                C("walk", Poses.Walk(0.2f), Hero(), Face.Make(Eyes.Dot, Mouth.Smile)),
                C("rest (lying)", Poses.LieDown(0), Hero(), Face.Make(Eyes.Closed, Mouth.O)),
                C("drink", Poses.Toast(0.3f), Hero(), Face.Make(Eyes.Happy, Mouth.BigSmile, 0.8f), Prop.Glass),
                C("broke", Poses.Pockets(0), Hero(), new Face { Eyes = Eyes.Sad, Mouth = Mouth.Frown, Tear = true }, Prop.Pockets),
                C("body stage 1", Poses.Idle(0.4f, 0), Hero("basic", true, 0f), Face.Make(Eyes.Dot, Mouth.Smile)),
                C("body stage 3", Poses.Idle(0.4f, 0), Hero("basic", true, 0.45f), Face.Make(Eyes.Dot, Mouth.Smile)),
                C("body stage 5", Poses.Cheer(0.17f), Hero("basic", true, 1f), Face.Make(Eyes.Happy, Mouth.BigSmile)),

                C("cap off: basic", Poses.Idle(0.4f, 0), Hero("basic", false), Face.Make(Eyes.Dot, Mouth.Smile)),
                C("dandy", Poses.Idle(0.4f, 0), Hero("dandy", false), Face.Make(Eyes.Dot, Mouth.Smile)),
                C("twoblock", Poses.Idle(0.4f, 0), Hero("twoblock", false), Face.Make(Eyes.Dot, Mouth.Smile)),
                C("perm", Poses.Idle(0.4f, 0), Hero("perm", false), Face.Make(Eyes.Dot, Mouth.Smile)),
                C("disaster", Poses.Slump(0), Hero("disaster", false), new Face { Eyes = Eyes.Wide, Mouth = Mouth.Wavy, Sweat = true }),
                C("disaster + cap", Poses.Idle(0.4f, 0), Hero("disaster", true), Face.Make(Eyes.Dot, Mouth.Flat)),
                C("dizzy", Poses.Slump(0), Hero(), Face.Make(Eyes.Dizzy, Mouth.Wavy)),
                C("angry", Poses.HandsOnHips(0), Hero(), new Face { Eyes = Eyes.Angry, Mouth = Mouth.Frown, Anger = true }),

                // Her
                C("long straight·casual", Poses.Idle(0.4f, 1), Her("long_straight", "black", "casual"), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("long wave·feminine", Poses.Idle(0.4f, 1), Her("long_wave", "milk_brown", "feminine"), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("bob·street", Poses.Idle(0.4f, 1), Her("bob", "dark_brown", "street"), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("ponytail·minimal", Poses.Idle(0.4f, 1), Her("ponytail", "ash_brown", "minimal"), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("short cut·casual", Poses.Idle(0.4f, 1), Her("short_cut", "black", "casual"), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("glasses", Poses.Idle(0.4f, 1), Her("bob", "black", "minimal", "glasses"), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("hairpin", Poses.Idle(0.4f, 1), Her("long_straight", "dark_brown", "feminine", "hairpin"), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("earring", Poses.Idle(0.4f, 1), Her("short_cut", "milk_brown", "street", "earring"), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),

                C("love", Poses.Idle(0.4f, 1), Her("long_wave", "dark_brown", "feminine"), Face.Make(Eyes.Love, Mouth.BigSmile, 1f), Prop.None, -1),
                C("annoyed", Poses.HandsOnHips(0.2f), Her("ponytail", "black", "casual"), new Face { Eyes = Eyes.Angry, Mouth = Mouth.Frown, Anger = true }, Prop.None, -1),
                C("sad", Poses.Slump(0), Her("bob", "ash_brown", "minimal"), new Face { Eyes = Eyes.Sad, Mouth = Mouth.Frown, Tear = true }, Prop.None, -1),
                C("talking", Poses.Idle(0.4f, 1), Her("long_straight", "black", "street"), Face.Make(Eyes.Dot, Mouth.O), Prop.None, -1),
                C("pout", Poses.HandsOnHips(0.4f), Her("short_cut", "dark_brown", "casual"), Face.Make(Eyes.Away, Mouth.Pout), Prop.None, -1),
                C("wave bye", Poses.Wave(0.1f, false), Her("ponytail", "milk_brown", "feminine"), Face.Make(Eyes.Happy, Mouth.Smile), Prop.None, -1),
                C("cheer", Poses.Cheer(0.17f), Her("bob", "black", "casual"), Face.Make(Eyes.Happy, Mouth.BigSmile, 0.8f), Prop.None, -1),
                C("on the phone", Poses.Phone(0), Her("long_wave", "black", "minimal"), Face.Make(Eyes.Dot, Mouth.Talk), Prop.Phone, -1),

                C("changed: hair (hint)", Poses.Idle(0.4f, 1), Her("long_straight", "dark_brown", "casual", "none", "hair", true), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("changed: glasses (hint)", Poses.Idle(0.4f, 1), Her("bob", "black", "feminine", "none", "glasses", true), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("changed: lip (hint)", Poses.Idle(0.4f, 1), Her("ponytail", "dark_brown", "minimal", "none", "lip", true), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
                C("changed: earring", Poses.Idle(0.4f, 1), Her("short_cut", "black", "casual", "none", "earring", false), Face.Make(Eyes.Dot, Mouth.Smile), Prop.None, -1),
            };

            int cols = 8;
            int rows = (cells.Count + cols - 1) / cols;
            var svg = new SvgPainter(cols * CellW, rows * CellH, "#FFF6EF", Art.Root);
            for (int i = 0; i < cells.Count; i++)
            {
                float x = (i % cols) * CellW, y = (i / cols) * CellH;
                cells[i].Paint(svg, new RectF(x, y, CellW, CellH));
                svg.Text(new V2(x + CellW / 2, y + CellH - 14), cells[i].Label, 12, Rgba.Hex("#6B6460"));
            }
            return Write(outDir, "figures", svg.Finish());
        }

        public static int Write(string outDir, string name, string svg)
        {
            string svgPath = Path.Combine(outDir, name + ".svg");
            string pngPath = Path.Combine(outDir, name + ".png");
            File.WriteAllText(svgPath, svg);
            try
            {
                var psi = new ProcessStartInfo("rsvg-convert", "-z 1.5 -o \"" + pngPath + "\" \"" + svgPath + "\"") { UseShellExecute = false, RedirectStandardError = true };
                using (var proc = Process.Start(psi))
                {
                    string err = proc.StandardError.ReadToEnd();
                    proc.WaitForExit();
                    if (proc.ExitCode != 0) { Console.Error.WriteLine("rsvg-convert: " + err); return 1; }
                }
                Console.WriteLine("wrote " + pngPath);
            }
            catch (Exception e)
            {
                Console.WriteLine("wrote " + svgPath + " (PNG skipped: " + e.Message + ")");
            }
            return 0;
        }
    }
}
