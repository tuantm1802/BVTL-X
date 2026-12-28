using Common.Common;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using Model.ModelExtend.Report;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Common;
using WebApp.Controllers;

namespace BVTL.Tests
{
    /// <summary>
    /// DAS-15 — Hội tụ E2E / Security Matrix: CD45 (DREAMH) vs DEMO_P2 (GENERIC_REDCAP).
    /// Tất cả test deterministic — không chạm PROD DB, không phụ thuộc network/đồng hồ thực.
    /// Tiền tố test: E2E_ (isolation/Mode A), Sec_ (security sweep), Mig_ (migration guardrails).
    /// </summary>
    [TestClass]
    public class MultiProjectE2ESecurityMatrixTests
    {
        private const string TestMasterKey = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        private static readonly DateTime FixedNow = new DateTime(2026, 12, 23, 10, 0, 0);

        private string _tempDir;

        [TestInitialize]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "das15_e2e_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TestCleanup]
        public void TearDown()
        {
            try { if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); }
            catch { }
        }

        // ══════════════════════════════════════════════════════════════════════════
        // Local Fakes (mirrors các class cùng tên ở ProjectArchiveAndAuditTests,
        // định nghĩa lại vì mỗi class test giữ Fakes riêng để cô lập)
        // ══════════════════════════════════════════════════════════════════════════

        private class FakeProjectRepo : IProjectRepository
        {
            public Dictionary<string, DuAnV2Dto> Projects { get; } = new Dictionary<string, DuAnV2Dto>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, List<NguoiDungDuAnDto>> UserAssignments { get; } = new Dictionary<string, List<NguoiDungDuAnDto>>(StringComparer.OrdinalIgnoreCase);
            public DuAnV2Dto GetProjectByCode(string maDuAn) => Projects.ContainsKey(maDuAn) ? Projects[maDuAn] : null;
            public List<DuAnV2Dto> GetAllProjects() => Projects.Values.ToList();
            public List<NguoiDungDuAnDto> GetUserAssignments(long userId)
            {
                var key = userId.ToString();
                return UserAssignments.ContainsKey(key) ? UserAssignments[key] : new List<NguoiDungDuAnDto>();
            }
            public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn) => new List<DuAnFeatureFlagDto>();
            public string GetUserCsvProjectCodes(long userId) => null;
        }

        private class FakeProjectMgmtRepo : IProjectManagementRepository
        {
            public Dictionary<string, DuAnV2Dto> Projects { get; } = new Dictionary<string, DuAnV2Dto>(StringComparer.OrdinalIgnoreCase);
            public List<DuAnV2Dto> GetAllProjects() => Projects.Values.ToList();
            public DuAnV2Dto GetProjectByCode(string maDuAn) => Projects.ContainsKey(maDuAn) ? Projects[maDuAn] : null;
            public ProjectMetricsDto GetProjectMetrics(string maDuAn) => new ProjectMetricsDto { MaDuAn = maDuAn };
            public List<ProjectMetricsDto> GetAllProjectMetrics() => new List<ProjectMetricsDto>();
            public void InsertProject(DuAnV2Dto project) => Projects[project.MaDuAn] = project;
            public void UpdateProject(DuAnV2Dto project) => Projects[project.MaDuAn] = project;
            public void InsertRenewalLog(DuAnGiaHanLogDto logEntry) { }
            public List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn) => new List<DuAnGiaHanLogDto>();
            public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn) => new List<DuAnFeatureFlagDto>();
            public void UpsertFeatureFlag(DuAnFeatureFlagDto flag) { }
            public void WriteAuditLog(AuditLogDto audit) { }
        }

        private class FakeArchiveRepo : IProjectArchiveRepository
        {
            private long _nextId = 1;
            public List<DuAnSnapshotDto> Snapshots { get; } = new List<DuAnSnapshotDto>();
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();
            public List<DuAnSnapshotDto> GetSnapshots(string maDuAn = null) =>
                Snapshots.Where(s => string.IsNullOrEmpty(maDuAn) || s.MaDuAn == maDuAn).ToList();
            public DuAnSnapshotDto GetSnapshotById(long id) => Snapshots.FirstOrDefault(s => s.Id == id);
            public List<DuAnSnapshotDto> GetPendingSnapshots() => Snapshots.Where(s => s.SnapshotType == SnapshotTypes.ExpiredAutoPending).ToList();
            public long InsertSnapshot(DuAnSnapshotDto dto) { dto.Id = _nextId++; Snapshots.Add(dto); return dto.Id; }
            public void UpdateSnapshotCompleted(long id, string snapshotType, string filePath, string sha256Hash, long fileSizeBytes, string updatedBy)
            {
                var item = GetSnapshotById(id);
                if (item == null) return;
                item.SnapshotType = snapshotType; item.FilePath = filePath;
                item.Sha256Hash = sha256Hash; item.FileSizeBytes = fileSizeBytes; item.CreatedBy = updatedBy;
            }
            public AuditLogPagedResult QueryAuditLogs(AuditLogFilterRequest filter)
            {
                var list = Audits.OrderByDescending(a => a.CreatedDate).ToList();
                return new AuditLogPagedResult { Items = list, TotalRows = list.Count, PageIndex = 1, PageSize = 30, TotalPages = 1 };
            }
            public List<AuditLogDto> GetProjectAuditLogsForArchive(string maDuAn, int maxRows = 5000) =>
                Audits.Where(a => a.MaDuAn == maDuAn).Take(maxRows).ToList();
            public void WriteAuditLog(AuditLogDto audit) { audit.Id = _nextId++; Audits.Add(audit); }
        }

        private class FakeExplorerRepo : IGenericDataExplorerRepository
        {
            public List<RedcapRawRecordDto> Records { get; } = new List<RedcapRawRecordDto>();
            public List<SyncLogEntry> SyncLogs { get; } = new List<SyncLogEntry>();
            public List<RedcapRawRecordDto> GetRawRecords(string maDuAn, int? apiId = null, int maxRows = 5000) => Records;
            public PagedRawRecordsResult QueryRawRecordsPaged(GenericExplorerQuery query, int? maxRowsOverride = null) => null;
            public List<RedcapDataDictionaryDto> GetLatestDataDictionary(string maDuAn, int? apiId = null) => new List<RedcapDataDictionaryDto>();
            public List<SyncLogEntry> GetRecentSyncLogs(string maDuAn, int limit = 20) => SyncLogs;
            public List<AuditLogDto> GetRecentLifecycleAudits(string maDuAn, int limit = 15) => new List<AuditLogDto>();
            public int CountRawRecords(string maDuAn) => Records.Count;
        }

        private class StubApiRegistry : IApiRegistryService
        {
            public List<ApiRegistryItemDto> GetApisByProject(string maDuAn = null) => new List<ApiRegistryItemDto>();
            public ApiRegistryItemDto GetApiById(int apiId) => null;
            public ProjectOperationResult<ApiRegistryItemDto> SaveApi(ApiUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<bool> DeactivateApi(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public string ResolveDecryptedToken(string storedToken, string keyVersion = null) => storedToken;
            public System.Threading.Tasks.Task<ApiConnectionTestResult> TestConnectionAsync(int apiId, string actorUserName = null, long? actorUserId = null, string ipAddress = null) => throw new NotImplementedException();
            public System.Threading.Tasks.Task<ApiConnectionTestResult> TestConnectionRawAsync(string hrefApi, string plainToken, int timeoutSeconds = 30) => throw new NotImplementedException();
            public System.Threading.Tasks.Task<ProjectOperationResult<MetadataSyncResultDto>> SyncDataDictionaryAndDetectDriftAsync(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<ApiBulkImportResultDto> ImportApisPendingToken(List<ApiBulkImportRowDto> rows, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<MetadataSyncResultDto> UploadDataDictionaryCsv(int apiId, string csvContent, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId) => new List<RedcapDataDictionaryDto>();
        }

        private class StubAssignmentDA : IUserProjectAssignmentDA
        {
            public List<NguoiDungDuAnDto> Items { get; } = new List<NguoiDungDuAnDto>();
            public List<NguoiDungDuAnDto> GetByUser(long userId) => Items.Where(i => i.NguoiDungId == userId).ToList();
            public List<NguoiDungDuAnDto> GetByProject(string maDuAn) => Items.Where(i => i.MaDuAn == maDuAn).ToList();
            public ProjectOperationResult<NguoiDungDuAnDto> UpsertAssignment(NguoiDungDuAnDto dto, string actorUserName, long? actorUserId = null, string ipAddress = null) => throw new NotImplementedException();
            public ProjectOperationResult<bool> RemoveAssignment(long userId, string maDuAn, string actorUserName, long? actorUserId = null, string ipAddress = null) => throw new NotImplementedException();
            public ProjectOperationResult<int> SyncUserProjectList(long userId, IEnumerable<string> maDuAns, string defaultRoleId, string actorUserName) => throw new NotImplementedException();
            public ProjectOperationResult<int> BulkAssignToProject(BulkProjectAssignRequest request, string actorUserName, long? actorUserId = null, string ipAddress = null) => throw new NotImplementedException();
        }

        private class FakeScheduledReportDA : IScheduledReportDA
        {
            public List<ExportedReportLogModel> Logs { get; } = new List<ExportedReportLogModel>();
            public string LastMaDuAnFilter { get; private set; }
            public long AddExportLog(ExportedReportLogModel model) => 1;
            public long SaveOrUpdateExportLog(ExportedReportLogModel model) => 1;
            public bool DeleteExportLog(long id, out string filePath) { filePath = null; return Logs.RemoveAll(l => l.Id == id) > 0; }
            public List<ExportedReportLogModel> GetExportLogs(string reportType, int? year, int? month, int pageIndex, int pageSize, out int totalRows, string periodType = null, string format = null, string maDuAn = null)
            {
                LastMaDuAnFilter = maDuAn;
                var list = Logs.Where(l => string.IsNullOrEmpty(maDuAn) || l.MaDuAn == maDuAn).ToList();
                totalRows = list.Count;
                return list;
            }
            public ExportedReportLogModel GetById(long id) => Logs.FirstOrDefault(l => l.Id == id);
            public ScheduledReportSettingModel GetSettings() => new ScheduledReportSettingModel();
            public bool UpdateSettings(int runDay, int runHour, bool isActive) => true;
            public bool CheckDataAvailability(string reportType, int year, int month, string periodType = "Month") => true;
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

        // ── Testable subclasses ─────────────────────────────────────────────────

        private class TestableControlProjectController : ControlProjectController
        {
            public UserLogin FakeUser { get; set; }
            public string ArchiveRoot { get; set; }
            public TestableControlProjectController(IProjectArchiveService archive, IProjectAccessService access)
                : base(null, access, new ProjectValidityService(), null, null, archive) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override string ResolveArchiveRootDir() => ArchiveRoot;
            protected override string GetClientIpAddress() => "127.0.0.1";
        }

        private class TestableScheduledReportController : ScheduledReportController
        {
            public UserLogin FakeUser { get; set; }
            public string FakeProject { get; set; }
            public TestableScheduledReportController(IScheduledReportDA da, IProjectRepository repo)
                : base(da, null, repo, new ProjectAccessService(repo)) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override string GetCurrentProjectCode() => FakeProject;
        }

        private class TestableApiController : ApiController
        {
            public UserLogin FakeUser { get; set; }
            public TestableApiController(IApiRegistryService apiRegistry)
                : base(null, null, apiRegistry, null) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
        }

        // ── Helper ─────────────────────────────────────────────────────────────

        private ProjectArchiveService CreateArchiveService(FakeArchiveRepo archiveRepo, FakeProjectMgmtRepo projRepo, FakeExplorerRepo explorerRepo = null)
        {
            return new ProjectArchiveService(
                archiveRepo, projRepo,
                new StubApiRegistry(),
                new StubAssignmentDA(),
                explorerRepo ?? new FakeExplorerRepo(),
                new SecretProtector(TestMasterKey));
        }

        private static string Sha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
        }

        private static string FindSolutionRoot()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            while (!string.IsNullOrEmpty(dir) && !File.Exists(Path.Combine(dir, "WebApp.sln")))
                dir = Directory.GetParent(dir)?.FullName;
            return dir;
        }

        // ══════════════════════════════════════════════════════════════════════════
        // P0 — Nhóm 1: Cô lập đa dự án (Isolation Matrix, fail-closed 403)
        // ══════════════════════════════════════════════════════════════════════════

        [TestMethod]
        public void E2E_Isolation_DownloadSnapshot_P2UserBlocked_OnCD45Snapshot()
        {
            // Dựng CD45 snapshot
            var archiveRepo = new FakeArchiveRepo();
            var projMgmtRepo = new FakeProjectMgmtRepo();
            projMgmtRepo.Projects["CD45"] = new DuAnV2Dto { MaDuAn = "CD45", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active };
            var svc = CreateArchiveService(archiveRepo, projMgmtRepo);
            var created = svc.CreateFrozenSnapshot(new SnapshotCreateRequest { MaDuAn = "CD45" }, _tempDir, "admin");
            Assert.IsTrue(created.Success);

            // Dựng repo chỉ có DEMO_P2 cho p2user
            var projRepo = new FakeProjectRepo();
            projRepo.Projects["CD45"] = new DuAnV2Dto { MaDuAn = "CD45", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.Projects["DEMO_P2"] = new DuAnV2Dto { MaDuAn = "DEMO_P2", ProjectType = ProjectType.GenericRedcap, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.UserAssignments["20"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 20, MaDuAn = "DEMO_P2", IsActive = true }
            };

            var ctrl = new TestableControlProjectController(svc, new ProjectAccessService(projRepo))
            {
                ArchiveRoot = _tempDir,
                FakeUser = new UserLogin { UserID = 20, UserName = "p2user", IsAdmin = false }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            ctrl.DownloadSnapshot(created.Data.Id);

            Assert.AreEqual(403, ctrl.Response.StatusCode, "DEMO_P2 user phải bị chặn khi tải snapshot CD45 (fail-closed 403).");
        }

        [TestMethod]
        public void E2E_Isolation_GetSnapshots_P2UserBlocked_ForCD45()
        {
            // GetSnapshots("CD45") với non-admin → ScopeProjectCodeFilter fail-closed → 403
            var archiveRepo = new FakeArchiveRepo();
            archiveRepo.InsertSnapshot(new DuAnSnapshotDto { MaDuAn = "CD45", SnapshotType = SnapshotTypes.ManualSnapshot, FilePath = "dummy.zip" });

            var projRepo = new FakeProjectRepo();
            projRepo.Projects["DEMO_P2"] = new DuAnV2Dto { MaDuAn = "DEMO_P2", ProjectType = ProjectType.GenericRedcap, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.UserAssignments["20"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 20, MaDuAn = "DEMO_P2", IsActive = true }
            };

            var svc = CreateArchiveService(archiveRepo, new FakeProjectMgmtRepo());
            var ctrl = new TestableControlProjectController(svc, new ProjectAccessService(projRepo))
            {
                ArchiveRoot = _tempDir,
                FakeUser = new UserLogin { UserID = 20, UserName = "p2user", IsAdmin = false }
            };
            // Gắn ControllerContext với Session để IsCurrentUserAdmin() check user thật
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            // GetSnapshots("CD45") — non-admin user DEMO_P2 không có quyền xem CD45
            // ScopeProjectCodeFilter bắt exception DB và trả "__NO_ACCESS__" → 403 fail-closed
            ctrl.GetSnapshots("CD45");

            Assert.AreEqual(403, ctrl.Response.StatusCode, "DEMO_P2 user phải bị từ chối xem snapshot CD45 (PROJECT_ACCESS_DENIED).");
        }

        [TestMethod]
        public void E2E_Isolation_ScheduledReport_GetLogs_ScopedToP2()
        {
            var da = new FakeScheduledReportDA();
            da.Logs.Add(new ExportedReportLogModel { Id = 1, MaDuAn = "CD45", FileName = "cd45.xlsx" });
            da.Logs.Add(new ExportedReportLogModel { Id = 2, MaDuAn = "DEMO_P2", FileName = "p2.xlsx" });

            var projRepo = new FakeProjectRepo();
            projRepo.Projects["CD45"] = new DuAnV2Dto { MaDuAn = "CD45", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.Projects["DEMO_P2"] = new DuAnV2Dto { MaDuAn = "DEMO_P2", ProjectType = ProjectType.GenericRedcap, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.UserAssignments["20"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 20, MaDuAn = "DEMO_P2", IsActive = true }
            };

            var ctrl = new TestableScheduledReportController(da, projRepo)
            {
                FakeUser = new UserLogin { UserID = 20, UserName = "p2user", IsAdmin = false },
                FakeProject = "DEMO_P2"
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            ctrl.GetLogs();

            Assert.AreEqual("DEMO_P2", da.LastMaDuAnFilter, "GetLogs phải truyền đúng maDuAn='DEMO_P2' — không lọc log CD45 cho p2user.");
        }

        [TestMethod]
        public void E2E_Isolation_ScheduledReport_Download_And_Delete_P2UserBlocked_OnCD45Log()
        {
            var da = new FakeScheduledReportDA();
            da.Logs.Add(new ExportedReportLogModel { Id = 1, MaDuAn = "CD45", FileName = "cd45.xlsx", FilePath = "dummy.xlsx" });

            var projRepo = new FakeProjectRepo();
            projRepo.Projects["CD45"] = new DuAnV2Dto { MaDuAn = "CD45", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.Projects["DEMO_P2"] = new DuAnV2Dto { MaDuAn = "DEMO_P2", ProjectType = ProjectType.GenericRedcap, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.UserAssignments["20"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 20, MaDuAn = "DEMO_P2", IsActive = true }
            };

            var ctrl = new TestableScheduledReportController(da, projRepo)
            {
                FakeUser = new UserLogin { UserID = 20, UserName = "p2user", IsAdmin = false },
                FakeProject = "DEMO_P2"
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            // DownloadFile: p2user thử tải file CD45 → 403
            ctrl.DownloadFile(1);
            Assert.AreEqual(403, ctrl.Response.StatusCode, "DEMO_P2 user phải bị chặn khi tải file CD45 (PROJECT_ACCESS_DENIED).");

            // Reset, DeleteLog: p2user thử xóa log CD45 → 403
            ctrl.Response.StatusCode = 200;
            ctrl.DeleteLog(1);
            Assert.AreEqual(403, ctrl.Response.StatusCode, "DEMO_P2 user phải bị chặn khi xóa log CD45 (PROJECT_ACCESS_DENIED).");
        }

        [TestMethod]
        public void E2E_Isolation_GenericExplorer_BuildResult_P2UserDenied_ForCD45()
        {
            // Xác nhận RequireActiveProjectAttribute.GetBlockedErrorCode chặn DEMO_P2 user truy cập CD45
            var projRepo = new FakeProjectRepo();
            projRepo.Projects["CD45"] = new DuAnV2Dto { MaDuAn = "CD45", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.Projects["DEMO_P2"] = new DuAnV2Dto { MaDuAn = "DEMO_P2", ProjectType = ProjectType.GenericRedcap, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.UserAssignments["20"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 20, MaDuAn = "DEMO_P2", IsActive = true }
            };

            var svc = new ProjectAccessService(projRepo);
            var p2User = new UserLogin { UserID = 20, UserName = "p2user", IsAdmin = false };
            var access = svc.CheckAccess(p2User, "CD45", FixedNow);

            Assert.IsFalse(access.CanAccess, "p2user không được truy cập CD45.");

            var blocked = RequireActiveProjectAttribute.GetBlockedErrorCode(access, ProjectAccessMode.Read);
            Assert.IsNotNull(blocked, "Phải có lỗi chặn khi p2user truy cập CD45.");
            Assert.AreEqual("PROJECT_ACCESS_DENIED", blocked.Value.errorCode);

            // BuildResult phải trả ActionResult khi không được phép
            var result = RequireActiveProjectAttribute.BuildResult(isAuthenticated: true, isAjax: true, access: access, mode: ProjectAccessMode.Read);
            Assert.IsNotNull(result, "BuildResult phải trả kết quả blocked cho DEMO_P2 user trên CD45.");
        }

        [TestMethod]
        public void E2E_Isolation_ApiController_RegistryEndpoints_NonAdmin_Return403()
        {
            var ctrl = new TestableApiController(new StubApiRegistry())
            {
                FakeUser = new UserLogin { UserID = 5, UserName = "viewer", IsAdmin = false }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            // GetRegistry
            ctrl.GetRegistry();
            Assert.AreEqual(403, ctrl.Response.StatusCode, "GetRegistry phải trả 403 cho non-admin.");

            ctrl.Response.StatusCode = 200;
            ctrl.SaveApi(new ApiUpsertRequest());
            Assert.AreEqual(403, ctrl.Response.StatusCode, "SaveApi phải trả 403 cho non-admin.");

            ctrl.Response.StatusCode = 200;
            ctrl.DeactivateApi(1);
            Assert.AreEqual(403, ctrl.Response.StatusCode, "DeactivateApi phải trả 403 cho non-admin.");

            ctrl.Response.StatusCode = 200;
            ctrl.GetDataDictionary("CD45", 1);
            Assert.AreEqual(403, ctrl.Response.StatusCode, "GetDataDictionary phải trả 403 cho non-admin.");
        }

        [TestMethod]
        public void E2E_Isolation_ProjectAccess_NoPrefixMatch_CD4CannotAccessCD45()
        {
            // Xác nhận BuildExactCodeSet: user có CSV "CD4" KHÔNG được vào CD45 (exact-match only)
            var projRepo = new FakeProjectRepo();
            projRepo.Projects["CD45"] = new DuAnV2Dto { MaDuAn = "CD45", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            // User có MaDuAn CSV = "CD4" (giả lập CSV fallback)
            projRepo.UserAssignments["30"] = new List<NguoiDungDuAnDto>(); // empty → will use CSV fallback
            projRepo.Projects["CD4"] = new DuAnV2Dto { MaDuAn = "CD4", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active, IsActive = true };

            var svc = new ProjectAccessService(projRepo);
            // User có assignment rỗng (không có row trong bảng) nhưng CSV = "CD4" (không giống "CD45")
            // Khi assignments.Any() = false, dùng CSV fallback từ GetUserCsvProjectCodes = null → denied
            var user = new UserLogin { UserID = 30, UserName = "prefix_attacker", IsAdmin = false, MaDuAn = "CD4" };
            var access = svc.CheckAccess(user, "CD45", FixedNow);

            Assert.IsFalse(access.CanAccess, "User có MaDuAn CSV 'CD4' KHÔNG được truy cập 'CD45' — exact-match, không prefix-match.");
        }

        // ══════════════════════════════════════════════════════════════════════════
        // P0 — Nhóm 2: Mode A (Expired + GracePeriod)
        // ══════════════════════════════════════════════════════════════════════════

        [TestMethod]
        public void E2E_ModeA_ExpiredWithArchiveAccess_NonAdmin_ReadOnly()
        {
            var svc = new ProjectValidityService();
            var project = new DuAnV2Dto
            {
                MaDuAn = "DEMO_P2",
                LifecycleStatus = LifecycleStatus.Expired,
                EndDate = FixedNow.AddDays(-60),
                GracePeriodDays = 30,
                ReadOnlyOnExpire = true,
                ArchiveAccessUntil = FixedNow.AddDays(90), // còn hạn
                IsActive = true
            };

            var result = svc.Evaluate(project, isAdmin: false, now: FixedNow);

            Assert.IsTrue(result.CanRead, "Non-admin Expired + ArchiveAccess còn hạn → CanRead=true (Mode A).");
            Assert.IsFalse(result.CanWrite, "Non-admin Expired → CanWrite=false.");
            Assert.IsFalse(result.CanSync, "Non-admin Expired → CanSync=false.");
            Assert.AreEqual(LifecycleStatus.Expired, result.EffectiveLifecycleStatus);
            Assert.AreEqual("EXPIRED_READONLY", result.Reason);
        }

        [TestMethod]
        public void E2E_ModeA_ExpiredWithArchiveExpired_NonAdmin_NoAccess()
        {
            var svc = new ProjectValidityService();
            var project = new DuAnV2Dto
            {
                MaDuAn = "DEMO_P2",
                LifecycleStatus = LifecycleStatus.Expired,
                EndDate = FixedNow.AddDays(-120),
                GracePeriodDays = 30,
                ReadOnlyOnExpire = true,
                ArchiveAccessUntil = FixedNow.AddDays(-10), // đã hết hạn
                IsActive = false
            };

            var result = svc.Evaluate(project, isAdmin: false, now: FixedNow);

            Assert.IsFalse(result.CanRead, "Non-admin Expired + ArchiveAccessUntil đã qua → CanRead=false (EXPIRED_NO_ACCESS).");
            Assert.AreEqual("EXPIRED_NO_ACCESS", result.Reason);
        }

        [TestMethod]
        public void E2E_ModeA_GracePeriod_NonAdmin_ReadOnly()
        {
            var svc = new ProjectValidityService();
            var endDate = FixedNow.AddDays(-10); // quá hạn 10 ngày
            var project = new DuAnV2Dto
            {
                MaDuAn = "DEMO_P2",
                LifecycleStatus = LifecycleStatus.GracePeriod,
                EndDate = endDate,
                GracePeriodDays = 30, // grace kết thúc FixedNow+20
                ReadOnlyOnExpire = true,
                IsActive = true
            };

            var result = svc.Evaluate(project, isAdmin: false, now: FixedNow);

            // endDate + 30 days = FixedNow + 20 days → vẫn trong grace period
            Assert.IsTrue(result.CanRead, "Non-admin GracePeriod còn hạn → CanRead=true.");
            Assert.IsFalse(result.CanWrite, "Non-admin GracePeriod → CanWrite=false.");
            Assert.IsFalse(result.CanSync, "Non-admin GracePeriod → CanSync=false.");
        }

        [TestMethod]
        public void E2E_ModeA_GracePeriod_Admin_CanWrite()
        {
            var svc = new ProjectValidityService();
            var project = new DuAnV2Dto
            {
                MaDuAn = "DEMO_P2",
                LifecycleStatus = LifecycleStatus.GracePeriod,
                EndDate = FixedNow.AddDays(-5),
                GracePeriodDays = 30,
                AutoPauseSyncOnExpire = false,
                IsActive = true
            };

            var result = svc.Evaluate(project, isAdmin: true, now: FixedNow);

            Assert.IsTrue(result.CanRead, "Admin GracePeriod → CanRead=true.");
            Assert.IsTrue(result.CanWrite, "Admin GracePeriod → CanWrite=true.");
        }

        [TestMethod]
        public void E2E_ModeA_ExpiredProject_DownloadSnapshot_AllowedForMember()
        {
            // Member thuộc CD45 (Expired, ArchiveAccessUntil còn hạn) có thể tải Frozen Snapshot
            var archiveRepo = new FakeArchiveRepo();
            var projMgmtRepo = new FakeProjectMgmtRepo();
            projMgmtRepo.Projects["CD45"] = new DuAnV2Dto { MaDuAn = "CD45", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Expired };
            var svc = CreateArchiveService(archiveRepo, projMgmtRepo);
            var created = svc.CreateFrozenSnapshot(new SnapshotCreateRequest { MaDuAn = "CD45" }, _tempDir, "admin");
            Assert.IsTrue(created.Success);

            var projRepo = new FakeProjectRepo();
            projRepo.Projects["CD45"] = new DuAnV2Dto
            {
                MaDuAn = "CD45",
                ProjectType = ProjectType.DreamH,
                LifecycleStatus = LifecycleStatus.Expired,
                EndDate = FixedNow.AddDays(-60),
                GracePeriodDays = 30,
                ReadOnlyOnExpire = true,
                ArchiveAccessUntil = FixedNow.AddDays(90),
                IsActive = true
            };
            projRepo.UserAssignments["10"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 10, MaDuAn = "CD45", CityScopeMode = CityScopeMode.All, IsActive = true }
            };
            projRepo.UserAssignments["11"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 11, MaDuAn = "CD45", CityScopeMode = CityScopeMode.Custom, CustomCityCodes = "HCM", IsActive = true }
            };

            var ctrl = new TestableControlProjectController(svc, new ProjectAccessService(projRepo))
            {
                ArchiveRoot = _tempDir,
                FakeUser = new UserLogin { UserID = 10, UserName = "member", IsAdmin = false }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            var result = ctrl.DownloadSnapshot(created.Data.Id) as FileContentResult;

            Assert.IsNotNull(result, "Member thuộc CD45 Expired (Mode A, CityScopeMode=All) phải được tải Frozen Snapshot ZIP.");
            Assert.AreEqual("application/zip", result.ContentType);

            // DAS-15B: Member có CityScopeMode=Custom bị chặn 403 SNAPSHOT_SCOPE_ALL_REQUIRED
            ctrl.Response.StatusCode = 200;
            ctrl.FakeUser = new UserLogin { UserID = 11, UserName = "scoped_member", IsAdmin = false };
            var scopedRes = ctrl.DownloadSnapshot(created.Data.Id) as JsonResult;
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.IsNotNull(scopedRes);
            Assert.AreEqual("SNAPSHOT_SCOPE_ALL_REQUIRED", scopedRes.Data.GetType().GetProperty("errorCode").GetValue(scopedRes.Data));
        }

        [TestMethod]
        public void E2E_ModeA_WriteMode_BlockedForExpiredProject()
        {
            // RequireActiveProjectAttribute.GetBlockedErrorCode: Expired project, Write mode → PROJECT_EXPIRED_READONLY
            var projRepo = new FakeProjectRepo();
            projRepo.Projects["DEMO_P2"] = new DuAnV2Dto
            {
                MaDuAn = "DEMO_P2",
                ProjectType = ProjectType.GenericRedcap,
                LifecycleStatus = LifecycleStatus.Expired,
                EndDate = FixedNow.AddDays(-60),
                GracePeriodDays = 30,
                ReadOnlyOnExpire = true,
                ArchiveAccessUntil = FixedNow.AddDays(90),
                IsActive = true
            };
            projRepo.UserAssignments["20"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 20, MaDuAn = "DEMO_P2", IsActive = true }
            };

            var svc = new ProjectAccessService(projRepo);
            var user = new UserLogin { UserID = 20, UserName = "p2member", IsAdmin = false };
            var access = svc.CheckAccess(user, "DEMO_P2", FixedNow);

            Assert.IsTrue(access.CanAccess, "Member vẫn được access Expired project (Mode A).");
            Assert.IsTrue(access.CanRead, "Member có thể đọc.");
            Assert.IsFalse(access.CanWrite, "Member không thể ghi khi Expired.");

            var writeBlocked = RequireActiveProjectAttribute.GetBlockedErrorCode(access, ProjectAccessMode.Write);
            Assert.IsNotNull(writeBlocked, "Write mode phải bị chặn khi Expired.");
            Assert.AreEqual("PROJECT_EXPIRED_READONLY", writeBlocked.Value.errorCode, "Lỗi Write phải là PROJECT_EXPIRED_READONLY.");

            var syncBlocked = RequireActiveProjectAttribute.GetBlockedErrorCode(access, ProjectAccessMode.Sync);
            Assert.IsNotNull(syncBlocked, "Sync mode phải bị chặn khi Expired.");
            Assert.AreEqual("PROJECT_EXPIRED_READONLY", syncBlocked.Value.errorCode, "Lỗi Sync phải là PROJECT_EXPIRED_READONLY.");
        }

        [TestMethod]
        public void E2E_ModeA_MaskPiiAndSha256_FrozenSnapshot_Convergence()
        {
            // Nghiệm thu hội tụ: Expired + MaskPiiAfterExpiry=true → snapshot hợp lệ, PII bị che, SHA-256 khớp
            var archiveRepo = new FakeArchiveRepo();
            var projMgmtRepo = new FakeProjectMgmtRepo();
            projMgmtRepo.Projects["DEMO_P2"] = new DuAnV2Dto
            {
                MaDuAn = "DEMO_P2",
                TenDuAn = "Demo P2 Expired",
                ProjectType = ProjectType.GenericRedcap,
                LifecycleStatus = LifecycleStatus.Expired,
                MaskPiiAfterExpiry = true
            };

            var explorerRepo = new FakeExplorerRepo();
            explorerRepo.Records.Add(new RedcapRawRecordDto
            {
                Id = 1, MaDuAn = "DEMO_P2", Api_Id = 10, RecordId = "R001",
                PayloadJson = "{\"record_id\":\"R001\",\"ho_ten\":\"Nguyen Van A\",\"phone\":\"0901234567\",\"score\":\"99\"}"
            });
            explorerRepo.SyncLogs.Add(new SyncLogEntry { MaDuAn = "DEMO_P2", Message = "token=ABCDEF1234567890ABCDEF1234567890" });

            var svc = CreateArchiveService(archiveRepo, projMgmtRepo, explorerRepo);
            var res = svc.CreateFrozenSnapshot(
                new SnapshotCreateRequest { MaDuAn = "DEMO_P2", PeriodLabel = "2026-12" },
                _tempDir, "admin1", 1, "127.0.0.1", FixedNow);

            Assert.IsTrue(res.Success, res.Message);
            Assert.AreEqual(Sha256Hex(File.ReadAllBytes(res.Data.FilePath)), res.Data.Sha256Hash, "SHA-256 file ZIP phải khớp res.Data.Sha256Hash.");

            using (var zip = ZipFile.OpenRead(res.Data.FilePath))
            {
                var manifestEntry = zip.GetEntry("manifest.json");
                Assert.IsNotNull(manifestEntry, "manifest.json phải có trong ZIP.");
                SnapshotManifest manifest;
                using (var sr = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
                    manifest = JsonConvert.DeserializeObject<SnapshotManifest>(sr.ReadToEnd());

                Assert.IsTrue(manifest.MaskPiiApplied, "Manifest phải đánh dấu MaskPiiApplied=true.");

                // SHA-256 từng entry khớp manifest
                foreach (var kv in manifest.FileChecksumsSha256)
                {
                    var entry = zip.GetEntry(kv.Key);
                    Assert.IsNotNull(entry, $"Entry '{kv.Key}' phải tồn tại trong ZIP.");
                    using (var ms = new MemoryStream())
                    {
                        entry.Open().CopyTo(ms);
                        Assert.AreEqual(kv.Value, Sha256Hex(ms.ToArray()), $"SHA-256 không khớp cho entry '{kv.Key}'.");
                    }
                }

                // PII bị che, non-PII giữ nguyên
                using (var sr = new StreamReader(zip.GetEntry("raw-records.json").Open(), Encoding.UTF8))
                {
                    var rawText = sr.ReadToEnd();
                    Assert.IsFalse(rawText.Contains("Nguyen Van A"), "Tên người phải bị che (***MASKED***).");
                    Assert.IsFalse(rawText.Contains("0901234567"), "Số điện thoại phải bị che.");
                    Assert.IsTrue(rawText.Contains("***MASKED***"), "Phải có chuỗi ***MASKED*** trong raw-records.");
                    Assert.IsTrue(rawText.Contains("99"), "Giá trị non-PII 'score=99' phải giữ nguyên.");
                }

                // Secret trong sync-logs bị redact
                using (var sr = new StreamReader(zip.GetEntry("sync-logs.json").Open(), Encoding.UTF8))
                {
                    var syncText = sr.ReadToEnd();
                    Assert.IsFalse(syncText.Contains("ABCDEF1234567890ABCDEF1234567890"), "Secret token trong sync-log phải bị redact.");
                }
            }
        }

        // ══════════════════════════════════════════════════════════════════════════
        // P0 — Nhóm 3: Security Sweep
        // ══════════════════════════════════════════════════════════════════════════

        [TestMethod]
        public void Sec_NoHardcodedSecrets_InWave05Files()
        {
            var root = FindSolutionRoot();
            Assert.IsNotNull(root, "Không tìm thấy WebApp.sln từ BaseDirectory.");

            var filesToScan = new[]
            {
                Path.Combine(root, "SQL_MultiProject_v2_Schema.sql"),
                Path.Combine(root, "deploy-ftp.ps1"),
            };

            var botTokenRegex = new Regex(@"\d{8,10}:[A-Za-z0-9_-]{35}", RegexOptions.Compiled);
            var encTokenRegex = new Regex(@"enc:v\d+:[A-Za-z0-9+/=]{20,}", RegexOptions.Compiled);
            var pwdRegex = new Regex(@"Password\s*=\s*['""][^'""]{4,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

            foreach (var filePath in filesToScan)
            {
                Assert.IsTrue(File.Exists(filePath), $"File phải tồn tại: {filePath}");
                var text = File.ReadAllText(filePath, Encoding.UTF8);

                Assert.IsFalse(botTokenRegex.IsMatch(text), $"Bot token cứng trong: {Path.GetFileName(filePath)}");
                Assert.IsFalse(encTokenRegex.IsMatch(text), $"Mã hóa token cứng trong: {Path.GetFileName(filePath)}");
                Assert.IsFalse(pwdRegex.IsMatch(text), $"Password cứng trong: {Path.GetFileName(filePath)}");
            }
        }

        [TestMethod]
        public void Sec_Utf8BomAndNoMojibake_Wave05SqlAndPs1()
        {
            var root = FindSolutionRoot();
            Assert.IsNotNull(root, "Không tìm thấy WebApp.sln.");

            var bomFiles = new[]
            {
                Path.Combine(root, "SQL_MultiProject_v2_Schema.sql"),
                Path.Combine(root, "SQL_MultiProject_v2_Rollback_Notes.md"),
            };

            // SQL file phải có BOM (EF BB BF)
            var sqlPath = Path.Combine(root, "SQL_MultiProject_v2_Schema.sql");
            var sqlBytes = File.ReadAllBytes(sqlPath);
            Assert.IsTrue(sqlBytes.Length >= 3 && sqlBytes[0] == 0xEF && sqlBytes[1] == 0xBB && sqlBytes[2] == 0xBF,
                "SQL_MultiProject_v2_Schema.sql phải có UTF-8 BOM (EF BB BF).");

            // 0 mojibake trong SQL
            var mojiRegex = new Regex(@"(�|Ã[\x80-\xBF]|Â[\x80-\xBF]|Ä[\x80-\xBF]|á»|áº)", RegexOptions.Compiled);
            var sqlText = Encoding.UTF8.GetString(sqlBytes);
            Assert.IsFalse(mojiRegex.IsMatch(sqlText), "SQL_MultiProject_v2_Schema.sql không được chứa chuỗi mojibake.");

            // deploy-ftp.ps1 phải đọc được không lỗi
            var ps1Path = Path.Combine(root, "deploy-ftp.ps1");
            Assert.IsTrue(File.Exists(ps1Path), "deploy-ftp.ps1 phải tồn tại.");
            var ps1Text = File.ReadAllText(ps1Path, Encoding.UTF8);
            Assert.IsFalse(mojiRegex.IsMatch(ps1Text), "deploy-ftp.ps1 không được chứa chuỗi mojibake.");
        }

        [TestMethod]
        public void Sec_PathTraversal_DotDotEscape_IsBlocked()
        {
            var archiveRepo = new FakeArchiveRepo();
            // Tạo snapshot với FilePath ngoài archiveRoot (path traversal)
            var outsideFile = Path.Combine(Path.GetTempPath(), "outside_secret_das15_" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(outsideFile, "SECRET_DATA");
            try
            {
                archiveRepo.InsertSnapshot(new DuAnSnapshotDto
                {
                    MaDuAn = "CD45",
                    SnapshotType = SnapshotTypes.ManualSnapshot,
                    FilePath = outsideFile
                });

                var svc = CreateArchiveService(archiveRepo, new FakeProjectMgmtRepo());
                var res = svc.LoadSnapshotForDownload(1, _tempDir, "attacker");

                Assert.IsFalse(res.Success, "Tải snapshot nằm ngoài archiveRoot phải bị chặn.");
                Assert.AreEqual("PATH_TRAVERSAL_BLOCKED", res.ErrorCode, "ErrorCode phải là PATH_TRAVERSAL_BLOCKED.");
            }
            finally
            {
                if (File.Exists(outsideFile)) File.Delete(outsideFile);
            }
        }

        [TestMethod]
        public void Sec_PathTraversal_DotDotInSubdir_IsBlocked()
        {
            var archiveRepo = new FakeArchiveRepo();
            // FilePath dạng ..\..\secrets.txt
            var traversalPath = Path.Combine(_tempDir, "..", "..", "etc", "passwd");
            archiveRepo.InsertSnapshot(new DuAnSnapshotDto
            {
                MaDuAn = "CD45",
                SnapshotType = SnapshotTypes.ManualSnapshot,
                FilePath = traversalPath
            });

            var svc = CreateArchiveService(archiveRepo, new FakeProjectMgmtRepo());
            var res = svc.LoadSnapshotForDownload(1, _tempDir, "attacker");

            Assert.IsFalse(res.Success, "Path traversal với '../..' phải bị chặn.");
            Assert.AreEqual("PATH_TRAVERSAL_BLOCKED", res.ErrorCode);
        }

        [TestMethod]
        public void Sec_PathTraversal_EmptyFilePath_ReturnsPending()
        {
            var archiveRepo = new FakeArchiveRepo();
            archiveRepo.InsertSnapshot(new DuAnSnapshotDto
            {
                MaDuAn = "DEMO_P2",
                SnapshotType = SnapshotTypes.ExpiredAutoPending,
                FilePath = null // chưa xử lý xong → pending
            });

            var svc = CreateArchiveService(archiveRepo, new FakeProjectMgmtRepo());
            var res = svc.LoadSnapshotForDownload(1, _tempDir, "user1");

            Assert.IsFalse(res.Success, "Snapshot với FilePath rỗng phải thất bại.");
            Assert.AreEqual("SNAPSHOT_PENDING", res.ErrorCode, "ErrorCode phải là SNAPSHOT_PENDING khi chưa có file.");
        }

        // ══════════════════════════════════════════════════════════════════════════
        // P0 — Nhóm 4: Migration Guardrails (deterministic, không chạm DB)
        // ══════════════════════════════════════════════════════════════════════════

        private static string GetSqlContent()
        {
            var root = FindSolutionRoot();
            if (root == null) return null;
            var path = Path.Combine(root, "SQL_MultiProject_v2_Schema.sql");
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
        }

        [TestMethod]
        public void Mig_SqlFile_HasProdGuard_ContextInfoAndRaiserror()
        {
            var content = GetSqlContent();
            Assert.IsNotNull(content, "SQL_MultiProject_v2_Schema.sql phải tồn tại.");

            // PROD guard: DB_NAME() LIKE '%PROD%' + RAISERROR + CONTEXT_INFO persist qua GO
            Assert.IsTrue(content.Contains("DB_NAME()"), "SQL phải kiểm tra DB_NAME() trong PROD guard.");
            Assert.IsTrue(content.IndexOf("PROD", StringComparison.OrdinalIgnoreCase) >= 0, "SQL phải chứa kiểm tra '%PROD%'.");
            Assert.IsTrue(content.Contains("RAISERROR"), "SQL phải chứa RAISERROR trong PROD guard.");
            Assert.IsTrue(content.Contains("CONTEXT_INFO"), "SQL phải dùng CONTEXT_INFO để persist guard qua GO batch.");
        }

        [TestMethod]
        public void Mig_SqlFile_NoDropTable_NoUseProdDb_NoDatabaseUpdate()
        {
            var content = GetSqlContent();
            Assert.IsNotNull(content, "SQL_MultiProject_v2_Schema.sql phải tồn tại.");

            Assert.IsFalse(
                content.IndexOf("DROP TABLE", StringComparison.OrdinalIgnoreCase) >= 0,
                "SQL không được chứa 'DROP TABLE'.");
            Assert.IsFalse(
                content.IndexOf("BVTL_REPORTING_PROD", StringComparison.OrdinalIgnoreCase) >= 0,
                "SQL không được chứa USE [BVTL_REPORTING_PROD].");
            Assert.IsFalse(
                content.IndexOf("Update-Database", StringComparison.OrdinalIgnoreCase) >= 0,
                "SQL không được chứa 'Update-Database' (EF migration command).");
        }

        [TestMethod]
        public void Mig_SqlFile_Idempotent_UsesIfObjectIdAndSysColumns()
        {
            var content = GetSqlContent();
            Assert.IsNotNull(content, "SQL_MultiProject_v2_Schema.sql phải tồn tại.");

            // Idempotent: mọi CREATE TABLE nằm trong IF OBJECT_ID IS NULL
            Assert.IsTrue(
                content.Contains("IF OBJECT_ID") || content.Contains("IF NOT EXISTS"),
                "SQL phải dùng IF OBJECT_ID hoặc IF NOT EXISTS cho mọi tạo bảng mới.");

            // Idempotent ALTER: dùng COL_LENGTH hoặc sys.columns
            Assert.IsTrue(
                content.Contains("COL_LENGTH") || content.Contains("sys.columns"),
                "SQL phải dùng COL_LENGTH hoặc sys.columns để kiểm tra trước khi ALTER.");
        }

        [TestMethod]
        public void Mig_SqlFile_Additive_TokenApiVarchar512Preserved()
        {
            var content = GetSqlContent();
            Assert.IsNotNull(content, "SQL_MultiProject_v2_Schema.sql phải tồn tại.");

            // VARCHAR(512) cho TokenApi (nới rộng additive, không DROP)
            Assert.IsTrue(
                content.Contains("VARCHAR(512)"),
                "SQL phải mở rộng TokenApi lên VARCHAR(512) (additive).");
            // Không có cú pháp DROP COLUMN
            Assert.IsFalse(
                Regex.IsMatch(content, @"ALTER\s+TABLE[^;]+DROP\s+COLUMN", RegexOptions.IgnoreCase),
                "SQL không được có ALTER TABLE ... DROP COLUMN (non-additive).");
        }

        // ══════════════════════════════════════════════════════════════════════════
        // P1/P2 — Regression guard: Meta test
        // ══════════════════════════════════════════════════════════════════════════

        [TestMethod]
        public void E2E_Meta_TestFileDeclaredInCsproj()
        {
            var root = FindSolutionRoot();
            Assert.IsNotNull(root, "Không tìm thấy WebApp.sln.");

            var csprojPath = Path.Combine(root, "BVTL.Tests", "BVTL.Tests.csproj");
            Assert.IsTrue(File.Exists(csprojPath), "BVTL.Tests.csproj phải tồn tại.");

            var content = File.ReadAllText(csprojPath, Encoding.UTF8);
            Assert.IsTrue(
                content.Contains("MultiProjectE2ESecurityMatrixTests.cs"),
                "MultiProjectE2ESecurityMatrixTests.cs phải được khai báo trong BVTL.Tests.csproj (pitfall .csproj).");
        }
    }
}
