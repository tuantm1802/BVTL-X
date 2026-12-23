using Data.Admin;
using Data.InterfaceDA.Admin;
using log4net;
using Model.Model;
using Model.ModelExtend.API;
using Quartz;
using Quartz.Impl;
using SyncBVTL.Push.Jobs;
using SyncBVTL.Push.Jobs.PAJobs;
using SyncBVTL.Push.Services;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Configuration;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace SyncBVTL.Push.ScheduleTasks
{
    public class JobScheduler
    {
        static string logDirectory = ConfigurationManager.AppSettings.Get("LogDirectory");
        static ISysLogDA _sysLogDA = new SysLogDA();
        static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public static IScheduler Scheduler { get; set; }

        public static async Task StartAll()
        {
            if (!string.IsNullOrEmpty(logDirectory))
            {
                var directory = logDirectory + "\\Sync-log";
                if (!Directory.Exists(directory))
                    Directory.CreateDirectory(directory);
                if (Directory.GetCurrentDirectory() != directory)
                {
                    Directory.SetCurrentDirectory(logDirectory);

                    if (!Directory.Exists("Sync-log"))
                    {
                        Directory.CreateDirectory("Sync-log");
                    }
                    Directory.SetCurrentDirectory(directory);
                }
            }

            ProcessService processService = new ProcessService();
            List<ProcessModel> processModels = processService.GetListProcess();
           
            NameValueCollection properties = new NameValueCollection();
            properties["quartz.threadPool.threadCount"] = "100";

            ISchedulerFactory sf = new StdSchedulerFactory(properties);
            Scheduler = sf.GetScheduler().Result;

            // Xóa hết các job cũ
            var currentlyExecuting = Scheduler.GetCurrentlyExecutingJobs().Result;

            foreach (var job in currentlyExecuting)
            {
                await Scheduler.UnscheduleJob(job.Trigger.Key);
                await Scheduler.DeleteJob(job.JobDetail.Key);
            }

            await Scheduler.Start();

            var log = new BVTL_QT_LOG
            {
                ControllerName = "JobScheduler",
                UserName = "",
                DateLog = DateTime.Now,
                Content = "Gọi hàm SyncBVTL.Push.ScheduleTasks.JobScheduler.StartAll | GetDataAPIJob"
            };
            _sysLogDA.Add(log);
            

            #region Các job thực thi các tiến trình đồng bộ dữ liệu
            foreach (ProcessModel item in processModels)
            {
                if (item.Active)
                {
                    try
                    {
                        string jobIdentifier = !string.IsNullOrEmpty(item.Code) ? item.Code : item.ReportId;
                        IJobDetail job_GetDataAPIJob = JobBuilder.Create<GetDataAPIJob>().WithIdentity(jobIdentifier + "_Job").Build();
                        job_GetDataAPIJob.JobDataMap["Data"] = item;
                        ITrigger trigger_GetDataAPIJob;
                        if (item.TimeLoop <= 23 && item.TimeLoop >= 0)
                        {
                            // Chạy theo giờ cố định mỗi ngày (ví dụ: TimeLoop = 23 -> chạy lúc 23:00)
                            trigger_GetDataAPIJob = TriggerBuilder.Create()
                                .WithIdentity("trigger_" + jobIdentifier + "Job")
                                .StartNow()
                                .WithCronSchedule($"0 0 {item.TimeLoop} * * ?")
                                .Build();
                        }
                        else
                        {
                            // Chạy lặp lại theo khoảng thời gian giây
                            trigger_GetDataAPIJob = TriggerBuilder.Create()
                                .WithIdentity("trigger_" + jobIdentifier + "Job")
                                .StartNow()
                                .WithSimpleSchedule(x => x
                                .WithIntervalInSeconds(item.TimeLoop)
                                .RepeatForever())
                                .Build();
                        }
                        await Scheduler.ScheduleJob(job_GetDataAPIJob, trigger_GetDataAPIJob);
                    }
                    catch (Exception exItem)
                    {
                        // Ghi log lỗi nếu một API không lập lịch được để không chặn toàn bộ tiến trình
                    }
                }
            }
            
            System.Net.ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            // Gửi thông báo qua Telegram — token đọc từ appSettings["TelegramBotToken"]
            string telegramBotToken = ConfigurationManager.AppSettings["TelegramBotToken"];
            if (!string.IsNullOrWhiteSpace(telegramBotToken))
            {
                string rawChatIds = ConfigurationManager.AppSettings["TelegramDefaultChatIds"] ?? string.Empty;
                string[] chatIds = rawChatIds.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                string startMsg = "🎉 Tất cả các job đã được khởi chạy thành công! [" + DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss") + "][JobScheduler:StartAll]";
                foreach (var cid in chatIds)
                {
                    var notifier = new TelegramNotifier(telegramBotToken, cid.Trim());
                    await notifier.SendMessageAsync(startMsg);
                }
            }
            else
            {
                JobScheduler.log.Warn("JobScheduler.StartAll: TelegramBotToken chưa cấu hình, bỏ qua gửi thông báo Telegram.");
            }

            #endregion
        }

        public static async Task SendTelegramMessage(string chatId, string message)
        {
            string botToken = ConfigurationManager.AppSettings["TelegramBotToken"];
            if (string.IsNullOrWhiteSpace(botToken))
            {
                log.Warn("JobScheduler.SendTelegramMessage: TelegramBotToken chưa cấu hình, bỏ qua gửi.");
                return;
            }

            string url = $"https://api.telegram.org/bot{botToken}/sendMessage";
            try
            {
                using (var client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(30);
                    var parameters = new Dictionary<string, string>
                    {
                        { "chat_id", chatId },
                        { "text", message }
                    };
                    var content = new FormUrlEncodedContent(parameters);
                    content.Headers.Clear();
                    content.Headers.Add("Content-Type", "application/x-www-form-urlencoded");
                    HttpResponseMessage _response = await client.PostAsync(url, content).ConfigureAwait(false);

                    if (!_response.IsSuccessStatusCode)
                    {
                        string error = await _response.Content.ReadAsStringAsync();
                        log.Warn($"JobScheduler.SendTelegramMessage: HTTP {_response.StatusCode} - {error}");
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error($"JobScheduler.SendTelegramMessage: {ex.Message}");
            }
        }


    }
}