using Common.Common;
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
using System.Linq;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class UserProjectRbacTests
    {
        private class FakeAssignmentDA : IUserProjectAssignmentDA
        {
            public List<NguoiDungDuAnDto> Rows { get; } = new List<NguoiDungDuAnDto>();
            public int UpsertCalls { get; private set; }
            public int RemoveCalls { get; private set; }
            public int BulkCalls { get; private set; }

            public List<NguoiDungDuAnDto> GetByUser(long userId) => Rows.Where(r => r.NguoiDungId == userId).ToList();
            public List<NguoiDungDuAnDto> GetByProject(string maDuAn) => Rows.Where(r => string.Equals(r.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase)).ToList();
            public ProjectOperationResult<NguoiDungDuAnDto> UpsertAssignment(NguoiDungDuAnDto dto, string actorUserName, long? actorUserId = null, string ipAddress = null)
            {
                UpsertCalls++;
                string c, m;
                if (!UserProjectAssignmentDA.ValidateAssignment(dto, out c, out m))
                    return ProjectOperationResult<NguoiDungDuAnDto>.Fail(c, m);
                Rows.Add(dto);
                return ProjectOperationResult<NguoiDungDuAnDto>.Ok(dto);
            }
            public ProjectOperationResult<bool> RemoveAssignment(long userId, string maDuAn, string actorUserName, long? actorUserId = null, string ipAddress = null)
            {
                RemoveCalls++;
                return ProjectOperationResult<bool>.Ok(true);
            }
            public ProjectOperationResult<int> SyncUserProjectList(long userId, IEnumerable<string> maDuAns, string defaultRoleId, string actorUserName)
                => ProjectOperationResult<int>.Ok(0);
            public ProjectOperationResult<int> BulkAssignToProject(BulkProjectAssignRequest request, string actorUserName, long? actorUserId = null, string ipAddress = null)
            {
                BulkCalls++;
                return ProjectOperationResult<int>.Ok(request?.UserIds?.Count ?? 0);
            }
        }

        private class StubUserDA : IUserDA
        {
            public Dictionary<long, UserPageModel> Users { get; } = new Dictionary<long, UserPageModel>();
            public int AddCalls { get; private set; }
            public int EditCalls { get; private set; }
            public int DeleteCalls { get; private set; }
            public int ResetCalls { get; private set; }

            public int Login(string userName, string password) => 1;
            public BVTL_QT_NGUOI_DUNG GetItemByUserName(string userName) => null;
            public UserPageModel GetItemById(int Id) => Users.ContainsKey(Id) ? Users[Id] : null;
            public List<UserPageModel> GetAllByPage(ModelSearch modelSearch) => new List<UserPageModel>();
            public List<string> GetListCredentials(string userName) => new List<string>();
            public ObjectMessage Add(BVTL_QT_NGUOI_DUNG model, List<string> maNhomTBHs) { AddCalls++; return new ObjectMessage { Error = false }; }
            public ObjectMessage Edit(BVTL_QT_NGUOI_DUNG model, List<string> maNhomTBHs) { EditCalls++; return new ObjectMessage { Error = false }; }
            public ObjectMessage ChangePassword(long nguoiDungId, string passwordOd, string passwordNew) => new ObjectMessage { Error = false };
            public ObjectMessage Delete(int Id) { DeleteCalls++; return new ObjectMessage { Error = false }; }
            public ObjectMessage ActiveUser(int Id) => new ObjectMessage { Error = false };
            public ObjectMessage CheckCanDeleteUser(int id, long currentUserId) => new ObjectMessage { Error = false };
            public ObjectMessage DoDeleteUser(int id, long currentUserId, string currentUserName) { DeleteCalls++; return new ObjectMessage { Error = false }; }
            public ObjectMessage RestoreUser(int id, long currentUserId, string currentUserName) => new ObjectMessage { Error = false };
            public ObjectMessage ToggleLockUser(int id, bool isLock, string currentUserName) => new ObjectMessage { Error = false };
            public bool CheckLock(int nguoiDungId) => false;
            public List<NotificationModel> GetNotification(ReportSearchModel modelSearch) => new List<NotificationModel>();
            public List<BVTL_QT_NGUOI_DUNG> GetAllUserByEmailNotNull() => new List<BVTL_QT_NGUOI_DUNG>();
            public string GetMaNhomTBHByUser(int userId) => string.Empty;
            public ObjectMessage ResetPassword(long nguoiDungId, string passwordNew) { ResetCalls++; return new ObjectMessage { Error = false }; }
        }

        private class StubDuAnDA : IDuAnDA
        {
            public List<BVTL_DU_AN> Catalog { get; } = new List<BVTL_DU_AN>();
            public BVTL_DU_AN GetItemByCode(string maduan) => Catalog.FirstOrDefault(x => x.maduan == maduan);
            public List<DuAnPageModel> GetAllByPage(ModelSearch modelSearch) => new List<DuAnPageModel>();
            public List<BVTL_DU_AN> GetAll() => Catalog;
            public List<BVTL_DU_AN> GetDuAnReport(int userId) => Catalog;
        }

        private class StubNhomTbhDA : IBVTL_NHOM_TBHDA
        {
            public List<NhomTBHPageModel> GetAllByPage(ModelSearch modelSearch) => new List<NhomTBHPageModel>();
            public List<BVTL_NHOM_TBH> GetAll(string maDuAn = "CD45") => new List<BVTL_NHOM_TBH>();
            public BVTL_NHOM_TBH GetItemByMaNhom(string maNhom) => null;
            public List<NhomTBHPageModel> GetItemByMaNhoms(string maNhoms) => new List<NhomTBHPageModel>();
            public List<NhomTBHPageModel> GetItemByMaNhomMap(string maNhom) => new List<NhomTBHPageModel>();
            public List<NhomTBHPageModel> GetItemByCityCodes(string cityCodes) => new List<NhomTBHPageModel>();
            public List<NhomTBHPageModel> GetItemByCityCodesMaDuAn(string cityCodes, string maDuAn) => new List<NhomTBHPageModel>();
            public List<BVTL_QT_NGUOI_DUNG> GetAllUserByMaNhom(string maNhom) => new List<BVTL_QT_NGUOI_DUNG>();
            public ObjectMessage Add(BVTL_NHOM_TBH BVTL_NHOM_TBH) => new ObjectMessage();
            public ObjectMessage Edit(BVTL_NHOM_TBH BVTL_NHOM_TBH) => new ObjectMessage();
            public ObjectMessage Delete(string maNhom, int userId) => new ObjectMessage();
            public bool UpdatePrefix(string maNhom, string prefix, string shortPrefix, string chucDanh = null) => true;
        }

        private class StubSysLogDA : ISysLogDA
        {
            public List<BVTL_QT_LOG> GetLogByPage(ModelSearch modelSearch) => new List<BVTL_QT_LOG>();
            public ObjectMessage Add(BVTL_QT_LOG model) => new ObjectMessage();
            public ObjectMessage Edit(BVTL_QT_LOG model) => new ObjectMessage();
        }

        private class TestableUserController : UserController
        {
            public UserLogin FakeUser { get; set; }
            public bool FakeCanManageUsers { get; set; }

            public TestableUserController(
                IUserDA userDA,
                IDuAnDA duAnDA,
                IUserProjectAssignmentDA assignDA)
                : base(userDA, null, duAnDA, new StubNhomTbhDA(), null, new StubSysLogDA(), null, assignDA)
            {
            }

            protected override UserLogin GetCurrentUserSession() => FakeUser;
            protected override bool CanManageUsers() => (FakeUser != null && FakeUser.IsAdmin) || FakeCanManageUsers;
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

        private static TestableUserController MakeController(UserLogin user, bool canManage, StubUserDA userDA = null, StubDuAnDA duAnDA = null, FakeAssignmentDA assignDA = null)
        {
            var ctrl = new TestableUserController(userDA ?? new StubUserDA(), duAnDA ?? new StubDuAnDA(), assignDA ?? new FakeAssignmentDA())
            {
                FakeUser = user,
                FakeCanManageUsers = canManage
            };
            ctrl.ControllerContext = new ControllerContext(new FakeHttpContext(), new RouteData(), ctrl);
            return ctrl;
        }

        // ── ValidateAssignment & BuildSyncedProjectCsv tests ────────────────────

        [TestMethod]
        public void ValidateAssignment_ValidDto_ReturnsTrue()
        {
            string code, msg;
            var ok = UserProjectAssignmentDA.ValidateAssignment(new NguoiDungDuAnDto
            {
                NguoiDungId = 5,
                MaDuAn = "CD45",
                RoleId = "QT",
                CityScopeMode = CityScopeMode.Custom,
                ValidFrom = new DateTime(2026, 1, 1),
                ValidTo = new DateTime(2026, 12, 31)
            }, out code, out msg);

            Assert.IsTrue(ok);
            Assert.IsNull(code);
        }

        [TestMethod]
        public void ValidateAssignment_ValidFromAfterValidTo_Fails()
        {
            string code, msg;
            var ok = UserProjectAssignmentDA.ValidateAssignment(new NguoiDungDuAnDto
            {
                NguoiDungId = 5,
                MaDuAn = "CD45",
                RoleId = "QT",
                ValidFrom = new DateTime(2026, 12, 31),
                ValidTo = new DateTime(2026, 1, 1)
            }, out code, out msg);

            Assert.IsFalse(ok);
            Assert.AreEqual("INVALID_DATE_RANGE", code);
        }

        [TestMethod]
        public void ValidateAssignment_InvalidCityScopeMode_Fails()
        {
            string code, msg;
            var ok = UserProjectAssignmentDA.ValidateAssignment(new NguoiDungDuAnDto
            {
                NguoiDungId = 5,
                MaDuAn = "CD45",
                RoleId = "QT",
                CityScopeMode = "INVALID"
            }, out code, out msg);

            Assert.IsFalse(ok);
            Assert.AreEqual("INVALID_CITY_SCOPE_MODE", code);
        }

        [TestMethod]
        public void ValidateAssignment_MissingRole_And_MissingProject_Fail()
        {
            string c1, m1, c2, m2;
            Assert.IsFalse(UserProjectAssignmentDA.ValidateAssignment(new NguoiDungDuAnDto { NguoiDungId = 1, MaDuAn = "CD45", RoleId = "" }, out c1, out m1));
            Assert.IsFalse(UserProjectAssignmentDA.ValidateAssignment(new NguoiDungDuAnDto { NguoiDungId = 1, MaDuAn = " ", RoleId = "QT" }, out c2, out m2));
            Assert.AreEqual("INVALID_ROLE", c1);
            Assert.AreEqual("INVALID_PROJECT", c2);
        }

        [TestMethod]
        public void BuildSyncedProjectCsv_ActiveDistinctSortedAndCapped()
        {
            var csv = UserProjectAssignmentDA.BuildSyncedProjectCsv(new[]
            {
                new NguoiDungDuAnDto { MaDuAn = "P2", IsActive = true },
                new NguoiDungDuAnDto { MaDuAn = "CD45", IsActive = true },
                new NguoiDungDuAnDto { MaDuAn = "cd45", IsActive = true },
                new NguoiDungDuAnDto { MaDuAn = "OLD", IsActive = false }
            });
            Assert.AreEqual("CD45,P2", csv);

            var capped = UserProjectAssignmentDA.BuildSyncedProjectCsv(
                Enumerable.Range(1, 50).Select(i => new NguoiDungDuAnDto { MaDuAn = "PROJ_" + i.ToString("D3"), IsActive = true }),
                maxLength: 25);
            Assert.IsTrue(capped.Length <= 25);
        }

        // ── PBKDF2-v2 password compatibility tests ──────────────────────────────

        [TestMethod]
        public void Encryptor_HashPassword_ProducesPbkdf2V2_AndVerifiesLegacyMd5AndV2()
        {
            var enc = new Encryptor();
            var v2 = enc.HashPassword("StrongP@ss123");
            Assert.IsTrue(v2.StartsWith("$pbkdf2-v2$"));
            Assert.IsTrue(enc.VerifyPassword("StrongP@ss123", v2));
            Assert.IsFalse(enc.VerifyPassword("WrongPass", v2));

            var md5 = enc.MD5Hash("Legacy123!");
            Assert.IsTrue(enc.VerifyPassword("Legacy123!", md5));
            Assert.IsFalse(enc.VerifyPassword("Wrong", md5));
        }

        // ── UserController IDOR & fail-closed tests ─────────────────────────────

        [TestMethod]
        public void GetProfile_NonAdminAccessingOtherUser_RedirectsError404()
        {
            var userDA = new StubUserDA();
            userDA.Users[2] = new UserPageModel { ID = 2, UserName = "victim" };
            var ctrl = MakeController(new UserLogin { UserID = 1, UserName = "attacker", IsAdmin = false }, false, userDA);

            var res = ctrl.GetProfile(2) as RedirectResult;
            Assert.IsNotNull(res);
            Assert.AreEqual("/ErrorPage/Error404", res.Url);
        }

        [TestMethod]
        public void GetProfile_SelfUser_Allowed()
        {
            var userDA = new StubUserDA();
            userDA.Users[7] = new UserPageModel { ID = 7, UserName = "me" };
            var ctrl = MakeController(new UserLogin { UserID = 7, UserName = "me", IsAdmin = false }, false, userDA);

            var res = ctrl.GetProfile(7) as ViewResult;
            Assert.IsNotNull(res);
        }

        [TestMethod]
        public void ChangePassword_NonAdminAccessingOtherUser_RedirectsError404()
        {
            var ctrl = MakeController(new UserLogin { UserID = 1, IsAdmin = false }, false);
            var res = ctrl.ChangePassword(99) as RedirectResult;
            Assert.IsNotNull(res);
            Assert.AreEqual("/ErrorPage/Error404", res.Url);
        }

        [TestMethod]
        public void GetItemByID_NonAdminAccessingOtherUser_Returns403AccessDenied()
        {
            var userDA = new StubUserDA();
            userDA.Users[2] = new UserPageModel { ID = 2, UserName = "other", MaDuAn = "CD45", TestGroups = new List<BVTL_NHOM_TBH>() };
            var ctrl = MakeController(new UserLogin { UserID = 1, IsAdmin = false }, false, userDA);

            var json = ctrl.GetItemByID(2);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
            Assert.IsTrue(json.Data.ToString().Contains("ACCESS_DENIED"));
        }

        [TestMethod]
        public void GetItemByID_AllMarker_ExpandsActiveProjectsInsteadOfHardcodedCd45()
        {
            var userDA = new StubUserDA();
            userDA.Users[2] = new UserPageModel { ID = 2, UserName = "u2", MaDuAn = "ALL", TestGroups = new List<BVTL_NHOM_TBH>() };
            var duAnDA = new StubDuAnDA();
            duAnDA.Catalog.Add(new BVTL_DU_AN { maduan = "P_BETA", tenduan = "Beta", IsActive = true });
            duAnDA.Catalog.Add(new BVTL_DU_AN { maduan = "P_ALPHA", tenduan = "Alpha", IsActive = true });
            duAnDA.Catalog.Add(new BVTL_DU_AN { maduan = "P_OLD", tenduan = "Old", IsActive = false });
            var ctrl = MakeController(new UserLogin { UserID = 1, IsAdmin = true }, true, userDA, duAnDA);

            var json = ctrl.GetItemByID(2);
            var prop = json.Data.GetType().GetProperty("MaDuAns");
            var maDuAns = prop.GetValue(json.Data) as List<string>;
            CollectionAssert.AreEqual(new[] { "P_ALPHA", "P_BETA" }, maDuAns);
        }

        [TestMethod]
        public void GetItemByID_PrefersActiveAssignmentsFromTableOverCsv()
        {
            var userDA = new StubUserDA();
            userDA.Users[2] = new UserPageModel { ID = 2, UserName = "u2", MaDuAn = "LEGACY_CSV", TestGroups = new List<BVTL_NHOM_TBH>() };
            var assignDA = new FakeAssignmentDA();
            assignDA.Rows.Add(new NguoiDungDuAnDto { NguoiDungId = 2, MaDuAn = "DEMO_P2", IsActive = true });
            assignDA.Rows.Add(new NguoiDungDuAnDto { NguoiDungId = 2, MaDuAn = "REVOKED", IsActive = false });
            var ctrl = MakeController(new UserLogin { UserID = 2, IsAdmin = false }, false, userDA, null, assignDA);

            var json = ctrl.GetItemByID(2);
            var maDuAns = json.Data.GetType().GetProperty("MaDuAns").GetValue(json.Data) as List<string>;
            CollectionAssert.AreEqual(new[] { "DEMO_P2" }, maDuAns);
        }

        [TestMethod]
        public void AdminMutations_NonAdmin_BlockedWith403AndZeroSideEffects()
        {
            var userDA = new StubUserDA();
            var assignDA = new FakeAssignmentDA();
            var ctrl = MakeController(new UserLogin { UserID = 10, IsAdmin = false }, false, userDA, null, assignDA);

            ctrl.Add(new BVTL_QT_NGUOI_DUNG { UserName = "x", Name = "X" }, null, null, null);
            Assert.AreEqual(403, ctrl.Response.StatusCode);

            ctrl.Edit(new BVTL_QT_NGUOI_DUNG { ID = 2, UserName = "x", Name = "X" }, null, null, null);
            ctrl.Delete(2);
            ctrl.ResetPassword(2, "NewPass123!");
            ctrl.UpsertProjectAssignment(new UserProjectAssignmentRequest { NguoiDungId = 2, MaDuAn = "CD45", RoleId = "QT" });
            ctrl.RemoveProjectAssignment(2, "CD45");
            ctrl.BulkAssignUsersToProject(new BulkProjectAssignRequest { MaDuAn = "CD45", UserIds = new List<long> { 2 }, RoleId = "QT" });

            Assert.AreEqual(0, userDA.AddCalls);
            Assert.AreEqual(0, userDA.EditCalls);
            Assert.AreEqual(0, userDA.DeleteCalls);
            Assert.AreEqual(0, userDA.ResetCalls);
            Assert.AreEqual(0, assignDA.UpsertCalls);
            Assert.AreEqual(0, assignDA.RemoveCalls);
            Assert.AreEqual(0, assignDA.BulkCalls);
        }

        [TestMethod]
        public void MatrixEndpoints_Admin_AllowedAndInvokeAssignmentDA()
        {
            var assignDA = new FakeAssignmentDA();
            var ctrl = MakeController(new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true }, true, null, null, assignDA);

            ctrl.UpsertProjectAssignment(new UserProjectAssignmentRequest { NguoiDungId = 5, MaDuAn = "DEMO_P2", RoleId = "QT", CityScopeMode = CityScopeMode.All });
            ctrl.BulkAssignUsersToProject(new BulkProjectAssignRequest { MaDuAn = "DEMO_P2", UserIds = new List<long> { 6, 7 }, RoleId = "QT" });
            ctrl.RemoveProjectAssignment(5, "DEMO_P2");

            Assert.AreEqual(1, assignDA.UpsertCalls);
            Assert.AreEqual(1, assignDA.BulkCalls);
            Assert.AreEqual(1, assignDA.RemoveCalls);
        }

        [TestMethod]
        public void PostChangePassword_Unauthenticated_Returns401()
        {
            var ctrl = MakeController(null, false);
            var json = ctrl.PostChangePassword("old", "new") as JsonResult;
            Assert.IsNotNull(json);
            Assert.AreEqual(401, ctrl.Response.StatusCode);
        }

        [TestMethod]
        public void GetViewByID_NonAdminAccessingOtherUser_Returns403()
        {
            var ctrl = MakeController(new UserLogin { UserID = 10, IsAdmin = false }, false);
            var json = ctrl.GetViewByID(99) as JsonResult;
            Assert.IsNotNull(json);
            Assert.AreEqual(403, ctrl.Response.StatusCode);
        }
    }
}
