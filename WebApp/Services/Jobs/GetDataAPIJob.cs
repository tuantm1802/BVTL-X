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
using Model.ModelExtend.MultiProject;
using Quartz;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using WebApp.Services;

namespace WebApp.Services.Jobs
{
    public class GetDataAPIJob : IJob
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(GetDataAPIJob));
        private readonly ISyncDataFromApi_SaveToDB _syncService = new SyncDataFromApi_SaveToDB();
        private readonly ISysLogDA _sysLogDA = new SysLogDA();
        private readonly ISyncGovernanceService _gov = new SyncGovernanceService();
        private readonly IApiRegistryService _apiRegistry = new ApiRegistryService();

        public async Task Execute(IJobExecutionContext context)
        {
            var startedAt = DateTime.Now;
            ProcessModel data = null;
            string apiCode = "UNKNOWN";
            bool isManual = false;
            bool isAdmin = false;

            try
            {
                JobDataMap dataMap = context.MergedJobDataMap;
                data = dataMap.Contains("Data") ? (ProcessModel)dataMap["Data"] : null;
                isManual = dataMap.Contains("IsManual") && dataMap.GetBoolean("IsManual");
                isAdmin = dataMap.Contains("IsAdmin") && dataMap.GetBoolean("IsAdmin");

                if (data == null || !data.Active) return;
                apiCode = !string.IsNullOrEmpty(data.Code) ? data.Code : data.ReportId;

                log.Info($"[GetDataAPIJob] Bắt đầu đồng bộ API: {data.ReportId} ({apiCode}) isManual={isManual} isAdmin={isAdmin}");

                // Governance gate
                using (var ticket = _gov.BeginSyncRun(apiCode, data.MaDuAn, isAdmin, isManual, startedAt))
                {
                    if (!ticket.Proceed)
                    {
                        _gov.WriteSyncLog(new SyncLogEntry
                        {
                            ApiCode = apiCode,
                            MaDuAn = data.MaDuAn,
                            Status = ticket.SkipStatus,
                            Message = ticket.SkipReason,
                            IsManual = isManual,
                            StartedAt = startedAt
                        });
                        log.Info($"[GetDataAPIJob] {apiCode} -> {ticket.SkipStatus}: {ticket.SkipReason}");
                        return;
                    }

                    // Resolve decrypted token
                    string token;
                    try
                    {
                        token = _apiRegistry.ResolveDecryptedToken(data.Token);
                    }
                    catch (Exception exToken)
                    {
                        string errMsg = $"Không thể giải mã TokenApi cho {apiCode}: {exToken.Message}";
                        log.Error(errMsg, exToken);
                        _gov.WriteSyncLog(new SyncLogEntry
                        {
                            ApiCode = apiCode,
                            MaDuAn = data.MaDuAn,
                            Status = "FAILED",
                            Message = errMsg,
                            IsManual = isManual,
                            StartedAt = startedAt,
                            DurationMs = (long)(DateTime.Now - startedAt).TotalMilliseconds
                        });
                        return;
                    }

                    BaseResult result = null;
                    try
                    {
                        result = await _syncService.GetDataFromApi_SaveToDB(
                            data.Url,
                            token,
                            data.ReportId,
                            data.MaDuAn,
                            data.TableNames,
                            data.Code,
                            data.RawOrLabel
                        );
                    }
                    catch (Exception exSync)
                    {
                        result = new BaseResult { Success = false, Message = exSync.Message };
                    }

                    long durationMs = (long)(DateTime.Now - startedAt).TotalMilliseconds;
                    string status = (result != null && result.Success) ? "SUCCESS" : "FAILED";
                    string message = result?.Message ?? "Không có kết quả.";

                    // Write governance sync log (auto-redacted)
                    _gov.WriteSyncLog(new SyncLogEntry
                    {
                        ApiCode = apiCode,
                        MaDuAn = data.MaDuAn,
                        Status = status,
                        Message = message,
                        IsManual = isManual,
                        StartedAt = startedAt,
                        DurationMs = durationMs
                    });

                    // Write BVTL_QT_LOG
                    var sysLog = new BVTL_QT_LOG
                    {
                        ControllerName = "AutoSyncJob",
                        UserName = isManual ? "ADMIN_MANUAL" : "SYSTEM_SCHEDULER",
                        DateLog = DateTime.Now,
                        Content = $"Đồng bộ API [{data.ReportId} - {apiCode}]: {(result != null && result.Success ? "Thành công" : "Lỗi - " + message)}"
                    };
                    _sysLogDA.Add(sysLog);

                    // Per-project Telegram notification
                    try
                    {
                        string tgMsg = $"[AutoSync] API {data.ReportId} ({apiCode})\nKết quả: {(result != null && result.Success ? "Thành công" : "Lỗi: " + message)}\nThời gian: {DateTime.Now:dd/MM/yyyy HH:mm:ss}";
                        var notifier = new TelegramNotifier(null, _gov);
                        await notifier.SendProjectMessageAsync(data.MaDuAn, tgMsg);
                    }
                    catch (Exception exTg)
                    {
                        log.Warn($"Không thể gửi Telegram: {exTg.Message}");
                    }

                    // File log
                    try
                    {
                        string logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Log", "AutoSync");
                        if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
                        string logFileName = $"Sync_{apiCode}_{DateTime.Now:yyyyMMdd}.log";
                        string logPath = Path.Combine(logDir, logFileName);
                        string logLine = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{status}] {data.ReportId}: {message}\r\n";
                        File.AppendAllText(logPath, logLine);
                    }
                    catch (Exception exFile)
                    {
                        log.Warn($"Không thể ghi file log: {exFile.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error($"Exception trong GetDataAPIJob.Execute [{apiCode}]: {ex.Message}", ex);
            }
        }
    }
}
