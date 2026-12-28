using Data.InterfaceDA.MultiProject;
using log4net;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;

namespace Data.MultiProject
{
    public class ProjectLifecycleWatchdogRepository : IProjectLifecycleWatchdogRepository
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(ProjectLifecycleWatchdogRepository));
        private readonly ISyncGovernanceRepository _governanceRepo;
        private readonly IProjectManagementRepository _projectMgmtRepo;

        public ProjectLifecycleWatchdogRepository(
            ISyncGovernanceRepository governanceRepo = null,
            IProjectManagementRepository projectMgmtRepo = null)
        {
            _governanceRepo = governanceRepo ?? new SyncGovernanceRepository();
            _projectMgmtRepo = projectMgmtRepo ?? new ProjectManagementRepository();
        }

        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var objectId = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@TableName, 'U')", new SqlParameter("TableName", "dbo." + tableName))
                .FirstOrDefault();
            return objectId != null;
        }

        public IAppLockHandle TryAcquireWatchdogLock(string resource = "DAS_LIFECYCLE_WATCHDOG", int timeoutMs = 0)
        {
            return _governanceRepo.TryAcquireAppLock(resource, timeoutMs);
        }

        public List<DuAnV2Dto> GetAllProjects()
        {
            return _projectMgmtRepo.GetAllProjects();
        }

        public void UpdateLifecycleStatus(string maDuAn, string newLifecycleStatus, string updatedBy)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return;
            using (var db = new BVTL_REPORTINGEntities())
            {
                db.Database.ExecuteSqlCommand(@"
                    UPDATE dbo.BVTL_DU_AN
                    SET LifecycleStatus = @Status,
                        UpdatedBy = @UpdatedBy,
                        UpdatedDate = GETDATE()
                    WHERE maduan = @MaDuAn",
                    new SqlParameter("Status", (object)newLifecycleStatus ?? DBNull.Value),
                    new SqlParameter("UpdatedBy", (object)updatedBy ?? DBNull.Value),
                    new SqlParameter("MaDuAn", maDuAn.Trim()));
            }
        }

        public bool HasExpirySnapshotHook(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return false;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_SNAPSHOT")) return false;
                var cnt = db.Database.SqlQuery<int>(@"
                    SELECT COUNT(1)
                    FROM dbo.BVTL_DU_AN_SNAPSHOT
                    WHERE MaDuAn = @MaDuAn
                      AND SnapshotType IN ('EXPIRED_AUTO_PENDING', 'EXPIRED_FROZEN', 'FINAL_ARCHIVE')",
                    new SqlParameter("MaDuAn", maDuAn.Trim())).FirstOrDefault();
                return cnt > 0;
            }
        }

        public void InsertExpirySnapshotHook(string maDuAn, string periodLabel, string createdBy)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_SNAPSHOT")) return;
                db.Database.ExecuteSqlCommand(@"
                    INSERT INTO dbo.BVTL_DU_AN_SNAPSHOT
                        (MaDuAn, SnapshotType, PeriodLabel, FilePath, Sha256Hash, FileSizeBytes, CreatedBy, CreatedAt)
                    VALUES
                        (@MaDuAn, 'EXPIRED_AUTO_PENDING', @PeriodLabel, NULL, NULL, 0, @CreatedBy, GETDATE())",
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("PeriodLabel", (object)periodLabel ?? DBNull.Value),
                    new SqlParameter("CreatedBy", (object)createdBy ?? DBNull.Value));
            }
        }

        public string GetSetting(string key)
        {
            return _governanceRepo.GetSetting(key);
        }

        public void UpsertSetting(string key, string value, string updatedBy)
        {
            _governanceRepo.UpsertSetting(key, value, updatedBy);
        }

        public void WriteAuditLog(AuditLogDto audit)
        {
            try
            {
                _projectMgmtRepo.WriteAuditLog(audit);
            }
            catch (Exception ex)
            {
                log.Warn("[ProjectLifecycleWatchdogRepository.WriteAuditLog] best-effort failed: " + ex.Message);
            }
        }
    }
}
