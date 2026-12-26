using Common;
using Common.Common;
using Common.ICommon;
using Data.Admin;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.ModelExtend.MultiProject;
using Model.Model;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;

namespace WebApp.Controllers
{
    public class ApiController : BaseController
    {
        readonly IApiDA _ApiDA;
        readonly ISysLogDA _sysLogDA;
        readonly IApiRegistryService _apiRegistryService;
        readonly ISecretProtector _secretProtector;
        readonly IRedcapDiscoveryService _redcapDiscoveryService;
        BaseController _helperController = new BaseController();

        public ApiController(
            IApiDA apiDA = null,
            ISysLogDA sysLogDA = null,
            IApiRegistryService apiRegistryService = null,
            ISecretProtector secretProtector = null,
            IRedcapDiscoveryService redcapDiscoveryService = null)
        {
            _ApiDA = apiDA ?? new ApiDA();
            _sysLogDA = sysLogDA ?? new SysLogDA();
            _secretProtector = secretProtector ?? new SecretProtector();
            _apiRegistryService = apiRegistryService ?? new ApiRegistryService(null, _secretProtector, null);
            _redcapDiscoveryService = redcapDiscoveryService ?? new Data.MultiProject.RedcapDiscoveryService(null, null, null, _secretProtector);
        }

        // GET: Api
        [HasCredential(ControllerName = "Api")]
        public ActionResult Index()
        {
            if (!IsCurrentUserAdmin())
                return Redirect("/ErrorPage/Error404");
            return View();
        }
        
        /// <summary>
        /// Tìm kiếm api (đã che TokenApi)
        /// </summary>
        [HttpPost]
        public ActionResult GetAll(ModelSearch modelSearch)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            ObjectMessage obj = new ObjectMessage
            {
                Error = false
            };
            try
            {
                int totalItems = 0;
                var data = _ApiDA.GetAllByPage(modelSearch);
                if (data != null && data.Count > 0)
                {
                    totalItems = data.FirstOrDefault().TotalRow;
                    foreach (var item in data)
                    {
                        item.TokenApi = _secretProtector.Mask(item.TokenApi);
                    }
                }
                AddLog("Lấy dữ liệu theo trang bảng api( keyword: " + modelSearch?.KeyWord + ", page: " + modelSearch?.currentPage + ") thành công.");
                return Json(new { data = data, totalItems = totalItems, Error = false, Title = "Lấy dữ liệu thành công." });
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = _secretProtector.RedactText(ex.Message);
                AddLog("Lấy dữ liệu theo trang bảng api lỗi: " + obj.Title);
                return Json(obj);
            }
        }

        /// <summary>
        /// Lấy danh sách quyền
        /// </summary>
        [HttpPost]
        public ActionResult GetBottomAction()
        {
            ObjectMessage obj = new ObjectMessage
            {
                Error = false
            };
            try
            {
                var menu = Session["Menus"] as List<MenuModel>;
                var controllerName = Request.RequestContext.RouteData.GetRequiredString("controller");
                var bottoms = _helperController.GetBottomRoleByController(controllerName, menu);
                AddLog("Lấy danh sách các botom được thực hiện trên from api thành công.");
                return Json(new { Buttoms = bottoms, Error = false, Title = "Lấy dữ liệu thành công." });
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message;
                AddLog("Lấy danh sách các botom được thực hiện trên from api lỗi: " + ex.Message);
                return Json(obj);
            }
        }

        private void AddLog(string content)
        {
            try
            {
                var user = GetCurrentUserSession();
                _sysLogDA.Add(
                    new BVTL_QT_LOG
                    {
                        ControllerName = "API",
                        UserName = user != null ? user.UserName : "Anonymous",
                        DateLog = DateTime.Now,
                        Content = _secretProtector.RedactText(content)
                    });
            }
            catch
            {
            }
        }

        /// <summary>
        /// Lấy dữ liệu theo mã (đã che TokenApi)
        /// </summary>
        [HttpPost]
        public object GetItemByCode(string code)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            try
            {
                var data = _ApiDA.GetItemByCode(code);
                if (data != null)
                {
                    data.TokenApi = _secretProtector.Mask(data.TokenApi);
                }
                AddLog("Lấy dữ liệu theo ID bảng api( code: " + code + ") thành công.");
                return Json(new { Error = false, Title = "Lấy dữ liệu thành công.", data = data });
            }
            catch (Exception ex)
            {
                var msg = _secretProtector.RedactText(ex.Message);
                AddLog("Lấy dữ liệu theo ID bảng api( code: " + code + ") lỗi: " + msg);
                return Json(new { Error = true, Title = msg });
            }
        }

        // ── Multi-Project API Registry v2 (Admin-only, Fail-Closed) ──────────────

        [HttpGet]
        public ActionResult GetRegistry(string maDuAn = null)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var list = _apiRegistryService.GetApisByProject(maDuAn);
            return Json(new { success = true, data = list }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        public ActionResult SaveApi(ApiUpsertRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var res = _apiRegistryService.SaveApi(
                request,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, message = res.Message, data = res.Data });
        }

        [HttpPost]
        public ActionResult DeactivateApi(int apiId)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var res = _apiRegistryService.DeactivateApi(
                apiId,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!res.Success)
                return StatusJson(404, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, message = res.Message });
        }

        [HttpPost]
        public async Task<ActionResult> TestConnection(int? apiId, string hrefApi, string plainToken, int timeoutSeconds = 30)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            ApiConnectionTestResult res;
            if (apiId.HasValue && apiId.Value > 0 && string.IsNullOrWhiteSpace(plainToken))
            {
                res = await _apiRegistryService.TestConnectionAsync(
                    apiId.Value,
                    user != null ? user.UserName : "system",
                    user != null ? (long?)user.UserID : null,
                    GetClientIpAddress());
            }
            else
            {
                res = await _apiRegistryService.TestConnectionRawAsync(hrefApi, plainToken, timeoutSeconds);
            }

            return Json(new { success = res.Success, data = res });
        }

        [HttpPost]
        public async Task<ActionResult> SyncMetadata(int apiId)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var res = await _apiRegistryService.SyncDataDictionaryAndDetectDriftAsync(
                apiId,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, message = res.Message, data = res.Data });
        }

        [HttpPost]
        public async Task<ActionResult> Discover(Model.ModelExtend.MultiProject.RedcapDiscoveryRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var res = await _redcapDiscoveryService.DiscoverAsync(
                request,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, data = res.Data });
        }

        [HttpGet]
        public ActionResult GetDataDictionary(string maDuAn, int apiId)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var fields = _apiRegistryService.GetDataDictionary(maDuAn, apiId);
            return Json(new { success = true, data = fields }, JsonRequestBehavior.AllowGet);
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