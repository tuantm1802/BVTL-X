using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject.RedcapSync;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace BVTL.Tests
{
    [TestClass]
    public class SyncEngineV2Tests
    {
        private static readonly string TestMasterKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        private class FakeV2Repo : IGenericRedcapRepository
        {
            public Dictionary<string, RedcapRawRecordDto> Records { get; } = new Dictionary<string, RedcapRawRecordDto>(StringComparer.OrdinalIgnoreCase);
            public List<int> BatchSizes { get; } = new List<int>();
            public int MarkDeletedCalls { get; private set; }
            public int MarkedDeletedCount { get; private set; }

            private static string Key(string r, string ev, string ri, int rp) => $"{r}|{ev ?? ""}|{ri ?? ""}|{rp}";

            public List<RedcapRawRecordDto> GetExistingKeys(string maDuAn, int apiId)
                => Records.Values.Where(r => r.MaDuAn == maDuAn && r.Api_Id == apiId).ToList();

            public int InsertRawRecord(RedcapRawRecordDto record)
            {
                var k = Key(record.RecordId, record.EventName, record.RepeatInstrument, record.RepeatInstance);
                if (Records.ContainsKey(k))
                    throw new InvalidOperationException("Duplicate key: " + k);
                record.Id = Records.Count + 1;
                Records[k] = record;
                return (int)record.Id;
            }

            public int UpdateRawRecord(RedcapRawRecordDto record)
            {
                var k = Key(record.RecordId, record.EventName, record.RepeatInstrument, record.RepeatInstance);
                Records[k] = record;
                return 1;
            }

            public int MarkDeletedExcept(string maDuAn, int apiId, IEnumerable<string> presentUniqueKeys)
            {
                MarkDeletedCalls++;
                var set = new HashSet<string>(presentUniqueKeys ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                int count = 0;
                foreach (var rec in Records.Values.Where(r => r.MaDuAn == maDuAn && r.Api_Id == apiId && !r.IsDeletedInSource).ToList())
                {
                    if (!set.Contains(Key(rec.RecordId, rec.EventName, rec.RepeatInstrument, rec.RepeatInstance)))
                    {
                        rec.IsDeletedInSource = true;
                        count++;
                    }
                }
                MarkedDeletedCount += count;
                return count;
            }

            public RedcapBatchUpsertResult UpsertBatch(string maDuAn, int apiId, IList<RedcapRawRecordDto> batch)
            {
                BatchSizes.Add(batch.Count);
                int ins = 0, upd = 0, skip = 0;
                foreach (var r in batch)
                {
                    r.MaDuAn = maDuAn;
                    r.Api_Id = apiId;
                    var k = Key(r.RecordId, r.EventName, r.RepeatInstrument, r.RepeatInstance);
                    RedcapRawRecordDto existing;
                    if (Records.TryGetValue(k, out existing))
                    {
                        if (existing.PayloadHash == r.PayloadHash && !existing.IsDeletedInSource
                            && (existing.UnitCode ?? "") == (r.UnitCode ?? "")
                            && (existing.Dag ?? "") == (r.Dag ?? ""))
                        {
                            skip++;
                        }
                        else
                        {
                            UpdateRawRecord(r);
                            upd++;
                        }
                    }
                    else
                    {
                        InsertRawRecord(r);
                        ins++;
                    }
                }
                return new RedcapBatchUpsertResult { Inserted = ins, Updated = upd, Skipped = skip, UsedStoredProc = true };
            }

            public RedcapValueRebuildResultDto RebuildValueStore(string maDuAn, int? apiId = null)
                => new RedcapValueRebuildResultDto { MaDuAn = maDuAn, ApiId = apiId, SchemaReady = true };
        }

        private class RecordingApiBase : IApiBase
        {
            public List<RedcapApiRequestOptions> RecordedOptions { get; } = new List<RedcapApiRequestOptions>();
            public List<List<KeyValuePair<string, string>>> RecordedParams { get; } = new List<List<KeyValuePair<string, string>>>();
            public Func<RedcapApiRequestOptions, HttpResponseMessage> Handler { get; set; }

            public Task<HttpResponseMessage> PostRedcapAsync(RedcapApiRequestOptions options)
            {
                RecordedOptions.Add(options);
                RecordedParams.Add(ApiBase.BuildRedcapFormParameters(options));
                return Task.FromResult(Handler(options));
            }

            public Task<HttpResponseMessage> UPPostJsonAsync(string uri, string json) => throw new NotImplementedException();
            public Task<HttpResponseMessage> PostJsonAsync(string uri, string json) => throw new NotImplementedException();
            public Task<HttpResponseMessage> ReCallPostJsonAsync(string uri, string json) => throw new NotImplementedException();
            public Task<string> GetJsonAsync(string url) => throw new NotImplementedException();
            public Task<HttpResponseMessage> GetJsonAsyncResponse(string url) => throw new NotImplementedException();
            public Task<HttpResponseMessage> GetJsonAsyncResponseReport(string url) => throw new NotImplementedException();
            public Task<string> GetBase64Async(string url) => throw new NotImplementedException();
            public Task<string> PutJsonAsync(string url, string json) => throw new NotImplementedException();
            public Task<HttpResponseMessage> PutJsonAsyncResponse(string url, string json) => throw new NotImplementedException();
            public Task<HttpResponseMessage> PostJsonAsyncRaw(string url, string token, string reportId, string rawOrLabel) => throw new NotImplementedException();
            public Task<HttpResponseMessage> FetchRedcapMetadataAsync(string url, string token, int timeoutSeconds = 60) => throw new NotImplementedException();
            public Task<HttpResponseMessage> TestRedcapConnectionAsync(string url, string token, int timeoutSeconds = 30) => throw new NotImplementedException();
            public Task<HttpResponseMessage> FetchRedcapContentAsync(string url, string token, string content, IEnumerable<KeyValuePair<string, string>> extraParams = null, int timeoutSeconds = 60) => throw new NotImplementedException();
        }

        private class FakeApiRegistryRepo : IApiRegistryRepository
        {
            public DateTime? LastIncrementalCursor;
            public DateTime? LastFullSyncAt;
            public int UpdateCursorCalls;

            public List<ApiStoredRecordDto> GetApis(string maDuAn = null) => new List<ApiStoredRecordDto>();
            public ApiStoredRecordDto GetApiById(int apiId) => null;
            public ApiStoredRecordDto GetApiByCode(string apiCode) => null;
            public int InsertApi(ApiStoredRecordDto record) => 1;
            public void UpdateApi(ApiStoredRecordDto record) { }
            public void SetApiActive(int apiId, bool isActive) { }
            public int GetLatestDictVersion(string maDuAn, int apiId) => 0;
            public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId, int? dictVersion = null) => new List<RedcapDataDictionaryDto>();
            public void SaveDataDictionaryVersion(string maDuAn, int apiId, int dictVersion, List<RedcapDataDictionaryDto> fields) { }
            public void WriteAuditLog(AuditLogDto audit) { }
            public void UpdateApiSyncCursors(int apiId, DateTime? incrementalCursor, DateTime? lastFullSyncAt)
            {
                UpdateCursorCalls++;
                LastIncrementalCursor = incrementalCursor;
                LastFullSyncAt = lastFullSyncAt;
            }
        }

        private class FakeProfileRepo : IRedcapDiscoveryRepository
        {
            public RedcapProjectProfileDto Profile { get; set; }
            public void SaveProfile(RedcapProjectProfileDto profile) => Profile = profile;
            public RedcapProjectProfileDto GetProfile(int apiId) => Profile;
        }

        private class FakeProjectRepo : IProjectManagementRepository
        {
            public DuAnV2Dto Project { get; set; }
            public int GetProjectCalls;

            public List<DuAnV2Dto> GetAllProjects() => Project != null ? new List<DuAnV2Dto> { Project } : new List<DuAnV2Dto>();
            public DuAnV2Dto GetProjectByCode(string maDuAn) { GetProjectCalls++; return Project; }
            public List<ProjectMetricsDto> GetAllProjectMetrics() => new List<ProjectMetricsDto>();
            public ProjectMetricsDto GetProjectMetrics(string maDuAn) => new ProjectMetricsDto { MaDuAn = maDuAn };
            public void InsertProject(DuAnV2Dto project) { }
            public void UpdateProject(DuAnV2Dto project) { }
            public void InsertRenewalLog(DuAnGiaHanLogDto logEntry) { }
            public List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn) => new List<DuAnGiaHanLogDto>();
            public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn) => new List<DuAnFeatureFlagDto>();
            public void UpsertFeatureFlag(DuAnFeatureFlagDto flag) { }
            public void WriteAuditLog(AuditLogDto audit) { }
        }

        private static HttpResponseMessage JsonOk(object payload)
            => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json")
            };

        private static string GetParam(List<KeyValuePair<string, string>> ps, string key)
            => ps.FirstOrDefault(p => p.Key == key).Value;

        [TestMethod]
        public async Task Batching_1200Records_BatchSize500_SplitsInto3Batches_WithoutFieldsFilter()
        {
            var repo = new FakeV2Repo();
            var apiReg = new FakeApiRegistryRepo();
            var apiBase = new RecordingApiBase();
            apiBase.Handler = opts =>
            {
                if (opts.KeysOnly)
                {
                    var keys = Enumerable.Range(1, 1200).Select(i => new { record_id = "R" + i }).ToList();
                    return JsonOk(keys);
                }
                var rows = opts.Records.Select(id => new { record_id = id, age = "30" }).ToList();
                return JsonOk(rows);
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, apiReg, new SecretProtector(TestMasterKey));
            var res = await handler.SyncAsync(new RedcapSyncContext
            {
                MaDuAn = "P2",
                ApiId = 10,
                UrlApi = "https://redcap.local/api/",
                Token = "tok-secret-123",
                ExportMode = "RECORD",
                BatchSize = 500,
                ProjectType = ProjectType.GenericRedcap
            });

            Assert.IsTrue(res.Success);
            Assert.AreEqual("FULL", res.SyncMode);
            Assert.AreEqual(3, res.BatchCount);
            Assert.AreEqual(1200, res.RecordsFetched);
            Assert.AreEqual(1200, res.RecordsInserted);
            CollectionAssert.AreEqual(new[] { 500, 500, 200 }, repo.BatchSizes);
            Assert.IsNotNull(apiReg.LastFullSyncAt);

            // Pure RECORD batch call must NOT send fields[0] (otherwise REDCap drops all other columns)
            var batchParams = apiBase.RecordedParams.Skip(1).ToList();
            Assert.AreEqual(3, batchParams.Count);
            foreach (var ps in batchParams)
            {
                Assert.AreEqual("record", GetParam(ps, "content"));
                Assert.IsNull(GetParam(ps, "fields[0]"), "Batch RECORD request must not restrict fields[0]");
            }
        }

        [TestMethod]
        public async Task CustomRecordIdField_UsesProfileField_InKeysOnlyAndRecordId()
        {
            var repo = new FakeV2Repo();
            var apiReg = new FakeApiRegistryRepo();
            var profileRepo = new FakeProfileRepo
            {
                Profile = new RedcapProjectProfileDto { Api_Id = 11, MaDuAn = "P2", RecordIdField = "patient_id", DagsJson = "[\"hn_01\"]" }
            };
            var apiBase = new RecordingApiBase();
            apiBase.Handler = opts =>
            {
                if (opts.KeysOnly)
                    return JsonOk(new[] { new { patient_id = "PAT-001" } });
                return JsonOk(new[] { new { patient_id = "PAT-001", redcap_data_access_group = "hn_01", bmi = "22" } });
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, apiReg, new SecretProtector(TestMasterKey), profileRepo);
            var res = await handler.SyncAsync(new RedcapSyncContext
            {
                MaDuAn = "P2",
                ApiId = 11,
                UrlApi = "https://redcap.local/api/",
                Token = "tok-secret-456",
                ExportMode = "RECORD",
                ProjectType = ProjectType.GenericRedcap
            });

            Assert.IsTrue(res.Success);
            Assert.AreEqual("patient_id", GetParam(apiBase.RecordedParams[0], "fields[0]"));
            Assert.AreEqual("true", GetParam(apiBase.RecordedParams[0], "exportDataAccessGroups"));
            Assert.IsTrue(repo.Records.ContainsKey("PAT-001|||0"));
        }

        [TestMethod]
        public async Task LongitudinalEventName_DistinctKeys_AndInheritsDagUnitCode_WithoutNPlusOne()
        {
            var repo = new FakeV2Repo();
            var apiReg = new FakeApiRegistryRepo();
            var profileRepo = new FakeProfileRepo
            {
                Profile = new RedcapProjectProfileDto { Api_Id = 12, MaDuAn = "P_LONG", RecordIdField = "record_id", IsLongitudinal = true }
            };
            var projectRepo = new FakeProjectRepo
            {
                Project = new DuAnV2Dto { MaDuAn = "P_LONG", UnitMappingMode = "DAG" }
            };
            var apiBase = new RecordingApiBase();
            apiBase.Handler = opts =>
            {
                if (opts.KeysOnly)
                    return JsonOk(new[] { new { record_id = "R1" }, new { record_id = "R1" } });
                return JsonOk(new[]
                {
                    new { record_id = "R1", redcap_event_name = "baseline_arm_1", redcap_data_access_group = "hn_01", score = "10" },
                    new { record_id = "R1", redcap_event_name = "month6_arm_1", redcap_data_access_group = "", score = "12" }
                });
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, apiReg, new SecretProtector(TestMasterKey), profileRepo, projectRepo);
            var res = await handler.SyncAsync(new RedcapSyncContext
            {
                MaDuAn = "P_LONG",
                ApiId = 12,
                UrlApi = "https://redcap.local/api/",
                Token = "tok",
                ExportMode = "RECORD",
                ProjectType = ProjectType.GenericRedcap
            });

            Assert.IsTrue(res.Success);
            Assert.AreEqual(2, res.RecordsInserted);
            Assert.AreEqual(1, projectRepo.GetProjectCalls, "Project lookup should happen once per batch (no N+1)");
            Assert.IsTrue(repo.Records.ContainsKey("R1|baseline_arm_1||0"));
            Assert.IsTrue(repo.Records.ContainsKey("R1|month6_arm_1||0"));
            Assert.AreEqual("hn_01", repo.Records["R1|month6_arm_1||0"].Dag);
            Assert.AreEqual("hn_01", repo.Records["R1|month6_arm_1||0"].UnitCode);
        }

        [TestMethod]
        public async Task ExportModeReport_SingleCall_NoMarkDeleted()
        {
            var repo = new FakeV2Repo();
            repo.Records["OLD|||0"] = new RedcapRawRecordDto { MaDuAn = "P2", Api_Id = 13, RecordId = "OLD", EventName = "", RepeatInstrument = "", RepeatInstance = 0, PayloadHash = "h" };
            var apiBase = new RecordingApiBase();
            apiBase.Handler = opts => JsonOk(new[] { new { record_id = "R1", x = "1" } });

            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new SecretProtector(TestMasterKey));
            var res = await handler.SyncAsync(new RedcapSyncContext
            {
                MaDuAn = "P2", ApiId = 13, UrlApi = "https://redcap.local/api/", Token = "tok",
                ExportMode = "REPORT", ReportId = "999", ProjectType = ProjectType.GenericRedcap
            });

            Assert.IsTrue(res.Success);
            Assert.AreEqual(1, apiBase.RecordedParams.Count);
            Assert.AreEqual("report", GetParam(apiBase.RecordedParams[0], "content"));
            Assert.AreEqual("999", GetParam(apiBase.RecordedParams[0], "report_id"));
            Assert.AreEqual(0, repo.MarkDeletedCalls);
        }

        [TestMethod]
        public async Task IncrementalMode_UsesMinus60MinWindow_ContentRecord_NoMarkDelete_UpdatesOnlyCursor()
        {
            var repo = new FakeV2Repo();
            repo.Records["OLD|||0"] = new RedcapRawRecordDto { MaDuAn = "P2", Api_Id = 14, RecordId = "OLD", EventName = "", RepeatInstrument = "", RepeatInstance = 0, PayloadHash = "h" };
            var apiReg = new FakeApiRegistryRepo();
            var cursor = new DateTime(2026, 12, 26, 10, 30, 0);
            var apiBase = new RecordingApiBase();
            apiBase.Handler = opts => JsonOk(new[] { new { record_id = "R2", v = "ok" } });

            var handler = new GenericRedcapSyncHandler(apiBase, repo, apiReg, new SecretProtector(TestMasterKey));
            var res = await handler.SyncAsync(new RedcapSyncContext
            {
                MaDuAn = "P2", ApiId = 14, UrlApi = "https://redcap.local/api/", Token = "tok",
                ExportMode = "RECORD", IncrementalEnabled = true, IncrementalCursor = cursor,
                ProjectType = ProjectType.GenericRedcap
            });

            Assert.IsTrue(res.Success);
            Assert.AreEqual("INCR", res.SyncMode);
            Assert.AreEqual(1, apiBase.RecordedParams.Count);
            Assert.AreEqual("record", GetParam(apiBase.RecordedParams[0], "content"));
            Assert.AreEqual("2026-12-26 09:30", GetParam(apiBase.RecordedParams[0], "dateRangeBegin"));
            Assert.IsNull(GetParam(apiBase.RecordedParams[0], "fields[0]"));
            Assert.AreEqual(0, repo.MarkDeletedCalls);
            Assert.IsNotNull(apiReg.LastIncrementalCursor);
            Assert.IsNull(apiReg.LastFullSyncAt);
        }

        [TestMethod]
        public async Task FullMode_WhenOneBatchFails_NoMarkDelete_PreservesRedactedErrorMessage()
        {
            var repo = new FakeV2Repo();
            repo.Records["OLD|||0"] = new RedcapRawRecordDto { MaDuAn = "P2", Api_Id = 15, RecordId = "OLD", EventName = "", RepeatInstrument = "", RepeatInstance = 0, PayloadHash = "h" };
            var apiReg = new FakeApiRegistryRepo();
            var secretToken = "SUPER_SECRET_TOKEN_XYZ_987654321";
            int call = 0;
            var apiBase = new RecordingApiBase();
            apiBase.Handler = opts =>
            {
                call++;
                if (opts.KeysOnly)
                    return JsonOk(new[] { new { record_id = "R1" }, new { record_id = "R2" } });
                if (call == 2)
                    return JsonOk(new[] { new { record_id = "R1", a = "1" } });
                var longErr = "{\"error\":\"Failure with token=" + secretToken + " " + new string('X', 700) + "\"}";
                return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent(longErr) };
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, apiReg, new SecretProtector(TestMasterKey));
            var res = await handler.SyncAsync(new RedcapSyncContext
            {
                MaDuAn = "P2", ApiId = 15, UrlApi = "https://redcap.local/api/", Token = secretToken,
                ExportMode = "RECORD", BatchSize = 1, ProjectType = ProjectType.GenericRedcap
            });

            Assert.IsFalse(res.Success);
            Assert.AreEqual(0, repo.MarkDeletedCalls);
            Assert.IsFalse(repo.Records["OLD|||0"].IsDeletedInSource);
            Assert.IsFalse(res.MessageRedacted.StartsWith("OK:"));
            Assert.IsTrue(res.MessageRedacted.Length <= 500, "MessageRedacted must be <= 500 chars");
            Assert.IsFalse(res.MessageRedacted.Contains(secretToken), "Token must be redacted");
            Assert.AreEqual(0, apiReg.UpdateCursorCalls, "Cursors must not advance on failed sync");
        }

        [TestMethod]
        public void SqlV2_1_Schema_HasBom_ProdGuard_NoDropTable_AndDas18Objects()
        {
            var sqlPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\SQL_MultiProject_v2_1_Schema.sql"));
            Assert.IsTrue(File.Exists(sqlPath), "Missing " + sqlPath);

            var bytes = File.ReadAllBytes(sqlPath);
            Assert.IsTrue(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
                "SQL_MultiProject_v2_1_Schema.sql MUST start with UTF-8 BOM (EF BB BF)");

            var sql = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            Assert.IsFalse(Regex.IsMatch(sql, @"\bDROP\s+TABLE\b", RegexOptions.IgnoreCase), "SQL must not contain DROP TABLE");
            Assert.IsFalse(sql.Contains("Ã") || sql.Contains("á»") || sql.Contains("Ä‘"), "SQL must not contain mojibake");

            Assert.IsTrue(sql.Contains("CONTEXT_INFO()"));
            Assert.IsTrue(sql.Contains("EventName"));
            Assert.IsTrue(sql.Contains("UnitCode"));
            Assert.IsTrue(sql.Contains("TVP_RedcapRawRecord"));
            Assert.IsTrue(sql.Contains("SP_REDCAP_RAW_UPSERT"));
            Assert.IsTrue(sql.Contains("UpdatedBy, UpdatedDate"));
            Assert.IsTrue(Regex.IsMatch(sql, @"UNIQUE\s+NONCLUSTERED\s*\([^)]*EventName[^)]*\)", RegexOptions.IgnoreCase));
        }
    }
}
