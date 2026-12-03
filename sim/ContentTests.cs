using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using LoveSurvival.Core.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Sim
{
    /// <summary>Content-pack checks with a throwaway key (selftest) and against a folder published by tools/content/pack.py.</summary>
    public static class ContentTests
    {
        public static string SelfTest(string dataDir)
        {
            var bundled = ContentManifest.Parse(File.ReadAllText(Path.Combine(dataDir, "content.json")));
            using (var rsa = RSA.Create(2048))
            {
                var p = rsa.ExportParameters(false);
                var verifier = new RsaSha256Verifier(Convert.ToBase64String(p.Modulus), Convert.ToBase64String(p.Exponent));

                // A newer pack: same files, one card file changed.
                var files = bundled.Files.ToDictionary(f => f.Path, f => File.ReadAllBytes(Path.Combine(dataDir, f.Path)));
                string cardPath = bundled.Files.First(f => f.Path.StartsWith("cards/")).Path;
                files[cardPath] = files[cardPath].Concat(Encoding.UTF8.GetBytes("\n")).ToArray();   // any byte change
                var next = new ContentManifest { Version = bundled.Version + 1, MinApp = "0.1.0", Created = "test" };
                foreach (var f in bundled.Files)
                    next.Files.Add(new ContentFile { Path = f.Path, Sha256 = ContentHash.Sha256Hex(files[f.Path]), Bytes = files[f.Path].Length });
                var body = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(next));
                var sig = rsa.SignData(body, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

                var ok = ContentResolver.CheckManifest(body, sig, verifier, "1.0", bundled.Version);
                if (!ok.Ok) return "valid pack rejected: " + ok;
                var tampered = (byte[])body.Clone();
                tampered[tampered.Length / 2] ^= 1;
                if (ContentResolver.CheckManifest(tampered, sig, verifier, "1.0", bundled.Version).Verdict != ContentVerdict.BadSignature)
                    return "tampered manifest accepted";
                using (var other = RSA.Create(2048))
                {
                    var wrong = other.SignData(body, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                    if (ContentResolver.CheckManifest(body, wrong, verifier, "1.0", bundled.Version).Verdict != ContentVerdict.BadSignature)
                        return "foreign signature accepted";
                }
                if (ContentResolver.CheckManifest(body, sig, verifier, "1.0", next.Version).Verdict != ContentVerdict.NotNewer)
                    return "same version treated as newer";
                var gated = new ContentManifest { Version = next.Version, MinApp = "2.0.0", Files = next.Files };
                var gBody = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(gated));
                if (ContentResolver.CheckManifest(gBody, rsa.SignData(gBody, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), verifier, "1.9.9", 0).Verdict
                    != ContentVerdict.NeedsNewerApp)
                    return "minApp gate not applied";
                if (!ContentResolver.CheckFiles(next, path => files[path]).Ok) return "valid files rejected";
                var broken = new Dictionary<string, byte[]>(files);
                broken[cardPath] = Encoding.UTF8.GetBytes("{}");
                if (ContentResolver.CheckFiles(next, path => broken[path]).Verdict != ContentVerdict.HashMismatch) return "changed file accepted";
                if (ContentResolver.CheckFiles(next, path => path == cardPath ? null : files[path]).Verdict != ContentVerdict.MissingFile)
                    return "missing file accepted";
                var delta = ContentResolver.ToDownload(next, bundled);
                if (delta.Count != 1 || delta[0].Path != cardPath) return "delta should be exactly " + cardPath + ", got " + delta.Count;
                if (ContentResolver.CompareVersions("1.10", "1.9") <= 0 || ContentResolver.CompareVersions("1.0", "1.0.0") != 0)
                    return "version compare";
                try { ContentManifest.Parse("{\"schema\":1,\"version\":2,\"files\":[{\"path\":\"../x\",\"sha256\":\"" + new string('a', 64) + "\"}]}"); return "path traversal accepted"; }
                catch (FormatException) { }
            }
            return null;
        }

        /// <summary>Verify a folder made by `pack.py publish` with the C# verifier (cross-language signature check).</summary>
        public static int VerifyFolder(string folder, string remoteJson)
        {
            var r = JObject.Parse(File.ReadAllText(remoteJson));
            var pk = (JObject)r["publicKey"];
            var verifier = new RsaSha256Verifier((string)pk["modulus"], (string)pk["exponent"]);
            var body = File.ReadAllBytes(Path.Combine(folder, "content.json"));
            var sig = Convert.FromBase64String(File.ReadAllText(Path.Combine(folder, "content.json.sig")).Trim());
            var check = ContentResolver.CheckManifest(body, sig, verifier, "99.0", 0);
            if (!check.Ok) { Console.WriteLine("✗ " + check); return 1; }
            var files = ContentResolver.CheckFiles(check.Manifest, p => File.Exists(Path.Combine(folder, p)) ? File.ReadAllBytes(Path.Combine(folder, p)) : null);
            if (!files.Ok) { Console.WriteLine("✗ " + files); return 1; }
            Console.WriteLine("✓ C# verifier: signature OK, " + check.Manifest.Files.Count + " files match (version " + check.Manifest.Version + ")");
            return 0;
        }
    }
}
