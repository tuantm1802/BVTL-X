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
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class RedcapValueStoreTests
    {
        private class FakeGenericRepo : IGenericRedcapRepository
        {
            public string LastRebuildProject;
            public int? LastRebuildApiId;
            public List<RedcapRawRecordDto> GetExistingKeys(string maDuAn, int apiId) => new List<RedcapRawRecordDto>();
            public int InsertRawRecord(RedcapRawRecordDto record) => 1;
            public int UpdateRawRecord(RedcapRawRecordDto record) => 1;
            public int MarkDeletedExcept(string maDuAn, int apiId, IEnumerable<string> presentUniqueKeys) => 0;
            public RedcapBatchUpsertResult UpsertBatch(string maDuAn, int apiId, IList<RedcapRawRecordDto> batch) => new RedcapBatchUpsertResult();
            public RedcapValueRebuildResultDto RebuildValueStore(string maDuAn, int? apiId = null)
            {
                LastRebuildProject = maDuAn;
                LastRebuildApiId = apiId;
                return new RedcapValueRebuildResultDto
                {
                    MaDuAn = maDuAn,
                    ApiId = apiId,
                    RebuiltRecords = 12,
                    InsertedValues = 140,
                    UsedStoredProc = true,
                    SchemaReady = true,
                    Message = "OK"
                };
            }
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

        private class FakeHttpContext : HttpContextBase
        {
            public override HttpResponseBase Response { get; } = new FakeHttpResponse();
            public override HttpSessionStateBase Session { get; } = new FakeSession();
        }

        private class TestableControlProjectController : ControlProjectController
        {
            public UserLogin FakeUser { get; set; }
            public TestableControlProjectController(IGenericRedcapRepository repo)
                : base(null, null, null, null, null, null, repo) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
        }

        [TestMethod]
        public void Flattener_HandlesCheckbox_TypedValues_Truncation_AndExcludesSystemFields()
        {
            string longText = new string('A', 260);
            string json = @"{
                ""record_id"": ""R001"",
                ""redcap_event_name"": ""baseline_arm_1"",
                ""redcap_repeat_instrument"": ""visit"",
                ""redcap_repeat_instance"": ""1"",
                ""redcap_data_access_group"": ""hn_01"",
                ""empty_field"": """",
                ""null_field"": null,
                ""age"": ""27.5"",
                ""visit_date"": ""2026-12-26"",
                ""visit_date_vn"": ""26/12/2026"",
                ""dich_vu___1"": ""1"",
                ""dich_vu___2"": ""0"",
                ""dich_vu___3"": ""Checked"",
                ""note"": """ + longText + @"""
            }";

            var vals = RedcapValueFlattener.Flatten(99, "P2", 10, json);

            Assert.IsFalse(vals.Any(v => v.FieldName.StartsWith("redcap_")), "System fields must be excluded");
            Assert.IsFalse(vals.Any(v => v.FieldName == "empty_field" || v.FieldName == "null_field"));

            var age = vals.First(v => v.FieldName == "age");
            Assert.AreEqual(27.5m, age.ValueNum);
            Assert.IsNull(age.ValueDate);
            Assert.AreEqual("", age.ChoiceCode);

            var dIso = vals.First(v => v.FieldName == "visit_date");
            Assert.IsNotNull(dIso.ValueDate);
            Assert.AreEqual(new DateTime(2026, 12, 26), dIso.ValueDate.Value.Date);

            var dVn = vals.First(v => v.FieldName == "visit_date_vn");
            Assert.IsNotNull(dVn.ValueDate);
            Assert.AreEqual(new DateTime(2026, 12, 26), dVn.ValueDate.Value.Date);

            var cb = vals.Where(v => v.FieldName == "dich_vu").OrderBy(v => v.ChoiceCode).ToList();
            Assert.AreEqual(2, cb.Count, "Only checked checkboxes should be stored");
            Assert.AreEqual("1", cb[0].ChoiceCode);
            Assert.AreEqual("3", cb[1].ChoiceCode);

            var note = vals.First(v => v.FieldName == "note");
            Assert.AreEqual(200, note.ValueText.Length, "ValueText must be truncated to 200 chars");
        }

        [TestMethod]
        public void Flattener_InvalidJson_ReturnsEmptyListWithoutThrowing()
        {
            var vals = RedcapValueFlattener.Flatten(1, "P2", 10, "{not-valid-json");
            Assert.AreEqual(0, vals.Count);
        }

        [TestMethod]
        public void ControlProject_RebuildValueStore_BlocksNonAdmin403_AllowsAdmin()
        {
            var repo = new FakeGenericRepo();
            var ctrl = new TestableControlProjectController(repo);
            var ctx = new FakeHttpContext();
            ctrl.ControllerContext = new ControllerContext(ctx, new RouteData(), ctrl);

            // Non-admin -> 403
            var nonAdmin = new UserLogin { UserID = 2, UserName = "user2", IsAdmin = false };
            ctx.Session["USER_SESSION"] = nonAdmin;
            ctrl.FakeUser = nonAdmin;
            var res403 = ctrl.RebuildValueStore("P2", 10) as JsonResult;
            Assert.AreEqual(403, ctx.Response.StatusCode);
            Assert.IsNotNull(res403);
            Assert.IsNull(repo.LastRebuildProject);

            // Admin -> 200
            ctx.Response.StatusCode = 200;
            var admin = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true };
            ctx.Session["USER_SESSION"] = admin;
            ctrl.FakeUser = admin;
            var res200 = ctrl.RebuildValueStore("P2", 10) as JsonResult;
            Assert.AreEqual(200, ctx.Response.StatusCode);
            Assert.AreEqual("P2", repo.LastRebuildProject);
            Assert.AreEqual(10, repo.LastRebuildApiId);
            Assert.IsNotNull(res200);
        }

        [TestMethod]
        public void SqlV2_1_Das19_HasBom_PageCompression_RebuildSp_NoDropTable()
        {
            var sqlPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\SQL_MultiProject_v2_1_Schema.sql"));
            var bytes = File.ReadAllBytes(sqlPath);
            Assert.IsTrue(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "UTF-8 BOM required");

            var sql = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            Assert.IsFalse(Regex.IsMatch(sql, @"\bDROP\s+TABLE\b", RegexOptions.IgnoreCase));
            Assert.IsFalse(sql.Contains("Ã") || sql.Contains("á»") || sql.Contains("Ä‘"));
            Assert.IsTrue(sql.Contains("REDCAP_RECORD_VALUE"));
            Assert.IsTrue(sql.Contains("NVARCHAR(200)"));
            Assert.IsTrue(sql.Contains("DATA_COMPRESSION = PAGE"));
            Assert.IsTrue(sql.Contains("TVP_RedcapRecordValue"));
            Assert.IsTrue(sql.Contains("SP_REDCAP_VALUE_REBUILD"));
            Assert.IsTrue(sql.Contains("DAS19_Applied"));
        }
    }
}
