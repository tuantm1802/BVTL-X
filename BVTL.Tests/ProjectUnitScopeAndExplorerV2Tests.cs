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
    public class ProjectUnitScopeAndExplorerV2Tests
    {
        private class FakeAccessService : IProjectAccessService
        {
            public ProjectAccessResult Next { get; set; }
            public ProjectAccessResult CheckAccess(UserLogin user, string maDuAn, DateTime? now = null) => Next;
            public List<ProjectAccessResult> GetUserAccessibleProjects(UserLogin user, DateTime? now = null) => new List<ProjectAccessResult>();
            public List<ProjectAccessResult> GetUserProjects(UserLogin user, DateTime? now = null) => new List<ProjectAccessResult>();
        }

        private class FakeProjectRepo : IProjectManagementRepository
        {
            public DuAnV2Dto Project { get; set; }
            public List<DuAnV2Dto> GetAllProjects() => Project != null ? new List<DuAnV2Dto> { Project } : new List<DuAnV2Dto>();
            public DuAnV2Dto GetProjectByCode(string maDuAn) => Project;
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

        private class FakeUnitRepo : IProjectUnitRepository
        {
            public List<ProjectUnitDto> Units { get; } = new List<ProjectUnitDto>();
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();
            public int RecalcReturns { get; set; } = 7;

            public List<ProjectUnitDto> GetUnits(string maDuAn, bool activeOnly = false)
                => Units.Where(u => u.MaDuAn == maDuAn && (!activeOnly || u.IsActive)).ToList();

            public void UpsertUnit(ProjectUnitDto unit, string actorUserName = null)
            {
                var ex = Units.FirstOrDefault(u => u.MaDuAn == unit.MaDuAn && u.UnitCode == unit.UnitCode);
                if (ex != null) Units.Remove(ex);
                Units.Add(unit);
            }

            public void EnsureUnitExists(string maDuAn, string unitCode, string unitName = null)
            {
                if (!Units.Any(u => u.MaDuAn == maDuAn && u.UnitCode == unitCode))
                    Units.Add(new ProjectUnitDto { MaDuAn = maDuAn, UnitCode = unitCode, UnitName = unitName, CityCode = null, IsActive = true });
            }

            public int RecalculateRawRecordUnits(string maDuAn) => RecalcReturns;
            public void WriteAuditLog(AuditLogDto audit) => Audits.Add(audit);
        }

        private class PagedExplorerRepo : IGenericDataExplorerRepository
        {
            public GenericExplorerQuery LastQuery { get; private set; }
            public int? LastMaxRowsOverride { get; private set; }
            public PagedRawRecordsResult NextPaged { get; set; } = new PagedRawRecordsResult();
            public List<RedcapDataDictionaryDto> Dict { get; } = new List<RedcapDataDictionaryDto>();

            public List<RedcapRawRecordDto> GetRawRecords(string maDuAn, int? apiId = null, int maxRows = 5000)
                => throw new AssertFailedException("Expected SQL-paged QueryRawRecordsPaged path!");

            public PagedRawRecordsResult QueryRawRecordsPaged(GenericExplorerQuery query, int? maxRowsOverride = null)
            {
                LastQuery = query;
                LastMaxRowsOverride = maxRowsOverride;
                return NextPaged;
            }

            public List<RedcapDataDictionaryDto> GetLatestDataDictionary(string maDuAn, int? apiId = null) => Dict;
            public List<SyncLogEntry> GetRecentSyncLogs(string maDuAn, int limit = 20) => new List<SyncLogEntry>();
            public List<AuditLogDto> GetRecentLifecycleAudits(string maDuAn, int limit = 15) => new List<AuditLogDto>();
            public int CountRawRecords(string maDuAn) => NextPaged.TotalRows;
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

        private class TestableExplorerController : GenericExplorerController
        {
            public UserLogin FakeUser { get; set; }
            public TestableExplorerController(IGenericDataExplorerService svc, IProjectAccessService acc, IProjectUnitScopeService scope)
                : base(svc, acc, scope) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override string GetCurrentProjectCode() => "P2";
        }

        private class TestableControlController : ControlProjectController
        {
            public UserLogin FakeUser { get; set; }
            public TestableControlController(IProjectUnitRepository unitRepo)
                : base(null, null, null, null, null, null, null, unitRepo) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
        }

        private class StubApiRegistry : IApiRegistryService
        {
            public List<ApiRegistryItemDto> GetApisByProject(string maDuAn = null) => new List<ApiRegistryItemDto>();
            public ApiRegistryItemDto GetApiById(int apiId) => null;
            public ProjectOperationResult<ApiRegistryItemDto> SaveApi(ApiUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => null;
            public ProjectOperationResult<bool> DeactivateApi(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => null;
            public string ResolveDecryptedToken(string storedToken, string keyVersion = null) => null;
            public System.Threading.Tasks.Task<ApiConnectionTestResult> TestConnectionAsync(int apiId, string actorUserName = null, long? actorUserId = null, string ipAddress = null) => null;
            public System.Threading.Tasks.Task<ApiConnectionTestResult> TestConnectionRawAsync(string hrefApi, string plainToken, int timeoutSeconds = 30) => null;
            public System.Threading.Tasks.Task<ProjectOperationResult<MetadataSyncResultDto>> SyncDataDictionaryAndDetectDriftAsync(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => null;
            public ProjectOperationResult<ApiBulkImportResultDto> ImportApisPendingToken(List<ApiBulkImportRowDto> rows, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => null;
            public ProjectOperationResult<MetadataSyncResultDto> UploadDataDictionaryCsv(int apiId, string csvContent, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => null;
            public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId) => new List<RedcapDataDictionaryDto>();
        }

        [TestMethod]
        public void UnitScopeService_HandlesAll6Cases_InclBidirectional34And63Mapping_AndNullCity()
        {
            var access = new FakeAccessService();
            var projRepo = new FakeProjectRepo { Project = new DuAnV2Dto { MaDuAn = "P2", UnitMappingMode = UnitMappingMode.Dag } };
            var unitRepo = new FakeUnitRepo();
            unitRepo.Units.Add(new ProjectUnitDto { MaDuAn = "P2", UnitCode = "dag_hpg_old", CityCode = "HPG_OLD", IsActive = true });
            unitRepo.Units.Add(new ProjectUnitDto { MaDuAn = "P2", UnitCode = "dag_hpg_new", CityCode = "HPG", IsActive = true });
            unitRepo.Units.Add(new ProjectUnitDto { MaDuAn = "P2", UnitCode = "dag_hcm", CityCode = "HCM", IsActive = true });
            unitRepo.Units.Add(new ProjectUnitDto { MaDuAn = "P2", UnitCode = "dag_unmapped", CityCode = null, IsActive = true });
            unitRepo.Units.Add(new ProjectUnitDto { MaDuAn = "P2", UnitCode = "dag_special", CityCode = null, IsActive = true });

            var mappings = new[] { new KeyValuePair<string, string>("HPG", "HPG_OLD") };
            var svc = new ProjectUnitScopeService(access, projRepo, unitRepo,
                inheritedCityCodesProvider: uid => uid == 10 ? new[] { "HPG" } : new[] { "CTH" },
                cityMappingProvider: () => mappings);

            var nonAdmin = new UserLogin { UserID = 10, IsAdmin = false };
            access.Next = new ProjectAccessResult { CanAccess = true, CanRead = true, MaDuAn = "P2", EffectiveCityScopeMode = CityScopeMode.Inherit };

            // 1. Inherit expands 34->63 and excludes NULL CityCode
            var rInherit = svc.GetAllowedUnits(nonAdmin, "P2");
            Assert.IsFalse(rInherit.IsDenied);
            Assert.IsFalse(rInherit.IsUnrestricted);
            CollectionAssert.AreEquivalent(new[] { "dag_hpg_new", "dag_hpg_old" }, rInherit.AllowedUnits);

            // 2. Custom matches CityCode AND direct UnitCode
            access.Next.EffectiveCityScopeMode = CityScopeMode.Custom;
            access.Next.EffectiveCustomCityCodes = "HCM, dag_special";
            var rCustom = svc.GetAllowedUnits(nonAdmin, "P2");
            CollectionAssert.AreEquivalent(new[] { "dag_hcm", "dag_special" }, rCustom.AllowedUnits);

            // 3. Empty resolved units -> fail-closed UNIT_SCOPE_EMPTY
            access.Next.EffectiveCityScopeMode = CityScopeMode.Inherit;
            var rEmpty = svc.GetAllowedUnits(new UserLogin { UserID = 99, IsAdmin = false }, "P2");
            Assert.IsTrue(rEmpty.IsDenied);
            Assert.AreEqual("UNIT_SCOPE_EMPTY", rEmpty.DenyReason);

            // 4. All scope -> unrestricted
            access.Next.EffectiveCityScopeMode = CityScopeMode.All;
            Assert.IsTrue(svc.GetAllowedUnits(nonAdmin, "P2").IsUnrestricted);

            // 5. Admin -> unrestricted
            Assert.IsTrue(svc.GetAllowedUnits(new UserLogin { UserID = 1, IsAdmin = true }, "P2").IsUnrestricted);

            // 6. UnitMappingMode = None -> unrestricted
            access.Next.EffectiveCityScopeMode = CityScopeMode.Inherit;
            projRepo.Project.UnitMappingMode = UnitMappingMode.None;
            Assert.IsTrue(svc.GetAllowedUnits(new UserLogin { UserID = 99, IsAdmin = false }, "P2").IsUnrestricted);
        }

        [TestMethod]
        public void ExplorerServiceV2_UsesSqlPagedPath_DecodesLabels_AndKeepsPiiVisible()
        {
            var repo = new PagedExplorerRepo();
            repo.Dict.Add(new RedcapDataDictionaryDto { MaDuAn = "P2", FieldName = "ho_ten", FieldLabel = "Họ tên", FormName = "demo", IsIdentifier = true });
            repo.Dict.Add(new RedcapDataDictionaryDto { MaDuAn = "P2", FieldName = "gioi_tinh", FieldLabel = "Giới tính", FormName = "demo", ChoicesJson = "1, Nam | 2, Nữ" });
            repo.NextPaged = new PagedRawRecordsResult
            {
                TotalRows = 123,
                Rows = new List<RedcapRawRecordDto>
                {
                    new RedcapRawRecordDto { Id = 1, MaDuAn = "P2", Api_Id = 5, RecordId = "R1", EventName = "baseline_arm_1", UnitCode = "dag_hpg", PayloadJson = "{\"ho_ten\":\"Nguyễn A\",\"gioi_tinh\":\"2\"}" }
                }
            };

            var svc = new GenericDataExplorerService(repo, new FakeProjectRepo { Project = new DuAnV2Dto { MaDuAn = "P2", UnitMappingMode = UnitMappingMode.Dag } }, new StubApiRegistry());

            var withLabels = svc.QueryRecords(new GenericExplorerQuery { MaDuAn = "P2", ShowLabels = true, AllowedUnits = new List<string> { "dag_hpg" } });
            Assert.AreEqual(123, withLabels.TotalRows);
            Assert.AreEqual("Nữ", withLabels.Rows[0].Values["gioi_tinh"]);
            Assert.AreEqual("Nguyễn A", withLabels.Rows[0].Values["ho_ten"], "Q6: MaskPiiInExplorer defaults to false");
            Assert.AreEqual("baseline_arm_1", withLabels.Rows[0].EventName);

            var rawOnly = svc.QueryRecords(new GenericExplorerQuery { MaDuAn = "P2", ShowLabels = false });
            Assert.AreEqual("2", rawOnly.Rows[0].Values["gioi_tinh"]);
        }

        [TestMethod]
        public void SanitizeFormulaCell_EscapesAllFormulaPrefixes()
        {
            Assert.AreEqual("'=CMD()", GenericDataExplorerService.SanitizeFormulaCell("=CMD()"));
            Assert.AreEqual("'+1+1", GenericDataExplorerService.SanitizeFormulaCell("+1+1"));
            Assert.AreEqual("'-2+3", GenericDataExplorerService.SanitizeFormulaCell("-2+3"));
            Assert.AreEqual("'@SUM(A1)", GenericDataExplorerService.SanitizeFormulaCell("@SUM(A1)"));
            Assert.AreEqual("'\tmal", GenericDataExplorerService.SanitizeFormulaCell("\tmal"));
            Assert.AreEqual("'\rmal", GenericDataExplorerService.SanitizeFormulaCell("\rmal"));
            Assert.AreEqual("normal", GenericDataExplorerService.SanitizeFormulaCell("normal"));
        }

        [TestMethod]
        public void ExplorerController_UnitScopedUser_GetsCsvWithBomAndFormulaEscaping_BlocksOutOfScope()
        {
            var repo = new PagedExplorerRepo();
            repo.Dict.Add(new RedcapDataDictionaryDto { MaDuAn = "P2", FieldName = "note", FieldLabel = "Ghi chú", FormName = "f1" });
            repo.NextPaged = new PagedRawRecordsResult
            {
                TotalRows = 1,
                Rows = new List<RedcapRawRecordDto>
                {
                    new RedcapRawRecordDto { Id = 1, MaDuAn = "P2", RecordId = "=BAD", UnitCode = "dag_hpg", PayloadJson = "{\"note\":\"+1+2,ok\"}" }
                }
            };

            var access = new FakeAccessService { Next = new ProjectAccessResult { CanAccess = true, CanRead = true, MaDuAn = "P2", EffectiveCityScopeMode = CityScopeMode.Inherit } };
            var projRepo = new FakeProjectRepo { Project = new DuAnV2Dto { MaDuAn = "P2", UnitMappingMode = UnitMappingMode.Dag } };
            var unitRepo = new FakeUnitRepo();
            unitRepo.Units.Add(new ProjectUnitDto { MaDuAn = "P2", UnitCode = "dag_hpg", CityCode = "HPG", IsActive = true });
            var scopeSvc = new ProjectUnitScopeService(access, projRepo, unitRepo, uid => new[] { "HPG" }, () => Enumerable.Empty<KeyValuePair<string, string>>());

            var explorerSvc = new GenericDataExplorerService(repo, projRepo, new StubApiRegistry());
            var ctrl = new TestableExplorerController(explorerSvc, access, scopeSvc);
            var http = new FakeHttpContext();
            ctrl.ControllerContext = new ControllerContext(http, new RouteData(), ctrl);
            ctrl.FakeUser = new UserLogin { UserID = 10, IsAdmin = false };

            // Out-of-scope browser unitFilter -> 403
            ctrl.QueryData("P2", unitFilter: "dag_hcm");
            Assert.AreEqual(403, http.Response.StatusCode);

            // In-scope CSV export -> 200 UTF-8 BOM + escaped formula cells
            http.Response.StatusCode = 200;
            var csvResult = ctrl.ExportExcel("P2", format: "csv") as FileContentResult;
            Assert.IsNotNull(csvResult);
            Assert.AreEqual(0xEF, csvResult.FileContents[0]);
            Assert.AreEqual(0xBB, csvResult.FileContents[1]);
            Assert.AreEqual(0xBF, csvResult.FileContents[2]);
            var csv = Encoding.UTF8.GetString(csvResult.FileContents, 3, csvResult.FileContents.Length - 3);
            Assert.IsTrue(csv.Contains("'=BAD"));
            Assert.IsTrue(csv.Contains("\"'+1+2,ok\""));
        }

        [TestMethod]
        public void ControlProject_UnitEndpoints_BlockNonAdmin403_AllowAdmin()
        {
            var unitRepo = new FakeUnitRepo();
            var ctrl = new TestableControlController(unitRepo);
            var http = new FakeHttpContext();
            ctrl.ControllerContext = new ControllerContext(http, new RouteData(), ctrl);

            var nonAdmin = new UserLogin { UserID = 5, UserName = "u5", IsAdmin = false };
            http.Session["USER_SESSION"] = nonAdmin;
            ctrl.FakeUser = nonAdmin;

            ctrl.GetProjectUnits("P2");
            Assert.AreEqual(403, http.Response.StatusCode);
            http.Response.StatusCode = 200;
            ctrl.SaveProjectUnit(new ProjectUnitDto { MaDuAn = "P2", UnitCode = "d1" });
            Assert.AreEqual(403, http.Response.StatusCode);
            http.Response.StatusCode = 200;
            ctrl.RecalculateProjectUnits("P2");
            Assert.AreEqual(403, http.Response.StatusCode);

            var admin = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true };
            http.Session["USER_SESSION"] = admin;
            ctrl.FakeUser = admin;
            http.Response.StatusCode = 200;
            ctrl.SaveProjectUnit(new ProjectUnitDto { MaDuAn = "P2", UnitCode = "d1", CityCode = "HNO", IsActive = true });
            Assert.AreEqual(200, http.Response.StatusCode);
            Assert.AreEqual(1, unitRepo.Units.Count);
            Assert.AreEqual(1, unitRepo.Audits.Count);
        }

        [TestMethod]
        public void Wave7Files_PreserveUtf8Bom_AndNoMojibake()
        {
            var root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\.."));
            string[] files =
            {
                "SQL_MultiProject_v2_1_Schema.sql",
                @"WebApp\Views\GenericExplorer\Index.cshtml",
                @"WebApp\Views\ControlProject\Index.cshtml"
            };
            foreach (var rel in files)
            {
                var path = Path.Combine(root, rel);
                var bytes = File.ReadAllBytes(path);
                Assert.IsTrue(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
                    rel + " MUST have UTF-8 BOM (EF BB BF)");
                var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
                Assert.IsFalse(text.Contains("Ã") || text.Contains("á»") || text.Contains("Ä‘"),
                    rel + " contains mojibake!");
            }
        }
    }
}
