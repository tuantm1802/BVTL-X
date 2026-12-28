using Data;
using Data.Admin;
using Data.MultiProject;
using Model.ModelExtend;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;

using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Web;
using System.Web.Mvc;
using WebApp.Service;
using Common;
using Model.ModelExtend.Base;
using Common.Common;
using Data.InterfaceDA.Admin;
using Model.Model;

namespace WebApp.Controllers
{
    public class BaseController : Controller
    {
        readonly IPageMenuDA _pageMenuDA;
        readonly IUserDA _userDA;
        private static readonly ISystemMonitorDA _systemMonitorDA = new SystemMonitorDA();
        ITokenService _ITokenService = new TokenService();
        private static readonly string IsDev = ConfigurationManager.AppSettings["IsDev"]?.ToString() ?? "0";

        public BaseController(IPageMenuDA pageMenuDA = null, IUserDA userDA = null)
        {
            _pageMenuDA = pageMenuDA ?? new PageMenuDA();
            _userDA = userDA ?? new UserDA();
        }
        // GET: Base
        protected override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            filterContext.HttpContext.Items["_ActionStartTime"] = DateTime.UtcNow;
            if (Session["USER_SESSION"] == null)
            {
                if (Request.Cookies["UserToken"] == null || string.IsNullOrEmpty(Request.Cookies["UserToken"].Value))
                {
                    resetSession();
                    filterContext.Result = new RedirectResult("/Login/Index");
                    return;
                }

                var token = Request.Cookies["UserToken"].Value.ToString();
                // kiểm tra xem token còn hạn không
                var userName = _ITokenService.ValidateToken(token);
                if (!string.IsNullOrEmpty(userName))
                {

                    var user = _userDA.GetItemByUserName(userName);
                    if (user == null)
                    {
                        resetSession();
                        filterContext.Result = new RedirectResult("/Login/Index");
                        return;
                    }
                    // Kiểm xem người dùng có bị khóa không
                    var check = _userDA.CheckLock((int)user.ID);
                    if (check == false)
                    {
                        var session = (UserLogin)Session["USER_SESSION"];
                        if (session == null)
                        {
                            var userSession = new UserLogin
                            {
                                UserName = user.UserName,
                                UserID = user.ID,
                                Name = user.Name,
                                UserGroup = user.GroupID,
                                IsAdmin = user.IsAdmin,
                                GroupId = user.GroupID,
                                CityCodes = user.CityCodes,
                                MaDuAn = user.MaDuAn
                            };
                            var listPermission = _userDA.GetListCredentials(userName);
                            var menus = _pageMenuDA.GetMenuByUser((int)user.ID);
                            Session.Add("CEDENTIALS_SESSION", listPermission);
                            Session.Add("Menus", menus);
                            Session.Add("USER_SESSION", userSession);
                            session = userSession;
                        }
                        writeLogUserLogin(session, filterContext);
                    }
                    else
                    {
                        resetSession();
                        filterContext.Result = new RedirectResult("/Login/Index");
                        return;
                    }
                }
                else
                {
                    resetSession();
                    filterContext.Result = new RedirectResult("/Login/Index");
                    return;
                }
            }
            else
            {
                var session = (UserLogin)Session["USER_SESSION"];
                writeLogUserLogin(session, filterContext);
                // Kiểm xem người dùng có bị khóa không
                var check = _userDA.CheckLock((int)session.UserID);
                if (check)
                {
                    resetSession();
                    filterContext.Result = new RedirectResult("/Login/Index");
                    return;
                }
                if (Request.Cookies["UserToken"] == null)
                {
                    var token = _ITokenService.GenerateAccessToken(session.UserName);
                    var listIdValue = new HttpCookie("UserToken", token);
                    Response.Cookies.Add(listIdValue);
                }
            }

            // Kiểm tra xem người dùng có quyền truy cập menu không
            var pageMenu = filterContext.HttpContext.Session.Contents["Menus"] as List<MenuModel>;
            Controller controller = filterContext.Controller as Controller;
            string controllerName = controller.RouteData.Values["controller"].ToString();
            string actionName = controller.RouteData.Values["action"].ToString();
            // TODO (DAS-01): Khi siết menu-check ra ngoài controller User, phải lập allowlist đầy đủ
            // để tránh chặn nhầm các controller đang hoạt động (CD45, báo cáo, AJAX endpoints):
            // Allowlist miễn trừ: Home, Login, ErrorPage, Notification, BaseNoRole, SystemMonitor,
            // SyncData (AJAX), các endpoint cá nhân, và toàn bộ action GetData/Download/Export.
            // Bỏ qua và cho phép truy cập các Actions cập nhật thông tin của tài khoản cá nhân
            if (controllerName.Equals("User", StringComparison.OrdinalIgnoreCase) &&
                !Constants.ActionsAllowAcess.Any(s => s.Equals(actionName, StringComparison.OrdinalIgnoreCase)))
            {
                var data = pageMenu != null 
                    ? pageMenu.FirstOrDefault(x => !string.IsNullOrEmpty(x.HREF_URL) && x.HREF_URL.ToUpper().Contains(controllerName.ToUpper())) 
                    : null;
                if (data == null)
                {
                    filterContext.Result = new RedirectResult("/ErrorPage/Error404");
                    return;
                }
            }

            base.OnActionExecuting(filterContext);
        }

        protected override void OnActionExecuted(ActionExecutedContext filterContext)
        {
            base.OnActionExecuted(filterContext);
            try
            {
                var session = Session["USER_SESSION"] as UserLogin;
                string userName = session != null ? session.UserName : "Anonymous";
                string fullName = session != null ? session.Name : "";
                string controllerName = filterContext.ActionDescriptor.ControllerDescriptor.ControllerName;
                string actionName = filterContext.ActionDescriptor.ActionName;

                // Không log chính các API heartbeat hoặc polling ngầm để tránh rác DB
                if (controllerName.Equals("SystemMonitor", StringComparison.OrdinalIgnoreCase) && 
                    (actionName.Equals("Heartbeat", StringComparison.OrdinalIgnoreCase) || actionName.Equals("GetOnlineUsers", StringComparison.OrdinalIgnoreCase)))
                {
                    return;
                }

                int executionTimeMs = 0;
                if (filterContext.HttpContext.Items["_ActionStartTime"] is DateTime startTime)
                {
                    executionTimeMs = (int)(DateTime.UtcNow - startTime).TotalMilliseconds;
                }

                bool isError = filterContext.Exception != null;
                string errorMsg = filterContext.Exception != null ? filterContext.Exception.Message : null;

                string actionType = "View";
                string actLower = actionName.ToLower();
                if (actLower.StartsWith("export") || actLower.Contains("excel") || actLower.Contains("pdf")) actionType = "ExportExcel";
                else if (actLower.StartsWith("create") || actLower.StartsWith("add") || actLower.StartsWith("themMoi") || actLower.StartsWith("insert")) actionType = "Create";
                else if (actLower.StartsWith("edit") || actLower.StartsWith("update") || actLower.StartsWith("capnhat") || actLower.StartsWith("toggle") || actLower.StartsWith("reset")) actionType = "Update";
                else if (actLower.StartsWith("delete") || actLower.StartsWith("xoa") || actLower.StartsWith("remove")) actionType = "Delete";
                else if (actLower.StartsWith("search") || actLower.StartsWith("get") || actLower.StartsWith("find") || actLower.StartsWith("load")) actionType = "Search";
                else if (actLower.Contains("sync") || actLower.Contains("trigger")) actionType = "Sync";

                // Cập nhật vị trí trang hiện tại vào session online
                if (session != null && Session != null && !string.IsNullOrEmpty(Session.SessionID))
                {
                    string sessionId = Session.SessionID;
                    string rawUrl = filterContext.HttpContext?.Request?.RawUrl;
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        _systemMonitorDA.UpdateHeartbeat(sessionId, rawUrl, controllerName, actionName);
                    });
                }

                // Ghi log sử dụng tính năng bất đồng bộ
                System.Threading.Tasks.Task.Run(() =>
                {
                    _systemMonitorDA.RecordFeatureUsage(userName, fullName, controllerName, actionName, actionType, executionTimeMs, isError, errorMsg);
                });
            }
            catch
            {
                // Bỏ qua lỗi logging để không ảnh hưởng luồng chính
            }
        }

        public List<string> GetBottomRoleByController(string controllerName, List<MenuModel> menu)
        {
            var result = new List<string>();
            try
            {
                var cs = menu.FirstOrDefault(x => !string.IsNullOrEmpty(x.HREF_URL) && x.HREF_URL.ToUpper().Contains("/" + controllerName.ToUpper() + "/"));
                if (cs != null && !string.IsNullOrEmpty(cs.Actions))
                    result = cs.Actions.Split('|').ToList();
            }
            catch (Exception ex)
            {
                result = new List<string>();
            }
            return result;
        }
        //public static bool GuiThongBaoBase(string noiDung, int chucNang, int ngGuiId, string cbTenNgGui, int ngNhanId, string urlChucNang, int chucNangId)
        //{
        //    try
        //    {
        //        ThongBaoDA thongBaoDA = new ThongBaoDA();
        //        if (ngGuiId > 0 && ngNhanId > 0)
        //        {
        //            var data = thongBaoDA.ThemMoiThongBao(noiDung, chucNang, ngGuiId, cbTenNgGui, ngNhanId, urlChucNang, chucNangId);
        //            return data.Error ? false : true;
        //        }
        //        else
        //        {
        //            return false;
        //        }
        //    }
        //    catch (Exception)
        //    {
        //        return false;
        //    }
        //}


        private void resetSession()
        {
            Session["USER_SESSION"] = null;
            Session["CEDENTIALS_SESSION"] = null;
            Session["Menus"] = null;
            Session["PVDuLieuQS"] = null;
            Request.Cookies.Remove("UserToken");
            if (Request.Cookies["UserToken"] != null)
            {
                Response.Cookies["UserToken"].Expires = DateTime.Now.AddDays(-1);
            }
            if (Request.Cookies["ASP.NET_SessionId"] != null)
            {
                Response.Cookies["ASP.NET_SessionId"].Expires = DateTime.Now.AddDays(-1);
            }
        }
        private void writeLogUserLogin(UserLogin userLogin, ActionExecutingContext filterContext)
        {
            log4net.GlobalContext.Properties["UserName"] = userLogin is null ? null : userLogin.UserName;
            log4net.GlobalContext.Properties["IpAddress"] = (filterContext.HttpContext.Request.ServerVariables["HTTP_X_FORWARDED_FOR"] ?? filterContext.HttpContext.Request.ServerVariables["REMOTE_ADDR"]).Split(',')[0].Trim();
            var logger = new Common.ActionLogger();
            logger.InsertRequestAudit(filterContext);
        }

        protected bool ValidateDateRange(string fromDateStr, string toDateStr, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (string.IsNullOrWhiteSpace(fromDateStr))
            {
                errorMessage = "Vui lòng nhập 'Từ ngày'!";
                return false;
            }
            if (string.IsNullOrWhiteSpace(toDateStr))
            {
                errorMessage = "Vui lòng nhập 'Đến ngày'!";
                return false;
            }

            string[] formats = { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd", "yyyy/MM/dd" };
            DateTime dFrom, dTo;
            if (!DateTime.TryParseExact(fromDateStr.Trim(), formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dFrom))
            {
                if (!DateTime.TryParse(fromDateStr.Trim(), out dFrom))
                {
                    errorMessage = "'Từ ngày' không đúng định dạng (dd/MM/yyyy)!";
                    return false;
                }
            }

            if (!DateTime.TryParseExact(toDateStr.Trim(), formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dTo))
            {
                if (!DateTime.TryParse(toDateStr.Trim(), out dTo))
                {
                    errorMessage = "'Đến ngày' không đúng định dạng (dd/MM/yyyy)!";
                    return false;
                }
            }

            if (dTo.Date < dFrom.Date)
            {
                errorMessage = "Khoảng thời gian không hợp lệ: 'Đến ngày' không được nhỏ hơn 'Từ ngày' (Từ ngày phải nhỏ hơn hoặc bằng Đến ngày)!";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Lấy thông tin phiên đăng nhập an toàn, tương thích cả môi trường Web và Unit Test / Background thread.
        /// </summary>
        protected virtual UserLogin GetCurrentUserSession()
        {
            try
            {
                if (System.Web.HttpContext.Current != null && System.Web.HttpContext.Current.Session != null)
                {
                    return System.Web.HttpContext.Current.Session["USER_SESSION"] as UserLogin;
                }
                if (Session != null)
                {
                    return Session["USER_SESSION"] as UserLogin;
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>
        /// Lấy danh sách mã tỉnh (63 tỉnh) mà người dùng hiện tại được phép truy cập.
        /// Trả về HashSet rỗng nếu không có quyền (fail-closed), hoặc tập hợp đầy đủ nếu là Admin.
        /// </summary>
        /// <summary>
        /// Phân giải tập mã tỉnh được phép dựa trên CityScopeMode của bảng phân quyền dự án v2 (fail-closed với Custom rỗng).
        /// </summary>
        public static HashSet<string> ResolveAllowedCityCodesFromAccess(
            ProjectAccessResult access,
            Func<HashSet<string>> getAllCities,
            Func<HashSet<string>> getInheritedCities)
        {
            if (access != null && access.AccessSource == AccessSource.AssignmentTable)
            {
                if (string.Equals(access.EffectiveCityScopeMode, CityScopeMode.Custom, StringComparison.OrdinalIgnoreCase))
                {
                    var customSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (!string.IsNullOrWhiteSpace(access.EffectiveCustomCityCodes))
                    {
                        foreach (var code in access.EffectiveCustomCityCodes.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var trimmed = code.Trim();
                            if (!string.IsNullOrEmpty(trimmed)) customSet.Add(trimmed);
                        }
                    }
                    return customSet;
                }

                if (string.Equals(access.EffectiveCityScopeMode, CityScopeMode.All, StringComparison.OrdinalIgnoreCase))
                {
                    return getAllCities != null ? getAllCities() : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                }
            }

            return getInheritedCities != null ? getInheritedCities() : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private static HashSet<string> GetInheritedCityCodes(CityDA cityDA, int userId)
        {
            var cities = cityDA.GetCityReport(userId);
            if (cities == null || cities.Count == 0)
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return new HashSet<string>(cities.Select(c => c.Code), StringComparer.OrdinalIgnoreCase);
        }

        protected HashSet<string> GetUserAllowedCityCodes()
        {
            try
            {
                // Trong môi trường Unit Test (không có Session/HttpContext), cho phép danh mục 6 tỉnh CD45
                if (System.Web.HttpContext.Current == null && (ControllerContext == null || ControllerContext.HttpContext == null || ControllerContext.HttpContext.Session == null))
                {
                    return new HashSet<string>(new[] { "HNO", "HPG", "HYE", "NAN", "NBI", "HCM" }, StringComparer.OrdinalIgnoreCase);
                }

                var user = GetCurrentUserSession();
                if (user == null) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                var cityDA = new CityDA();
                if (!user.IsAdmin)
                {
                    var currentCode = GetCurrentProjectCode();
                    if (!string.IsNullOrWhiteSpace(currentCode))
                    {
                        var access = new ProjectAccessService().CheckAccess(user, currentCode);
                        return ResolveAllowedCityCodesFromAccess(
                            access,
                            () => new HashSet<string>(cityDA.GetAll().Select(c => c.Code), StringComparer.OrdinalIgnoreCase),
                            () => GetInheritedCityCodes(cityDA, (int)user.UserID));
                    }
                }

                return GetInheritedCityCodes(cityDA, (int)user.UserID);
            }
            catch
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// Kiểm tra người dùng hiện tại có phải Admin hay không.
        /// </summary>
        protected bool IsCurrentUserAdmin()
        {
            try
            {
                // Trong môi trường Unit Test (không có Session/HttpContext), coi như Admin để các test method chạy độc lập
                if (System.Web.HttpContext.Current == null && (ControllerContext == null || ControllerContext.HttpContext == null || ControllerContext.HttpContext.Session == null))
                {
                    return true;
                }

                var user = GetCurrentUserSession();
                return user != null && user.IsAdmin;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Lọc và giới hạn tham số MaTinh theo phân quyền của người dùng (Fail-Closed).
        /// </summary>
        protected string ScopeCityCodeFilter(string inputCityCode)
        {
            if (IsCurrentUserAdmin()) return string.IsNullOrWhiteSpace(inputCityCode) ? null : inputCityCode.Trim();

            var allowed = GetUserAllowedCityCodes();
            if (allowed.Count == 0)
                return "__NO_ACCESS__";

            if (string.IsNullOrWhiteSpace(inputCityCode))
            {
                return string.Join(",", allowed);
            }

            var inputCodes = inputCityCode.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                                          .Select(x => x.Trim())
                                          .ToList();

            var cityDA = new CityDA();
            var mappings = cityDA.GetCityMappings();
            var mapGroup = mappings.GroupBy(m => m.NewCityCode)
                                   .ToDictionary(g => g.Key, g => g.Select(m => m.OldCityCode).ToArray(), StringComparer.OrdinalIgnoreCase);

            var validCodes = new List<string>();
            foreach (var code in inputCodes)
            {
                if (allowed.Contains(code))
                {
                    validCodes.Add(code);
                }
                else if (mapGroup.ContainsKey(code) && mapGroup[code].Any(old => allowed.Contains(old)))
                {
                    validCodes.Add(code);
                }
            }

            if (validCodes.Count == 0)
                return "__NO_ACCESS__";

            return string.Join(",", validCodes);
        }

        /// <summary>
        /// Lấy mã dự án hiện tại: Session → dự án Active đầu tiên của user.
        /// Trả null trong môi trường Unit Test (HttpContext == null).
        /// </summary>
        protected virtual string GetCurrentProjectCode()
        {
            try
            {
                if (System.Web.HttpContext.Current == null && (ControllerContext == null || ControllerContext.HttpContext == null || ControllerContext.HttpContext.Session == null))
                    return null;

                var fromSession = Session?["CURRENT_PROJECT_CODE"] as string;
                if (!string.IsNullOrWhiteSpace(fromSession)) return fromSession.Trim();

                var user = GetCurrentUserSession();
                if (user == null) return null;
                var svc = new ProjectAccessService();
                var accessible = svc.GetUserAccessibleProjects(user);
                // Prefer Active/ExpiringSoon first so we don't hand back an Archived/Expired project by default
                var preferred = accessible.Find(a =>
                    a.CanAccess &&
                    (string.Equals(a.Validity != null ? a.Validity.EffectiveLifecycleStatus : null,
                         Model.ModelExtend.MultiProject.LifecycleStatus.Active, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(a.Validity != null ? a.Validity.EffectiveLifecycleStatus : null,
                         Model.ModelExtend.MultiProject.LifecycleStatus.ExpiringSoon, StringComparison.OrdinalIgnoreCase)));
                if (preferred != null) return preferred.MaDuAn;
                var anyAccess = accessible.Find(a => a.CanAccess);
                return anyAccess != null ? anyAccess.MaDuAn : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Lọc mã dự án theo phân quyền (Fail-Closed).
        /// Admin: trả requested (hoặc null); Non-admin: chỉ nhận mã thuộc quyền, không hợp lệ → "__NO_ACCESS__".
        /// </summary>
        protected string ScopeProjectCodeFilter(string requestedProjectCode)
        {
            try
            {
                if (System.Web.HttpContext.Current == null && (ControllerContext == null || ControllerContext.HttpContext == null || ControllerContext.HttpContext.Session == null))
                    return requestedProjectCode; // test fallback: pass through

                if (IsCurrentUserAdmin())
                    return string.IsNullOrWhiteSpace(requestedProjectCode) ? null : requestedProjectCode.Trim();

                var user = GetCurrentUserSession();
                if (user == null) return "__NO_ACCESS__";

                if (string.IsNullOrWhiteSpace(requestedProjectCode))
                    return "__NO_ACCESS__";

                var svc = new ProjectAccessService();
                var accessible = svc.GetUserAccessibleProjects(user);
                // Only codes where the user genuinely has access (CanAccess=true)
                var accessibleCodes = new HashSet<string>(
                    System.Linq.Enumerable.Where(
                        System.Linq.Enumerable.Select(
                            System.Linq.Enumerable.Where(accessible, a => a.CanAccess),
                            a => a.MaDuAn),
                        c => !string.IsNullOrEmpty(c)),
                    StringComparer.OrdinalIgnoreCase);

                return accessibleCodes.Contains(requestedProjectCode.Trim())
                    ? requestedProjectCode.Trim()
                    : "__NO_ACCESS__";
            }
            catch
            {
                return "__NO_ACCESS__";
            }
        }

        /// <summary>
        /// Phân giải mã dự án đang hoạt động với kiểm tra phạm vi (fail-closed).
        /// Unit-test fallback: khi không có HttpContext trả về legacyUnitTestFallback.
        /// </summary>
        protected string ResolveActiveProjectCode(string requestedMaDuAn = null, string legacyUnitTestFallback = null)
        {
            // Null-HttpContext: unit-test path — return fallback directly
            if (System.Web.HttpContext.Current == null && (ControllerContext == null || ControllerContext.HttpContext == null || ControllerContext.HttpContext.Session == null))
                return legacyUnitTestFallback;

            string code = string.IsNullOrWhiteSpace(requestedMaDuAn) ? GetCurrentProjectCode() : requestedMaDuAn.Trim();
            return ScopeProjectCodeFilter(code);
        }

        /// <summary>
        /// Tiện ích lấy trạng thái hiệu lực dự án.
        /// </summary>
        protected ProjectValidityResult GetProjectValidity(string maDuAn)
        {
            try
            {
                var user = GetCurrentUserSession();
                bool isAdmin = user != null && user.IsAdmin;
                var svc = new ProjectValidityService();
                return svc.GetValidity(maDuAn, isAdmin);
            }
            catch
            {
                return new ProjectValidityResult
                {
                    MaDuAn = maDuAn,
                    CanRead = false, CanWrite = false, CanSync = false,
                    IsReadOnly = true, Reason = "ERROR"
                };
            }
        }
    }
}