using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace BVTL.Tests
{
    [TestClass]
    public class ProjectValidityServiceTests
    {
        // Fixed "now" to make all tests deterministic
        private static readonly DateTime Now = new DateTime(2025, 6, 15, 12, 0, 0);

        private static ProjectValidityService MakeService()
        {
            return new ProjectValidityService(repo: null); // repo not used by Evaluate()
        }

        private static DuAnV2Dto ActiveProject(string maDuAn = "CD45",
            DateTime? start = null, DateTime? end = null,
            int graceDays = 30,
            bool autoPauseSync = true, bool readOnlyOnExpire = true,
            DateTime? archiveUntil = null, bool maskPii = false,
            string status = "Active", bool isActive = true)
        {
            return new DuAnV2Dto
            {
                MaDuAn = maDuAn,
                TenDuAn = "Test Project",
                IsActive = isActive,
                LifecycleStatus = status,
                StartDate = start ?? Now.AddYears(-1),
                EndDate = end,
                GracePeriodDays = graceDays,
                AutoPauseSyncOnExpire = autoPauseSync,
                ReadOnlyOnExpire = readOnlyOnExpire,
                ArchiveAccessUntil = archiveUntil,
                MaskPiiAfterExpiry = maskPii
            };
        }

        // ---- P0: Fail-closed on null ----

        [TestMethod]
        public void Evaluate_ProjectNull_DenyAll()
        {
            var svc = MakeService();
            var r = svc.Evaluate(null, isAdmin: false, now: Now);
            Assert.IsFalse(r.CanRead);
            Assert.IsFalse(r.CanWrite);
            Assert.IsFalse(r.CanSync);
            Assert.AreEqual("PROJECT_NOT_FOUND", r.Reason);
        }

        // ---- P1: Active states ----

        [TestMethod]
        public void Evaluate_ActiveProject_AllPermissions()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(60));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Active, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.CanRead);
            Assert.IsTrue(r.CanWrite);
            Assert.IsTrue(r.CanSync);
            Assert.IsFalse(r.IsExpired);
        }

        [TestMethod]
        public void Evaluate_ExpiringSoon_28DaysLeft()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(28));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.ExpiringSoon, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.CanRead);
            Assert.IsTrue(r.CanWrite);
            Assert.AreEqual(28, r.DaysUntilExpiry);
            Assert.AreEqual(30, r.WarningMilestone);
        }

        [TestMethod]
        public void Evaluate_Active_ExactlyAtEndDate_StillActive()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now); // now == EndDate → still Active
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreNotEqual(LifecycleStatus.GracePeriod, r.EffectiveLifecycleStatus);
            Assert.AreNotEqual(LifecycleStatus.Expired, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.CanRead);
        }

        [TestMethod]
        public void Evaluate_WarningMilestone_60Days()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(60));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(60, r.WarningMilestone);
        }

        [TestMethod]
        public void Evaluate_WarningMilestone_7Days()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(7));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(7, r.WarningMilestone);
            Assert.AreEqual(LifecycleStatus.ExpiringSoon, r.EffectiveLifecycleStatus);
        }

        [TestMethod]
        public void Evaluate_EndDateNull_TreatedAsActive()
        {
            var svc = MakeService();
            var p = ActiveProject(end: null);
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Active, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.CanRead);
            Assert.IsTrue(r.CanWrite);
            Assert.IsTrue(r.CanSync);
        }

        // ---- P1: GracePeriod ----

        [TestMethod]
        public void Evaluate_GracePeriod_NonAdmin_CanReadNotWrite()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-10), graceDays: 30);
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.GracePeriod, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.CanRead);
            Assert.IsFalse(r.CanWrite);
            Assert.IsFalse(r.CanSync);
            Assert.IsTrue(r.IsReadOnly);
        }

        [TestMethod]
        public void Evaluate_GracePeriod_Admin_CanWrite()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-10), graceDays: 30);
            var r = svc.Evaluate(p, isAdmin: true, now: Now);
            Assert.AreEqual(LifecycleStatus.GracePeriod, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.CanRead);
            Assert.IsTrue(r.CanWrite);
        }

        [TestMethod]
        public void Evaluate_GracePeriod_AutoPauseSyncTrue_AdminCannotSync()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-10), graceDays: 30, autoPauseSync: true);
            var r = svc.Evaluate(p, isAdmin: true, now: Now);
            Assert.IsFalse(r.CanSync, "AutoPauseSyncOnExpire=true should block sync even for admin in grace period.");
        }

        [TestMethod]
        public void Evaluate_GracePeriod_AutoPauseSyncFalse_AdminCanSync()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-10), graceDays: 30, autoPauseSync: false);
            var r = svc.Evaluate(p, isAdmin: true, now: Now);
            Assert.IsTrue(r.CanSync);
        }

        [TestMethod]
        public void Evaluate_GracePeriod_ExactlyAtGraceEnd_StillGrace()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-30), graceDays: 30); // graceEnd == Now
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.GracePeriod, r.EffectiveLifecycleStatus);
        }

        [TestMethod]
        public void Evaluate_GracePeriodDaysZero_SkipsGrace_GoesToExpired()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-1), graceDays: 0);
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Expired, r.EffectiveLifecycleStatus);
        }

        // ---- P1: Expired (Mode A) ----

        [TestMethod]
        public void Evaluate_Expired_NonAdmin_ReadOnlyOnExpireTrue_CanRead()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-40), graceDays: 30, readOnlyOnExpire: true);
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Expired, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.IsExpired);
            Assert.IsTrue(r.CanRead);
            Assert.IsFalse(r.CanWrite);
            Assert.IsFalse(r.CanSync);
            Assert.IsTrue(r.IsReadOnly);
        }

        [TestMethod]
        public void Evaluate_Expired_NonAdmin_ReadOnlyOnExpireFalse_CannotRead()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-40), graceDays: 30, readOnlyOnExpire: false);
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.IsFalse(r.CanRead);
        }

        [TestMethod]
        public void Evaluate_Expired_NonAdmin_ArchiveAccessUntilExpired_CannotRead()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-40), graceDays: 30,
                readOnlyOnExpire: true, archiveUntil: Now.AddDays(-5));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.IsFalse(r.CanRead, "ArchiveAccessUntil already passed → no read access.");
        }

        [TestMethod]
        public void Evaluate_Expired_NonAdmin_ArchiveAccessUntilFuture_CanRead()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-40), graceDays: 30,
                readOnlyOnExpire: true, archiveUntil: Now.AddDays(10));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.IsTrue(r.CanRead);
        }

        [TestMethod]
        public void Evaluate_Expired_MaskPiiAfterExpiry_ShouldMaskPii()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-40), graceDays: 30, maskPii: true);
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.IsTrue(r.ShouldMaskPii);
        }

        [TestMethod]
        public void Evaluate_Expired_Admin_CanReadAndWrite_NotSync()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-40), graceDays: 30);
            var r = svc.Evaluate(p, isAdmin: true, now: Now);
            Assert.IsTrue(r.IsExpired);
            Assert.IsTrue(r.CanRead);
            Assert.IsTrue(r.CanWrite);
            Assert.IsFalse(r.CanSync, "Admin cannot sync on expired project.");
        }

        // ---- P1: Suspended / Archived / Draft ----

        [TestMethod]
        public void Evaluate_Suspended_NonAdmin_DenyAll()
        {
            var svc = MakeService();
            var p = ActiveProject(status: LifecycleStatus.Suspended, end: Now.AddDays(100));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Suspended, r.EffectiveLifecycleStatus);
            Assert.IsFalse(r.CanRead);
            Assert.IsFalse(r.CanWrite);
            Assert.IsFalse(r.CanSync);
        }

        [TestMethod]
        public void Evaluate_IsActiveFalse_TreatedAsSuspended()
        {
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(100), isActive: false);
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Suspended, r.EffectiveLifecycleStatus);
            Assert.IsFalse(r.CanRead);
        }

        [TestMethod]
        public void Evaluate_IsActiveFalse_ExpiredDates_TreatedAsExpiredModeA()
        {
            // P1 regression: auto-deactivated (IsActive=false) after expiry must yield Expired Mode A,
            // not a full deny from the Suspended branch.
            var svc = MakeService();
            var p = ActiveProject(end: Now.AddDays(-40), graceDays: 30,
                readOnlyOnExpire: true, isActive: false);
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Expired, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.IsExpired);
            Assert.IsTrue(r.CanRead, "ReadOnlyOnExpire=true must allow read even when IsActive=false.");
            Assert.IsFalse(r.CanWrite);
            Assert.IsFalse(r.CanSync);
        }

        [TestMethod]
        public void Evaluate_Suspended_Admin_CanManage()
        {
            var svc = MakeService();
            var p = ActiveProject(status: LifecycleStatus.Suspended, end: Now.AddDays(100));
            var r = svc.Evaluate(p, isAdmin: true, now: Now);
            Assert.IsTrue(r.CanRead);
            Assert.IsTrue(r.CanWrite);
        }

        [TestMethod]
        public void Evaluate_Archived_NonAdmin_ArchiveUntilFuture_CanRead()
        {
            var svc = MakeService();
            var p = ActiveProject(status: LifecycleStatus.Archived, end: Now.AddDays(-100),
                archiveUntil: Now.AddDays(30));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Archived, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.CanRead);
            Assert.IsFalse(r.CanWrite);
        }

        [TestMethod]
        public void Evaluate_Archived_NonAdmin_ArchiveUntilPast_CannotRead()
        {
            var svc = MakeService();
            var p = ActiveProject(status: LifecycleStatus.Archived, end: Now.AddDays(-100),
                archiveUntil: Now.AddDays(-5));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.IsFalse(r.CanRead);
        }

        [TestMethod]
        public void Evaluate_Draft_NonAdmin_CanReadNotWriteSync()
        {
            var svc = MakeService();
            var p = ActiveProject(status: LifecycleStatus.Draft, start: Now.AddDays(10), end: Now.AddDays(100));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Draft, r.EffectiveLifecycleStatus);
            Assert.IsTrue(r.CanRead);
            Assert.IsFalse(r.CanWrite);
            Assert.IsFalse(r.CanSync);
        }

        [TestMethod]
        public void Evaluate_NotStartedYet_TreatedAsDraft()
        {
            var svc = MakeService();
            var p = ActiveProject(start: Now.AddDays(5), end: Now.AddDays(100));
            var r = svc.Evaluate(p, isAdmin: false, now: Now);
            Assert.AreEqual(LifecycleStatus.Draft, r.EffectiveLifecycleStatus);
        }
    }
}
