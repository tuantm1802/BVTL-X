using ClosedXML.Excel;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.ModelExtend.MultiProject;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Mvc;
using WebApp.Common;

namespace WebApp.Controllers
{
    public class GenericReportController : BaseController
    {
        private readonly IGenericReportService _reportService;

        public GenericReportController(IGenericReportService reportService = null)
        {
            _reportService = reportService ?? new GenericReportService();
        }

        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult Index()
        {
            return View();
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult List(string maDuAn = null)
        {
            string scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "DEMO_P2");
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            var data = _reportService.GetReports(scoped, activeOnly: !IsCurrentUserAdmin());
            return Json(new { success = true, maDuAn = scoped, isAdmin = IsCurrentUserAdmin(), data }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult Run(ReportRunRequest request)
        {
            if (request == null) return StatusJson(400, false, "VALIDATION_ERROR", "Thiếu tham số chạy báo cáo.", null);
            string scoped = ResolveActiveProjectCode(request.MaDuAn, legacyUnitTestFallback: request.MaDuAn);
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            request.MaDuAn = scoped;
            var res = _reportService.RunReport(request, GetCurrentUserSession());
            if (!res.Success)
                return StatusJson(res.ErrorCode == "UNIT_SCOPE_EMPTY" ? 403 : 400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, data = res.Data });
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult ExportExcel(string maDuAn, string reportCode, string periodType = null, string periodKey = null)
        {
            string scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: maDuAn);
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            var res = _reportService.RunReport(new ReportRunRequest
            {
                MaDuAn = scoped,
                ReportCode = reportCode,
                PeriodType = periodType,
                PeriodKey = periodKey
            }, GetCurrentUserSession());

            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            string templatePath = null;
            if (!string.IsNullOrWhiteSpace(res.Data.TemplateFilePath))
            {
                try
                {
                    var root = Server != null ? Server.MapPath("~/App_Data/ReportTemplates") : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "App_Data", "ReportTemplates");
                    var candidate = Path.GetFullPath(Path.Combine(root, Path.GetFileName(res.Data.TemplateFilePath)));
                    if (candidate.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(candidate))
                        templatePath = candidate;
                }
                catch { }
            }

            var bytes = BuildExcelBytes(res.Data, templatePath);
            string fileName = $"Report_{scoped}_{reportCode}_{res.Data.PeriodKey}_{DateTime.Now:yyyyMMddHHmm}.xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        [HttpPost]
        public ActionResult Save(ReportUpsertRequest request)
        {
            if (!IsCurrentUserAdmin())
                return StatusJson(403, false, "ADMIN_REQUIRED", "Chỉ quản trị viên mới được phép lưu mẫu báo cáo.", null);

            var user = GetCurrentUserSession();
            var res = _reportService.SaveReport(request, user?.UserName ?? "ADMIN", user?.UserID, GetClientIpAddress());
            if (!res.Success)
                return StatusJson(400, false, res.ErrorCode, res.Message, null);

            return Json(new { success = true, message = res.Message, data = res.Data });
        }

        [HttpPost]
        public ActionResult UploadTemplate(HttpPostedFileBase file)
        {
            if (!IsCurrentUserAdmin())
                return StatusJson(403, false, "ADMIN_REQUIRED", "Chỉ quản trị viên mới được phép tải file mẫu.", null);
            if (file == null || file.ContentLength == 0)
                return StatusJson(400, false, "EMPTY_FILE", "Vui lòng chọn file .xlsx.", null);
            if (file.ContentLength > 10 * 1024 * 1024)
                return StatusJson(400, false, "FILE_TOO_LARGE", "File mẫu vượt quá 10 MB.", null);

            var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
            if (ext == ".xlsm" || ext == ".xltm")
                return StatusJson(400, false, "TEMPLATE_MACRO_BLOCKED", "Không cho phép tải lên file mẫu chứa macro (.xlsm/.xltm).", null);
            if (ext != ".xlsx")
                return StatusJson(400, false, "INVALID_EXTENSION", "Chỉ hỗ trợ file mẫu .xlsx.", null);

            var root = Server.MapPath("~/App_Data/ReportTemplates");
            Directory.CreateDirectory(root);
            string safeName = "tpl_" + DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Path.GetFileName(file.FileName).Replace(" ", "_");
            string fullPath = Path.Combine(root, safeName);
            file.SaveAs(fullPath);

            return Json(new { success = true, fileName = safeName, message = "Đã tải lên mẫu " + safeName });
        }

        [HttpPost]
        public ActionResult Delete(string maDuAn, string reportCode)
        {
            if (!IsCurrentUserAdmin())
                return StatusJson(403, false, "ADMIN_REQUIRED", "Chỉ quản trị viên mới được phép xóa báo cáo.", null);

            var user = GetCurrentUserSession();
            var res = _reportService.DeleteReport(maDuAn, reportCode, user?.UserName ?? "ADMIN", user?.UserID, GetClientIpAddress());
            return Json(new { success = res.Success, message = res.Message });
        }

        public static byte[] BuildExcelBytes(ReportExecutionResultDto exec, string templatePath = null)
        {
            if (!string.IsNullOrWhiteSpace(templatePath))
            {
                if (GenericReportService.IsMacroTemplate(templatePath))
                    throw new InvalidOperationException("TEMPLATE_MACRO_BLOCKED: Không hỗ trợ file mẫu .xlsm/.xltm.");

                if (System.IO.File.Exists(templatePath))
                {
                    var valMap = exec.IndicatorRows.ToDictionary(
                        r => r.IndicatorCode,
                        r => r.Value.HasValue ? r.Value.Value.ToString("0.####") : "",
                        StringComparer.OrdinalIgnoreCase);

                    using (var wb = new XLWorkbook(templatePath))
                    {
                        foreach (var ws in wb.Worksheets)
                        {
                            foreach (var cell in ws.CellsUsed())
                            {
                                var text = cell.GetString();
                                if (string.IsNullOrEmpty(text) || !text.Contains("{{")) continue;

                                text = text.Replace("{{PROJECT}}", GenericDataExplorerService.SanitizeFormulaCell(exec.MaDuAn ?? ""));
                                text = text.Replace("{{PERIOD}}", GenericDataExplorerService.SanitizeFormulaCell(exec.PeriodLabel ?? exec.PeriodKey ?? ""));
                                text = Regex.Replace(text, @"\{\{IND:([A-Za-z0-9_.\-]+)\}\}", m =>
                                {
                                    string c = m.Groups[1].Value;
                                    string v;
                                    return valMap.TryGetValue(c, out v) ? GenericDataExplorerService.SanitizeFormulaCell(v) : "";
                                });
                                cell.Value = text;
                            }
                        }
                        using (var ms = new MemoryStream())
                        {
                            wb.SaveAs(ms);
                            return ms.ToArray();
                        }
                    }
                }
            }

            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("BaoCao");
                ws.Cell(1, 1).Value = GenericDataExplorerService.SanitizeFormulaCell(exec.ReportName ?? exec.ReportCode);
                ws.Cell(1, 1).Style.Font.Bold = true;
                ws.Cell(2, 1).Value = "Dự án: " + (exec.MaDuAn ?? "") + " | Kỳ: " + (exec.PeriodLabel ?? exec.PeriodKey ?? "");

                if (string.Equals(exec.SourceType, "SQL_VIEW", StringComparison.OrdinalIgnoreCase))
                {
                    int col = 1;
                    foreach (var cName in exec.Columns)
                        ws.Cell(4, col++).Value = GenericDataExplorerService.SanitizeFormulaCell(cName);
                    ws.Range(4, 1, 4, Math.Max(1, exec.Columns.Count)).Style.Font.Bold = true;

                    int row = 5;
                    foreach (var r in exec.TableRows)
                    {
                        col = 1;
                        foreach (var cName in exec.Columns)
                        {
                            object v;
                            r.TryGetValue(cName, out v);
                            ws.Cell(row, col++).Value = GenericDataExplorerService.SanitizeFormulaCell(v?.ToString() ?? "");
                        }
                        row++;
                    }
                }
                else
                {
                    ws.Cell(4, 1).Value = "Mã chỉ số";
                    ws.Cell(4, 2).Value = "Tên chỉ số";
                    ws.Cell(4, 3).Value = "Loại";
                    ws.Cell(4, 4).Value = "Giá trị";
                    ws.Cell(4, 5).Value = "Tử số";
                    ws.Cell(4, 6).Value = "Mẫu số";
                    ws.Range(4, 1, 4, 6).Style.Font.Bold = true;

                    int row = 5;
                    foreach (var r in exec.IndicatorRows)
                    {
                        ws.Cell(row, 1).Value = GenericDataExplorerService.SanitizeFormulaCell(r.IndicatorCode);
                        ws.Cell(row, 2).Value = GenericDataExplorerService.SanitizeFormulaCell(r.IndicatorName);
                        ws.Cell(row, 3).Value = GenericDataExplorerService.SanitizeFormulaCell(r.AggType);
                        ws.Cell(row, 4).Value = r.Value.HasValue ? (object)r.Value.Value : "";
                        ws.Cell(row, 5).Value = r.Numerator.HasValue ? (object)r.Numerator.Value : "";
                        ws.Cell(row, 6).Value = r.Denominator.HasValue ? (object)r.Denominator.Value : "";
                        row++;
                    }
                }

                ws.Columns().AdjustToContents(1, 40);
                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    return ms.ToArray();
                }
            }
        }

        protected virtual string GetClientIpAddress()
        {
            try
            {
                if (Request == null) return null;
                var forwarded = Request.ServerVariables["HTTP_X_FORWARDED_FOR"];
                if (!string.IsNullOrWhiteSpace(forwarded)) return forwarded.Split(',')[0].Trim();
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
