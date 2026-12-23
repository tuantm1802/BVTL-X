using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Web;
using System.Web.Mvc;

namespace WebApp.Common
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class RequireActiveProjectAttribute : ActionFilterAttribute
    {
        public ProjectAccessMode Mode { get; set; } = ProjectAccessMode.Read;
        public string ProjectCodeParam { get; set; } = "maDuAn";

        /// <summary>
        /// Inject point for unit tests — replace with a factory returning a fake IProjectAccessService.
        /// </summary>
        public static Func<IProjectAccessService> AccessServiceFactory { get; set; }
            = () => new ProjectAccessService();

        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            var httpContext = filterContext.HttpContext;
            var user = httpContext?.Session?["USER_SESSION"] as UserLogin;

            if (user == null)
            {
                filterContext.Result = BuildUnauthenticatedResult(IsAjaxRequest(httpContext?.Request));
                return;
            }

            var projectCode = ResolveProjectCode(filterContext, user);
            var svc = AccessServiceFactory();
            var access = svc.CheckAccess(user, projectCode, DateTime.Now);

            var isAjax = IsAjaxRequest(httpContext.Request);
            var blocked = GetBlockedErrorCode(access, Mode);
            if (blocked != null)
            {
                filterContext.Result = BuildBlockedResult(isAjax, blocked.Value.errorCode, blocked.Value.message);
            }
        }

        private string ResolveProjectCode(ActionExecutingContext filterContext, UserLogin user)
        {
            // 1. Action parameter (model-bound)
            object routeVal;
            if (filterContext.ActionParameters.TryGetValue(ProjectCodeParam, out routeVal))
            {
                var s = routeVal as string;
                if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
            }

            // 1b. Route data (covers /controller/action/{maDuAn} routes not yet model-bound)
            var routeDataVal = filterContext.RouteData != null
                ? filterContext.RouteData.Values[ProjectCodeParam] as string
                : null;
            if (!string.IsNullOrWhiteSpace(routeDataVal)) return routeDataVal.Trim();

            // 2. Query string / form
            var request = filterContext.HttpContext.Request;
            var fromQuery = request.QueryString[ProjectCodeParam];
            if (!string.IsNullOrWhiteSpace(fromQuery)) return fromQuery.Trim();
            var fromForm = request.Form[ProjectCodeParam];
            if (!string.IsNullOrWhiteSpace(fromForm)) return fromForm.Trim();

            // 3. Session
            var fromSession = filterContext.HttpContext.Session != null
                ? filterContext.HttpContext.Session["CURRENT_PROJECT_CODE"] as string
                : null;
            if (!string.IsNullOrWhiteSpace(fromSession)) return fromSession.Trim();

            // 4. Fallback: prefer first Active/ExpiringSoon project; then any accessible project
            var svc = AccessServiceFactory();
            var accessible = svc.GetUserAccessibleProjects(user, DateTime.Now);
            if (accessible != null && accessible.Count > 0)
            {
                var preferred = accessible.Find(a =>
                    a.CanAccess &&
                    (string.Equals(a.Validity != null ? a.Validity.EffectiveLifecycleStatus : null,
                         LifecycleStatus.Active, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(a.Validity != null ? a.Validity.EffectiveLifecycleStatus : null,
                         LifecycleStatus.ExpiringSoon, StringComparison.OrdinalIgnoreCase)));
                if (preferred != null) return preferred.MaDuAn;

                var anyAccess = accessible.Find(a => a.CanAccess);
                if (anyAccess != null) return anyAccess.MaDuAn;
            }

            return null;
        }

        // Returns null when access is allowed; (errorCode, message) when blocked.
        public static (string errorCode, string message)? GetBlockedErrorCode(ProjectAccessResult access, ProjectAccessMode mode)
        {
            if (access == null || !access.CanAccess)
                return ("PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.");

            if (mode == ProjectAccessMode.Write && !access.CanWrite)
            {
                var code = IsExpiredOrGrace(access) ? "PROJECT_EXPIRED_READONLY" : "PROJECT_ACCESS_DENIED";
                return (code, "Dự án đang ở chế độ chỉ đọc, không thể ghi dữ liệu.");
            }

            if (mode == ProjectAccessMode.Sync && !access.CanSync)
            {
                var code = IsExpiredOrGrace(access) ? "PROJECT_EXPIRED_READONLY" : "PROJECT_ACCESS_DENIED";
                return (code, "Dự án đang ở chế độ chỉ đọc, không thể đồng bộ dữ liệu.");
            }

            return null;
        }

        private static bool IsExpiredOrGrace(ProjectAccessResult access)
        {
            if (access?.Validity == null) return false;
            return access.Validity.IsExpired
                || string.Equals(access.Validity.EffectiveLifecycleStatus, LifecycleStatus.GracePeriod, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Pure testable function: decides what ActionResult to return for a given auth/access context.
        /// Returns null when no blocking is needed (access is allowed).
        /// </summary>
        public static ActionResult BuildResult(bool isAuthenticated, bool isAjax, ProjectAccessResult access, ProjectAccessMode mode)
        {
            if (!isAuthenticated)
                return BuildUnauthenticatedResult(isAjax);

            var blocked = GetBlockedErrorCode(access, mode);
            if (blocked == null) return null;

            return BuildBlockedResult(isAjax, blocked.Value.errorCode, blocked.Value.message);
        }

        private static ActionResult BuildUnauthenticatedResult(bool isAjax)
        {
            if (isAjax)
                return new HttpStatusCodeResult(401, "Chưa đăng nhập.");
            return new RedirectResult("/Login/Index");
        }

        private static ActionResult BuildBlockedResult(bool isAjax, string errorCode, string message)
        {
            if (isAjax)
                return new HttpStatusCodeWithBodyResult(403,
                    new JsonResult
                    {
                        Data = new { success = false, errorCode = errorCode, message = message },
                        JsonRequestBehavior = JsonRequestBehavior.AllowGet
                    });
            // HTML: redirect to friendly error page (view created by DAS-12/DAS-13)
            return new RedirectResult("/ErrorPage/Forbidden?errorCode=" + HttpUtility.UrlEncode(errorCode));
        }

        internal static bool IsAjaxRequest(HttpRequestBase request)
        {
            if (request == null) return false;
            if (request.IsAjaxRequest()) return true;
            var accept = request.Headers["Accept"] ?? string.Empty;
            if (accept.IndexOf("application/json", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return string.Equals(request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);
        }
    }

    // Combines an HTTP status code with a JSON body for AJAX 403 responses.
    public sealed class HttpStatusCodeWithBodyResult : ActionResult
    {
        private readonly int _statusCode;
        private readonly JsonResult _body;

        public HttpStatusCodeWithBodyResult(int statusCode, JsonResult body)
        {
            _statusCode = statusCode;
            _body = body;
        }

        public int StatusCode { get { return _statusCode; } }

        public override void ExecuteResult(ControllerContext context)
        {
            context.HttpContext.Response.TrySkipIisCustomErrors = true;
            context.HttpContext.Response.StatusCode = _statusCode;
            _body.ExecuteResult(context);
        }
    }
}
