using System;
using System.IO;
using LoveSurvival.Stage;

namespace LoveSurvival.Sim
{
    /// <summary>
    /// Loads the same sprite manifests Unity uses: the public placeholder art in Resources/Art and,
    /// when present on this machine, the private art in Resources/ArtPrivate (git-ignored).
    /// </summary>
    public static class Art
    {
        static ArtAtlas _atlas;
        static string _root;

        /// <summary>unity/Assets/Resources</summary>
        public static string Root
        {
            get
            {
                if (_root != null) return _root;
                var d = new DirectoryInfo(AppContext.BaseDirectory);
                while (d != null)
                {
                    var p = Path.Combine(d.FullName, "unity", "Assets", "Resources");
                    if (File.Exists(Path.Combine(p, "Art", "sprites.json"))) return _root = p;
                    d = d.Parent;
                }
                return _root = Path.Combine("..", "unity", "Assets", "Resources");
            }
        }

        public static string Dir { get { return Path.Combine(Root, "Art"); } }
        public static string PrivateDir { get { return Path.Combine(Root, "ArtPrivate"); } }

        /// <summary>Set before first use to render with placeholder art only (what CI and the public repo see).</summary>
        public static bool PublicOnly;

        public static bool HasPrivate { get { return !PublicOnly && File.Exists(Path.Combine(PrivateDir, "sprites.json")); } }

        public static string PngPath(SpriteInfo s) { return Path.Combine(Root, s.Folder, s.Id + ".png"); }

        public static ArtAtlas Atlas
        {
            get
            {
                if (_atlas != null) return _atlas;
                string priv = HasPrivate ? File.ReadAllText(Path.Combine(PrivateDir, "sprites.json")) : null;
                return _atlas = ArtAtlas.FromJson(File.ReadAllText(Path.Combine(Dir, "sprites.json")), priv);
            }
        }
    }
}
