using System;
using System.Collections.Generic;
using System.Text;

namespace LoveSurvival.Core
{
    /// <summary>
    /// Localized string table with token substitution.
    /// Tokens: {name} or {name:XY} where XY is a Korean particle pair chosen by the value's final consonant
    /// (e.g. {her:이가} → "지은이" / "수아가", {her:을를}, {her:은는}, {her:과와}, {her:아야}).
    /// {0}, {1}… are positional args.
    /// </summary>
    public sealed class Strings
    {
        readonly Dictionary<string, string> _map = new Dictionary<string, string>();

        public int Count { get { return _map.Count; } }

        public void Merge(Dictionary<string, string> d)
        {
            if (d == null) return;
            foreach (var kv in d) _map[kv.Key] = kv.Value;
        }

        public bool Has(string key) { return key != null && _map.ContainsKey(key); }

        public string Raw(string key)
        {
            if (key == null) return "";
            string s;
            return _map.TryGetValue(key, out s) ? s : "[" + key + "]";
        }

        public IEnumerable<string> Keys { get { return _map.Keys; } }

        /// <param name="resolve">Returns the value of a named token, or null when unknown.</param>
        public string Format(string key, Func<string, string> resolve, params object[] args)
        {
            return Expand(Raw(key), resolve, args);
        }

        public static string Expand(string s, Func<string, string> resolve, params object[] args)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('{') < 0) return s;
            var sb = new StringBuilder(s.Length + 16);
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '{')
                {
                    int end = s.IndexOf('}', i + 1);
                    if (end > i)
                    {
                        string body = s.Substring(i + 1, end - i - 1);
                        string particle = null;
                        int colon = body.IndexOf(':');
                        if (colon >= 0)
                        {
                            particle = body.Substring(colon + 1);
                            body = body.Substring(0, colon);
                        }
                        string value = null;
                        int idx;
                        if (int.TryParse(body, out idx))
                        {
                            if (args != null && idx >= 0 && idx < args.Length && args[idx] != null) value = Convert.ToString(args[idx], System.Globalization.CultureInfo.InvariantCulture);
                        }
                        else if (resolve != null)
                        {
                            value = resolve(body);
                        }
                        if (value != null)
                        {
                            sb.Append(value);
                            if (!string.IsNullOrEmpty(particle)) sb.Append(Particle(value, particle));
                            i = end + 1;
                            continue;
                        }
                    }
                }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        /// <summary>pair "이가": first char when the word ends with a final consonant (받침), second otherwise.</summary>
        public static string Particle(string word, string pair)
        {
            if (string.IsNullOrEmpty(pair)) return "";
            if (pair.Length < 2) return pair;
            bool batchim = HasBatchim(word);
            return batchim ? pair.Substring(0, 1) : pair.Substring(1);
        }

        public static bool HasBatchim(string word)
        {
            if (string.IsNullOrEmpty(word)) return false;
            char last = word[word.Length - 1];
            if (last < 0xAC00 || last > 0xD7A3) return false;
            return (last - 0xAC00) % 28 != 0;
        }
    }
}
