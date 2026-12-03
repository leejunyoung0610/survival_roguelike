using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LoveSurvival.Core
{
    internal static class JsonUtil
    {
        /// <summary>"a" or ["a","b"] → list. null → empty.</summary>
        public static List<string> AsStrings(JToken t)
        {
            var list = new List<string>();
            if (t == null || t.Type == JTokenType.Null) return list;
            if (t.Type == JTokenType.Array)
            {
                foreach (var x in (JArray)t) list.Add(x.ToString());
            }
            else
            {
                list.Add(t.ToString());
            }
            return list;
        }

        public static double AsDouble(JToken t, double fallback = 0)
        {
            if (t == null) return fallback;
            switch (t.Type)
            {
                case JTokenType.Integer:
                case JTokenType.Float:
                    return t.Value<double>();
                case JTokenType.Boolean:
                    return t.Value<bool>() ? 1 : 0;
                case JTokenType.String:
                    double d;
                    return double.TryParse(t.ToString(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out d) ? d : fallback;
                default:
                    return fallback;
            }
        }

        public static bool IsTruthy(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return false;
            if (t.Type == JTokenType.Boolean) return t.Value<bool>();
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return Math.Abs(t.Value<double>()) > 1e-9;
            return true;
        }

        public static int RoundAway(double d)
        {
            return (int)Math.Round(d, MidpointRounding.AwayFromZero);
        }
    }
}
