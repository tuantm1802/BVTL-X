using Model.ModelExtend.MultiProject;
using System;
using System.Threading.Tasks;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectLifecycleWatchdogService
    {
        Task<LifecycleWatchdogRunResult> RunDailyCheckAsync(
            DateTime? now = null,
            string actorUserName = "SYSTEM_WATCHDOG",
            Func<string, string, Task> sendTelegramAsync = null);
    }
}
