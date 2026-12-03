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
        /// <summary>Her illustrated preset (a…e): selects her_&lt;preset&gt;_&lt;expression&gt; images when the private art is present.</summary>
        public string Preset;
        /// <summary>"Did I change something?" — hair | glasses | lip | earring, or null.</summary>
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

}
