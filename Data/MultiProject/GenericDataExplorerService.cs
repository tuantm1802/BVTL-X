using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Data.MultiProject
{
    public class GenericDataExplorerService : IGenericDataExplorerService
    {
        private const int MaxDisplayColumns = 40;

        private readonly IGenericDataExplorerRepository _repo;
        private readonly IProjectManagementRepository _projectRepo;
        private readonly IApiRegistryService _apiRegistry;
        private readonly IProjectUnitResolver _unitResolver;
        private readonly IProjectValidityService _validity;
        private readonly ISecretProtector _secret;

        public GenericDataExplorerService(
            IGenericDataExplorerRepository repo = null,
            IProjectManagementRepository projectRepo = null,
            IApiRegistryService apiRegistry = null,
            IProjectUnitResolver unitResolver = null,
            IProjectValidityService validity = null,
            ISecretProtector secret = null)
        {
            _repo = repo ?? new GenericDataExplorerRepository();
            _projectRepo = projectRepo ?? new ProjectManagementRepository();
            _apiRegistry = apiRegistry ?? new ApiRegistryService();
            _unitResolver = unitResolver ?? new ProjectUnitResolver();
            _validity = validity ?? new ProjectValidityService();
            _secret = secret ?? new SecretProtector();
        }

        public GenericExplorerPageResult QueryRecords(GenericExplorerQuery query)
            => ExecuteQuery(query, maxRowsOverride: null);

        public GenericExplorerPageResult ExportRecords(GenericExplorerQuery query, int maxRows = 5000)
        {
            int safeMax = maxRows > 0 && maxRows <= 50000 ? maxRows : 5000;
            return ExecuteQuery(query, maxRowsOverride: safeMax);
        }

        /// <summary>
        /// DAS-20: Neutralize Excel / CSV formula injection (=, +, -, @, tab, CR).
        /// </summary>
        public static string SanitizeFormulaCell(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            char c = value[0];
            if (c == '=' || c == '+' || c == '-' || c == '@' || c == '\t' || c == '\r')
                return "'" + value;
            return value;
        }

        private GenericExplorerPageResult ExecuteQuery(GenericExplorerQuery query, int? maxRowsOverride)
        {
            if (query == null) query = new GenericExplorerQuery();
            string maDuAn = (query.MaDuAn ?? string.Empty).Trim();
            int pageSize = query.PageSize < 1 ? 25 : (query.PageSize > 200 ? 200 : query.PageSize);
            int pageIndex = query.PageIndex < 1 ? 1 : query.PageIndex;

            var page = new GenericExplorerPageResult
            {
                MaDuAn = maDuAn,
                ApiId = query.ApiId,
                PageIndex = pageIndex,
                PageSize = maxRowsOverride ?? pageSize,
                ShowLabels = query.ShowLabels,
                ExportRowLimit = maxRowsOverride ?? 5000
            };

            if (string.IsNullOrWhiteSpace(maDuAn))
                return page;

            // Fail-closed: explicit empty AllowedUnits list returns zero rows
            if (query.AllowedUnits != null && query.AllowedUnits.Count == 0)
                return page;

            var project = _projectRepo.GetProjectByCode(maDuAn);
            if (project != null)
            {
                page.ProjectType = project.ProjectType;
                page.UnitMappingMode = project.UnitMappingMode ?? UnitMappingMode.None;
            }
            else
            {
                page.UnitMappingMode = UnitMappingMode.None;
            }

            try
            {
                page.AvailableApis = _apiRegistry.GetApisByProject(maDuAn) ?? new List<ApiRegistryItemDto>();
            }
            catch
            {
                page.AvailableApis = new List<ApiRegistryItemDto>();
            }

            var dict = _repo.GetLatestDataDictionary(maDuAn, query.ApiId) ?? new List<RedcapDataDictionaryDto>();
            page.AvailableForms = dict
                .Select(d => d.FormName)
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var choiceLookup = BuildChoiceLookup(dict);

            // Try SQL-paged repository path first (v2.1); fallback to legacy GetRawRecords for older fakes
            var sqlPaged = _repo.QueryRawRecordsPaged(query, maxRowsOverride);
            List<RedcapRawRecordDto> rawRecords;
            bool alreadyPagedInSql = sqlPaged != null;

            if (alreadyPagedInSql)
            {
                rawRecords = sqlPaged.Rows ?? new List<RedcapRawRecordDto>();
                page.TotalRows = sqlPaged.TotalRows;
            }
            else
            {
                rawRecords = _repo.GetRawRecords(maDuAn, query.ApiId, maxRowsOverride ?? 5000) ?? new List<RedcapRawRecordDto>();
            }

            // Build row DTOs with resolved unit + parsed JSON dictionary (MaskPiiInExplorer = false per Q6)
            var allRows = new List<GenericExplorerRowDto>(rawRecords.Count);
            var unitsSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var discoveredKeys = new List<string>();
            var discoveredKeySet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rec in rawRecords)
            {
                string resolvedUnit = !string.IsNullOrWhiteSpace(rec.UnitCode)
                    ? rec.UnitCode.Trim()
                    : null;
                if (resolvedUnit == null)
                {
                    var unitRes = _unitResolver.Resolve(project, rec);
                    resolvedUnit = unitRes != null && !string.IsNullOrWhiteSpace(unitRes.UnitCode)
                        ? unitRes.UnitCode.Trim()
                        : "ALL";
                }
                unitsSet.Add(resolvedUnit);

                var values = ParsePayloadValues(rec.PayloadJson);
                if (query.ShowLabels && choiceLookup.Count > 0)
                {
                    ApplyChoiceLabels(values, choiceLookup);
                }

                if (dict.Count == 0 && discoveredKeys.Count < MaxDisplayColumns)
                {
                    foreach (var k in values.Keys)
                    {
                        if (discoveredKeys.Count >= MaxDisplayColumns) break;
                        if (discoveredKeySet.Add(k))
                            discoveredKeys.Add(k);
                    }
                }

                allRows.Add(new GenericExplorerRowDto
                {
                    Id = rec.Id,
                    ApiId = rec.Api_Id,
                    RecordId = rec.RecordId,
                    EventName = rec.EventName ?? string.Empty,
                    RepeatInstrument = rec.RepeatInstrument ?? string.Empty,
                    RepeatInstance = rec.RepeatInstance,
                    Dag = rec.Dag,
                    ResolvedUnit = resolvedUnit,
                    FormCompleteStatus = rec.FormCompleteStatus,
                    SyncedAt = rec.SyncedAt,
                    PayloadJson = rec.PayloadJson,
                    Values = values
                });
            }

            // Selected fields & form filter for display columns
            var selectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(query.SelectedFields))
            {
                foreach (var sf in query.SelectedFields.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var trimmed = sf.Trim();
                    if (trimmed.Length > 0) selectedSet.Add(trimmed);
                }
            }

            if (dict.Count > 0)
            {
                var seenFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                IEnumerable<RedcapDataDictionaryDto> dictCols = dict;
                if (!string.IsNullOrWhiteSpace(query.FormFilter))
                {
                    string ff = query.FormFilter.Trim();
                    dictCols = dictCols.Where(f => string.Equals(f.FormName, ff, StringComparison.OrdinalIgnoreCase));
                }
                if (selectedSet.Count > 0)
                {
                    dictCols = dictCols.Where(f => selectedSet.Contains(f.FieldName));
                }

                foreach (var f in dictCols)
                {
                    if (selectedSet.Count == 0 && page.Columns.Count >= MaxDisplayColumns) break;
                    if (string.IsNullOrWhiteSpace(f.FieldName)) continue;
                    if (!seenFields.Add(f.FieldName)) continue;
                    page.Columns.Add(new GenericExplorerColumnDto
                    {
                        FieldName = f.FieldName,
                        FieldLabel = !string.IsNullOrWhiteSpace(f.FieldLabel) ? f.FieldLabel : f.FieldName,
                        FieldType = f.FieldType,
                        FormName = f.FormName,
                        ChoicesJson = f.ChoicesJson,
                        IsIdentifier = f.IsIdentifier == true,
                        FieldOrder = f.FieldOrder
                    });
                }
            }
            else
            {
                foreach (var k in discoveredKeys)
                {
                    if (selectedSet.Count > 0 && !selectedSet.Contains(k)) continue;
                    page.Columns.Add(new GenericExplorerColumnDto
                    {
                        FieldName = k,
                        FieldLabel = k,
                        FieldType = "text"
                    });
                }
            }

            if (query.AllowedUnits != null && query.AllowedUnits.Count > 0)
                page.AvailableUnits = query.AllowedUnits.OrderBy(u => u, StringComparer.OrdinalIgnoreCase).ToList();
            else
                page.AvailableUnits = unitsSet.OrderBy(u => u, StringComparer.OrdinalIgnoreCase).ToList();

            if (alreadyPagedInSql)
            {
                page.Rows = allRows;
                page.ExportCsvRecommended = page.TotalRows > 5000;
                return page;
            }

            // Legacy in-memory fallback (for older unit test fakes returning null from QueryRawRecordsPaged)
            IEnumerable<GenericExplorerRowDto> filtered = allRows;
            if (query.AllowedUnits != null && query.AllowedUnits.Count > 0)
            {
                var allowSet = new HashSet<string>(query.AllowedUnits, StringComparer.OrdinalIgnoreCase);
                filtered = filtered.Where(r => allowSet.Contains(r.ResolvedUnit ?? string.Empty));
            }
            if (!string.IsNullOrWhiteSpace(query.UnitFilter))
            {
                string uf = query.UnitFilter.Trim();
                filtered = filtered.Where(r => string.Equals(r.ResolvedUnit, uf, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(query.CompleteStatus))
            {
                string cs = query.CompleteStatus.Trim();
                filtered = filtered.Where(r => string.Equals(r.FormCompleteStatus, cs, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(query.Keyword))
            {
                string kw = query.Keyword.Trim();
                if (!string.IsNullOrWhiteSpace(query.SearchField))
                {
                    string sf = query.SearchField.Trim();
                    filtered = filtered.Where(r => r.Values != null && r.Values.TryGetValue(sf, out var fv) && ContainsIgnoreCase(fv, kw));
                }
                else
                {
                    filtered = filtered.Where(r =>
                        ContainsIgnoreCase(r.RecordId, kw) ||
                        ContainsIgnoreCase(r.Dag, kw) ||
                        ContainsIgnoreCase(r.ResolvedUnit, kw) ||
                        ContainsIgnoreCase(r.PayloadJson, kw));
                }
            }

            var filteredList = filtered.ToList();
            page.TotalRows = filteredList.Count;
            page.ExportCsvRecommended = page.TotalRows > 5000;
            page.Rows = maxRowsOverride.HasValue
                ? filteredList.Take(maxRowsOverride.Value).ToList()
                : filteredList.Skip((pageIndex - 1) * pageSize).Take(pageSize).ToList();

            return page;
        }

        public ProjectFreshnessDto GetProjectFreshness(string maDuAn, DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            var dto = new ProjectFreshnessDto
            {
                MaDuAn = (maDuAn ?? string.Empty).Trim(),
                FreshnessLevel = "Never"
            };

            if (string.IsNullOrWhiteSpace(dto.MaDuAn))
                return dto;

            try
            {
                var apis = _apiRegistry.GetApisByProject(dto.MaDuAn) ?? new List<ApiRegistryItemDto>();
                dto.ActiveApiCount = apis.Count(a => a.IsActive);
            }
            catch { }

            dto.RawRecordCount = _repo.CountRawRecords(dto.MaDuAn);

            var logs = _repo.GetRecentSyncLogs(dto.MaDuAn, 10) ?? new List<SyncLogEntry>();
            var latestSuccess = logs.FirstOrDefault(l => string.Equals(l.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase));
            var latestAny = logs.FirstOrDefault();

            if (latestSuccess != null)
            {
                dto.LastSyncTime = latestSuccess.StartedAt;
                dto.LastSyncStatus = latestSuccess.Status;
            }
            else if (latestAny != null)
            {
                dto.LastSyncTime = latestAny.StartedAt;
                dto.LastSyncStatus = latestAny.Status;
            }
            else
            {
                var latestRaw = (_repo.GetRawRecords(dto.MaDuAn, null, 1) ?? new List<RedcapRawRecordDto>()).FirstOrDefault();
                if (latestRaw != null && latestRaw.SyncedAt.HasValue)
                {
                    dto.LastSyncTime = latestRaw.SyncedAt.Value;
                    dto.LastSyncStatus = "SYNCED";
                }
            }

            if (dto.LastSyncTime.HasValue)
            {
                double hours = Math.Max(0, (evalTime - dto.LastSyncTime.Value).TotalHours);
                dto.HoursSinceSync = Math.Round(hours, 1);
                if (hours <= 24) dto.FreshnessLevel = "Fresh";
                else if (hours <= 72) dto.FreshnessLevel = "Stale";
                else dto.FreshnessLevel = "Outdated";
            }

            return dto;
        }

        public List<ProjectNotificationItemDto> GetProjectNotifications(
            string maDuAn,
            bool isAdmin = false,
            int limit = 30,
            DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            var items = new List<ProjectNotificationItemDto>();
            string code = (maDuAn ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(code)) return items;

            // 1. Live lifecycle status alert
            var project = _projectRepo.GetProjectByCode(code);
            if (project != null)
            {
                var v = _validity.Evaluate(project, isAdmin, evalTime);
                if (v != null)
                {
                    if (string.Equals(v.EffectiveLifecycleStatus, LifecycleStatus.Expired, StringComparison.OrdinalIgnoreCase))
                    {
                        items.Add(new ProjectNotificationItemDto
                        {
                            Id = $"LC-EXP-{code}",
                            MaDuAn = code,
                            Category = "LIFECYCLE",
                            Severity = "ERROR",
                            Title = $"Dự án {code} đã hết hạn",
                            Message = "Chế độ Mode A: chỉ đọc và tải báo cáo khóa sổ; thao tác ghi/đồng bộ đã bị khóa.",
                            CreatedAt = evalTime
                        });
                    }
                    else if (string.Equals(v.EffectiveLifecycleStatus, LifecycleStatus.GracePeriod, StringComparison.OrdinalIgnoreCase))
                    {
                        items.Add(new ProjectNotificationItemDto
                        {
                            Id = $"LC-GRC-{code}",
                            MaDuAn = code,
                            Category = "LIFECYCLE",
                            Severity = "WARNING",
                            Title = $"Dự án {code} đang trong thời gian ân hạn",
                            Message = "Vui lòng gia hạn dự án trước khi kết thúc thời gian ân hạn.",
                            CreatedAt = evalTime
                        });
                    }
                    else if (string.Equals(v.EffectiveLifecycleStatus, LifecycleStatus.ExpiringSoon, StringComparison.OrdinalIgnoreCase))
                    {
                        items.Add(new ProjectNotificationItemDto
                        {
                            Id = $"LC-SOON-{code}",
                            MaDuAn = code,
                            Category = "LIFECYCLE",
                            Severity = "WARNING",
                            Title = $"Dự án {code} sắp hết hạn (còn {v.DaysUntilExpiry ?? 0} ngày)",
                            Message = project.EndDate.HasValue
                                ? $"Ngày hết hạn: {project.EndDate.Value:dd/MM/yyyy}."
                                : "Vui lòng kiểm tra thời hạn dự án.",
                            CreatedAt = evalTime
                        });
                    }
                }
            }

            // 2. Recent sync failures / skipped entries (redacted)
            var syncLogs = _repo.GetRecentSyncLogs(code, 15) ?? new List<SyncLogEntry>();
            foreach (var log in syncLogs)
            {
                if (string.Equals(log.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                    continue;

                bool isError = string.Equals(log.Status, "FAILED", StringComparison.OrdinalIgnoreCase);
                items.Add(new ProjectNotificationItemDto
                {
                    Id = $"SYNC-{log.ApiCode}-{log.StartedAt.Ticks}",
                    MaDuAn = code,
                    Category = "SYNC",
                    Severity = isError ? "ERROR" : "WARNING",
                    Title = $"Đồng bộ {log.ApiCode}: {log.Status}",
                    Message = _secret.RedactText(log.Message ?? string.Empty),
                    CreatedAt = log.StartedAt
                });
            }

            // 3. Recent lifecycle audit events
            var audits = _repo.GetRecentLifecycleAudits(code, 10) ?? new List<AuditLogDto>();
            foreach (var a in audits)
            {
                items.Add(new ProjectNotificationItemDto
                {
                    Id = $"AUD-{a.Id}",
                    MaDuAn = code,
                    Category = "AUDIT",
                    Severity = "INFO",
                    Title = a.ActionCode ?? "LIFECYCLE_EVENT",
                    Message = _secret.RedactText(a.DetailRedacted ?? string.Empty),
                    CreatedAt = a.CreatedDate
                });
            }

            int safeLimit = limit > 0 && limit <= 100 ? limit : 30;
            return items
                .OrderByDescending(i => i.CreatedAt)
                .Take(safeLimit)
                .ToList();
        }

        private static Dictionary<string, string> ParsePayloadValues(string payloadJson)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(payloadJson)) return dict;
            try
            {
                var obj = JObject.Parse(payloadJson);
                foreach (var prop in obj.Properties())
                {
                    dict[prop.Name] = prop.Value == null || prop.Value.Type == JTokenType.Null
                        ? string.Empty
                        : (prop.Value.Type == JTokenType.String
                            ? prop.Value.Value<string>()
                            : prop.Value.ToString(Formatting.None));
                }
            }
            catch { }
            return dict;
        }

        private static Dictionary<string, Dictionary<string, string>> BuildChoiceLookup(List<RedcapDataDictionaryDto> dict)
        {
            var map = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (dict == null) return map;

            foreach (var f in dict)
            {
                if (string.IsNullOrWhiteSpace(f.FieldName) || string.IsNullOrWhiteSpace(f.ChoicesJson))
                    continue;

                var choices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string raw = f.ChoicesJson.Trim();

                // Support both JSON dict/array (from API) and REDCap pipe format "1, Nam | 2, Nữ"
                if (raw.StartsWith("{"))
                {
                    try
                    {
                        var jo = JObject.Parse(raw);
                        foreach (var p in jo.Properties())
                            choices[p.Name.Trim()] = p.Value?.ToString() ?? p.Name;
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
                            if (jo == null) continue;
                            string code = (jo["code"] ?? jo["value"] ?? jo["Code"])?.ToString();
                            string label = (jo["label"] ?? jo["text"] ?? jo["Label"])?.ToString();
                            if (!string.IsNullOrWhiteSpace(code))
                                choices[code.Trim()] = label ?? code;
                        }
                    }
                    catch { }
                }
                else
                {
                    foreach (var seg in raw.Split('|'))
                    {
                        int comma = seg.IndexOf(',');
                        if (comma <= 0) continue;
                        string code = seg.Substring(0, comma).Trim();
                        string label = seg.Substring(comma + 1).Trim();
                        if (code.Length > 0) choices[code] = label;
                    }
                }

                if (choices.Count > 0)
                    map[f.FieldName] = choices;
            }

            return map;
        }

        private static void ApplyChoiceLabels(Dictionary<string, string> values, Dictionary<string, Dictionary<string, string>> choiceLookup)
        {
            var keys = values.Keys.ToList();
            foreach (var k in keys)
            {
                string val = values[k];
                if (string.IsNullOrWhiteSpace(val)) continue;

                Dictionary<string, string> choices;
                if (choiceLookup.TryGetValue(k, out choices))
                {
                    string lbl;
                    if (choices.TryGetValue(val.Trim(), out lbl) && !string.IsNullOrEmpty(lbl))
                        values[k] = lbl;
                    continue;
                }

                // Handle checkbox keys: field___code -> "Có" / label
                int cbIdx = k.IndexOf("___", StringComparison.Ordinal);
                if (cbIdx > 0)
                {
                    string baseField = k.Substring(0, cbIdx);
                    string code = k.Substring(cbIdx + 3);
                    if (val == "1" && choiceLookup.TryGetValue(baseField, out choices) && choices.TryGetValue(code, out var cbLabel))
                    {
                        values[k] = cbLabel;
                    }
                }
            }
        }

        private static bool ContainsIgnoreCase(string source, string term)
        {
            return !string.IsNullOrEmpty(source)
                && source.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
