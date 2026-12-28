using Common;
using Common.Common;
using Common.ICommon;
using Data.Admin;
using Data.API;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.API;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using log4net;
using Model.Model;
using Model.ModelExtend;
using Model.ModelExtend.API;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using Quartz;
using Quartz.Impl.Matchers;
using WebApp.Common;
using WebApp.Services;
using WebApp.Services.ScheduleTasks;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Mvc;

namespace WebApp.Controllers
{
    public class SyncDataController : BaseController
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        readonly ISyncDataDA _syncDataDA;
        readonly IInsertDataDA _insertDataDA;
        readonly ISyncDataFromApi_SaveToDB _syncDataFromApi_SaveToDB = new SyncDataFromApi_SaveToDB();
        readonly ISysLogDA _sysLogDA;
        readonly ProcessService _processService = new ProcessService();
        BaseController _helperController = new BaseController();

        readonly ISyncGovernanceService _governance;
        readonly IApiRegistryService _apiRegistryService;

        public SyncDataController(ISyncDataDA syncDataDA = null, IInsertDataDA insertDataDA = null, ISysLogDA sysLogDA = null,
            ISyncGovernanceService governance = null, IApiRegistryService apiRegistryService = null)
        {
            _syncDataDA = syncDataDA ?? new SyncDataDA();
            _insertDataDA = insertDataDA ?? new InsertDataDA();
            _sysLogDA = sysLogDA ?? new SysLogDA();
            _governance = governance ?? new SyncGovernanceService();
            _apiRegistryService = apiRegistryService ?? new ApiRegistryService();
        }

        // GET: SyncData
        [HasCredential(ControllerName = "SyncData")]
        public ActionResult Index()
        {
            return View();
        }

        [HttpPost]
        public ActionResult GetAllByPage(ModelSearch modelSearch, string status = "1")
        {
            ObjectMessage obj = new ObjectMessage { Error = false };
            try
            {
                int totalItems = 0;
                var data = _syncDataDA.GetAllByPage(modelSearch, ref totalItems, status);
                
                var formattedData = data.Select(x => new
                {
                    Api_Id = x.Api_Id,
                    Api_Code = x.Api_Code,
                    NameSyncdata = x.NameSyncdata,
                    ReportId = x.ReportId,
                    HrefApi = x.HrefApi,
                    IsActive = x.IsActive,
                    TimeReCall = x.TimeReCall,
                    Start_Time_Sync = x.Start_Time_Sync.HasValue ? x.Start_Time_Sync.Value.ToString("dd/MM/yyyy HH:mm:ss") : null,
                    End_Time_Sync = x.End_Time_Sync.HasValue ? x.End_Time_Sync.Value.ToString("dd/MM/yyyy HH:mm:ss") : null,
                    Message = x.Message,
                    maduan = x.maduan
                }).ToList();

                AddLog("Lấy danh sách tiến trình đồng bộ (keyword: " + modelSearch.KeyWord + ", status: " + status + ", page: " + modelSearch.currentPage + ") thành công.");
                return Json(new { data = formattedData, totalItems = totalItems, Error = false, Title = "Lấy dữ liệu thành công." });
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message;
                AddLog("Lấy danh sách tiến trình đồng bộ lỗi: " + ex.Message);
                return Json(obj);
            }
        }

        [HttpPost]
        public ActionResult GetBottomAction()
        {
            ObjectMessage obj = new ObjectMessage { Error = false };
            try
            {
                var menu = Session["Menus"] as List<MenuModel>;
                var controllerName = Request.RequestContext.RouteData.GetRequiredString("controller");
                var bottoms = _helperController.GetBottomRoleByController(controllerName, menu);
                return Json(new { Buttoms = bottoms, Error = false, Title = "Lấy dữ liệu thành công." });
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message;
                return Json(obj);
            }
        }

        #region Đồng bộ Thủ công (Manual Sync)
        [HttpPost]
        public async Task<object> SyncDataFromApi(int Id)
        {
            ObjectMessage obj = new ObjectMessage { Error = false };
            try
            {
                var session = (UserLogin)Session["USER_SESSION"];
                if (session == null || !session.IsAdmin)
                {
                    return Json(new ObjectMessage { Error = true, Title = "Bạn không có quyền thực hiện đồng bộ thủ công." });
                }

                var tableNames = new List<string>();
                var infoApi = _insertDataDA.GetApiInfo(Id, ref tableNames);
                if (infoApi == null)
                {
                    return Json(new ObjectMessage { Error = true, Title = "Không tìm thấy thông tin API." });
                }

                string apiCode = !string.IsNullOrEmpty(infoApi.Api_Code) ? infoApi.Api_Code : infoApi.ReportId;
                var startedAt = DateTime.Now;

                using (var ticket = _governance.BeginSyncRun(apiCode, infoApi.maduan, isAdmin: true, isManual: true, now: startedAt))
                {
                    if (!ticket.Proceed)
                    {
                        _governance.WriteSyncLog(new SyncLogEntry
                        {
                            ApiId = infoApi.Api_Id,
                            ApiCode = apiCode,
                            MaDuAn = infoApi.maduan,
                            Status = ticket.SkipStatus,
                            Message = ticket.SkipReason,
                            IsManual = true,
                            StartedAt = startedAt
                        });
                        AddLog($"Bỏ qua đồng bộ thủ công API [{apiCode}] ({ticket.SkipStatus}): {ticket.SkipReason}");
                        return Json(new ObjectMessage { Error = true, Title = "Không thể đồng bộ (" + ticket.SkipStatus + "): " + ticket.SkipReason });
                    }

                    // Resolve decrypted token before calling REDCap
                    string resolvedToken;
                    try
                    {
                        resolvedToken = _apiRegistryService.ResolveDecryptedToken(infoApi.TokenApi);
                    }
                    catch (Exception exToken)
                    {
                        string errMsg = "Không thể giải mã token: " + exToken.Message;
                        _governance.WriteSyncLog(new SyncLogEntry
                        {
                            ApiId = infoApi.Api_Id,
                            ApiCode = apiCode,
                            MaDuAn = infoApi.maduan,
                            Status = "FAILED",
                            Message = errMsg,
                            IsManual = true,
                            StartedAt = startedAt,
                            DurationMs = (long)(DateTime.Now - startedAt).TotalMilliseconds
                        });
                        return Json(new ObjectMessage { Error = true, Title = errMsg });
                    }

                    var apiResult = await _syncDataFromApi_SaveToDB.GetDataFromApi_SaveToDB(
                        infoApi.HrefApi,
                        resolvedToken,
                        infoApi.ReportId,
                        infoApi.maduan,
                        tableNames,
                        infoApi.Api_Code,
                        infoApi.RawOrLabel
                    );

                    long durationMs = (long)(DateTime.Now - startedAt).TotalMilliseconds;
                    bool isSuccess = apiResult != null && apiResult.Success;
                    string resultMessage = apiResult != null ? apiResult.Message : "Không có kết quả.";

                    _governance.WriteSyncLog(new SyncLogEntry
                    {
                        ApiId = infoApi.Api_Id,
                        ApiCode = apiCode,
                        MaDuAn = infoApi.maduan,
                        Status = isSuccess ? "SUCCESS" : "FAILED",
                        Message = isSuccess ? "Đồng bộ thủ công thành công." : resultMessage,
                        IsManual = true,
                        StartedAt = startedAt,
                        DurationMs = durationMs
                    });

                    obj.Error = !isSuccess;
                    obj.Title = isSuccess ? "Đồng bộ thành công." : resultMessage;

                    // Per-project telegram routing
                    try
                    {
                        var notifier = new TelegramNotifier(null, _governance);
                        string tgMsg = $"API {infoApi.ReportId} ({apiCode}) đồng bộ thủ công {(isSuccess ? "thành công" : "lỗi: " + resultMessage)} [Manual Sync]";
                        await notifier.SendProjectMessageAsync(infoApi.maduan, tgMsg);
                    }
                    catch (Exception exTg)
                    {
                        log.Warn($"Manual sync Telegram error: {exTg.Message}");
                    }

                    if (obj.Error)
                        AddLog("Lấy dữ liệu từ api (" + infoApi.HrefApi + ") lỗi: " + obj.Title);
                    else
                        AddLog("Lấy dữ liệu từ api (" + infoApi.HrefApi + ") thành công.");

                    return Json(obj);
                }
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message;
                AddLog("Lấy dữ liệu từ api (ID: " + Id + ") lỗi: " + ex.Message);
                return Json(obj);
            }
        }
        #endregion

        #region Quản trị Tự động Đồng bộ (Quartz.NET Auto-Sync Scheduler)

        /// <summary>
        /// Lấy trạng thái tổng thể của Scheduler và lịch chạy tiếp theo của các Job
        /// </summary>
        [HttpPost]
        public async Task<JsonResult> GetSchedulerStatus()
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null)
                {
                    return Json(new { success = false, message = "Phiên đăng nhập hết hạn. Vui lòng đăng nhập lại." });
                }
                bool isAdmin = user.IsAdmin;

                var scheduler = JobScheduler.Scheduler;
                bool isRunning = scheduler != null && scheduler.IsStarted && !scheduler.IsShutdown && !scheduler.InStandbyMode;
                bool isStandby = scheduler != null && scheduler.InStandbyMode;
                int jobCount = 0;
                int syncJobCount = 0;
                int systemJobCount = 0;
                var jobList = new List<object>();

                if (scheduler != null && !scheduler.IsShutdown)
                {
                    var jobKeys = await scheduler.GetJobKeys(GroupMatcher<JobKey>.AnyGroup());
                    jobCount = jobKeys.Count;

                    foreach (var jobKey in jobKeys)
                    {
                        var triggers = await scheduler.GetTriggersOfJob(jobKey);
                        var trigger = triggers.FirstOrDefault();

                        DateTimeOffset? nextFire = trigger?.GetNextFireTimeUtc();
                        DateTimeOffset? prevFire = trigger?.GetPreviousFireTimeUtc();

                        bool isSyncJob = jobKey.Group == "AutoSyncGroup" || jobKey.Name.EndsWith("_Job");
                        if (isSyncJob)
                        {
                            syncJobCount++;
                        }
                        else
                        {
                            systemJobCount++;
                        }

                        jobList.Add(new
                        {
                            JobName = jobKey.Name,
                            JobGroup = jobKey.Group,
                            IsSyncJob = isSyncJob,
                            NextFireTime = nextFire.HasValue ? nextFire.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss") : "—",
                            PrevFireTime = prevFire.HasValue ? prevFire.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss") : "—"
                        });
                    }
                }

                return Json(new
                {
                    success = true,
                    isRunning = isRunning,
                    isStandby = isStandby,
                    isAutoSyncEnabled = JobScheduler.IsAutoSyncEnabled,
                    lastStartedTime = JobScheduler.LastStartedTime?.ToString("dd/MM/yyyy HH:mm:ss") ?? "—",
                    jobCount = jobCount,
                    syncJobCount = syncJobCount,
                    systemJobCount = systemJobCount,
                    jobs = isAdmin ? jobList : new List<object>(),
                    isAdmin = isAdmin
                });
            }
            catch (Exception ex)
            {
                log.Error("GetSchedulerStatus Error: " + ex.Message, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Bật hoặc Tắt Tự động đồng bộ toàn hệ thống (Chỉ Admin)
        /// </summary>
        [HttpPost]
        public async Task<JsonResult> ToggleAutoSync(bool enable)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null || !user.IsAdmin)
                {
                    return Json(new { success = false, message = "Bạn không có quyền quản trị để thay đổi cài đặt này." });
                }

                _governance.SetGlobalAutoSyncEnabled(enable, user.UserName);

                if (enable)
                {
                    await JobScheduler.StartAll();
                    AddLog("Quản trị viên đã BẬT tính năng Tự động Đồng bộ hệ thống.");
                }
                else
                {
                    await JobScheduler.PauseAutoSyncGroup();
                    AddLog("Quản trị viên đã TẠM DỪNG tính năng Tự động Đồng bộ hệ thống.");
                }

                return Json(new { success = true, isAutoSyncEnabled = JobScheduler.IsAutoSyncEnabled, message = enable ? "Đã bật tự động đồng bộ." : "Đã tạm dừng tự động đồng bộ." });
            }
            catch (Exception ex)
            {
                log.Error("ToggleAutoSync Error: " + ex.Message, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Khởi động lại toàn bộ Quartz Scheduler (Chỉ Admin)
        /// </summary>
        [HttpPost]
        public async Task<JsonResult> RestartScheduler()
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null || !user.IsAdmin)
                {
                    return Json(new { success = false, message = "Bạn không có quyền quản trị để khởi động lại tiến trình." });
                }

                await JobScheduler.StartAll();
                AddLog("Quản trị viên đã Khởi động lại toàn bộ Quartz.NET Scheduler.");

                return Json(new { success = true, message = "Đã khởi động lại Scheduler thành công." });
            }
            catch (Exception ex)
            {
                log.Error("RestartScheduler Error: " + ex.Message, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Cập nhật Chu kỳ đồng bộ (TimeLoop) và Trạng thái (Active) của 1 API (Chỉ Admin)
        /// </summary>
        [HttpPost]
        public async Task<JsonResult> UpdateSchedule(int apiId, int timeLoop, bool active)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null || !user.IsAdmin)
                {
                    return Json(new { success = false, message = "Bạn không có quyền quản trị để thực hiện thao tác này." });
                }

                // Cập nhật CSDL
                using (var dbContext = new BVTL_REPORTINGEntities())
                {
                    var api = dbContext.BVTL_API.FirstOrDefault(x => x.Api_Id == apiId);
                    if (api == null)
                    {
                        return Json(new { success = false, message = "Không tìm thấy thông tin API." });
                    }

                    api.TimeReCall = timeLoop;
                    api.IsActive = active;
                    dbContext.SaveChanges();

                    // Cập nhật Trigger của Quartz
                    var processList = _processService.GetListProcess();
                    var processItem = processList.FirstOrDefault(x => x.Code == api.Api_Code || x.ReportId == api.ReportId);
                    if (processItem != null)
                    {
                        processItem.TimeLoop = timeLoop;
                        processItem.Active = active;
                        await JobScheduleChangeTimeloop.ChangeTimeloop(processItem);
                    }
                }

                AddLog($"Cập nhật lịch chạy API (ID: {apiId}): TimeLoop = {timeLoop}, Active = {active}");
                return Json(new { success = true, message = "Cập nhật cấu hình lịch đồng bộ thành công." });
            }
            catch (Exception ex)
            {
                log.Error("UpdateSchedule Error: " + ex.Message, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Kích hoạt chạy ngay trong luồng ngầm cho 1 API (Chỉ Admin)
        /// </summary>
        [HttpPost]
        public async Task<JsonResult> TriggerJobNow(string reportId, string apiCode = "")
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null || !user.IsAdmin)
                {
                    return Json(new { success = false, message = "Bạn không có quyền quản trị để kích hoạt tiến trình." });
                }

                string targetKey = !string.IsNullOrEmpty(apiCode) ? apiCode : reportId;
                if (string.IsNullOrEmpty(targetKey))
                {
                    return Json(new { success = false, message = "Mã tiến trình không hợp lệ." });
                }

                await JobScheduler.TriggerJobNow(targetKey);
                AddLog($"Kích hoạt chạy ngay tiến trình ngầm cho API [{targetKey}].");

                return Json(new { success = true, message = $"Tiến trình {targetKey} đã được đưa vào hàng đợi thực thi ngay!" });
            }
            catch (Exception ex)
            {
                log.Error("TriggerJobNow Error: " + ex.Message, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Kích hoạt chạy ngay toàn bộ API trong luồng ngầm (Chỉ Admin)
        /// </summary>
        [HttpPost]
        public async Task<JsonResult> TriggerAllNow()
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null || !user.IsAdmin)
                {
                    return Json(new { success = false, message = "Bạn không có quyền quản trị để thực hiện thao tác này." });
                }

                var list = _processService.GetListProcess();
                int triggered = 0;
                foreach (var item in list)
                {
                    if (item.Active)
                    {
                        await JobScheduler.TriggerJobNow(!string.IsNullOrEmpty(item.Code) ? item.Code : item.ReportId);
                        triggered++;
                    }
                }

                AddLog($"Kích hoạt chạy ngay {triggered} tiến trình đồng bộ ngầm.");
                return Json(new { success = true, message = $"Đã kích hoạt {triggered} tiến trình đồng bộ ngầm thành công!" });
            }
            catch (Exception ex)
            {
                log.Error("TriggerAllNow Error: " + ex.Message, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        #endregion

        #region DAS-08 Admin Endpoints

        /// <summary>
        /// Bật/tắt GlobalAutoSyncEnabled trong BVTL_SYS_SETTING (Chỉ Admin)
        /// </summary>
        [HttpPost]
        public async Task<JsonResult> SetGlobalAutoSync(bool enable)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null || !user.IsAdmin)
                {
                    return Json(new { success = false, message = "Bạn không có quyền quản trị để thay đổi cài đặt này." });
                }

                _governance.SetGlobalAutoSyncEnabled(enable, user.UserName);

                if (enable)
                {
                    await JobScheduler.StartAll();
                    AddLog($"[DAS-08] Admin BẬT GlobalAutoSyncEnabled.");
                }
                else
                {
                    await JobScheduler.PauseAutoSyncGroup();
                    AddLog($"[DAS-08] Admin TẮT GlobalAutoSyncEnabled.");
                }

                return Json(new { success = true, globalAutoSyncEnabled = enable, message = enable ? "Đã bật GlobalAutoSync." : "Đã tắt GlobalAutoSync." });
            }
            catch (Exception ex)
            {
                log.Error("SetGlobalAutoSync Error: " + ex.Message, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Xem nhật ký đồng bộ BVTL_API_SYNC_LOG (Chỉ Admin)
        /// </summary>
        [HttpPost]
        public JsonResult GetSyncLogs(ModelSearch modelSearch, string maDuAn = null)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null || !user.IsAdmin)
                {
                    return Json(new { success = false, message = "Bạn không có quyền xem nhật ký đồng bộ." });
                }

                using (var db = new BVTL_REPORTINGEntities())
                {
                    int page = modelSearch != null && modelSearch.currentPage > 0 ? modelSearch.currentPage : 1;
                    int pageSize = modelSearch != null && modelSearch.pageSize > 0 ? modelSearch.pageSize : 20;
                    int skip = (page - 1) * pageSize;

                    var query = db.Database.SqlQuery<SyncLogQueryRow>(@"
                        SELECT Id, Api_Code AS ApiCode, MaDuAn, Status, MessageRedacted, TriggerType, StartedAt, EndedAt
                        FROM dbo.BVTL_API_SYNC_LOG
                        WHERE (@MaDuAn IS NULL OR MaDuAn = @MaDuAn)
                        ORDER BY StartedAt DESC
                        OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY",
                        new System.Data.SqlClient.SqlParameter("MaDuAn", (object)maDuAn ?? System.DBNull.Value),
                        new System.Data.SqlClient.SqlParameter("Skip", skip),
                        new System.Data.SqlClient.SqlParameter("Take", pageSize));

                    var rows = query.ToList();
                    return Json(new { success = true, data = rows, page = page, pageSize = pageSize });
                }
            }
            catch (Exception ex)
            {
                log.Error("GetSyncLogs Error: " + ex.Message, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        private class SyncLogQueryRow
        {
            public long Id { get; set; }
            public string ApiCode { get; set; }
            public string MaDuAn { get; set; }
            public string Status { get; set; }
            public string MessageRedacted { get; set; }
            public string TriggerType { get; set; }
            public DateTime? StartedAt { get; set; }
            public DateTime? EndedAt { get; set; }
        }

        #endregion

        #region Helpers
        public static async Task SendTelegramMessage(string chatId, string message)
        {
            if (!TelegramConfig.TryGetBotToken(out string botToken))
            {
                LogManager.GetLogger(typeof(SyncDataController)).Warn("SendTelegramMessage: TelegramBotToken chưa cấu hình, bỏ qua gửi.");
                return;
            }

            string url = $"https://api.telegram.org/bot{botToken}/sendMessage";
            try
            {
                using (var client = new HttpClient())
                {
                    var parameters = new Dictionary<string, string>
                    {
                        { "chat_id", chatId },
                        { "text", message }
                    };
                    var content = new FormUrlEncodedContent(parameters);
                    await client.PostAsync(url, content);
                }
            }
            catch (Exception ex)
            {
                LogManager.GetLogger(typeof(SyncDataController)).Error("SendTelegramMessage Error: " + ex.Message);
            }
        }

        [HttpPost]
        public JsonResult GetEndTimeSync(string apiCode)
        {
            try
            {
                using (var dbContext = new BVTL_REPORTINGEntities())
                {
                    var endTimeSync = dbContext.BVTL_API
                        .Where(x => x.Api_Code == apiCode)
                        .Select(x => x.End_Time_Sync)
                        .FirstOrDefault();

                    if (endTimeSync.HasValue)
                    {
                        return Json(new { success = true, endTimeSync = endTimeSync.Value.ToString("dd/MM/yyyy HH:mm") }, JsonRequestBehavior.AllowGet);
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("GetEndTimeSync EF Error: " + ex.Message, ex);
            }

            return Json(new { success = false, message = "Không tìm thấy thông tin đồng bộ" }, JsonRequestBehavior.AllowGet);
        }

        private void AddLog(string content)
        {
            var user = Session["USER_SESSION"] as UserLogin;
            _sysLogDA.Add(
                new BVTL_QT_LOG
                {
                    ControllerName = "SyncData",
                    UserName = user != null ? user.UserName : "SYSTEM",
                    DateLog = DateTime.Now,
                    Content = content
                }
            );
        }
        #endregion
    }
}