using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace LoveSurvival.Core.Content
{
    /// <summary>
    /// content.json: one content version = the exact set of data files (path + SHA-256 + size).
    /// Written by tools/content/pack.py. The bundled copy describes the data inside the app; a newer signed copy on
    /// a static host (CDN, GitHub Pages, S3…) lets cards/strings/balance change without an app update.
    /// </summary>
    public sealed class ContentManifest
    {
        [JsonProperty("schema")] public int Schema = 1;
        /// <summary>Monotonic content version. A remote pack is used only when it is newer than what the app has.</summary>
        [JsonProperty("version")] public int Version;
        /// <summary>Oldest app version (Application.version) that understands this content.</summary>
        [JsonProperty("minApp")] public string MinApp = "0.0.0";
        [JsonProperty("created")] public string Created;
        [JsonProperty("files")] public List<ContentFile> Files = new List<ContentFile>();

        public static ContentManifest Parse(string json)
        {
            var m = JsonConvert.DeserializeObject<ContentManifest>(json);
            if (m == null || m.Files == null) throw new FormatException("content manifest is empty");
            if (m.Schema != 1) throw new FormatException("content manifest schema " + m.Schema + " is not supported");
            var seen = new HashSet<string>();
            foreach (var f in m.Files)
            {
                if (string.IsNullOrEmpty(f.Path) || f.Path.Contains("..") || f.Path.StartsWith("/") || f.Path.Contains("\\"))
                    throw new FormatException("bad file path in content manifest: '" + f.Path + "'");
                if (!seen.Add(f.Path)) throw new FormatException("duplicate file in content manifest: " + f.Path);
                if (f.Sha256 == null || f.Sha256.Length != 64) throw new FormatException("bad sha256 for " + f.Path);
            }
            return m;
        }

        public ContentFile Find(string path)
        {
            foreach (var f in Files) if (f.Path == path) return f;
            return null;
        }
    }

    public sealed class ContentFile
    {
        [JsonProperty("path")] public string Path;
        [JsonProperty("sha256")] public string Sha256;
        [JsonProperty("bytes")] public long Bytes;
    }

    public static class ContentHash
    {
        public static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(data);
                var sb = new StringBuilder(64);
                foreach (var b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }

    public interface ISignatureVerifier
    {
        bool Verify(byte[] data, byte[] signature);
    }

    /// <summary>RSA PKCS#1 v1.5 + SHA-256 (what tools/content/pack.py signs with). Public key as base64 modulus/exponent.</summary>
    public sealed class RsaSha256Verifier : ISignatureVerifier
    {
        readonly RSAParameters _key;

        public RsaSha256Verifier(string modulusBase64, string exponentBase64)
        {
            if (string.IsNullOrEmpty(modulusBase64)) throw new ArgumentException("public key modulus is empty");
            _key = new RSAParameters
            {
                Modulus = Convert.FromBase64String(modulusBase64),
                Exponent = Convert.FromBase64String(string.IsNullOrEmpty(exponentBase64) ? "AQAB" : exponentBase64),
            };
        }

        public bool Verify(byte[] data, byte[] signature)
        {
            if (data == null || signature == null) return false;
            try
            {
                using (var rsa = RSA.Create())
                {
                    rsa.ImportParameters(_key);
                    return rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                }
            }
            catch (CryptographicException)
            {
                return false;
            }
        }
    }
}
