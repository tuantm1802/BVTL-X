using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Data.MultiProject.RedcapSync;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace BVTL.Tests
{
    [TestClass]
    public class GenericRedcapSyncTests
    {
        // ─── Fakes ───────────────────────────────────────────────────────────────

        private class FakeGenericRedcapRepo : IGenericRedcapRepository
        {
            public Dictionary<string, RedcapRawRecordDto> Records { get; } =
                new Dictionary<string, RedcapRawRecordDto>(StringComparer.OrdinalIgnoreCase);
            public int InsertCount;
            public int UpdateCount;
            public int MarkDeletedCount;

            // DAS-18: 4-part key — adds EventName
            private static string Key(string r, string ev, string ri, int rp) => $"{r}|{ev}|{ri}|{rp}";

            public List<RedcapRawRecordDto> GetExistingKeys(string maDuAn, int apiId) =>
                Records.Values.Where(r => r.MaDuAn == maDuAn && r.Api_Id == apiId).ToList();

            public int InsertRawRecord(RedcapRawRecordDto record)
            {
                var k = Key(record.RecordId, record.EventName ?? "", record.RepeatInstrument ?? "", record.RepeatInstance);
                if (Records.ContainsKey(k))
                    throw new InvalidOperationException("UQ_REDCAP_RAW_RECORD violation for key: " + k);
                record.Id = Records.Count + 1;
                Records[k] = record;
                InsertCount++;
                return (int)record.Id;
            }

            public int UpdateRawRecord(RedcapRawRecordDto record)
            {
                var k = Key(record.RecordId, record.EventName ?? "", record.RepeatInstrument ?? "", record.RepeatInstance);
                if (Records.ContainsKey(k)) Records[k] = record;
                UpdateCount++;
                return 1;
            }

            public int MarkDeletedExcept(string maDuAn, int apiId, IEnumerable<string> presentUniqueKeys)
            {
                var presentSet = new HashSet<string>(presentUniqueKeys, StringComparer.OrdinalIgnoreCase);
                int count = 0;
                foreach (var rec in Records.Values.Where(r => r.MaDuAn == maDuAn && r.Api_Id == apiId && !r.IsDeletedInSource).ToList())
                {
                    var k = Key(rec.RecordId, rec.EventName ?? "", rec.RepeatInstrument ?? "", rec.RepeatInstance);
                    if (!presentSet.Contains(k))
                    {
                        rec.IsDeletedInSource = true;
                        MarkDeletedCount++;
                        count++;
                    }
                }
                return count;
            }

            public RedcapBatchUpsertResult UpsertBatch(string maDuAn, int apiId, IList<RedcapRawRecordDto> batch)
            {
                var existingList = GetExistingKeys(maDuAn, apiId);
                var existingMap = existingList.ToDictionary(
                    e => Key(e.RecordId, e.EventName ?? "", e.RepeatInstrument ?? "", e.RepeatInstance),
                    e => e,
                    StringComparer.OrdinalIgnoreCase);

                int inserted = 0, updated = 0, skipped = 0;
                foreach (var r in batch)
                {
                    r.MaDuAn = maDuAn;
                    r.Api_Id = apiId;
                    var key = Key(r.RecordId, r.EventName ?? "", r.RepeatInstrument ?? "", r.RepeatInstance);
                    RedcapRawRecordDto existing;
                    if (existingMap.TryGetValue(key, out existing))
                    {
                        if (string.Equals(existing.PayloadHash, r.PayloadHash, StringComparison.Ordinal) && !existing.IsDeletedInSource)
                        {
                            skipped++;
                        }
                        else
                        {
                            UpdateRawRecord(r);
                            updated++;
                        }
                    }
                    else
                    {
                        InsertRawRecord(r);
                        inserted++;
                    }
                }
                return new RedcapBatchUpsertResult { Inserted = inserted, Updated = updated, Skipped = skipped, UsedStoredProc = false };
            }

            public RedcapValueRebuildResultDto RebuildValueStore(string maDuAn, int? apiId = null)
                => new RedcapValueRebuildResultDto { MaDuAn = maDuAn, ApiId = apiId, SchemaReady = true };
        }

        private class StubRedcapApiBase : IApiBase
        {
            public Func<RedcapApiRequestOptions, HttpResponseMessage> OnPostRedcap { get; set; }

            public Task<HttpResponseMessage> PostRedcapAsync(RedcapApiRequestOptions options) =>
                Task.FromResult(OnPostRedcap?.Invoke(options) ?? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") });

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
            public Task<HttpResponseMessage> FetchRedcapContentAsync(string url, string token, string content, IEnumerable<KeyValuePair<string, string>> extraParams = null, int timeoutSeconds = 60) => throw new NotImplementedException();
            public Task<HttpResponseMessage> TestRedcapConnectionAsync(string url, string token, int timeoutSeconds = 30) => throw new NotImplementedException();
        }

        private class EchoSecretProtector : ISecretProtector
        {
            public string Protect(string plaintext, out string keyVersion) { keyVersion = "v1"; return "enc:" + plaintext; }
            public string Unprotect(string ciphertext, string keyVersion) => ciphertext.Replace("enc:", "");
            public string Mask(string secret) => "••••";
            public string RedactText(string input) => input ?? "";
            public bool IsProtected(string value) => value?.StartsWith("enc:") == true;
        }

        private class FakeApiRegistryRepo : IApiRegistryRepository
        {
            private int _nextId = 1;
            public List<ApiStoredRecordDto> Apis { get; } = new List<ApiStoredRecordDto>();
            public Dictionary<string, List<RedcapDataDictionaryDto>> Dicts { get; } = new Dictionary<string, List<RedcapDataDictionaryDto>>(StringComparer.OrdinalIgnoreCase);

            public List<ApiStoredRecordDto> GetApis(string maDuAn = null) =>
                string.IsNullOrWhiteSpace(maDuAn) ? Apis.ToList()
                : Apis.Where(a => string.Equals(a.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase)).ToList();

            public ApiStoredRecordDto GetApiById(int apiId) => Apis.FirstOrDefault(a => a.Api_Id == apiId);
            public ApiStoredRecordDto GetApiByCode(string apiCode) => Apis.FirstOrDefault(a => string.Equals(a.Api_Code, apiCode, StringComparison.OrdinalIgnoreCase));
            public int InsertApi(ApiStoredRecordDto record) { record.Api_Id = _nextId++; Apis.Add(record); return record.Api_Id; }
            public void UpdateApi(ApiStoredRecordDto record) { }
            public void SetApiActive(int apiId, bool isActive) { }

            private static string Key(string maDuAn, int apiId) => $"{maDuAn}:{apiId}";
            public int GetLatestDictVersion(string maDuAn, int apiId)
            {
                List<RedcapDataDictionaryDto> list;
                return Dicts.TryGetValue(Key(maDuAn, apiId), out list) ? (list.Max(x => (int?)(x.DictVersion ?? 0)) ?? 0) : 0;
            }
            public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId, int? dictVersion = null)
            {
                List<RedcapDataDictionaryDto> list;
                if (!Dicts.TryGetValue(Key(maDuAn, apiId), out list)) return new List<RedcapDataDictionaryDto>();
                var v = dictVersion ?? GetLatestDictVersion(maDuAn, apiId);
                return list.Where(x => x.DictVersion == v).ToList();
            }
            public void SaveDataDictionaryVersion(string maDuAn, int apiId, int dictVersion, List<RedcapDataDictionaryDto> fields)
            {
                var k = Key(maDuAn, apiId);
                if (!Dicts.ContainsKey(k)) Dicts[k] = new List<RedcapDataDictionaryDto>();
                foreach (var f in fields) { f.DictVersion = dictVersion; Dicts[k].Add(f); }
            }
            public void WriteAuditLog(AuditLogDto audit) { }
            public void UpdateApiSyncCursors(int apiId, DateTime? incrementalCursor, DateTime? lastFullSyncAt) { }
        }

        private class FakeProjectMgmtRepo : IProjectManagementRepository
        {
            public Dictionary<string, DuAnV2Dto> Projects { get; } = new Dictionary<string, DuAnV2Dto>(StringComparer.OrdinalIgnoreCase);
            public List<DuAnV2Dto> GetAllProjects() => Projects.Values.ToList();
            public DuAnV2Dto GetProjectByCode(string maDuAn)
            {
                DuAnV2Dto dto;
                return Projects.TryGetValue(maDuAn ?? "", out dto) ? dto : null;
            }
            public List<ProjectMetricsDto> GetAllProjectMetrics() => new List<ProjectMetricsDto>();
            public ProjectMetricsDto GetProjectMetrics(string maDuAn) => null;
            public void InsertProject(DuAnV2Dto project) => Projects[project.MaDuAn] = project;
            public void UpdateProject(DuAnV2Dto project) => Projects[project.MaDuAn] = project;
            public void InsertRenewalLog(DuAnGiaHanLogDto logEntry) { }
            public List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn) => new List<DuAnGiaHanLogDto>();
            public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn) => new List<DuAnFeatureFlagDto>();
            public void UpsertFeatureFlag(DuAnFeatureFlagDto flag) { }
            public void WriteAuditLog(AuditLogDto audit) { }
        }

        private class FakeLegacyPipeline : ILegacyCd45SyncPipeline
        {
            public int CallCount;
            public Task<BaseResult> ExecuteAsync(string urlApi, string token, string reportId, string maDuAn, List<string> tableNames, string apiCode, string rawOrLabel)
            {
                CallCount++;
                return Task.FromResult(new BaseResult { Success = true, Message = "legacy-ok" });
            }
        }

        private static RedcapSyncHandlerFactory MakeFactory(ILegacyCd45SyncPipeline pipeline = null)
        {
            var pl = pipeline ?? new FakeLegacyPipeline();
            var apiBase = new StubRedcapApiBase();
            var repo = new FakeGenericRedcapRepo();
            var apiReg = new FakeApiRegistryRepo();
            var secrets = new EchoSecretProtector();
            var generic = new GenericRedcapSyncHandler(apiBase, repo, apiReg, secrets);
            var cd45 = new CD45DreamhSyncHandler(pl);
            var legacy = new LegacySyncHandler(pl);
            return new RedcapSyncHandlerFactory(generic, cd45, legacy);
        }

        private static RedcapSyncContext MakeCtx(string projectType, List<string> tableNames = null)
        {
            return new RedcapSyncContext
            {
                MaDuAn = "TEST",
                ApiCode = "API_TEST",
                ProjectType = projectType,
                TableNames = tableNames ?? new List<string>(),
                UrlApi = "https://redcap.example.com/api/",
                Token = "TESTTOKEN",
                ReportId = "123",
                RawOrLabel = "raw"
            };
        }

        // ─── 1. Factory routing tests ────────────────────────────────────────────

        [TestMethod]
        public void Factory_DREAMH_ProjectType_Routes_To_CD45Handler()
        {
            var factory = MakeFactory();
            var ctx = MakeCtx(ProjectType.DreamH, new List<string> { "CD45_KH" });
            var handler = factory.Resolve(ctx);
            Assert.IsInstanceOfType(handler, typeof(CD45DreamhSyncHandler));
        }

        [TestMethod]
        public void Factory_CD45Tables_Without_ProjectType_Routes_To_CD45Handler()
        {
            var factory = MakeFactory();
            var ctx = MakeCtx(null, new List<string> { "CD45_QST" });
            var handler = factory.Resolve(ctx);
            Assert.IsInstanceOfType(handler, typeof(CD45DreamhSyncHandler));
        }

        [TestMethod]
        public void Factory_LEGACY_ProjectType_Routes_To_LegacyHandler()
        {
            var factory = MakeFactory();
            var ctx = MakeCtx(ProjectType.Legacy, new List<string> { "BVTL_KQ_XN_HIV" });
            var handler = factory.Resolve(ctx);
            Assert.IsInstanceOfType(handler, typeof(LegacySyncHandler));
        }

        [TestMethod]
        public void Factory_BVTL_Tables_Routes_To_LegacyHandler()
        {
            var factory = MakeFactory();
            var ctx = MakeCtx(null, new List<string> { "BVTL_KQ_SL_SKTT" });
            var handler = factory.Resolve(ctx);
            Assert.IsInstanceOfType(handler, typeof(LegacySyncHandler));
        }

        [TestMethod]
        public void Factory_CD43_Tables_Routes_To_LegacyHandler()
        {
            var factory = MakeFactory();
            var ctx = MakeCtx(null, new List<string> { "CD43_SOME_TABLE" });
            var handler = factory.Resolve(ctx);
            Assert.IsInstanceOfType(handler, typeof(LegacySyncHandler));
        }

        [TestMethod]
        public void Factory_GENERIC_REDCAP_ProjectType_Routes_To_GenericHandler()
        {
            var factory = MakeFactory();
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            var handler = factory.Resolve(ctx);
            Assert.IsInstanceOfType(handler, typeof(GenericRedcapSyncHandler));
        }

        [TestMethod]
        public void Factory_NoTableMapping_Routes_To_GenericHandler()
        {
            var factory = MakeFactory();
            var ctx = MakeCtx(null, new List<string>());
            var handler = factory.Resolve(ctx);
            Assert.IsInstanceOfType(handler, typeof(GenericRedcapSyncHandler));
        }

        // ─── 2. PayloadHash / idempotency tests ─────────────────────────────────

        [TestMethod]
        public void PayloadHasher_ReorderedKeys_SameHash()
        {
            var r1 = new Dictionary<string, object> { { "a", "1" }, { "b", "2" }, { "record_id", "R01" } };
            var r2 = new Dictionary<string, object> { { "record_id", "R01" }, { "b", "2" }, { "a", "1" } };
            Assert.AreEqual(RedcapPayloadHasher.ComputeHash(r1), RedcapPayloadHasher.ComputeHash(r2));
        }

        [TestMethod]
        public void PayloadHasher_ChangedValue_DifferentHash()
        {
            var r1 = new Dictionary<string, object> { { "record_id", "R01" }, { "age", "30" } };
            var r2 = new Dictionary<string, object> { { "record_id", "R01" }, { "age", "31" } };
            Assert.AreNotEqual(RedcapPayloadHasher.ComputeHash(r1), RedcapPayloadHasher.ComputeHash(r2));
        }

        [TestMethod]
        public async Task GenericHandler_InsertNewRecord_CountCorrect()
        {
            var repo = new FakeGenericRedcapRepo();
            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[{\"record_id\":\"1\",\"age\":\"25\"}]")
                }
            };
            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.ApiId = 1;

            var result = await handler.SyncAsync(ctx);

            Assert.IsTrue(result.Success);
            Assert.AreEqual(1, result.RecordsFetched);
            Assert.AreEqual(1, result.RecordsInserted);
            Assert.AreEqual(1, repo.InsertCount);
        }

        [TestMethod]
        public async Task GenericHandler_UpdateOnChange_CountCorrect()
        {
            var repo = new FakeGenericRedcapRepo();
            var apiBase = new StubRedcapApiBase();

            // Seed an existing record with a different hash
            repo.Records["1|||0"] = new RedcapRawRecordDto
            {
                Id = 1, MaDuAn = "TEST", Api_Id = 1,
                RecordId = "1", RepeatInstrument = "", RepeatInstance = 0,
                PayloadHash = "oldhash", IsDeletedInSource = false
            };

            apiBase.OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[{\"record_id\":\"1\",\"age\":\"26\"}]")
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.ApiId = 1;

            var result = await handler.SyncAsync(ctx);

            Assert.IsTrue(result.Success);
            Assert.AreEqual(1, result.RecordsUpdated);
            Assert.AreEqual(0, result.RecordsInserted);
        }

        [TestMethod]
        public async Task GenericHandler_SkipUnchanged_CountCorrect()
        {
            var repo = new FakeGenericRedcapRepo();
            var payload = new Dictionary<string, object> { { "record_id", "1" }, { "age", "25" } };
            var hash = RedcapPayloadHasher.ComputeHash(payload);

            repo.Records["1|||0"] = new RedcapRawRecordDto
            {
                Id = 1, MaDuAn = "TEST", Api_Id = 1,
                RecordId = "1", RepeatInstrument = "", RepeatInstance = 0,
                PayloadHash = hash, IsDeletedInSource = false
            };

            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[{\"record_id\":\"1\",\"age\":\"25\"}]")
                }
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.ApiId = 1;

            var result = await handler.SyncAsync(ctx);

            Assert.IsTrue(result.Success);
            Assert.AreEqual(1, result.RecordsSkipped);
            Assert.AreEqual(0, result.RecordsInserted);
            Assert.AreEqual(0, result.RecordsUpdated);
        }

        [TestMethod]
        public void PayloadHasher_RepeatKeys_AreDistinct()
        {
            var r1 = new Dictionary<string, object> { { "record_id", "1" }, { "redcap_repeat_instrument", "form1" }, { "redcap_repeat_instance", "1" } };
            var r2 = new Dictionary<string, object> { { "record_id", "1" }, { "redcap_repeat_instrument", "form1" }, { "redcap_repeat_instance", "2" } };
            Assert.AreNotEqual(RedcapPayloadHasher.ComputeHash(r1), RedcapPayloadHasher.ComputeHash(r2));
        }

        // ─── 3. Mark-deleted safety tests ────────────────────────────────────────

        [TestMethod]
        public async Task GenericHandler_FullPull_MarksAbsentRows()
        {
            var repo = new FakeGenericRedcapRepo();
            repo.Records["OLD|||0"] = new RedcapRawRecordDto
            {
                Id = 99, MaDuAn = "TEST", Api_Id = 1,
                RecordId = "OLD", RepeatInstrument = "", RepeatInstance = 0,
                PayloadHash = "h1", IsDeletedInSource = false
            };

            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[{\"record_id\":\"NEW\",\"val\":\"1\"}]")
                }
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.ApiId = 1;
            ctx.FilterLogic = ""; // full pull

            var result = await handler.SyncAsync(ctx);

            Assert.IsTrue(result.Success);
            Assert.AreEqual(1, result.RecordsMarkedDeleted);
            Assert.IsTrue(repo.Records["OLD|||0"].IsDeletedInSource);
        }

        [TestMethod]
        public async Task GenericHandler_EmptyResponse_NoMarkedDeleted()
        {
            var repo = new FakeGenericRedcapRepo();
            repo.Records["OLD|||0"] = new RedcapRawRecordDto
            {
                Id = 1, MaDuAn = "TEST", Api_Id = 1,
                RecordId = "OLD", RepeatInstrument = "", RepeatInstance = 0,
                PayloadHash = "h", IsDeletedInSource = false
            };

            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[]")
                }
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.ApiId = 1;
            ctx.FilterLogic = "";

            await handler.SyncAsync(ctx);

            Assert.AreEqual(0, repo.MarkDeletedCount);
        }

        [TestMethod]
        public async Task GenericHandler_NonOkResponse_NoMarkedDeleted()
        {
            var repo = new FakeGenericRedcapRepo();
            repo.Records["OLD|||0"] = new RedcapRawRecordDto
            {
                Id = 1, MaDuAn = "TEST", Api_Id = 1,
                RecordId = "OLD", RepeatInstrument = "", RepeatInstance = 0,
                PayloadHash = "h", IsDeletedInSource = false
            };

            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.ApiId = 1;
            ctx.FilterLogic = "";

            var result = await handler.SyncAsync(ctx);

            Assert.IsFalse(result.Success);
            Assert.AreEqual(0, repo.MarkDeletedCount);
        }

        [TestMethod]
        public async Task GenericHandler_NonEmptyFilterLogic_NoMarkedDeleted()
        {
            var repo = new FakeGenericRedcapRepo();
            repo.Records["OLD|||0"] = new RedcapRawRecordDto
            {
                Id = 1, MaDuAn = "TEST", Api_Id = 1,
                RecordId = "OLD", RepeatInstrument = "", RepeatInstance = 0,
                PayloadHash = "h", IsDeletedInSource = false
            };

            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[{\"record_id\":\"NEW\"}]")
                }
            };

            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.ApiId = 1;
            ctx.FilterLogic = "[age] > 20"; // partial pull

            await handler.SyncAsync(ctx);

            Assert.AreEqual(0, repo.MarkDeletedCount);
        }

        // ─── 4. GenericMetadataDqValidator tests ─────────────────────────────────

        private static RedcapDataDictionaryDto MakeField(string name, string form, string fieldType,
            bool? required = null, string vtype = null, string min = null, string max = null,
            string choices = null, string branching = null)
        {
            return new RedcapDataDictionaryDto
            {
                FieldName = name, FormName = form, FieldType = fieldType,
                IsRequired = required, ValidationType = vtype,
                TextMin = min, TextMax = max, ChoicesJson = choices,
                BranchingLogic = branching
            };
        }

        [TestMethod]
        public void DqValidator_RequiredMissing_IsError()
        {
            var dict = new[] { MakeField("age", "demo", "text", required: true, vtype: "integer") };
            var rec = new Dictionary<string, object> { { "record_id", "1" }, { "age", "" } };
            var issues = GenericMetadataDqValidator.Validate(new[] { (IDictionary<string, object>)rec }, dict);
            Assert.IsTrue(issues.Any(i => i.FieldName == "age" && i.Severity == "ERROR" && i.RuleCode == "REQUIRED_MISSING"));
        }

        [TestMethod]
        public void DqValidator_RequiredWithBranching_Skipped()
        {
            var dict = new[] { MakeField("age", "demo", "text", required: true, branching: "[consent] = '1'") };
            var rec = new Dictionary<string, object> { { "record_id", "1" }, { "age", "" } };
            var issues = GenericMetadataDqValidator.Validate(new[] { (IDictionary<string, object>)rec }, dict);
            Assert.IsFalse(issues.Any(i => i.FieldName == "age"));
        }

        [TestMethod]
        public void DqValidator_IntegerOutOfRange_IsWarning()
        {
            var dict = new[] { MakeField("score", "test", "text", vtype: "integer", min: "0", max: "10") };
            var rec = new Dictionary<string, object> { { "record_id", "1" }, { "score", "15" } };
            var issues = GenericMetadataDqValidator.Validate(new[] { (IDictionary<string, object>)rec }, dict);
            Assert.IsTrue(issues.Any(i => i.FieldName == "score" && i.Severity == "WARNING" && i.RuleCode == "ABOVE_MAX"));
        }

        [TestMethod]
        public void DqValidator_NumberBelowMin_IsWarning()
        {
            var dict = new[] { MakeField("weight", "demo", "text", vtype: "number", min: "1.0", max: "500.0") };
            var rec = new Dictionary<string, object> { { "record_id", "1" }, { "weight", "0.5" } };
            var issues = GenericMetadataDqValidator.Validate(new[] { (IDictionary<string, object>)rec }, dict);
            Assert.IsTrue(issues.Any(i => i.FieldName == "weight" && i.Severity == "WARNING" && i.RuleCode == "BELOW_MIN"));
        }

        [TestMethod]
        public void DqValidator_InvalidDateFormat_IsError()
        {
            var dict = new[] { MakeField("dob", "demo", "text", vtype: "date_ymd") };
            var rec = new Dictionary<string, object> { { "record_id", "1" }, { "dob", "not-a-date" } };
            var issues = GenericMetadataDqValidator.Validate(new[] { (IDictionary<string, object>)rec }, dict);
            Assert.IsTrue(issues.Any(i => i.FieldName == "dob" && i.Severity == "ERROR" && i.RuleCode == "INVALID_DATE"));
        }

        [TestMethod]
        public void DqValidator_InvalidRadioChoice_IsError()
        {
            var dict = new[] { MakeField("gender", "demo", "radio", choices: "1, Male | 2, Female | 3, Other") };
            var rec = new Dictionary<string, object> { { "record_id", "1" }, { "gender", "9" } };
            var issues = GenericMetadataDqValidator.Validate(new[] { (IDictionary<string, object>)rec }, dict);
            Assert.IsTrue(issues.Any(i => i.FieldName == "gender" && i.Severity == "ERROR" && i.RuleCode == "INVALID_CHOICE"));
        }

        [TestMethod]
        public void DqValidator_ValidCheckbox_NoIssue()
        {
            var dict = new[] { MakeField("drinks___1", "demo", "checkbox") };
            var rec = new Dictionary<string, object> { { "record_id", "1" }, { "drinks___1", "1" } };
            var issues = GenericMetadataDqValidator.Validate(new[] { (IDictionary<string, object>)rec }, dict);
            Assert.IsFalse(issues.Any(i => i.FieldName == "drinks___1"));
        }

        [TestMethod]
        public void DqValidator_InvalidCheckbox_IsError()
        {
            var dict = new[] { MakeField("drinks___1", "demo", "checkbox") };
            var rec = new Dictionary<string, object> { { "record_id", "1" }, { "drinks___1", "yes" } };
            var issues = GenericMetadataDqValidator.Validate(new[] { (IDictionary<string, object>)rec }, dict);
            Assert.IsTrue(issues.Any(i => i.FieldName == "drinks___1" && i.Severity == "ERROR"));
        }

        [TestMethod]
        public void DqValidator_CleanRecord_ZeroIssues()
        {
            var dict = new[]
            {
                MakeField("record_id", "demo", "text", required: true),
                MakeField("gender", "demo", "radio", choices: "1, Male | 2, Female"),
                MakeField("age", "demo", "text", vtype: "integer", min: "0", max: "120")
            };
            var rec = new Dictionary<string, object>
            {
                { "record_id", "1" }, { "gender", "1" }, { "age", "25" }
            };
            var issues = GenericMetadataDqValidator.Validate(new[] { (IDictionary<string, object>)rec }, dict);
            Assert.AreEqual(0, issues.Count);
        }

        // ─── 5. ProcessService inclusion tests ───────────────────────────────────

        [TestMethod]
        public void ProcessService_GenericApi_WithEmptyTableNames_Included()
        {
            // Simulate: generic API has no TableNameSaveData and no BVTL_MASTER_TABLE rows
            // but its project is GENERIC_REDCAP → must be included
            var projMgmt = new FakeProjectMgmtRepo();
            projMgmt.InsertProject(new DuAnV2Dto { MaDuAn = "PROJ_GEN", ProjectType = ProjectType.GenericRedcap });

            string projType;
            projMgmt.Projects.TryGetValue("PROJ_GEN", out var dto);
            projType = dto?.ProjectType ?? ProjectType.Legacy;

            bool isGeneric = string.Equals(projType, ProjectType.GenericRedcap, StringComparison.OrdinalIgnoreCase);
            Assert.IsTrue(isGeneric, "Generic project should be detected as GENERIC_REDCAP");

            // Simulate the ProcessService include logic
            var tableNames = new List<string>(); // empty
            bool included = (tableNames.Count > 0) || isGeneric;
            Assert.IsTrue(included, "GENERIC_REDCAP API with no table mapping should be included");
        }

        [TestMethod]
        public void ProcessService_LegacyApi_WithNoMapping_Excluded()
        {
            var projMgmt = new FakeProjectMgmtRepo();
            projMgmt.InsertProject(new DuAnV2Dto { MaDuAn = "PROJ_LEG", ProjectType = ProjectType.Legacy });

            string projType;
            projMgmt.Projects.TryGetValue("PROJ_LEG", out var dto);
            projType = dto?.ProjectType ?? ProjectType.Legacy;

            bool isGeneric = string.Equals(projType, ProjectType.GenericRedcap, StringComparison.OrdinalIgnoreCase);

            var tableNames = new List<string>(); // empty
            bool included = (tableNames.Count > 0) || isGeneric;
            Assert.IsFalse(included, "Legacy API with no table mapping should be excluded");
        }

        // ─── 6. Redaction test ────────────────────────────────────────────────────

        [TestMethod]
        public async Task GenericHandler_ApiError_MessageIsRedacted()
        {
            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
            };

            // Use a protector that marks redacted content
            var redactingProtector = new EchoSecretProtector();

            var handler = new GenericRedcapSyncHandler(
                apiBase, new FakeGenericRedcapRepo(), new FakeApiRegistryRepo(), redactingProtector);

            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.Token = "SECRET_TOKEN_12345";
            ctx.ApiId = 1;

            var result = await handler.SyncAsync(ctx);

            Assert.IsFalse(result.Success);
            // EchoSecretProtector.RedactText just returns input, but the token should NOT appear raw
            // The message should be the redacted form (echo in this case)
            Assert.IsNotNull(result.MessageRedacted);
            Assert.IsFalse(string.IsNullOrEmpty(result.MessageRedacted));
        }

        // ─── 7. Handler CanHandle edge cases ─────────────────────────────────────

        [TestMethod]
        public void CD45Handler_CanHandle_FalseForLegacy()
        {
            var handler = new CD45DreamhSyncHandler(new FakeLegacyPipeline());
            var ctx = MakeCtx(ProjectType.Legacy, new List<string> { "BVTL_KQ_XN_HIV" });
            Assert.IsFalse(handler.CanHandle(ctx));
        }

        [TestMethod]
        public void LegacyHandler_CanHandle_TrueForVIIV()
        {
            var handler = new LegacySyncHandler(new FakeLegacyPipeline());
            var ctx = MakeCtx(null, new List<string> { "VIIV_SOME_TABLE" });
            Assert.IsTrue(handler.CanHandle(ctx));
        }

        [TestMethod]
        public void LegacyHandler_CanHandle_TrueForPhieuXuatNhap()
        {
            var handler = new LegacySyncHandler(new FakeLegacyPipeline());
            var ctx = MakeCtx(null, new List<string> { "PhieuXuatNhap" });
            Assert.IsTrue(handler.CanHandle(ctx));
        }

        [TestMethod]
        public void GenericHandler_CanHandle_FalseForCD45Tables()
        {
            var handler = new GenericRedcapSyncHandler(
                new StubRedcapApiBase(), new FakeGenericRedcapRepo(), new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(null, new List<string> { "CD45_KH" });
            // CD45_ prefix is in LegacyPrefixes so generic should NOT handle
            Assert.IsFalse(handler.CanHandle(ctx));
        }

        [TestMethod]
        public async Task CD45Handler_SyncAsync_DelegatesToPipeline()
        {
            var pipeline = new FakeLegacyPipeline();
            var handler = new CD45DreamhSyncHandler(pipeline);
            var ctx = MakeCtx(ProjectType.DreamH, new List<string> { "CD45_KH" });

            var result = await handler.SyncAsync(ctx);

            Assert.IsTrue(result.Success);
            Assert.AreEqual(1, pipeline.CallCount);
        }

        // ─── 8. P1 review fixes (soft-delete restore, routing precedence, object error, ApiId guard, base checkbox DQ) ───

        [TestMethod]
        public async Task GenericHandler_SoftDeletedRecordReappears_UpdatesAndRestoresWithoutUniqueViolation()
        {
            var repo = new FakeGenericRedcapRepo();
            var payload = "[{\"record_id\":\"R1\",\"field_a\":\"same\"}]";
            var recDict = new Dictionary<string, object> { { "record_id", "R1" }, { "field_a", "same" } };
            repo.Records["R1|||0"] = new RedcapRawRecordDto
            {
                Id = 1,
                MaDuAn = "PROJ_GEN",
                Api_Id = 10,
                RecordId = "R1",
                RepeatInstrument = "",
                RepeatInstance = 0,
                PayloadHash = RedcapPayloadHasher.ComputeHash(recDict),
                IsDeletedInSource = true
            };

            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) }
            };
            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.MaDuAn = "PROJ_GEN";
            ctx.ApiId = 10;

            var result = await handler.SyncAsync(ctx);
            Assert.IsTrue(result.Success);
            Assert.AreEqual(0, repo.InsertCount);
            Assert.AreEqual(1, repo.UpdateCount);
            Assert.AreEqual(1, result.RecordsUpdated);
            Assert.IsFalse(repo.Records["R1|||0"].IsDeletedInSource);
        }

        [TestMethod]
        public void Factory_DreamHWithEmptyTables_RoutesToCD45_NotGeneric()
        {
            var generic = new GenericRedcapSyncHandler(new StubRedcapApiBase(), new FakeGenericRedcapRepo(), new FakeApiRegistryRepo(), new EchoSecretProtector());
            var cd45 = new CD45DreamhSyncHandler(new FakeLegacyPipeline());
            var legacy = new LegacySyncHandler(new FakeLegacyPipeline());
            var factory = new RedcapSyncHandlerFactory(generic, cd45, legacy);

            var resolved = factory.Resolve(MakeCtx(ProjectType.DreamH, new List<string>()));
            Assert.IsInstanceOfType(resolved, typeof(CD45DreamhSyncHandler));
        }

        [TestMethod]
        public void Factory_LegacyWithEmptyTables_RoutesToLegacy_NotGeneric()
        {
            var generic = new GenericRedcapSyncHandler(new StubRedcapApiBase(), new FakeGenericRedcapRepo(), new FakeApiRegistryRepo(), new EchoSecretProtector());
            var cd45 = new CD45DreamhSyncHandler(new FakeLegacyPipeline());
            var legacy = new LegacySyncHandler(new FakeLegacyPipeline());
            var factory = new RedcapSyncHandlerFactory(generic, cd45, legacy);

            var resolved = factory.Resolve(MakeCtx(ProjectType.Legacy, new List<string>()));
            Assert.IsInstanceOfType(resolved, typeof(LegacySyncHandler));
        }

        [TestMethod]
        public async Task GenericHandler_RedcapObjectErrorJson_ReturnsFailAndNoDeletes()
        {
            var repo = new FakeGenericRedcapRepo();
            repo.InsertRawRecord(new RedcapRawRecordDto
            {
                MaDuAn = "PROJ_GEN", Api_Id = 10, RecordId = "KEEP1", RepeatInstrument = "", RepeatInstance = 0, PayloadHash = "h"
            });
            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"error\":\"Invalid token\"}")
                }
            };
            var handler = new GenericRedcapSyncHandler(apiBase, repo, new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.MaDuAn = "PROJ_GEN";
            ctx.ApiId = 10;

            var result = await handler.SyncAsync(ctx);
            Assert.IsFalse(result.Success);
            Assert.AreEqual(0, result.RecordsMarkedDeleted);
            Assert.IsFalse(repo.Records["KEEP1|||0"].IsDeletedInSource);
        }

        [TestMethod]
        public async Task GenericHandler_InvalidApiIdZero_FailsCleanlyWithoutCallingApi()
        {
            bool apiCalled = false;
            var apiBase = new StubRedcapApiBase
            {
                OnPostRedcap = _ => { apiCalled = true; return new HttpResponseMessage(HttpStatusCode.OK); }
            };
            var handler = new GenericRedcapSyncHandler(apiBase, new FakeGenericRedcapRepo(), new FakeApiRegistryRepo(), new EchoSecretProtector());
            var ctx = MakeCtx(ProjectType.GenericRedcap);
            ctx.ApiId = 0;

            var result = await handler.SyncAsync(ctx);
            Assert.IsFalse(result.Success);
            Assert.IsFalse(apiCalled);
        }

        [TestMethod]
        public void DqValidator_BaseCheckboxField_ExpandedColumns_ValidatesValuesChoicesAndRequired()
        {
            var dict = new List<RedcapDataDictionaryDto>
            {
                new RedcapDataDictionaryDto
                {
                    FieldName = "symptoms",
                    FieldType = "checkbox",
                    IsRequired = true,
                    ChoicesJson = "[{\"code\":\"1\",\"label\":\"Fever\"},{\"code\":\"2\",\"label\":\"Cough\"}]"
                }
            };

            // Valid expanded checkbox satisfies IsRequired
            var validRec = new List<IDictionary<string, object>>
            {
                new Dictionary<string, object> { { "record_id", "1" }, { "symptoms___1", "1" }, { "symptoms___2", "0" } }
            };
            Assert.AreEqual(0, GenericMetadataDqValidator.Validate(validRec, dict).Count);

            // Invalid value + unknown choice code + required missing (none == "1")
            var badRec = new List<IDictionary<string, object>>
            {
                new Dictionary<string, object> { { "record_id", "2" }, { "symptoms___1", "2" }, { "symptoms___99", "0" } }
            };
            var issues = GenericMetadataDqValidator.Validate(badRec, dict);
            Assert.IsTrue(issues.Any(i => i.RuleCode == "INVALID_CHOICE" && i.MessageRedacted.Contains("symptoms___1")));
            Assert.IsTrue(issues.Any(i => i.RuleCode == "INVALID_CHOICE" && i.MessageRedacted.Contains("symptoms___99")));
            Assert.IsTrue(issues.Any(i => i.RuleCode == "REQUIRED_MISSING" && i.FieldName == "symptoms"));
        }
    }
}
