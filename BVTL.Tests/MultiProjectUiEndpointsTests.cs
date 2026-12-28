using ClosedXML.Excel;
using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.Model;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using Model.ModelExtend.Report;
using Model.ModelExtend.User;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Common;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class MultiProjectUiEndpointsTests
    {
        private static readonly string TestMasterKey =
            Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        private static readonly DateTime Now = new DateTime(2026, 6, 15, 12, 0, 0);

        // ── Fakes ───────────────────────────────────────────────────────────────

        private class FakeExplorerRepo : IGenericDataExplorerRepository
        {
            public List<RedcapRawRecordDto> RawRecords { get; } = new List<RedcapRawRecordDto>();
            public List<RedcapDataDictionaryDto> Dictionary { get; } = new List<RedcapDataDictionaryDto>();
            public List<SyncLogEntry> SyncLogs { get; } = new List<SyncLogEntry>();
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();

            public List<RedcapRawRecordDto> GetRawRecords(string maDuAn, int? apiId = null, int maxRows = 5000) =>
                RawRecords.Where(r => r.MaDuAn == maDuAn && (!apiId.HasValue || r.Api_Id == apiId) && !r.IsDeletedInSource)
                          .Take(maxRows).ToList();

            public PagedRawRecordsResult QueryRawRecordsPaged(GenericExplorerQuery query, int? maxRowsOverride = null) => null;

            public List<RedcapDataDictionaryDto> GetLatestDataDictionary(string maDuAn, int? apiId = null) =>
                Dictionary.Where(d => d.MaDuAn == maDuAn && (!apiId.HasValue || d.Api_Id == apiId)).ToList();

            public List<SyncLogEntry> GetRecentSyncLogs(string maDuAn, int limit = 20) =>
                SyncLogs.Where(l => l.MaDuAn == maDuAn).OrderByDescending(l => l.StartedAt).Take(limit).ToList();

            public List<AuditLogDto> GetRecentLifecycleAudits(string maDuAn, int limit = 15) =>
                Audits.Where(a => a.MaDuAn == maDuAn).OrderByDescending(a => a.CreatedDate).Take(limit).ToList();

            public int CountRawRecords(string maDuAn) =>
                RawRecords.Count(r => r.MaDuAn == maDuAn && !r.IsDeletedInSource);
        }

        private class FakeProjectMgmtRepo : IProjectManagementRepository
        {
            public Dictionary<string, DuAnV2Dto> Projects { get; } = new Dictionary<string, DuAnV2Dto>(StringComparer.OrdinalIgnoreCase);
            public List<DuAnV2Dto> GetAllProjects() => Projects.Values.ToList();
            public DuAnV2Dto GetProjectByCode(string maDuAn) => maDuAn != null && Projects.ContainsKey(maDuAn) ? Projects[maDuAn] : null;
            public List<ProjectMetricsDto> GetAllProjectMetrics() => new List<ProjectMetricsDto>();
            public ProjectMetricsDto GetProjectMetrics(string maDuAn) => new ProjectMetricsDto { MaDuAn = maDuAn };
            public void InsertProject(DuAnV2Dto project) => Projects[project.MaDuAn] = project;
            public void UpdateProject(DuAnV2Dto project) => Projects[project.MaDuAn] = project;
            public void InsertRenewalLog(DuAnGiaHanLogDto logEntry) { }
            public List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn) => new List<DuAnGiaHanLogDto>();
            public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn) => new List<DuAnFeatureFlagDto>();
            public void UpsertFeatureFlag(DuAnFeatureFlagDto flag) { }
            public void WriteAuditLog(AuditLogDto audit) { }
        }

        private class StubApiRegistryService : IApiRegistryService
        {
            public List<ApiRegistryItemDto> Apis { get; } = new List<ApiRegistryItemDto>();
            public List<ApiRegistryItemDto> GetApisByProject(string maDuAn = null) =>
                Apis.Where(a => string.IsNullOrEmpty(maDuAn) || a.MaDuAn == maDuAn).ToList();
            public ApiRegistryItemDto GetApiById(int apiId) => Apis.FirstOrDefault(a => a.Api_Id == apiId);
            public ProjectOperationResult<ApiRegistryItemDto> SaveApi(ApiUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<bool> DeactivateApi(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public System.Threading.Tasks.Task<ApiConnectionTestResult> TestConnectionAsync(int apiId, string actorUserName = null, long? actorUserId = null, string ipAddress = null) => throw new NotImplementedException();
            public System.Threading.Tasks.Task<ApiConnectionTestResult> TestConnectionRawAsync(string hrefApi, string plainToken, int timeoutSeconds = 30) => throw new NotImplementedException();
            public System.Threading.Tasks.Task<ProjectOperationResult<MetadataSyncResultDto>> SyncDataDictionaryAndDetectDriftAsync(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<ApiBulkImportResultDto> ImportApisPendingToken(List<ApiBulkImportRowDto> rows, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<MetadataSyncResultDto> UploadDataDictionaryCsv(int apiId, string csvContent, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId) => new List<RedcapDataDictionaryDto>();
            public string ResolveDecryptedToken(string storedToken, string keyVersion = null) => storedToken;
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

        private class StubUserDA : IUserDA
        {
            public List<UserPageModel> Users { get; } = new List<UserPageModel>();
            public int Login(string userName, string password) => 0;
            public BVTL_QT_NGUOI_DUNG GetItemByUserName(string userName) => null;
            public UserPageModel GetItemById(int Id) => Users.FirstOrDefault(u => u.ID == Id);
            public List<UserPageModel> GetAllByPage(ModelSearch modelSearch) => Users;
            public List<string> GetListCredentials(string userName) => new List<string>();
            public ObjectMessage Add(BVTL_QT_NGUOI_DUNG model, List<string> maNhomTBHs) => new ObjectMessage();
            public ObjectMessage Edit(BVTL_QT_NGUOI_DUNG model, List<string> maNhomTBHs) => new ObjectMessage();
            public ObjectMessage ChangePassword(long nguoiDungId, string passwordOd, string passwordNew) => new ObjectMessage();
            public ObjectMessage Delete(int Id) => new ObjectMessage();
            public ObjectMessage ActiveUser(int Id) => new ObjectMessage();
            public ObjectMessage CheckCanDeleteUser(int id, long currentUserId) => new ObjectMessage();
            public ObjectMessage DoDeleteUser(int id, long currentUserId, string currentUserName) => new ObjectMessage();
            public ObjectMessage RestoreUser(int id, long currentUserId, string currentUserName) => new ObjectMessage();
            public ObjectMessage ToggleLockUser(int id, bool isLock, string currentUserName) => new ObjectMessage();
            public bool CheckLock(int nguoiDungId) => false;
            public List<NotificationModel> GetNotification(ReportSearchModel modelSearch) => new List<NotificationModel>();
            public List<BVTL_QT_NGUOI_DUNG> GetAllUserByEmailNotNull() => new List<BVTL_QT_NGUOI_DUNG>();
            public string GetMaNhomTBHByUser(int userId) => null;
            public ObjectMessage ResetPassword(long nguoiDungId, string passwordNew) => new ObjectMessage();
        }

        private class StubDuAnDA : IDuAnDA
        {
            public List<BVTL_DU_AN> List { get; } = new List<BVTL_DU_AN>();
            public BVTL_DU_AN GetItemByCode(string maduan) => List.FirstOrDefault(p => p.maduan == maduan);
            public List<DuAnPageModel> GetAllByPage(ModelSearch modelSearch) => new List<DuAnPageModel>();
            public List<BVTL_DU_AN> GetAll() => List;
            public List<BVTL_DU_AN> GetDuAnReport(int userId) => List;
        }

        private class StubRoleDA : IRoleDA
        {
            public BVTL_QT_QUYEN GetItemByBVTL_QT_QUYENName(string name) => null;
            public BVTL_QT_QUYEN GetItemById(string id) => null;
            public List<BVTL_QT_QUYEN> GetAll() => new List<BVTL_QT_QUYEN> { new BVTL_QT_QUYEN { ID = "ADMIN", Name = "Admin" } };
            public List<RolePageModel> GetAllByPage(ModelSearch modelSearch, ref int pageSize) => new List<RolePageModel>();
            public ObjectMessage Add(BVTL_QT_QUYEN model, List<TreeModel> pageMenus) => new ObjectMessage();
            public ObjectMessage Edit(BVTL_QT_QUYEN model, List<TreeModel> pageMenus) => new ObjectMessage();
            public ObjectMessage Delete(string Id) => new ObjectMessage();
        }

        private class StubAssignmentDA : IUserProjectAssignmentDA
        {
            public List<NguoiDungDuAnDto> Items { get; } = new List<NguoiDungDuAnDto>();
            public List<NguoiDungDuAnDto> GetByUser(long userId) => Items.Where(i => i.NguoiDungId == userId).ToList();
            public List<NguoiDungDuAnDto> GetByProject(string maDuAn) => Items.Where(i => i.MaDuAn == maDuAn).ToList();
            public ProjectOperationResult<NguoiDungDuAnDto> UpsertAssignment(NguoiDungDuAnDto dto, string actorUserName, long? actorUserId = null, string ipAddress = null)
            {
                Items.Add(dto);
                return ProjectOperationResult<NguoiDungDuAnDto>.Ok(dto);
            }
            public ProjectOperationResult<bool> RemoveAssignment(long userId, string maDuAn, string actorUserName, long? actorUserId = null, string ipAddress = null) =>
                ProjectOperationResult<bool>.Ok(true);
            public ProjectOperationResult<int> SyncUserProjectList(long userId, IEnumerable<string> maDuAns, string defaultRoleId, string actorUserName) =>
                ProjectOperationResult<int>.Ok(0);
            public ProjectOperationResult<int> BulkAssignToProject(BulkProjectAssignRequest request, string actorUserName, long? actorUserId = null, string ipAddress = null) =>
                ProjectOperationResult<int>.Ok(0);
        }

        private class TestableUserController : UserController
        {
            public UserLogin FakeUser { get; set; }
            public TestableUserController(IUserDA u, IDuAnDA d, IRoleDA r, IUserProjectAssignmentDA a)
                : base(u, null, d, null, r, null, null, a) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override string GetClientIpAddress() => "127.0.0.1";
        }

        private static GenericDataExplorerService MakeExplorer(
            FakeExplorerRepo repo,
            FakeProjectMgmtRepo projRepo = null,
            StubApiRegistryService apiReg = null)
        {
            return new GenericDataExplorerService(
                repo,
                projRepo ?? new FakeProjectMgmtRepo(),
                apiReg ?? new StubApiRegistryService(),
                new ProjectUnitResolver(),
                new ProjectValidityService(),
                new SecretProtector(TestMasterKey));
        }

        // ── 1. GenericDataExplorerService tests ──────────────────────────────────

        [TestMethod]
        public void Explorer_QueryRecords_UsesDataDictionaryColumnsAndFieldNameUnit()
        {
            var repo = new FakeExplorerRepo();
            repo.Dictionary.Add(new RedcapDataDictionaryDto { MaDuAn = "P2", Api_Id = 1, FieldName = "age", FieldLabel = "Tuổi", FieldType = "text" });
            repo.Dictionary.Add(new RedcapDataDictionaryDto { MaDuAn = "P2", Api_Id = 1, FieldName = "site_code", FieldLabel = "Đơn vị", FieldType = "text" });
            repo.RawRecords.Add(new RedcapRawRecordDto { Id = 1, MaDuAn = "P2", Api_Id = 1, RecordId = "R1", PayloadJson = "{\"site_code\":\"HN01\",\"age\":25}", SyncedAt = Now });
            repo.RawRecords.Add(new RedcapRawRecordDto { Id = 2, MaDuAn = "P2", Api_Id = 1, RecordId = "R2", PayloadJson = "{\"site_code\":\"HCM02\",\"age\":30}", SyncedAt = Now });

            var projRepo = new FakeProjectMgmtRepo();
            projRepo.InsertProject(new DuAnV2Dto { MaDuAn = "P2", ProjectType = ProjectType.GenericRedcap, UnitMappingMode = UnitMappingMode.FieldName, UnitMappingField = "site_code" });

            var svc = MakeExplorer(repo, projRepo);
            var res = svc.QueryRecords(new GenericExplorerQuery { MaDuAn = "P2", UnitFilter = "HN01" });

            Assert.AreEqual(2, res.Columns.Count);
            Assert.AreEqual("Tuổi", res.Columns[0].FieldLabel);
            Assert.AreEqual(1, res.TotalRows);
            Assert.AreEqual("HN01", res.Rows[0].ResolvedUnit);
            Assert.AreEqual("25", res.Rows[0].Values["age"]);
            Assert.AreEqual(2, res.AvailableUnits.Count);
        }

        [TestMethod]
        public void Explorer_QueryRecords_FallbackColumnsFromJsonWhenNoDictionary()
        {
            var repo = new FakeExplorerRepo();
            repo.RawRecords.Add(new RedcapRawRecordDto { Id = 1, MaDuAn = "P3", Api_Id = 2, RecordId = "A1", Dag = "dag_hno", PayloadJson = "{\"q1\":\"yes\",\"q2\":10}" });
            var projRepo = new FakeProjectMgmtRepo();
            projRepo.InsertProject(new DuAnV2Dto { MaDuAn = "P3", ProjectType = ProjectType.GenericRedcap, UnitMappingMode = UnitMappingMode.Dag });

            var res = MakeExplorer(repo, projRepo).QueryRecords(new GenericExplorerQuery { MaDuAn = "P3", Keyword = "yes" });
            Assert.AreEqual(2, res.Columns.Count);
            Assert.AreEqual(1, res.TotalRows);
            Assert.AreEqual("dag_hno", res.Rows[0].ResolvedUnit);
        }

        [TestMethod]
        public void Explorer_QueryRecords_PaginationBoundsClamped()
        {
            var repo = new FakeExplorerRepo();
            for (int i = 1; i <= 5; i++)
                repo.RawRecords.Add(new RedcapRawRecordDto { Id = i, MaDuAn = "P4", Api_Id = 1, RecordId = "R" + i, PayloadJson = "{}" });

            var res = MakeExplorer(repo).QueryRecords(new GenericExplorerQuery { MaDuAn = "P4", PageIndex = 2, PageSize = 2 });
            Assert.AreEqual(5, res.TotalRows);
            Assert.AreEqual(2, res.Rows.Count);
        }

        [TestMethod]
        public void Explorer_GetProjectFreshness_Fresh_Stale_Outdated_Never()
        {
            var repo = new FakeExplorerRepo();
            var svc = MakeExplorer(repo);

            Assert.AreEqual("Never", svc.GetProjectFreshness("EMPTY", Now).FreshnessLevel);

            repo.SyncLogs.Add(new SyncLogEntry { MaDuAn = "FRESH", Status = "SUCCESS", StartedAt = Now.AddHours(-5) });
            Assert.AreEqual("Fresh", svc.GetProjectFreshness("FRESH", Now).FreshnessLevel);

            repo.SyncLogs.Add(new SyncLogEntry { MaDuAn = "STALE", Status = "SUCCESS", StartedAt = Now.AddHours(-36) });
            Assert.AreEqual("Stale", svc.GetProjectFreshness("STALE", Now).FreshnessLevel);

            repo.SyncLogs.Add(new SyncLogEntry { MaDuAn = "OLD", Status = "SUCCESS", StartedAt = Now.AddHours(-100) });
            Assert.AreEqual("Outdated", svc.GetProjectFreshness("OLD", Now).FreshnessLevel);
        }

        [TestMethod]
        public void Explorer_GetProjectNotifications_AggregatesLifecycleAndRedactsSyncErrors()
        {
            var repo = new FakeExplorerRepo();
            repo.SyncLogs.Add(new SyncLogEntry
            {
                MaDuAn = "PEXP",
                ApiCode = "API_1",
                Status = "FAILED",
                Message = "token=ABCDEF123456 failed",
                StartedAt = Now.AddMinutes(-10)
            });
            repo.Audits.Add(new AuditLogDto
            {
                Id = 9, MaDuAn = "PEXP", ActionCode = "LIFECYCLE_AUTO_TRANSITION",
                DetailRedacted = "GracePeriod -> Expired", CreatedDate = Now.AddMinutes(-20)
            });

            var projRepo = new FakeProjectMgmtRepo();
            projRepo.InsertProject(new DuAnV2Dto
            {
                MaDuAn = "PEXP",
                ProjectType = ProjectType.GenericRedcap,
                StartDate = Now.AddMonths(-14),
                EndDate = Now.AddDays(-40),
                GracePeriodDays = 30,
                LifecycleStatus = LifecycleStatus.Expired,
                ReadOnlyOnExpire = true
            });

            var items = MakeExplorer(repo, projRepo).GetProjectNotifications("PEXP", false, 10, Now);
            Assert.IsTrue(items.Any(i => i.Category == "LIFECYCLE" && i.Severity == "ERROR"));
            var syncItem = items.FirstOrDefault(i => i.Category == "SYNC");
            Assert.IsNotNull(syncItem);
            Assert.IsFalse(syncItem.Message.Contains("ABCDEF123456"));
            Assert.IsTrue(items.Any(i => i.Category == "AUDIT"));
        }

        [TestMethod]
        public void Explorer_GetProjectNotifications_ExpiringSoon_EmitsCountdownWarning()
        {
            var repo = new FakeExplorerRepo();
            var projRepo = new FakeProjectMgmtRepo();
            projRepo.InsertProject(new DuAnV2Dto
            {
                MaDuAn = "PSOON",
                ProjectType = ProjectType.GenericRedcap,
                StartDate = Now.AddMonths(-11),
                EndDate = Now.AddDays(12),
                GracePeriodDays = 30,
                LifecycleStatus = LifecycleStatus.Active,
                IsActive = true
            });

            var items = MakeExplorer(repo, projRepo).GetProjectNotifications("PSOON", false, 10, Now);
            Assert.IsTrue(items.Any(i => i.Category == "LIFECYCLE" && i.Title.Contains("12")));
        }

        // ── 2. GenericExplorerController tests ──────────────────────────────────

        [TestMethod]
        public void GenericExplorerController_HasRequireActiveProjectReadOnAllActions()
        {
            foreach (var name in new[] { "Index", "GetSchemaAndFilters", "QueryData", "ExportExcel", "GetFreshness", "GetNotifications" })
            {
                var attr = typeof(GenericExplorerController).GetMethod(name).GetCustomAttribute<RequireActiveProjectAttribute>();
                Assert.IsNotNull(attr, "Missing RequireActiveProject on " + name);
                Assert.AreEqual(ProjectAccessMode.Read, attr.Mode);
            }
        }

        [TestMethod]
        public void GenericExplorerController_ExportExcel_ReturnsValidXlsxWithHeaders()
        {
            var repo = new FakeExplorerRepo();
            repo.Dictionary.Add(new RedcapDataDictionaryDto { MaDuAn = "CD45", Api_Id = 1, FieldName = "col_x", FieldLabel = "Cột X" });
            repo.RawRecords.Add(new RedcapRawRecordDto { Id = 1, MaDuAn = "CD45", Api_Id = 1, RecordId = "REC01", PayloadJson = "{\"col_x\":\"Hello\"}" });

            var ctrl = new GenericExplorerController(MakeExplorer(repo));
            var res = ctrl.ExportExcel("CD45") as FileContentResult;
            Assert.IsNotNull(res);
            Assert.IsTrue(res.FileDownloadName.EndsWith(".xlsx"));
            using (var ms = new MemoryStream(res.FileContents))
            using (var wb = new XLWorkbook(ms))
            {
                var ws = wb.Worksheets.First();
                Assert.AreEqual("RecordId", ws.Cell(1, 1).GetString());
                Assert.AreEqual("EventName", ws.Cell(1, 2).GetString());
                Assert.AreEqual("Cột X", ws.Cell(1, 8).GetString());
                Assert.AreEqual("REC01", ws.Cell(2, 1).GetString());
                Assert.AreEqual("Hello", ws.Cell(2, 8).GetString());
            }
        }

        [TestMethod]
        public void GenericExplorerController_GetFreshness_And_GetNotifications_ReturnJson()
        {
            var repo = new FakeExplorerRepo();
            repo.SyncLogs.Add(new SyncLogEntry { MaDuAn = "CD45", Status = "SUCCESS", StartedAt = Now.AddHours(-1) });
            var ctrl = new GenericExplorerController(MakeExplorer(repo));

            Assert.IsInstanceOfType(ctrl.GetFreshness("CD45"), typeof(JsonResult));
            Assert.IsInstanceOfType(ctrl.GetNotifications("CD45"), typeof(JsonResult));
        }

        // ── 3. UserController Matrix & Excel Import/Export tests ────────────────

        [TestMethod]
        public void UserController_MatrixEndpoints_NonAdmin_Return403()
        {
            var ctrl = new TestableUserController(new StubUserDA(), new StubDuAnDA(), new StubRoleDA(), new StubAssignmentDA())
            {
                FakeUser = new UserLogin { UserID = 2, UserName = "viewer", IsAdmin = false }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            ctrl.GetProjectAssignmentMatrix();
            Assert.AreEqual(403, ctrl.Response.StatusCode);

            ctrl.Response.StatusCode = 200;
            ctrl.ExportProjectMatrixExcel();
            Assert.AreEqual(403, ctrl.Response.StatusCode);

            ctrl.Response.StatusCode = 200;
            ctrl.ImportProjectMatrixExcel(null);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
        }

        [TestMethod]
        public void UserController_ExportAndParseProjectMatrixExcel_RoundTripsAndReportsErrors()
        {
            var userDA = new StubUserDA();
            userDA.Users.Add(new UserPageModel { ID = 7, UserName = "analyst", Name = "Nguyễn A" });
            var duAnDA = new StubDuAnDA();
            duAnDA.List.Add(new BVTL_DU_AN { maduan = "CD45", tenduan = "DreamH" });
            var assignDA = new StubAssignmentDA();
            assignDA.Items.Add(new NguoiDungDuAnDto
            {
                NguoiDungId = 7, MaDuAn = "CD45", RoleId = "ADMIN",
                CityScopeMode = CityScopeMode.Custom, CustomCityCodes = "HNO,HCM",
                IsDefault = true, IsActive = true
            });

            var ctrl = new TestableUserController(userDA, duAnDA, new StubRoleDA(), assignDA)
            {
                FakeUser = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            var fileRes = ctrl.ExportProjectMatrixExcel("CD45") as FileContentResult;
            Assert.IsNotNull(fileRes);
            Assert.IsTrue(fileRes.FileContents.Length > 0);

            // Add one bad row to test error reporting
            using (var ms = new MemoryStream(fileRes.FileContents))
            using (var wb = new XLWorkbook(ms))
            {
                var ws = wb.Worksheets.First();
                ws.Cell(3, 1).Value = "DEMO_P2";
                ws.Cell(3, 2).Value = "NOT_A_NUMBER";
                ws.Cell(3, 5).Value = "USER";

                using (var outMs = new MemoryStream())
                {
                    wb.SaveAs(outMs);
                    outMs.Position = 0;
                    var errs = new List<string>();
                    var parsed = UserController.ParseProjectMatrixExcel(outMs, errs);
                    Assert.AreEqual(1, parsed.Count);
                    Assert.AreEqual("CD45", parsed[0].MaDuAn);
                    Assert.AreEqual(7, parsed[0].NguoiDungId);
                    Assert.AreEqual("HNO,HCM", parsed[0].CustomCityCodes);
                    Assert.IsTrue(parsed[0].IsDefault);
                    Assert.AreEqual(1, errs.Count);
                }
            }
        }

        // ── 4. ErrorPageController.Forbidden tests ──────────────────────────────

        [TestMethod]
        public void ErrorPage_Forbidden_Sets403AndModeAMessage()
        {
            var ctrl = new ErrorPageController();
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            var r1 = ctrl.Forbidden("PROJECT_EXPIRED_READONLY") as ViewResult;
            Assert.IsNotNull(r1);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.IsTrue((Convert.ToString(ctrl.ViewData["Message"])).Contains("Mode A"));

            var r2 = ctrl.Forbidden("PROJECT_ACCESS_DENIED") as ViewResult;
            Assert.IsNotNull(r2);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.IsTrue((Convert.ToString(ctrl.ViewData["Title"])).Contains("quyền"));
        }

        // ── 5. Strict UTF-8 BOM + Mojibake + Secret tests on all 7 .cshtml views ─

        private static string GetSolutionRoot()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            while (!string.IsNullOrEmpty(dir) && !File.Exists(Path.Combine(dir, "WebApp.sln")))
            {
                dir = Directory.GetParent(dir)?.FullName;
            }
            return dir;
        }

        private static readonly string[] ModifiedViews =
        {
            @"WebApp\Views\ControlProject\Index.cshtml",
            @"WebApp\Views\GenericExplorer\Index.cshtml",
            @"WebApp\Views\Shared\_ProjectStatusBanner.cshtml",
            @"WebApp\Views\Shared\_Header.cshtml",
            @"WebApp\Views\Shared\_Layout.cshtml",
            @"WebApp\Views\Shared\_MenuLeft.cshtml",
            @"WebApp\Views\ErrorPage\Forbidden.cshtml",
        };

        [TestMethod]
        public void AllModifiedViews_MustHaveUtf8Bom()
        {
            var root = GetSolutionRoot();
            Assert.IsNotNull(root);
            foreach (var rel in ModifiedViews)
            {
                var raw = File.ReadAllBytes(Path.Combine(root, rel));
                Assert.IsTrue(raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF,
                    "Missing UTF-8 BOM on: " + rel);
            }
        }

        [TestMethod]
        public void AllModifiedViews_MustHaveZeroMojibake()
        {
            var root = GetSolutionRoot();
            var moji = new Regex(@"(\uFFFD|Ã[\x80-\xBF]|Â[\x80-\xBF]|Ä[\x80-\xBF]|Æ[\x80-\xBF]|á»|áº)");
            foreach (var rel in ModifiedViews)
            {
                var txt = File.ReadAllText(Path.Combine(root, rel), Encoding.UTF8);
                Assert.IsFalse(moji.IsMatch(txt), "Mojibake detected in: " + rel);
            }
        }

        [TestMethod]
        public void AllModifiedViews_MustContainNoLiteralSecrets()
        {
            var root = GetSolutionRoot();
            var secret = new Regex(@"(8390811160|AAHx|Q2h1bmd0|TelegramBotToken""\s+value=""[^""]+""|Password=[^\s;""]+)", RegexOptions.IgnoreCase);
            foreach (var rel in ModifiedViews)
            {
                var txt = File.ReadAllText(Path.Combine(root, rel), Encoding.UTF8);
                Assert.IsFalse(secret.IsMatch(txt), "Secret literal detected in: " + rel);
            }
        }

        // ── 6. DAS-15B (v2.0.1 pre-go-live hotfix) tests ────────────────────────

        private class FakeUnitScopeAccessService : IProjectAccessService
        {
            public ProjectAccessResult NextAccess { get; set; }
            public ProjectAccessResult CheckAccess(UserLogin user, string maDuAn, DateTime? now = null) => NextAccess;
            public List<ProjectAccessResult> GetUserAccessibleProjects(UserLogin user, DateTime? now = null) => new List<ProjectAccessResult>();
            public bool CanReadProject(UserLogin user, string maDuAn, DateTime? now = null) => NextAccess != null && NextAccess.CanRead;
            public bool CanWriteProject(UserLogin user, string maDuAn, DateTime? now = null) => NextAccess != null && NextAccess.CanWrite;
            public bool CanSyncProject(UserLogin user, string maDuAn, DateTime? now = null) => NextAccess != null && NextAccess.CanSync;
        }

        private class TestableGenericExplorerController : GenericExplorerController
        {
            public UserLogin FakeUser { get; set; }
            public TestableGenericExplorerController(IGenericDataExplorerService svc, IProjectAccessService acc)
                : base(svc, acc) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override string GetCurrentProjectCode() => "DEMO_P2";
        }

        private class InMemoryApiRegistryRepo : IApiRegistryRepository
        {
            private int _nextId = 1;
            public List<ApiStoredRecordDto> Apis { get; } = new List<ApiStoredRecordDto>();
            public List<ApiStoredRecordDto> GetApis(string maDuAn = null) => Apis;
            public ApiStoredRecordDto GetApiById(int apiId) => Apis.FirstOrDefault(a => a.Api_Id == apiId);
            public ApiStoredRecordDto GetApiByCode(string apiCode) => Apis.FirstOrDefault(a => string.Equals(a.Api_Code, apiCode, StringComparison.OrdinalIgnoreCase));
            public int InsertApi(ApiStoredRecordDto record) { record.Api_Id = _nextId++; Apis.Add(record); return record.Api_Id; }
            public void UpdateApi(ApiStoredRecordDto record)
            {
                var idx = Apis.FindIndex(a => a.Api_Id == record.Api_Id);
                if (idx >= 0) Apis[idx] = record;
            }
            public void SetApiActive(int apiId, bool isActive) { }
            public int GetLatestDictVersion(string maDuAn, int apiId) => 0;
            public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId, int? dictVersion = null) => new List<RedcapDataDictionaryDto>();
            public void SaveDataDictionaryVersion(string maDuAn, int apiId, int dictVersion, List<RedcapDataDictionaryDto> fields) { }
            public void WriteAuditLog(AuditLogDto audit) { }
            public void UpdateApiSyncCursors(int apiId, DateTime? incrementalCursor, DateTime? lastFullSyncAt) { }
        }

        [TestMethod]
        public void GenericExplorerController_BlocksCustomAndInheritScopes_AllowsAllAndAdmin()
        {
            var repo = new FakeExplorerRepo();
            var acc = new FakeUnitScopeAccessService();
            var ctrl = new TestableGenericExplorerController(MakeExplorer(repo), acc);
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            // Non-admin with Custom scope -> 403 UNIT_SCOPE_ALL_REQUIRED
            ctrl.FakeUser = new UserLogin { UserID = 20, UserName = "p2_custom", IsAdmin = false };
            acc.NextAccess = new ProjectAccessResult
            {
                CanAccess = true, CanRead = true, MaDuAn = "DEMO_P2",
                EffectiveCityScopeMode = CityScopeMode.Custom, EffectiveCustomCityCodes = "HNO"
            };
            var rCustom = ctrl.QueryData("DEMO_P2") as JsonResult;
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.AreEqual("UNIT_SCOPE_ALL_REQUIRED", rCustom.Data.GetType().GetProperty("errorCode").GetValue(rCustom.Data));

            // Non-admin with Inherit scope -> 403 UNIT_SCOPE_ALL_REQUIRED
            ctrl.Response.StatusCode = 200;
            acc.NextAccess.EffectiveCityScopeMode = CityScopeMode.Inherit;
            var rInherit = ctrl.ExportExcel("DEMO_P2") as JsonResult;
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.AreEqual("UNIT_SCOPE_ALL_REQUIRED", rInherit.Data.GetType().GetProperty("errorCode").GetValue(rInherit.Data));

            // Non-admin with All scope -> 200
            ctrl.Response.StatusCode = 200;
            acc.NextAccess.EffectiveCityScopeMode = CityScopeMode.All;
            var rAll = ctrl.QueryData("DEMO_P2") as JsonResult;
            Assert.AreEqual(200, ctrl.Response.StatusCode);
            Assert.AreEqual(true, rAll.Data.GetType().GetProperty("success").GetValue(rAll.Data));

            // Admin bypasses scope gate -> 200
            ctrl.Response.StatusCode = 200;
            ctrl.FakeUser = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true };
            var rAdmin = ctrl.QueryData("DEMO_P2") as JsonResult;
            Assert.AreEqual(200, ctrl.Response.StatusCode);
            Assert.AreEqual(true, rAdmin.Data.GetType().GetProperty("success").GetValue(rAdmin.Data));
        }

        [TestMethod]
        public void ApiRegistryService_SaveApi_DefaultsRawForGenericAndPreservesExplicit()
        {
            var repo = new InMemoryApiRegistryRepo();
            var svc = new ApiRegistryService(repo, new SecretProtector(TestMasterKey), null);

            var rGeneric = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "GEN_01", MaDuAn = "DEMO_P2", HrefApi = "https://redcap.local/api/",
                PlainTokenApi = "TOK1234567890", TableNameSaveData = null
            }, "admin", 1, null);
            Assert.IsTrue(rGeneric.Success, rGeneric.Message);
            Assert.AreEqual("raw", repo.GetApiById(rGeneric.Data.Api_Id).RawOrLabel);
            Assert.AreEqual("raw", rGeneric.Data.RawOrLabel);

            var rLegacy = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "LEG_01", MaDuAn = "CD45", HrefApi = "https://redcap.local/api/",
                PlainTokenApi = "TOK1234567890", TableNameSaveData = "CD45_KH"
            }, "admin", 1, null);
            Assert.IsTrue(rLegacy.Success, rLegacy.Message);
            Assert.AreEqual("label", repo.GetApiById(rLegacy.Data.Api_Id).RawOrLabel);

            var rExplicit = svc.SaveApi(new ApiUpsertRequest
            {
                Api_Code = "GEN_02", MaDuAn = "DEMO_P2", HrefApi = "https://redcap.local/api/",
                PlainTokenApi = "TOK1234567890", TableNameSaveData = null, RawOrLabel = "label"
            }, "admin", 1, null);
            Assert.IsTrue(rExplicit.Success, rExplicit.Message);
            Assert.AreEqual("label", repo.GetApiById(rExplicit.Data.Api_Id).RawOrLabel);
        }

        [TestMethod]
        public void ControlProjectAndMenuViews_ContainDas15BFixes()
        {
            var root = GetSolutionRoot();
            var idx = File.ReadAllText(Path.Combine(root, @"WebApp\Views\ControlProject\Index.cshtml"), Encoding.UTF8);
            var menu = File.ReadAllText(Path.Combine(root, @"WebApp\Views\Shared\_MenuLeft.cshtml"), Encoding.UTF8);

            Assert.IsTrue(idx.Contains("extendForm.AddedMonths"), "Expected extendForm.AddedMonths");
            Assert.IsFalse(idx.Contains("extendForm.AddMonths"), "Found stale extendForm.AddMonths");
            Assert.IsTrue(idx.Contains("wizard.api.PlainTokenApi"), "Expected wizard.api.PlainTokenApi");
            Assert.IsTrue(idx.Contains("apiForm.PlainTokenApi"), "Expected apiForm.PlainTokenApi");
            Assert.IsFalse(idx.Contains("wizard.api.PlainToken\""), "Found stale wizard.api.PlainToken");
            Assert.IsFalse(idx.Contains("apiForm.PlainToken\""), "Found stale apiForm.PlainToken");
            Assert.IsTrue(idx.Contains("j.data.MessageRedacted"), "Expected j.data.MessageRedacted");
            Assert.IsTrue(idx.Contains("if (!j2.success)"), "Expected SaveApi failure guard in submitWizard");
            Assert.IsTrue(menu.Contains("/ControlProject/Index#archive"), "Expected #archive link in _MenuLeft.cshtml");
        }
    }
}
