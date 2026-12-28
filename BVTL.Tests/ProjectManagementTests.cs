using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class ProjectManagementTests
    {
        private class InMemoryProjectMgmtRepo : IProjectManagementRepository
        {
            public List<DuAnV2Dto> Projects { get; } = new List<DuAnV2Dto>();
            public List<DuAnGiaHanLogDto> RenewalLogs { get; } = new List<DuAnGiaHanLogDto>();
            public List<DuAnFeatureFlagDto> Flags { get; } = new List<DuAnFeatureFlagDto>();
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();
            public List<ProjectMetricsDto> Metrics { get; } = new List<ProjectMetricsDto>();

            public List<DuAnV2Dto> GetAllProjects() => Projects.ToList();
            public DuAnV2Dto GetProjectByCode(string maDuAn) => Projects.FirstOrDefault(p => string.Equals(p.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase));
            public List<ProjectMetricsDto> GetAllProjectMetrics() => Metrics.ToList();
            public ProjectMetricsDto GetProjectMetrics(string maDuAn) => Metrics.FirstOrDefault(m => string.Equals(m.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase)) ?? new ProjectMetricsDto { MaDuAn = maDuAn };
            public void InsertProject(DuAnV2Dto project) => Projects.Add(project);
            public void UpdateProject(DuAnV2Dto project)
            {
                var idx = Projects.FindIndex(p => string.Equals(p.MaDuAn, project.MaDuAn, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) Projects[idx] = project;
            }
            public void InsertRenewalLog(DuAnGiaHanLogDto logEntry) => RenewalLogs.Add(logEntry);
            public List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn) => RenewalLogs.Where(l => string.Equals(l.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase)).ToList();
            public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn) => Flags.Where(f => string.Equals(f.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase)).ToList();
            public void UpsertFeatureFlag(DuAnFeatureFlagDto flag)
            {
                var existing = Flags.FirstOrDefault(f => string.Equals(f.MaDuAn, flag.MaDuAn, StringComparison.OrdinalIgnoreCase) && string.Equals(f.FlagCode, flag.FlagCode, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    existing.IsEnabled = flag.IsEnabled;
                    existing.UpdatedBy = flag.UpdatedBy;
                    existing.UpdatedDate = flag.UpdatedDate;
                }
                else
                {
                    Flags.Add(flag);
                }
            }
            public void WriteAuditLog(AuditLogDto audit) => Audits.Add(audit);
        }

        private class StubValidityProjectRepo : IProjectRepository
        {
            private readonly InMemoryProjectMgmtRepo _mgmt;
            public StubValidityProjectRepo(InMemoryProjectMgmtRepo mgmt) { _mgmt = mgmt; }
            public DuAnV2Dto GetProjectByCode(string maDuAn) => _mgmt.GetProjectByCode(maDuAn);
            public List<DuAnV2Dto> GetAllProjects() => _mgmt.GetAllProjects();
            public List<NguoiDungDuAnDto> GetUserAssignments(long userId) => new List<NguoiDungDuAnDto>();
            public string GetUserCsvProjectCodes(long userId) => string.Empty;
        }

        private class FakeAccessService : IProjectAccessService
        {
            public ProjectAccessResult NextAccessResult { get; set; }
            public List<ProjectAccessResult> AccessibleList { get; set; } = new List<ProjectAccessResult>();
            public ProjectAccessResult CheckAccess(UserLogin user, string maDuAn, DateTime? now = null) => NextAccessResult;
            public List<ProjectAccessResult> GetUserAccessibleProjects(UserLogin user, DateTime? now = null) => AccessibleList;
        }

        private class TestableControlProjectController : ControlProjectController
        {
            public UserLogin FakeUser { get; set; }
            public Dictionary<string, object> SessionStore { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            public TestableControlProjectController(
                IProjectManagementService mgmt,
                IProjectAccessService access,
                IProjectValidityService validity)
                : base(mgmt, access, validity)
            {
            }

            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override void SetCurrentProjectSession(string maDuAn) => SessionStore["CURRENT_PROJECT_CODE"] = maDuAn;
            protected override string GetClientIpAddress() => "127.0.0.1";
        }

        private class FakeHttpContext : HttpContextBase
        {
            private readonly FakeHttpResponse _response = new FakeHttpResponse();
            private readonly FakeSession _session = new FakeSession();
            public override HttpResponseBase Response => _response;
            public override HttpSessionStateBase Session => _session;
        }

        private class FakeHttpResponse : HttpResponseBase
        {
            public override int StatusCode { get; set; } = 200;
            public override bool TrySkipIisCustomErrors { get; set; }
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

        private static TestableControlProjectController CreateController(
            InMemoryProjectMgmtRepo repo,
            UserLogin user,
            FakeAccessService access = null)
        {
            var validity = new ProjectValidityService(new StubValidityProjectRepo(repo));
            var service = new ProjectManagementService(repo, validity);
            var ctrl = new TestableControlProjectController(service, access ?? new FakeAccessService(), validity)
            {
                FakeUser = user
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);
            return ctrl;
        }

        private static readonly DateTime FixedNow = new DateTime(2026, 12, 23, 10, 0, 0);

        // ── CreateProject tests ─────────────────────────────────────────────────

        [TestMethod]
        public void CreateProject_12Months_ComputesEndDateAndDefaults_GenericRedcapSeedsDqFlag()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.CreateProject(new ProjectUpsertRequest
            {
                MaDuAn = "demo_p2",
                TenDuAn = "Dự án thử nghiệm P2",
                ProjectType = ProjectType.GenericRedcap,
                DurationMonths = 12
            }, "admin", 1, "127.0.0.1", FixedNow);

            Assert.IsTrue(res.Success);
            Assert.AreEqual("DEMO_P2", res.Data.MaDuAn);
            Assert.AreEqual(FixedNow.Date, res.Data.StartDate.Value);
            Assert.AreEqual(FixedNow.Date.AddMonths(12), res.Data.EndDate.Value);
            Assert.AreEqual(30, res.Data.GracePeriodDays);
            Assert.IsTrue(res.Data.ReadOnlyOnExpire);
            Assert.IsTrue(res.Data.AutoPauseSyncOnExpire);
            Assert.IsFalse(res.Data.MaskPiiAfterExpiry);
            Assert.AreEqual(UnitMappingMode.None, res.Data.UnitMappingMode);
            Assert.IsTrue(repo.Flags.Any(f => f.MaDuAn == "DEMO_P2" && f.FlagCode == FeatureFlagCode.DataQuality && f.IsEnabled));
            Assert.IsTrue(repo.Audits.Any(a => a.ActionCode == "PROJECT_CREATE" && a.MaDuAn == "DEMO_P2"));
        }

        [TestMethod]
        public void CreateProject_6Months_And_24Months_ComputeExactEndDates()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var r6 = svc.CreateProject(new ProjectUpsertRequest { MaDuAn = "P6M", TenDuAn = "6T", StartDate = new DateTime(2026, 1, 15), DurationMonths = 6 }, "admin", 1, null, FixedNow);
            var r24 = svc.CreateProject(new ProjectUpsertRequest { MaDuAn = "P24M", TenDuAn = "24T", StartDate = new DateTime(2026, 1, 15), DurationMonths = 24 }, "admin", 1, null, FixedNow);

            Assert.IsTrue(r6.Success);
            Assert.AreEqual(new DateTime(2026, 7, 15), r6.Data.EndDate.Value);
            Assert.IsTrue(r24.Success);
            Assert.AreEqual(new DateTime(2028, 1, 15), r24.Data.EndDate.Value);
        }

        [TestMethod]
        public void CreateProject_InvalidCode_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.CreateProject(new ProjectUpsertRequest { MaDuAn = "bad code!", TenDuAn = "X" }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("INVALID_CODE", res.ErrorCode);
        }

        [TestMethod]
        public void CreateProject_EmptyName_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.CreateProject(new ProjectUpsertRequest { MaDuAn = "P_OK", TenDuAn = "  " }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("INVALID_NAME", res.ErrorCode);
        }

        [TestMethod]
        public void CreateProject_DuplicateCode_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "CD45", TenDuAn = "DreamH" });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.CreateProject(new ProjectUpsertRequest { MaDuAn = "cd45", TenDuAn = "Dup" }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("DUPLICATE_PROJECT_CODE", res.ErrorCode);
        }

        [TestMethod]
        public void CreateProject_InvalidGraceDays_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.CreateProject(new ProjectUpsertRequest { MaDuAn = "PG", TenDuAn = "G", GracePeriodDays = 500 }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("INVALID_GRACE_DAYS", res.ErrorCode);
        }

        [TestMethod]
        public void CreateProject_EndBeforeStart_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.CreateProject(new ProjectUpsertRequest
            {
                MaDuAn = "PDATE",
                TenDuAn = "Bad Range",
                StartDate = new DateTime(2026, 6, 1),
                EndDate = new DateTime(2026, 5, 1)
            }, "admin", 1, null, FixedNow);

            Assert.IsFalse(res.Success);
            Assert.AreEqual("INVALID_DATE_RANGE", res.ErrorCode);
        }

        [TestMethod]
        public void CreateProject_InvalidProjectType_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.CreateProject(new ProjectUpsertRequest { MaDuAn = "PT", TenDuAn = "T", ProjectType = "UNKNOWN" }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("INVALID_PROJECT_TYPE", res.ErrorCode);
        }

        [TestMethod]
        public void CreateProject_InvalidUnitMappingMode_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.CreateProject(new ProjectUpsertRequest { MaDuAn = "PU", TenDuAn = "U", UnitMappingMode = "BAD" }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("INVALID_UNIT_MODE", res.ErrorCode);
        }

        [TestMethod]
        public void CreateProject_DreamH_DefaultsUnitMappingModeToDag()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.CreateProject(new ProjectUpsertRequest { MaDuAn = "DR2", TenDuAn = "DreamH 2", ProjectType = ProjectType.DreamH, DurationMonths = 12 }, "admin", 1, null, FixedNow);
            Assert.IsTrue(res.Success);
            Assert.AreEqual(UnitMappingMode.Dag, res.Data.UnitMappingMode);
        }

        // ── UpdateProject tests ─────────────────────────────────────────────────

        [TestMethod]
        public void UpdateProject_ValidRequest_UpdatesFieldsAndLogsAudit()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "CD45", TenDuAn = "Old", ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active, IsActive = true, StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31) });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.UpdateProject(new ProjectUpsertRequest
            {
                MaDuAn = "CD45",
                TenDuAn = "DreamH CD45 Updated",
                GracePeriodDays = 45,
                MaskPiiAfterExpiry = true,
                ThemeColor = "#0ea5e9"
            }, "admin", 1, "10.0.0.1", FixedNow);

            Assert.IsTrue(res.Success);
            Assert.AreEqual("DreamH CD45 Updated", res.Data.TenDuAn);
            Assert.AreEqual(45, res.Data.GracePeriodDays);
            Assert.IsTrue(res.Data.MaskPiiAfterExpiry);
            Assert.AreEqual("#0ea5e9", res.Data.ThemeColor);
            Assert.IsTrue(repo.Audits.Any(a => a.ActionCode == "PROJECT_UPDATE"));
        }

        [TestMethod]
        public void UpdateProject_NotFound_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.UpdateProject(new ProjectUpsertRequest { MaDuAn = "NOPE", TenDuAn = "X" }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("PROJECT_NOT_FOUND", res.ErrorCode);
        }

        // ── ExtendProject tests ─────────────────────────────────────────────────

        [TestMethod]
        public void ExtendProject_ActiveProject_ExtendsFromCurrentEndDate_AndLogsRenewal()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var currentEnd = FixedNow.Date.AddDays(40);
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "CD45", TenDuAn = "CD45", LifecycleStatus = LifecycleStatus.Active, IsActive = true, EndDate = currentEnd, DurationMonths = 12 });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.ExtendProject(new ProjectExtendRequest
            {
                MaDuAn = "CD45",
                AddedMonths = 12,
                DecisionRef = "QD-2026-99",
                Reason = "Gia hạn giai đoạn 2"
            }, "admin", 1, "127.0.0.1", FixedNow);

            Assert.IsTrue(res.Success);
            Assert.AreEqual(currentEnd.AddMonths(12), res.Data.EndDate.Value);
            Assert.AreEqual(24, res.Data.DurationMonths);
            Assert.AreEqual(1, repo.RenewalLogs.Count);
            Assert.AreEqual("QD-2026-99", repo.RenewalLogs[0].DecisionRef);
            Assert.IsTrue(repo.Audits.Any(a => a.ActionCode == "PROJECT_EXTEND"));
        }

        [TestMethod]
        public void ExtendProject_ExpiredArchivedProject_ExtendsFromTodayAndReactivates()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "OLD1", TenDuAn = "Old", LifecycleStatus = LifecycleStatus.Archived, IsActive = false, ArchivedAt = FixedNow.AddDays(-10), EndDate = FixedNow.Date.AddDays(-60) });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.ExtendProject(new ProjectExtendRequest { MaDuAn = "OLD1", AddedMonths = 6, Reason = "Khôi phục" }, "admin", 1, null, FixedNow);

            Assert.IsTrue(res.Success);
            Assert.AreEqual(FixedNow.Date.AddMonths(6), res.Data.EndDate.Value);
            Assert.AreEqual(LifecycleStatus.Active, res.Data.LifecycleStatus);
            Assert.IsTrue(res.Data.IsActive);
            Assert.IsNull(res.Data.ArchivedAt);
        }

        [TestMethod]
        public void ExtendProject_ExplicitNewEndDate_PastOrEqual_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "CD45", TenDuAn = "CD45", EndDate = FixedNow.Date.AddDays(30) });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var resPast = svc.ExtendProject(new ProjectExtendRequest { MaDuAn = "CD45", NewEndDate = FixedNow.Date.AddDays(-1) }, "admin", 1, null, FixedNow);
            var resBeforeOld = svc.ExtendProject(new ProjectExtendRequest { MaDuAn = "CD45", NewEndDate = FixedNow.Date.AddDays(10) }, "admin", 1, null, FixedNow);

            Assert.IsFalse(resPast.Success);
            Assert.IsFalse(resBeforeOld.Success);
        }

        [TestMethod]
        public void ExtendProject_MissingMonthsAndDate_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "CD45", TenDuAn = "CD45" });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.ExtendProject(new ProjectExtendRequest { MaDuAn = "CD45" }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("MISSING_EXTENSION_VALUE", res.ErrorCode);
        }

        // ── ChangeProjectStatus tests ───────────────────────────────────────────

        [TestMethod]
        public void ChangeStatus_SuspendWithoutReason_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "CD45", TenDuAn = "CD45", LifecycleStatus = LifecycleStatus.Active, IsActive = true });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.ChangeProjectStatus(new ProjectStatusChangeRequest { MaDuAn = "CD45", TargetStatus = LifecycleStatus.Suspended }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("REASON_REQUIRED", res.ErrorCode);
        }

        [TestMethod]
        public void ChangeStatus_Archive_SetsInactiveAndArchivedAt_AndReactivateClearsIt()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "P2", TenDuAn = "P2", LifecycleStatus = LifecycleStatus.Active, IsActive = true });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var archived = svc.ChangeProjectStatus(new ProjectStatusChangeRequest { MaDuAn = "P2", TargetStatus = LifecycleStatus.Archived, Reason = "Khóa sổ" }, "admin", 1, null, FixedNow);
            Assert.IsTrue(archived.Success);
            Assert.IsFalse(archived.Data.IsActive);
            Assert.IsNotNull(archived.Data.ArchivedAt);

            var active = svc.ChangeProjectStatus(new ProjectStatusChangeRequest { MaDuAn = "P2", TargetStatus = LifecycleStatus.Active }, "admin", 1, null, FixedNow);
            Assert.IsTrue(active.Success);
            Assert.IsTrue(active.Data.IsActive);
            Assert.IsNull(active.Data.ArchivedAt);
        }

        [TestMethod]
        public void ChangeStatus_InvalidTarget_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "P2", TenDuAn = "P2" });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.ChangeProjectStatus(new ProjectStatusChangeRequest { MaDuAn = "P2", TargetStatus = "DELETED" }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("INVALID_STATUS", res.ErrorCode);
        }

        // ── Feature Flags & Portfolio tests ─────────────────────────────────────

        [TestMethod]
        public void SetFeatureFlag_Valid_UpsertsAndAudits()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "CD45", TenDuAn = "CD45" });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var r1 = svc.SetFeatureFlag(new ProjectFeatureFlagUpdateRequest { MaDuAn = "CD45", FlagCode = "data_quality", IsEnabled = true }, "admin", 1, null, FixedNow);
            var r2 = svc.SetFeatureFlag(new ProjectFeatureFlagUpdateRequest { MaDuAn = "CD45", FlagCode = "DATA_QUALITY", IsEnabled = false }, "admin", 1, null, FixedNow);

            Assert.IsTrue(r1.Success);
            Assert.IsTrue(r2.Success);
            Assert.AreEqual(1, repo.Flags.Count);
            Assert.IsFalse(repo.Flags[0].IsEnabled);
            Assert.AreEqual(2, repo.Audits.Count);
        }

        [TestMethod]
        public void SetFeatureFlag_InvalidCode_Fails()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "CD45", TenDuAn = "CD45" });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var res = svc.SetFeatureFlag(new ProjectFeatureFlagUpdateRequest { MaDuAn = "CD45", FlagCode = "bad-flag!", IsEnabled = true }, "admin", 1, null, FixedNow);
            Assert.IsFalse(res.Success);
            Assert.AreEqual("INVALID_FLAG_CODE", res.ErrorCode);
        }

        [TestMethod]
        public void GetPortfolio_CountsAndOrdersByLifecycleUrgency()
        {
            var repo = new InMemoryProjectMgmtRepo();
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "ARCH", TenDuAn = "Archived", LifecycleStatus = LifecycleStatus.Archived, IsActive = false });
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "ACT", TenDuAn = "Active", LifecycleStatus = LifecycleStatus.Active, IsActive = true, EndDate = FixedNow.AddDays(180) });
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "GRACE", TenDuAn = "Grace", LifecycleStatus = LifecycleStatus.Active, IsActive = true, EndDate = FixedNow.AddDays(-5), GracePeriodDays = 30 });
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "SOON", TenDuAn = "Soon", LifecycleStatus = LifecycleStatus.Active, IsActive = true, EndDate = FixedNow.AddDays(10) });
            repo.Projects.Add(new DuAnV2Dto { MaDuAn = "EXP", TenDuAn = "Expired", LifecycleStatus = LifecycleStatus.Active, IsActive = false, EndDate = FixedNow.AddDays(-60), GracePeriodDays = 30 });
            var svc = new ProjectManagementService(repo, new ProjectValidityService(new StubValidityProjectRepo(repo)));

            var summary = svc.GetPortfolio(true, FixedNow);

            Assert.AreEqual(5, summary.TotalProjects);
            Assert.AreEqual(1, summary.GracePeriodCount);
            Assert.AreEqual(1, summary.ExpiringSoonCount);
            Assert.AreEqual(1, summary.ActiveCount);
            Assert.AreEqual(1, summary.ExpiredCount);
            Assert.AreEqual(1, summary.ArchivedCount);
            Assert.AreEqual("GRACE", summary.Items[0].Project.MaDuAn);
            Assert.AreEqual("SOON", summary.Items[1].Project.MaDuAn);
            Assert.AreEqual("ACT", summary.Items[2].Project.MaDuAn);
            Assert.AreEqual("EXP", summary.Items[3].Project.MaDuAn);
            Assert.AreEqual("ARCH", summary.Items[4].Project.MaDuAn);
        }

        // ── ControlProjectController auth & switcher tests ──────────────────────

        [TestMethod]
        public void Controller_NonAdmin_GetPortfolio_Returns403AdminRequired()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var ctrl = CreateController(repo, new UserLogin { UserID = 10, UserName = "user1", IsAdmin = false });

            var json = ctrl.GetPortfolio() as JsonResult;
            Assert.IsNotNull(json);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.IsTrue(json.Data.ToString().Contains("ADMIN_REQUIRED"));
        }

        [TestMethod]
        public void Controller_NullSession_CreateProject_Returns403()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var ctrl = CreateController(repo, null);

            var json = ctrl.CreateProject(new ProjectUpsertRequest { MaDuAn = "P2", TenDuAn = "P2" }) as JsonResult;
            Assert.IsNotNull(json);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.AreEqual(0, repo.Projects.Count);
        }

        [TestMethod]
        public void Controller_Admin_CreateProject_Succeeds()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var ctrl = CreateController(repo, new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true });

            var json = ctrl.CreateProject(new ProjectUpsertRequest { MaDuAn = "P2", TenDuAn = "P2", DurationMonths = 12 }) as JsonResult;
            Assert.IsNotNull(json);
            Assert.AreEqual(200, ctrl.Response.StatusCode);
            Assert.AreEqual(1, repo.Projects.Count);
        }

        [TestMethod]
        public void Controller_SwitchCurrentProject_Allowed_SetsSession()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var access = new FakeAccessService
            {
                NextAccessResult = new ProjectAccessResult
                {
                    CanAccess = true,
                    CanRead = true,
                    CanWrite = false,
                    MaDuAn = "CD45",
                    Validity = new ProjectValidityResult { EffectiveLifecycleStatus = LifecycleStatus.Expired, IsReadOnly = true }
                }
            };
            var ctrl = CreateController(repo, new UserLogin { UserID = 10, UserName = "u1", IsAdmin = false }, access);

            var json = ctrl.SwitchCurrentProject("CD45") as JsonResult;
            Assert.IsNotNull(json);
            Assert.AreEqual(200, ctrl.Response.StatusCode);
            Assert.AreEqual("CD45", ctrl.SessionStore["CURRENT_PROJECT_CODE"]);
        }

        [TestMethod]
        public void Controller_SwitchCurrentProject_Denied_Returns403AndDoesNotSetSession()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var access = new FakeAccessService
            {
                NextAccessResult = new ProjectAccessResult
                {
                    CanAccess = false,
                    CanRead = false,
                    MaDuAn = "SECRET",
                    DenyReason = "ACCESS_DENIED"
                }
            };
            var ctrl = CreateController(repo, new UserLogin { UserID = 10, UserName = "u1", IsAdmin = false }, access);

            var json = ctrl.SwitchCurrentProject("SECRET") as JsonResult;
            Assert.IsNotNull(json);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.IsFalse(ctrl.SessionStore.ContainsKey("CURRENT_PROJECT_CODE"));
        }

        [TestMethod]
        public void Controller_GetAccessibleProjects_Unauthenticated_Returns401()
        {
            var repo = new InMemoryProjectMgmtRepo();
            var ctrl = CreateController(repo, null);

            var json = ctrl.GetAccessibleProjects() as JsonResult;
            Assert.IsNotNull(json);
            Assert.AreEqual(401, ctrl.Response.StatusCode);
        }
    }
}
