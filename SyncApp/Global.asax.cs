using log4net.Config;
using Quartz;
using Quartz.Impl;
using SyncBVTL.Push.ScheduleTasks;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using System.Web.Optimization;
using System.Web.Routing;

namespace SyncBVTL.Push
{
    // DEPRECATED (DAS-08): SyncApp scheduler is no longer the active scheduler host.
    // WebApp (IIS) is the sole Quartz.NET scheduler host as of DAS-08.
    // The scheduler here is DISABLED by default (opt-in via appSettings["SyncApp.SchedulerEnabled"]=true).
    // This project is kept in the solution for historical reference only.
    // See SyncApp/DEPRECATION_NOTICE.md for details.
    public class MvcApplication : System.Web.HttpApplication
    {
        protected void Application_Start()
        {
            AreaRegistration.RegisterAllAreas();
            FilterConfig.RegisterGlobalFilters(GlobalFilters.Filters);
            RouteConfig.RegisterRoutes(RouteTable.Routes);
            BundleConfig.RegisterBundles(BundleTable.Bundles);

            log4net.Config.XmlConfigurator.Configure();
            string logDirectory = @"C:\Logs";
            string logFilePath = Path.Combine(logDirectory, "AppStartLog.txt");

            try
            {
                if (!Directory.Exists(logDirectory))
                {
                    Directory.CreateDirectory(logDirectory);
                }
                File.AppendAllText(logFilePath, $"Application_Start called at {DateTime.Now}\n");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to write log: {ex.Message}");
            }

            // DEPRECATED: SyncApp scheduler is disabled by default (fail-closed).
            // To re-enable for emergency use only, set appSettings["SyncApp.SchedulerEnabled"]=true in appSettings.config.
            // WARNING: Running both WebApp and SyncApp schedulers simultaneously will cause duplicate sync runs.
            string schedulerEnabledRaw = ConfigurationManager.AppSettings["SyncApp.SchedulerEnabled"];
            bool schedulerEnabled = string.Equals(schedulerEnabledRaw, "true", StringComparison.OrdinalIgnoreCase)
                                    || schedulerEnabledRaw == "1";

            if (schedulerEnabled)
            {
                File.AppendAllText(logFilePath, $"[WARN] SyncApp.SchedulerEnabled=true — starting DEPRECATED SyncApp scheduler at {DateTime.Now}\n");
                JobScheduler.StartAll();
            }
            else
            {
                File.AppendAllText(logFilePath, $"[INFO] SyncApp scheduler DISABLED (SyncApp.SchedulerEnabled not set). WebApp (IIS) is the active scheduler host. {DateTime.Now}\n");
            }
        }
    }
}
