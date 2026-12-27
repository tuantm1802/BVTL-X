using ClosedXML.Excel;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.IO;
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
        private readonly IProjectArchiveService _archiveService;
        private readonly IGenericRedcapRepository _genericRedcapRepo;
        private readonly IProjectUnitRepository _unitRepo;
        private readonly ISyncGovernanceRepository _govRepo;
        private readonly IRedcapDqIssueRepository _dqRepo;

        public ControlProjectController(
            IProjectManagementService projectMgmtService = null,
            IProjectAccessService projectAccessService = null,
            IProjectValidityService projectValidityService = null,
            IProjectLifecycleWatchdogService watchdogService = null,
            IMenuProjectFilterService menuFilterService = null,
            IProjectArchiveService archiveService = null,
            IGenericRedcapRepository genericRedcapRepo = null,
            IProjectUnitRepository unitRepo = null,
            ISyncGovernanceRepository govRepo = null,
            IRedcapDqIssueRepository dqRepo = null)
        {
            _projectValidityService = projectValidityService ?? new ProjectValidityService();
            _projectMgmtService = projectMgmtService ?? new ProjectManagementService(null, _projectValidityService);
            _projectAccessService = projectAccessService ?? new ProjectAccessService(null, _projectValidityService);
            _watchdogService = watchdogService ?? new ProjectLifecycleWatchdogService(null, _projectValidityService, null);
            _menuFilterService = menuFilterService ?? new MenuProjectFilterService();
            _archiveService = archiveService ?? new ProjectArchiveService();
            _genericRedcapRepo = genericRedcapRepo ?? new GenericRedcapRepository();
            _unitRepo = unitRepo ?? new ProjectUnitRepository();
            _govRepo = govRepo ?? new SyncGovernanceRepository();
            _dqRepo = dqRepo ?? new RedcapDqIssueRepository();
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
            var themeColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var allowed = new HashSet<string>(
                    (list ?? new List<ProjectAccessResult>())
                        .Where(x => !string.IsNullOrWhiteSpace(x.MaDuAn))
                        .Select(x => x.MaDuAn.Trim()),
                    StringComparer.OrdinalIgnoreCase);
                var portfolio = _projectMgmtService.GetPortfolio(user.IsAdmin);
                if (portfolio != null && portfolio.Items != null)
                {
                    foreach (var item in portfolio.Items)
                    {
                        var proj = item.Project;
                        if (proj != null && !string.IsNullOrWhiteSpace(proj.MaDuAn)
                            && allowed.Contains(proj.MaDuAn.Trim())
                            && !string.IsNullOrWhiteSpace(proj.ThemeColor))
                        {
                            themeColors[proj.MaDuAn.Trim()] = proj.ThemeColor.Trim();
                        }
                    }
                }
            }
            catch
            {
                // Fail-open: UI falls back to default Material 3 Google Blue seed
            }
            return Json(new { success = true, currentProjectCode = GetCurrentProjectCode(), data = list, themeColors = themeColors }, JsonRequestBehavior.AllowGet);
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

        // ── DAS-14: Frozen Snapshot, Handover ZIP & Audit Trail Viewer ─────────────

        protected virtual string ResolveArchiveRootDir()
        {
            if (Server != null)
                return Server.MapPath("~/App_Data/ProjectArchives");
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "App_Data", "ProjectArchives");
        }

        [HttpGet]
        public ActionResult GetSnapshots(string maDuAn = null)
        {
            var user = GetCurrentUserSession();
            if (user == null)
                return StatusJson(401, false, "UNAUTHENTICATED", "Vui lòng đăng nhập.", null);

            if (!IsCurrentUserAdmin())
            {
                string scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: null);
                if (string.IsNullOrWhiteSpace(scoped) || scoped == "__NO_ACCESS__")
                    return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền xem snapshot của dự án này.", null);
                maDuAn = scoped;
            }

            var list = _archiveService.GetSnapshots(maDuAn);
            return Json(new { success = true, data = list }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        public ActionResult CreateSnapshot(SnapshotCreateRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var result = _archiveService.CreateFrozenSnapshot(
                request,
                ResolveArchiveRootDir(),
                user != null ? user.UserName : "ADMIN",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            if (!result.Success)
                return StatusJson(400, false, result.ErrorCode, result.Message, null);

            return Json(new { success = true, message = result.Message, data = result.Data });
        }

        [HttpPost]
        public ActionResult ProcessPendingSnapshots()
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var user = GetCurrentUserSession();
            var summary = _archiveService.ProcessPendingSnapshots(
                ResolveArchiveRootDir(),
                user != null ? user.UserName : "ADMIN",
                user != null ? (long?)user.UserID : null,
                GetClientIpAddress());

            return Json(new
            {
                success = summary.Failed == 0,
                message = $"Đã xử lý {summary.Processed}/{summary.PendingFound} snapshot pending (lỗi: {summary.Failed}).",
                data = summary
            });
        }

        [HttpGet]
        public ActionResult DownloadSnapshot(long id)
        {
            var user = GetCurrentUserSession();
            if (user == null)
                return StatusJson(401, false, "UNAUTHENTICATED", "Vui lòng đăng nhập.", null);

            var all = _archiveService.GetSnapshots(null);
            var target = all != null ? all.FirstOrDefault(s => s.Id == id) : null;
            if (target == null)
                return StatusJson(404, false, "SNAPSHOT_NOT_FOUND", "Không tìm thấy bản ghi snapshot.", null);

            if (!IsCurrentUserAdmin())
            {
                // Mode A: cho phép user thuộc dự án (kể cả Expired/Archived còn trong ArchiveAccessUntil) tải ZIP khóa sổ
                var access = _projectAccessService.CheckAccess(user, target.MaDuAn);
                if (access == null || !access.CanAccess || !access.CanRead)
                    return StatusJson(403, false, "PROJECT_ACCESS_DENIED", "Bạn không có quyền tải gói bàn giao của dự án này.", null);

                // DAS-15B (v2.0.1 fail-closed): gói ZIP chứa dữ liệu toàn bộ đơn vị → chỉ Admin hoặc CityScopeMode=All được tải
                if (!string.Equals(access.EffectiveCityScopeMode, CityScopeMode.All, StringComparison.OrdinalIgnoreCase))
                    return StatusJson(403, false, "SNAPSHOT_SCOPE_ALL_REQUIRED", "Gói bàn giao ZIP chứa dữ liệu toàn bộ đơn vị; chỉ quản trị viên hoặc tài khoản phạm vi toàn dự án (All) mới được tải.", null);
            }

            var result = _archiveService.LoadSnapshotForDownload(
                id,
                ResolveArchiveRootDir(),
                user.UserName,
                user.UserID,
                GetClientIpAddress());

            if (!result.Success || result.Data == null)
                return StatusJson(404, false, result.ErrorCode, result.Message, null);

            return File(result.Data.ContentBytes, result.Data.ContentType, result.Data.FileName);
        }

        [HttpGet]
        public ActionResult GetAuditLogs(string maDuAn = null, string actionCode = null, string userName = null, string keyword = null, DateTime? fromDate = null, DateTime? toDate = null, int pageIndex = 1, int pageSize = 30)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var data = _archiveService.QueryAuditLogs(new AuditLogFilterRequest
            {
                MaDuAn = maDuAn,
                ActionCode = actionCode,
                UserName = userName,
                Keyword = keyword,
                FromDate = fromDate,
                ToDate = toDate,
                PageIndex = pageIndex,
                PageSize = pageSize
            });
            return Json(new { success = true, data }, JsonRequestBehavior.AllowGet);
        }

        [HttpGet]
        public ActionResult ExportAuditLogsExcel(string maDuAn = null, string actionCode = null, string userName = null, string keyword = null, DateTime? fromDate = null, DateTime? toDate = null)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            var rows = _archiveService.GetAuditLogsForExport(new AuditLogFilterRequest
            {
                MaDuAn = maDuAn,
                ActionCode = actionCode,
                UserName = userName,
                Keyword = keyword,
                FromDate = fromDate,
                ToDate = toDate
            });

            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("AuditTrail");
                string[] headers = { "ID", "Thời gian", "Dự án", "Người thực hiện", "Hành động", "Đối tượng", "Mã đối tượng", "Chi tiết (Redacted)", "IP" };
                for (int c = 0; c < headers.Length; c++)
                {
                    var cell = ws.Cell(1, c + 1);
                    cell.Value = headers[c];
                    cell.Style.Font.Bold = true;
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF");
                }

                for (int r = 0; r < rows.Count; r++)
                {
                    var item = rows[r];
                    int rowIdx = r + 2;
                    ws.Cell(rowIdx, 1).Value = item.Id;
                    ws.Cell(rowIdx, 2).Value = item.CreatedDate.ToString("yyyy-MM-dd HH:mm:ss");
                    ws.Cell(rowIdx, 3).Value = item.MaDuAn ?? "";
                    ws.Cell(rowIdx, 4).Value = item.UserName ?? "";
                    ws.Cell(rowIdx, 5).Value = item.ActionCode ?? "";
                    ws.Cell(rowIdx, 6).Value = item.TargetType ?? "";
                    ws.Cell(rowIdx, 7).Value = item.TargetId ?? "";
                    ws.Cell(rowIdx, 8).Value = item.DetailRedacted ?? "";
                    ws.Cell(rowIdx, 9).Value = item.IpAddress ?? "";
                }

                ws.Columns().AdjustToContents(1, Math.Min(rows.Count + 1, 200), 10, 60);
                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    string fileName = $"AuditTrail_{(string.IsNullOrWhiteSpace(maDuAn) ? "ALL" : maDuAn.Trim())}_{DateTime.Now:yyyyMMddHHmmss}.xlsx";
                    return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
                }
            }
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

        [HttpPost]
        public ActionResult RebuildValueStore(string maDuAn, int? apiId = null)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();

            if (string.IsNullOrWhiteSpace(maDuAn))
                return StatusJson(400, false, "INVALID_PROJECT", "Thiếu mã dự án.", null);

            var data = _genericRedcapRepo.RebuildValueStore(maDuAn.Trim(), apiId);
            return Json(new { success = data.SchemaReady, message = data.Message, data });
        }

        [HttpGet]
        public ActionResult GetProjectUnits(string maDuAn)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();
            if (string.IsNullOrWhiteSpace(maDuAn))
                return StatusJson(400, false, "INVALID_PROJECT", "Thiếu mã dự án.", null);

            var data = _unitRepo.GetUnits(maDuAn.Trim(), activeOnly: false);
            return Json(new { success = true, data }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        public ActionResult SaveProjectUnit(ProjectUnitDto request)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();
            if (request == null || string.IsNullOrWhiteSpace(request.MaDuAn) || string.IsNullOrWhiteSpace(request.UnitCode))
                return StatusJson(400, false, "INVALID_UNIT", "Thiếu mã dự án hoặc mã đơn vị.", null);

            var user = GetCurrentUserSession();
            string actor = user != null ? user.UserName : "ADMIN";
            _unitRepo.UpsertUnit(request, actor);
            _unitRepo.WriteAuditLog(new AuditLogDto
            {
                UserId = user != null ? (long?)user.UserID : null,
                UserName = actor,
                MaDuAn = request.MaDuAn.Trim(),
                ActionCode = "PROJECT_UNIT_SAVED",
                TargetType = "BVTL_DU_AN_UNIT",
                TargetId = request.UnitCode.Trim(),
                DetailRedacted = string.Format("Unit={0}, CityCode={1}, Active={2}", request.UnitCode.Trim(), request.CityCode ?? "(null)", request.IsActive),
                IpAddress = GetClientIpAddress(),
                CreatedDate = DateTime.Now
            });
            return Json(new { success = true, message = "Đã lưu ánh xạ đơn vị " + request.UnitCode.Trim() });
        }

        [HttpPost]
        public ActionResult RecalculateProjectUnits(string maDuAn)
        {
            if (!IsCurrentUserAdmin())
                return AdminDeniedResult();
            if (string.IsNullOrWhiteSpace(maDuAn))
                return StatusJson(400, false, "INVALID_PROJECT", "Thiếu mã dự án.", null);

            var user = GetCurrentUserSession();
            string actor = user != null ? user.UserName : "ADMIN";
            int updated = _unitRepo.RecalculateRawRecordUnits(maDuAn.Trim());
            _unitRepo.WriteAuditLog(new AuditLogDto
            {
                UserId = user != null ? (long?)user.UserID : null,
                UserName = actor,
                MaDuAn = maDuAn.Trim(),
                ActionCode = "PROJECT_UNIT_RECALCULATED",
                TargetType = "REDCAP_RAW_RECORD",
                TargetId = maDuAn.Trim(),
                DetailRedacted = "Updated rows=" + updated,
                IpAddress = GetClientIpAddress(),
                CreatedDate = DateTime.Now
            });
            return Json(new { success = true, message = string.Format("Đã tính lại UnitCode cho {0} bản ghi.", updated), data = new { updated } });
        }

        [HttpGet]
        public ActionResult GetNotifyConfigs(string maDuAn)
        {
            if (!IsCurrentUserAdmin()) return AdminDeniedResult();
            var data = _govRepo.GetAllNotifyConfigs(maDuAn);
            return Json(new { success = true, data }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        public ActionResult SaveNotifyConfig(DuAnNotifyCfgDto cfg)
        {
            if (!IsCurrentUserAdmin()) return AdminDeniedResult();
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.MaDuAn) || string.IsNullOrWhiteSpace(cfg.TargetRef))
                return StatusJson(400, false, "INVALID_NOTIFY_CFG", "Thiếu mã dự án hoặc Chat ID / TargetRef.", null);
            _govRepo.UpsertNotifyConfig(cfg);
            return Json(new { success = true, message = "Đã lưu cấu hình cảnh báo Telegram." });
        }

        [HttpPost]
        public ActionResult DeleteNotifyConfig(int id)
        {
            if (!IsCurrentUserAdmin()) return AdminDeniedResult();
            bool ok = _govRepo.DeleteNotifyConfig(id);
            return Json(new { success = ok, message = ok ? "Đã xóa cấu hình." : "Không tìm thấy cấu hình." });
        }

        [HttpGet]
        public ActionResult GetDqIssues(string maDuAn, int? apiId = null, string status = "OPEN")
        {
            if (!IsCurrentUserAdmin()) return AdminDeniedResult();
            var data = _dqRepo.GetIssues(maDuAn, apiId, status, 200);
            return Json(new { success = true, data }, JsonRequestBehavior.AllowGet);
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
