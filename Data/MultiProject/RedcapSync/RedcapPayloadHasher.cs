using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Data.MultiProject.RedcapSync
{
    public static class RedcapPayloadHasher
    {
        public static string ComputeHash(IDictionary<string, object> record)
        {
            var jobj = JObject.FromObject(record);
            return HashUtf8(SortedJson(jobj));
        }

        public static string ComputeHash(string json)
        {
            var jobj = JsonConvert.DeserializeObject<JObject>(json);
            return HashUtf8(SortedJson(jobj));
        }

        private static string SortedJson(JObject obj)
        {
            if (obj == null) return "{}";
            var sorted = new SortedDictionary<string, JToken>(StringComparer.Ordinal);
            foreach (var kv in obj)
                sorted[kv.Key] = kv.Value;

            var sb = new StringBuilder();
            sb.Append('{');
            bool first = true;
            foreach (var kv in sorted)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append(JsonConvert.ToString(kv.Key));
                sb.Append(':');
                if (kv.Value is JObject nested)
                    sb.Append(SortedJson(nested));
                else
                    sb.Append(kv.Value == null || kv.Value.Type == JTokenType.Null
                        ? "null"
                        : kv.Value.ToString(Formatting.None));
            }
            sb.Append('}');
            return sb.ToString();
        }

        private static string HashUtf8(string input)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
                var sb = new StringBuilder(64);
                foreach (var b in bytes) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
