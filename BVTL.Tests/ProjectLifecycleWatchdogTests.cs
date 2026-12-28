using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Controllers;
using WebApp.Services.ScheduleTasks;

namespace BVTL.Tests
{
    [TestClass]
    public class ProjectLifecycleWatchdogTests
    {
        private static readonly DateTime Now = new DateTime(2026, 6, 15, 7, 0, 0);

        private class FakeWatchdogLock : IAppLockHandle
        {
            public bool Acquired { get; set; }
            public bool Disposed { get; private set; }
            public void Dispose() { Disposed = true; }
        }

        private class InMemoryWatchdogRepo : IProjectLifecycleWatchdogRepository
        {
            public List<DuAnV2Dto> Projects { get; } = new List<DuAnV2Dto>();
            public Dictionary<string, string> Settings { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public List<AuditLogDto> Audits { get; } = new List<AuditLogDto>();
            public List<Tuple<string, string, string>> SnapshotHooks { get; } = new List<Tuple<string, string, string>>();
            public List<Tuple<string, string>> StatusUpdates { get; } = new List<Tuple<string, string>>();
            public FakeWatchdogLock Lock { get; } = new FakeWatchdogLock { Acquired = true };
            public string ThrowOnProjectCode { get; set; }

            public IAppLockHandle TryAcquireWatchdogLock(string resource = "DAS_LIFECYCLE_WATCHDOG", int timeoutMs = 0) => Lock;

            public List<DuAnV2Dto> GetAllProjects() => Projects.ToList();

            public void UpdateLifecycleStatus(string maDuAn, string newLifecycleStatus, string updatedBy)
            {
                if (string.Equals(maDuAn, ThrowOnProjectCode, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Simulated DB write failure");
                StatusUpdates.Add(Tuple.Create(maDuAn, newLifecycleStatus));
                var p = Projects.FirstOrDefault(x => x.MaDuAn == maDuAn);
                if (p != null) p.LifecycleStatus = newLifecycleStatus;
            }

            public bool HasExpirySnapshotHook(string maDuAn)
                => SnapshotHooks.Any(x => string.Equals(x.Item1, maDuAn, StringComparison.OrdinalIgnoreCase));

            public void InsertExpirySnapshotHook(string maDuAn, string periodLabel, string createdBy)
                => SnapshotHooks.Add(Tuple.Create(maDuAn, periodLabel, createdBy));

            public string GetSetting(string key)
                => Settings.TryGetValue(key, out var v) ? v : null;

            public void UpsertSetting(string key, string value, string updatedBy)
                => Settings[key] = value;

            public void WriteAuditLog(AuditLogDto audit) => Audits.Add(audit);
        }

        private class FakeGovernanceRepo : ISyncGovernanceRepository
        {
            public List<NotifyConfigRow> NotifyConfigs { get; } = new List<NotifyConfigRow>();
            public string GetSetting(string key) => null;
            public void UpsertSetting(string key, string value, string updatedBy) { }
            public IAppLockHandle TryAcquireAppLock(string resource, int timeoutMs = 0) => new FakeWatchdogLock { Acquired = true };
            public void InsertSyncLog(SyncLogEntry entry) { }
            public List<NotifyConfigRow> GetNotifyConfigs(string maDuAn, string channel)
                => NotifyConfigs.Where(c => c.MaDuAn == maDuAn && c.Channel == channel && c.IsEnabled).ToList();
            public void UpdateNotifyLastSent(IEnumerable<int> ids, DateTime now) { }
            public List<DuAnNotifyCfgDto> GetAllNotifyConfigs(string maDuAn) => new List<DuAnNotifyCfgDto>();
            public void UpsertNotifyConfig(DuAnNotifyCfgDto cfg) { }
            public bool DeleteNotifyConfig(int id) => true;
        }

        private static DuAnV2Dto MakeProject(string code, DateTime? endDate, string status = "Active", int graceDays = 30, bool isActive = true)
        {
            return new DuAnV2Dto
            {
                MaDuAn = code,
                TenDuAn = "Dự án " + code,
                ProjectType = ProjectType.GenericRedcap,
                StartDate = Now.AddMonths(-6),
                EndDate = endDate,
                GracePeriodDays = graceDays,
                LifecycleStatus = status,
                IsActive = isActive,
                ReadOnlyOnExpire = true,
                AutoPauseSyncOnExpire = true
            };
        }

        private static ProjectLifecycleWatchdogService MakeService(InMemoryWatchdogRepo repo, FakeGovernanceRepo govRepo = null)
        {
            var validity = new ProjectValidityService();
            var gov = new SyncGovernanceService(govRepo ?? new FakeGovernanceRepo(), validity);
            return new ProjectLifecycleWatchdogService(repo, validity, gov);
        }

        private class StubWatchdogService : IProjectLifecycleWatchdogService
        {
            public bool WasCalled { get; private set; }
            public Task<LifecycleWatchdogRunResult> RunDailyCheckAsync(DateTime? now = null, string actorUserName = "SYSTEM_WATCHDOG", Func<string, string, Task> sendTelegramAsync = null)
            {
                WasCalled = true;
                return Task.FromResult(new LifecycleWatchdogRunResult { EvaluatedAt = now ?? Now, ProjectsScanned = 2 });
            }
        }

        private class TestableControlProjectController : ControlProjectController
        {
            public UserLogin FakeUser { get; set; }
            public TestableControlProjectController(IProjectLifecycleWatchdogService wd)
                : base(null, null, null, wd) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override string GetClientIpAddress() => "127.0.0.1";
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

        // ======================= TESTS =======================

        [TestMethod]
        public async Task RunDailyCheck_WhenLockBusy_SkipsScanAndDoesNotUpdate()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Lock.Acquired = false;
            repo.Projects.Add(MakeProject("P1", Now.AddDays(5)));
            var svc = MakeService(repo);

            var res = await svc.RunDailyCheckAsync(Now);

            Assert.IsTrue(res.SkippedDueToLock);
            Assert.AreEqual(0, res.ProjectsScanned);
            Assert.AreEqual(0, repo.StatusUpdates.Count);
        }

        [TestMethod]
        public async Task RunDailyCheck_ActiveWith25DaysLeft_TransitionsToExpiringSoonAndSendsT30Once()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("P30", Now.AddDays(25)));
            var sent = new List<Tuple<string, string>>();
            var svc = MakeService(repo);

            var r1 = await svc.RunDailyCheckAsync(Now, "WD", (m, msg) => { sent.Add(Tuple.Create(m, msg)); return Task.CompletedTask; });
            Assert.AreEqual(1, r1.ProjectsScanned);
            Assert.AreEqual(1, r1.StatusesUpdated);
            Assert.AreEqual(LifecycleStatus.ExpiringSoon, repo.Projects[0].LifecycleStatus);
            Assert.AreEqual(1, r1.WarningsSent);
            Assert.AreEqual(1, sent.Count);
            Assert.IsTrue(sent[0].Item2.Contains("T-30"));
            Assert.IsTrue(repo.Audits.Any(a => a.ActionCode == "LIFECYCLE_AUTO_TRANSITION"));
            Assert.IsTrue(repo.Audits.Any(a => a.ActionCode == "LIFECYCLE_EXPIRY_ALERT"));

            // Re-run same day -> deduplicated
            var r2 = await svc.RunDailyCheckAsync(Now, "WD", (m, msg) => { sent.Add(Tuple.Create(m, msg)); return Task.CompletedTask; });
            Assert.AreEqual(0, r2.StatusesUpdated);
            Assert.AreEqual(0, r2.WarningsSent);
            Assert.AreEqual(1, sent.Count);
        }

        [TestMethod]
        public async Task RunDailyCheck_AllWarningMilestones_TriggerInOrder()
        {
            var end = Now.AddDays(60);
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PM", end));
            var sent = new List<string>();
            var svc = MakeService(repo);

            int[] offsets = { 0, 30, 46, 53, 59 }; // days left: 60, 30, 14, 7, 1
            string[] expected = { "T-60", "T-30", "T-14", "T-7", "T-1" };
            for (int i = 0; i < offsets.Length; i++)
            {
                await svc.RunDailyCheckAsync(Now.AddDays(offsets[i]), "WD", (m, msg) => { sent.Add(msg); return Task.CompletedTask; });
                Assert.AreEqual(i + 1, sent.Count);
                Assert.IsTrue(sent[i].Contains(expected[i]), $"Expected {expected[i]} in: {sent[i]}");
            }
        }

        [TestMethod]
        public async Task RunDailyCheck_AfterRenewal_NewEndDateReArmsT30()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PRN", Now.AddDays(20)));
            var sent = new List<string>();
            var svc = MakeService(repo);

            await svc.RunDailyCheckAsync(Now, "WD", (m, msg) => { sent.Add(msg); return Task.CompletedTask; });
            Assert.AreEqual(1, sent.Count);

            // Simulate renewal pushing EndDate out by 1 year; check 20 days before new EndDate
            var newEnd = Now.AddDays(385);
            repo.Projects[0].EndDate = newEnd;
            repo.Projects[0].LifecycleStatus = LifecycleStatus.Active;
            await svc.RunDailyCheckAsync(newEnd.AddDays(-20), "WD", (m, msg) => { sent.Add(msg); return Task.CompletedTask; });
            Assert.AreEqual(2, sent.Count);
        }

        [TestMethod]
        public async Task RunDailyCheck_WhenCooldownActive_SuppressesWithoutMarkingMilestoneSent()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PCD", Now.AddDays(10)));
            var govRepo = new FakeGovernanceRepo();
            govRepo.NotifyConfigs.Add(new NotifyConfigRow
            {
                Id = 1, MaDuAn = "PCD", Channel = "Telegram", TargetRef = "123",
                IsEnabled = true, CooldownMinutes = 60, LastSentAt = Now.AddMinutes(-15)
            });
            var sent = new List<string>();
            var svc = MakeService(repo, govRepo);

            var r1 = await svc.RunDailyCheckAsync(Now, "WD", (m, msg) => { sent.Add(msg); return Task.CompletedTask; });
            Assert.AreEqual(0, r1.WarningsSent);
            Assert.AreEqual(1, r1.WarningsSuppressed);
            Assert.IsNull(repo.GetSetting("WatchdogMilestone_PCD"));
            Assert.AreEqual(0, sent.Count);

            // After cooldown elapsed -> sends cleanly
            var r2 = await svc.RunDailyCheckAsync(Now.AddMinutes(50), "WD", (m, msg) => { sent.Add(msg); return Task.CompletedTask; });
            Assert.AreEqual(1, r2.WarningsSent);
            Assert.AreEqual(1, sent.Count);
            Assert.IsNotNull(repo.GetSetting("WatchdogMilestone_PCD"));
        }

        [TestMethod]
        public async Task RunDailyCheck_GracePeriod_TransitionsAndAlertsGrace()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PGR", Now.AddDays(-5), LifecycleStatus.ExpiringSoon, graceDays: 30));
            var sent = new List<string>();
            var svc = MakeService(repo);

            var res = await svc.RunDailyCheckAsync(Now, "WD", (m, msg) => { sent.Add(msg); return Task.CompletedTask; });
            Assert.AreEqual(LifecycleStatus.GracePeriod, repo.Projects[0].LifecycleStatus);
            Assert.AreEqual(1, res.StatusesUpdated);
            Assert.AreEqual(1, res.WarningsSent);
            Assert.AreEqual(0, res.SnapshotsQueued);
            Assert.IsTrue(sent[0].Contains("GracePeriod"));
        }

        [TestMethod]
        public async Task RunDailyCheck_Expired_TransitionsAlertsAndQueuesSnapshotHookIdempotently()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PEX", Now.AddDays(-40), LifecycleStatus.GracePeriod, graceDays: 30));
            var sent = new List<string>();
            var svc = MakeService(repo);

            var r1 = await svc.RunDailyCheckAsync(Now, "WD", (m, msg) => { sent.Add(msg); return Task.CompletedTask; });
            Assert.AreEqual(LifecycleStatus.Expired, repo.Projects[0].LifecycleStatus);
            Assert.AreEqual(1, r1.StatusesUpdated);
            Assert.AreEqual(1, r1.WarningsSent);
            Assert.AreEqual(1, r1.SnapshotsQueued);
            Assert.AreEqual(1, repo.SnapshotHooks.Count);
            Assert.AreEqual("PEX", repo.SnapshotHooks[0].Item1);
            Assert.IsTrue(repo.Audits.Any(a => a.ActionCode == "LIFECYCLE_EXPIRED_SNAPSHOT_QUEUED"));

            // Second run must NOT duplicate snapshot hook or expired alert
            var r2 = await svc.RunDailyCheckAsync(Now.AddDays(1), "WD", (m, msg) => { sent.Add(msg); return Task.CompletedTask; });
            Assert.AreEqual(0, r2.SnapshotsQueued);
            Assert.AreEqual(0, r2.WarningsSent);
            Assert.AreEqual(1, repo.SnapshotHooks.Count);
        }

        [TestMethod]
        public async Task RunDailyCheck_ArchivedAndDraft_AreSkippedUntouched()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PARC", Now.AddDays(-100), LifecycleStatus.Archived, isActive: false));
            repo.Projects.Add(MakeProject("PDRF", Now.AddDays(5), LifecycleStatus.Draft));
            var svc = MakeService(repo);

            var res = await svc.RunDailyCheckAsync(Now);
            Assert.AreEqual(0, res.ProjectsScanned);
            Assert.AreEqual(0, res.StatusesUpdated);
            Assert.AreEqual(0, res.WarningsSent);
            Assert.AreEqual(0, res.SnapshotsQueued);
        }

        [TestMethod]
        public async Task RunDailyCheck_NoEndDateProject_StaysActiveNoAlert()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("CD45_OPEN", null, LifecycleStatus.Active));
            var svc = MakeService(repo);

            var res = await svc.RunDailyCheckAsync(Now);
            Assert.AreEqual(1, res.ProjectsScanned);
            Assert.AreEqual(0, res.StatusesUpdated);
            Assert.AreEqual(0, res.WarningsSent);
        }

        [TestMethod]
        public async Task RunDailyCheck_OneProjectThrows_OthersStillProcessed()
        {
            var repo = new InMemoryWatchdogRepo { ThrowOnProjectCode = "PBAD" };
            repo.Projects.Add(MakeProject("PBAD", Now.AddDays(10)));
            repo.Projects.Add(MakeProject("PGOOD", Now.AddDays(10)));
            var svc = MakeService(repo);

            var res = await svc.RunDailyCheckAsync(Now);
            Assert.AreEqual(2, res.ProjectsScanned);
            Assert.AreEqual(1, res.Errors.Count);
            Assert.IsTrue(res.Errors[0].StartsWith("PBAD:"));
            Assert.AreEqual(LifecycleStatus.ExpiringSoon, repo.Projects[1].LifecycleStatus);
        }

        [TestMethod]
        public async Task RunDailyCheck_WhenEndDateIsNull_NoNullRefAndNoSnapshot()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PNULL", null, LifecycleStatus.Active));
            var svc = MakeService(repo);
            var res = await svc.RunDailyCheckAsync(Now);
            Assert.AreEqual(0, res.Errors.Count);
            Assert.AreEqual(0, res.SnapshotsQueued);
        }

        [TestMethod]
        public void JobScheduler_LifecycleWatchdogConstants_InReportingGroup()
        {
            Assert.AreEqual("ReportingGroup", JobScheduler.ReportingGroupName);
            Assert.AreEqual("0 0 7 * * ?", JobScheduler.LifecycleWatchdogCron);
        }

        [TestMethod]
        public async Task RunDailyCheck_WithNullTelegramDelegate_StillUpdatesStatusAndSetting()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PNOTG", Now.AddDays(6)));
            var svc = MakeService(repo);

            var res = await svc.RunDailyCheckAsync(Now, "WD", null);
            Assert.AreEqual(LifecycleStatus.ExpiringSoon, repo.Projects[0].LifecycleStatus);
            Assert.AreEqual(1, res.WarningsSent);
            Assert.IsTrue(repo.GetSetting("WatchdogMilestone_PNOTG").EndsWith(":T-7"));
        }

        [TestMethod]
        public async Task RunDailyCheck_TransitionFromExpiringSoonBackToActiveAfterRenewal()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PBACK", Now.AddDays(180), LifecycleStatus.ExpiringSoon));
            var svc = MakeService(repo);

            var res = await svc.RunDailyCheckAsync(Now);
            Assert.AreEqual(LifecycleStatus.Active, repo.Projects[0].LifecycleStatus);
            Assert.AreEqual(1, res.StatusesUpdated);
            Assert.AreEqual(0, res.WarningsSent);
        }

        [TestMethod]
        public async Task RunDailyCheck_DisposesLockHandleAlways()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PLOCK", Now.AddDays(100)));
            var svc = MakeService(repo);

            await svc.RunDailyCheckAsync(Now);
            Assert.IsTrue(repo.Lock.Disposed);
        }

        [TestMethod]
        public async Task RunDailyCheck_GracePeriodDaysZero_SkipsGraceAndExpiresDirectly()
        {
            var repo = new InMemoryWatchdogRepo();
            repo.Projects.Add(MakeProject("PZERO", Now.AddDays(-1), LifecycleStatus.ExpiringSoon, graceDays: 0));
            var svc = MakeService(repo);

            var res = await svc.RunDailyCheckAsync(Now);
            Assert.AreEqual(LifecycleStatus.Expired, repo.Projects[0].LifecycleStatus);
            Assert.AreEqual(1, res.SnapshotsQueued);
        }

        [TestMethod]
        public async Task Controller_RunLifecycleWatchdog_NonAdmin_Returns403AndDoesNotRun()
        {
            var wd = new StubWatchdogService();
            var ctrl = new TestableControlProjectController(wd)
            {
                FakeUser = new UserLogin { UserID = 2, UserName = "user1", IsAdmin = false }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            var action = await ctrl.RunLifecycleWatchdog();
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.IsFalse(wd.WasCalled);
            Assert.IsNotNull(action);
        }

        [TestMethod]
        public async Task Controller_RunLifecycleWatchdog_Admin_RunsAndReturnsSuccess()
        {
            var wd = new StubWatchdogService();
            var ctrl = new TestableControlProjectController(wd)
            {
                FakeUser = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true }
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);

            var action = await ctrl.RunLifecycleWatchdog() as JsonResult;
            Assert.IsNotNull(action);
            Assert.IsTrue(wd.WasCalled);
        }
    }
}
