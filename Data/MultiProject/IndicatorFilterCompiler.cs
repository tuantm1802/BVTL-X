using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;

namespace Data.MultiProject
{
    public class CompiledFilterSql
    {
        public bool IsValid { get; set; }
        public string ErrorMessage { get; set; }
        public string WhereSql { get; set; } = "1=1";
        public List<SqlParameter> Parameters { get; set; } = new List<SqlParameter>();
        public string NormalizedScope { get; set; } = "record";
    }

    /// <summary>
    /// DAS-21: Fixed-shape AST validator & parameterized SQL compiler for FilterJson.
    /// Zero string interpolation of field names or values — everything is bound via SqlParameter.
    /// </summary>
    public static class IndicatorFilterCompiler
    {
        private const int MaxDepth = 3;

        private static readonly HashSet<string> AllowedOps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "eq", "ne", "in", "nin",
            "gt", "gte", "lt", "lte", "between",
            "empty", "notempty",
            "checked", "unchecked",
            "contains", "complete"
        };

        public static CompiledFilterSql Compile(
            string filterJson,
            List<RedcapDataDictionaryDto> dictionary = null,
            string paramPrefix = "@fp")
        {
            var result = new CompiledFilterSql { IsValid = true, WhereSql = "1=1" };
            if (string.IsNullOrWhiteSpace(filterJson))
                return result;

            IndicatorFilterNode root;
            try
            {
                root = JsonConvert.DeserializeObject<IndicatorFilterNode>(filterJson);
            }
            catch (Exception ex)
            {
                return Fail("FilterJson không hợp lệ: " + ex.Message);
            }

            if (root == null) return result;

            string scope = string.Equals(root.Scope, "row", StringComparison.OrdinalIgnoreCase) ? "row" : "record";
            result.NormalizedScope = scope;

            var dictMap = BuildDictMap(dictionary);
            int counter = 0;

            try
            {
                string sql = CompileNode(root, scope, 0, dictMap, result.Parameters, paramPrefix, ref counter);
                result.WhereSql = string.IsNullOrWhiteSpace(sql) ? "1=1" : sql;
                return result;
            }
            catch (ArgumentException ex)
            {
                return Fail(ex.Message);
            }
        }

        private static CompiledFilterSql Fail(string msg)
            => new CompiledFilterSql { IsValid = false, ErrorMessage = msg, WhereSql = "1=0" };

        private static Dictionary<string, RedcapDataDictionaryDto> BuildDictMap(List<RedcapDataDictionaryDto> dict)
        {
            var map = new Dictionary<string, RedcapDataDictionaryDto>(StringComparer.OrdinalIgnoreCase);
            if (dict == null) return map;
            foreach (var d in dict)
            {
                if (!string.IsNullOrWhiteSpace(d.FieldName) && !map.ContainsKey(d.FieldName))
                    map[d.FieldName.Trim()] = d;
            }
            return map;
        }

        private static string AddParam(List<SqlParameter> parms, string prefix, ref int counter, object value)
        {
            string name = prefix + (counter++);
            parms.Add(new SqlParameter(name.TrimStart('@'), value ?? DBNull.Value));
            return name;
        }

        private static string CompileNode(
            IndicatorFilterNode node,
            string scope,
            int depth,
            Dictionary<string, RedcapDataDictionaryDto> dictMap,
            List<SqlParameter> parms,
            string prefix,
            ref int counter)
        {
            if (node == null) return null;
            if (depth > MaxDepth)
                throw new ArgumentException("Bộ lọc lồng nhau vượt quá giới hạn tối đa " + MaxDepth + " tầng.");

            var parts = new List<string>();

            if (node.All != null && node.All.Count > 0)
            {
                var sub = new List<string>();
                foreach (var c in node.All)
                {
                    var s = CompileNode(c, scope, depth + 1, dictMap, parms, prefix, ref counter);
                    if (!string.IsNullOrWhiteSpace(s)) sub.Add(s);
                }
                if (sub.Count > 0)
                    parts.Add("(" + string.Join(" AND ", sub) + ")");
            }

            if (node.Any != null && node.Any.Count > 0)
            {
                var sub = new List<string>();
                foreach (var c in node.Any)
                {
                    var s = CompileNode(c, scope, depth + 1, dictMap, parms, prefix, ref counter);
                    if (!string.IsNullOrWhiteSpace(s)) sub.Add(s);
                }
                if (sub.Count > 0)
                    parts.Add("(" + string.Join(" OR ", sub) + ")");
            }

            if (node.Not != null)
            {
                var inner = CompileNode(node.Not, scope, depth + 1, dictMap, parms, prefix, ref counter);
                if (!string.IsNullOrWhiteSpace(inner))
                    parts.Add("(NOT " + inner + ")");
            }

            if (!string.IsNullOrWhiteSpace(node.Op))
            {
                parts.Add(CompileLeaf(node, scope, dictMap, parms, prefix, ref counter));
            }

            if (parts.Count == 0) return null;
            return parts.Count == 1 ? parts[0] : "(" + string.Join(" AND ", parts) + ")";
        }

        private static string CompileLeaf(
            IndicatorFilterNode node,
            string scope,
            Dictionary<string, RedcapDataDictionaryDto> dictMap,
            List<SqlParameter> parms,
            string prefix,
            ref int counter)
        {
            string op = node.Op.Trim().ToLowerInvariant();
            if (!AllowedOps.Contains(op))
                throw new ArgumentException("Toán tử không được hỗ trợ: " + node.Op);

            if (op == "complete")
            {
                if (string.IsNullOrWhiteSpace(node.Form))
                    throw new ArgumentException("Toán tử 'complete' yêu cầu chọn tên form.");
                string completeField = node.Form.Trim() + "_complete";
                string pField = AddParam(parms, prefix, ref counter, completeField);
                return WrapExists(scope, "v.FieldName = " + pField + " AND v.ValueText = N'2'");
            }

            if (string.IsNullOrWhiteSpace(node.Field))
                throw new ArgumentException("Điều kiện lọc thiếu tên trường (field).");

            string fieldName = node.Field.Trim();
            if (dictMap.Count > 0 && !dictMap.ContainsKey(fieldName))
                throw new ArgumentException("Trường không tồn tại trong Data Dictionary: " + fieldName);

            string pF = AddParam(parms, prefix, ref counter, fieldName);

            switch (op)
            {
                case "empty":
                    return "NOT " + WrapExists(scope, "v.FieldName = " + pF);

                case "notempty":
                    return WrapExists(scope, "v.FieldName = " + pF);

                case "checked":
                {
                    string choice = ValueToString(node.Value);
                    if (string.IsNullOrEmpty(choice))
                        throw new ArgumentException("Toán tử 'checked' yêu cầu mã lựa chọn.");
                    string pC = AddParam(parms, prefix, ref counter, choice);
                    return WrapExists(scope, "v.FieldName = " + pF + " AND v.ChoiceCode = " + pC);
                }

                case "unchecked":
                {
                    string choice = ValueToString(node.Value);
                    if (string.IsNullOrEmpty(choice))
                        throw new ArgumentException("Toán tử 'unchecked' yêu cầu mã lựa chọn.");
                    string pC = AddParam(parms, prefix, ref counter, choice);
                    return "NOT " + WrapExists(scope, "v.FieldName = " + pF + " AND v.ChoiceCode = " + pC);
                }

                case "eq":
                {
                    string val = ValueToString(node.Value);
                    ValidateChoiceIfApplicable(fieldName, new[] { val }, dictMap);
                    string pV = AddParam(parms, prefix, ref counter, val);
                    return WrapExists(scope, "v.FieldName = " + pF + " AND v.ValueText = " + pV);
                }

                case "ne":
                {
                    string val = ValueToString(node.Value);
                    string pV = AddParam(parms, prefix, ref counter, val);
                    return "NOT " + WrapExists(scope, "v.FieldName = " + pF + " AND v.ValueText = " + pV);
                }

                case "in":
                case "nin":
                {
                    var list = ValueToList(node.Value);
                    if (list.Count == 0)
                        throw new ArgumentException("Toán tử '" + op + "' yêu cầu danh sách giá trị.");
                    ValidateChoiceIfApplicable(fieldName, list, dictMap);
                    var pNames = new List<string>(list.Count);
                    foreach (var v in list)
                        pNames.Add(AddParam(parms, prefix, ref counter, v));
                    string expr = WrapExists(scope, "v.FieldName = " + pF + " AND v.ValueText IN (" + string.Join(",", pNames) + ")");
                    return op == "in" ? expr : "NOT " + expr;
                }

                case "contains":
                {
                    string val = ValueToString(node.Value);
                    string pV = AddParam(parms, prefix, ref counter, "%" + val + "%");
                    return WrapExists(scope, "v.FieldName = " + pF + " AND v.ValueText LIKE " + pV);
                }

                case "gt":
                case "gte":
                case "lt":
                case "lte":
                {
                    string sqlOp = op == "gt" ? ">" : (op == "gte" ? ">=" : (op == "lt" ? "<" : "<="));
                    decimal num;
                    DateTime dt;
                    string raw = ValueToString(node.Value);
                    if (decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out num))
                    {
                        string pN = AddParam(parms, prefix, ref counter, num);
                        return WrapExists(scope, "v.FieldName = " + pF + " AND v.ValueNum IS NOT NULL AND v.ValueNum " + sqlOp + " " + pN);
                    }
                    if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out dt))
                    {
                        string pD = AddParam(parms, prefix, ref counter, dt);
                        return WrapExists(scope, "v.FieldName = " + pF + " AND v.ValueDate IS NOT NULL AND v.ValueDate " + sqlOp + " " + pD);
                    }
                    throw new ArgumentException("Giá trị '" + raw + "' không phải số hoặc ngày hợp lệ cho toán tử '" + op + "'.");
                }

                case "between":
                {
                    var list = ValueToList(node.Value);
                    if (list.Count != 2)
                        throw new ArgumentException("Toán tử 'between' yêu cầu đúng 2 giá trị [min, max].");
                    decimal n1, n2;
                    DateTime d1, d2;
                    if (decimal.TryParse(list[0], NumberStyles.Number, CultureInfo.InvariantCulture, out n1)
                        && decimal.TryParse(list[1], NumberStyles.Number, CultureInfo.InvariantCulture, out n2))
                    {
                        string p1 = AddParam(parms, prefix, ref counter, n1);
                        string p2 = AddParam(parms, prefix, ref counter, n2);
                        return WrapExists(scope, "v.FieldName = " + pF + " AND v.ValueNum IS NOT NULL AND v.ValueNum BETWEEN " + p1 + " AND " + p2);
                    }
                    if (DateTime.TryParse(list[0], CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out d1)
                        && DateTime.TryParse(list[1], CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out d2))
                    {
                        string p1 = AddParam(parms, prefix, ref counter, d1);
                        string p2 = AddParam(parms, prefix, ref counter, d2.Date.AddDays(1));
                        return WrapExists(scope, "v.FieldName = " + pF + " AND v.ValueDate IS NOT NULL AND v.ValueDate >= " + p1 + " AND v.ValueDate < " + p2);
                    }
                    throw new ArgumentException("Giá trị 'between' không phải cặp số hoặc ngày hợp lệ.");
                }

                default:
                    throw new ArgumentException("Toán tử chưa được cài đặt: " + op);
            }
        }

        private static string WrapExists(string scope, string predicate)
        {
            if (scope == "row")
            {
                return "EXISTS (SELECT 1 FROM dbo.REDCAP_RECORD_VALUE v WHERE v.RawRecordId = r.Id AND " + predicate + ")";
            }

            return "EXISTS (SELECT 1 FROM dbo.REDCAP_RAW_RECORD r2 " +
                   "INNER JOIN dbo.REDCAP_RECORD_VALUE v ON v.RawRecordId = r2.Id " +
                   "WHERE r2.MaDuAn = r.MaDuAn AND r2.Api_Id = r.Api_Id " +
                   "AND r2.RecordId = r.RecordId AND ISNULL(r2.IsDeletedInSource, 0) = 0 AND " + predicate + ")";
        }

        private static void ValidateChoiceIfApplicable(string fieldName, IEnumerable<string> values, Dictionary<string, RedcapDataDictionaryDto> dictMap)
        {
            RedcapDataDictionaryDto field;
            if (!dictMap.TryGetValue(fieldName, out field) || string.IsNullOrWhiteSpace(field.ChoicesJson))
                return;

            var validCodes = ParseValidChoiceCodes(field.ChoicesJson);
            if (validCodes.Count == 0) return;

            foreach (var v in values)
            {
                if (!validCodes.Contains((v ?? string.Empty).Trim()))
                    throw new ArgumentException(string.Format("Giá trị '{0}' không thuộc danh mục mã của trường '{1}'.", v, fieldName));
            }
        }

        private static HashSet<string> ParseValidChoiceCodes(string choicesRaw)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string raw = choicesRaw.Trim();
            if (raw.StartsWith("{"))
            {
                try
                {
                    var jo = JObject.Parse(raw);
                    foreach (var p in jo.Properties()) set.Add(p.Name.Trim());
                }
                catch { }
            }
            else if (raw.StartsWith("["))
            {
                try
                {
                    var ja = JArray.Parse(raw);
                    foreach (var item in ja)
                    {
                        var jo = item as JObject;
                        string c = (jo?["code"] ?? jo?["value"] ?? jo?["Code"])?.ToString();
                        if (!string.IsNullOrWhiteSpace(c)) set.Add(c.Trim());
                    }
                }
                catch { }
            }
            else
            {
                foreach (var seg in raw.Split('|'))
                {
                    int comma = seg.IndexOf(',');
                    if (comma > 0) set.Add(seg.Substring(0, comma).Trim());
                }
            }
            return set;
        }

        private static string ValueToString(object val)
        {
            if (val == null) return string.Empty;
            if (val is JValue jv) return jv.Value?.ToString() ?? string.Empty;
            return val.ToString();
        }

        private static List<string> ValueToList(object val)
        {
            var list = new List<string>();
            if (val == null) return list;
            if (val is JArray ja)
            {
                foreach (var item in ja) list.Add(item?.ToString() ?? string.Empty);
                return list;
            }
            if (val is IEnumerable<string> strs)
                return strs.ToList();
            string s = ValueToString(val);
            if (!string.IsNullOrWhiteSpace(s))
                list.AddRange(s.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
            return list;
        }
    }
}
