using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Data.MultiProject
{
    public class ProjectUnitResolver : IProjectUnitResolver
    {
        public UnitResolution Resolve(DuAnV2Dto project, RedcapRawRecordDto record)
        {
            if (project == null) return GlobalUnit();

            string dag = record != null ? record.Dag : null;
            IDictionary<string, string> payload = null;

            if (record != null && !string.IsNullOrWhiteSpace(record.PayloadJson))
            {
                try
                {
                    var obj = JObject.Parse(record.PayloadJson);
                    var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var prop in obj.Properties())
                    {
                        dict[prop.Name] = prop.Value == null || prop.Value.Type == JTokenType.Null
                            ? null
                            : (prop.Value.Type == JTokenType.String
                                ? prop.Value.Value<string>()
                                : prop.Value.ToString(Formatting.None));
                    }
                    payload = dict;
                }
                catch { }
            }

            if (payload == null) payload = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            return ResolveFromPayload(project.UnitMappingMode, project.UnitMappingField, dag, payload);
        }

        public UnitResolution ResolveFromPayload(string unitMappingMode, string unitMappingField, string dag, IDictionary<string, string> payload)
        {
            if (payload == null) payload = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string mode = string.IsNullOrWhiteSpace(unitMappingMode) ? UnitMappingMode.None : unitMappingMode.Trim();

            if (string.Equals(mode, UnitMappingMode.Dag, StringComparison.OrdinalIgnoreCase))
            {
                string dagValue = dag;
                if (string.IsNullOrWhiteSpace(dagValue))
                {
                    dagValue = FindCaseInsensitive(payload, "redcap_data_access_group");
                }

                return new UnitResolution
                {
                    UnitCode = dagValue,
                    UnitName = dagValue,
                    MappingMode = UnitMappingMode.Dag,
                    IsGlobal = string.IsNullOrWhiteSpace(dagValue)
                };
            }

            if (string.Equals(mode, UnitMappingMode.FieldName, StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(unitMappingField))
                    return new UnitResolution { MappingMode = UnitMappingMode.FieldName, IsGlobal = true };

                string val = FindCaseInsensitive(payload, unitMappingField.Trim());
                return new UnitResolution
                {
                    UnitCode = val,
                    UnitName = val,
                    MappingMode = UnitMappingMode.FieldName,
                    IsGlobal = string.IsNullOrWhiteSpace(val)
                };
            }

            return GlobalUnit();
        }

        private static UnitResolution GlobalUnit()
        {
            return new UnitResolution
            {
                UnitCode = "ALL",
                UnitName = null,
                MappingMode = UnitMappingMode.None,
                IsGlobal = true
            };
        }

        private static string FindCaseInsensitive(IDictionary<string, string> dict, string key)
        {
            if (dict == null || string.IsNullOrWhiteSpace(key)) return null;
            var comparer = StringComparer.OrdinalIgnoreCase;
            foreach (var kv in dict)
            {
                if (comparer.Equals(kv.Key, key))
                    return kv.Value;
            }
            return null;
        }
    }
}
