using System;
using System.Collections.Generic;
using System.Text;

namespace LoveSurvival.Core.Content
{
    public enum ContentVerdict
    {
        Ok,
        BadSignature,
        BadManifest,
        NotNewer,
        NeedsNewerApp,
        MissingFile,
        HashMismatch,
    }

    public sealed class ContentCheck
    {
        public ContentVerdict Verdict;
        public ContentManifest Manifest;
        public string Detail;
        public bool Ok { get { return Verdict == ContentVerdict.Ok; } }

        public override string ToString() { return Verdict + (Detail != null ? " (" + Detail + ")" : ""); }
    }

    /// <summary>
    /// Pure decisions for remote content (no IO): is a downloaded or cached pack trustworthy and usable, and which
    /// files does an update actually need. All-or-nothing per version — files of different versions never mix.
    /// </summary>
    public static class ContentResolver
    {
        /// <summary>Signature over the exact manifest bytes, then app-version gate, then version order.</summary>
        public static ContentCheck CheckManifest(byte[] manifestBytes, byte[] signature, ISignatureVerifier verifier,
                                                 string appVersion, int currentVersion)
        {
            if (verifier == null || !verifier.Verify(manifestBytes, signature))
                return new ContentCheck { Verdict = ContentVerdict.BadSignature };
            ContentManifest m;
            try { m = ContentManifest.Parse(Encoding.UTF8.GetString(manifestBytes)); }
            catch (Exception e) { return new ContentCheck { Verdict = ContentVerdict.BadManifest, Detail = e.Message }; }
            if (CompareVersions(appVersion, m.MinApp) < 0)
                return new ContentCheck { Verdict = ContentVerdict.NeedsNewerApp, Manifest = m, Detail = "needs app " + m.MinApp };
            if (m.Version <= currentVersion)
                return new ContentCheck { Verdict = ContentVerdict.NotNewer, Manifest = m, Detail = m.Version + " ≤ " + currentVersion };
            return new ContentCheck { Verdict = ContentVerdict.Ok, Manifest = m };
        }

        /// <summary>Every file listed exists and matches its hash (a cached pack is re-checked at every launch).</summary>
        public static ContentCheck CheckFiles(ContentManifest m, Func<string, byte[]> read)
        {
            foreach (var f in m.Files)
            {
                byte[] data;
                try { data = read(f.Path); }
                catch (Exception) { data = null; }
                if (data == null) return new ContentCheck { Verdict = ContentVerdict.MissingFile, Manifest = m, Detail = f.Path };
                if (ContentHash.Sha256Hex(data) != f.Sha256)
                    return new ContentCheck { Verdict = ContentVerdict.HashMismatch, Manifest = m, Detail = f.Path };
            }
            return new ContentCheck { Verdict = ContentVerdict.Ok, Manifest = m };
        }

        /// <summary>Files of <paramref name="next"/> that differ from what <paramref name="have"/> already holds.</summary>
        public static List<ContentFile> ToDownload(ContentManifest next, ContentManifest have)
        {
            var list = new List<ContentFile>();
            foreach (var f in next.Files)
            {
                var old = have != null ? have.Find(f.Path) : null;
                if (old == null || old.Sha256 != f.Sha256) list.Add(f);
            }
            return list;
        }

        /// <summary>Dotted numeric versions ("1.2.10" &gt; "1.2.9"); missing parts count as 0, non-numbers as 0.</summary>
        public static int CompareVersions(string a, string b)
        {
            var pa = (a ?? "0").Split('.');
            var pb = (b ?? "0").Split('.');
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                int x = i < pa.Length ? Num(pa[i]) : 0;
                int y = i < pb.Length ? Num(pb[i]) : 0;
                if (x != y) return x < y ? -1 : 1;
            }
            return 0;
        }

        static int Num(string s)
        {
            int v = 0;
            foreach (char c in s)
            {
                if (c < '0' || c > '9') break;
                v = v * 10 + (c - '0');
            }
            return v;
        }
    }
}
