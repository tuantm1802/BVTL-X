using Data.Admin;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using log4net;
using Model.Model;
using Model.ModelExtend.API;
using Quartz;
using Quartz.Impl;
using Quartz.Impl.Matchers;
using WebApp.Services.Jobs;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Net;
using System.Threading.Tasks;

namespace WebApp.Services.ScheduleTasks
{
    public class JobScheduler
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(JobScheduler));
        private static readonly ISysLogDA _sysLogDA = new SysLogDA();

        public const string ReportingGroupName = "ReportingGroup";
        public const string LifecycleWatchdogCron = "0 0 7 * * ?";

        public static IScheduler Scheduler { get; set; }
        public static bool IsAutoSyncEnabled { get; set; } = false;
        public static DateTime? LastStartedTime { get; set; }

        public static bool ShouldScheduleAutoSync()
        {
            try
            {
                ISyncGovernanceService gov = new SyncGovernanceService();
                return gov.IsGlobalAutoSyncEnabled();
            }
            catch
            {
                return false;
            }
        }

        public static async Task StartAll()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

                NameValueCollection properties = new NameValueCollection();
                properties["quartz.threadPool.threadCount"] = "50";
                properties["quartz.scheduler.instanceName"] = "WebApp_AutoSyncScheduler";

                ISchedulerFactory sf = new StdSchedulerFactory(properties);
                Scheduler = await sf.GetScheduler();

                if (Scheduler.IsStarted)
                {
                    await Scheduler.Clear();
                }
                else
                {
                    await Scheduler.Start();
                }

                LastStartedTime = DateTime.Now;
                int scheduledCount = 0;

                // --- PeriodicReportExportJob is ALWAYS scheduled regardless of GlobalAutoSyncEnabled ---
                try
                {
                    var scheduledReportDA = new ScheduledReportDA();
                    var settings = scheduledReportDA.GetSettings();

                    IJobDetail job_ExportReport = JobBuilder.Create<PeriodicReportExportJob>()
                        .WithIdentity("Job_PeriodicReportExport", "ReportingGroup")
                        .Build();

                    int day = settings.RunDay > 0 && settings.RunDay <= 28 ? settings.RunDay : 5;
                    int hour = settings.RunHour >= 0 && settings.RunHour <= 23 ? settings.RunHour : 8;
                    string cronExpr = $"0 0 {hour} {day} * ?";

                    ITrigger trigger_ExportReport = TriggerBuilder.Create()
                        .WithIdentity("Trigger_PeriodicReportExport", "ReportingGroup")
                        .WithCronSchedule(cronExpr)
                        .Build();

                    await Scheduler.ScheduleJob(job_ExportReport, trigger_ExportReport);
                    scheduledCount++;
                    log.Info($"Đăng ký PeriodicReportExportJob thành công với Cron: {cronExpr}");
                }
                catch (Exception exReport)
                {
                    log.Error("Lỗi đăng ký PeriodicReportExportJob: " + exReport.Message, exReport);
                }

                // --- ProjectLifecycleWatchdogJob is ALWAYS scheduled regardless of GlobalAutoSyncEnabled ---
                try
                {
                    IJobDetail job_Watchdog = JobBuilder.Create<ProjectLifecycleWatchdogJob>()
                        .WithIdentity("Job_ProjectLifecycleWatchdog", ReportingGroupName)
                        .Build();

                    ITrigger trigger_Watchdog = TriggerBuilder.Create()
                        .WithIdentity("Trigger_ProjectLifecycleWatchdog", ReportingGroupName)
                        .WithCronSchedule(LifecycleWatchdogCron)
                        .Build();

                    await Scheduler.ScheduleJob(job_Watchdog, trigger_Watchdog);
                    scheduledCount++;
                    log.Info($"Đăng ký ProjectLifecycleWatchdogJob thành công với Cron: {LifecycleWatchdogCron}");
                }
                catch (Exception exWatchdog)
                {
                    log.Error("Lỗi đăng ký ProjectLifecycleWatchdogJob: " + exWatchdog.Message, exWatchdog);
                }

                // --- AutoSyncGroup: only if GlobalAutoSyncEnabled=true ---
                bool autoSyncEnabled = ShouldScheduleAutoSync();
                IsAutoSyncEnabled = autoSyncEnabled;

                if (!autoSyncEnabled)
                {
                    log.Info("[JobScheduler.StartAll] GlobalAutoSyncEnabled=false — AutoSyncGroup SKIPPED. PeriodicReportExportJob is running.");
                }
                else
                {
                    ProcessService processService = new ProcessService();
                    List<ProcessModel> processModels = processService.GetListProcess();

                    foreach (ProcessModel item in processModels)
                    {
                        if (item.Active)
                        {
                            try
                            {
                                string jobIdentifier = !string.IsNullOrEmpty(item.Code) ? item.Code : item.ReportId;
                                JobKey jobKey = new JobKey(jobIdentifier + "_Job", "AutoSyncGroup");
                                TriggerKey triggerKey = new TriggerKey("trigger_" + jobIdentifier + "Job", "AutoSyncGroup");

                                IJobDetail job = JobBuilder.Create<GetDataAPIJob>()
                                    .WithIdentity(jobKey)
                                    .Build();
                                job.JobDataMap["Data"] = item;
                                job.JobDataMap["IsManual"] = false;
                                job.JobDataMap["IsAdmin"] = false;

                                ITrigger trigger;
                                if (item.TimeLoop <= 23 && item.TimeLoop >= 0)
                                {
                                    trigger = TriggerBuilder.Create()
                                        .WithIdentity(triggerKey)
                                        .StartNow()
                                        .WithCronSchedule($"0 0 {item.TimeLoop} * * ?")
                                        .Build();
                                }
                                else
                                {
                                    int interval = item.TimeLoop >= 30 ? item.TimeLoop : 60;
                                    trigger = TriggerBuilder.Create()
                                        .WithIdentity(triggerKey)
                                        .StartNow()
                                        .WithSimpleSchedule(x => x
                                            .WithIntervalInSeconds(interval)
                                            .RepeatForever())
                                        .Build();
                                }

                                await Scheduler.ScheduleJob(job, trigger);
                                scheduledCount++;
                            }
                            catch (Exception exItem)
                            {
                                log.Error($"[JobScheduler.StartAll] Lỗi khi đăng ký Job cho API [{item.Code}] (ReportId: {item.ReportId}): {exItem.Message}", exItem);
                            }
                        }
                    }
                }

                var sysLog = new BVTL_QT_LOG
                {
                    ControllerName = "JobScheduler",
                    UserName = "SYSTEM",
                    DateLog = DateTime.Now,
                    Content = $"Khởi động Quartz.NET Scheduler thành công. AutoSync={autoSyncEnabled}. Tổng {scheduledCount} tiến trình (bao gồm xuất báo cáo định kỳ)."
                };
                _sysLogDA.Add(sysLog);
                log.Info($"Quartz Scheduler started. AutoSync={autoSyncEnabled}, {scheduledCount} jobs scheduled.");
            }
            catch (Exception ex)
            {
                log.Error($"Lỗi khi khởi động JobScheduler.StartAll: {ex.Message}", ex);
            }
        }

        public static async Task Shutdown()
        {
            try
            {
                if (Scheduler != null && !Scheduler.IsShutdown)
                {
                    await Scheduler.Shutdown(true);
                    log.Info("Quartz Scheduler shutdown successfully.");
                }
            }
            catch (Exception ex)
            {
                log.Error($"Lỗi khi Shutdown Scheduler: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Pauses only AutoSyncGroup triggers; PeriodicReportExportJob (ReportingGroup) continues unaffected.
        /// </summary>
        public static async Task PauseAutoSyncGroup()
        {
            if (Scheduler != null && Scheduler.IsStarted)
            {
                await Scheduler.PauseJobs(GroupMatcher<JobKey>.GroupEquals("AutoSyncGroup"));
                IsAutoSyncEnabled = false;
            }
        }

        /// <summary>
        /// Legacy alias kept for callers that do not need report-job safety.
        /// Internally delegates to PauseAutoSyncGroup to avoid pausing PeriodicReportExportJob.
        /// </summary>
        public static Task PauseAll() => PauseAutoSyncGroup();

        public static async Task ResumeAll()
        {
            // Always call StartAll so that AutoSync jobs are created when the flag
            // was OFF at startup and no AutoSyncGroup entries exist yet.
            IsAutoSyncEnabled = true;
            await StartAll();
        }

        public static async Task TriggerJobNow(string key)
        {
            if (Scheduler != null)
            {
                // Thử tìm theo Key chính (Code_Job hoặc ReportId_Job)
                JobKey jobKey = new JobKey(key + "_Job", "AutoSyncGroup");
                if (!await Scheduler.CheckExists(jobKey))
                {
                    jobKey = new JobKey(key, "AutoSyncGroup");
                }

                if (await Scheduler.CheckExists(jobKey))
                {
                    // Trigger with manual/admin flags so governance gate is bypassed correctly
                    var triggerDataMap = new JobDataMap();
                    triggerDataMap["IsManual"] = true;
                    triggerDataMap["IsAdmin"] = true;
                    await Scheduler.TriggerJob(jobKey, triggerDataMap);
                }
                else
                {
                    // Tạo job tạm thời để chạy ngay nếu chưa có trong Scheduler
                    ProcessService processService = new ProcessService();
                    var list = processService.GetListProcess();
                    var item = list.Find(x => x.Code == key || x.ReportId == key);
                    if (item != null)
                    {
                        string jobIdentifier = !string.IsNullOrEmpty(item.Code) ? item.Code : item.ReportId;
                        JobKey tempJobKey = new JobKey(jobIdentifier + "_Job", "AutoSyncGroup");
                        IJobDetail job = JobBuilder.Create<GetDataAPIJob>()
                            .WithIdentity(tempJobKey)
                            .Build();
                        job.JobDataMap["Data"] = item;
                        job.JobDataMap["IsManual"] = true;
                        job.JobDataMap["IsAdmin"] = true;

                        ITrigger trigger = TriggerBuilder.Create()
                            .WithIdentity("temp_trigger_" + jobIdentifier, "AutoSyncGroup")
                            .StartNow()
                            .Build();

                        await Scheduler.ScheduleJob(job, trigger);
                    }
                }
            }
        }

        public static async Task ReschedulePeriodicReportJob(int runDay, int runHour)
        {
            if (Scheduler != null)
            {
                TriggerKey triggerKey = new TriggerKey("Trigger_PeriodicReportExport", "ReportingGroup");
                JobKey jobKey = new JobKey("Job_PeriodicReportExport", "ReportingGroup");

                int day = runDay > 0 && runDay <= 28 ? runDay : 5;
                int hour = runHour >= 0 && runHour <= 23 ? runHour : 8;
                string cronExpr = $"0 0 {hour} {day} * ?";

                ITrigger newTrigger = TriggerBuilder.Create()
                    .WithIdentity(triggerKey)
                    .WithCronSchedule(cronExpr)
                    .Build();

                if (await Scheduler.CheckExists(triggerKey))
                {
                    await Scheduler.RescheduleJob(triggerKey, newTrigger);
                    log.Info($"Rescheduled PeriodicReportExportJob to Cron: {cronExpr}");
                }
                else
                {
                    IJobDetail job = JobBuilder.Create<PeriodicReportExportJob>()
                        .WithIdentity(jobKey)
                        .Build();
                    await Scheduler.ScheduleJob(job, newTrigger);
                    log.Info($"Created & Scheduled PeriodicReportExportJob to Cron: {cronExpr}");
                }
            }
        }

        public static async Task TriggerExportReportNow()
        {
            if (Scheduler != null)
            {
                JobKey jobKey = new JobKey("Job_PeriodicReportExport", "ReportingGroup");
                if (await Scheduler.CheckExists(jobKey))
                {
                    await Scheduler.TriggerJob(jobKey);
                }
                else
                {
                    IJobDetail job = JobBuilder.Create<PeriodicReportExportJob>()
                        .WithIdentity(jobKey)
                        .Build();

                    ITrigger tempTrigger = TriggerBuilder.Create()
                        .WithIdentity("Temp_Trigger_PeriodicReportExport", "ReportingGroup")
                        .StartNow()
                        .Build();

                    await Scheduler.ScheduleJob(job, tempTrigger);
                }
            }
        }

        public static async Task TriggerLifecycleWatchdogNow()
        {
            if (Scheduler != null)
            {
                JobKey jobKey = new JobKey("Job_ProjectLifecycleWatchdog", ReportingGroupName);
                if (await Scheduler.CheckExists(jobKey))
                {
                    await Scheduler.TriggerJob(jobKey);
                }
                else
                {
                    IJobDetail job = JobBuilder.Create<ProjectLifecycleWatchdogJob>()
                        .WithIdentity(jobKey)
                        .Build();

                    ITrigger tempTrigger = TriggerBuilder.Create()
                        .WithIdentity("Temp_Trigger_ProjectLifecycleWatchdog", ReportingGroupName)
                        .StartNow()
                        .Build();

                    await Scheduler.ScheduleJob(job, tempTrigger);
                }
            }
        }
    }
}
