using ClosedXML.Excel;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.ModelExtend.MultiProject;
using System;
using System.IO;
using System.Web.Mvc;
using WebApp.Common;

namespace WebApp.Controllers
{
    public class GenericExplorerController : BaseController
    {
        private readonly IGenericDataExplorerService _explorerService;
        private readonly IProjectAccessService _projectAccessService;

        public GenericExplorerController(
            IGenericDataExplorerService explorerService = null,
            IProjectAccessService projectAccessService = null)
        {
            _explorerService = explorerService ?? new GenericDataExplorerService();
            _projectAccessService = projectAccessService ?? new ProjectAccessService();
        }

        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult Index()
        {
            string scoped;
            var gate = CheckUnitScopeGate(null, out scoped, isPageAction: true);
            if (gate != null) return gate;
            return View();
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult GetSchemaAndFilters(string maDuAn = null, int? apiId = null)
        {
            string scoped;
            var gate = CheckUnitScopeGate(maDuAn, out scoped, isPageAction: false);
            if (gate != null) return gate;
            if (string.IsNullOrWhiteSpace(scoped)) scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "CD45");
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            var page = _explorerService.QueryRecords(new GenericExplorerQuery
            {
                MaDuAn = scoped,
                ApiId = apiId,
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
            string unitFilter = null,
            string completeStatus = null,
            int pageIndex = 1,
            int pageSize = 25)
        {
            string scoped;
            var gate = CheckUnitScopeGate(maDuAn, out scoped, isPageAction: false);
            if (gate != null) return gate;
            if (string.IsNullOrWhiteSpace(scoped)) scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "CD45");
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            var page = _explorerService.QueryRecords(new GenericExplorerQuery
            {
                MaDuAn = scoped,
                ApiId = apiId,
                Keyword = keyword,
                UnitFilter = unitFilter,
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
            string unitFilter = null,
            string completeStatus = null)
        {
            string scoped;
            var gate = CheckUnitScopeGate(maDuAn, out scoped, isPageAction: false);
            if (gate != null) return gate;
            if (string.IsNullOrWhiteSpace(scoped)) scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "CD45");
            if (scoped == "__NO_ACCESS__")
                return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền truy cập dự án này.", null);

            var page = _explorerService.QueryRecords(new GenericExplorerQuery
            {
                MaDuAn = scoped,
                ApiId = apiId,
                Keyword = keyword,
                UnitFilter = unitFilter,
                CompleteStatus = completeStatus,
                PageIndex = 1,
                PageSize = 200
            });

            // Re-fetch up to 5000 rows directly for export without pagination cap
            var exportPage = page.TotalRows > 200
                ? BuildFullExportRows(scoped, apiId, keyword, unitFilter, completeStatus)
                : page;

            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("DuLieu_REDCap");
                int colIdx = 1;
                ws.Cell(1, colIdx++).Value = "RecordId";
                ws.Cell(1, colIdx++).Value = "RepeatInstrument";
                ws.Cell(1, colIdx++).Value = "RepeatInstance";
                ws.Cell(1, colIdx++).Value = "Đơn vị (" + (exportPage.UnitMappingMode ?? "None") + ")";
                ws.Cell(1, colIdx++).Value = "Trạng thái";
                ws.Cell(1, colIdx++).Value = "SyncedAt";

                foreach (var c in exportPage.Columns)
                {
                    ws.Cell(1, colIdx++).Value = !string.IsNullOrWhiteSpace(c.FieldLabel) ? c.FieldLabel : c.FieldName;
                }

                var headerRange = ws.Range(1, 1, 1, colIdx - 1);
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#4E73DF");
                headerRange.Style.Font.FontColor = XLColor.White;

                int rowIdx = 2;
                foreach (var r in exportPage.Rows)
                {
                    int cIdx = 1;
                    ws.Cell(rowIdx, cIdx++).Value = r.RecordId ?? string.Empty;
                    ws.Cell(rowIdx, cIdx++).Value = r.RepeatInstrument ?? string.Empty;
                    ws.Cell(rowIdx, cIdx++).Value = r.RepeatInstance;
                    ws.Cell(rowIdx, cIdx++).Value = r.ResolvedUnit ?? string.Empty;
                    ws.Cell(rowIdx, cIdx++).Value = r.FormCompleteStatus ?? string.Empty;
                    ws.Cell(rowIdx, cIdx++).Value = r.SyncedAt.HasValue ? r.SyncedAt.Value.ToString("dd/MM/yyyy HH:mm") : string.Empty;

                    foreach (var col in exportPage.Columns)
                    {
                        string val = string.Empty;
                        if (r.Values != null) r.Values.TryGetValue(col.FieldName, out val);
                        ws.Cell(rowIdx, cIdx++).Value = val ?? string.Empty;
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

        private GenericExplorerPageResult BuildFullExportRows(string maDuAn, int? apiId, string keyword, string unitFilter, string completeStatus)
        {
            var merged = _explorerService.QueryRecords(new GenericExplorerQuery
            {
                MaDuAn = maDuAn,
                ApiId = apiId,
                Keyword = keyword,
                UnitFilter = unitFilter,
                CompleteStatus = completeStatus,
                PageIndex = 1,
                PageSize = 200
            });
            int totalPages = (int)Math.Ceiling(merged.TotalRows / 200.0);
            if (totalPages > 25) totalPages = 25;
            for (int p = 2; p <= totalPages; p++)
            {
                var next = _explorerService.QueryRecords(new GenericExplorerQuery
                {
                    MaDuAn = maDuAn,
                    ApiId = apiId,
                    Keyword = keyword,
                    UnitFilter = unitFilter,
                    CompleteStatus = completeStatus,
                    PageIndex = p,
                    PageSize = 200
                });
                merged.Rows.AddRange(next.Rows);
            }
            return merged;
        }

        private ActionResult CheckUnitScopeGate(string maDuAn, out string resolvedMaDuAn, bool isPageAction)
        {
            resolvedMaDuAn = maDuAn;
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
