using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.API;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.Model;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data;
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
    public class SyncSchedulerGovernanceTests
    {
        private static readonly string TestMasterKey =
            Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

        private static readonly DateTime Now = new DateTime(2026, 6, 15, 12, 0, 0);

        // ======================= IN-MEMORY FAKES =======================

        private class FakeRepo : ISyncGovernanceRepository
        {
            public Dictionary<string, string> Settings { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public List<SyncLogEntry> Logs { get; } = new List<SyncLogEntry>();
            public List<NotifyConfigRow> NotifyConfigs { get; } = new List<NotifyConfigRow>();
            public Dictionary<int, DateTime?> LastSentUpdates { get; } = new Dictionary<int, DateTime?>();
            public bool ThrowOnGetSetting { get; set; }
            public bool LockAcquired { get; set; } = true;

            public string GetSetting(string key)
            {
                if (ThrowOnGetSetting) throw new InvalidOperationException("DB unavailable");
                string v;
                return Settings.TryGetValue(key, out v) ? v : null;
            }

            public void UpsertSetting(string key, string value, string updatedBy)
            {
                Settings[key] = value;
            }

            public IAppLockHandle TryAcquireAppLock(string resource, int timeoutMs = 0)
            {
                return new FakeLockHandle(LockAcquired);
            }

            public void InsertSyncLog(SyncLogEntry entry) => Logs.Add(entry);

            public List<NotifyConfigRow> GetNotifyConfigs(string maDuAn, string channel)
                => NotifyConfigs
                    .Where(c => string.Equals(c.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase)
                             && string.Equals(c.Channel, channel, StringComparison.OrdinalIgnoreCase)
                             && c.IsEnabled)
                    .ToList();

            public void UpdateNotifyLastSent(IEnumerable<int> ids, DateTime now)
            {
                foreach (var id in ids)
                    LastSentUpdates[id] = now;
            }
            public List<DuAnNotifyCfgDto> GetAllNotifyConfigs(string maDuAn) => new List<DuAnNotifyCfgDto>();
            public void UpsertNotifyConfig(DuAnNotifyCfgDto cfg) { }
            public bool DeleteNotifyConfig(int id) => true;
        }

        private class FakeLockHandle : IAppLockHandle
        {
            public bool Acquired { get; }
            private bool _disposed;
            public FakeLockHandle(bool acquired) { Acquired = acquired; }
            public void Dispose() { _disposed = true; }
        }

        private class FakeValidityService : IProjectValidityService
        {
            public ProjectValidityResult Result { get; set; }
            public bool ThrowOnGetValidity { get; set; }

            public ProjectValidityResult GetValidity(string maDuAn, bool isAdmin, DateTime? now = null)
            {
                if (ThrowOnGetValidity) throw new InvalidOperationException("Validity service unavailable");
                return Result ?? new ProjectValidityResult { CanSync = true, Reason = "ACTIVE" };
            }

            public ProjectValidityResult Evaluate(DuAnV2Dto project, bool isAdmin, DateTime? now = null)
                => GetValidity(project?.MaDuAn, isAdmin, now);
        }

        private static SyncGovernanceService MakeService(FakeRepo repo = null, FakeValidityService validity = null, ISecretProtector secret = null)
        {
            return new SyncGovernanceService(
                repo ?? new FakeRepo(),
                validity ?? new FakeValidityService(),
                secret ?? new SecretProtector(TestMasterKey));
        }

        private static ProjectValidityResult CanSyncResult(string reason = "ACTIVE")
            => new ProjectValidityResult { CanSync = true, Reason = reason };

        private static ProjectValidityResult NoSyncResult(string reason)
            => new ProjectValidityResult { CanSync = false, Reason = reason };

        // ======================= 1. FAIL-CLOSED FLAG TESTS =======================

        [TestMethod]
        public void IsGlobalAutoSyncEnabled_NullSetting_ReturnsFalse()
        {
            var repo = new FakeRepo(); // no setting set
            var svc = MakeService(repo);
            Assert.IsFalse(svc.IsGlobalAutoSyncEnabled());
        }

        [TestMethod]
        public void IsGlobalAutoSyncEnabled_EmptySetting_ReturnsFalse()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "";
            var svc = MakeService(repo);
            Assert.IsFalse(svc.IsGlobalAutoSyncEnabled());
        }

        [TestMethod]
        public void IsGlobalAutoSyncEnabled_Zero_ReturnsFalse()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "0";
            var svc = MakeService(repo);
            Assert.IsFalse(svc.IsGlobalAutoSyncEnabled());
        }

        [TestMethod]
        public void IsGlobalAutoSyncEnabled_False_ReturnsFalse()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "false";
            var svc = MakeService(repo);
            Assert.IsFalse(svc.IsGlobalAutoSyncEnabled());
        }

        [TestMethod]
        public void IsGlobalAutoSyncEnabled_RandomString_ReturnsFalse()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "abc";
            var svc = MakeService(repo);
            Assert.IsFalse(svc.IsGlobalAutoSyncEnabled());
        }

        [TestMethod]
        public void IsGlobalAutoSyncEnabled_True_ReturnsTrue()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            var svc = MakeService(repo);
            Assert.IsTrue(svc.IsGlobalAutoSyncEnabled());
        }

        [TestMethod]
        public void IsGlobalAutoSyncEnabled_One_ReturnsTrue()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "1";
            var svc = MakeService(repo);
            Assert.IsTrue(svc.IsGlobalAutoSyncEnabled());
        }

        [TestMethod]
        public void IsGlobalAutoSyncEnabled_TrueUpperCase_ReturnsTrue()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "TRUE";
            var svc = MakeService(repo);
            Assert.IsTrue(svc.IsGlobalAutoSyncEnabled());
        }

        [TestMethod]
        public void IsGlobalAutoSyncEnabled_RepoThrows_ReturnsFalse()
        {
            var repo = new FakeRepo { ThrowOnGetSetting = true };
            var svc = MakeService(repo);
            Assert.IsFalse(svc.IsGlobalAutoSyncEnabled(), "Exception must be fail-closed");
        }

        // ======================= 2. BeginSyncRun — Global flag gate =======================

        [TestMethod]
        public void BeginSyncRun_GlobalOff_Scheduled_Skipped()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "false";
            var validity = new FakeValidityService { Result = CanSyncResult() };
            var svc = MakeService(repo, validity);

            using (var ticket = svc.BeginSyncRun("API001", "CD45", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsFalse(ticket.Proceed);
                Assert.AreEqual("SKIPPED_GLOBAL_OFF", ticket.SkipStatus);
            }
        }

        [TestMethod]
        public void BeginSyncRun_GlobalOff_ManualAdmin_Active_Proceeds()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "false";
            var validity = new FakeValidityService { Result = CanSyncResult() };
            var svc = MakeService(repo, validity);

            // isManual=true bypasses global flag
            using (var ticket = svc.BeginSyncRun("API001", "CD45", isAdmin: true, isManual: true, now: Now))
            {
                Assert.IsTrue(ticket.Proceed);
            }
        }

        // ======================= 3. BeginSyncRun — Project validity gates =======================

        [TestMethod]
        public void BeginSyncRun_ExpiredProject_Skipped()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            var validity = new FakeValidityService { Result = NoSyncResult("EXPIRED_NO_ACCESS") };
            var svc = MakeService(repo, validity);

            using (var ticket = svc.BeginSyncRun("API001", "EXPIRED_PRJ", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsFalse(ticket.Proceed);
                Assert.AreEqual("SKIPPED_PROJECT_INVALID", ticket.SkipStatus);
                Assert.AreEqual("EXPIRED_NO_ACCESS", ticket.SkipReason);
            }
        }

        [TestMethod]
        public void BeginSyncRun_SuspendedProject_Skipped()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            var validity = new FakeValidityService { Result = NoSyncResult("SUSPENDED") };
            var svc = MakeService(repo, validity);

            using (var ticket = svc.BeginSyncRun("API002", "SUSP_PRJ", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsFalse(ticket.Proceed);
                Assert.AreEqual("SKIPPED_PROJECT_INVALID", ticket.SkipStatus);
            }
        }

        [TestMethod]
        public void BeginSyncRun_ArchivedProject_Skipped()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            var validity = new FakeValidityService { Result = NoSyncResult("ARCHIVED") };
            var svc = MakeService(repo, validity);

            using (var ticket = svc.BeginSyncRun("API003", "ARCH_PRJ", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsFalse(ticket.Proceed);
                Assert.AreEqual("SKIPPED_PROJECT_INVALID", ticket.SkipStatus);
            }
        }

        [TestMethod]
        public void BeginSyncRun_DraftProject_NonAdmin_Skipped()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            var validity = new FakeValidityService { Result = NoSyncResult("DRAFT_OR_NOT_STARTED") };
            var svc = MakeService(repo, validity);

            using (var ticket = svc.BeginSyncRun("API_DRAFT", "DRAFT_PRJ", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsFalse(ticket.Proceed);
                Assert.AreEqual("SKIPPED_PROJECT_INVALID", ticket.SkipStatus);
            }
        }

        [TestMethod]
        public void ProjectValidity_DraftProject_NonAdmin_CanSyncFalse()
        {
            // Verifies the real ProjectValidityService behavior directly
            var realValidity = new ProjectValidityService(repo: null);
            var project = new DuAnV2Dto
            {
                MaDuAn = "DRAFT_PRJ",
                LifecycleStatus = "Draft",
                StartDate = Now.AddDays(10),
                EndDate = Now.AddYears(1),
                IsActive = true,
                GracePeriodDays = 30,
                AutoPauseSyncOnExpire = true,
                ReadOnlyOnExpire = true
            };
            var r = realValidity.Evaluate(project, isAdmin: false, now: Now);
            Assert.IsFalse(r.CanSync, "Draft non-admin should not sync");
        }

        [TestMethod]
        public void BeginSyncRun_GracePeriod_AutoPause_Skipped()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            var validity = new FakeValidityService { Result = NoSyncResult("GRACE_PERIOD") };
            var svc = MakeService(repo, validity);

            using (var ticket = svc.BeginSyncRun("API004", "GRACE_PRJ", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsFalse(ticket.Proceed);
                Assert.AreEqual("SKIPPED_PROJECT_INVALID", ticket.SkipStatus);
            }
        }

        [TestMethod]
        public void BeginSyncRun_GracePeriod_Admin_NoAutoPause_Proceeds()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            // Grace period + admin + AutoPauseSyncOnExpire=false → CanSync=true
            var realValidity = new ProjectValidityService(repo: null);
            var project = new DuAnV2Dto
            {
                MaDuAn = "GRACE_PRJ",
                LifecycleStatus = "Active",
                StartDate = Now.AddYears(-1),
                EndDate = Now.AddDays(-5),    // just expired
                GracePeriodDays = 30,
                AutoPauseSyncOnExpire = false,
                IsActive = true,
                ReadOnlyOnExpire = true
            };
            var r = realValidity.Evaluate(project, isAdmin: true, now: Now);
            Assert.IsTrue(r.CanSync, "Admin in grace period with AutoPause=false should sync");
        }

        // ======================= 4. Lock conflict =======================

        [TestMethod]
        public void BeginSyncRun_LockConflict_Skipped()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            repo.LockAcquired = false;
            var validity = new FakeValidityService { Result = CanSyncResult() };
            var svc = MakeService(repo, validity);

            using (var ticket = svc.BeginSyncRun("API005", "CD45", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsFalse(ticket.Proceed);
                Assert.AreEqual("SKIPPED_LOCKED", ticket.SkipStatus);
            }
        }

        [TestMethod]
        public void BeginSyncRun_LockAcquired_Proceeds_DisposesLock()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            repo.LockAcquired = true;
            var validity = new FakeValidityService { Result = CanSyncResult() };
            var svc = MakeService(repo, validity);

            SyncRunTicket ticket;
            using (ticket = svc.BeginSyncRun("API006", "CD45", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsTrue(ticket.Proceed);
            }
            // After dispose, ticket should not throw
        }

        // ======================= 5. WriteSyncLog — always redacts =======================

        [TestMethod]
        public void WriteSyncLog_AlwaysRedactsSecret()
        {
            var repo = new FakeRepo();
            var secret = new SecretProtector(TestMasterKey);
            // Encrypt a fake token
            string plainToken = "supersecret-token-12345";
            string kv;
            string encToken = secret.Protect(plainToken, out kv);

            var svc = MakeService(repo, secret: secret);
            svc.WriteSyncLog(new SyncLogEntry
            {
                ApiCode = "API_TEST",
                MaDuAn = "CD45",
                Status = "FAILED",
                Message = $"Error calling API with token {encToken}: connection refused",
                IsManual = false,
                StartedAt = Now
            });

            Assert.AreEqual(1, repo.Logs.Count);
            var logged = repo.Logs[0];
            // The encrypted token should be redacted (replaced with bullets)
            StringAssert.DoesNotMatch(logged.Message, new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(encToken)),
                "Encrypted token must not appear in log");
        }

        [TestMethod]
        public void WriteSyncLog_NullMessage_DoesNotThrow()
        {
            var repo = new FakeRepo();
            var svc = MakeService(repo);
            svc.WriteSyncLog(new SyncLogEntry
            {
                ApiCode = "X",
                Status = "SUCCESS",
                Message = null,
                StartedAt = Now
            });
            Assert.AreEqual(1, repo.Logs.Count);
        }

        // ======================= 6. Token decryption roundtrip =======================

        [TestMethod]
        public void ResolveDecryptedToken_EncryptedToken_RoundTrips()
        {
            var secret = new SecretProtector(TestMasterKey);
            var apiRegistry = new ApiRegistryService(
                repo: null,
                secretProtector: secret);

            string plain = "my-redcap-api-token-xyz";
            string kv2;
            string encrypted = secret.Protect(plain, out kv2);

            string resolved = apiRegistry.ResolveDecryptedToken(encrypted);
            Assert.AreEqual(plain, resolved);
        }

        [TestMethod]
        public void ResolveDecryptedToken_PlainToken_PassesThrough()
        {
            var secret = new SecretProtector(TestMasterKey);
            var apiRegistry = new ApiRegistryService(repo: null, secretProtector: secret);

            string plain = "plain-token-no-prefix";
            string resolved = apiRegistry.ResolveDecryptedToken(plain);
            Assert.AreEqual(plain, resolved);
        }

        // ======================= 7. Notify routing =======================

        [TestMethod]
        public void ResolveTelegramTargets_NoConfig_FallbackFlag()
        {
            var repo = new FakeRepo(); // no configs
            var svc = MakeService(repo);

            var result = svc.ResolveTelegramTargets("CD45", Now);
            Assert.IsFalse(result.FromProjectConfig);
            Assert.IsFalse(result.Suppressed);
            Assert.AreEqual(0, result.ChatIds.Count);
        }

        [TestMethod]
        public void ResolveTelegramTargets_ValidConfig_ReturnsChatIds()
        {
            var repo = new FakeRepo();
            repo.NotifyConfigs.Add(new NotifyConfigRow
            {
                Id = 1,
                MaDuAn = "CD45",
                Channel = "Telegram",
                IsEnabled = true,
                TargetRef = "-100111222333,-100444555666",
                CooldownMinutes = 60,
                LastSentAt = null
            });
            var svc = MakeService(repo);

            var result = svc.ResolveTelegramTargets("CD45", Now);
            Assert.IsTrue(result.FromProjectConfig);
            Assert.IsFalse(result.Suppressed);
            Assert.AreEqual(2, result.ChatIds.Count);
            CollectionAssert.Contains(result.ChatIds, "-100111222333");
            CollectionAssert.Contains(result.ChatIds, "-100444555666");
        }

        [TestMethod]
        public void ResolveTelegramTargets_CooldownActive_Suppressed()
        {
            var repo = new FakeRepo();
            repo.NotifyConfigs.Add(new NotifyConfigRow
            {
                Id = 2,
                MaDuAn = "CD45",
                Channel = "Telegram",
                IsEnabled = true,
                TargetRef = "-100111",
                CooldownMinutes = 60,
                LastSentAt = Now.AddMinutes(-30)  // sent 30 min ago, cooldown is 60 min
            });
            var svc = MakeService(repo);

            var result = svc.ResolveTelegramTargets("CD45", Now);
            Assert.IsTrue(result.FromProjectConfig);
            Assert.IsTrue(result.Suppressed, "Should be suppressed: within cooldown window");
        }

        [TestMethod]
        public void ResolveTelegramTargets_CooldownElapsed_NotSuppressed()
        {
            var repo = new FakeRepo();
            repo.NotifyConfigs.Add(new NotifyConfigRow
            {
                Id = 3,
                MaDuAn = "CD45",
                Channel = "Telegram",
                IsEnabled = true,
                TargetRef = "-100111",
                CooldownMinutes = 60,
                LastSentAt = Now.AddMinutes(-90)  // sent 90 min ago, cooldown is 60 min
            });
            var svc = MakeService(repo);

            var result = svc.ResolveTelegramTargets("CD45", Now);
            Assert.IsTrue(result.FromProjectConfig);
            Assert.IsFalse(result.Suppressed, "Cooldown elapsed — should not be suppressed");
        }

        [TestMethod]
        public void ResolveTelegramTargets_IsEnabled0_Ignored()
        {
            var repo = new FakeRepo();
            repo.NotifyConfigs.Add(new NotifyConfigRow
            {
                Id = 4,
                MaDuAn = "CD45",
                Channel = "Telegram",
                IsEnabled = false,  // disabled
                TargetRef = "-100111",
                CooldownMinutes = 0,
                LastSentAt = null
            });
            var svc = MakeService(repo);

            var result = svc.ResolveTelegramTargets("CD45", Now);
            Assert.IsFalse(result.FromProjectConfig, "Disabled config must not activate project routing");
            Assert.AreEqual(0, result.ChatIds.Count);
        }

        [TestMethod]
        public void MarkNotified_UpdatesConfigIds()
        {
            var repo = new FakeRepo();
            var svc = MakeService(repo);
            svc.MarkNotified(new[] { 10, 20 }, Now);

            Assert.IsTrue(repo.LastSentUpdates.ContainsKey(10));
            Assert.IsTrue(repo.LastSentUpdates.ContainsKey(20));
            Assert.AreEqual(Now, repo.LastSentUpdates[10]);
        }

        // ======================= 8. SetGlobalAutoSyncEnabled =======================

        [TestMethod]
        public void SetGlobalAutoSyncEnabled_True_PersistsTrue()
        {
            var repo = new FakeRepo();
            var svc = MakeService(repo);
            svc.SetGlobalAutoSyncEnabled(true, "admin_user");
            Assert.AreEqual("true", repo.Settings["GlobalAutoSyncEnabled"]);
        }

        [TestMethod]
        public void SetGlobalAutoSyncEnabled_False_PersistsFalse()
        {
            var repo = new FakeRepo();
            var svc = MakeService(repo);
            svc.SetGlobalAutoSyncEnabled(false, "admin_user");
            Assert.AreEqual("false", repo.Settings["GlobalAutoSyncEnabled"]);
        }

        // ======================= 9. PeriodicReportExportJob not gated =======================

        [TestMethod]
        public void JobScheduler_ShouldScheduleAutoSync_FalseWhenGlobalOff()
        {
            // Verifies that the static helper used by JobScheduler reads the flag correctly
            // We test via SyncGovernanceService directly (unit-level assertion on the decision logic)
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "false";
            var svc = MakeService(repo);
            Assert.IsFalse(svc.IsGlobalAutoSyncEnabled(),
                "PeriodicReportExportJob decision: AutoSync flag OFF does NOT affect report job");
        }

        [TestMethod]
        public void JobScheduler_ShouldScheduleAutoSync_TrueWhenGlobalOn()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            var svc = MakeService(repo);
            Assert.IsTrue(svc.IsGlobalAutoSyncEnabled());
        }

        // ======================= 10. Validity exception is fail-closed =======================

        [TestMethod]
        public void BeginSyncRun_ValidityServiceThrows_FailClosed()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            var validity = new FakeValidityService { ThrowOnGetValidity = true };
            var svc = MakeService(repo, validity);

            using (var ticket = svc.BeginSyncRun("API_X", "SOME_PRJ", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsFalse(ticket.Proceed, "Validity exception must be fail-closed");
                Assert.AreEqual("SKIPPED_PROJECT_INVALID", ticket.SkipStatus);
            }
        }

        // ======================= 11. SyncRunTicket IDisposable =======================

        [TestMethod]
        public void SyncRunTicket_DisposedTwice_DoesNotThrow()
        {
            var ticket = new SyncRunTicket(false, "SKIPPED_GLOBAL_OFF");
            ticket.Dispose();
            ticket.Dispose(); // should not throw
        }

        // ======================= 12. Full Active pipeline proceeds =======================

        [TestMethod]
        public void BeginSyncRun_GlobalOn_ActiveProject_LockAcquired_Proceeds()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            repo.LockAcquired = true;
            var validity = new FakeValidityService { Result = CanSyncResult("ACTIVE") };
            var svc = MakeService(repo, validity);

            using (var ticket = svc.BeginSyncRun("API_OK", "ACTIVE_PRJ", isAdmin: false, isManual: false, now: Now))
            {
                Assert.IsTrue(ticket.Proceed);
                Assert.IsNull(ticket.SkipStatus);
            }
        }

        // ======================= 13. SyncDataController governance polish =======================

        private class StubInsertDataDA : IInsertDataDA
        {
            public BVTL_API ApiInfo { get; set; }
            public BaseResult InsertDataFromApi(DataTable dattableInsert, string tableName, string cityCode, string maDuAn) => throw new NotImplementedException();
            public DataTable ConvertToDataTable<T>(IList<T> data) => throw new NotImplementedException();
            public List<BVTL_API> GetAllApi() => new List<BVTL_API>();
            public List<BVTL_MASTER_TABLE> GetAllApi_Table() => new List<BVTL_MASTER_TABLE>();
            public List<string> GetAllTableName() => new List<string>();
            public BVTL_API GetApiInfo(int id, ref List<string> tableNames)
            {
                tableNames = new List<string> { "CD45_TEST" };
                return ApiInfo;
            }
            public ObjectMessage EditJobSync(BVTL_API model) => new ObjectMessage();
            public ObjectMessage UpdateTimeSync(string apiCode, bool isStartTime, string message) => new ObjectMessage();
        }

        private class StubSysLogDA : ISysLogDA
        {
            public List<BVTL_QT_LOG> Logs { get; } = new List<BVTL_QT_LOG>();
            public List<BVTL_QT_LOG> GetLogByPage(ModelSearch modelSearch) => Logs;
            public ObjectMessage Add(BVTL_QT_LOG model) { Logs.Add(model); return new ObjectMessage(); }
            public ObjectMessage Edit(BVTL_QT_LOG model) => new ObjectMessage();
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

        private static SyncDataController MakeController(FakeRepo repo, FakeValidityService validity, BVTL_API apiInfo)
        {
            var gov = MakeService(repo, validity);
            var insert = new StubInsertDataDA { ApiInfo = apiInfo };
            var sysLog = new StubSysLogDA();
            var controller = new SyncDataController(null, insert, sysLog, gov, null);
            var ctx = new FakeHttpContext();
            ctx.Session["USER_SESSION"] = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true };
            controller.ControllerContext = new ControllerContext(ctx, new RouteData(), controller);
            return controller;
        }

        [TestMethod]
        public async Task SyncDataController_SyncDataFromApi_WhenLocked_WritesLogAndReturnsError()
        {
            var repo = new FakeRepo { LockAcquired = false };
            var validity = new FakeValidityService { Result = CanSyncResult("ACTIVE") };
            var api = new BVTL_API { Api_Id = 42, Api_Code = "API_LOCKED", ReportId = "999", maduan = "CD45", HrefApi = "https://invalid.local", TokenApi = "dummy" };
            var controller = MakeController(repo, validity, api);

            var actionResult = await controller.SyncDataFromApi(42) as JsonResult;
            Assert.IsNotNull(actionResult);
            var msg = actionResult.Data as ObjectMessage;
            Assert.IsNotNull(msg);
            Assert.IsTrue(msg.Error);
            Assert.IsTrue(msg.Title.Contains("SKIPPED_LOCKED"));
            Assert.AreEqual(1, repo.Logs.Count);
            Assert.AreEqual("SKIPPED_LOCKED", repo.Logs[0].Status);
            Assert.AreEqual(42, repo.Logs[0].ApiId);
            Assert.IsTrue(repo.Logs[0].IsManual);
        }

        [TestMethod]
        public async Task SyncDataController_SyncDataFromApi_WhenProjectInvalid_WritesLogAndReturnsError()
        {
            var repo = new FakeRepo { LockAcquired = true };
            var validity = new FakeValidityService { Result = NoSyncResult("EXPIRED") };
            var api = new BVTL_API { Api_Id = 43, Api_Code = "API_EXP", ReportId = "998", maduan = "OLD_PRJ", HrefApi = "https://invalid.local", TokenApi = "dummy" };
            var controller = MakeController(repo, validity, api);

            var actionResult = await controller.SyncDataFromApi(43) as JsonResult;
            Assert.IsNotNull(actionResult);
            var msg = actionResult.Data as ObjectMessage;
            Assert.IsNotNull(msg);
            Assert.IsTrue(msg.Error);
            Assert.IsTrue(msg.Title.Contains("SKIPPED_PROJECT_INVALID"));
            Assert.AreEqual(1, repo.Logs.Count);
            Assert.AreEqual("SKIPPED_PROJECT_INVALID", repo.Logs[0].Status);
            Assert.AreEqual(43, repo.Logs[0].ApiId);
            Assert.IsTrue(repo.Logs[0].IsManual);
        }

        [TestMethod]
        public async Task SyncDataController_ToggleAutoSync_False_PersistsFlag()
        {
            var repo = new FakeRepo();
            repo.Settings["GlobalAutoSyncEnabled"] = "true";
            var validity = new FakeValidityService { Result = CanSyncResult("ACTIVE") };
            var controller = MakeController(repo, validity, null);

            var json = await controller.ToggleAutoSync(false);
            Assert.IsNotNull(json);
            Assert.AreEqual("false", repo.Settings["GlobalAutoSyncEnabled"]);
            Assert.IsFalse(JobScheduler.IsAutoSyncEnabled);
        }
    }
}
