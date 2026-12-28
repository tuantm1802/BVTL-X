using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Mvc;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class RedcapDiscoveryTests
    {
        private static readonly string TestMasterKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        // ── In-memory repos ────────────────────────────────────────────────────────

        private class InMemoryDiscoveryRepo : IRedcapDiscoveryRepository
        {
            public List<RedcapProjectProfileDto> Profiles { get; } = new List<RedcapProjectProfileDto>();

            public void SaveProfile(RedcapProjectProfileDto profile)
            {
                var e = Profiles.FirstOrDefault(p => p.Api_Id == profile.Api_Id);
                if (e != null) Profiles.Remove(e);
                Profiles.Add(profile);
            }

            public RedcapProjectProfileDto GetProfile(int apiId) =>
                Profiles.FirstOrDefault(p => p.Api_Id == apiId);
        }

        private class InMemoryApiRepo2 : IApiRegistryRepository
        {
            private int _nextId = 1;
            public List<ApiStoredRecordDto> Apis { get; } = new List<ApiStoredRecordDto>();
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();

            public List<ApiStoredRecordDto> GetApis(string maDuAn = null) =>
                string.IsNullOrWhiteSpace(maDuAn) ? Apis.ToList()
                    : Apis.Where(a => string.Equals(a.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase)).ToList();

            public ApiStoredRecordDto GetApiById(int apiId) => Apis.FirstOrDefault(a => a.Api_Id == apiId);
            public ApiStoredRecordDto GetApiByCode(string code) => Apis.FirstOrDefault(a => string.Equals(a.Api_Code, code, StringComparison.OrdinalIgnoreCase));

            public int InsertApi(ApiStoredRecordDto record) { record.Api_Id = _nextId++; Apis.Add(record); return record.Api_Id; }
            public void UpdateApi(ApiStoredRecordDto record) { var i = Apis.FindIndex(a => a.Api_Id == record.Api_Id); if (i >= 0) Apis[i] = record; }
            public void SetApiActive(int apiId, bool isActive) { var a = GetApiById(apiId); if (a != null) a.IsActive = isActive; }

            public int GetLatestDictVersion(string maDuAn, int apiId) => 0;
            public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId, int? dictVersion = null) => new List<RedcapDataDictionaryDto>();
            public void SaveDataDictionaryVersion(string maDuAn, int apiId, int dictVersion, List<RedcapDataDictionaryDto> fields) { }
            public void WriteAuditLog(AuditLogDto audit) => Audits.Add(audit);
            public void UpdateApiSyncCursors(int apiId, DateTime? incrementalCursor, DateTime? lastFullSyncAt) { }
        }

        // ── Stub IApiBase ──────────────────────────────────────────────────────────

        private class DiscoveryStubApiBase : IApiBase
        {
            public Dictionary<string, Func<HttpResponseMessage>> ContentResponses { get; }
                = new Dictionary<string, Func<HttpResponseMessage>>(StringComparer.OrdinalIgnoreCase);

            public Task<HttpResponseMessage> FetchRedcapContentAsync(
                string url, string token, string content,
                IEnumerable<KeyValuePair<string, string>> extraParams = null, int timeoutSeconds = 60)
            {
                Func<HttpResponseMessage> handler;
                if (ContentResponses.TryGetValue(content, out handler))
                    return Task.FromResult(handler());
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)
                {
                    Content = new StringContent("{\"error\":\"Access denied\"}")
                });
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
            public Task<HttpResponseMessage> PostRedcapAsync(RedcapApiRequestOptions options) => throw new NotImplementedException();
            public Task<HttpResponseMessage> FetchRedcapMetadataAsync(string url, string token, int timeoutSeconds = 60) => throw new NotImplementedException();
            public Task<HttpResponseMessage> TestRedcapConnectionAsync(string url, string token, int timeoutSeconds = 30) => throw new NotImplementedException();
        }

        // ── Testable controller ────────────────────────────────────────────────────

        private class TestableDiscoveryApiController : ApiController
        {
            public UserLogin FakeUser { get; set; }

            public TestableDiscoveryApiController(
                IApiRegistryService svc, ISecretProtector protector, IRedcapDiscoveryService discoverySvc)
                : base(new StubApiDA2(), new StubSysLogDA3(), svc, protector, discoverySvc)
            { }

            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override string GetClientIpAddress() => "127.0.0.1";
        }

        private class StubApiDA2 : Data.InterfaceDA.Admin.IApiDA
        {
            public Model.ModelExtend.ApiPageModel GetItemByCode(string code) => new Model.ModelExtend.ApiPageModel();
            public List<Model.ModelExtend.ApiPageModel> GetAllByPage(Model.ModelExtend.Base.ModelSearch m) => new List<Model.ModelExtend.ApiPageModel>();
            public List<Model.Model.BVTL_API> GetAll() => new List<Model.Model.BVTL_API>();
        }

        private class StubSysLogDA3 : Data.InterfaceDA.Admin.ISysLogDA
        {
            public List<Model.Model.BVTL_QT_LOG> GetLogByPage(Model.ModelExtend.Base.ModelSearch m) => new List<Model.Model.BVTL_QT_LOG>();
            public Model.ModelExtend.Base.ObjectMessage Add(Model.Model.BVTL_QT_LOG model) => new Model.ModelExtend.Base.ObjectMessage();
            public Model.ModelExtend.Base.ObjectMessage Edit(Model.Model.BVTL_QT_LOG model) => new Model.ModelExtend.Base.ObjectMessage();
        }

        // ── Sample REDCap 10.6.0 payloads ─────────────────────────────────────────

        private static string SampleMetadataJson() => @"[
            {""field_name"":""record_id"",""form_name"":""demographics"",""field_type"":""text"",""field_label"":""Record ID"",""identifier"":""""},
            {""field_name"":""age"",""form_name"":""demographics"",""field_type"":""text"",""field_label"":""Age"",""identifier"":""""},
            {""field_name"":""city"",""form_name"":""demographics"",""field_type"":""dropdown"",""field_label"":""City"",""identifier"":"""",""select_choices_or_calculations"":""1,HCM | 2,HN""},
            {""field_name"":""status"",""form_name"":""followup"",""field_type"":""radio"",""field_label"":""Status"",""identifier"":""""},
            {""field_name"":""secret_field"",""form_name"":""followup"",""field_type"":""text"",""field_label"":""Secret"",""identifier"":""y""}
        ]";

        private static string SampleProjectJson(bool longitudinal = false) =>
            $@"{{""project_id"":12345,""project_title"":""Demo Study"",""is_longitudinal"":""{(longitudinal ? 1 : 0)}""}}";

        private static string SampleInstrumentJson() => @"[
            {""instrument_name"":""demographics"",""instrument_label"":""Demographics""},
            {""instrument_name"":""followup"",""instrument_label"":""Follow-up""}
        ]";

        private static string SampleDagJson() => @"[
            {""unique_group_name"":""dag_hcm"",""data_access_group_name"":""HCM""},
            {""unique_group_name"":""dag_hn"",""data_access_group_name"":""HN""}
        ]";

        private static HttpResponseMessage Ok200(string body) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };

        private static HttpResponseMessage Forbidden403() =>
            new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("{\"error\":\"Access denied\"}") };

        // ── P0: Discovery — basic success ──────────────────────────────────────────

        [TestMethod]
        public async Task P0_Discover_FullSuccess_SuggestsApiCodeFormsDag()
        {
            var stub = new DiscoveryStubApiBase();
            stub.ContentResponses["version"] = () => Ok200("10.6.0");
            stub.ContentResponses["project"] = () => Ok200(SampleProjectJson());
            stub.ContentResponses["metadata"] = () => Ok200(SampleMetadataJson());
            stub.ContentResponses["instrument"] = () => Ok200(SampleInstrumentJson());
            stub.ContentResponses["dag"] = () => Ok200(SampleDagJson());
            stub.ContentResponses["exportFieldNames"] = () => Ok200("[]");
            stub.ContentResponses["repeatingFormsEvents"] = () => Ok200("[]");

            var svc = new RedcapDiscoveryService(new InMemoryApiRepo2(), new InMemoryDiscoveryRepo(), stub, new SecretProtector(TestMasterKey));
            var req = new RedcapDiscoveryRequest { HrefApi = "https://rc.test/api/", PlainTokenApi = "TESTTOKEN123", MaDuAn = "DEMO" };
            var res = await svc.DiscoverAsync(req, "tester", null, "127.0.0.1");

            Assert.IsTrue(res.Success, "Discover phải thành công: " + res.Message);
            Assert.IsNotNull(res.Data);
            Assert.AreEqual("RECORD", res.Data.SuggestedExportMode, "SuggestedExportMode phải là RECORD.");
            Assert.AreEqual("raw", res.Data.SuggestedRawOrLabel, "SuggestedRawOrLabel phải là raw.");
            Assert.AreEqual("DAG", res.Data.SuggestedUnitMappingMode, "UnitMappingMode phải DAG khi có DAG.");
            Assert.IsTrue(res.Data.Forms.Count > 0, "Phải có ít nhất 1 form.");
            Assert.IsTrue(res.Data.Forms.Any(f => f.FormName == "demographics"), "Phải có form demographics.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(res.Data.SuggestedApiCode), "SuggestedApiCode không được trống.");
            Assert.AreEqual("record_id", res.Data.RecordIdField, "RecordIdField phải là field đầu tiên.");
        }

        [TestMethod]
        public async Task P0_Discover_NoDag_SuggestsFieldNameMode()
        {
            var stub = new DiscoveryStubApiBase();
            stub.ContentResponses["version"] = () => Ok200("10.6.0");
            stub.ContentResponses["project"] = () => Ok200(SampleProjectJson());
            stub.ContentResponses["metadata"] = () => Ok200(SampleMetadataJson());
            stub.ContentResponses["instrument"] = () => Ok200(SampleInstrumentJson());
            stub.ContentResponses["dag"] = () => Ok200("[]");
            stub.ContentResponses["exportFieldNames"] = () => Ok200("[]");
            stub.ContentResponses["repeatingFormsEvents"] = () => Ok200("[]");

            var svc = new RedcapDiscoveryService(new InMemoryApiRepo2(), new InMemoryDiscoveryRepo(), stub, new SecretProtector(TestMasterKey));
            var req = new RedcapDiscoveryRequest { HrefApi = "https://rc.test/api/", PlainTokenApi = "TESTTOKEN123", MaDuAn = "DEMO" };
            var res = await svc.DiscoverAsync(req, "tester", null, "127.0.0.1");

            Assert.IsTrue(res.Success);
            Assert.AreEqual("FieldName", res.Data.SuggestedUnitMappingMode, "UnitMappingMode phải FieldName khi không có DAG.");
            Assert.IsTrue(res.Data.UnitFieldCandidates.Count > 0, "Phải có candidates dropdown/radio.");
        }

        // ── P0: Soft-degrade ───────────────────────────────────────────────────────

        [TestMethod]
        public async Task P0_SoftDegrade_SecondaryCallsForbidden_StillSucceeds()
        {
            var stub = new DiscoveryStubApiBase();
            stub.ContentResponses["metadata"] = () => Ok200(SampleMetadataJson());
            // dag, exportFieldNames, repeatingFormsEvents, project → 403 (not in dict → Forbidden)

            var svc = new RedcapDiscoveryService(new InMemoryApiRepo2(), new InMemoryDiscoveryRepo(), stub, new SecretProtector(TestMasterKey));
            var req = new RedcapDiscoveryRequest { HrefApi = "https://rc.test/api/", PlainTokenApi = "TESTTOKEN", MaDuAn = "DEMO" };
            var res = await svc.DiscoverAsync(req, "tester", null, "127.0.0.1");

            Assert.IsTrue(res.Success, "Discover phải thành công dù call phụ bị 403.");
            Assert.IsTrue(res.Data.Warnings.Count > 0, "Phải có warnings khi call phụ thất bại.");
            Assert.AreEqual("record_id", res.Data.RecordIdField, "Metadata vẫn parse được.");
        }

        [TestMethod]
        public async Task P0_SoftDegrade_MetadataFail_ReturnsFail()
        {
            var stub = new DiscoveryStubApiBase();
            stub.ContentResponses["metadata"] = () => Forbidden403();

            var svc = new RedcapDiscoveryService(new InMemoryApiRepo2(), new InMemoryDiscoveryRepo(), stub, new SecretProtector(TestMasterKey));
            var req = new RedcapDiscoveryRequest { HrefApi = "https://rc.test/api/", PlainTokenApi = "TESTTOKEN", MaDuAn = "DEMO" };
            var res = await svc.DiscoverAsync(req, "tester", null, "127.0.0.1");

            Assert.IsFalse(res.Success, "Discover phải Fail khi metadata lỗi.");
            Assert.AreEqual("REDCAP_METADATA_ERROR", res.ErrorCode);
        }

        // ── P0: ExportMode validation ──────────────────────────────────────────────

        [TestMethod]
        public void P0_SaveApi_ExportModeReport_NoReportId_Fails()
        {
            var repo = new InMemoryApiRepo2();
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), null);

            var res = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "API_REPORT_TEST",
                MaDuAn = "DEMO",
                HrefApi = "https://rc.test/api/",
                PlainTokenApi = "TESTTOKEN123456",
                ExportMode = "REPORT",
                ReportId = "",
                TimeoutSeconds = 60,
                MaxRetries = 3
            }, "tester", null, "127.0.0.1");

            Assert.IsFalse(res.Success, "SaveApi phải Fail khi ExportMode=REPORT nhưng ReportId trống.");
            Assert.AreEqual("EXPORT_MODE_REPORT_REQUIRES_REPORTID", res.ErrorCode);
        }

        [TestMethod]
        public void P0_SaveApi_ExportModeReport_WithReportId_Succeeds()
        {
            var repo = new InMemoryApiRepo2();
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), null);

            var res = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "API_REPORT_OK",
                MaDuAn = "DEMO",
                HrefApi = "https://rc.test/api/",
                PlainTokenApi = "TESTTOKEN1234567890",
                ExportMode = "REPORT",
                ReportId = "12345",
                TimeoutSeconds = 60,
                MaxRetries = 3
            }, "tester", null, "127.0.0.1");

            Assert.IsTrue(res.Success, "SaveApi phải thành công khi ExportMode=REPORT và có ReportId: " + res.Message);
            Assert.AreEqual("REPORT", res.Data.ExportMode);
        }

        [TestMethod]
        public void P0_SaveApi_ExportModeDefault_IsRecord()
        {
            var repo = new InMemoryApiRepo2();
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), null);

            var res = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "API_RECORD_DEFAULT",
                MaDuAn = "DEMO",
                HrefApi = "https://rc.test/api/",
                PlainTokenApi = "TESTTOKEN1234567890",
                ExportMode = null,
                FormNames = "form_a",
                TimeoutSeconds = 60,
                MaxRetries = 3
            }, "tester", null, "127.0.0.1");

            Assert.IsTrue(res.Success, "SaveApi phải thành công: " + res.Message);
            Assert.AreEqual("RECORD", res.Data.ExportMode, "ExportMode mặc định phải là RECORD.");
        }

        // ── P0: Auth — 403 fail-closed ─────────────────────────────────────────────

        [TestMethod]
        public async Task P0_ApiController_Discover_NonAdmin_Returns403()
        {
            var apiRepo = new InMemoryApiRepo2();
            var protector = new SecretProtector(TestMasterKey);
            var discoverySvc = new RedcapDiscoveryService(apiRepo, new InMemoryDiscoveryRepo(), new DiscoveryStubApiBase(), protector);
            var apiSvc = new ApiRegistryService(apiRepo, protector, null);
            var ctrl = new TestableDiscoveryApiController(apiSvc, protector, discoverySvc)
            {
                FakeUser = new UserLogin { UserName = "plain_user", UserID = 99, IsAdmin = false }
            };

            var result = await ctrl.Discover(new RedcapDiscoveryRequest
            {
                HrefApi = "https://rc.test/api/",
                PlainTokenApi = "SECRET_TOKEN_VALUE"
            });

            var json = result as JsonResult;
            Assert.IsNotNull(json, "Kết quả phải là JsonResult.");
            var data = json.Data;
            var successProp = data.GetType().GetProperty("success");
            Assert.IsNotNull(successProp, "Data phải có property 'success'.");
            Assert.IsFalse((bool)successProp.GetValue(data), "Non-admin phải nhận success=false.");
        }

        [TestMethod]
        public async Task P0_ApiController_Discover_ResponseNotContainToken()
        {
            var apiRepo = new InMemoryApiRepo2();
            var protector = new SecretProtector(TestMasterKey);
            var stub = new DiscoveryStubApiBase();
            stub.ContentResponses["metadata"] = () => Ok200(SampleMetadataJson());
            var discoverySvc = new RedcapDiscoveryService(apiRepo, new InMemoryDiscoveryRepo(), stub, protector);
            var apiSvc = new ApiRegistryService(apiRepo, protector, null);
            var ctrl = new TestableDiscoveryApiController(apiSvc, protector, discoverySvc)
            {
                FakeUser = new UserLogin { UserName = "admin_user", UserID = 1, IsAdmin = true }
            };

            const string SECRET_TOKEN = "SUPERSECRETTOKEN99999";
            var result = await ctrl.Discover(new RedcapDiscoveryRequest
            {
                HrefApi = "https://rc.test/api/",
                PlainTokenApi = SECRET_TOKEN
            });

            var json = result as JsonResult;
            Assert.IsNotNull(json);
            var serialized = Newtonsoft.Json.JsonConvert.SerializeObject(json.Data);
            Assert.IsFalse(serialized.Contains(SECRET_TOKEN), "Response không được chứa token gốc.");
        }

        // ── P0: SQL guardrails (v2.1) ──────────────────────────────────────────────

        private static string _sqlV21Content;
        private static string _sqlV21FilePath;

        [ClassInitialize]
        public static void ClassInitialize(TestContext ctx)
        {
            _sqlV21FilePath = LocateSqlV21File();
        }

        private static string LocateSqlV21File()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "WebApp.sln")))
                    return Path.Combine(dir.FullName, "SQL_MultiProject_v2_1_Schema.sql");
                dir = dir.Parent;
            }
            return null;
        }

        private string GetSqlV21Content()
        {
            if (_sqlV21Content == null)
            {
                Assert.IsNotNull(_sqlV21FilePath, "Không tìm thấy SQL_MultiProject_v2_1_Schema.sql.");
                Assert.IsTrue(File.Exists(_sqlV21FilePath), "File SQL v2.1 không tồn tại: " + _sqlV21FilePath);
                _sqlV21Content = File.ReadAllText(_sqlV21FilePath, Encoding.UTF8);
            }
            return _sqlV21Content;
        }

        [TestMethod]
        public void P0_SqlV21_HasUtf8Bom()
        {
            Assert.IsNotNull(_sqlV21FilePath, "File SQL v2.1 không tìm thấy.");
            Assert.IsTrue(File.Exists(_sqlV21FilePath), "File không tồn tại: " + _sqlV21FilePath);
            var bytes = File.ReadAllBytes(_sqlV21FilePath);
            Assert.IsTrue(bytes.Length >= 3, "File SQL v2.1 quá nhỏ.");
            Assert.AreEqual(0xEF, bytes[0], "Byte 0 phải là 0xEF (UTF-8 BOM).");
            Assert.AreEqual(0xBB, bytes[1], "Byte 1 phải là 0xBB (UTF-8 BOM).");
            Assert.AreEqual(0xBF, bytes[2], "Byte 2 phải là 0xBF (UTF-8 BOM).");
        }

        [TestMethod]
        public void P0_SqlV21_NoProdDbReference()
        {
            var c = GetSqlV21Content();
            Assert.IsFalse(c.IndexOf("BVTL_REPORTING_PROD", StringComparison.OrdinalIgnoreCase) >= 0,
                "SQL v2.1 không được chứa tên DB PROD.");
        }

        [TestMethod]
        public void P0_SqlV21_NoDropTable()
        {
            var c = GetSqlV21Content();
            Assert.IsFalse(c.IndexOf("DROP TABLE", StringComparison.OrdinalIgnoreCase) >= 0,
                "SQL v2.1 không được chứa DROP TABLE.");
        }

        [TestMethod]
        public void P0_SqlV21_HasProdGuard()
        {
            var c = GetSqlV21Content();
            Assert.IsTrue(
                c.IndexOf("PROD", StringComparison.OrdinalIgnoreCase) >= 0
                && c.IndexOf("RAISERROR", StringComparison.OrdinalIgnoreCase) >= 0,
                "SQL v2.1 phải có PROD guard với RAISERROR.");
        }

        [TestMethod]
        public void P0_SqlV21_NoMojibake()
        {
            Assert.IsNotNull(_sqlV21FilePath, "File SQL v2.1 không tìm thấy.");
            var raw = File.ReadAllBytes(_sqlV21FilePath);
            var decoded = Encoding.UTF8.GetString(raw);
            Assert.IsFalse(decoded.IndexOf('�') >= 0, "SQL v2.1 chứa U+FFFD — mojibake.");
            Assert.IsFalse(
                Regex.IsMatch(decoded, @"[Ã][ -¿]|Â |á[º-»]|Ä‘"),
                "SQL v2.1 chứa chuỗi mojibake tiếng Việt.");
            Assert.IsTrue(
                decoded.Contains("Nâng cấp") || decoded.Contains("Dự Án") || decoded.Contains("dự án") || decoded.Contains("nâng cấp"),
                "SQL v2.1 phải chứa text tiếng Việt mẫu.");
        }

        [TestMethod]
        public void P0_SqlV21_IsIdempotent()
        {
            var c = GetSqlV21Content();
            Assert.IsTrue(c.IndexOf("IF OBJECT_ID", StringComparison.OrdinalIgnoreCase) >= 0, "Phải dùng OBJECT_ID guard.");
            Assert.IsTrue(c.IndexOf("COL_LENGTH", StringComparison.OrdinalIgnoreCase) >= 0, "Phải dùng COL_LENGTH guard.");
        }

        // ── P1: Schema content ─────────────────────────────────────────────────────

        [TestMethod]
        public void P1_SqlV21_ContainsRedcapProjectProfile()
        {
            var c = GetSqlV21Content();
            Assert.IsTrue(c.Contains("REDCAP_PROJECT_PROFILE"), "Phải chứa bảng REDCAP_PROJECT_PROFILE.");
            Assert.IsTrue(c.Contains("DAS16_Owned_REDCAP_PROJECT_PROFILE"), "Phải chứa ownership marker.");
        }

        [TestMethod]
        public void P1_SqlV21_ContainsPeriodStartDay()
        {
            var c = GetSqlV21Content();
            Assert.IsTrue(c.Contains("PeriodStartDay"), "Phải chứa cột PeriodStartDay.");
        }

        [TestMethod]
        public void P1_SqlV21_ContainsExportMode()
        {
            var c = GetSqlV21Content();
            Assert.IsTrue(c.Contains("ExportMode"), "Phải chứa cột ExportMode.");
        }

        [TestMethod]
        public void P1_SqlV21_ContainsIsIdentifierAndFieldOrder()
        {
            var c = GetSqlV21Content();
            Assert.IsTrue(c.Contains("IsIdentifier"), "Phải chứa cột IsIdentifier.");
            Assert.IsTrue(c.Contains("FieldOrder"), "Phải chứa cột FieldOrder.");
        }

        // ── P2: DTO defaults + hash stability ─────────────────────────────────────

        [TestMethod]
        public async Task P2_DiscoverResult_DefaultsCorrect()
        {
            var stub = new DiscoveryStubApiBase();
            stub.ContentResponses["metadata"] = () => Ok200(SampleMetadataJson());

            var svc = new RedcapDiscoveryService(new InMemoryApiRepo2(), new InMemoryDiscoveryRepo(), stub, new SecretProtector(TestMasterKey));
            var req = new RedcapDiscoveryRequest { HrefApi = "https://rc.test/api/", PlainTokenApi = "TESTTOKEN", MaDuAn = "DEMO" };
            var res = await svc.DiscoverAsync(req, "tester", null, "127.0.0.1");

            Assert.IsTrue(res.Success);
            Assert.AreEqual("RECORD", res.Data.SuggestedExportMode);
            Assert.AreEqual("raw", res.Data.SuggestedRawOrLabel);
        }

        [TestMethod]
        public async Task P2_ProfileHash_Stable_SameInputSameHash()
        {
            var stub = new DiscoveryStubApiBase();
            stub.ContentResponses["metadata"] = () => Ok200(SampleMetadataJson());
            stub.ContentResponses["project"] = () => Ok200(SampleProjectJson());
            stub.ContentResponses["instrument"] = () => Ok200(SampleInstrumentJson());
            stub.ContentResponses["dag"] = () => Ok200(SampleDagJson());
            stub.ContentResponses["exportFieldNames"] = () => Ok200("[]");
            stub.ContentResponses["repeatingFormsEvents"] = () => Ok200("[]");
            stub.ContentResponses["version"] = () => Ok200("10.6.0");

            var svc = new RedcapDiscoveryService(new InMemoryApiRepo2(), new InMemoryDiscoveryRepo(), stub, new SecretProtector(TestMasterKey));
            var req = new RedcapDiscoveryRequest { HrefApi = "https://rc.test/api/", PlainTokenApi = "TESTTOKEN", MaDuAn = "DEMO" };

            var res1 = await svc.DiscoverAsync(req, "t", null, "127.0.0.1");
            var res2 = await svc.DiscoverAsync(req, "t", null, "127.0.0.1");

            Assert.IsTrue(res1.Success && res2.Success);
            Assert.IsNotNull(res1.Data.ProfileHash);
            Assert.AreEqual(res1.Data.ProfileHash, res2.Data.ProfileHash, "ProfileHash phải ổn định với cùng input.");
        }

        // ── P1 Review Fixes Regression Tests ──────────────────────────────────────

        [TestMethod]
        public void P1_SqlV21_SysSettingUsesUpdatedByAndUpdatedDate()
        {
            var c = GetSqlV21Content();
            Assert.IsFalse(c.Contains("UpdatedAt"), "BVTL_SYS_SETTING không có cột UpdatedAt — phải dùng UpdatedDate.");
            Assert.IsTrue(c.Contains("UpdatedBy, UpdatedDate"), "Phải dùng UpdatedBy, UpdatedDate khi insert BVTL_SYS_SETTING.");
            Assert.IsTrue(c.Contains("N'DAS-16:"), "Mô tả tiếng Việt trong §5 phải có tiền tố N'.");
        }

        [TestMethod]
        public async Task P1_Discover_RejectsNonHttpUrl_AndHttp200JsonErrorWithoutEchoingToken()
        {
            var stub = new DiscoveryStubApiBase();
            var svc = new RedcapDiscoveryService(new InMemoryApiRepo2(), new InMemoryDiscoveryRepo(), stub, new SecretProtector(TestMasterKey));

            var rBadUrl = await svc.DiscoverAsync(new RedcapDiscoveryRequest
            {
                HrefApi = "file:///etc/passwd", PlainTokenApi = "SUPERSECRETTOK123", MaDuAn = "DEMO"
            }, "tester", null, "127.0.0.1");
            Assert.IsFalse(rBadUrl.Success);
            Assert.AreEqual("INVALID_URL", rBadUrl.ErrorCode);

            stub.ContentResponses["metadata"] = () => Ok200("{\"error\":\"Access denied for SUPERSECRETTOK123\"}");
            var rErrObj = await svc.DiscoverAsync(new RedcapDiscoveryRequest
            {
                HrefApi = "https://rc.test/api/", PlainTokenApi = "SUPERSECRETTOK123", MaDuAn = "DEMO"
            }, "tester", null, "127.0.0.1");
            Assert.IsFalse(rErrObj.Success);
            Assert.AreEqual("REDCAP_METADATA_ERROR", rErrObj.ErrorCode);
            Assert.IsFalse((rErrObj.Message ?? "").Contains("SUPERSECRETTOK123"), "Không được echo token trong error message.");
        }

        [TestMethod]
        public void P1_SaveApi_UpdateWithNullExportMode_PreservesExistingReportMode()
        {
            var repo = new InMemoryApiRepo2();
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), null);

            var created = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "RPT_KEEP", MaDuAn = "DEMO", HrefApi = "https://rc.test/api/",
                PlainTokenApi = "TOK1234567890", ExportMode = "REPORT", ReportId = "2507"
            }, "admin", 1, "127.0.0.1");
            Assert.IsTrue(created.Success, created.Message);
            Assert.AreEqual("REPORT", created.Data.ExportMode);

            var updated = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Id = created.Data.Api_Id, Api_Code = "RPT_KEEP", MaDuAn = "DEMO",
                HrefApi = "https://rc.test/api/", ExportMode = null, ReportId = "2507"
            }, "admin", 1, "127.0.0.1");
            Assert.IsTrue(updated.Success, updated.Message);
            Assert.AreEqual("REPORT", updated.Data.ExportMode, "Cập nhật không truyền ExportMode phải giữ nguyên REPORT cũ.");
        }
    }
}
