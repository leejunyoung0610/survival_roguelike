using System;
using System.IO;
using LoveSurvival.Stage;

namespace LoveSurvival.Sim
{
    /// <summary>Loads the same sprite manifest Unity uses (unity/Assets/Resources/Art/sprites.json).</summary>
    public static class Art
    {
        static ArtAtlas _atlas;
        static string _dir;

        public static string Dir
        {
            get
            {
                if (_dir != null) return _dir;
                var d = new DirectoryInfo(AppContext.BaseDirectory);
                while (d != null)
                {
                    var p = Path.Combine(d.FullName, "unity", "Assets", "Resources", "Art");
                    if (File.Exists(Path.Combine(p, "sprites.json"))) return _dir = p;
                    d = d.Parent;
                }
                return _dir = Path.Combine("..", "unity", "Assets", "Resources", "Art");
            }
        }

        public static ArtAtlas Atlas
        {
            get { return _atlas ?? (_atlas = ArtAtlas.FromJson(File.ReadAllText(Path.Combine(Dir, "sprites.json")))); }
        }
    }
}
