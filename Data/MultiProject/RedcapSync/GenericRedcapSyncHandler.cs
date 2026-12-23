using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using log4net;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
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

        public GenericRedcapSyncHandler(
            IApiBase apiBase,
            IGenericRedcapRepository repo,
            IApiRegistryRepository apiRegistryRepo,
            ISecretProtector secrets)
        {
            _apiBase = apiBase;
            _repo = repo;
            _apiRegistryRepo = apiRegistryRepo;
            _secrets = secrets;
        }

        public bool CanHandle(RedcapSyncContext ctx)
        {
            if (ctx == null) return false;
            if (string.Equals(ctx.ProjectType, ProjectType.GenericRedcap, StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(ctx.ProjectType, ProjectType.DreamH, StringComparison.OrdinalIgnoreCase)
                || string.Equals(ctx.ProjectType, ProjectType.Legacy, StringComparison.OrdinalIgnoreCase))
                return false;
            // No legacy/CD45 table mapping → treat as generic
            if (ctx.TableNames == null || !ctx.TableNames.Any()) return true;
            return !ctx.TableNames.Any(t =>
                t != null &&
                (LegacyPrefixes.Any(p => t.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                 || LegacyExactNames.Any(n => string.Equals(t, n, StringComparison.OrdinalIgnoreCase))));
        }

        public async Task<RedcapSyncExecutionResult> SyncAsync(RedcapSyncContext ctx)
        {
            var result = new RedcapSyncExecutionResult();
            if (ctx == null || ctx.ApiId <= 0)
            {
                result.Success = false;
                result.MessageRedacted = "Invalid Api_Id (<= 0) for generic REDCap sync.";
                return result;
            }
            try
            {
                var options = new RedcapApiRequestOptions
                {
                    Url = ctx.UrlApi,
                    Token = ctx.Token,
                    ReportId = ctx.ReportId,
                    FormNames = ctx.FormNames,
                    FilterLogic = ctx.FilterLogic,
                    ExportDataAccessGroups = ctx.ExportDataAccessGroups,
                    RawOrLabel = ctx.RawOrLabel,
                    TimeoutSeconds = ctx.TimeoutSeconds > 0 ? ctx.TimeoutSeconds : 60,
                    MaxRetries = ctx.MaxRetries > 0 ? ctx.MaxRetries : 1
                };

                var response = await _apiBase.PostRedcapAsync(options);
                if (response == null || response.StatusCode != HttpStatusCode.OK)
                {
                    result.Success = false;
                    result.MessageRedacted = _secrets.RedactText(
                        string.Format("REDCap API returned {0} for {1}",
                            response?.StatusCode.ToString() ?? "null", ctx.MaDuAn));
                    return result;
                }

                var body = await response.Content.ReadAsStringAsync();
                if (string.IsNullOrWhiteSpace(body))
                {
                    result.Success = true;
                    result.MessageRedacted = "Empty response from REDCap.";
                    return result;
                }

                // REDCap error: [{"error":"..."}] or {"error":"..."}
                var trimmed = body.TrimStart();
                bool isRedcapError = trimmed.StartsWith("[{\"error\"", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("{\"error\"", StringComparison.OrdinalIgnoreCase);
                if (!isRedcapError && trimmed.StartsWith("{"))
                {
                    try
                    {
                        var errObj = JObject.Parse(trimmed);
                        isRedcapError = errObj.Property("error", StringComparison.OrdinalIgnoreCase) != null;
                    }
                    catch { }
                }
                if (isRedcapError)
                {
                    result.Success = false;
                    result.MessageRedacted = _secrets.RedactText("REDCap error response for " + ctx.MaDuAn);
                    return result;
                }

                List<JObject> rawRecords;
                try { rawRecords = JsonConvert.DeserializeObject<List<JObject>>(body); }
                catch (Exception exParse)
                {
                    result.Success = false;
                    result.MessageRedacted = _secrets.RedactText("JSON parse error: " + exParse.Message);
                    return result;
                }

                if (rawRecords == null || !rawRecords.Any())
                {
                    result.Success = true;
                    result.MessageRedacted = "No records returned from REDCap.";
                    return result;
                }

                result.RecordsFetched = rawRecords.Count;

                var existing = _repo.GetExistingKeys(ctx.MaDuAn, ctx.ApiId);
                var existingMap = existing.ToDictionary(
                    r => UniqueKey(r.RecordId, r.RepeatInstrument, r.RepeatInstance),
                    r => r,
                    StringComparer.OrdinalIgnoreCase);

                var presentKeys = new List<string>();

                foreach (var jobj in rawRecords)
                {
                    var dict = jobj.ToObject<Dictionary<string, object>>();
                    var recordId = GetStr(dict, "record_id");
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
                    var uniqueKey = UniqueKey(recordId, repeatInstrument, repeatInstance);
                    presentKeys.Add(uniqueKey);

                    var dto = new RedcapRawRecordDto
                    {
                        MaDuAn = ctx.MaDuAn,
                        Api_Id = ctx.ApiId,
                        RecordId = recordId,
                        RepeatInstrument = repeatInstrument,
                        RepeatInstance = repeatInstance,
                        Dag = dag,
                        FormCompleteStatus = completeStatus,
                        PayloadJson = jobj.ToString(Formatting.None),
                        PayloadHash = payloadHash,
                        IsDeletedInSource = false
                    };

                    RedcapRawRecordDto existingRec;
                    if (existingMap.TryGetValue(uniqueKey, out existingRec))
                    {
                        if (existingRec.PayloadHash != payloadHash || existingRec.IsDeletedInSource)
                        {
                            dto.Id = existingRec.Id;
                            _repo.UpdateRawRecord(dto);
                            result.RecordsUpdated++;
                        }
                        else
                        {
                            result.RecordsSkipped++;
                        }
                    }
                    else
                    {
                        _repo.InsertRawRecord(dto);
                        result.RecordsInserted++;
                    }
                }

                // Mark deleted only on full dataset pull (empty FilterLogic) with records
                if (string.IsNullOrWhiteSpace(ctx.FilterLogic) && presentKeys.Count > 0)
                {
                    result.RecordsMarkedDeleted = _repo.MarkDeletedExcept(ctx.MaDuAn, ctx.ApiId, presentKeys);
                }

                // Generic Metadata DQ
                try
                {
                    var dict2 = _apiRegistryRepo?.GetDataDictionary(ctx.MaDuAn, ctx.ApiId);
                    if (dict2 != null && dict2.Count > 0)
                    {
                        var recordDicts = rawRecords
                            .Select(j => (IDictionary<string, object>)j.ToObject<Dictionary<string, object>>());
                        var dqIssues = GenericMetadataDqValidator.Validate(recordDicts, dict2);
                        result.DqWarnings = dqIssues.Count(i => i.Severity == "WARNING");
                        result.DqErrors = dqIssues.Count(i => i.Severity == "ERROR");
                        result.Issues = dqIssues;

                        foreach (var issue in dqIssues)
                        {
                            log.WarnFormat("[DQ][{0}][{1}] {2}: {3}",
                                ctx.MaDuAn, ctx.ApiId, issue.RuleCode,
                                _secrets.RedactText(issue.MessageRedacted));
                        }
                    }
                }
                catch (Exception exDq)
                {
                    log.Warn("DQ validation non-fatal error: " + _secrets.RedactText(exDq.Message));
                }

                result.Success = true;
                result.MessageRedacted = string.Format(
                    "OK: Inserted={0} Updated={1} Skipped={2} Deleted={3} DqWarn={4} DqErr={5}",
                    result.RecordsInserted, result.RecordsUpdated, result.RecordsSkipped,
                    result.RecordsMarkedDeleted, result.DqWarnings, result.DqErrors);
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.MessageRedacted = _secrets.RedactText("GenericRedcapSyncHandler error: " + ex.Message);
                log.Error("GenericRedcapSyncHandler.SyncAsync error: " + _secrets.RedactText(ex.Message));
            }
            return result;
        }

        internal static string UniqueKey(string recordId, string repeatInstrument, int repeatInstance)
            => string.Format("{0}|{1}|{2}", recordId ?? "", repeatInstrument ?? "", repeatInstance);

        private static string GetStr(IDictionary<string, object> dict, string key)
        {
            object val;
            return dict != null && dict.TryGetValue(key, out val) ? val?.ToString() : null;
        }
    }
}
