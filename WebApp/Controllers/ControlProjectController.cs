using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using WebApp.Services;

namespace WebApp.Controllers
{
    public class ControlProjectController : BaseController
    {
        private readonly IProjectManagementService _projectMgmtService;
        private readonly IProjectAccessService _projectAccessService;
        private readonly IProjectValidityService _projectValidityService;
        private readonly IProjectLifecycleWatchdogService _watchdogService;
        private readonly IMenuProjectFilterService _menuFilterService;

        public ControlProjectController(
            IProjectManagementService projectMgmtService = null,
            IProjectAccessService projectAccessService = null,
            IProjectValidityService projectValidityService = null,
            IProjectLifecycleWatchdogService watchdogService = null,
            IMenuProjectFilterService menuFilterService = null)
        {
            _projectValidityService = projectValidityService ?? new ProjectValidityService();
            _projectMgmtService = projectMgmtService ?? new ProjectManagementService(null, _projectValidityService);
            _projectAccessService = projectAccessService ?? new ProjectAccessService(null, _projectValidityService);
            _watchdogService = watchdogService ?? new ProjectLifecycleWatchdogService(null, _projectValidityService, null);
            _menuFilterService = menuFilterService ?? new MenuProjectFilterService();
        }

        // GET: ControlProject
        public ActionResult Index()
        {
            if (!IsCurrentUserAdmin())
            {
                return Redirect("/ErrorPage/Error404");
            }
            return View();
        }

        [HttpGet]
        public ActionResult GetPortfolio()
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var summary = _projectMgmtService.GetPortfolio(true);
            return Json(new { success = true, data = summary }, JsonRequestBehavior.AllowGet);
        }

        [HttpGet]
        public ActionResult GetProjectDetail(string maDuAn)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var result = _projectMgmtService.GetProjectDetail(maDuAn, true);
            if (!result.Success)
                return StatusJson(404, false, result.ErrorCode, result.Message, null);

            return Json(new { success = true, data = result.Data }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        public async Task<ActionResult> RunLifecycleWatchdog()
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            string actor = user != null && !string.IsNullOrWhiteSpace(user.UserName) ? user.UserName : "ADMIN";
            var notifier = new TelegramNotifier(null, new SyncGovernanceService());
            var result = await _watchdogService.RunDailyCheckAsync(
                DateTime.Now,
                actor,
                (maDuAn, msg) => notifier.SendProjectMessageAsync(maDuAn, msg));

            return Json(new { success = true, data = result });
        }

        [HttpPost]
        public ActionResult CreateProject(ProjectUpsertRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var result = _projectMgmtService.CreateProject(
                request,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!result.Success)
                return StatusJson(400, false, result.ErrorCode, result.Message, null);

            return Json(new { success = true, message = result.Message, data = result.Data });
        }

        [HttpPost]
        public ActionResult UpdateProject(ProjectUpsertRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var result = _projectMgmtService.UpdateProject(
                request,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!result.Success)
                return StatusJson(400, false, result.ErrorCode, result.Message, null);

            return Json(new { success = true, message = result.Message, data = result.Data });
        }

        [HttpPost]
        public ActionResult ExtendProject(ProjectExtendRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var result = _projectMgmtService.ExtendProject(
                request,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!result.Success)
                return StatusJson(400, false, result.ErrorCode, result.Message, null);

            return Json(new { success = true, message = result.Message, data = result.Data });
        }

        [HttpPost]
        public ActionResult ChangeStatus(ProjectStatusChangeRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var result = _projectMgmtService.ChangeProjectStatus(
                request,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!result.Success)
                return StatusJson(400, false, result.ErrorCode, result.Message, null);

            return Json(new { success = true, message = result.Message, data = result.Data });
        }

        [HttpPost]
        public ActionResult SetFeatureFlag(ProjectFeatureFlagUpdateRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var result = _projectMgmtService.SetFeatureFlag(
                request,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!result.Success)
                return StatusJson(400, false, result.ErrorCode, result.Message, null);

            return Json(new { success = true, message = result.Message, data = result.Data });
        }

        [HttpGet]
        public ActionResult GetAccessibleProjects()
        {
            var user = GetCurrentUserSession();
            if (user == null)
                return StatusJson(401, false, "UNAUTHENTICATED", "Vui lòng đăng nhập.", null);

            var list = _projectAccessService.GetUserAccessibleProjects(user);
            return Json(new { success = true, currentProjectCode = GetCurrentProjectCode(), data = list }, JsonRequestBehavior.AllowGet);
        }

        [HttpGet]
        public ActionResult GetProjectMenu()
        {
            var user = GetCurrentUserSession();
            if (user == null)
                return StatusJson(401, false, "UNAUTHENTICATED", "Vui lòng đăng nhập.", null);

            var allMenus = Session != null
                ? (Session["Menus"] as List<MenuModel> ?? new List<MenuModel>())
                : new List<MenuModel>();

            string currentCode = GetCurrentProjectCode();
            if (string.IsNullOrEmpty(currentCode))
                return Json(new { success = true, data = allMenus }, JsonRequestBehavior.AllowGet);

            var detailResult = _projectMgmtService.GetProjectDetail(currentCode, IsCurrentUserAdmin());
            if (!detailResult.Success || detailResult.Data == null || detailResult.Data.Project == null)
                return Json(new { success = true, data = allMenus }, JsonRequestBehavior.AllowGet);

            var flags = detailResult.Data.FeatureFlags ?? new List<DuAnFeatureFlagDto>();
            var filtered = _menuFilterService.FilterMenusForProject(allMenus, detailResult.Data.Project, flags);
            var enabledFlags = flags
                .Where(f => f != null && f.IsEnabled && !string.IsNullOrWhiteSpace(f.FlagCode))
                .Select(f => f.FlagCode)
                .ToList();
            return Json(new
            {
                success = true,
                currentProjectCode = currentCode,
                isValid = detailResult.Data.Validity != null ? detailResult.Data.Validity.CanRead : true,
                validity = detailResult.Data.Validity,
                enabledFeatureFlags = enabledFlags,
                data = filtered
            }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        public ActionResult SwitchCurrentProject(string maDuAn)
        {
            var user = GetCurrentUserSession();
            if (user == null)
                return StatusJson(401, false, "UNAUTHENTICATED", "Vui lòng đăng nhập.", null);

            if (string.IsNullOrWhiteSpace(maDuAn))
                return StatusJson(400, false, "INVALID_PROJECT_CODE", "Mã dự án không hợp lệ.", null);

            var access = _projectAccessService.CheckAccess(user, maDuAn.Trim());
            if (access == null || !access.CanAccess || !access.CanRead)
            {
                return StatusJson(
                    403,
                    false,
                    "PROJECT_ACCESS_DENIED",
                    access != null && !string.IsNullOrEmpty(access.DenyReason)
                        ? access.DenyReason
                        : "Bạn không có quyền truy cập dự án này.",
                    null);
            }

            SetCurrentProjectSession(access.MaDuAn);
            return Json(new
            {
                success = true,
                currentProjectCode = access.MaDuAn,
                canRead = access.CanRead,
                canWrite = access.CanWrite,
                canSync = access.CanSync,
                validity = access.Validity
            });
        }

        protected virtual void SetCurrentProjectSession(string maDuAn)
        {
            if (Session != null)
            {
                Session["CURRENT_PROJECT_CODE"] = maDuAn;
            }
            else if (System.Web.HttpContext.Current != null && System.Web.HttpContext.Current.Session != null)
            {
                System.Web.HttpContext.Current.Session["CURRENT_PROJECT_CODE"] = maDuAn;
            }
        }

        protected virtual string GetClientIpAddress()
        {
            try
            {
                if (Request == null) return null;
                var forwarded = Request.ServerVariables["HTTP_X_FORWARDED_FOR"];
                if (!string.IsNullOrWhiteSpace(forwarded))
                    return forwarded.Split(',')[0].Trim();
                return Request.ServerVariables["REMOTE_ADDR"];
            }
            catch
            {
                return null;
            }
        }

        private ActionResult AdminDeniedResult()
        {
            return StatusJson(403, false, "ADMIN_REQUIRED", "Chỉ quản trị viên mới được phép thực hiện thao tác này.", null);
        }

        private ActionResult StatusJson(int statusCode, bool success, string errorCode, string message, object data)
        {
            if (Response != null)
            {
                Response.StatusCode = statusCode;
                Response.TrySkipIisCustomErrors = true;
            }
            return Json(new { success, errorCode, message, data }, JsonRequestBehavior.AllowGet);
        }
    }
}
