using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface ISyncGovernanceService
    {
        bool IsGlobalAutoSyncEnabled();
        void SetGlobalAutoSyncEnabled(bool enabled, string actorUserName);
        SyncRunTicket BeginSyncRun(string apiCode, string maDuAn, bool isAdmin, bool isManual, DateTime? now = null);
        void WriteSyncLog(SyncLogEntry entry);
        NotifyRoutingResult ResolveTelegramTargets(string maDuAn, DateTime? now = null);
        void MarkNotified(IEnumerable<int> configIds, DateTime now);
    }
}
