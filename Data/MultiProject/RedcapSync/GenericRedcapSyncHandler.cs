using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using log4net;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Data.MultiProject.RedcapSync
{
    public class GenericRedcapSyncHandler : IRedcapSyncHandler
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private static readonly string[] LegacyPrefixes = { "BVTL_", "CD43_", "CH07_", "VIIV_", "CD45_" };
        private static readonly string[] LegacyExactNames = { "PhieuXuatNhap", "ChiTietPhieuXuatNhap" };

        private readonly IApiBase _apiBase;
        private readonly IGenericRedcapRepository _repo;
        private readonly IApiRegistryRepository _apiRegistryRepo;
        private readonly ISecretProtector _secrets;
        private readonly IRedcapDiscoveryRepository _profileRepo;
        private readonly IProjectManagementRepository _projectRepo;
        private readonly IProjectUnitResolver _unitResolver;
        private readonly IApiRegistryService _apiRegistryService;
        private readonly IProjectUnitRepository _unitRepo;
        private readonly IRedcapDqIssueRepository _dqIssueRepo;

        public GenericRedcapSyncHandler(
            IApiBase apiBase,
            IGenericRedcapRepository repo,
            IApiRegistryRepository apiRegistryRepo,
            ISecretProtector secrets,
            IRedcapDiscoveryRepository profileRepo = null,
            IProjectManagementRepository projectRepo = null,
            IProjectUnitResolver unitResolver = null,
            IApiRegistryService apiRegistryService = null,
            IProjectUnitRepository unitRepo = null,
            IRedcapDqIssueRepository dqIssueRepo = null)
        {
            _apiBase = apiBase;
            _repo = repo;
            _apiRegistryRepo = apiRegistryRepo;
            _secrets = secrets;
            _profileRepo = profileRepo;
            _projectRepo = projectRepo;
            _unitResolver = unitResolver ?? new ProjectUnitResolver();
            _apiRegistryService = apiRegistryService;
            _unitRepo = unitRepo;
            _dqIssueRepo = dqIssueRepo;
        }

        public bool CanHandle(RedcapSyncContext ctx)
        {
            if (ctx == null) return false;
            if (string.Equals(ctx.ProjectType, ProjectType.GenericRedcap, StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(ctx.ProjectType, ProjectType.DreamH, StringComparison.OrdinalIgnoreCase)
                || string.Equals(ctx.ProjectType, ProjectType.Legacy, StringComparison.OrdinalIgnoreCase))
                return false;
            if (ctx.TableNames == null || !ctx.TableNames.Any()) return true;
            return !ctx.TableNames.Any(t =>
                t != null &&
                (LegacyPrefixes.Any(p => t.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                 || LegacyExactNames.Any(n => string.Equals(t, n, StringComparison.OrdinalIgnoreCase))));
        }

        public async Task<RedcapSyncExecutionResult> SyncAsync(RedcapSyncContext ctx)
        {
            var sw = Stopwatch.StartNew();
            var result = new RedcapSyncExecutionResult();

            if (ctx == null || ctx.ApiId <= 0)
            {
                result.Success = false;
                result.MessageRedacted = "Invalid Api_Id (<= 0) for generic REDCap sync.";
                return result;
            }

            try
            {
                // Resolve RecordIdField and IsLongitudinal from stored profile
                string recordIdField = ctx.RecordIdField;
                bool isLongitudinal = ctx.IsLongitudinal;
                RedcapProjectProfileDto profile = null;
                try
                {
                    if (_profileRepo != null)
                    {
                        profile = _profileRepo.GetProfile(ctx.ApiId);
                        if (profile != null)
                        {
                            if (!string.IsNullOrWhiteSpace(profile.RecordIdField))
                                recordIdField = profile.RecordIdField;
                            isLongitudinal = profile.IsLongitudinal;
                        }
                    }
                }
                catch (Exception exProfile)
                {
                    log.Warn("Profile load non-fatal: " + _secrets.RedactText(exProfile.Message));
                }

                if (string.IsNullOrWhiteSpace(recordIdField)) recordIdField = "record_id";
                bool hasDag = profile != null
                    && !string.IsNullOrWhiteSpace(profile.DagsJson)
                    && profile.DagsJson.Trim() != "[]";
                bool exportDags = ctx.ExportDataAccessGroups || hasDag;
                int batchSize = ctx.BatchSize > 0 ? ctx.BatchSize : 500;
                bool isReport = string.Equals(ctx.ExportMode, "REPORT", StringComparison.OrdinalIgnoreCase);
                bool isIncr = ctx.IncrementalEnabled
                    && ctx.IncrementalCursor.HasValue
                    && !isReport
                    && string.IsNullOrWhiteSpace(ctx.FilterLogic);
                string syncMode = isIncr ? "INCR" : "FULL";

                result.SyncMode = syncMode;

                if (isReport)
                {
                    await RunReportMode(ctx, result, exportDags);
                }
                else
                {
                    await RunRecordBatchMode(ctx, result, recordIdField, isLongitudinal, exportDags, batchSize, isIncr, syncMode);
                }

                // Update cursors on success
                if (result.Success)
                {
                    try
                    {
                        DateTime? newCursor = DateTime.Now;
                        DateTime? newFullSync = isIncr ? (DateTime?)null : DateTime.Now;
                        _apiRegistryRepo?.UpdateApiSyncCursors(ctx.ApiId, newCursor, newFullSync);
                    }
                    catch (Exception exCursor)
                    {
                        log.Warn("UpdateApiSyncCursors non-fatal: " + _secrets.RedactText(exCursor.Message));
                    }
                }
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.MessageRedacted = Redact500(_secrets, "GenericRedcapSyncHandler error: " + ex.Message);
                log.Error("GenericRedcapSyncHandler.SyncAsync error: " + _secrets.RedactText(ex.Message));
            }

            sw.Stop();
            result.DurationMs = sw.ElapsedMilliseconds;
            return result;
        }

        private async Task RunReportMode(RedcapSyncContext ctx, RedcapSyncExecutionResult result, bool exportDags)
        {
            var options = BuildOptions(ctx, recordIdField: "record_id", exportDags: exportDags);
            options.ExportMode = "REPORT";

            var response = await _apiBase.PostRedcapAsync(options);
            if (!IsHttpOk(response))
            {
                string errBody = response?.Content != null ? await response.Content.ReadAsStringAsync() : "";
                result.Success = false;
                result.MessageRedacted = Redact500(_secrets,
                    string.Format("REDCap API {0} for {1}{2}",
                        response?.StatusCode.ToString() ?? "null",
                        ctx.MaDuAn,
                        string.IsNullOrWhiteSpace(errBody) ? "" : ": " + errBody));
                return;
            }

            var body = await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(body)) { result.Success = true; result.MessageRedacted = "Empty response from REDCap."; return; }
            if (IsRedcapError(body)) { result.Success = false; result.MessageRedacted = Redact500(_secrets, "REDCap error for " + ctx.MaDuAn + ": " + body); return; }

            List<JObject> rawRecords;
            try { rawRecords = JsonConvert.DeserializeObject<List<JObject>>(body); }
            catch (Exception exP) { result.Success = false; result.MessageRedacted = Redact500(_secrets, "JSON parse: " + exP.Message); return; }

            if (rawRecords == null || !rawRecords.Any()) { result.Success = true; result.MessageRedacted = "No records."; return; }
            result.RecordsFetched = rawRecords.Count;

            var dtos = ParseDtos(rawRecords, ctx, "record_id", false);
            var upsertResult = _repo.UpsertBatch(ctx.MaDuAn, ctx.ApiId, dtos);
            result.RecordsInserted += upsertResult.Inserted;
            result.RecordsUpdated += upsertResult.Updated;
            result.RecordsSkipped += upsertResult.Skipped;
            result.BatchCount = 1;

            RunDq(ctx, rawRecords, result);
            result.Success = true;
            result.MessageRedacted = FormatOkMsg(result);
        }

        private async Task RunRecordBatchMode(RedcapSyncContext ctx, RedcapSyncExecutionResult result,
            string recordIdField, bool isLongitudinal, bool exportDags, int batchSize, bool isIncr, string syncMode)
        {
            List<string> allRecordIds = null;
            string dateRangeBegin = null;

            if (isIncr)
            {
                // INCR: use dateRangeBegin (-60 min safety window), no need for KeysOnly pre-pull
                var cursor = ctx.IncrementalCursor.Value.AddMinutes(-60);
                dateRangeBegin = cursor.ToString("yyyy-MM-dd HH:mm");
            }
            else
            {
                // FULL: KeysOnly pull to get record IDs
                try
                {
                    var keysOptions = BuildOptions(ctx, recordIdField, exportDags);
                    keysOptions.KeysOnly = true;
                    var keysResp = await _apiBase.PostRedcapAsync(keysOptions);
                    if (!IsHttpOk(keysResp))
                    {
                        string errBody = keysResp?.Content != null ? await keysResp.Content.ReadAsStringAsync() : "";
                        result.Success = false;
                        result.MessageRedacted = Redact500(_secrets,
                            string.Format("KeysOnly REDCap {0} for {1}{2}",
                                keysResp?.StatusCode.ToString() ?? "null",
                                ctx.MaDuAn,
                                string.IsNullOrWhiteSpace(errBody) ? "" : ": " + errBody));
                        return;
                    }
                    var keysBody = await keysResp.Content.ReadAsStringAsync();
                    if (string.IsNullOrWhiteSpace(keysBody))
                    {
                        result.Success = true;
                        result.MessageRedacted = "No records returned from REDCap.";
                        result.BatchCount = 0;
                        return;
                    }
                    if (IsRedcapError(keysBody))
                    {
                        result.Success = false;
                        result.MessageRedacted = Redact500(_secrets, "REDCap error for " + ctx.MaDuAn + ": " + keysBody);
                        return;
                    }

                    var keyRecs = JsonConvert.DeserializeObject<List<JObject>>(keysBody);
                    allRecordIds = keyRecs?
                        .Select(j => GetStr(j.ToObject<Dictionary<string, object>>(), recordIdField))
                        .Where(id => !string.IsNullOrEmpty(id))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    if (allRecordIds == null || allRecordIds.Count == 0)
                    {
                        result.Success = true;
                        result.MessageRedacted = "No records returned from REDCap.";
                        result.BatchCount = 0;
                        return;
                    }
                }
                catch (Exception exKeys)
                {
                    log.Warn("KeysOnly pre-pull non-fatal, falling back to full pull: " + _secrets.RedactText(exKeys.Message));
                }

                // Schema drift check (FULL, best-effort, non-fatal)
                if (_apiRegistryService != null)
                {
                    try
                    {
                        var driftRes = await _apiRegistryService.SyncDataDictionaryAndDetectDriftAsync(
                            ctx.ApiId, "SYSTEM_SYNC", null, null);
                        if (driftRes != null && driftRes.Success && driftRes.Data != null && driftRes.Data.HasDrift)
                        {
                            log.WarnFormat("[SchemaDrift][{0}][{1}] Data Dictionary drift detected during FULL sync.", ctx.MaDuAn, ctx.ApiId);
                        }
                    }
                    catch (Exception exDrift)
                    {
                        log.Warn("Schema drift check non-fatal: " + _secrets.RedactText(exDrift.Message));
                    }
                }
            }

            // Build batches
            var presentKeys = new List<string>();
            bool allBatchesOk = true;
            int batchCount = 0;
            var allRawRecords = new List<JObject>();

            if (allRecordIds != null && allRecordIds.Count > 0)
            {
                // Batch by record IDs
                for (int offset = 0; offset < allRecordIds.Count; offset += batchSize)
                {
                    var batchIds = allRecordIds.Skip(offset).Take(batchSize).ToList();
                    var batchOk = await FetchAndUpsertBatch(ctx, result, recordIdField, isLongitudinal, exportDags,
                        batchIds, null, presentKeys, allRawRecords);
                    batchCount++;
                    if (!batchOk) allBatchesOk = false;
                }
            }
            else
            {
                // No KeysOnly pre-pull or INCR mode: single call
                var batchOk = await FetchAndUpsertBatch(ctx, result, recordIdField, isLongitudinal, exportDags,
                    null, dateRangeBegin, presentKeys, allRawRecords);
                batchCount = 1;
                if (!batchOk) allBatchesOk = false;
            }

            result.BatchCount = batchCount;

            // Mark deleted only on FULL + all batches succeeded + no FilterLogic (partial pull)
            if (!isIncr && allBatchesOk && presentKeys.Count > 0 && string.IsNullOrWhiteSpace(ctx.FilterLogic))
            {
                result.RecordsMarkedDeleted = _repo.MarkDeletedExcept(ctx.MaDuAn, ctx.ApiId, presentKeys);
            }

            // DQ validation
            if (allRawRecords.Any())
            {
                RunDq(ctx, allRawRecords, result);
            }

            result.Success = allBatchesOk;
            if (allBatchesOk)
            {
                result.MessageRedacted = FormatOkMsg(result);
            }
            else if (string.IsNullOrWhiteSpace(result.MessageRedacted))
            {
                result.MessageRedacted = Redact500(_secrets, "One or more batches failed for " + ctx.MaDuAn);
            }
        }

        private async Task<bool> FetchAndUpsertBatch(
            RedcapSyncContext ctx,
            RedcapSyncExecutionResult result,
            string recordIdField,
            bool isLongitudinal,
            bool exportDags,
            List<string> recordIds,
            string dateRangeBegin,
            List<string> presentKeys,
            List<JObject> allRawRecords)
        {
            try
            {
                var options = BuildOptions(ctx, recordIdField, exportDags);
                options.ExportMode = "RECORD";
                if (recordIds != null && recordIds.Count > 0)
                    options.Records = recordIds;
                if (!string.IsNullOrWhiteSpace(dateRangeBegin))
                    options.DateRangeBegin = dateRangeBegin;

                var response = await _apiBase.PostRedcapAsync(options);
                if (!IsHttpOk(response))
                {
                    string errBody = response?.Content != null ? await response.Content.ReadAsStringAsync() : "";
                    var msg = Redact500(_secrets, string.Format("Batch HTTP {0} for {1}{2}",
                        response?.StatusCode.ToString() ?? "null",
                        ctx.MaDuAn,
                        string.IsNullOrWhiteSpace(errBody) ? "" : ": " + errBody));
                    if (string.IsNullOrWhiteSpace(result.MessageRedacted)) result.MessageRedacted = msg;
                    log.Warn(msg);
                    return false;
                }

                var body = await response.Content.ReadAsStringAsync();
                if (string.IsNullOrWhiteSpace(body)) return true;
                if (IsRedcapError(body))
                {
                    var msg = Redact500(_secrets, "REDCap error for " + ctx.MaDuAn + ": " + body);
                    if (string.IsNullOrWhiteSpace(result.MessageRedacted)) result.MessageRedacted = msg;
                    log.Warn(msg);
                    return false;
                }

                List<JObject> rawRecords;
                try { rawRecords = JsonConvert.DeserializeObject<List<JObject>>(body); }
                catch (Exception exP)
                {
                    var msg = Redact500(_secrets, "Batch JSON parse error: " + exP.Message);
                    if (string.IsNullOrWhiteSpace(result.MessageRedacted)) result.MessageRedacted = msg;
                    log.Warn(msg);
                    return false;
                }

                if (rawRecords == null || !rawRecords.Any()) return true;

                result.RecordsFetched += rawRecords.Count;
                allRawRecords.AddRange(rawRecords);

                var dtos = ParseDtos(rawRecords, ctx, recordIdField, isLongitudinal);

                foreach (var dto in dtos)
                {
                    presentKeys.Add(UniqueKey(dto.RecordId, dto.EventName, dto.RepeatInstrument, dto.RepeatInstance));
                }

                var upsertResult = _repo.UpsertBatch(ctx.MaDuAn, ctx.ApiId, dtos);
                result.RecordsInserted += upsertResult.Inserted;
                result.RecordsUpdated += upsertResult.Updated;
                result.RecordsSkipped += upsertResult.Skipped;

                // DAS-20: auto-register newly observed UnitCodes with CityCode = NULL (best-effort)
                if (_unitRepo != null)
                {
                    try
                    {
                        var newUnits = dtos
                            .Select(d => d.UnitCode)
                            .Where(u => !string.IsNullOrWhiteSpace(u))
                            .Select(u => u.Trim())
                            .Distinct(StringComparer.OrdinalIgnoreCase);
                        foreach (var u in newUnits)
                        {
                            _unitRepo.EnsureUnitExists(ctx.MaDuAn, u, u);
                        }
                    }
                    catch (Exception exUnit)
                    {
                        log.Warn("EnsureUnitExists non-fatal: " + _secrets.RedactText(exUnit.Message));
                    }
                }
                return true;
            }
            catch (Exception exBatch)
            {
                var msg = Redact500(_secrets, "Batch error: " + exBatch.Message);
                if (string.IsNullOrWhiteSpace(result.MessageRedacted)) result.MessageRedacted = msg;
                log.Warn(msg);
                return false;
            }
        }

        private List<RedcapRawRecordDto> ParseDtos(List<JObject> rawRecords, RedcapSyncContext ctx,
            string recordIdField, bool isLongitudinal)
        {
            var dtos = new List<RedcapRawRecordDto>(rawRecords.Count);

            // Fetch project metadata once per batch (avoid N+1 query inside record loop)
            DuAnV2Dto project = null;
            if (_unitResolver != null && _projectRepo != null)
            {
                try { project = _projectRepo.GetProjectByCode(ctx.MaDuAn); }
                catch { }
            }

            foreach (var jobj in rawRecords)
            {
                var dict = jobj.ToObject<Dictionary<string, object>>();
                var recordId = GetStr(dict, recordIdField) ?? GetStr(dict, "record_id") ?? "";
                var eventName = GetStr(dict, "redcap_event_name") ?? "";
                var repeatInstrument = GetStr(dict, "redcap_repeat_instrument") ?? "";
                var repeatInstanceStr = GetStr(dict, "redcap_repeat_instance");
                int repeatInstance;
                int.TryParse(repeatInstanceStr ?? "0", out repeatInstance);
                var dag = GetStr(dict, "redcap_data_access_group") ?? "";

                var completeStatus = "";
                foreach (var kv in dict)
                {
                    if (kv.Key.EndsWith("_complete", StringComparison.OrdinalIgnoreCase))
                    { completeStatus = kv.Value?.ToString() ?? ""; break; }
                }

                var payloadHash = RedcapPayloadHasher.ComputeHash(dict);

                var dto = new RedcapRawRecordDto
                {
                    MaDuAn = ctx.MaDuAn,
                    Api_Id = ctx.ApiId,
                    RecordId = recordId,
                    EventName = eventName,
                    RepeatInstrument = repeatInstrument,
                    RepeatInstance = repeatInstance,
                    Dag = dag,
                    FormCompleteStatus = completeStatus,
                    PayloadJson = jobj.ToString(Formatting.None),
                    PayloadHash = payloadHash,
                    IsDeletedInSource = false
                };

                // UnitCode resolution from payload via unit resolver
                if (project != null && _unitResolver != null)
                {
                    try
                    {
                        var strDict = dict.ToDictionary(kv => kv.Key, kv => kv.Value?.ToString() ?? "", StringComparer.OrdinalIgnoreCase);
                        var unitRes = _unitResolver.ResolveFromPayload(
                            project.UnitMappingMode, project.UnitMappingField, dag, strDict);
                        if (unitRes != null && !string.IsNullOrEmpty(unitRes.UnitCode))
                            dto.UnitCode = unitRes.UnitCode;
                    }
                    catch { }
                }

                dtos.Add(dto);
            }

            // Longitudinal inheritance: propagate UnitCode/Dag from root event to child events
            if (isLongitudinal && dtos.Count > 0)
            {
                var inheritMap = new Dictionary<string, (string UnitCode, string Dag)>(StringComparer.OrdinalIgnoreCase);
                foreach (var dto in dtos.Where(d => d.RepeatInstance == 0))
                {
                    if (!string.IsNullOrEmpty(dto.UnitCode) || !string.IsNullOrEmpty(dto.Dag))
                    {
                        if (!inheritMap.ContainsKey(dto.RecordId))
                            inheritMap[dto.RecordId] = (dto.UnitCode, dto.Dag);
                    }
                }
                foreach (var dto in dtos)
                {
                    if ((string.IsNullOrEmpty(dto.UnitCode) || string.IsNullOrEmpty(dto.Dag))
                        && inheritMap.TryGetValue(dto.RecordId, out var inh))
                    {
                        if (string.IsNullOrEmpty(dto.UnitCode)) dto.UnitCode = inh.UnitCode;
                        if (string.IsNullOrEmpty(dto.Dag)) dto.Dag = inh.Dag;
                    }
                }
            }

            return dtos;
        }

        private void RunDq(RedcapSyncContext ctx, List<JObject> rawRecords, RedcapSyncExecutionResult result)
        {
            try
            {
                var dict2 = _apiRegistryRepo?.GetDataDictionary(ctx.MaDuAn, ctx.ApiId);
                if (dict2 != null && dict2.Count > 0)
                {
                    var recordDicts = rawRecords.Select(j => (IDictionary<string, object>)j.ToObject<Dictionary<string, object>>());
                    var dqIssues = GenericMetadataDqValidator.Validate(recordDicts, dict2);
                    result.DqWarnings += dqIssues.Count(i => i.Severity == "WARNING");
                    result.DqErrors += dqIssues.Count(i => i.Severity == "ERROR");
                    if (result.Issues == null) result.Issues = new List<GenericDqIssueDto>();
                    result.Issues.AddRange(dqIssues);
                    foreach (var issue in dqIssues)
                        log.WarnFormat("[DQ][{0}][{1}] {2}: {3}", ctx.MaDuAn, ctx.ApiId, issue.RuleCode,
                            _secrets.RedactText(issue.MessageRedacted));

                    if (_dqIssueRepo != null)
                    {
                        try { _dqIssueRepo.SyncIssuesForApi(ctx.MaDuAn, ctx.ApiId, dqIssues); }
                        catch (Exception exSyncDq) { log.Warn("SyncIssuesForApi non-fatal: " + _secrets.RedactText(exSyncDq.Message)); }
                    }
                }
                else if (_dqIssueRepo != null)
                {
                    try { _dqIssueRepo.SyncIssuesForApi(ctx.MaDuAn, ctx.ApiId, new List<GenericDqIssueDto>()); }
                    catch { }
                }
            }
            catch (Exception exDq)
            {
                log.Warn("DQ validation non-fatal: " + _secrets.RedactText(exDq.Message));
            }
        }

        private static RedcapApiRequestOptions BuildOptions(RedcapSyncContext ctx, string recordIdField, bool exportDags)
        {
            return new RedcapApiRequestOptions
            {
                Url = ctx.UrlApi,
                Token = ctx.Token,
                ReportId = ctx.ReportId,
                FormNames = ctx.FormNames,
                FilterLogic = ctx.FilterLogic,
                ExportDataAccessGroups = exportDags,
                RawOrLabel = ctx.RawOrLabel,
                TimeoutSeconds = ctx.TimeoutSeconds > 0 ? ctx.TimeoutSeconds : 60,
                MaxRetries = ctx.MaxRetries > 0 ? ctx.MaxRetries : 1,
                RecordIdField = recordIdField,
                ExportMode = ctx.ExportMode
            };
        }

        internal static string UniqueKey(string recordId, string eventName, string repeatInstrument, int repeatInstance)
            => string.Format("{0}|{1}|{2}|{3}", recordId ?? "", eventName ?? "", repeatInstrument ?? "", repeatInstance);

        internal static bool IsRedcapError(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return false;
            var trimmed = body.TrimStart();
            if (trimmed.StartsWith("[{\"error\"", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("{\"error\"", StringComparison.OrdinalIgnoreCase))
                return true;
            if (trimmed.StartsWith("{"))
            {
                try
                {
                    var errObj = JObject.Parse(trimmed);
                    return errObj.Property("error", StringComparison.OrdinalIgnoreCase) != null;
                }
                catch { }
            }
            return false;
        }

        internal static string Redact500(ISecretProtector secrets, string msg)
        {
            var redacted = secrets?.RedactText(msg) ?? msg;
            return redacted != null && redacted.Length > 500 ? redacted.Substring(0, 500) : redacted;
        }

        private static bool IsHttpOk(HttpResponseMessage response)
            => response != null && response.StatusCode == HttpStatusCode.OK;

        private static string FormatOkMsg(RedcapSyncExecutionResult r)
            => string.Format("OK: Inserted={0} Updated={1} Skipped={2} Deleted={3} DqWarn={4} DqErr={5}",
                r.RecordsInserted, r.RecordsUpdated, r.RecordsSkipped,
                r.RecordsMarkedDeleted, r.DqWarnings, r.DqErrors);

        private static string GetStr(IDictionary<string, object> dict, string key)
        {
            object val;
            return dict != null && dict.TryGetValue(key, out val) ? val?.ToString() : null;
        }
    }
}
