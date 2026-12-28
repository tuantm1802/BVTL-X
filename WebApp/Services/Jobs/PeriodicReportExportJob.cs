using Data.Admin;
using Data.InterfaceDA.Admin;
using log4net;
using Quartz;
using System;
using System.Threading.Tasks;

namespace WebApp.Services.Jobs
{
    [DisallowConcurrentExecution]
    public class PeriodicReportExportJob : IJob
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private readonly IReportExportService _reportExportService;
        private readonly IScheduledReportDA _scheduledReportDA;

        public PeriodicReportExportJob()
        {
            _scheduledReportDA = new ScheduledReportDA();
            _reportExportService = new ReportExportService(_scheduledReportDA);
        }

        public async Task Execute(IJobExecutionContext context)
        {
            try
            {
                log.Info("[PeriodicReportExportJob] Bắt đầu kích hoạt kiểm tra và xuất báo cáo tự động định kỳ...");
                var settings = _scheduledReportDA.GetSettings();

                if (!settings.IsActive)
                {
                    log.Info("[PeriodicReportExportJob] Tính năng tự động xuất báo cáo đang TẮT (AutoExportReport_Active = 0). Bỏ qua thực thi.");
                    return;
                }

                // Tính toán tháng cần xuất: Xuất số liệu của tháng trước
                var now = DateTime.Now;
                int targetMonth = now.Month == 1 ? 12 : now.Month - 1;
                int targetYear = now.Month == 1 ? now.Year - 1 : now.Year;

                log.Info($"[PeriodicReportExportJob] Mục tiêu xuất báo cáo: Tháng {targetMonth:D2}/{targetYear}...");

                var results = await _reportExportService.ExecuteAllMonthlyReportsAsync(targetYear, targetMonth, "AutoSchedule", "QuartzScheduler");
                log.Info($"[PeriodicReportExportJob] Hoàn thành job xuất báo cáo tháng {targetMonth:D2}/{targetYear}. Số báo cáo đã xử lý: {results.Count}");

                // DAS-22: Best-effort hook for active GENERIC_REDCAP projects with REDCAP_REPORT_DEF
                try
                {
                    var projRepo = new Data.MultiProject.ProjectManagementRepository();
                    var reportSvc = new Data.MultiProject.GenericReportService();
                    var adminUser = new Model.ModelExtend.Base.UserLogin { UserID = 0, UserName = "QuartzScheduler", IsAdmin = true };
                    var periodKey = $"{targetYear:0000}-{targetMonth:00}";
                    var genericProjects = projRepo.GetAllProjects()
                        .FindAll(p => p.IsActive && string.Equals(p.ProjectType, Model.ModelExtend.MultiProject.ProjectType.GenericRedcap, StringComparison.OrdinalIgnoreCase));

                    foreach (var p in genericProjects)
                    {
                        var defs = reportSvc.GetReports(p.MaDuAn, activeOnly: true);
                        foreach (var def in defs)
                        {
                            var runRes = reportSvc.RunReport(new Model.ModelExtend.MultiProject.ReportRunRequest
                            {
                                MaDuAn = p.MaDuAn,
                                ReportCode = def.ReportCode,
                                PeriodType = def.PeriodType,
                                PeriodKey = periodKey
                            }, adminUser);
                            if (runRes.Success)
                                log.Info($"[PeriodicReportExportJob][{p.MaDuAn}] Đã tính báo cáo {def.ReportCode} ({periodKey}).");
                        }
                    }
                }
                catch (Exception exGen)
                {
                    log.Warn("[PeriodicReportExportJob] GENERIC_REDCAP report hook non-fatal: " + exGen.Message);
                }
            }
            catch (Exception ex)
            {
                log.Error("[PeriodicReportExportJob] Lỗi không xử lý được trong quá trình chạy Job: " + ex.Message, ex);
            }
        }
    }
}
