using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.ModelExtend.MultiProject;
using System.Linq;
using System.Web.Mvc;
using WebApp.Common;

namespace WebApp.Controllers
{
    public class IndicatorController : BaseController
    {
        private readonly IIndicatorEngineService _indicatorService;
        private readonly IGenericDataExplorerRepository _explorerRepo;

        public IndicatorController(
            IIndicatorEngineService indicatorService = null,
            IGenericDataExplorerRepository explorerRepo = null)
        {
            _indicatorService = indicatorService ?? new IndicatorEngineService();
            _explorerRepo = explorerRepo ?? new GenericDataExplorerRepository();
        }

        [HttpGet]
        public ActionResult List(string maDuAn)
        {
            if (!IsCurrentUserAdmin())
                return StatusJson(403, false, "ADMIN_REQUIRED", "Chỉ quản trị viên mới được phép quản lý định nghĩa chỉ số.", null);

            var data = _indicatorService.GetIndicators(maDuAn, activeOnly: false);
            return Json(new { success = true, data }, JsonRequestBehavior.AllowGet);
        }

        [HttpGet]
        public ActionResult GetDictionaryFields(string maDuAn, int? apiId = null)
        {
            if (!IsCurrentUserAdmin())
                return StatusJson(403, false, "ADMIN_REQUIRED", "Chỉ quản trị viên mới được phép xem cấu hình từ điển chỉ số.", null);

            var fields = _explorerRepo.GetLatestDataDictionary(maDuAn, apiId)
                .Select(f => new
                {
                    f.FieldName,
                    FieldLabel = !string.IsNullOrWhiteSpace(f.FieldLabel) ? f.FieldLabel : f.FieldName,
                    f.FieldType,
                    f.FormName,
                    f.ChoicesJson
                }).ToList();

            return Json(new { success = true, data = fields }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        public ActionResult Save(IndicatorUpsertRequest request)
        {
            if (!IsCurrentUserAdmin())
                return StatusJson(403, false, "ADMIN_REQUIRED", "Chỉ quản trị viên mới được phép lưu chỉ số.", null);

            var user = GetCurrentUserSession();
            var res = _indicatorService.SaveIndicator(
                request,
                user != null ? user.UserName : "ADMIN",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, message = res.Message, data = res.Data });
        }

        [HttpPost]
        public ActionResult Delete(string maDuAn, string indicatorCode)
        {
            if (!IsCurrentUserAdmin())
                return StatusJson(403, false, "ADMIN_REQUIRED", "Chỉ quản trị viên mới được phép xóa chỉ số.", null);

            var user = GetCurrentUserSession();
            var res = _indicatorService.DeleteIndicator(
                maDuAn, indicatorCode,
                user != null ? user.UserName : "ADMIN",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, message = res.Message });
        }

        [HttpPost]
        public ActionResult Preview(IndicatorPreviewRequest request)
        {
            if (!IsCurrentUserAdmin())
                return StatusJson(403, false, "ADMIN_REQUIRED", "Chỉ quản trị viên mới được phép xem thử chỉ số.", null);

            if (request == null || request.Draft == null)
                return StatusJson(400, false, "VALIDATION_ERROR", "Thiếu thông tin chỉ số xem thử.", null);

            var res = _indicatorService.PreviewIndicator(request.Draft, request.Query, GetCurrentUserSession());
            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, data = res.Data });
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult Compute(IndicatorQueryRequest request)
        {
            if (request == null)
                return StatusJson(400, false, "VALIDATION_ERROR", "Thiếu yêu cầu tính chỉ số.", null);

            var res = _indicatorService.ComputeIndicator(request, GetCurrentUserSession());
            if (!res.Success)
                return StatusJson(res.ErrorCode == "UNIT_SCOPE_EMPTY" ? 403 : 400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, data = res.Data });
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
            catch { return null; }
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
