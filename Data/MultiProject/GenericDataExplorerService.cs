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
                PageSize = pageSize
            };

            if (string.IsNullOrWhiteSpace(maDuAn))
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

            var rawRecords = _repo.GetRawRecords(maDuAn, query.ApiId, 5000) ?? new List<RedcapRawRecordDto>();
            var dict = _repo.GetLatestDataDictionary(maDuAn, query.ApiId) ?? new List<RedcapDataDictionaryDto>();

            // Build row DTOs with resolved unit + parsed JSON dictionary
            var allRows = new List<GenericExplorerRowDto>(rawRecords.Count);
            var unitsSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var discoveredKeys = new List<string>();
            var discoveredKeySet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rec in rawRecords)
            {
                var unitRes = _unitResolver.Resolve(project, rec);
                string resolvedUnit = unitRes != null && !string.IsNullOrWhiteSpace(unitRes.UnitCode)
                    ? unitRes.UnitCode.Trim()
                    : "ALL";
                unitsSet.Add(resolvedUnit);

                var values = ParsePayloadValues(rec.PayloadJson);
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

            // Columns: prefer Data Dictionary order; fallback to JSON keys
            if (dict.Count > 0)
            {
                var seenFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in dict)
                {
                    if (page.Columns.Count >= MaxDisplayColumns) break;
                    if (string.IsNullOrWhiteSpace(f.FieldName)) continue;
                    if (!seenFields.Add(f.FieldName)) continue;
                    page.Columns.Add(new GenericExplorerColumnDto
                    {
                        FieldName = f.FieldName,
                        FieldLabel = !string.IsNullOrWhiteSpace(f.FieldLabel) ? f.FieldLabel : f.FieldName,
                        FieldType = f.FieldType,
                        FormName = f.FormName
                    });
                }
            }
            else
            {
                foreach (var k in discoveredKeys)
                {
                    page.Columns.Add(new GenericExplorerColumnDto
                    {
                        FieldName = k,
                        FieldLabel = k,
                        FieldType = "text"
                    });
                }
            }

            page.AvailableUnits = unitsSet.OrderBy(u => u, StringComparer.OrdinalIgnoreCase).ToList();

            // Filtering
            IEnumerable<GenericExplorerRowDto> filtered = allRows;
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
                filtered = filtered.Where(r =>
                    ContainsIgnoreCase(r.RecordId, kw) ||
                    ContainsIgnoreCase(r.Dag, kw) ||
                    ContainsIgnoreCase(r.ResolvedUnit, kw) ||
                    ContainsIgnoreCase(r.PayloadJson, kw));
            }

            var filteredList = filtered.ToList();
            page.TotalRows = filteredList.Count;
            page.Rows = filteredList
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .ToList();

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

        private static bool ContainsIgnoreCase(string source, string term)
        {
            return !string.IsNullOrEmpty(source)
                && source.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
