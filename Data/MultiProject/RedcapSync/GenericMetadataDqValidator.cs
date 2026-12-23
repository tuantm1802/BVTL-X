using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Data.MultiProject.RedcapSync
{
    public static class GenericMetadataDqValidator
    {
        private static readonly string[] DateFormats =
            { "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "MM/dd/yyyy" };

        public static List<GenericDqIssueDto> Validate(
            IEnumerable<IDictionary<string, object>> records,
            IEnumerable<RedcapDataDictionaryDto> dictionary)
        {
            var issues = new List<GenericDqIssueDto>();
            var dictList = dictionary?.ToList() ?? new List<RedcapDataDictionaryDto>();
            if (!dictList.Any()) return issues;

            var choicesMap = BuildChoicesMap(dictList);

            foreach (var record in records)
            {
                var recordId = GetStr(record, "record_id");

                foreach (var field in dictList)
                {
                    if (string.IsNullOrEmpty(field.FieldName)) continue;

                    // Skip fields with branching logic (unevaluable in generic context)
                    if (!string.IsNullOrWhiteSpace(field.BranchingLogic)) continue;

                    var vtype = (field.ValidationType ?? "").ToLowerInvariant();
                    var fieldType = (field.FieldType ?? "").ToLowerInvariant();

                    // Standard REDCap checkbox base field (e.g. "symptoms") expands to "symptoms___1", "symptoms___2" in exports
                    if (fieldType == "checkbox" && !field.FieldName.Contains("___"))
                    {
                        string prefix = field.FieldName + "___";
                        var expandedCols = record
                            .Where(kv => kv.Key != null && kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            .ToList();

                        if (expandedCols.Any())
                        {
                            HashSet<string> validCheckboxCodes;
                            choicesMap.TryGetValue(field.FieldName, out validCheckboxCodes);
                            bool anyChecked = false;

                            foreach (var kv in expandedCols)
                            {
                                string cbVal = kv.Value?.ToString() ?? "";
                                string choiceCode = kv.Key.Substring(prefix.Length);

                                if (cbVal == "1") anyChecked = true;
                                if (cbVal != "0" && cbVal != "1")
                                {
                                    issues.Add(Issue(recordId, field, "ERROR", "INVALID_CHOICE",
                                        string.Format("Checkbox column '{0}' expected 0 or 1.", kv.Key)));
                                }
                                else if (validCheckboxCodes != null && validCheckboxCodes.Any()
                                         && !validCheckboxCodes.Contains(choiceCode))
                                {
                                    issues.Add(Issue(recordId, field, "ERROR", "INVALID_CHOICE",
                                        string.Format("Checkbox column '{0}' code '{1}' not in allowed choices.", kv.Key, choiceCode)));
                                }
                            }

                            if (field.IsRequired == true && !anyChecked)
                            {
                                issues.Add(Issue(recordId, field, "ERROR", "REQUIRED_MISSING",
                                    string.Format("Checkbox field '{0}' is required but no option selected.", field.FieldName)));
                            }
                            continue;
                        }
                    }

                    record.TryGetValue(field.FieldName, out var rawValue);
                    var strValue = rawValue?.ToString() ?? "";

                    // Required check
                    if (field.IsRequired == true && string.IsNullOrWhiteSpace(strValue))
                    {
                        issues.Add(Issue(recordId, field, "ERROR", "REQUIRED_MISSING",
                            string.Format("Field '{0}' is required but empty.", field.FieldName)));
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(strValue)) continue;

                    // Numeric/integer validation
                    if (vtype == "integer")
                    {
                        int parsed;
                        if (!int.TryParse(strValue, out parsed))
                            issues.Add(Issue(recordId, field, "ERROR", "INVALID_INTEGER",
                                string.Format("Field '{0}' expected integer.", field.FieldName)));
                        else
                            AddBoundsIssues(issues, recordId, field, parsed);
                    }
                    else if (vtype == "number" || vtype.StartsWith("number_"))
                    {
                        double parsed;
                        if (!double.TryParse(strValue, NumberStyles.Any, CultureInfo.InvariantCulture, out parsed))
                            issues.Add(Issue(recordId, field, "ERROR", "INVALID_NUMBER",
                                string.Format("Field '{0}' expected numeric.", field.FieldName)));
                        else
                            AddBoundsIssues(issues, recordId, field, parsed);
                    }
                    else if (vtype.StartsWith("date") || vtype.StartsWith("datetime"))
                    {
                        DateTime dummy;
                        if (!DateTime.TryParseExact(strValue, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out dummy))
                            issues.Add(Issue(recordId, field, "ERROR", "INVALID_DATE",
                                string.Format("Field '{0}' invalid date format.", field.FieldName)));
                    }

                    // Coded value validation (radio/dropdown)
                    if ((fieldType == "radio" || fieldType == "dropdown") && !string.IsNullOrEmpty(field.ChoicesJson))
                    {
                        HashSet<string> validCodes;
                        if (choicesMap.TryGetValue(field.FieldName, out validCodes) && validCodes.Any()
                            && !validCodes.Contains(strValue))
                        {
                            issues.Add(Issue(recordId, field, "ERROR", "INVALID_CHOICE",
                                string.Format("Field '{0}' value not in allowed choices.", field.FieldName)));
                        }
                    }

                    // Checkbox: REDCap uses base___N pattern, values should be "0" or "1"
                    if (fieldType == "checkbox" && field.FieldName.Contains("___"))
                    {
                        if (strValue != "0" && strValue != "1")
                            issues.Add(Issue(recordId, field, "ERROR", "INVALID_CHOICE",
                                string.Format("Checkbox field '{0}' expected 0 or 1.", field.FieldName)));
                    }
                }
            }
            return issues;
        }

        private static void AddBoundsIssues(List<GenericDqIssueDto> issues, string recordId,
            RedcapDataDictionaryDto field, double value)
        {
            double bound;
            if (!string.IsNullOrEmpty(field.TextMin)
                && double.TryParse(field.TextMin, NumberStyles.Any, CultureInfo.InvariantCulture, out bound)
                && value < bound)
            {
                issues.Add(Issue(recordId, field, "WARNING", "BELOW_MIN",
                    string.Format("Field '{0}' value {1} below min {2}.", field.FieldName, value, bound)));
            }
            if (!string.IsNullOrEmpty(field.TextMax)
                && double.TryParse(field.TextMax, NumberStyles.Any, CultureInfo.InvariantCulture, out bound)
                && value > bound)
            {
                issues.Add(Issue(recordId, field, "WARNING", "ABOVE_MAX",
                    string.Format("Field '{0}' value {1} above max {2}.", field.FieldName, value, bound)));
            }
        }

        private static Dictionary<string, HashSet<string>> BuildChoicesMap(List<RedcapDataDictionaryDto> dictList)
        {
            var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in dictList)
            {
                if (string.IsNullOrEmpty(f.FieldName) || string.IsNullOrEmpty(f.ChoicesJson)) continue;
                map[f.FieldName] = ParseChoiceCodes(f.ChoicesJson);
            }
            return map;
        }

        private static HashSet<string> ParseChoiceCodes(string choicesJson)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(choicesJson)) return set;

            // Try JSON array: [{"code":"1","label":"..."}] or [{"value":"1","label":"..."}]
            try
            {
                var arr = JsonConvert.DeserializeObject<JArray>(choicesJson);
                if (arr != null)
                {
                    foreach (var item in arr)
                    {
                        var code = item["code"]?.ToString() ?? item["value"]?.ToString();
                        if (!string.IsNullOrEmpty(code)) set.Add(code);
                    }
                    return set;
                }
            }
            catch { }

            // REDCap pipe-separated: "1, First | 2, Second"
            foreach (var part in choicesJson.Split('|'))
            {
                var trimmed = part.Trim();
                var commaIdx = trimmed.IndexOf(',');
                if (commaIdx > 0)
                    set.Add(trimmed.Substring(0, commaIdx).Trim());
                else if (!string.IsNullOrEmpty(trimmed))
                    set.Add(trimmed);
            }
            return set;
        }

        private static GenericDqIssueDto Issue(string recordId, RedcapDataDictionaryDto field,
            string severity, string ruleCode, string message)
        {
            return new GenericDqIssueDto
            {
                RecordId = recordId,
                FieldName = field.FieldName,
                FormName = field.FormName,
                Severity = severity,
                RuleCode = ruleCode,
                MessageRedacted = message
            };
        }

        private static string GetStr(IDictionary<string, object> record, string key)
        {
            object val;
            return record.TryGetValue(key, out val) ? val?.ToString() ?? "" : "";
        }
    }
}
