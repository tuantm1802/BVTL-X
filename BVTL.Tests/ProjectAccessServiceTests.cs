using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace BVTL.Tests
{
    [TestClass]
    public class ProjectAccessServiceTests
    {
        private static readonly DateTime Now = new DateTime(2025, 6, 15, 12, 0, 0);

        // ---- Fake repository ----

        private class FakeRepo : IProjectRepository
        {
            public Dictionary<string, DuAnV2Dto> Projects { get; } = new Dictionary<string, DuAnV2Dto>(StringComparer.OrdinalIgnoreCase);
            public List<NguoiDungDuAnDto> Assignments { get; set; } = new List<NguoiDungDuAnDto>(); // empty = table exists, no records
            public string CsvCodes { get; set; } = string.Empty;

            // null means table does not exist (CSV fallback signal)
            public bool TableMissing { get; set; } = false;

            public DuAnV2Dto GetProjectByCode(string maDuAn)
            {
                DuAnV2Dto dto;
                return Projects.TryGetValue(maDuAn, out dto) ? dto : null;
            }

            public List<DuAnV2Dto> GetAllProjects()
            {
                return new List<DuAnV2Dto>(Projects.Values);
            }

            public List<NguoiDungDuAnDto> GetUserAssignments(long userId)
            {
                return TableMissing ? null : Assignments;
            }

            public string GetUserCsvProjectCodes(long userId) { return CsvCodes; }
        }

        private static DuAnV2Dto ActiveProject(string maDuAn, DateTime? end = null)
        {
            return new DuAnV2Dto
            {
                MaDuAn = maDuAn, TenDuAn = "T", IsActive = true,
                LifecycleStatus = LifecycleStatus.Active,
                StartDate = Now.AddYears(-1),
                EndDate = end ?? Now.AddYears(1),
                GracePeriodDays = 30, ReadOnlyOnExpire = true,
                AutoPauseSyncOnExpire = true
            };
        }

        private static UserLogin MakeUser(long id = 1, bool isAdmin = false, string groupId = null)
        {
            return new UserLogin { UserID = id, IsAdmin = isAdmin, GroupId = groupId };
        }

        // ---- Admin tests ----

        [TestMethod]
        public void CheckAccess_Admin_AlwaysCanAccess()
        {
            var repo = new FakeRepo();
            repo.Projects["CD45"] = ActiveProject("CD45");
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(isAdmin: true), "CD45", Now);
            Assert.IsTrue(r.CanAccess);
            Assert.AreEqual(AccessSource.Admin, r.AccessSource);
        }

        [TestMethod]
        public void CheckAccess_Admin_ExpiredProject_CanAccessWithValidity()
        {
            var repo = new FakeRepo();
            var p = ActiveProject("CD45", end: Now.AddDays(-40));
            p.GracePeriodDays = 30;
            repo.Projects["CD45"] = p;
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(isAdmin: true), "CD45", Now);
            Assert.IsTrue(r.CanAccess);
            Assert.IsTrue(r.Validity.IsExpired);
        }

        [TestMethod]
        public void CheckAccess_Admin_GroupIdUsedAsEffectiveRole()
        {
            var repo = new FakeRepo();
            repo.Projects["CD45"] = ActiveProject("CD45");
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(isAdmin: true, groupId: "SuperAdmin"), "CD45", Now);
            Assert.AreEqual("SuperAdmin", r.EffectiveRoleId);
        }

        // ---- Assignment table tests ----

        [TestMethod]
        public void CheckAccess_NonAdmin_ValidAssignment_CanAccess()
        {
            var repo = new FakeRepo();
            repo.Projects["CD45"] = ActiveProject("CD45");
            repo.Assignments = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 1, MaDuAn = "CD45", RoleId = "Member", IsActive = true }
            };
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsTrue(r.CanAccess);
            Assert.AreEqual(AccessSource.AssignmentTable, r.AccessSource);
            Assert.AreEqual("Member", r.EffectiveRoleId);
        }

        [TestMethod]
        public void CheckAccess_NonAdmin_NoMatchingAssignment_Deny()
        {
            var repo = new FakeRepo();
            repo.Projects["CD45"] = ActiveProject("CD45");
            repo.Assignments = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto { NguoiDungId = 1, MaDuAn = "OTHER_PROJECT", RoleId = "Member", IsActive = true }
            };
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsFalse(r.CanAccess);
            Assert.AreEqual("PROJECT_ACCESS_DENIED", r.DenyReason);
        }

        [TestMethod]
        public void CheckAccess_NonAdmin_AssignmentExpiredValidTo_Deny()
        {
            var repo = new FakeRepo();
            repo.Projects["CD45"] = ActiveProject("CD45");
            repo.Assignments = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto
                {
                    NguoiDungId = 1, MaDuAn = "CD45", RoleId = "Member", IsActive = true,
                    ValidTo = Now.AddDays(-5) // expired ValidTo
                }
            };
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsFalse(r.CanAccess);
        }

        [TestMethod]
        public void CheckAccess_NonAdmin_AssignmentFutureValidFrom_Deny()
        {
            var repo = new FakeRepo();
            repo.Projects["CD45"] = ActiveProject("CD45");
            repo.Assignments = new List<NguoiDungDuAnDto>
            {
                new NguoiDungDuAnDto
                {
                    NguoiDungId = 1, MaDuAn = "CD45", RoleId = "Member", IsActive = true,
                    ValidFrom = Now.AddDays(5) // not yet valid
                }
            };
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsFalse(r.CanAccess);
        }

        // ---- CSV fallback tests ----

        [TestMethod]
        public void CheckAccess_NonAdmin_CsvFallback_TableMissing_ExactMatch_CanAccess()
        {
            var repo = new FakeRepo { TableMissing = true, CsvCodes = "CD45,REDCAP" };
            repo.Projects["CD45"] = ActiveProject("CD45");
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsTrue(r.CanAccess);
            Assert.AreEqual(AccessSource.CsvFallback, r.AccessSource);
        }

        [TestMethod]
        public void CheckAccess_NonAdmin_CsvFallback_TableEmpty_ExactMatch_CanAccess()
        {
            // Table exists but user has zero records → fallback to CSV
            var repo = new FakeRepo { TableMissing = false, CsvCodes = "CD45" };
            repo.Assignments = new List<NguoiDungDuAnDto>(); // empty
            repo.Projects["CD45"] = ActiveProject("CD45");
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsTrue(r.CanAccess);
            Assert.AreEqual(AccessSource.CsvFallback, r.AccessSource);
        }

        [TestMethod]
        public void CheckAccess_CsvFallback_CD4_DoesNotMatchCD45()
        {
            // P0 security: substring "CD4" must NOT grant access to "CD45"
            var repo = new FakeRepo { TableMissing = true, CsvCodes = "CD4,OTHER" };
            repo.Projects["CD45"] = ActiveProject("CD45");
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsFalse(r.CanAccess, "\"CD4\" must NOT match \"CD45\" — exact match only.");
        }

        [TestMethod]
        public void CheckAccess_CsvFallback_CaseInsensitive_CanAccess()
        {
            var repo = new FakeRepo { TableMissing = true, CsvCodes = "cd45" };
            repo.Projects["CD45"] = ActiveProject("CD45");
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsTrue(r.CanAccess, "Case-insensitive exact match should work.");
        }

        [TestMethod]
        public void CheckAccess_CsvFallback_Empty_Deny()
        {
            var repo = new FakeRepo { TableMissing = true, CsvCodes = string.Empty };
            repo.Projects["CD45"] = ActiveProject("CD45");
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsFalse(r.CanAccess);
        }

        // ---- P0: DB error fail-closed ----

        private class ThrowingRepo : IProjectRepository
        {
            public Dictionary<string, DuAnV2Dto> Projects { get; } = new Dictionary<string, DuAnV2Dto>(StringComparer.OrdinalIgnoreCase);
            public DuAnV2Dto GetProjectByCode(string maDuAn)
            {
                DuAnV2Dto dto;
                return Projects.TryGetValue(maDuAn, out dto) ? dto : null;
            }
            public List<DuAnV2Dto> GetAllProjects() { return new List<DuAnV2Dto>(Projects.Values); }
            public List<NguoiDungDuAnDto> GetUserAssignments(long userId) { throw new Exception("Simulated DB timeout"); }
            public string GetUserCsvProjectCodes(long userId) { return string.Empty; }
        }

        [TestMethod]
        public void CheckAccess_NonAdmin_GetUserAssignmentsThrows_FailClosedDeny()
        {
            var repo = new ThrowingRepo();
            repo.Projects["CD45"] = ActiveProject("CD45");
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsFalse(r.CanAccess, "DB error must fail-closed, not fall back to CSV.");
            Assert.AreEqual("DB_ERROR", r.DenyReason);
        }

        // ---- Validity integration ----

        [TestMethod]
        public void CheckAccess_NonAdmin_ExpiredProject_ReadOnlyOnExpireTrue_CanReadNotWrite()
        {
            var repo = new FakeRepo { TableMissing = true, CsvCodes = "CD45" };
            var p = ActiveProject("CD45", end: Now.AddDays(-40));
            p.GracePeriodDays = 30;
            p.ReadOnlyOnExpire = true;
            repo.Projects["CD45"] = p;
            var svc = new ProjectAccessService(repo);
            var r = svc.CheckAccess(MakeUser(1), "CD45", Now);
            Assert.IsTrue(r.CanRead);
            Assert.IsFalse(r.CanWrite);
            Assert.IsFalse(r.CanSync);
        }

        [TestMethod]
        public void GetUserAccessibleProjects_ReturnsListWithValidity()
        {
            var repo = new FakeRepo { TableMissing = true, CsvCodes = "CD45,REDCAP" };
            repo.Projects["CD45"] = ActiveProject("CD45");
            repo.Projects["REDCAP"] = ActiveProject("REDCAP");
            var svc = new ProjectAccessService(repo);
            var list = svc.GetUserAccessibleProjects(MakeUser(1), Now);
            Assert.AreEqual(2, list.Count);
            foreach (var item in list)
            {
                Assert.IsNotNull(item.Validity);
            }
        }
    }
}
