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
    public class IndicatorEngineTests
    {
        private class FakeIndicatorRepo : IIndicatorEngineRepository
        {
            public List<IndicatorDefDto> Defs { get; } = new List<IndicatorDefDto>();
            public List<RedcapDataDictionaryDto> Dict { get; } = new List<RedcapDataDictionaryDto>();
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();
            public Dictionary<string, List<IndicatorResultRowDto>> SqlResults { get; } = new Dictionary<string, List<IndicatorResultRowDto>>(StringComparer.OrdinalIgnoreCase);
            public List<IndicatorPreviewRecordDto> PreviewRows { get; } = new List<IndicatorPreviewRecordDto>();

            public List<IndicatorDefDto> GetIndicators(string maDuAn, bool activeOnly = false)
                => Defs.Where(d => d.MaDuAn == maDuAn && (!activeOnly || d.IsActive)).ToList();

            public IndicatorDefDto GetIndicatorByCode(string maDuAn, string indicatorCode)
                => Defs.FirstOrDefault(d => d.MaDuAn == maDuAn && string.Equals(d.IndicatorCode, indicatorCode, StringComparison.OrdinalIgnoreCase));

            public IndicatorDefDto SaveIndicator(IndicatorDefDto def, string actor)
            {
                var ex = GetIndicatorByCode(def.MaDuAn, def.IndicatorCode);
                if (ex == null)
                {
                    def.Id = Defs.Count + 1;
                    def.DefVersion = 1;
                    Defs.Add(def);
                    return def;
                }
                def.Id = ex.Id;
                def.DefVersion = ex.DefVersion + 1;
                Defs.Remove(ex);
                Defs.Add(def);
                return def;
            }

            public bool DeactivateIndicator(string maDuAn, string indicatorCode, string actor)
            {
                var ex = GetIndicatorByCode(maDuAn, indicatorCode);
                if (ex == null) return false;
                ex.IsActive = false;
                return true;
            }

            public List<RedcapDataDictionaryDto> GetLatestDictionary(string maDuAn, int? apiId = null) => Dict;
            public List<IndicatorResultRowDto> GetCachedResults(string maDuAn, string indicatorCode, int defVersion, string periodType, string periodKey, List<string> allowedUnits) => new List<IndicatorResultRowDto>();
            public void SaveCachedResults(string maDuAn, string indicatorCode, int defVersion, string periodType, string periodKey, List<IndicatorResultRowDto> rows) { }
            public List<IndicatorResultRowDto> ExecuteIndicatorSql(IndicatorDefDto def, CompiledFilterSql filter, DateTime fromInclusive, DateTime toExclusive, List<string> allowedUnits, string dim1Field, string dim2Field)
                => SqlResults.TryGetValue(def.IndicatorCode, out var list) ? list : new List<IndicatorResultRowDto>();
            public List<IndicatorPreviewRecordDto> QueryPreviewRecords(IndicatorDefDto def, CompiledFilterSql filter, DateTime fromInclusive, DateTime toExclusive, List<string> allowedUnits, int maxRows = 50)
                => PreviewRows.Take(maxRows).ToList();
            public void WriteAuditLog(AuditLogDto audit) => Audits.Add(audit);
        }

        private class FakeProjectRepo : IProjectManagementRepository
        {
            public DuAnV2Dto Project { get; set; }
            public List<DuAnV2Dto> GetAllProjects() => new List<DuAnV2Dto>();
            public DuAnV2Dto GetProjectByCode(string maDuAn) => Project;
            public List<ProjectMetricsDto> GetAllProjectMetrics() => new List<ProjectMetricsDto>();
            public ProjectMetricsDto GetProjectMetrics(string maDuAn) => new ProjectMetricsDto();
            public void InsertProject(DuAnV2Dto project) { }
            public void UpdateProject(DuAnV2Dto project) { }
            public void InsertRenewalLog(DuAnGiaHanLogDto logEntry) { }
            public List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn) => new List<DuAnGiaHanLogDto>();
            public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn) => new List<DuAnFeatureFlagDto>();
            public void UpsertFeatureFlag(DuAnFeatureFlagDto flag) { }
            public void WriteAuditLog(AuditLogDto audit) { }
        }

        private class FakeUnitScope : IProjectUnitScopeService
        {
            public ProjectUnitScopeResult Next { get; set; } = new ProjectUnitScopeResult { IsUnrestricted = true };
            public ProjectUnitScopeResult GetAllowedUnits(UserLogin user, string maDuAn, DateTime? now = null) => Next;
        }

        private class FakeSession : HttpSessionStateBase
        {
            private readonly Dictionary<string, object> _store = new Dictionary<string, object>();
            public override object this[string name] { get => _store.ContainsKey(name) ? _store[name] : null; set => _store[name] = value; }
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

        private class TestableIndicatorController : IndicatorController
        {
            public UserLogin FakeUser { get; set; }
            public TestableIndicatorController(IIndicatorEngineService svc) : base(svc, null) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
        }

        [TestMethod]
        public void PeriodRangeCalculator_SupportsCalendar_Day26_Day30ClampFeb_Quarter_Year()
        {
            var cal = PeriodRangeCalculator.Resolve("MONTH", "2026-03", null);
            Assert.AreEqual(new DateTime(2026, 3, 1), cal.FromInclusive);
            Assert.AreEqual(new DateTime(2026, 4, 1), cal.ToExclusive);

            var cd45 = PeriodRangeCalculator.Resolve("MONTH", "2026-12", 26);
            Assert.AreEqual(new DateTime(2026, 11, 26), cd45.FromInclusive);
            Assert.AreEqual(new DateTime(2026, 12, 26), cd45.ToExclusive);
            Assert.AreEqual("CUSTOM_MONTH", cd45.PeriodType);

            var day30NonLeap = PeriodRangeCalculator.Resolve("MONTH", "2026-03", 30);
            Assert.AreEqual(new DateTime(2026, 2, 28), day30NonLeap.FromInclusive, "Feb 2026 clamps 30 -> 28");
            Assert.AreEqual(new DateTime(2026, 3, 30), day30NonLeap.ToExclusive);

            var q2 = PeriodRangeCalculator.Resolve("QUARTER", "2026-Q2", null);
            Assert.AreEqual(new DateTime(2026, 4, 1), q2.FromInclusive);
            Assert.AreEqual(new DateTime(2026, 7, 1), q2.ToExclusive);

            var y = PeriodRangeCalculator.Resolve("YEAR", "2026", null);
            Assert.AreEqual(new DateTime(2026, 1, 1), y.FromInclusive);
            Assert.AreEqual(new DateTime(2027, 1, 1), y.ToExclusive);
        }

        [TestMethod]
        public void FilterCompiler_ParameterizesSqlInjection_RejectsUnknownField_AndMaxDepth()
        {
            var dict = new List<RedcapDataDictionaryDto>
            {
                new RedcapDataDictionaryDto { FieldName = "gioi_tinh", ChoicesJson = "1, Nam | 2, Nữ" },
                new RedcapDataDictionaryDto { FieldName = "tuoi" }
            };

            // SQL injection payload is safely bound as SqlParameter, never concatenated
            var safe = IndicatorFilterCompiler.Compile(
                "{\"scope\":\"row\",\"all\":[{\"field\":\"gioi_tinh\",\"op\":\"eq\",\"value\":\"2\"},{\"field\":\"tuoi\",\"op\":\"gte\",\"value\":18}]}",
                dict);
            Assert.IsTrue(safe.IsValid, safe.ErrorMessage);
            Assert.IsTrue(safe.WhereSql.Contains("v.RawRecordId = r.Id"));
            Assert.IsTrue(safe.Parameters.Count >= 4);

            // Unknown field rejected
            var badField = IndicatorFilterCompiler.Compile("{\"all\":[{\"field\":\"1=1; DROP TABLE x;--\",\"op\":\"eq\",\"value\":\"1\"}]}", dict);
            Assert.IsFalse(badField.IsValid);

            // Invalid choice code rejected
            var badChoice = IndicatorFilterCompiler.Compile("{\"all\":[{\"field\":\"gioi_tinh\",\"op\":\"eq\",\"value\":\"9\"}]}", dict);
            Assert.IsFalse(badChoice.IsValid);

            // Depth > 3 rejected
            string tooDeep = "{\"all\":[{\"all\":[{\"all\":[{\"all\":[{\"field\":\"tuoi\",\"op\":\"gt\",\"value\":1}]}]}]}]}";
            Assert.IsFalse(IndicatorFilterCompiler.Compile(tooDeep, dict).IsValid);
        }

        [TestMethod]
        public void IndicatorService_SavesIncrementsDefVersion_ComputesRatioFromTotals_AndEnforcesUnitScope()
        {
            var repo = new FakeIndicatorRepo();
            repo.Dict.Add(new RedcapDataDictionaryDto { FieldName = "ket_qua", ChoicesJson = "1, Duong | 2, Am" });
            var projRepo = new FakeProjectRepo { Project = new DuAnV2Dto { MaDuAn = "P2", PeriodStartDay = 26 } };
            var scope = new FakeUnitScope();
            var svc = new IndicatorEngineService(repo, projRepo, scope);

            var admin = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true };
            var s1 = svc.SaveIndicator(new IndicatorUpsertRequest { MaDuAn = "P2", IndicatorCode = "IND_NUM", IndicatorName = "Dương tính", AggType = "COUNT" }, "admin", 1, "127.0.0.1");
            Assert.IsTrue(s1.Success);
            Assert.AreEqual(1, s1.Data.DefVersion);

            var s1v2 = svc.SaveIndicator(new IndicatorUpsertRequest { MaDuAn = "P2", IndicatorCode = "IND_NUM", IndicatorName = "Dương tính v2", AggType = "COUNT" }, "admin", 1, "127.0.0.1");
            Assert.AreEqual(2, s1v2.Data.DefVersion, "Updating indicator must increment DefVersion");
            Assert.AreEqual(2, repo.Audits.Count);

            svc.SaveIndicator(new IndicatorUpsertRequest { MaDuAn = "P2", IndicatorCode = "IND_DEN", IndicatorName = "Tổng XN", AggType = "COUNT" }, "admin", 1, "127.0.0.1");
            svc.SaveIndicator(new IndicatorUpsertRequest { MaDuAn = "P2", IndicatorCode = "IND_RATE", IndicatorName = "Tỷ lệ dương", AggType = "RATIO", NumeratorCode = "IND_NUM", DenominatorCode = "IND_DEN" }, "admin", 1, "127.0.0.1");

            repo.SqlResults["IND_NUM"] = new List<IndicatorResultRowDto>
            {
                new IndicatorResultRowDto { UnitCode = "A", Value = 1m },
                new IndicatorResultRowDto { UnitCode = "B", Value = 9m }
            };
            repo.SqlResults["IND_DEN"] = new List<IndicatorResultRowDto>
            {
                new IndicatorResultRowDto { UnitCode = "A", Value = 10m },
                new IndicatorResultRowDto { UnitCode = "B", Value = 10m }
            };

            var ratio = svc.ComputeIndicator(new IndicatorQueryRequest { MaDuAn = "P2", IndicatorCode = "IND_RATE", PeriodType = "MONTH", PeriodKey = "2026-12" }, admin);
            Assert.IsTrue(ratio.Success);
            Assert.AreEqual(0.5m, ratio.Data.TotalValue, "RATIO must be recomputed from totals (10/20 = 0.5)");

            // Fail-closed unit scope
            scope.Next = new ProjectUnitScopeResult { IsDenied = true, DenyReason = "UNIT_SCOPE_EMPTY" };
            var denied = svc.ComputeIndicator(new IndicatorQueryRequest { MaDuAn = "P2", IndicatorCode = "IND_NUM" }, new UserLogin { UserID = 9, IsAdmin = false });
            Assert.IsFalse(denied.Success);
            Assert.AreEqual("UNIT_SCOPE_EMPTY", denied.ErrorCode);
        }

        [TestMethod]
        public void IndicatorController_BlocksNonAdmin403_AllowsAdmin()
        {
            var repo = new FakeIndicatorRepo();
            var svc = new IndicatorEngineService(repo, new FakeProjectRepo { Project = new DuAnV2Dto { MaDuAn = "P2" } }, new FakeUnitScope());
            var ctrl = new TestableIndicatorController(svc);
            var http = new FakeHttpContext();
            ctrl.ControllerContext = new ControllerContext(http, new RouteData(), ctrl);

            var user = new UserLogin { UserID = 2, IsAdmin = false };
            http.Session["USER_SESSION"] = user;
            ctrl.FakeUser = user;
            ctrl.List("P2");
            Assert.AreEqual(403, http.Response.StatusCode);

            var admin = new UserLogin { UserID = 1, IsAdmin = true };
            http.Session["USER_SESSION"] = admin;
            ctrl.FakeUser = admin;
            http.Response.StatusCode = 200;
            ctrl.Save(new IndicatorUpsertRequest { MaDuAn = "P2", IndicatorCode = "K1", IndicatorName = "Test", AggType = "COUNT" });
            Assert.AreEqual(200, http.Response.StatusCode);
            Assert.AreEqual(1, repo.Defs.Count);
        }

        [TestMethod]
        public void Wave8Files_PreserveUtf8Bom_AndNoMojibake()
        {
            var root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\.."));
            foreach (var rel in new[] { "SQL_MultiProject_v2_Schema.sql", "SQL_MultiProject_v2_1_Schema.sql", @"WebApp\Views\ControlProject\Index.cshtml" })
            {
                var bytes = File.ReadAllBytes(Path.Combine(root, rel));
                Assert.IsTrue(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, rel + " must have UTF-8 BOM");
                var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
                Assert.IsFalse(text.Contains("Ã") || text.Contains("á»") || text.Contains("Ä‘"), rel + " has mojibake");
            }
        }
    }
}
