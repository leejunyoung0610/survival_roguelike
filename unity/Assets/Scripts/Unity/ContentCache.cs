using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LoveSurvival.Core.Content;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace LoveSurvival.UnityView
{
    /// <summary>remote.json (shipped in StreamingAssets/data): where newer content lives and the key that signs it.</summary>
    public sealed class RemoteSettings
    {
        public string ContentUrl = "";
        public string Modulus = "", Exponent = "AQAB";
        public bool AnalyticsEnabled;
        public string AnalyticsEndpoint = "";

        public bool UpdatesEnabled { get { return !string.IsNullOrEmpty(ContentUrl) && !string.IsNullOrEmpty(Modulus); } }

        public static RemoteSettings Parse(string json)
        {
            var r = new RemoteSettings();
            if (string.IsNullOrEmpty(json)) return r;
            var o = JObject.Parse(json);
            r.ContentUrl = ((string)o["contentUrl"] ?? "").TrimEnd('/');
            var pk = o["publicKey"] as JObject;
            if (pk != null)
            {
                r.Modulus = (string)pk["modulus"] ?? "";
                r.Exponent = (string)pk["exponent"] ?? "AQAB";
            }
            var an = o["analytics"] as JObject;
            if (an != null)
            {
                r.AnalyticsEnabled = (bool?)an["enabled"] ?? false;
                r.AnalyticsEndpoint = (string)an["endpoint"] ?? "";
            }
            return r;
        }

        public ISignatureVerifier Verifier()
        {
            return string.IsNullOrEmpty(Modulus) ? null : new RsaSha256Verifier(Modulus, Exponent);
        }
    }

    /// <summary>
    /// Downloaded content packs under persistentDataPath/content/v&lt;N&gt;/ (complete copies, verified again at every
    /// launch). Updates are staged in v&lt;N&gt;.part and switched with one rename + pointer write, so a crash or a bad
    /// network never leaves a half-applied pack; the new pack is used from the next launch (never under a running game).
    /// </summary>
    public static class ContentCache
    {
        public static string Root { get { return Path.Combine(Application.persistentDataPath, "content"); } }
        static string Pointer { get { return Path.Combine(Root, "active.txt"); } }

        /// <summary>The active cached pack if it verifies and is newer than the bundled data; otherwise null.</summary>
        public static Dictionary<string, byte[]> TryActive(ContentManifest bundled, RemoteSettings remote, out ContentManifest manifest, out string why)
        {
            manifest = null;
            why = null;
            try
            {
                if (!File.Exists(Pointer)) { why = "no cached pack"; return null; }
                string dir = Path.Combine(Root, File.ReadAllText(Pointer).Trim());
                var verifier = remote.Verifier();
                if (verifier == null) { why = "no public key"; return null; }
                var body = File.ReadAllBytes(Path.Combine(dir, "content.json"));
                var sig = Convert.FromBase64String(File.ReadAllText(Path.Combine(dir, "content.json.sig")).Trim());
                var check = ContentResolver.CheckManifest(body, sig, verifier, Application.version, bundled != null ? bundled.Version : 0);
                if (!check.Ok) { why = "cached pack " + check; if (check.Verdict != ContentVerdict.NotNewer) Discard(); return null; }
                var files = new Dictionary<string, byte[]>();
                var fileCheck = ContentResolver.CheckFiles(check.Manifest, p =>
                {
                    var b = File.ReadAllBytes(Path.Combine(dir, p));
                    files[p] = b;
                    return b;
                });
                if (!fileCheck.Ok) { why = "cached pack " + fileCheck; Discard(); return null; }
                manifest = check.Manifest;
                return files;
            }
            catch (Exception e)
            {
                why = "cached pack unreadable: " + e.Message;
                Discard();
                return null;
            }
        }

        /// <summary>Forget the active cached pack (the app falls back to the bundled data).</summary>
        public static void Discard()
        {
            try { if (File.Exists(Pointer)) File.Delete(Pointer); }
            catch (Exception e) { Debug.LogWarning("[content] " + e.Message); }
        }

        /// <summary>Background update: fetch the signed manifest, download only changed files, verify, stage, switch.</summary>
        public static IEnumerator CheckForUpdate(RemoteSettings remote, ContentManifest current, IDictionary<string, byte[]> currentFiles, Action<string> log)
        {
            if (!remote.UpdatesEnabled) yield break;
            byte[] body = null, sigText = null;
            string err = null;
            yield return Get(remote.ContentUrl + "/content.json", b => body = b, e => err = e);
            if (body == null) { log("update check failed: " + err); yield break; }
            yield return Get(remote.ContentUrl + "/content.json.sig", b => sigText = b, e => err = e);
            if (sigText == null) { log("update check failed: " + err); yield break; }

            ContentCheck check;
            try
            {
                var sig = Convert.FromBase64String(Encoding.ASCII.GetString(sigText).Trim());
                check = ContentResolver.CheckManifest(body, sig, remote.Verifier(), Application.version, current != null ? current.Version : 0);
            }
            catch (Exception e) { log("update rejected: " + e.Message); yield break; }
            if (!check.Ok) { log("no update: " + check); yield break; }
            var next = check.Manifest;

            string staging = Path.Combine(Root, "v" + next.Version + ".part");
            string final = Path.Combine(Root, "v" + next.Version);
            TryDelete(staging);
            Directory.CreateDirectory(staging);
            var need = new HashSet<string>();
            foreach (var f in ContentResolver.ToDownload(next, current)) need.Add(f.Path);

            foreach (var f in next.Files)
            {
                byte[] data = null;
                if (!need.Contains(f.Path) && currentFiles != null) currentFiles.TryGetValue(f.Path, out data);
                if (data == null)
                {
                    yield return Get(remote.ContentUrl + "/" + f.Path, b => data = b, e => err = e);
                    if (data == null) { log("download failed: " + f.Path + " " + err); TryDelete(staging); yield break; }
                }
                if (ContentHash.Sha256Hex(data) != f.Sha256) { log("hash mismatch: " + f.Path); TryDelete(staging); yield break; }
                string dst = Path.Combine(staging, f.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.WriteAllBytes(dst, data);
            }
            File.WriteAllBytes(Path.Combine(staging, "content.json"), body);
            File.WriteAllBytes(Path.Combine(staging, "content.json.sig"), sigText);

            try
            {
                TryDelete(final);
                Directory.Move(staging, final);
                File.WriteAllText(Pointer, "v" + next.Version);
                Prune(next.Version);
            }
            catch (Exception e) { log("could not switch to v" + next.Version + ": " + e.Message); yield break; }
            log("content v" + next.Version + " ready (" + need.Count + " file(s) downloaded) — used from the next launch");
        }

        static void Prune(int keep)
        {
            foreach (var d in Directory.GetDirectories(Root))
            {
                string name = Path.GetFileName(d);
                if (name != "v" + keep) TryDelete(d);
            }
        }

        static void TryDelete(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            catch (Exception e) { Debug.LogWarning("[content] " + e.Message); }
        }

        static IEnumerator Get(string url, Action<byte[]> ok, Action<string> fail)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 20;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) fail(url + ": " + req.error);
                else ok(req.downloadHandler.data);
            }
        }
    }
}
