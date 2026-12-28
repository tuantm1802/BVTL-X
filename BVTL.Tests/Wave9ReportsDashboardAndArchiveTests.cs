using ClosedXML.Excel;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class Wave9ReportsDashboardAndArchiveTests
    {
        private class FakeReportRepo : IGenericReportRepository
        {
            public List<ReportDefDto> Reports { get; } = new List<ReportDefDto>();
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();
            public List<ReportDefDto> GetReports(string maDuAn, bool activeOnly = false)
                => Reports.Where(r => r.MaDuAn == maDuAn && (!activeOnly || r.IsActive)).ToList();
            public ReportDefDto GetReportByCode(string maDuAn, string reportCode)
                => Reports.FirstOrDefault(r => r.MaDuAn == maDuAn && string.Equals(r.ReportCode, reportCode, StringComparison.OrdinalIgnoreCase));
            public ReportDefDto SaveReport(ReportDefDto def, string actor)
            {
                var ex = GetReportByCode(def.MaDuAn, def.ReportCode);
                if (ex != null) Reports.Remove(ex);
                Reports.Add(def);
                return def;
            }
            public bool DeactivateReport(string maDuAn, string reportCode, string actor)
            {
                var ex = GetReportByCode(maDuAn, reportCode);
                if (ex == null) return false;
                ex.IsActive = false;
                return true;
            }
            public SqlViewResultDto ExecuteRptView(string sqlViewName, string maDuAn, int maxRows = 5000)
                => new SqlViewResultDto { Columns = new List<string> { "MaDuAn", "Val" }, Rows = new List<Dictionary<string, object>> { new Dictionary<string, object> { { "MaDuAn", maDuAn }, { "Val", "=EVIL()" } } } };
            public void WriteAuditLog(AuditLogDto audit) => Audits.Add(audit);
        }

        private class FakeIndicatorSvc : IIndicatorEngineService
        {
            public List<IndicatorDefDto> Defs { get; } = new List<IndicatorDefDto>();
            public List<IndicatorDefDto> GetIndicators(string maDuAn, bool activeOnly = false) => Defs;
            public ProjectOperationResult<IndicatorDefDto> SaveIndicator(IndicatorUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress) => null;
            public ProjectOperationResult<bool> DeleteIndicator(string maDuAn, string indicatorCode, string actorUserName, long? actorUserId, string ipAddress) => null;
            public ProjectOperationResult<IndicatorExecutionResultDto> PreviewIndicator(IndicatorUpsertRequest draft, IndicatorQueryRequest query, UserLogin user) => null;
            public ProjectOperationResult<IndicatorExecutionResultDto> ComputeIndicator(IndicatorQueryRequest request, UserLogin user)
                => ProjectOperationResult<IndicatorExecutionResultDto>.Ok(new IndicatorExecutionResultDto
                {
                    MaDuAn = request.MaDuAn,
                    IndicatorCode = request.IndicatorCode,
                    IndicatorName = "Test " + request.IndicatorCode,
                    AggType = "COUNT",
                    TotalValue = 42m,
                    PeriodLabel = "Kỳ " + request.PeriodKey
                });
        }

        private class FakeProjectRepo : IProjectManagementRepository
        {
            public DuAnV2Dto Project { get; set; } = new DuAnV2Dto { MaDuAn = "P2", TenDuAn = "Dự án P2", ProjectType = ProjectType.GenericRedcap, PeriodStartDay = 26 };
            public List<DuAnV2Dto> GetAllProjects() => new List<DuAnV2Dto> { Project };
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
            public ProjectUnitScopeResult GetAllowedUnits(UserLogin user, string maDuAn, DateTime? now = null)
                => new ProjectUnitScopeResult { MaDuAn = maDuAn, IsUnrestricted = true };
        }

        private class FakeExplorerRepo : IGenericDataExplorerRepository
        {
            public List<RedcapRawRecordDto> RawRecords { get; } = new List<RedcapRawRecordDto>();
            public List<RedcapDataDictionaryDto> Dict { get; } = new List<RedcapDataDictionaryDto>();
            public List<RedcapRawRecordDto> GetRawRecords(string maDuAn, int? apiId = null, int maxRows = 5000) => RawRecords;
            public PagedRawRecordsResult QueryRawRecordsPaged(GenericExplorerQuery query, int? maxRowsOverride = null)
            {
                var skip = (query.PageIndex - 1) * query.PageSize;
                return new PagedRawRecordsResult { TotalRows = RawRecords.Count, Rows = RawRecords.Skip(skip).Take(query.PageSize).ToList() };
            }
            public List<RedcapDataDictionaryDto> GetLatestDataDictionary(string maDuAn, int? apiId = null) => Dict;
            public List<SyncLogEntry> GetRecentSyncLogs(string maDuAn, int limit = 20) => new List<SyncLogEntry>();
            public List<AuditLogDto> GetRecentLifecycleAudits(string maDuAn, int limit = 15) => new List<AuditLogDto>();
            public int CountRawRecords(string maDuAn) => RawRecords.Count;
        }

        private class FakeArchiveRepo : IProjectArchiveRepository
        {
            public List<DuAnSnapshotDto> Snaps { get; } = new List<DuAnSnapshotDto>();
            public List<DuAnSnapshotDto> GetSnapshots(string maDuAn = null) => Snaps;
            public DuAnSnapshotDto GetSnapshotById(long id) => Snaps.FirstOrDefault(s => s.Id == id);
            public List<DuAnSnapshotDto> GetPendingSnapshots() => new List<DuAnSnapshotDto>();
            public long InsertSnapshot(DuAnSnapshotDto dto) { dto.Id = Snaps.Count + 1; Snaps.Add(dto); return dto.Id; }
            public void UpdateSnapshotCompleted(long id, string snapshotType, string filePath, string sha256Hash, long fileSizeBytes, string completedBy) { }
            public AuditLogPagedResult QueryAuditLogs(AuditLogFilterRequest request) => new AuditLogPagedResult();
            public List<AuditLogDto> GetProjectAuditLogsForArchive(string maDuAn, int maxRows = 5000) => new List<AuditLogDto>();
            public void WriteAuditLog(AuditLogDto audit) { }
        }

        private class FakeApiRegistrySvc : IApiRegistryService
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

        private class FakeAssignDA : IUserProjectAssignmentDA
        {
            public List<NguoiDungDuAnDto> GetByProject(string maDuAn) => new List<NguoiDungDuAnDto>();
            public List<NguoiDungDuAnDto> GetByUser(long userId) => new List<NguoiDungDuAnDto>();
            public List<NguoiDungDuAnDto> GetAllActive() => new List<NguoiDungDuAnDto>();
            public ProjectOperationResult<NguoiDungDuAnDto> UpsertAssignment(NguoiDungDuAnDto assignment, string actorUserName, long? actorUserId, string ipAddress) => null;
            public ProjectOperationResult<bool> RemoveAssignment(long userId, string maDuAn, string actorUserName, long? actorUserId, string ipAddress) => null;
            public ProjectOperationResult<int> SyncUserProjectList(long userId, IEnumerable<string> maDuAnList, string defaultRoleId, string actorUserName) => null;
            public ProjectOperationResult<int> BulkAssignToProject(BulkProjectAssignRequest request, string actorUserName, long? actorUserId, string ipAddress) => null;
        }

        private class FakeUnitRepo : IProjectUnitRepository
        {
            public List<ProjectUnitDto> GetUnits(string maDuAn, bool activeOnly = false) => new List<ProjectUnitDto>();
            public void UpsertUnit(ProjectUnitDto unit, string actorUserName = null) { }
            public void EnsureUnitExists(string maDuAn, string unitCode, string unitName = null) { }
            public int RecalculateRawRecordUnits(string maDuAn) => 0;
            public void WriteAuditLog(AuditLogDto audit) { }
        }

        private class FakeGovRepo : ISyncGovernanceRepository
        {
            public List<DuAnNotifyCfgDto> Cfgs { get; } = new List<DuAnNotifyCfgDto>();
            public string GetSetting(string key) => null;
            public void UpsertSetting(string key, string value, string updatedBy) { }
            public IAppLockHandle TryAcquireAppLock(string resource, int timeoutMs = 0) => null;
            public void InsertSyncLog(SyncLogEntry entry) { }
            public List<NotifyConfigRow> GetNotifyConfigs(string maDuAn, string channel) => new List<NotifyConfigRow>();
            public void UpdateNotifyLastSent(IEnumerable<int> ids, DateTime now) { }
            public List<DuAnNotifyCfgDto> GetAllNotifyConfigs(string maDuAn) => Cfgs.Where(c => c.MaDuAn == maDuAn).ToList();
            public void UpsertNotifyConfig(DuAnNotifyCfgDto cfg) { cfg.Id = Cfgs.Count + 1; Cfgs.Add(cfg); }
            public bool DeleteNotifyConfig(int id) => Cfgs.RemoveAll(c => c.Id == id) > 0;
        }

        private class FakeDqRepo : IRedcapDqIssueRepository
        {
            public void SyncIssuesForApi(string maDuAn, int apiId, List<GenericDqIssueDto> detected) { }
            public List<RedcapDqIssueDto> GetIssues(string maDuAn, int? apiId = null, string status = "OPEN", int limit = 200)
                => new List<RedcapDqIssueDto> { new RedcapDqIssueDto { MaDuAn = maDuAn, Api_Id = 1, RecordId = "R1", FieldName = "age", RuleCode = "ABOVE_MAX", Status = "OPEN" } };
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

        private class TestableControlController : ControlProjectController
        {
            public UserLogin FakeUser { get; set; }
            public TestableControlController(ISyncGovernanceRepository gov, IRedcapDqIssueRepository dq)
                : base(null, null, null, null, null, null, null, null, gov, dq) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
        }

        [TestMethod]
        public void GenericReportService_BlocksMacro_ValidatesSqlView_AndFillsTemplateWithFormulaEscaping()
        {
            var repo = new FakeReportRepo();
            var indSvc = new FakeIndicatorSvc();
            indSvc.Defs.Add(new IndicatorDefDto { MaDuAn = "P2", IndicatorCode = "IND_1", IndicatorName = "Chỉ số 1", AggType = "COUNT", IsActive = true });
            var svc = new GenericReportService(repo, indSvc, new FakeProjectRepo(), new FakeUnitScope(), new FakeExplorerRepo(), null, new FakeApiRegistrySvc(), new FakeUnitRepo());

            var blockedMacro = svc.SaveReport(new ReportUpsertRequest { MaDuAn = "P2", ReportCode = "R1", ReportName = "Bad", TemplateFilePath = "tpl.xlsm" }, "admin", 1, "127.0.0.1");
            Assert.IsFalse(blockedMacro.Success);
            Assert.AreEqual("TEMPLATE_MACRO_BLOCKED", blockedMacro.ErrorCode);

            var badView = svc.SaveReport(new ReportUpsertRequest { MaDuAn = "P2", ReportCode = "R2", ReportName = "Bad", SourceType = "SQL_VIEW", SqlViewName = "v1; DROP TABLE x" }, "admin", 1, "127.0.0.1");
            Assert.IsFalse(badView.Success);
            Assert.AreEqual("INVALID_SQL_VIEW", badView.ErrorCode);

            var ok = svc.SaveReport(new ReportUpsertRequest { MaDuAn = "P2", ReportCode = "R_IND", ReportName = "Báo cáo P2", DefinitionJson = "{\"IndicatorCodes\":[\"IND_1\"]}" }, "admin", 1, "127.0.0.1");
            Assert.IsTrue(ok.Success);

            var run = svc.RunReport(new ReportRunRequest { MaDuAn = "P2", ReportCode = "R_IND", PeriodKey = "2026-12" }, new UserLogin { UserID = 1, IsAdmin = true });
            Assert.IsTrue(run.Success);
            Assert.AreEqual(42m, run.Data.IndicatorRows[0].Value);

            // Template fill {{IND:IND_1}}
            var tplPath = Path.Combine(Path.GetTempPath(), "das22_tpl_" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                using (var wb = new XLWorkbook())
                {
                    var ws = wb.Worksheets.Add("S1");
                    ws.Cell(1, 1).Value = "Dự án: {{PROJECT}} | Giá trị: {{IND:IND_1}}";
                    wb.SaveAs(tplPath);
                }
                var filled = GenericReportController.BuildExcelBytes(run.Data, tplPath);
                using (var ms = new MemoryStream(filled))
                using (var wb = new XLWorkbook(ms))
                {
                    Assert.AreEqual("Dự án: P2 | Giá trị: 42", wb.Worksheet(1).Cell(1, 1).GetString());
                }
            }
            finally { if (File.Exists(tplPath)) File.Delete(tplPath); }

            // SQL_VIEW formula sanitization
            var viewBytes = GenericReportController.BuildExcelBytes(new ReportExecutionResultDto
            {
                MaDuAn = "P2", ReportName = "View", SourceType = "SQL_VIEW",
                Columns = new List<string> { "Val" },
                TableRows = new List<Dictionary<string, object>> { new Dictionary<string, object> { { "Val", "=EVIL()" } } }
            });
            using (var ms = new MemoryStream(viewBytes))
            using (var wb = new XLWorkbook(ms))
            {
                var evilCell = wb.Worksheet(1).Cell(5, 1);
                Assert.IsFalse(evilCell.HasFormula, "Formula injection cell must NOT be stored as an Excel formula");
                Assert.AreEqual(XLDataType.Text, evilCell.DataType, "Formula injection cell must be plain Text");
                Assert.AreEqual("=EVIL()", evilCell.GetString());
            }

            // Dynamic Dashboard
            var dash = svc.BuildGenericDashboard("P2", new UserLogin { UserID = 1, IsAdmin = true });
            Assert.AreEqual("P2", dash.MaDuAn);
            Assert.AreEqual(1, dash.IndicatorCards.Count);
            Assert.AreEqual(42m, dash.IndicatorCards[0].Value);
        }

        [TestMethod]
        public void MenuFilter_GatesGenericIndicatorAndReportFlags()
        {
            var svc = new MenuProjectFilterService();
            var menus = new List<MenuModel>
            {
                new MenuModel { CONTROLLER_NAME = "GenericReport", TEN_DU_AN = "ALL" },
                new MenuModel { CONTROLLER_NAME = "Indicator", TEN_DU_AN = "ALL" }
            };
            var proj = new DuAnV2Dto { MaDuAn = "P2", ProjectType = ProjectType.GenericRedcap };
            var flags = new List<DuAnFeatureFlagDto>
            {
                new DuAnFeatureFlagDto { FlagCode = FeatureFlagCode.GenericReport, IsEnabled = false },
                new DuAnFeatureFlagDto { FlagCode = FeatureFlagCode.GenericIndicator, IsEnabled = true }
            };
            var filtered = svc.FilterMenusForProject(menus, proj, flags);
            Assert.AreEqual(1, filtered.Count);
            Assert.AreEqual("Indicator", filtered[0].CONTROLLER_NAME);
        }

        [TestMethod]
        public void ProjectArchiveService_StreamsZipDirectlyToDisk_AndMasksIsIdentifierFields()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "das24_snap_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var expRepo = new FakeExplorerRepo();
                expRepo.Dict.Add(new RedcapDataDictionaryDto { MaDuAn = "P2", FieldName = "ma_benh_nhan", IsIdentifier = true });
                expRepo.RawRecords.Add(new RedcapRawRecordDto
                {
                    Id = 1, MaDuAn = "P2", Api_Id = 1, RecordId = "R1",
                    PayloadJson = "{\"ma_benh_nhan\":\"SECRET-PATIENT-999\",\"age\":\"30\"}"
                });

                var archiveRepo = new FakeArchiveRepo();
                var svc = new ProjectArchiveService(archiveRepo, new FakeProjectRepo(), new FakeApiRegistrySvc(), new FakeAssignDA(), expRepo, null);
                var res = svc.CreateFrozenSnapshot(new SnapshotCreateRequest { MaDuAn = "P2", ForceMaskPii = true }, tempDir, "admin");

                Assert.IsTrue(res.Success, res.Message);
                Assert.IsTrue(File.Exists(res.Data.FilePath));

                using (var zip = ZipFile.OpenRead(res.Data.FilePath))
                {
                    using (var sr = new StreamReader(zip.GetEntry("raw-records.json").Open(), Encoding.UTF8))
                    {
                        var raw = sr.ReadToEnd();
                        Assert.IsFalse(raw.Contains("SECRET-PATIENT-999"), "IsIdentifier field must be masked");
                        Assert.IsTrue(raw.Contains("***MASKED***"));
                    }
                    using (var sr = new StreamReader(zip.GetEntry("manifest.json").Open(), Encoding.UTF8))
                    {
                        var manifest = JsonConvert.DeserializeObject<SnapshotManifest>(sr.ReadToEnd());
                        Assert.AreEqual(1, manifest.RawRecordCount);
                        Assert.IsTrue(manifest.FileChecksumsSha256.ContainsKey("raw-records.json"));
                    }
                }
            }
            finally { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); }
        }

        [TestMethod]
        public void ControlProject_NotifyAndDqEndpoints_BlockNonAdmin403_AllowAdmin()
        {
            var gov = new FakeGovRepo();
            var dq = new FakeDqRepo();
            var ctrl = new TestableControlController(gov, dq);
            var http = new FakeHttpContext();
            ctrl.ControllerContext = new ControllerContext(http, new RouteData(), ctrl);

            ctrl.FakeUser = new UserLogin { UserID = 5, IsAdmin = false };
            http.Session["USER_SESSION"] = ctrl.FakeUser;
            ctrl.GetNotifyConfigs("P2");
            Assert.AreEqual(403, http.Response.StatusCode);
            http.Response.StatusCode = 200;
            ctrl.GetDqIssues("P2");
            Assert.AreEqual(403, http.Response.StatusCode);

            ctrl.FakeUser = new UserLogin { UserID = 1, IsAdmin = true };
            http.Session["USER_SESSION"] = ctrl.FakeUser;
            http.Response.StatusCode = 200;
            ctrl.SaveNotifyConfig(new DuAnNotifyCfgDto { MaDuAn = "P2", Channel = "TELEGRAM", TargetRef = "-100123", IsEnabled = true });
            Assert.AreEqual(200, http.Response.StatusCode);
            Assert.AreEqual(1, gov.Cfgs.Count);
        }

        [TestMethod]
        public void Wave9Files_PreserveUtf8Bom_AndNoMojibake()
        {
            var root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\.."));
            string[] files =
            {
                "SQL_MultiProject_v2_1_Schema.sql",
                @"WebApp\Views\GenericReport\Index.cshtml",
                @"WebApp\Views\Home\GenericDashboard.cshtml",
                @"WebApp\Views\Shared\_MenuLeft.cshtml",
                @"WebApp\Views\ControlProject\Index.cshtml"
            };
            foreach (var rel in files)
            {
                var path = Path.Combine(root, rel);
                var bytes = File.ReadAllBytes(path);
                Assert.IsTrue(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, rel + " MUST have UTF-8 BOM");
                var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
                Assert.IsFalse(text.Contains("Ã") || text.Contains("á»") || text.Contains("Ä‘"), rel + " contains mojibake");
            }
        }
    }
}
