using Data.InterfaceDA.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Web.Mvc;
using WebApp.Common;

namespace BVTL.Tests
{
    [TestClass]
    public class RequireActiveProjectAttributeTests
    {
        private static readonly DateTime Now = new DateTime(2025, 6, 15, 12, 0, 0);

        // ---- Fake access service ----

        private class FakeProjectAccessService : IProjectAccessService
        {
            public ProjectAccessResult Result { get; set; }
            public List<ProjectAccessResult> AccessibleList { get; set; } = new List<ProjectAccessResult>();

            public ProjectAccessResult CheckAccess(UserLogin user, string maDuAn, DateTime? now = null) { return Result; }
            public List<ProjectAccessResult> GetUserAccessibleProjects(UserLogin user, DateTime? now = null) { return AccessibleList; }
        }

        private static ProjectAccessResult MakeAccess(bool canAccess, bool canRead = true,
            bool canWrite = true, bool canSync = true,
            string lifecycleStatus = "Active", bool isExpired = false)
        {
            return new ProjectAccessResult
            {
                CanAccess = canAccess, MaDuAn = "CD45",
                CanRead = canRead, CanWrite = canWrite, CanSync = canSync,
                Validity = new ProjectValidityResult
                {
                    MaDuAn = "CD45",
                    EffectiveLifecycleStatus = lifecycleStatus,
                    IsExpired = isExpired,
                    CanRead = canRead, CanWrite = canWrite, CanSync = canSync
                }
            };
        }

        // ---- Unauthenticated ----

        [TestMethod]
        public void BuildResult_NotAuthenticated_HtmlRequest_ReturnsRedirect()
        {
            var r = RequireActiveProjectAttribute.BuildResult(
                isAuthenticated: false, isAjax: false,
                access: null, mode: ProjectAccessMode.Read);
            Assert.IsInstanceOfType(r, typeof(RedirectResult));
        }

        [TestMethod]
        public void BuildResult_NotAuthenticated_AjaxRequest_Returns401()
        {
            var r = RequireActiveProjectAttribute.BuildResult(
                isAuthenticated: false, isAjax: true,
                access: null, mode: ProjectAccessMode.Read);
            Assert.IsInstanceOfType(r, typeof(HttpStatusCodeResult));
            var sc = (HttpStatusCodeResult)r;
            Assert.AreEqual(401, sc.StatusCode);
        }

        // ---- Allowed ----

        [TestMethod]
        public void BuildResult_Authenticated_ActiveProject_ReadMode_ReturnsNull()
        {
            var access = MakeAccess(canAccess: true, canRead: true, canWrite: true, canSync: true);
            var r = RequireActiveProjectAttribute.BuildResult(
                isAuthenticated: true, isAjax: false,
                access: access, mode: ProjectAccessMode.Read);
            Assert.IsNull(r, "No block should be returned when access is allowed.");
        }

        [TestMethod]
        public void BuildResult_Authenticated_ActiveProject_WriteMode_ReturnsNull()
        {
            var access = MakeAccess(canAccess: true, canRead: true, canWrite: true, canSync: true);
            var r = RequireActiveProjectAttribute.BuildResult(
                isAuthenticated: true, isAjax: false,
                access: access, mode: ProjectAccessMode.Write);
            Assert.IsNull(r);
        }

        // ---- Blocked Write on Expired — AJAX ----

        [TestMethod]
        public void BuildResult_Authenticated_ExpiredProject_WriteMode_AjaxReturns403WithErrorCode()
        {
            var access = MakeAccess(canAccess: true, canRead: true, canWrite: false, canSync: false,
                lifecycleStatus: LifecycleStatus.Expired, isExpired: true);
            var r = RequireActiveProjectAttribute.BuildResult(
                isAuthenticated: true, isAjax: true,
                access: access, mode: ProjectAccessMode.Write);
            Assert.IsNotNull(r);
            Assert.IsInstanceOfType(r, typeof(HttpStatusCodeWithBodyResult));
            var sc = (HttpStatusCodeWithBodyResult)r;
            Assert.AreEqual(403, sc.StatusCode);
        }

        [TestMethod]
        public void BuildResult_Authenticated_ExpiredProject_WriteMode_HtmlReturnsRedirect()
        {
            var access = MakeAccess(canAccess: true, canRead: true, canWrite: false, canSync: false,
                lifecycleStatus: LifecycleStatus.Expired, isExpired: true);
            var r = RequireActiveProjectAttribute.BuildResult(
                isAuthenticated: true, isAjax: false,
                access: access, mode: ProjectAccessMode.Write);
            Assert.IsNotNull(r);
            Assert.IsInstanceOfType(r, typeof(RedirectResult), "HTML blocked request should redirect to friendly error page.");
        }

        // ---- Error codes ----

        [TestMethod]
        public void GetBlockedErrorCode_Expired_WriteMode_ReturnsProjectExpiredReadOnly()
        {
            var access = MakeAccess(canAccess: true, canRead: true, canWrite: false, canSync: false,
                lifecycleStatus: LifecycleStatus.Expired, isExpired: true);
            var blocked = RequireActiveProjectAttribute.GetBlockedErrorCode(access, ProjectAccessMode.Write);
            Assert.IsNotNull(blocked);
            Assert.AreEqual("PROJECT_EXPIRED_READONLY", blocked.Value.errorCode);
        }

        [TestMethod]
        public void GetBlockedErrorCode_GracePeriod_SyncMode_ReturnsProjectExpiredReadOnly()
        {
            var access = MakeAccess(canAccess: true, canRead: true, canWrite: false, canSync: false,
                lifecycleStatus: LifecycleStatus.GracePeriod, isExpired: false);
            var blocked = RequireActiveProjectAttribute.GetBlockedErrorCode(access, ProjectAccessMode.Sync);
            Assert.IsNotNull(blocked);
            Assert.AreEqual("PROJECT_EXPIRED_READONLY", blocked.Value.errorCode);
        }

        [TestMethod]
        public void GetBlockedErrorCode_AccessDenied_ReturnsProjectAccessDenied()
        {
            var access = MakeAccess(canAccess: false, canRead: false, canWrite: false, canSync: false);
            var blocked = RequireActiveProjectAttribute.GetBlockedErrorCode(access, ProjectAccessMode.Read);
            Assert.IsNotNull(blocked);
            Assert.AreEqual("PROJECT_ACCESS_DENIED", blocked.Value.errorCode);
        }

        [TestMethod]
        public void GetBlockedErrorCode_Suspended_ReadMode_ReturnsProjectAccessDenied()
        {
            var access = MakeAccess(canAccess: false, canRead: false, canWrite: false, canSync: false,
                lifecycleStatus: LifecycleStatus.Suspended);
            var blocked = RequireActiveProjectAttribute.GetBlockedErrorCode(access, ProjectAccessMode.Read);
            Assert.IsNotNull(blocked);
            Assert.AreEqual("PROJECT_ACCESS_DENIED", blocked.Value.errorCode);
        }

        [TestMethod]
        public void GetBlockedErrorCode_AllowedAccess_ReturnsNull()
        {
            var access = MakeAccess(canAccess: true, canRead: true, canWrite: true, canSync: true);
            var blocked = RequireActiveProjectAttribute.GetBlockedErrorCode(access, ProjectAccessMode.Write);
            Assert.IsNull(blocked);
        }
    }
}
