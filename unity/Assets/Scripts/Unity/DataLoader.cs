using System;
using System.Collections;
using System.Collections.Generic;
using LoveSurvival.Core;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace LoveSurvival.UnityView
{
    /// <summary>
    /// Loads StreamingAssets/data. On Android StreamingAssets live inside the APK (jar:file://), so every file is
    /// fetched with UnityWebRequest first and the Core loader reads from memory.
    /// </summary>
    public static class DataLoader
    {
        public const string Folder = "data";

        public static IEnumerator Load(string lang, Action<GameData> onDone, Action<string> onError)
        {
            string root = Application.streamingAssetsPath + "/" + Folder;
            var files = new Dictionary<string, string>();
            string error = null;

            yield return Fetch(root + "/manifest.json", t => files["manifest.json"] = t, e => error = e);
            if (error != null) { onError(error); yield break; }

            ManifestDef manifest;
            try { manifest = JsonConvert.DeserializeObject<ManifestDef>(files["manifest.json"]); }
            catch (Exception e) { onError("manifest.json: " + e.Message); yield break; }

            foreach (var rel in manifest.AllFiles(lang))
            {
                if (files.ContainsKey(rel)) continue;
                string path = rel;
                yield return Fetch(root + "/" + path, t => files[path] = t, e => error = e);
                if (error != null) { onError(error); yield break; }
            }

            GameData data;
            try { data = GameData.Load(new DictionarySource(files), lang); }
            catch (GameDataException e) { onError(e.Message); yield break; }
            catch (Exception e) { onError(e.GetType().Name + ": " + e.Message); yield break; }

            foreach (var w in data.Warnings) Debug.LogWarning("[data] " + w);
            onDone(data);
        }

        static IEnumerator Fetch(string path, Action<string> ok, Action<string> fail)
        {
            string url = path.Contains("://") ? path : "file://" + path;
            using (var req = UnityWebRequest.Get(url))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                    fail(path + ": " + req.error);
                else
                    ok(req.downloadHandler.text);
            }
        }
    }
}
