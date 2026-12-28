using ClosedXML.Excel;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Mvc;
using WebApp.Common;

namespace WebApp.Controllers
{
    public class GenericExplorerController : BaseController
    {
        private const int DefaultExcelExportLimit = 5000;

        private readonly IGenericDataExplorerService _explorerService;
        private readonly IProjectAccessService _projectAccessService;
        private readonly IProjectUnitScopeService _unitScopeService;

        public GenericExplorerController(
            IGenericDataExplorerService explorerService = null,
            IProjectAccessService projectAccessService = null,
            IProjectUnitScopeService unitScopeService = null)
        {
            _explorerService = explorerService ?? new GenericDataExplorerService();
            _projectAccessService = projectAccessService ?? new ProjectAccessService();
            _unitScopeService = unitScopeService;
        }

        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult Index()
        {
            string scoped;
            List<string> allowedUnits;
            var gate = CheckUnitScopeGate(null, out scoped, out allowedUnits, isPageAction: true);
            if (gate != null) return gate;
            return View();
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult GetSchemaAndFilters(string maDuAn = null, int? apiId = null)
        {
            string scoped;
            List<string> allowedUnits;
            var gate = CheckUnitScopeGate(maDuAn, out scoped, out allowedUnits, isPageAction: false);
            if (gate != null) return gate;
            if (string.IsNullOrWhiteSpace(scoped)) scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "CD45");
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            var page = _explorerService.QueryRecords(new GenericExplorerQuery
            {
                MaDuAn = scoped,
                ApiId = apiId,
                AllowedUnits = allowedUnits,
                PageIndex = 1,
                PageSize = 1
            });

            return Json(new
            {
                success = true,
                data = new
                {
                    page.MaDuAn,
                    page.ApiId,
                    page.ProjectType,
                    page.UnitMappingMode,
                    page.TotalRows,
                    page.Columns,
                    page.AvailableForms,
                    page.AvailableUnits,
                    page.AvailableApis
                }
            }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult QueryData(
            string maDuAn = null,
            int? apiId = null,
            string keyword = null,
            string searchField = null,
            string formFilter = null,
            string selectedFields = null,
            bool showLabels = true,
            string unitFilter = null,
            string completeStatus = null,
            int pageIndex = 1,
            int pageSize = 25)
        {
            string scoped;
            List<string> allowedUnits;
            var gate = CheckUnitScopeGate(maDuAn, out scoped, out allowedUnits, isPageAction: false);
            if (gate != null) return gate;
            if (string.IsNullOrWhiteSpace(scoped)) scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "CD45");
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            // Never trust browser unitFilter outside allowedUnits
            string safeUnitFilter = EnforceUnitFilterWithinScope(unitFilter, allowedUnits);
            if (safeUnitFilter == "__OUT_OF_SCOPE__")
                return StatusJson(403, false, "UNIT_SCOPE_EMPTY", "Đơn vị được chọn nằm ngoài phạm vi phân quyền của bạn.", null);

            var page = _explorerService.QueryRecords(new GenericExplorerQuery
            {
                MaDuAn = scoped,
                ApiId = apiId,
                Keyword = keyword,
                SearchField = searchField,
                FormFilter = formFilter,
                SelectedFields = selectedFields,
                ShowLabels = showLabels,
                UnitFilter = safeUnitFilter,
                AllowedUnits = allowedUnits,
                CompleteStatus = completeStatus,
                PageIndex = pageIndex,
                PageSize = pageSize
            });

            var res = Json(new { success = true, data = page });
            res.MaxJsonLength = int.MaxValue;
            return res;
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult ExportExcel(
            string maDuAn = null,
            int? apiId = null,
            string keyword = null,
            string searchField = null,
            string formFilter = null,
            string selectedFields = null,
            bool showLabels = true,
            string unitFilter = null,
            string completeStatus = null,
            string format = "xlsx")
        {
            string scoped;
            List<string> allowedUnits;
            var gate = CheckUnitScopeGate(maDuAn, out scoped, out allowedUnits, isPageAction: false);
            if (gate != null) return gate;
            if (string.IsNullOrWhiteSpace(scoped)) scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "CD45");
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            string safeUnitFilter = EnforceUnitFilterWithinScope(unitFilter, allowedUnits);
            if (safeUnitFilter == "__OUT_OF_SCOPE__")
                return StatusJson(403, false, "UNIT_SCOPE_EMPTY", "Đơn vị được chọn nằm ngoài phạm vi phân quyền của bạn.", null);

            bool wantCsv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
            int maxExport = wantCsv ? 50000 : DefaultExcelExportLimit;

            // Single-query export (no 26-page loop!)
            var exportPage = _explorerService.ExportRecords(new GenericExplorerQuery
            {
                MaDuAn = scoped,
                ApiId = apiId,
                Keyword = keyword,
                SearchField = searchField,
                FormFilter = formFilter,
                SelectedFields = selectedFields,
                ShowLabels = showLabels,
                UnitFilter = safeUnitFilter,
                AllowedUnits = allowedUnits,
                CompleteStatus = completeStatus
            }, maxExport);

            if (wantCsv || exportPage.TotalRows > DefaultExcelExportLimit)
            {
                var csvBytes = BuildCsvBytes(exportPage);
                string csvName = $"Explorer_{scoped}_{DateTime.Now:yyyyMMdd_HHmm}.csv";
                return File(csvBytes, "text/csv; charset=utf-8", csvName);
            }

            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("DuLieu_REDCap");
                int colIdx = 1;
                ws.Cell(1, colIdx++).Value = "RecordId";
                ws.Cell(1, colIdx++).Value = "EventName";
                ws.Cell(1, colIdx++).Value = "RepeatInstrument";
                ws.Cell(1, colIdx++).Value = "RepeatInstance";
                ws.Cell(1, colIdx++).Value = "Đơn vị (" + (exportPage.UnitMappingMode ?? "None") + ")";
                ws.Cell(1, colIdx++).Value = "Trạng thái";
                ws.Cell(1, colIdx++).Value = "SyncedAt";

                foreach (var c in exportPage.Columns)
                {
                    ws.Cell(1, colIdx++).Value = GenericDataExplorerService.SanitizeFormulaCell(
                        !string.IsNullOrWhiteSpace(c.FieldLabel) ? c.FieldLabel : c.FieldName);
                }

                var headerRange = ws.Range(1, 1, 1, colIdx - 1);
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#4E73DF");
                headerRange.Style.Font.FontColor = XLColor.White;

                int rowIdx = 2;
                foreach (var r in exportPage.Rows)
                {
                    int cIdx = 1;
                    ws.Cell(rowIdx, cIdx++).Value = GenericDataExplorerService.SanitizeFormulaCell(r.RecordId);
                    ws.Cell(rowIdx, cIdx++).Value = GenericDataExplorerService.SanitizeFormulaCell(r.EventName);
                    ws.Cell(rowIdx, cIdx++).Value = GenericDataExplorerService.SanitizeFormulaCell(r.RepeatInstrument);
                    ws.Cell(rowIdx, cIdx++).Value = r.RepeatInstance;
                    ws.Cell(rowIdx, cIdx++).Value = GenericDataExplorerService.SanitizeFormulaCell(r.ResolvedUnit);
                    ws.Cell(rowIdx, cIdx++).Value = GenericDataExplorerService.SanitizeFormulaCell(r.FormCompleteStatus);
                    ws.Cell(rowIdx, cIdx++).Value = r.SyncedAt.HasValue ? r.SyncedAt.Value.ToString("dd/MM/yyyy HH:mm") : string.Empty;

                    foreach (var col in exportPage.Columns)
                    {
                        string val = string.Empty;
                        if (r.Values != null) r.Values.TryGetValue(col.FieldName, out val);
                        ws.Cell(rowIdx, cIdx++).Value = GenericDataExplorerService.SanitizeFormulaCell(val);
                    }
                    rowIdx++;
                }

                ws.Columns().AdjustToContents(1, 50);

                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    string fileName = $"Explorer_{scoped}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";
                    return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
                }
            }
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult GetFreshness(string maDuAn = null)
        {
            string scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "CD45");
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            var data = _explorerService.GetProjectFreshness(scoped);
            return Json(new { success = true, data }, JsonRequestBehavior.AllowGet);
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult GetNotifications(string maDuAn = null, int limit = 20)
        {
            string scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "CD45");
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            var data = _explorerService.GetProjectNotifications(scoped, IsCurrentUserAdmin(), limit);
            return Json(new { success = true, data }, JsonRequestBehavior.AllowGet);
        }

        private static byte[] BuildCsvBytes(GenericExplorerPageResult exportPage)
        {
            var sb = new StringBuilder();
            var headers = new List<string>
            {
                "RecordId", "EventName", "RepeatInstrument", "RepeatInstance",
                "Đơn vị (" + (exportPage.UnitMappingMode ?? "None") + ")",
                "Trạng thái", "SyncedAt"
            };
            foreach (var c in exportPage.Columns)
            {
                headers.Add(!string.IsNullOrWhiteSpace(c.FieldLabel) ? c.FieldLabel : c.FieldName);
            }
            sb.AppendLine(string.Join(",", headers.Select(EscapeCsvCell)));

            foreach (var r in exportPage.Rows)
            {
                var cells = new List<string>
                {
                    r.RecordId,
                    r.EventName,
                    r.RepeatInstrument,
                    r.RepeatInstance.ToString(),
                    r.ResolvedUnit,
                    r.FormCompleteStatus,
                    r.SyncedAt.HasValue ? r.SyncedAt.Value.ToString("dd/MM/yyyy HH:mm") : string.Empty
                };
                foreach (var col in exportPage.Columns)
                {
                    string val = string.Empty;
                    if (r.Values != null) r.Values.TryGetValue(col.FieldName, out val);
                    cells.Add(val);
                }
                sb.AppendLine(string.Join(",", cells.Select(EscapeCsvCell)));
            }

            var preamble = Encoding.UTF8.GetPreamble();
            var body = Encoding.UTF8.GetBytes(sb.ToString());
            var combined = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, combined, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, combined, preamble.Length, body.Length);
            return combined;
        }

        private static string EscapeCsvCell(string value)
        {
            string safe = GenericDataExplorerService.SanitizeFormulaCell(value ?? string.Empty);
            if (safe.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0)
                return "\"" + safe.Replace("\"", "\"\"") + "\"";
            return safe;
        }

        private static string EnforceUnitFilterWithinScope(string unitFilter, List<string> allowedUnits)
        {
            if (string.IsNullOrWhiteSpace(unitFilter)) return null;
            string uf = unitFilter.Trim();
            if (allowedUnits == null) return uf;
            if (allowedUnits.Any(u => string.Equals(u, uf, StringComparison.OrdinalIgnoreCase)))
                return uf;
            return "__OUT_OF_SCOPE__";
        }

        private ActionResult CheckUnitScopeGate(string maDuAn, out string resolvedMaDuAn, out List<string> allowedUnits, bool isPageAction)
        {
            resolvedMaDuAn = maDuAn;
            allowedUnits = null;
            if (System.Web.HttpContext.Current == null && (ControllerContext == null || ControllerContext.HttpContext == null || ControllerContext.HttpContext.Session == null))
                return null;

            if (IsCurrentUserAdmin())
            {
                resolvedMaDuAn = string.IsNullOrWhiteSpace(maDuAn) ? GetCurrentProjectCode() : maDuAn.Trim();
                return null;
            }

            var user = GetCurrentUserSession();
            if (user == null)
                return isPageAction
                    ? (ActionResult)Redirect("/Login/Index")
                    : StatusJson(401, false, "UNAUTHENTICATED", "Vui lòng đăng nhập.", null);

            string candidate = string.IsNullOrWhiteSpace(maDuAn) ? GetCurrentProjectCode() : maDuAn.Trim();
            if (string.IsNullOrWhiteSpace(candidate))
                return isPageAction
                    ? (ActionResult)Redirect("/ErrorPage/Forbidden?errorCode=PROJECT_ACCESS_DENIED")
                    : StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            var access = _projectAccessService.CheckAccess(user, candidate);
            if (access == null || !access.CanAccess || !access.CanRead)
                return isPageAction
                    ? (ActionResult)Redirect("/ErrorPage/Forbidden?errorCode=PROJECT_ACCESS_DENIED")
                    : StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            // v2.1 unit-level scope via IProjectUnitScopeService when wired
            if (_unitScopeService != null)
            {
                var scope = _unitScopeService.GetAllowedUnits(user, access.MaDuAn ?? candidate);
                if (scope == null || scope.IsDenied)
                {
                    string code = scope?.DenyReason ?? "UNIT_SCOPE_EMPTY";
                    string msg = code == "UNIT_SCOPE_EMPTY"
                        ? "Tài khoản chưa có đơn vị nào được ánh xạ trong phạm vi tỉnh/đơn vị được cấp."
                        : "Bạn không có quyền truy cập dữ liệu đơn vị của dự án này.";
                    return isPageAction
                        ? (ActionResult)Redirect("/ErrorPage/Forbidden?errorCode=" + code)
                        : StatusJson(403, false, code, msg, null);
                }

                if (!scope.IsUnrestricted)
                    allowedUnits = scope.AllowedUnits ?? new List<string>();

                resolvedMaDuAn = access.MaDuAn;
                return null;
            }

            // Legacy v2.0.1 fail-closed fallback (when unitScopeService is not injected)
            if (!string.Equals(access.EffectiveCityScopeMode, CityScopeMode.All, StringComparison.OrdinalIgnoreCase))
                return isPageAction
                    ? (ActionResult)Redirect("/ErrorPage/Forbidden?errorCode=UNIT_SCOPE_ALL_REQUIRED")
                    : StatusJson(403, false, "UNIT_SCOPE_ALL_REQUIRED", "Tài khoản phạm vi đơn vị giới hạn (Custom/Inherit) tạm bị chặn ở Khai thác Dữ liệu Đa dự án cho đến v2.1. Vui lòng liên hệ quản trị viên cấp phạm vi All.", null);

            resolvedMaDuAn = access.MaDuAn;
            return null;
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
