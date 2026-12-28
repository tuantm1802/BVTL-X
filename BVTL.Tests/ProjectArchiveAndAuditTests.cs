using ClosedXML.Excel;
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
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class ProjectArchiveAndAuditTests
    {
        private const string TestMasterKey = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        private string _tempDir;

        [TestInitialize]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "das14_archive_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TestCleanup]
        public void TearDown()
        {
            try
            {
                if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, true);
            }
            catch { }
        }

        private class FakeArchiveRepo : IProjectArchiveRepository
        {
            private long _nextId = 1;
            public List<DuAnSnapshotDto> Snapshots { get; } = new List<DuAnSnapshotDto>();
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();

            public List<DuAnSnapshotDto> GetSnapshots(string maDuAn = null) =>
                Snapshots.Where(s => string.IsNullOrEmpty(maDuAn) || s.MaDuAn == maDuAn).ToList();

            public DuAnSnapshotDto GetSnapshotById(long id) =>
                Snapshots.FirstOrDefault(s => s.Id == id);

            public List<DuAnSnapshotDto> GetPendingSnapshots() =>
                Snapshots.Where(s => s.SnapshotType == SnapshotTypes.ExpiredAutoPending).ToList();

            public long InsertSnapshot(DuAnSnapshotDto dto)
            {
                dto.Id = _nextId++;
                Snapshots.Add(dto);
                return dto.Id;
            }

            public void UpdateSnapshotCompleted(long id, string snapshotType, string filePath, string sha256Hash, long fileSizeBytes, string updatedBy)
            {
                var item = GetSnapshotById(id);
                if (item == null) return;
                item.SnapshotType = snapshotType;
                item.FilePath = filePath;
                item.Sha256Hash = sha256Hash;
                item.FileSizeBytes = fileSizeBytes;
                item.CreatedBy = updatedBy;
            }

            public AuditLogPagedResult QueryAuditLogs(AuditLogFilterRequest filter)
            {
                var q = Audits.AsEnumerable();
                if (!string.IsNullOrWhiteSpace(filter?.MaDuAn))
                    q = q.Where(a => string.Equals(a.MaDuAn, filter.MaDuAn, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(filter?.ActionCode))
                    q = q.Where(a => string.Equals(a.ActionCode, filter.ActionCode, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(filter?.UserName))
                    q = q.Where(a => (a.UserName ?? "").IndexOf(filter.UserName, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!string.IsNullOrWhiteSpace(filter?.Keyword))
                    q = q.Where(a => (a.DetailRedacted ?? "").IndexOf(filter.Keyword, StringComparison.OrdinalIgnoreCase) >= 0);

                var list = q.OrderByDescending(a => a.CreatedDate).ToList();
                int page = (filter?.PageIndex ?? 1) < 1 ? 1 : filter.PageIndex;
                int size = (filter?.PageSize ?? 30) < 1 ? 30 : filter.PageSize;
                return new AuditLogPagedResult
                {
                    Items = list.Skip((page - 1) * size).Take(size).ToList(),
                    TotalRows = list.Count,
                    PageIndex = page,
                    PageSize = size,
                    TotalPages = (int)Math.Ceiling((double)list.Count / size),
                    AvailableActionCodes = Audits.Select(a => a.ActionCode).Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x).ToList()
                };
            }

            public List<AuditLogDto> GetProjectAuditLogsForArchive(string maDuAn, int maxRows = 5000) =>
                Audits.Where(a => a.MaDuAn == maDuAn).Take(maxRows).ToList();

            public void WriteAuditLog(AuditLogDto audit)
            {
                audit.Id = _nextId++;
                Audits.Add(audit);
            }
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
            public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn) => new List<DuAnFeatureFlagDto>
            {
                new DuAnFeatureFlagDto { MaDuAn = maDuAn, FlagCode = "DATA_QUALITY", IsEnabled = true }
            };
            public void UpsertFeatureFlag(DuAnFeatureFlagDto flag) { }
            public void WriteAuditLog(AuditLogDto audit) { }
        }

        private class StubApiRegistry : IApiRegistryService
        {
            public List<ApiRegistryItemDto> Apis { get; } = new List<ApiRegistryItemDto>();
            public List<ApiRegistryItemDto> GetApisByProject(string maDuAn = null) => Apis.Where(a => a.MaDuAn == maDuAn).ToList();
            public ApiRegistryItemDto GetApiById(int apiId) => null;
            public ProjectOperationResult<ApiRegistryItemDto> SaveApi(ApiUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<bool> DeactivateApi(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public string ResolveDecryptedToken(string storedToken, string keyVersion = null) => storedToken;
            public Task<ApiConnectionTestResult> TestConnectionAsync(int apiId, string actorUserName = null, long? actorUserId = null, string ipAddress = null) => throw new NotImplementedException();
            public Task<ApiConnectionTestResult> TestConnectionRawAsync(string hrefApi, string plainToken, int timeoutSeconds = 30) => throw new NotImplementedException();
            public Task<ProjectOperationResult<MetadataSyncResultDto>> SyncDataDictionaryAndDetectDriftAsync(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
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

        private class FakeExplorerRepo : IGenericDataExplorerRepository
        {
            public List<RedcapRawRecordDto> Records { get; } = new List<RedcapRawRecordDto>();
            public List<RedcapDataDictionaryDto> Dict { get; } = new List<RedcapDataDictionaryDto>();
            public List<SyncLogEntry> SyncLogs { get; } = new List<SyncLogEntry>();
            public List<RedcapRawRecordDto> GetRawRecords(string maDuAn, int? apiId = null, int maxRows = 5000) => Records;
            public PagedRawRecordsResult QueryRawRecordsPaged(GenericExplorerQuery query, int? maxRowsOverride = null) => null;
            public List<RedcapDataDictionaryDto> GetLatestDataDictionary(string maDuAn, int? apiId = null) => Dict;
            public List<SyncLogEntry> GetRecentSyncLogs(string maDuAn, int limit = 20) => SyncLogs;
            public List<AuditLogDto> GetRecentLifecycleAudits(string maDuAn, int limit = 15) => new List<AuditLogDto>();
            public int CountRawRecords(string maDuAn) => Records.Count;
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

        private ProjectArchiveService CreateService(FakeArchiveRepo archiveRepo, FakeProjectMgmtRepo projRepo, FakeExplorerRepo explorerRepo)
        {
            return new ProjectArchiveService(
                archiveRepo,
                projRepo,
                new StubApiRegistry(),
                new StubAssignmentDA(),
                explorerRepo,
                new SecretProtector(TestMasterKey));
        }

        private static string Sha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
            }
        }

        [TestMethod]
        public void CreateFrozenSnapshot_BuildsValidZipWithManifestChecksumsAndMasksPiiAndSecrets()
        {
            var archiveRepo = new FakeArchiveRepo();
            var projRepo = new FakeProjectMgmtRepo();
            projRepo.Projects["DEMO_P2"] = new DuAnV2Dto
            {
                MaDuAn = "DEMO_P2",
                TenDuAn = "Dự án thử nghiệm P2",
                ProjectType = ProjectType.GenericRedcap,
                LifecycleStatus = LifecycleStatus.Expired,
                MaskPiiAfterExpiry = true
            };
            var explorerRepo = new FakeExplorerRepo();
            explorerRepo.Records.Add(new RedcapRawRecordDto
            {
                Id = 1,
                MaDuAn = "DEMO_P2",
                Api_Id = 10,
                RecordId = "R001",
                PayloadJson = "{\"record_id\":\"R001\",\"ho_ten\":\"Nguyen Van A\",\"phone\":\"0901234567\",\"score\":\"99\"}"
            });
            explorerRepo.SyncLogs.Add(new SyncLogEntry
            {
                MaDuAn = "DEMO_P2",
                Message = "OK token=ABCDEF1234567890ABCDEF1234567890"
            });

            var svc = CreateService(archiveRepo, projRepo, explorerRepo);
            var res = svc.CreateFrozenSnapshot(
                new SnapshotCreateRequest { MaDuAn = "DEMO_P2", PeriodLabel = "2026-12" },
                _tempDir,
                "admin1",
                1,
                "127.0.0.1",
                new DateTime(2026, 12, 23, 10, 0, 0));

            Assert.IsTrue(res.Success, res.Message);
            Assert.IsTrue(File.Exists(res.Data.FilePath));
            Assert.AreEqual(Sha256Hex(File.ReadAllBytes(res.Data.FilePath)), res.Data.Sha256Hash);
            Assert.IsTrue(archiveRepo.Audits.Any(a => a.ActionCode == "SNAPSHOT_CREATED"));

            using (var zip = ZipFile.OpenRead(res.Data.FilePath))
            {
                var manifestEntry = zip.GetEntry("manifest.json");
                Assert.IsNotNull(manifestEntry);
                SnapshotManifest manifest;
                using (var sr = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
                    manifest = JsonConvert.DeserializeObject<SnapshotManifest>(sr.ReadToEnd());

                Assert.AreEqual("DEMO_P2", manifest.MaDuAn);
                Assert.IsTrue(manifest.MaskPiiApplied);
                Assert.AreEqual(1, manifest.RawRecordCount);

                // Verify every entry's SHA-256 matches manifest
                foreach (var kv in manifest.FileChecksumsSha256)
                {
                    var e = zip.GetEntry(kv.Key);
                    Assert.IsNotNull(e, $"Missing entry {kv.Key}");
                    using (var ms = new MemoryStream())
                    {
                        e.Open().CopyTo(ms);
                        Assert.AreEqual(kv.Value, Sha256Hex(ms.ToArray()), $"Checksum mismatch on {kv.Key}");
                    }
                }

                // Verify PII masked and non-PII preserved
                using (var sr = new StreamReader(zip.GetEntry("raw-records.json").Open(), Encoding.UTF8))
                {
                    var rawText = sr.ReadToEnd();
                    Assert.IsFalse(rawText.Contains("Nguyen Van A"));
                    Assert.IsFalse(rawText.Contains("0901234567"));
                    Assert.IsTrue(rawText.Contains("***MASKED***"));
                    Assert.IsTrue(rawText.Contains("99"));
                }

                // Verify secret redacted in sync logs
                using (var sr = new StreamReader(zip.GetEntry("sync-logs.json").Open(), Encoding.UTF8))
                {
                    var syncText = sr.ReadToEnd();
                    Assert.IsFalse(syncText.Contains("ABCDEF1234567890ABCDEF1234567890"));
                }
            }
        }

        [TestMethod]
        public void ProcessPendingSnapshots_CompletesQueuedExpiredAutoPending()
        {
            var archiveRepo = new FakeArchiveRepo();
            archiveRepo.InsertSnapshot(new DuAnSnapshotDto
            {
                MaDuAn = "DEMO_P2",
                SnapshotType = SnapshotTypes.ExpiredAutoPending,
                PeriodLabel = "2026-11",
                CreatedAt = DateTime.Now.AddHours(-1)
            });

            var projRepo = new FakeProjectMgmtRepo();
            projRepo.Projects["DEMO_P2"] = new DuAnV2Dto { MaDuAn = "DEMO_P2", TenDuAn = "P2", ProjectType = ProjectType.GenericRedcap, LifecycleStatus = LifecycleStatus.Expired };

            var svc = CreateService(archiveRepo, projRepo, new FakeExplorerRepo());
            var summary = svc.ProcessPendingSnapshots(_tempDir, "admin1");

            Assert.AreEqual(1, summary.PendingFound);
            Assert.AreEqual(1, summary.Processed);
            Assert.AreEqual(0, summary.Failed);

            var updated = archiveRepo.GetSnapshotById(1);
            Assert.AreEqual(SnapshotTypes.ExpiredFrozen, updated.SnapshotType);
            Assert.IsTrue(File.Exists(updated.FilePath));
            Assert.IsTrue(archiveRepo.Audits.Any(a => a.ActionCode == "SNAPSHOT_PROCESSED_PENDING"));
        }

        [TestMethod]
        public void LoadSnapshotForDownload_BlocksPathTraversal()
        {
            var archiveRepo = new FakeArchiveRepo();
            var outsideFile = Path.Combine(Path.GetTempPath(), "outside_secret_" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(outsideFile, "secret");
            try
            {
                archiveRepo.InsertSnapshot(new DuAnSnapshotDto
                {
                    MaDuAn = "CD45",
                    SnapshotType = SnapshotTypes.ManualSnapshot,
                    FilePath = outsideFile
                });

                var svc = CreateService(archiveRepo, new FakeProjectMgmtRepo(), new FakeExplorerRepo());
                var res = svc.LoadSnapshotForDownload(1, _tempDir, "user1");

                Assert.IsFalse(res.Success);
                Assert.AreEqual("PATH_TRAVERSAL_BLOCKED", res.ErrorCode);
            }
            finally
            {
                if (File.Exists(outsideFile)) File.Delete(outsideFile);
            }
        }

        [TestMethod]
        public void ControlProject_DownloadSnapshot_AllowsModeAUser_BlocksUnassignedUser()
        {
            var archiveRepo = new FakeArchiveRepo();
            var projMgmtRepo = new FakeProjectMgmtRepo();
            projMgmtRepo.Projects["CD45"] = new DuAnV2Dto { MaDuAn = "CD45", TenDuAn = "CD45", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Expired };
            var svc = CreateService(archiveRepo, projMgmtRepo, new FakeExplorerRepo());
            var created = svc.CreateFrozenSnapshot(new SnapshotCreateRequest { MaDuAn = "CD45" }, _tempDir, "admin");
            Assert.IsTrue(created.Success);

            var projRepo = new FakeProjectRepo();
            projRepo.Projects["CD45"] = new DuAnV2Dto
            {
                MaDuAn = "CD45",
                ProjectType = ProjectType.DreamH,
                LifecycleStatus = LifecycleStatus.Expired,
                EndDate = DateTime.Now.AddDays(-60),
                GracePeriodDays = 30,
                ReadOnlyOnExpire = true,
                ArchiveAccessUntil = DateTime.Now.AddDays(90),
                IsActive = true
            };
            projRepo.UserAssignments["10"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 10, MaDuAn = "CD45", CityScopeMode = CityScopeMode.All, IsActive = true }
            };
            projRepo.UserAssignments["11"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 11, MaDuAn = "CD45", CityScopeMode = CityScopeMode.Custom, CustomCityCodes = "HNO", IsActive = true }
            };

            var ctrl = new TestableControlProjectController(svc, new ProjectAccessService(projRepo))
            {
                ArchiveRoot = _tempDir,
                FakeUser = new UserLogin { UserID = 10, UserName = "member", IsAdmin = false }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            var allowed = ctrl.DownloadSnapshot(created.Data.Id) as FileContentResult;
            Assert.IsNotNull(allowed);
            Assert.AreEqual("application/zip", allowed.ContentType);

            // Custom-scope member -> 403 SNAPSHOT_SCOPE_ALL_REQUIRED (DAS-15B)
            ctrl.Response.StatusCode = 200;
            ctrl.FakeUser = new UserLogin { UserID = 11, UserName = "scoped_member", IsAdmin = false };
            var deniedScope = ctrl.DownloadSnapshot(created.Data.Id) as JsonResult;
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.IsNotNull(deniedScope);
            Assert.AreEqual("SNAPSHOT_SCOPE_ALL_REQUIRED", deniedScope.Data.GetType().GetProperty("errorCode").GetValue(deniedScope.Data));

            // Unassigned user -> 403
            ctrl.Response.StatusCode = 200;
            ctrl.FakeUser = new UserLogin { UserID = 99, UserName = "intruder", IsAdmin = false };
            ctrl.DownloadSnapshot(created.Data.Id);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
        }

        [TestMethod]
        public void ControlProject_AuditEndpoints_BlockNonAdmin_AndExportValidExcel()
        {
            var archiveRepo = new FakeArchiveRepo();
            archiveRepo.Audits.Add(new AuditLogDto
            {
                MaDuAn = "CD45",
                UserName = "admin",
                ActionCode = "PROJECT_EXTENDED",
                TargetType = "BVTL_DU_AN",
                TargetId = "CD45",
                DetailRedacted = "Extended +12m",
                CreatedDate = DateTime.Now
            });
            var svc = CreateService(archiveRepo, new FakeProjectMgmtRepo(), new FakeExplorerRepo());
            var ctrl = new TestableControlProjectController(svc, new ProjectAccessService(new FakeProjectRepo()))
            {
                ArchiveRoot = _tempDir,
                FakeUser = new UserLogin { UserID = 20, UserName = "user", IsAdmin = false }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            ctrl.GetAuditLogs("CD45");
            Assert.AreEqual(403, ctrl.Response.StatusCode);

            ctrl.ExportAuditLogsExcel("CD45");
            Assert.AreEqual(403, ctrl.Response.StatusCode);

            // Admin succeeds
            ctrl.Response.StatusCode = 200;
            ctrl.FakeUser = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true };
            var fileRes = ctrl.ExportAuditLogsExcel("CD45") as FileContentResult;
            Assert.IsNotNull(fileRes);
            Assert.IsTrue(fileRes.FileContents.Length > 0);
            using (var ms = new MemoryStream(fileRes.FileContents))
            using (var wb = new XLWorkbook(ms))
            {
                Assert.AreEqual("PROJECT_EXTENDED", wb.Worksheet("AuditTrail").Cell(2, 5).GetString());
            }
        }

        [TestMethod]
        public void ScheduledReportController_EnforcesProjectIsolation()
        {
            var da = new FakeScheduledReportDA();
            da.Logs.Add(new ExportedReportLogModel { Id = 1, MaDuAn = "CD45", FileName = "cd45.xlsx" });
            da.Logs.Add(new ExportedReportLogModel { Id = 2, MaDuAn = "DEMO_P2", FileName = "p2.xlsx" });

            var projRepo = new FakeProjectRepo();
            projRepo.Projects["CD45"] = new DuAnV2Dto { MaDuAn = "CD45", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.Projects["DEMO_P2"] = new DuAnV2Dto { MaDuAn = "DEMO_P2", ProjectType = ProjectType.GenericRedcap, LifecycleStatus = LifecycleStatus.Active, IsActive = true };
            projRepo.UserAssignments["10"] = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 10, MaDuAn = "DEMO_P2", IsActive = true }
            };

            var ctrl = new TestableScheduledReportController(da, projRepo)
            {
                FakeUser = new UserLogin { UserID = 10, UserName = "p2user", IsAdmin = false },
                FakeProject = "DEMO_P2"
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            // GetLogs scoped to DEMO_P2
            ctrl.GetLogs();
            Assert.AreEqual("DEMO_P2", da.LastMaDuAnFilter);

            // DownloadFile for CD45 blocked with 403
            ctrl.DownloadFile(1);
            Assert.AreEqual(403, ctrl.Response.StatusCode);

            // TriggerExportNow on GENERIC_REDCAP returns guidance instead of running CD45 exports
            var triggerTask = ctrl.TriggerExportNow();
            triggerTask.Wait();
            var json = triggerTask.Result;
            var errProp = json.Data.GetType().GetProperty("ErrorCode");
            Assert.AreEqual("REPORT_NOT_APPLICABLE_FOR_GENERIC_PROJECT", errProp.GetValue(json.Data));
        }

        [TestMethod]
        public void ControlProjectView_PreservesUtf8Bom_AndNoMojibakeOrSecrets()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            while (!string.IsNullOrEmpty(dir) && !File.Exists(Path.Combine(dir, "WebApp.sln")))
                dir = Directory.GetParent(dir)?.FullName;
            Assert.IsNotNull(dir);

            var path = Path.Combine(dir, "WebApp", "Views", "ControlProject", "Index.cshtml");
            var bytes = File.ReadAllBytes(path);
            Assert.IsTrue(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "Missing UTF-8 BOM on ControlProject/Index.cshtml");

            var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            Assert.IsFalse(Regex.IsMatch(text, @"(Ã¡|Ã |Ã¢|Ã£|Ã¨|Ã©|Ãª|Ã¬|Ã­|Ã²|Ã³|Ã´|Ãµ|Ã¹|Ãº|Ä‘|Ä |áº|á»|Æ°|Æ¡)"), "Mojibake detected");
            Assert.IsFalse(Regex.IsMatch(text, @"\d{8,10}:[A-Za-z0-9_-]{35}"), "Potential bot token leaked");
        }
    }
}
