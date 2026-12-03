using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using LoveSurvival.Core;
using LoveSurvival.Core.Content;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace LoveSurvival.UnityView
{
    /// <summary>What was loaded and from where (bundled StreamingAssets or a verified downloaded pack).</summary>
    public sealed class LoadedContent
    {
        public GameData Data;
        public ContentManifest Manifest;       // null when the build has no content.json
        public RemoteSettings Remote = new RemoteSettings();
        public Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
        public string Source = "bundled";
        public int Version { get { return Manifest != null ? Manifest.Version : 0; } }
    }

    /// <summary>
    /// Loads the game data. Bundled data comes from StreamingAssets/data (inside the APK on Android, so every file is
    /// fetched with UnityWebRequest and the Core loader reads from memory). If a downloaded content pack is cached,
    /// verified (signature + hashes) and newer, it is used instead; any problem falls back to the bundled data.
    /// </summary>
    public static class DataLoader
    {
        public const string Folder = "data";

        public static IEnumerator Load(string lang, Action<LoadedContent> onDone, Action<string> onError)
        {
            string root = Application.streamingAssetsPath + "/" + Folder;
            var raw = new Dictionary<string, byte[]>();
            string error = null;

            yield return Fetch(root + "/manifest.json", b => raw["manifest.json"] = b, e => error = e);
            if (error != null) { onError(error); yield break; }

            ManifestDef manifest;
            try { manifest = JsonConvert.DeserializeObject<ManifestDef>(Text(raw["manifest.json"])); }
            catch (Exception e) { onError("manifest.json: " + e.Message); yield break; }

            foreach (var rel in manifest.AllFiles(lang))
            {
                if (raw.ContainsKey(rel)) continue;
                string path = rel;
                yield return Fetch(root + "/" + path, b => raw[path] = b, e => error = e);
                if (error != null) { onError(error); yield break; }
            }

            // Optional files: content version + remote settings (older builds may not have them).
            byte[] contentJson = null, remoteJson = null;
            yield return Fetch(root + "/content.json", b => contentJson = b, e => { });
            yield return Fetch(root + "/remote.json", b => remoteJson = b, e => { });

            var result = new LoadedContent { Files = raw };
            try
            {
                if (remoteJson != null) result.Remote = RemoteSettings.Parse(Text(remoteJson));
                if (contentJson != null) result.Manifest = ContentManifest.Parse(Text(contentJson));
            }
            catch (Exception e) { Debug.LogWarning("[content] " + e.Message); }

            // A verified newer pack from a previous update wins; the bundled data is the fallback.
            ContentManifest cachedManifest;
            string why;
            var cached = ContentCache.TryActive(result.Manifest, result.Remote, out cachedManifest, out why);
            if (cached != null)
            {
                try
                {
                    result.Data = GameData.Load(new DictionarySource(ToText(cached)), lang);
                    result.Files = cached;
                    result.Manifest = cachedManifest;
                    result.Source = "pack v" + cachedManifest.Version;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[content] cached pack failed to load, using bundled data: " + e.Message);
                    ContentCache.Discard();
                    result.Data = null;
                }
            }
            else if (why != null && why != "no cached pack") Debug.Log("[content] " + why);

            if (result.Data == null)
            {
                try { result.Data = GameData.Load(new DictionarySource(ToText(raw)), lang); }
                catch (GameDataException e) { onError(e.Message); yield break; }
                catch (Exception e) { onError(e.GetType().Name + ": " + e.Message); yield break; }
            }

            foreach (var w in result.Data.Warnings) Debug.LogWarning("[data] " + w);
            onDone(result);
        }

        static string Text(byte[] b)
        {
            // Strip a UTF-8 BOM if an editor added one.
            int start = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
            return Encoding.UTF8.GetString(b, start, b.Length - start);
        }

        static Dictionary<string, string> ToText(Dictionary<string, byte[]> raw)
        {
            var d = new Dictionary<string, string>();
            foreach (var kv in raw) d[kv.Key] = Text(kv.Value);
            return d;
        }

        static IEnumerator Fetch(string path, Action<byte[]> ok, Action<string> fail)
        {
            string url = path.Contains("://") ? path : "file://" + path;
            using (var req = UnityWebRequest.Get(url))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                    fail(path + ": " + req.error);
                else
                    ok(req.downloadHandler.data);
            }
        }
    }
}
