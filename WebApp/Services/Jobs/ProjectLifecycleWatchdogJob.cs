using Data.Admin;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using log4net;
using Model.Model;
using Quartz;
using System;
using System.Threading.Tasks;

namespace WebApp.Services.Jobs
{
    [DisallowConcurrentExecution]
    public class ProjectLifecycleWatchdogJob : IJob
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(ProjectLifecycleWatchdogJob));
        private readonly ISyncGovernanceService _governance = new SyncGovernanceService();
        private readonly IProjectLifecycleWatchdogService _watchdog;
        private readonly ISysLogDA _sysLogDA = new SysLogDA();

        public ProjectLifecycleWatchdogJob()
        {
            _watchdog = new ProjectLifecycleWatchdogService(null, null, _governance);
        }

        public async Task Execute(IJobExecutionContext context)
        {
            try
            {
                var notifier = new TelegramNotifier(null, _governance);
                var result = await _watchdog.RunDailyCheckAsync(
                    DateTime.Now,
                    "SYSTEM_WATCHDOG",
                    (maDuAn, msg) => notifier.SendProjectMessageAsync(maDuAn, msg));

                string summary = result.SkippedDueToLock
                    ? "Bỏ qua lượt quét Lifecycle Watchdog (lock đang bận)."
                    : $"Lifecycle Watchdog hoàn tất: quét {result.ProjectsScanned} dự án, cập nhật trạng thái {result.StatusesUpdated}, gửi cảnh báo {result.WarningsSent} (tạm hoãn cooldown {result.WarningsSuppressed}), xếp hàng snapshot {result.SnapshotsQueued}, lỗi {result.Errors.Count}.";

                log.Info("[ProjectLifecycleWatchdogJob] " + summary);
                _sysLogDA.Add(new BVTL_QT_LOG
                {
                    ControllerName = "LifecycleWatchdogJob",
                    UserName = "SYSTEM_WATCHDOG",
                    DateLog = DateTime.Now,
                    Content = summary
                });
            }
            catch (Exception ex)
            {
                log.Error("[ProjectLifecycleWatchdogJob] Lỗi không xử lý được: " + ex.Message, ex);
            }
        }
    }
}
