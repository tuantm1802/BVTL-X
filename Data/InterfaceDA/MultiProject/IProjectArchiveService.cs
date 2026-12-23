using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectArchiveService
    {
        List<DuAnSnapshotDto> GetSnapshots(string maDuAn = null);
        ProjectOperationResult<DuAnSnapshotDto> CreateFrozenSnapshot(
            SnapshotCreateRequest request,
            string archiveRootDir,
            string actorUserName,
            long? actorUserId = null,
            string ipAddress = null,
            DateTime? now = null);
        SnapshotProcessPendingResult ProcessPendingSnapshots(
            string archiveRootDir,
            string actorUserName,
            long? actorUserId = null,
            string ipAddress = null,
            DateTime? now = null);
        ProjectOperationResult<SnapshotDownloadResult> LoadSnapshotForDownload(
            long snapshotId,
            string archiveRootDir,
            string actorUserName,
            long? actorUserId = null,
            string ipAddress = null);
        AuditLogPagedResult QueryAuditLogs(AuditLogFilterRequest filter);
        List<AuditLogDto> GetAuditLogsForExport(AuditLogFilterRequest filter);
    }
}
