using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectArchiveRepository
    {
        List<DuAnSnapshotDto> GetSnapshots(string maDuAn = null);
        DuAnSnapshotDto GetSnapshotById(long id);
        List<DuAnSnapshotDto> GetPendingSnapshots();
        long InsertSnapshot(DuAnSnapshotDto dto);
        void UpdateSnapshotCompleted(long id, string snapshotType, string filePath, string sha256Hash, long fileSizeBytes, string updatedBy);
        AuditLogPagedResult QueryAuditLogs(AuditLogFilterRequest filter);
        List<AuditLogDto> GetProjectAuditLogsForArchive(string maDuAn, int maxRows = 5000);
        void WriteAuditLog(AuditLogDto audit);
    }
}
