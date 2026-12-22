using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.Base;
using System;
using System.IO;
using System.Web;
using WebApp.Controllers;

namespace BVTL.Tests
{
    [TestClass]
    public class BaseControllerAuthTests
    {
        // ---- Testable subclasses (không cần Moq) ----

        private class ThrowingController : BaseController
        {
            protected override UserLogin GetCurrentUserSession()
            {
                throw new InvalidOperationException("Mô phỏng lỗi đọc session");
            }
            public bool TestIsAdmin() => IsCurrentUserAdmin();
        }

        private class NullSessionController : BaseController
        {
            protected override UserLogin GetCurrentUserSession() => null;
            public bool TestIsAdmin() => IsCurrentUserAdmin();
        }

        private class AdminController : BaseController
        {
            protected override UserLogin GetCurrentUserSession() => new UserLogin { IsAdmin = true };
            public bool TestIsAdmin() => IsCurrentUserAdmin();
        }

        private class NonAdminController : BaseController
        {
            protected override UserLogin GetCurrentUserSession() => new UserLogin { IsAdmin = false };
            public bool TestIsAdmin() => IsCurrentUserAdmin();
        }

        // Đặt dummy HttpContext.Current để vượt nhánh "unit-test fallback" (HttpContext.Current == null)
        private static void SetDummyHttpContext()
        {
            var request = new HttpRequest(string.Empty, "http://localhost/", string.Empty);
            var response = new HttpResponse(TextWriter.Null);
            HttpContext.Current = new HttpContext(request, response);
        }

        [TestCleanup]
        public void Cleanup()
        {
            HttpContext.Current = null;
        }

        [TestMethod]
        public void IsCurrentUserAdmin_WhenGetSessionThrows_ReturnsFalse()
        {
            SetDummyHttpContext();
            var ctrl = new ThrowingController();
            Assert.IsFalse(ctrl.TestIsAdmin(), "Khi GetCurrentUserSession ném ngoại lệ, IsCurrentUserAdmin phải trả false (fail-closed).");
        }

        [TestMethod]
        public void IsCurrentUserAdmin_WhenSessionIsNull_ReturnsFalse()
        {
            SetDummyHttpContext();
            var ctrl = new NullSessionController();
            Assert.IsFalse(ctrl.TestIsAdmin(), "Khi session null, IsCurrentUserAdmin phải trả false.");
        }

        [TestMethod]
        public void IsCurrentUserAdmin_WhenUserIsAdmin_ReturnsTrue()
        {
            SetDummyHttpContext();
            var ctrl = new AdminController();
            Assert.IsTrue(ctrl.TestIsAdmin(), "Khi user.IsAdmin = true, IsCurrentUserAdmin phải trả true.");
        }

        [TestMethod]
        public void IsCurrentUserAdmin_WhenUserIsNotAdmin_ReturnsFalse()
        {
            SetDummyHttpContext();
            var ctrl = new NonAdminController();
            Assert.IsFalse(ctrl.TestIsAdmin(), "Khi user.IsAdmin = false, IsCurrentUserAdmin phải trả false.");
        }
    }
}
