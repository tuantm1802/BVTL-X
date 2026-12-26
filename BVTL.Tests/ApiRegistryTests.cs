using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class ApiRegistryTests
    {
        private static readonly string TestMasterKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        private class InMemoryApiRepo : IApiRegistryRepository
        {
            private int _nextId = 1;
            public List<ApiStoredRecordDto> Apis { get; } = new List<ApiStoredRecordDto>();
            public Dictionary<string, List<RedcapDataDictionaryDto>> Dicts { get; } = new Dictionary<string, List<RedcapDataDictionaryDto>>(StringComparer.OrdinalIgnoreCase);
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();

            public List<ApiStoredRecordDto> GetApis(string maDuAn = null) =>
                string.IsNullOrWhiteSpace(maDuAn)
                    ? Apis.ToList()
                    : Apis.Where(a => string.Equals(a.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase)).ToList();

            public ApiStoredRecordDto GetApiById(int apiId) => Apis.FirstOrDefault(a => a.Api_Id == apiId);
            public ApiStoredRecordDto GetApiByCode(string apiCode) => Apis.FirstOrDefault(a => string.Equals(a.Api_Code, apiCode, StringComparison.OrdinalIgnoreCase));

            public int InsertApi(ApiStoredRecordDto record)
            {
                record.Api_Id = _nextId++;
                Apis.Add(record);
                return record.Api_Id;
            }

            public void UpdateApi(ApiStoredRecordDto record)
            {
                var idx = Apis.FindIndex(a => a.Api_Id == record.Api_Id);
                if (idx >= 0) Apis[idx] = record;
            }

            public void SetApiActive(int apiId, bool isActive)
            {
                var a = GetApiById(apiId);
                if (a != null) a.IsActive = isActive;
            }

            private static string Key(string maDuAn, int apiId) => $"{maDuAn}:{apiId}";

            public int GetLatestDictVersion(string maDuAn, int apiId)
            {
                List<RedcapDataDictionaryDto> list;
                if (!Dicts.TryGetValue(Key(maDuAn, apiId), out list) || list.Count == 0) return 0;
                return list.Max(x => x.DictVersion ?? 0);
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
                foreach (var f in fields)
                {
                    f.DictVersion = dictVersion;
                    Dicts[k].Add(f);
                }
            }

            public void WriteAuditLog(AuditLogDto audit) => Audits.Add(audit);
            public void UpdateApiSyncCursors(int apiId, DateTime? incrementalCursor, DateTime? lastFullSyncAt) { }
        }

        private class StubApiBase : IApiBase
        {
            public Func<string, string, HttpResponseMessage> OnTestConnection { get; set; }
            public Func<string, string, HttpResponseMessage> OnFetchMetadata { get; set; }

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
            public Task<HttpResponseMessage> PostRedcapAsync(RedcapApiRequestOptions options) => throw new NotImplementedException();

            public Task<HttpResponseMessage> FetchRedcapMetadataAsync(string url, string token, int timeoutSeconds = 60)
                => Task.FromResult(OnFetchMetadata(url, token));

            public Task<HttpResponseMessage> TestRedcapConnectionAsync(string url, string token, int timeoutSeconds = 30)
                => Task.FromResult(OnTestConnection(url, token));

            public Task<HttpResponseMessage> FetchRedcapContentAsync(string url, string token, string content, System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, string>> extraParams = null, int timeoutSeconds = 60)
                => throw new NotImplementedException();
        }

        private class TestableApiController : ApiController
        {
            public UserLogin FakeUser { get; set; }
            public TestableApiController(IApiRegistryService svc, ISecretProtector protector)
                : base(new StubApiDA(), new StubSysLogDA(), svc, protector)
            {
            }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override string GetClientIpAddress() => "127.0.0.1";
        }

        private class StubApiDA : Data.InterfaceDA.Admin.IApiDA
        {
            public Model.ModelExtend.ApiPageModel GetItemByCode(string code) => new Model.ModelExtend.ApiPageModel { Api_Code = code, TokenApi = "ABCDEFGH1234567890" };
            public List<Model.ModelExtend.ApiPageModel> GetAllByPage(ModelSearch modelSearch) => new List<Model.ModelExtend.ApiPageModel> { new Model.ModelExtend.ApiPageModel { TotalRow = 1, Api_Code = "A1", TokenApi = "SECRETTOKEN9876" } };
            public List<Model.Model.BVTL_API> GetAll() => new List<Model.Model.BVTL_API>();
        }

        private class StubSysLogDA : Data.InterfaceDA.Admin.ISysLogDA
        {
            public List<Model.Model.BVTL_QT_LOG> GetLogByPage(ModelSearch modelSearch) => new List<Model.Model.BVTL_QT_LOG>();
            public Model.ModelExtend.Base.ObjectMessage Add(Model.Model.BVTL_QT_LOG model) => new Model.ModelExtend.Base.ObjectMessage();
            public Model.ModelExtend.Base.ObjectMessage Edit(Model.Model.BVTL_QT_LOG model) => new Model.ModelExtend.Base.ObjectMessage();
        }

        private class FakeHttpContext : HttpContextBase
        {
            public override HttpResponseBase Response { get; } = new FakeHttpResponse();
            public override HttpSessionStateBase Session { get; } = new FakeSession();
        }

        private class FakeSession : HttpSessionStateBase
        {
            private readonly Dictionary<string, object> _store = new Dictionary<string, object>();
            public override object this[string name]
            {
                get => _store.ContainsKey(name) ? _store[name] : null;
                set => _store[name] = value;
            }
        }

        private class FakeHttpResponse : HttpResponseBase
        {
            public override int StatusCode { get; set; } = 200;
            public override bool TrySkipIisCustomErrors { get; set; }
        }

        // ── ApiBase.BuildRedcapFormParameters tests ─────────────────────────────

        [TestMethod]
        public void BuildParams_ExplicitFormNames_UsesRecordModeAndExportDag()
        {
            var p = ApiBase.BuildRedcapFormParameters(new RedcapApiRequestOptions
            {
                Token = "tok123",
                FormNames = "form_a, form_b",
                FilterLogic = "[status]='2'",
                ExportDataAccessGroups = true
            });
            Assert.IsTrue(p.Any(x => x.Key == "content" && x.Value == "record"));
            Assert.IsTrue(p.Any(x => x.Key == "forms[0]" && x.Value == "form_a"));
            Assert.IsTrue(p.Any(x => x.Key == "forms[1]" && x.Value == "form_b"));
            Assert.IsTrue(p.Any(x => x.Key == "exportDataAccessGroups" && x.Value == "true"));
            Assert.IsTrue(p.Any(x => x.Key == "filterLogic" && x.Value == "[status]='2'"));
        }

        [TestMethod]
        public void BuildParams_ReportMode_UsesReportIdWithoutForms()
        {
            var p = ApiBase.BuildRedcapFormParameters(new RedcapApiRequestOptions
            {
                Token = "tok123",
                ReportId = "1234",
                ExportDataAccessGroups = false
            });
            Assert.IsTrue(p.Any(x => x.Key == "content" && x.Value == "report"));
            Assert.IsTrue(p.Any(x => x.Key == "report_id" && x.Value == "1234"));
            Assert.IsFalse(p.Any(x => x.Key == "exportDataAccessGroups"));
        }

        [TestMethod]
        public void BuildParams_Legacy2507Fallback_StillUsesF8RecordModeWithDag()
        {
            var p = ApiBase.BuildRedcapFormParameters(new RedcapApiRequestOptions
            {
                Token = "tok123",
                ReportId = "2507"
            });
            Assert.IsTrue(p.Any(x => x.Key == "content" && x.Value == "record"));
            Assert.IsTrue(p.Any(x => x.Key == "forms[0]" && x.Value == "f8_phiu_t_vn_t_ln_2"));
            Assert.IsTrue(p.Any(x => x.Key == "exportDataAccessGroups" && x.Value == "true"));
        }

        // ── ApiRegistryService.SaveApi & masking tests ──────────────────────────

        [TestMethod]
        public void SaveApi_Create_EncryptsTokenMasksPreviewAndRedactsAudit()
        {
            var repo = new InMemoryApiRepo();
            var protector = new SecretProtector(TestMasterKey);
            var svc = new ApiRegistryService(repo, protector, new StubApiBase());

            var res = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "DEMO_API_1",
                MaDuAn = "DEMO_P2",
                HrefApi = "https://redcap.example.org/api/",
                PlainTokenApi = "SUPERSECRETTOKEN9999",
                ExportDataAccessGroups = true,
                TimeoutSeconds = 90,
                MaxRetries = 2
            }, "admin", 1, "127.0.0.1");

            Assert.IsTrue(res.Success);
            Assert.IsTrue(res.Data.IsTokenEncrypted);
            Assert.AreEqual("••••9999", res.Data.TokenMaskedPreview);
            Assert.IsTrue(protector.IsProtected(repo.Apis[0].TokenApi));
            Assert.AreEqual("SUPERSECRETTOKEN9999", svc.ResolveDecryptedToken(repo.Apis[0].TokenApi, repo.Apis[0].TokenKeyVersion));
            Assert.IsFalse(repo.Audits[0].DetailRedacted.Contains("SUPERSECRETTOKEN9999"));
        }

        [TestMethod]
        public void SaveApi_UpdateWithBlankToken_PreservesExistingEncryptedToken()
        {
            var repo = new InMemoryApiRepo();
            var protector = new SecretProtector(TestMasterKey);
            var svc = new ApiRegistryService(repo, protector, new StubApiBase());

            var created = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "API_KEEP",
                MaDuAn = "CD45",
                HrefApi = "https://redcap.example.org/api/",
                PlainTokenApi = "ORIGINALTOKEN1234"
            }, "admin", 1, null);
            var originalCipher = repo.Apis[0].TokenApi;

            var updated = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Id = created.Data.Api_Id,
                Api_Code = "API_KEEP",
                MaDuAn = "CD45",
                HrefApi = "https://redcap.example.org/api/",
                NameSyncdata = "Updated Name",
                PlainTokenApi = "   "
            }, "admin", 1, null);

            Assert.IsTrue(updated.Success);
            Assert.AreEqual(originalCipher, repo.Apis[0].TokenApi);
            Assert.AreEqual("Updated Name", repo.Apis[0].NameSyncdata);
        }

        [TestMethod]
        public void SaveApi_MissingMasterKey_FailsClosed()
        {
            var repo = new InMemoryApiRepo();
            var protector = new SecretProtector(string.Empty);
            var svc = new ApiRegistryService(repo, protector, new StubApiBase());

            var res = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "API_NOKEY",
                MaDuAn = "CD45",
                HrefApi = "https://redcap.example.org/api/",
                PlainTokenApi = "PLAINTEXT123456"
            }, "admin", 1, null);

            Assert.IsFalse(res.Success);
            Assert.AreEqual("SECRET_KEY_NOT_CONFIGURED", res.ErrorCode);
            Assert.AreEqual(0, repo.Apis.Count);
        }

        [TestMethod]
        public void SaveApi_RejectsInvalidUrlScheme()
        {
            var repo = new InMemoryApiRepo();
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), new StubApiBase());

            var res = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "API_BADURL",
                MaDuAn = "CD45",
                HrefApi = "file:///etc/passwd",
                PlainTokenApi = "TOKEN12345678"
            }, "admin", 1, null);

            Assert.IsFalse(res.Success);
            Assert.AreEqual("INVALID_URL", res.ErrorCode);
        }

        [TestMethod]
        public void SaveApi_DuplicateApiCode_And_InvalidTimeout_Fail()
        {
            var repo = new InMemoryApiRepo();
            repo.Apis.Add(new ApiStoredRecordDto { Api_Id = 1, Api_Code = "DUP_1", MaDuAn = "CD45" });
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), new StubApiBase());

            var rDup = svc.SaveApi(new ApiUpsertRequest { Api_Code = "DUP_1", MaDuAn = "CD45", HrefApi = "https://r.local/api", PlainTokenApi = "TOK123456" }, "admin", 1, null);
            var rTo = svc.SaveApi(new ApiUpsertRequest { Api_Code = "NEW_1", MaDuAn = "CD45", HrefApi = "https://r.local/api", PlainTokenApi = "TOK123456", TimeoutSeconds = 1 }, "admin", 1, null);

            Assert.AreEqual("DUPLICATE_API_CODE", rDup.ErrorCode);
            Assert.AreEqual("INVALID_TIMEOUT", rTo.ErrorCode);
        }

        [TestMethod]
        public void ResolveDecryptedToken_PlaintextLegacy_ReturnsUnchanged()
        {
            var svc = new ApiRegistryService(new InMemoryApiRepo(), new SecretProtector(TestMasterKey), new StubApiBase());
            Assert.AreEqual("LEGACYPLAIN123", svc.ResolveDecryptedToken("LEGACYPLAIN123"));
        }

        [TestMethod]
        public void DeactivateApi_SetsInactiveAndWritesAudit()
        {
            var repo = new InMemoryApiRepo();
            repo.Apis.Add(new ApiStoredRecordDto { Api_Id = 10, Api_Code = "API_X", MaDuAn = "CD45", IsActive = true });
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), new StubApiBase());

            var res = svc.DeactivateApi(10, "admin", 1, "127.0.0.1");
            Assert.IsTrue(res.Success);
            Assert.IsFalse(repo.Apis[0].IsActive);
            Assert.IsTrue(repo.Audits.Any(a => a.ActionCode == "API_DEACTIVATE"));
        }

        // ── TestConnection & Schema Drift tests ─────────────────────────────────

        [TestMethod]
        public async Task TestConnectionAsync_RedactsTokenInErrorResponse()
        {
            var repo = new InMemoryApiRepo();
            var protector = new SecretProtector(TestMasterKey);
            var stub = new StubApiBase
            {
                OnTestConnection = (u, t) => new HttpResponseMessage(HttpStatusCode.Forbidden)
                {
                    Content = new StringContent("Invalid token=" + t, Encoding.UTF8, "text/plain")
                }
            };
            var svc = new ApiRegistryService(repo, protector, stub);
            var saved = svc.SaveApi(new ApiUpsertRequest { Api_Code = "A_TEST", MaDuAn = "P2", HrefApi = "https://r.local/api", PlainTokenApi = "MYSECRETAPIKEY8888" }, "admin", 1, null);

            var res = await svc.TestConnectionAsync(saved.Data.Api_Id, "admin", 1, "127.0.0.1");
            Assert.IsFalse(res.Success);
            Assert.AreEqual(403, res.HttpStatus);
            Assert.IsFalse(res.MessageRedacted.Contains("MYSECRETAPIKEY8888"));
        }

        [TestMethod]
        public void ComputeSchemaDrift_DetectsAddedRemovedModified()
        {
            var prev = new List<RedcapDataDictionaryDto>
            {
                new RedcapDataDictionaryDto { FieldName = "record_id", FormName = "f1", FieldType = "text" },
                new RedcapDataDictionaryDto { FieldName = "old_field", FormName = "f1", FieldType = "text" },
                new RedcapDataDictionaryDto { FieldName = "age", FormName = "f1", FieldType = "text", ValidationType = "integer" }
            };
            var curr = new List<RedcapDataDictionaryDto>
            {
                new RedcapDataDictionaryDto { FieldName = "record_id", FormName = "f1", FieldType = "text" },
                new RedcapDataDictionaryDto { FieldName = "new_field", FormName = "f2", FieldType = "radio", ChoicesJson = "1, A | 2, B" },
                new RedcapDataDictionaryDto { FieldName = "age", FormName = "f1", FieldType = "text", ValidationType = "number" }
            };

            var drifts = ApiRegistryService.ComputeSchemaDrift(prev, curr);
            Assert.AreEqual(3, drifts.Count);
            Assert.IsTrue(drifts.Any(d => d.FieldName == "new_field" && d.ChangeType == "ADDED"));
            Assert.IsTrue(drifts.Any(d => d.FieldName == "old_field" && d.ChangeType == "REMOVED"));
            Assert.IsTrue(drifts.Any(d => d.FieldName == "age" && d.ChangeType == "MODIFIED"));
        }

        [TestMethod]
        public async Task SyncDataDictionaryAndDetectDriftAsync_VersionsAndReportsDrift()
        {
            var repo = new InMemoryApiRepo();
            var protector = new SecretProtector(TestMasterKey);
            int callCount = 0;
            var stub = new StubApiBase
            {
                OnFetchMetadata = (u, t) =>
                {
                    callCount++;
                    var json = callCount == 1
                        ? "[{\"field_name\":\"record_id\",\"form_name\":\"f1\",\"field_type\":\"text\",\"required_field\":\"y\"}]"
                        : "[{\"field_name\":\"record_id\",\"form_name\":\"f1\",\"field_type\":\"text\",\"required_field\":\"y\"},{\"field_name\":\"score\",\"form_name\":\"f1\",\"field_type\":\"text\"}]";
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
                }
            };
            var svc = new ApiRegistryService(repo, protector, stub);
            var api = svc.SaveApi(new ApiUpsertRequest { Api_Code = "META1", MaDuAn = "P2", HrefApi = "https://r.local/api", PlainTokenApi = "TOKMETA123456" }, "admin", 1, null);

            var v1 = await svc.SyncDataDictionaryAndDetectDriftAsync(api.Data.Api_Id, "admin", 1, null);
            var v2 = await svc.SyncDataDictionaryAndDetectDriftAsync(api.Data.Api_Id, "admin", 1, null);

            Assert.IsTrue(v1.Success);
            Assert.AreEqual(1, v1.Data.DictVersion);
            Assert.IsFalse(v1.Data.HasDrift);
            Assert.IsTrue(v2.Success);
            Assert.AreEqual(2, v2.Data.DictVersion);
            Assert.IsTrue(v2.Data.HasDrift);
            Assert.AreEqual(1, v2.Data.AddedCount);
        }

        // ── ApiController Auth & Masking tests ──────────────────────────────────

        [TestMethod]
        public void ApiController_NonAdmin_GetRegistry_Returns403()
        {
            var svc = new ApiRegistryService(new InMemoryApiRepo(), new SecretProtector(TestMasterKey), new StubApiBase());
            var ctrl = new TestableApiController(svc, new SecretProtector(TestMasterKey))
            {
                FakeUser = new UserLogin { UserID = 5, UserName = "user1", IsAdmin = false }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            var json = ctrl.GetRegistry("CD45") as JsonResult;
            Assert.IsNotNull(json);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
        }

        [TestMethod]
        public void ApiController_Admin_GetAll_MasksRawToken()
        {
            var svc = new ApiRegistryService(new InMemoryApiRepo(), new SecretProtector(TestMasterKey), new StubApiBase());
            var ctrl = new TestableApiController(svc, new SecretProtector(TestMasterKey))
            {
                FakeUser = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            var json = ctrl.GetAll(new ModelSearch()) as JsonResult;
            Assert.IsNotNull(json);
            var prop = json.Data.GetType().GetProperty("data");
            var list = prop.GetValue(json.Data) as List<Model.ModelExtend.ApiPageModel>;
            Assert.IsFalse(list[0].TokenApi.Contains("SECRETTOKEN"));
            Assert.AreEqual("••••9876", list[0].TokenApi);
        }
    }
}
