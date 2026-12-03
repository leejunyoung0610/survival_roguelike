using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LoveSurvival.Core;
using LoveSurvival.Core.Analytics;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace LoveSurvival.UnityView
{
    /// <summary>
    /// Anonymous gameplay analytics for the soft-launch gates (D1/D7 retention, run completion, card drop-off).
    /// Events go to a local queue file first (persistentDataPath/analytics/queue.jsonl), so nothing is lost offline;
    /// when remote.json enables an endpoint, batches are POSTed as a JSON array and removed after a 2xx reply.
    /// Identity is a random install id — no device ids, no account, no personal data. The player can opt out.
    /// Schema: docs/ANALYTICS.md. Metrics: tools/analytics/metrics.py.
    /// </summary>
    public sealed class AnalyticsService
    {
        const string InstallKey = "ls.analytics.install";
        const string InstallDayKey = "ls.analytics.installDay";
        const string OptOutKey = "ls.analytics.optout";
        const long MaxQueueBytes = 2 * 1024 * 1024;
        const int BatchSize = 200;

        readonly RemoteSettings _remote;
        readonly string _dir, _queue;
        readonly string _installId, _sessionId, _installDay;
        readonly string _appVersion;
        int _contentVersion;
        AnalyticsMapper _mapper;
        bool _flushing;

        public bool Enabled
        {
            get { return PlayerPrefs.GetInt(OptOutKey, 0) == 0; }
            set { PlayerPrefs.SetInt(OptOutKey, value ? 0 : 1); PlayerPrefs.Save(); }
        }

        public AnalyticsService(RemoteSettings remote, int contentVersion)
        {
            _remote = remote ?? new RemoteSettings();
            _contentVersion = contentVersion;
            _appVersion = Application.version;
            _dir = Path.Combine(Application.persistentDataPath, "analytics");
            _queue = Path.Combine(_dir, "queue.jsonl");
            if (!PlayerPrefs.HasKey(InstallKey))
            {
                PlayerPrefs.SetString(InstallKey, Guid.NewGuid().ToString("N"));
                PlayerPrefs.SetString(InstallDayKey, DateTime.UtcNow.ToString("yyyy-MM-dd"));
                PlayerPrefs.Save();
            }
            _installId = PlayerPrefs.GetString(InstallKey);
            _installDay = PlayerPrefs.GetString(InstallDayKey, DateTime.UtcNow.ToString("yyyy-MM-dd"));
            _sessionId = Guid.NewGuid().ToString("N").Substring(0, 12);
            Track(new AnalyticsEvent("session_start").With("platform", Application.platform.ToString()));
        }

        public void Attach(GameSession session) { _mapper = session != null ? new AnalyticsMapper(session) : null; }

        public void OnGameEvent(GameEvent e)
        {
            if (_mapper == null || !Enabled) return;
            foreach (var a in _mapper.Map(e)) Track(a);
        }

        public void Track(AnalyticsEvent a)
        {
            if (!Enabled) return;
            var now = DateTime.UtcNow;
            var rec = new Dictionary<string, object>
            {
                { "ev", a.Name }, { "ts", now.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") }, { "install", _installId },
                { "installDay", _installDay }, { "session", _sessionId }, { "app", _appVersion }, { "content", _contentVersion },
            };
            foreach (var kv in a.Props) rec[kv.Key] = kv.Value;
            try
            {
                Directory.CreateDirectory(_dir);
                if (File.Exists(_queue) && new FileInfo(_queue).Length > MaxQueueBytes) return;   // offline for a long time: stop growing
                File.AppendAllText(_queue, JsonConvert.SerializeObject(rec) + "\n", Encoding.UTF8);
            }
            catch (Exception ex) { Debug.LogWarning("[analytics] " + ex.Message); }
        }

        /// <summary>Send up to one batch. Safe to call often (app pause, every minute); does nothing without an endpoint.</summary>
        public IEnumerator Flush()
        {
            if (_flushing || !Enabled || !_remote.AnalyticsEnabled || string.IsNullOrEmpty(_remote.AnalyticsEndpoint) || !File.Exists(_queue)) yield break;
            _flushing = true;
            string[] lines;
            try { lines = File.ReadAllLines(_queue); }
            catch (Exception) { _flushing = false; yield break; }
            int n = Math.Min(BatchSize, lines.Length);
            if (n == 0) { _flushing = false; yield break; }
            var sb = new StringBuilder("[");
            for (int i = 0; i < n; i++) { if (i > 0) sb.Append(','); sb.Append(lines[i]); }
            sb.Append(']');
            using (var req = new UnityWebRequest(_remote.AnalyticsEndpoint, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(sb.ToString()));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 15;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        var rest = new string[lines.Length - n];
                        Array.Copy(lines, n, rest, 0, rest.Length);
                        File.WriteAllLines(_queue, rest);
                    }
                    catch (Exception ex) { Debug.LogWarning("[analytics] " + ex.Message); }
                }
            }
            _flushing = false;
        }
    }
}
