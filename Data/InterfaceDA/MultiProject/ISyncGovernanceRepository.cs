using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IAppLockHandle : IDisposable
    {
        bool Acquired { get; }
    }

    public interface ISyncGovernanceRepository
    {
        string GetSetting(string key);
        void UpsertSetting(string key, string value, string updatedBy);
        IAppLockHandle TryAcquireAppLock(string resource, int timeoutMs = 0);
        void InsertSyncLog(SyncLogEntry entry);
        List<NotifyConfigRow> GetNotifyConfigs(string maDuAn, string channel);
        void UpdateNotifyLastSent(IEnumerable<int> ids, DateTime now);
        List<DuAnNotifyCfgDto> GetAllNotifyConfigs(string maDuAn);
        void UpsertNotifyConfig(DuAnNotifyCfgDto cfg);
        bool DeleteNotifyConfig(int id);
    }
}
