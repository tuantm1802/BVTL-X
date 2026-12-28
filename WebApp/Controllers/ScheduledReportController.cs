using Common.Common;
using Data.Admin;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using log4net;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using Model.ModelExtend.Report;
using WebApp.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using WebApp.Services;
using WebApp.Services.ScheduleTasks;

namespace WebApp.Controllers
{
    public class ScheduledReportController : BaseController
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(ScheduledReportController));
        private readonly IScheduledReportDA _scheduledReportDA;
        private readonly IReportExportService _reportExportService;
        private readonly IProjectRepository _projectRepo;
        private readonly IProjectAccessService _projectAccessService;

        public ScheduledReportController(
            IScheduledReportDA scheduledReportDA = null,
            IReportExportService reportExportService = null,
            IProjectRepository projectRepo = null,
            IProjectAccessService projectAccessService = null)
        {
            _scheduledReportDA = scheduledReportDA ?? new ScheduledReportDA();
            _reportExportService = reportExportService ?? new ReportExportService(_scheduledReportDA);
            _projectRepo = projectRepo ?? new ProjectRepository();
            _projectAccessService = projectAccessService ?? new ProjectAccessService(_projectRepo);
        }

        private string ResolveScopedProjectForReport(string requestedMaDuAn)
        {
            var user = GetCurrentUserSession();
            string candidate = string.IsNullOrWhiteSpace(requestedMaDuAn) ? GetCurrentProjectCode() : requestedMaDuAn.Trim();
            if (IsCurrentUserAdmin())
                return string.IsNullOrWhiteSpace(candidate) ? null : candidate;

            if (user == null || string.IsNullOrWhiteSpace(candidate))
                return "__NO_ACCESS__";

            var access = _projectAccessService.CheckAccess(user, candidate);
            return (access != null && access.CanAccess && access.CanRead) ? access.MaDuAn : "__NO_ACCESS__";
        }

        // GET: ScheduledReport
        public ActionResult Index()
        {
            var user = Session["USER_SESSION"] as UserLogin;
            if (user == null) return Redirect("/Login/Index");
            return View();
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public JsonResult GetSettings()
        {
            try
            {
                var settings = _scheduledReportDA.GetSettings();
                return Json(new { Success = true, Settings = settings }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                log.Error("Lỗi GetSettings: " + ex.Message, ex);
                return Json(new { Success = false, Message = ex.Message }, JsonRequestBehavior.AllowGet);
            }
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public JsonResult GetFilterData()
        {
            try
            {
                var allowedCodes = GetUserAllowedCityCodes();
                bool isAdmin = IsCurrentUserAdmin();

                var all6Provinces = new[] { "HNO", "HPG", "HYE", "NAN", "NBI", "HCM" };
                var allowedTarget = isAdmin ? all6Provinces : all6Provinces.Where(c => allowedCodes.Contains(c)).ToArray();

                var cityDA = new CityDA();
                var nhomDA = new BVTL_NHOM_TBHDA();
                var cities = cityDA.GetAll()
                                   .Where(x => allowedTarget.Contains(x.Code))
                                   .Select(x => new { CityCode = x.Code, CityName = x.Name })
                                   .ToList();
                var scopedProject = ResolveActiveProjectCode(null, legacyUnitTestFallback: "CD45");
                var nhomsQuery = nhomDA.GetAll().Where(x => string.Equals(x.maduan, scopedProject, StringComparison.OrdinalIgnoreCase));
                if (!isAdmin)
                {
                    nhomsQuery = nhomsQuery.Where(x => !string.IsNullOrEmpty(x.city_code) && allowedCodes.Contains(x.city_code.Trim()));
                }
                var nhoms = nhomsQuery.Select(x => new
                                   {
                                       MaNhom = !string.IsNullOrEmpty(x.manhom_tbh_map) ? x.manhom_tbh_map.Trim() : x.manhom_tbh.Trim(),
                                       TenNhom = x.tennhom_tbh,
                                       CityCode = x.city_code != null ? x.city_code.Trim() : "",
                                       Prefix = x.GetXungDanh(),
                                       ShortPrefix = x.GetShortXungDanh(),
                                       DisplayName = $"[{x.GetShortXungDanh()}] {x.tennhom_tbh}"
                                   })
                                   .ToList();
                return Json(new { Success = true, Cities = cities, Nhoms = nhoms, IsAdmin = isAdmin }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                log.Error("Lỗi GetFilterData: " + ex.Message, ex);
                return Json(new { Success = false, Message = ex.Message }, JsonRequestBehavior.AllowGet);
            }
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Write)]
        public async Task<JsonResult> SaveSettings(int runDay, int runHour, bool isActive)
        {
            try
            {
                if (runDay < 1 || runDay > 28)
                {
                    return Json(new { Success = false, Message = "Ngày chạy trong tháng phải từ 1 đến 28." });
                }
                if (runHour < 0 || runHour > 23)
                {
                    return Json(new { Success = false, Message = "Giờ chạy trong ngày phải từ 0 đến 23." });
                }

                bool updated = _scheduledReportDA.UpdateSettings(runDay, runHour, isActive);
                if (updated)
                {
                    await JobScheduler.ReschedulePeriodicReportJob(runDay, runHour);
                    return Json(new { Success = true, Message = "Cập nhật cấu hình lịch chạy báo cáo thành công!" });
                }
                return Json(new { Success = false, Message = "Không thể cập nhật cấu hình CSDL." });
            }
            catch (Exception ex)
            {
                log.Error("Lỗi SaveSettings: " + ex.Message, ex);
                return Json(new { Success = false, Message = ex.Message });
            }
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public JsonResult GetLogs(string reportType = null, int? year = null, int? month = null, int pageIndex = 1, int pageSize = 15, string periodType = null, string format = null, string maDuAn = null)
        {
            try
            {
                string scopedProject = ResolveScopedProjectForReport(maDuAn);
                if (scopedProject == "__NO_ACCESS__")
                {
                    if (Response != null) { Response.StatusCode = 403; Response.TrySkipIisCustomErrors = true; }
                    return Json(new { Success = false, ErrorCode = "PROJECT_ACCESS_DENIED", Message = "Bạn không có quyền xem báo cáo của dự án này." }, JsonRequestBehavior.AllowGet);
                }

                int totalRows = 0;
                var logs = _scheduledReportDA.GetExportLogs(reportType, year, month, pageIndex, pageSize, out totalRows, periodType, format, scopedProject);
                return Json(new
                {
                    Success = true,
                    ProjectCode = scopedProject,
                    Data = logs,
                    TotalRows = totalRows,
                    PageIndex = pageIndex,
                    PageSize = pageSize,
                    TotalPages = (int)Math.Ceiling((double)totalRows / pageSize)
                }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                log.Error("Lỗi GetLogs: " + ex.Message, ex);
                return Json(new { Success = false, Message = ex.Message }, JsonRequestBehavior.AllowGet);
            }
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Write)]
        public async Task<JsonResult> TriggerExportNow(int? year = null, int? month = null, string reportType = "ALL", string periodType = "Month", int? quarter = null, string cityCode = null, string maNhom = null, string format = "EXCEL")
        {
            try
            {
                var user = GetCurrentUserSession();
                string userName = user != null ? user.UserName : "Admin";

                string activeProject = ResolveScopedProjectForReport(null);
                if (activeProject == "__NO_ACCESS__")
                {
                    if (Response != null) { Response.StatusCode = 403; Response.TrySkipIisCustomErrors = true; }
                    return Json(new { Success = false, ErrorCode = "PROJECT_ACCESS_DENIED", Message = "Bạn không có quyền xuất báo cáo dự án này." });
                }

                // Chặn xuất nhầm báo cáo CD45 cho dự án GENERIC_REDCAP
                if (!string.IsNullOrWhiteSpace(activeProject) && !string.Equals(activeProject, "CD45", StringComparison.OrdinalIgnoreCase))
                {
                    var proj = _projectRepo.GetProjectByCode(activeProject);
                    if (proj != null && string.Equals(proj.ProjectType, ProjectType.GenericRedcap, StringComparison.OrdinalIgnoreCase))
                    {
                        return Json(new
                        {
                            Success = false,
                            ErrorCode = "REPORT_NOT_APPLICABLE_FOR_GENERIC_PROJECT",
                            Message = $"Dự án {activeProject} (GENERIC_REDCAP) không sử dụng mẫu báo cáo CD45. Vui lòng xuất Excel tại 'Khai thác Dữ liệu Đa dự án' (/GenericExplorer) hoặc tạo 'Frozen Snapshot' tại /ControlProject#archive."
                        });
                    }
                }

                var now = DateTime.Now;
                int targetYear = year.HasValue && year.Value > 2000 ? year.Value : now.Year;
                string pType = !string.IsNullOrEmpty(periodType) ? periodType : "Month";
                int periodNum = 1;

                if (pType == "Quarter" || pType == "Quy")
                {
                    periodNum = quarter.HasValue && quarter.Value >= 1 && quarter.Value <= 4
                        ? quarter.Value
                        : ((now.Month - 1) / 3 + 1);
                }
                else if (pType == "Year" || pType == "Nam" || pType == "12Thang")
                {
                    periodNum = targetYear;
                }
                else // Month
                {
                    pType = "Month";
                    periodNum = month.HasValue && month.Value >= 1 && month.Value <= 12
                        ? month.Value
                        : (now.Month == 1 ? 12 : now.Month - 1);
                    if (!month.HasValue && now.Month == 1 && !year.HasValue)
                    {
                        targetYear = now.Year - 1;
                    }
                }

                string fromDate, toDate, pValue;
                ReportExportService.CalculatePeriodDateRange(pType, targetYear, periodNum, out fromDate, out toDate, out pValue);

                string bsFromDate, bsToDate, bsPValue;
                ReportExportService.CalculateDoctorPeriodDateRange(pType, targetYear, periodNum, out bsFromDate, out bsToDate, out bsPValue);

                cityCode = string.IsNullOrWhiteSpace(cityCode) ? null : cityCode.Trim();
                maNhom = string.IsNullOrWhiteSpace(maNhom) ? null : maNhom.Trim();

                if (reportType == "TCV_CD45")
                {
                    var res = await _reportExportService.ExportTCVCD45ZipAsync(targetYear, periodNum, cityCode, maNhom, "Manual", userName, pType, fromDate, toDate, pValue, format);
                    return Json(new { Success = res.Success, Message = res.Message, Result = res });
                }
                else if (reportType == "HOATDONG_CD45")
                {
                    var res = await _reportExportService.ExportHoatDongCD45ExcelAsync(targetYear, periodNum, cityCode, maNhom, "Manual", userName, pType, fromDate, toDate, pValue, format);
                    return Json(new { Success = res.Success, Message = res.Message, Result = res });
                }
                else if (reportType == "BACSI_CD45")
                {
                    var res = await _reportExportService.ExportBacSiCD45ExcelAsync(targetYear, periodNum, cityCode, "Manual", userName, pType, bsFromDate, bsToDate, bsPValue, format);
                    return Json(new { Success = res.Success, Message = res.Message, Result = res });
                }
                else // ALL (Xuất cả TCV, Hoạt động CD45 & Bác sĩ CD45)
                {
                    var results = new List<ReportExportResult>();
                    var resTCV = await _reportExportService.ExportTCVCD45ZipAsync(targetYear, periodNum, cityCode, maNhom, "Manual", userName, pType, fromDate, toDate, pValue, format);
                    results.Add(resTCV);

                    var resHD = await _reportExportService.ExportHoatDongCD45ExcelAsync(targetYear, periodNum, cityCode, maNhom, "Manual", userName, pType, fromDate, toDate, pValue, format);
                    results.Add(resHD);

                    var resBS = await _reportExportService.ExportBacSiCD45ExcelAsync(targetYear, periodNum, cityCode, "Manual", userName, pType, bsFromDate, bsToDate, bsPValue, format);
                    results.Add(resBS);

                    int success = results.FindAll(r => r.Success).Count;
                    return Json(new
                    {
                        Success = success > 0,
                        Message = $"Đã hoàn thành xuất {results.Count} báo cáo cho {pValue} (TCV/Hoạt động: {fromDate} - {toDate} | Bác sĩ: {bsFromDate} - {bsToDate}) ({success} thành công).",
                        Results = results
                    });
                }
            }
            catch (Exception ex)
            {
                log.Error("Lỗi TriggerExportNow: " + ex.Message, ex);
                return Json(new { Success = false, Message = "Lỗi kích hoạt xuất báo cáo: " + ex.Message });
            }
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Write)]
        public JsonResult DeleteLog(long id)
        {
            try
            {
                var user = GetCurrentUserSession();
                if (user == null)
                {
                    if (Response != null) { Response.StatusCode = 401; Response.TrySkipIisCustomErrors = true; }
                    return Json(new { Success = false, Message = "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại." });
                }

                string filePath;
                var existing = _scheduledReportDA.GetById(id);
                if (existing == null)
                {
                    return Json(new { Success = false, Message = "Không tìm thấy bản ghi báo cáo để xóa." });
                }

                if (!IsCurrentUserAdmin() && !string.IsNullOrWhiteSpace(existing.MaDuAn))
                {
                    var access = _projectAccessService.CheckAccess(user, existing.MaDuAn);
                    if (access == null || !access.CanAccess || !access.CanWrite)
                    {
                        if (Response != null) { Response.StatusCode = 403; Response.TrySkipIisCustomErrors = true; }
                        return Json(new { Success = false, ErrorCode = "PROJECT_ACCESS_DENIED", Message = "Bạn không có quyền xóa báo cáo của dự án này." });
                    }
                }

                bool deletedFromDb = _scheduledReportDA.DeleteExportLog(id, out filePath);
                if (!deletedFromDb)
                {
                    return Json(new { Success = false, Message = "Không tìm thấy bản ghi báo cáo để xóa." });
                }

                // Xóa file vật lý trên máy chủ
                bool physicalDeleted = false;
                if (!string.IsNullOrEmpty(filePath))
                {
                    string resolvedPath = filePath;
                    if (!System.IO.File.Exists(resolvedPath))
                    {
                        string candidate = Server.MapPath($"~/App_Data/ExportedReports/{Path.GetFileName(filePath)}");
                        if (System.IO.File.Exists(candidate)) resolvedPath = candidate;
                    }

                    if (System.IO.File.Exists(resolvedPath))
                    {
                        try
                        {
                            System.IO.File.Delete(resolvedPath);
                            physicalDeleted = true;
                            log.Info($"[DeleteLog] Đã xóa tệp vật lý báo cáo: {resolvedPath} bởi người dùng {user.UserName}");
                        }
                        catch (Exception exFile)
                        {
                            log.Warn($"[DeleteLog] Lỗi khi xóa tệp vật lý {resolvedPath}: {exFile.Message}");
                        }
                    }
                }

                string msg = physicalDeleted
                    ? "Đã xóa bản ghi và tệp báo cáo vật lý trên máy chủ thành công!"
                    : "Đã xóa bản ghi báo cáo trong kho lưu trữ thành công.";

                return Json(new { Success = true, Message = msg });
            }
            catch (Exception ex)
            {
                log.Error("Lỗi DeleteLog: " + ex.Message, ex);
                return Json(new { Success = false, Message = "Lỗi khi xóa báo cáo: " + ex.Message });
            }
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult DownloadFile(long id)
        {
            try
            {
                var logItem = _scheduledReportDA.GetById(id);
                if (logItem == null || string.IsNullOrEmpty(logItem.FileName))
                {
                    return Content("<script>alert('Không tìm thấy bản ghi báo cáo!'); window.history.back();</script>");
                }

                var currentUser = GetCurrentUserSession();
                if (!IsCurrentUserAdmin() && !string.IsNullOrWhiteSpace(logItem.MaDuAn))
                {
                    var access = _projectAccessService.CheckAccess(currentUser, logItem.MaDuAn);
                    if (access == null || !access.CanAccess || !access.CanRead)
                    {
                        if (Response != null) { Response.StatusCode = 403; Response.TrySkipIisCustomErrors = true; }
                        return Content("Bạn không có quyền tải báo cáo của dự án này.");
                    }
                }

                string resolvedPath = logItem.FilePath;

                // 1. Kiểm tra nếu đường dẫn lưu trong DB tồn tại trên máy chủ hiện tại
                if (string.IsNullOrEmpty(resolvedPath) || !System.IO.File.Exists(resolvedPath))
                {
                    // 2. Thử tìm theo cấu trúc thư mục chuẩn trong App_Data của WebApp
                    if (logItem.Year > 0 && logItem.Month.HasValue && !string.IsNullOrEmpty(logItem.FileName))
                    {
                        string candidate = Server.MapPath($"~/App_Data/ExportedReports/{logItem.Year}/{logItem.Month.Value:D2}/{logItem.FileName}");
                        if (System.IO.File.Exists(candidate))
                        {
                            resolvedPath = candidate;
                        }
                    }

                    // 3. Thử tìm trực tiếp theo tên file trong App_Data/ExportedReports
                    if ((string.IsNullOrEmpty(resolvedPath) || !System.IO.File.Exists(resolvedPath)) && !string.IsNullOrEmpty(logItem.FileName))
                    {
                        string candidateFlat = Server.MapPath($"~/App_Data/ExportedReports/{logItem.FileName}");
                        if (System.IO.File.Exists(candidateFlat))
                        {
                            resolvedPath = candidateFlat;
                        }
                    }
                }

                if (string.IsNullOrEmpty(resolvedPath) || !System.IO.File.Exists(resolvedPath))
                {
                    return Content("<script>alert('File vật lý không còn tồn tại trên máy chủ!'); window.history.back();</script>");
                }

                byte[] fileBytes = System.IO.File.ReadAllBytes(resolvedPath);
                string contentType = "application/octet-stream";
                if (logItem.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    contentType = "application/zip";
                }
                else if (logItem.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                {
                    contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                }
                else if (logItem.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    contentType = "application/pdf";
                }

                return File(fileBytes, contentType, logItem.FileName);
            }
            catch (Exception ex)
            {
                log.Error("Lỗi DownloadFile: " + ex.Message, ex);
                return Content($"<script>alert('Lỗi tải file: {ex.Message}'); window.history.back();</script>");
            }
        }
    }
}
