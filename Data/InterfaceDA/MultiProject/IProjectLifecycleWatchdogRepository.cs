using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectLifecycleWatchdogRepository
    {
        IAppLockHandle TryAcquireWatchdogLock(string resource = "DAS_LIFECYCLE_WATCHDOG", int timeoutMs = 0);
        List<DuAnV2Dto> GetAllProjects();
        void UpdateLifecycleStatus(string maDuAn, string newLifecycleStatus, string updatedBy);
        bool HasExpirySnapshotHook(string maDuAn);
        void InsertExpirySnapshotHook(string maDuAn, string periodLabel, string createdBy);
        string GetSetting(string key);
        void UpsertSetting(string key, string value, string updatedBy);
        void WriteAuditLog(AuditLogDto audit);
    }
}
