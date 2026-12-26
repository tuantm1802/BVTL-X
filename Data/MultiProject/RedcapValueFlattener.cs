using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Data.MultiProject
{
    /// <summary>
    /// DAS-19: Deterministic JSON -> REDCAP_RECORD_VALUE flattener matching SP_REDCAP_RAW_UPSERT / SP_REDCAP_VALUE_REBUILD.
    /// </summary>
    public static class RedcapValueFlattener
    {
        private static readonly HashSet<string> ExcludedSystemFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "redcap_event_name",
            "redcap_repeat_instrument",
            "redcap_repeat_instance",
            "redcap_data_access_group"
        };

        private static readonly string[] DateFormats =
        {
            "yyyy-MM-dd",
            "yyyy-MM-dd HH:mm",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-ddTHH:mm:ss",
            "yyyy-MM-ddTHH:mm:ssZ",
            "dd/MM/yyyy",
            "dd/MM/yyyy HH:mm",
            "dd/MM/yyyy HH:mm:ss"
        };

        public static List<RedcapRecordValueDto> Flatten(long rawRecordId, string maDuAn, int apiId, string payloadJson)
        {
            var results = new List<RedcapRecordValueDto>();
            if (string.IsNullOrWhiteSpace(payloadJson))
                return results;

            JObject obj;
            try
            {
                obj = JObject.Parse(payloadJson);
            }
            catch
            {
                return results;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var prop in obj.Properties())
            {
                string rawKey = prop.Name;
                if (string.IsNullOrWhiteSpace(rawKey) || ExcludedSystemFields.Contains(rawKey))
                    continue;

                if (prop.Value == null || prop.Value.Type == JTokenType.Null)
                    continue;

                string rawVal = prop.Value.Type == JTokenType.String
                    ? prop.Value.Value<string>()
                    : prop.Value.ToString(Formatting.None);

                rawVal = (rawVal ?? string.Empty).Trim();
                if (rawVal.Length == 0)
                    continue;

                int cbIdx = rawKey.IndexOf("___", StringComparison.Ordinal);
                bool isCheckbox = cbIdx > 0;

                string fieldName;
                string choiceCode;
                string valueText;
                decimal? valueNum = null;
                DateTime? valueDate = null;

                if (isCheckbox)
                {
                    // Skip unchecked checkboxes
                    if (!string.Equals(rawVal, "1", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(rawVal, "checked", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(rawVal, "true", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    fieldName = Truncate(rawKey.Substring(0, cbIdx), 150);
                    choiceCode = Truncate(rawKey.Substring(cbIdx + 3), 50);
                    valueText = "1";
                }
                else
                {
                    fieldName = Truncate(rawKey, 150);
                    choiceCode = string.Empty;
                    valueText = Truncate(rawVal, 200);

                    decimal parsedNum;
                    if (decimal.TryParse(rawVal, NumberStyles.Number, CultureInfo.InvariantCulture, out parsedNum))
                    {
                        valueNum = Math.Round(parsedNum, 4, MidpointRounding.AwayFromZero);
                    }

                    valueDate = TryParseDate(rawVal);
                }

                string dedupKey = fieldName + "\0" + choiceCode;
                if (!seen.Add(dedupKey))
                    continue;

                results.Add(new RedcapRecordValueDto
                {
                    RawRecordId = rawRecordId,
                    MaDuAn = maDuAn,
                    Api_Id = apiId,
                    FieldName = fieldName,
                    ChoiceCode = choiceCode,
                    ValueText = valueText,
                    ValueNum = valueNum,
                    ValueDate = valueDate
                });
            }

            return results;
        }

        private static DateTime? TryParseDate(string rawVal)
        {
            if (rawVal.Length < 8)
                return null;

            DateTime dt;
            if (DateTime.TryParseExact(rawVal, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out dt))
                return dt;

            // Avoid misclassifying pure numbers as dates; only try fallback when it looks like ISO yyyy-MM-dd*
            if (rawVal.Length >= 10 && rawVal[4] == '-' && rawVal[7] == '-'
                && DateTime.TryParse(rawVal, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out dt))
            {
                return dt;
            }

            return null;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Length > maxLen ? s.Substring(0, maxLen) : s;
        }
    }
}
