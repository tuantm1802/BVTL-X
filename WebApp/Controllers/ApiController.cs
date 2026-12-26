using ClosedXML.Excel;
using Common;
using Common.Common;
using Common.ICommon;
using Data.Admin;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.Model;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web;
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

        // ── DAS-17: Bulk API Import (no token) & Upload Data Dictionary CSV ─────────

        private const int MaxImportFileBytes = 5 * 1024 * 1024;
        private static readonly HashSet<string> ForbiddenExcelTokenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "token", "tokenapi", "plaintoken", "plaintokenapi", "api_token", "apitoken", "redcaptoken"
        };

        [HttpGet]
        public ActionResult DownloadApiImportTemplate()
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("Apis");
                string[] headers = { "MaDuAn", "Api_Code", "NameSyncdata", "HrefApi", "ExportMode", "FormNames", "ReportId", "FilterLogic", "TimeReCall", "IsActive" };
                for (int c = 0; c < headers.Length; c++)
                {
                    var cell = ws.Cell(1, c + 1);
                    cell.Value = headers[c];
                    cell.Style.Font.Bold = true;
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF");
                }

                ws.Cell(2, 1).Value = "DEMO_P2";
                ws.Cell(2, 2).Value = "DEMO_P2_MAIN";
                ws.Cell(2, 3).Value = "API chính dự án DEMO_P2";
                ws.Cell(2, 4).Value = "https://redcap.example.org/api/";
                ws.Cell(2, 5).Value = "RECORD";
                ws.Cell(2, 6).Value = "";
                ws.Cell(2, 7).Value = "";
                ws.Cell(2, 8).Value = "";
                ws.Cell(2, 9).Value = 60;
                ws.Cell(2, 10).Value = "false";
                ws.Columns().AdjustToContents();

                var note = wb.Worksheets.Add("LuuY");
                note.Cell(1, 1).Value = "KHÔNG nhập Token API vào tệp Excel/CSV import.";
                note.Cell(2, 1).Value = "API mới tạo sẽ ở trạng thái 'Chờ nhập token' (IsActive = false) cho tới khi Admin nhập token và chạy Discover/SaveApi.";
                note.Cell(3, 1).Value = "ExportMode hợp lệ: RECORD hoặc REPORT (REPORT bắt buộc phải có ReportId).";
                note.Columns().AdjustToContents();

                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Mau_Import_API_DAS.xlsx");
                }
            }
        }

        public static ProjectOperationResult<List<ApiBulkImportRowDto>> ParseApiImportExcel(Stream stream)
        {
            if (stream == null)
                return ProjectOperationResult<List<ApiBulkImportRowDto>>.Fail("INVALID_IMPORT_FILE", "Không đọc được tệp Excel.");

            using (var wb = new XLWorkbook(stream))
            {
                var ws = wb.Worksheets.FirstOrDefault();
                if (ws == null)
                    return ProjectOperationResult<List<ApiBulkImportRowDto>>.Fail("INVALID_IMPORT_FILE", "Tệp Excel không có sheet dữ liệu.");

                var lastRow = ws.LastRowUsed()?.RowNumber() ?? 0;
                var lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
                if (lastRow < 2 || lastCol < 1)
                    return ProjectOperationResult<List<ApiBulkImportRowDto>>.Fail("INVALID_IMPORT_FILE", "Tệp Excel phải có dòng tiêu đề và ít nhất 1 dòng dữ liệu.");

                var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int c = 1; c <= lastCol; c++)
                {
                    var key = (ws.Cell(1, c).GetString() ?? string.Empty).Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(key) && !headerMap.ContainsKey(key))
                        headerMap[key] = c;
                }

                var tokenCols = headerMap.Where(kv => ForbiddenExcelTokenHeaders.Contains(kv.Key)).Select(kv => kv.Value).ToList();
                foreach (var tc in tokenCols)
                {
                    for (int r = 2; r <= lastRow; r++)
                    {
                        if (!string.IsNullOrWhiteSpace(ws.Cell(r, tc).GetString()))
                        {
                            return ProjectOperationResult<List<ApiBulkImportRowDto>>.Fail(
                                "TOKEN_NOT_ALLOWED_IN_IMPORT_FILE",
                                "Tệp import hàng loạt KHÔNG được phép chứa giá trị Token API. Vui lòng xóa cột token và nhập token trực tiếp trên giao diện sau khi import.");
                        }
                    }
                }

                Func<string[], int> find = names =>
                {
                    foreach (var n in names)
                    {
                        int col;
                        if (headerMap.TryGetValue(n, out col)) return col;
                    }
                    return -1;
                };

                int cMaDuAn = find(new[] { "maduan", "ma_du_an" });
                int cApiCode = find(new[] { "api_code", "apicode" });
                int cName = find(new[] { "namesyncdata", "name", "ten_api" });
                int cHref = find(new[] { "hrefapi", "url", "href_api" });
                int cExportMode = find(new[] { "exportmode", "export_mode" });
                int cForms = find(new[] { "formnames", "form_names", "forms" });
                int cReportId = find(new[] { "reportid", "report_id" });
                int cFilter = find(new[] { "filterlogic", "filter_logic" });
                int cTime = find(new[] { "timerecall", "timeloop", "time_recall" });
                int cActive = find(new[] { "isactive", "is_active" });

                if (cMaDuAn < 0 || cApiCode < 0 || cHref < 0)
                    return ProjectOperationResult<List<ApiBulkImportRowDto>>.Fail(
                        "MISSING_REQUIRED_COLUMNS",
                        "Thiếu cột bắt buộc (MaDuAn, Api_Code, HrefApi) trong tệp Excel.");

                Func<int, int, string> cell = (row, col) => col > 0 ? (ws.Cell(row, col).GetString() ?? string.Empty).Trim() : null;

                var list = new List<ApiBulkImportRowDto>();
                for (int r = 2; r <= lastRow; r++)
                {
                    var maDuAn = cell(r, cMaDuAn);
                    var apiCode = cell(r, cApiCode);
                    var href = cell(r, cHref);
                    if (string.IsNullOrWhiteSpace(maDuAn) && string.IsNullOrWhiteSpace(apiCode) && string.IsNullOrWhiteSpace(href))
                        continue;

                    int? timeVal = null;
                    var rawTime = cell(r, cTime);
                    if (!string.IsNullOrWhiteSpace(rawTime) && int.TryParse(rawTime, out int tParsed))
                        timeVal = tParsed;

                    bool? activeVal = null;
                    var rawActive = cell(r, cActive);
                    if (!string.IsNullOrWhiteSpace(rawActive))
                    {
                        var norm = rawActive.ToLowerInvariant();
                        activeVal = norm == "1" || norm == "true" || norm == "yes" || norm == "y";
                    }

                    list.Add(new ApiBulkImportRowDto
                    {
                        RowNumber = r,
                        MaDuAn = string.IsNullOrWhiteSpace(maDuAn) ? null : maDuAn,
                        Api_Code = string.IsNullOrWhiteSpace(apiCode) ? null : apiCode,
                        NameSyncdata = string.IsNullOrWhiteSpace(cell(r, cName)) ? null : cell(r, cName),
                        HrefApi = string.IsNullOrWhiteSpace(href) ? null : href,
                        ExportMode = string.IsNullOrWhiteSpace(cell(r, cExportMode)) ? null : cell(r, cExportMode),
                        FormNames = string.IsNullOrWhiteSpace(cell(r, cForms)) ? null : cell(r, cForms),
                        ReportId = string.IsNullOrWhiteSpace(cell(r, cReportId)) ? null : cell(r, cReportId),
                        FilterLogic = string.IsNullOrWhiteSpace(cell(r, cFilter)) ? null : cell(r, cFilter),
                        TimeReCall = timeVal,
                        IsActive = activeVal
                    });
                }

                return ProjectOperationResult<List<ApiBulkImportRowDto>>.Ok(list);
            }
        }

        [HttpPost]
        public ActionResult ImportApisFile(HttpPostedFileBase file)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            if (file == null || file.ContentLength <= 0)
                return StatusJson(400, false, "FILE_REQUIRED", "Vui lòng chọn tệp Excel (.xlsx) hoặc CSV (.csv).", null);
            if (file.ContentLength > MaxImportFileBytes)
                return StatusJson(400, false, "FILE_TOO_LARGE", "Tệp vượt quá giới hạn 5 MB.", null);

            var ext = (Path.GetExtension(file.FileName) ?? string.Empty).ToLowerInvariant();
            if (ext == ".xlsm" || ext == ".xltm")
                return StatusJson(400, false, "MACRO_FILE_BLOCKED", "Không chấp nhận tệp Excel chứa macro (.xlsm/.xltm).", null);

            ProjectOperationResult<List<ApiBulkImportRowDto>> parsed;
            if (ext == ".xlsx")
            {
                parsed = ParseApiImportExcel(file.InputStream);
            }
            else if (ext == ".csv")
            {
                using (var sr = new StreamReader(file.InputStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                {
                    parsed = RedcapCsvParser.ParseApiImportCsv(sr.ReadToEnd());
                }
            }
            else
            {
                return StatusJson(400, false, "UNSUPPORTED_EXTENSION", "Chỉ hỗ trợ tệp .xlsx hoặc .csv.", null);
            }

            if (!parsed.Success)
                return StatusJson(400, false, parsed.ErrorCode, parsed.Message, null);

            var user = GetCurrentUserSession();
            var res = _apiRegistryService.ImportApisPendingToken(
                parsed.Data,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, message = res.Message, data = res.Data });
        }

        [HttpPost]
        public ActionResult UploadDataDictionaryCsv(int apiId, HttpPostedFileBase file)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            if (file == null || file.ContentLength <= 0)
                return StatusJson(400, false, "FILE_REQUIRED", "Vui lòng chọn tệp Data Dictionary CSV.", null);
            if (file.ContentLength > MaxImportFileBytes)
                return StatusJson(400, false, "FILE_TOO_LARGE", "Tệp vượt quá giới hạn 5 MB.", null);

            var ext = (Path.GetExtension(file.FileName) ?? string.Empty).ToLowerInvariant();
            if (ext != ".csv")
                return StatusJson(400, false, "UNSUPPORTED_EXTENSION", "Chỉ hỗ trợ tệp .csv chuẩn REDCap Data Dictionary.", null);

            string csvText;
            using (var sr = new StreamReader(file.InputStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                csvText = sr.ReadToEnd();
            }

            var user = GetCurrentUserSession();
            var res = _apiRegistryService.UploadDataDictionaryCsv(
                apiId,
                csvText,
                user != null ? user.UserName : "system",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, message = res.Message, data = res.Data });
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