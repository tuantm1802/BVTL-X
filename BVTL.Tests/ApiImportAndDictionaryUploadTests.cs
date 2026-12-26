using ClosedXML.Excel;
using Common.Common;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class ApiImportAndDictionaryUploadTests
    {
        private static readonly string TestMasterKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        private class InMemoryApiRepo : IApiRegistryRepository
        {
            private int _nextId = 1;
            public List<ApiStoredRecordDto> Apis { get; } = new List<ApiStoredRecordDto>();
            public Dictionary<int, List<RedcapDataDictionaryDto>> DictVersions { get; } = new Dictionary<int, List<RedcapDataDictionaryDto>>();
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();

            public List<ApiStoredRecordDto> GetApis(string maDuAn = null) =>
                Apis.Where(a => string.IsNullOrEmpty(maDuAn) || a.MaDuAn == maDuAn).ToList();
            public ApiStoredRecordDto GetApiById(int apiId) => Apis.FirstOrDefault(a => a.Api_Id == apiId);
            public ApiStoredRecordDto GetApiByCode(string apiCode) => Apis.FirstOrDefault(a => string.Equals(a.Api_Code, apiCode, StringComparison.OrdinalIgnoreCase));
            public int InsertApi(ApiStoredRecordDto record) { record.Api_Id = _nextId++; Apis.Add(record); return record.Api_Id; }
            public void UpdateApi(ApiStoredRecordDto record)
            {
                var idx = Apis.FindIndex(a => a.Api_Id == record.Api_Id);
                if (idx >= 0) Apis[idx] = record;
            }
            public void SetApiActive(int apiId, bool isActive) { var a = GetApiById(apiId); if (a != null) a.IsActive = isActive; }
            public int GetLatestDictVersion(string maDuAn, int apiId) => DictVersions.Count == 0 ? 0 : DictVersions.Keys.Max();
            public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId, int? dictVersion = null)
            {
                int ver = dictVersion ?? GetLatestDictVersion(maDuAn, apiId);
                return DictVersions.ContainsKey(ver) ? DictVersions[ver] : new List<RedcapDataDictionaryDto>();
            }
            public void SaveDataDictionaryVersion(string maDuAn, int apiId, int dictVersion, List<RedcapDataDictionaryDto> fields)
            {
                DictVersions[dictVersion] = fields;
            }
            public void WriteAuditLog(AuditLogDto audit) => Audits.Add(audit);
            public void UpdateApiSyncCursors(int apiId, DateTime? incrementalCursor, DateTime? lastFullSyncAt) { }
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

        private class FakeHttpContext : HttpContextBase
        {
            public override HttpResponseBase Response { get; } = new FakeHttpResponse();
            public override HttpSessionStateBase Session { get; } = new FakeSession();
        }

        private class FakeHttpResponse : HttpResponseBase
        {
            public override int StatusCode { get; set; } = 200;
            public override bool TrySkipIisCustomErrors { get; set; }
        }

        private class TestableApiController : ApiController
        {
            public UserLogin FakeUser { get; set; }
            public TestableApiController(IApiRegistryService svc)
                : base(null, null, svc, new SecretProtector(TestMasterKey), null) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override string GetClientIpAddress() => "127.0.0.1";
        }

        [TestMethod]
        public void ParseRedcapDataDictionaryCsv_MatchesMetadataJsonParser()
        {
            var now = new DateTime(2026, 12, 26);
            string csv = "\uFEFF" +
                "Variable / Field Name,Form Name,Section Header,Field Type,Field Label,\"Choices, Calculations, OR Slider Labels\",Text Validation Type OR Show Slider Number,Text Validation Min,Text Validation Max,Identifier?,Branching Logic (Show field only if...),Required Field?,Field Annotation\r\n" +
                "subj_id,demographics,,text,Subject ID,,,,,,,y,\r\n" +
                "ho_ten,demographics,Thông tin cá nhân,text,\"Họ, tên\r\nđầy đủ\",,,,,y,,y,@HIDDEN-SURVEY\r\n" +
                "gioi_tinh,demographics,,radio,Giới tính,\"1, Nam | 2, Nữ\",,,,,[subj_id] <> '',,\r\n";

            string json = @"[
                {""field_name"":""subj_id"",""form_name"":""demographics"",""section_header"":null,""field_type"":""text"",""field_label"":""Subject ID"",""select_choices_or_calculations"":null,""text_validation_type_or_show_slider_number"":null,""text_validation_min"":null,""text_validation_max"":null,""identifier"":null,""branching_logic"":null,""required_field"":""y"",""field_annotation"":null},
                {""field_name"":""ho_ten"",""form_name"":""demographics"",""section_header"":""Thông tin cá nhân"",""field_type"":""text"",""field_label"":""Họ, tên\r\nđầy đủ"",""select_choices_or_calculations"":null,""text_validation_type_or_show_slider_number"":null,""text_validation_min"":null,""text_validation_max"":null,""identifier"":""y"",""branching_logic"":null,""required_field"":""y"",""field_annotation"":""@HIDDEN-SURVEY""},
                {""field_name"":""gioi_tinh"",""form_name"":""demographics"",""section_header"":null,""field_type"":""radio"",""field_label"":""Giới tính"",""select_choices_or_calculations"":""1, Nam | 2, Nữ"",""text_validation_type_or_show_slider_number"":null,""text_validation_min"":null,""text_validation_max"":null,""identifier"":null,""branching_logic"":""[subj_id] <> ''"",""required_field"":null,""field_annotation"":null}
            ]";

            var fromCsv = RedcapCsvParser.ParseRedcapDataDictionaryCsv(csv, "DEMO_P2", 10, now);
            var fromJson = ApiRegistryService.ParseRedcapMetadataJson(json, "DEMO_P2", 10, now);

            Assert.AreEqual(fromJson.Count, fromCsv.Count);
            for (int i = 0; i < fromJson.Count; i++)
            {
                Assert.AreEqual(fromJson[i].FieldName, fromCsv[i].FieldName);
                Assert.AreEqual(fromJson[i].FormName, fromCsv[i].FormName);
                Assert.AreEqual(fromJson[i].SectionHeader, fromCsv[i].SectionHeader);
                Assert.AreEqual(fromJson[i].FieldType, fromCsv[i].FieldType);
                Assert.AreEqual(fromJson[i].FieldLabel, fromCsv[i].FieldLabel);
                Assert.AreEqual(fromJson[i].ChoicesJson, fromCsv[i].ChoicesJson);
                Assert.AreEqual(fromJson[i].IsRequired, fromCsv[i].IsRequired);
                Assert.AreEqual(fromJson[i].IsIdentifier, fromCsv[i].IsIdentifier);
                Assert.AreEqual(fromJson[i].FieldAnnotation, fromCsv[i].FieldAnnotation);
                Assert.AreEqual(fromJson[i].FieldOrder, fromCsv[i].FieldOrder);
                Assert.AreEqual("UPLOAD", fromCsv[i].Source);
                Assert.AreEqual("API", fromJson[i].Source);
            }
        }

        [TestMethod]
        public void UploadDataDictionaryCsv_VersionsAndDetectsSchemaDrift()
        {
            var repo = new InMemoryApiRepo();
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), null);
            var api = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "P2_DICT", MaDuAn = "DEMO_P2", HrefApi = "https://rc.test/api/",
                PlainTokenApi = "TOK1234567890"
            }, "admin", 1, "127.0.0.1");
            Assert.IsTrue(api.Success);

            string csvV1 = "Variable / Field Name,Form Name,Field Type,Field Label\r\n" +
                           "record_id,main,text,ID\r\n" +
                           "age,main,text,Tuổi\r\n";
            var r1 = svc.UploadDataDictionaryCsv(api.Data.Api_Id, csvV1, "admin", 1, "127.0.0.1");
            Assert.IsTrue(r1.Success, r1.Message);
            Assert.AreEqual(1, r1.Data.DictVersion);
            Assert.AreEqual(2, r1.Data.TotalFields);
            Assert.AreEqual("UPLOAD", repo.DictVersions[1][0].Source);

            string csvV2 = "Variable / Field Name,Form Name,Field Type,Field Label\r\n" +
                           "record_id,main,text,ID\r\n" +
                           "age,main,dropdown,Nhóm tuổi\r\n" +
                           "city,main,dropdown,Tỉnh\r\n";
            var r2 = svc.UploadDataDictionaryCsv(api.Data.Api_Id, csvV2, "admin", 1, "127.0.0.1");
            Assert.IsTrue(r2.Success, r2.Message);
            Assert.AreEqual(2, r2.Data.DictVersion);
            Assert.IsTrue(r2.Data.HasDrift);
            Assert.AreEqual(1, r2.Data.AddedCount);
            Assert.AreEqual(1, r2.Data.ModifiedCount);
            Assert.IsTrue(repo.Audits.Any(a => a.ActionCode == "API_DICT_UPLOAD"));
        }

        [TestMethod]
        public void ImportApisPendingToken_CreatesInactivePendingToken_AndPreservesExistingTokenOnUpdate()
        {
            var repo = new InMemoryApiRepo();
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), null);

            // Existing API with encrypted token
            var existing = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "P2_EXIST", MaDuAn = "DEMO_P2", HrefApi = "https://rc.test/api/",
                PlainTokenApi = "EXISTINGSECRET123", IsActive = true
            }, "admin", 1, "127.0.0.1");
            string origCipher = repo.GetApiById(existing.Data.Api_Id).TokenApi;

            var res = svc.ImportApisPendingToken(new List<ApiBulkImportRowDto>
            {
                new ApiBulkImportRowDto { RowNumber = 2, MaDuAn = "DEMO_P2", Api_Code = "P2_NEW", HrefApi = "https://rc.test/api/", ExportMode = "RECORD", IsActive = true },
                new ApiBulkImportRowDto { RowNumber = 3, MaDuAn = "DEMO_P2", Api_Code = "P2_EXIST", NameSyncdata = "Updated Name", HrefApi = "https://rc.test/api/", ExportMode = "RECORD" },
                new ApiBulkImportRowDto { RowNumber = 4, MaDuAn = "DEMO_P2", Api_Code = "P2_BADRPT", HrefApi = "https://rc.test/api/", ExportMode = "REPORT", ReportId = "" }
            }, "admin", 1, "127.0.0.1");

            Assert.IsTrue(res.Success);
            Assert.AreEqual(1, res.Data.CreatedCount);
            Assert.AreEqual(1, res.Data.UpdatedCount);
            Assert.AreEqual(1, res.Data.SkippedCount);

            var created = repo.GetApiByCode("P2_NEW");
            Assert.IsNotNull(created);
            Assert.AreEqual(string.Empty, created.TokenApi);
            Assert.IsFalse(created.IsActive, "API chờ token phải bị ép IsActive=false.");
            Assert.AreEqual("(Chờ nhập token)", created.TokenMaskedPreview);
            Assert.AreEqual("raw", created.RawOrLabel);

            var updated = repo.GetApiByCode("P2_EXIST");
            Assert.AreEqual(origCipher, updated.TokenApi, "Import không được xóa/ghi đè token hiện có.");
            Assert.AreEqual("Updated Name", updated.NameSyncdata);
            Assert.IsTrue(updated.IsActive);
            Assert.IsTrue(repo.Audits.Any(a => a.ActionCode == "API_BULK_IMPORT"));
        }

        [TestMethod]
        public void BulkImportParsers_RejectNonEmptyTokenColumn_AndExcelRoundTripsTemplate()
        {
            string badCsv = "MaDuAn,Api_Code,HrefApi,TokenApi\r\nDEMO_P2,BAD_1,https://rc.test/api/,SECRET_TOKEN\r\n";
            var csvRes = RedcapCsvParser.ParseApiImportCsv(badCsv);
            Assert.IsFalse(csvRes.Success);
            Assert.AreEqual("TOKEN_NOT_ALLOWED_IN_IMPORT_FILE", csvRes.ErrorCode);

            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("Apis");
                ws.Cell(1, 1).Value = "MaDuAn";
                ws.Cell(1, 2).Value = "Api_Code";
                ws.Cell(1, 3).Value = "HrefApi";
                ws.Cell(1, 4).Value = "Token";
                ws.Cell(2, 1).Value = "DEMO_P2";
                ws.Cell(2, 2).Value = "BAD_XLS";
                ws.Cell(2, 3).Value = "https://rc.test/api/";
                ws.Cell(2, 4).Value = "LEAKED";
                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    ms.Position = 0;
                    var xlsBad = ApiController.ParseApiImportExcel(ms);
                    Assert.IsFalse(xlsBad.Success);
                    Assert.AreEqual("TOKEN_NOT_ALLOWED_IN_IMPORT_FILE", xlsBad.ErrorCode);
                }
            }

            // Round-trip template generated by Admin controller
            var ctrl = new TestableApiController(new ApiRegistryService(new InMemoryApiRepo(), new SecretProtector(TestMasterKey), null))
            {
                FakeUser = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);
            var file = ctrl.DownloadApiImportTemplate() as FileContentResult;
            Assert.IsNotNull(file);
            using (var ms = new MemoryStream(file.FileContents))
            {
                var parsed = ApiController.ParseApiImportExcel(ms);
                Assert.IsTrue(parsed.Success, parsed.Message);
                Assert.AreEqual(1, parsed.Data.Count);
                Assert.AreEqual("DEMO_P2_MAIN", parsed.Data[0].Api_Code);
            }
        }

        [TestMethod]
        public void ApiController_Das17Endpoints_Return403ForNonAdmin()
        {
            var ctrl = new TestableApiController(new ApiRegistryService(new InMemoryApiRepo(), new SecretProtector(TestMasterKey), null))
            {
                FakeUser = new UserLogin { UserID = 5, UserName = "user", IsAdmin = false }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            ctrl.DownloadApiImportTemplate();
            Assert.AreEqual(403, ctrl.Response.StatusCode);

            ctrl.Response.StatusCode = 200;
            ctrl.ImportApisFile(null);
            Assert.AreEqual(403, ctrl.Response.StatusCode);

            ctrl.Response.StatusCode = 200;
            ctrl.UploadDataDictionaryCsv(1, null);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
        }

        [TestMethod]
        public void ControlProjectView_HasDas17Controls_AndPreservesUtf8Bom()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            while (!string.IsNullOrEmpty(dir) && !File.Exists(Path.Combine(dir, "WebApp.sln")))
                dir = Directory.GetParent(dir)?.FullName;
            Assert.IsNotNull(dir);

            var path = Path.Combine(dir, "WebApp", "Views", "ControlProject", "Index.cshtml");
            var raw = File.ReadAllBytes(path);
            Assert.IsTrue(raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF, "Missing UTF-8 BOM.");
            var text = Encoding.UTF8.GetString(raw, 3, raw.Length - 3);
            Assert.IsTrue(text.Contains("/Api/DownloadApiImportTemplate"));
            Assert.IsTrue(text.Contains("/Api/ImportApisFile"));
            Assert.IsTrue(text.Contains("/Api/UploadDataDictionaryCsv"));
        }
    }
}
