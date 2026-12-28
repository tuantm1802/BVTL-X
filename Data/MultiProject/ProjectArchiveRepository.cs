using Data.InterfaceDA.MultiProject;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;

namespace Data.MultiProject
{
    public class ProjectArchiveRepository : IProjectArchiveRepository
    {
        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var objectId = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@TableName, 'U')", new SqlParameter("TableName", "dbo." + tableName))
                .FirstOrDefault();
            return objectId != null;
        }

        public List<DuAnSnapshotDto> GetSnapshots(string maDuAn = null)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_SNAPSHOT")) return new List<DuAnSnapshotDto>();

                return db.Database.SqlQuery<DuAnSnapshotDto>(@"
                    SELECT Id, MaDuAn, SnapshotType, PeriodLabel, FilePath, Sha256Hash,
                           FileSizeBytes, CreatedBy, CreatedAt
                    FROM dbo.BVTL_DU_AN_SNAPSHOT
                    WHERE (@MaDuAn IS NULL OR MaDuAn = @MaDuAn)
                    ORDER BY CreatedAt DESC, Id DESC",
                    new SqlParameter("MaDuAn", string.IsNullOrWhiteSpace(maDuAn) ? (object)DBNull.Value : maDuAn.Trim()))
                    .ToList();
            }
        }

        public DuAnSnapshotDto GetSnapshotById(long id)
        {
            if (id <= 0) return null;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_SNAPSHOT")) return null;

                return db.Database.SqlQuery<DuAnSnapshotDto>(@"
                    SELECT Id, MaDuAn, SnapshotType, PeriodLabel, FilePath, Sha256Hash,
                           FileSizeBytes, CreatedBy, CreatedAt
                    FROM dbo.BVTL_DU_AN_SNAPSHOT
                    WHERE Id = @Id",
                    new SqlParameter("Id", id)).FirstOrDefault();
            }
        }

        public List<DuAnSnapshotDto> GetPendingSnapshots()
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_SNAPSHOT")) return new List<DuAnSnapshotDto>();

                return db.Database.SqlQuery<DuAnSnapshotDto>(@"
                    SELECT Id, MaDuAn, SnapshotType, PeriodLabel, FilePath, Sha256Hash,
                           FileSizeBytes, CreatedBy, CreatedAt
                    FROM dbo.BVTL_DU_AN_SNAPSHOT
                    WHERE SnapshotType = 'EXPIRED_AUTO_PENDING'
                    ORDER BY CreatedAt ASC, Id ASC").ToList();
            }
        }

        public long InsertSnapshot(DuAnSnapshotDto dto)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_SNAPSHOT")) return 0;

                return db.Database.SqlQuery<long>(@"
                    INSERT INTO dbo.BVTL_DU_AN_SNAPSHOT
                        (MaDuAn, SnapshotType, PeriodLabel, FilePath, Sha256Hash, FileSizeBytes, CreatedBy, CreatedAt)
                    VALUES
                        (@MaDuAn, @SnapshotType, @PeriodLabel, @FilePath, @Sha256Hash, @FileSizeBytes, @CreatedBy, @CreatedAt);
                    SELECT CAST(SCOPE_IDENTITY() AS BIGINT);",
                    new SqlParameter("MaDuAn", dto.MaDuAn),
                    new SqlParameter("SnapshotType", (object)dto.SnapshotType ?? SnapshotTypes.ManualSnapshot),
                    new SqlParameter("PeriodLabel", (object)dto.PeriodLabel ?? DBNull.Value),
                    new SqlParameter("FilePath", (object)dto.FilePath ?? DBNull.Value),
                    new SqlParameter("Sha256Hash", (object)dto.Sha256Hash ?? DBNull.Value),
                    new SqlParameter("FileSizeBytes", (object)dto.FileSizeBytes ?? DBNull.Value),
                    new SqlParameter("CreatedBy", (object)dto.CreatedBy ?? "ADMIN"),
                    new SqlParameter("CreatedAt", dto.CreatedAt == DateTime.MinValue ? DateTime.Now : dto.CreatedAt))
                    .FirstOrDefault();
            }
        }

        public void UpdateSnapshotCompleted(long id, string snapshotType, string filePath, string sha256Hash, long fileSizeBytes, string updatedBy)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_SNAPSHOT")) return;

                db.Database.ExecuteSqlCommand(@"
                    UPDATE dbo.BVTL_DU_AN_SNAPSHOT
                    SET SnapshotType = @SnapshotType,
                        FilePath = @FilePath,
                        Sha256Hash = @Sha256Hash,
                        FileSizeBytes = @FileSizeBytes,
                        CreatedBy = @CreatedBy
                    WHERE Id = @Id",
                    new SqlParameter("Id", id),
                    new SqlParameter("SnapshotType", snapshotType),
                    new SqlParameter("FilePath", (object)filePath ?? DBNull.Value),
                    new SqlParameter("Sha256Hash", (object)sha256Hash ?? DBNull.Value),
                    new SqlParameter("FileSizeBytes", fileSizeBytes),
                    new SqlParameter("CreatedBy", (object)updatedBy ?? "SYSTEM"));
            }
        }

        public AuditLogPagedResult QueryAuditLogs(AuditLogFilterRequest filter)
        {
            var req = filter ?? new AuditLogFilterRequest();
            int page = req.PageIndex < 1 ? 1 : req.PageIndex;
            int size = req.PageSize < 1 ? 30 : (req.PageSize > 200 ? 200 : req.PageSize);
            int offset = (page - 1) * size;

            var result = new AuditLogPagedResult
            {
                PageIndex = page,
                PageSize = size
            };

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_AUDIT_LOG")) return result;

                var where = "WHERE 1 = 1";
                var countParams = new List<SqlParameter>();
                var dataParams = new List<SqlParameter>();

                Action<string, string, object> addFilter = (sql, name, value) =>
                {
                    where += " " + sql;
                    countParams.Add(new SqlParameter(name, value));
                    dataParams.Add(new SqlParameter(name, value));
                };

                if (!string.IsNullOrWhiteSpace(req.MaDuAn))
                    addFilter("AND MaDuAn = @MaDuAn", "MaDuAn", req.MaDuAn.Trim());
                if (!string.IsNullOrWhiteSpace(req.ActionCode))
                    addFilter("AND ActionCode = @ActionCode", "ActionCode", req.ActionCode.Trim());
                if (!string.IsNullOrWhiteSpace(req.UserName))
                    addFilter("AND UserName LIKE @UserName", "UserName", "%" + req.UserName.Trim() + "%");
                if (!string.IsNullOrWhiteSpace(req.Keyword))
                    addFilter("AND (DetailRedacted LIKE @Keyword OR TargetId LIKE @Keyword OR TargetType LIKE @Keyword)", "Keyword", "%" + req.Keyword.Trim() + "%");
                if (req.FromDate.HasValue)
                    addFilter("AND CreatedDate >= @FromDate", "FromDate", req.FromDate.Value.Date);
                if (req.ToDate.HasValue)
                    addFilter("AND CreatedDate < @ToDateExcl", "ToDateExcl", req.ToDate.Value.Date.AddDays(1));

                result.TotalRows = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM dbo.BVTL_AUDIT_LOG " + where,
                    countParams.ToArray()).FirstOrDefault();

                result.TotalPages = (int)Math.Ceiling((double)result.TotalRows / size);

                dataParams.Add(new SqlParameter("Offset", offset));
                dataParams.Add(new SqlParameter("PageSize", size));

                result.Items = db.Database.SqlQuery<AuditLogDto>(@"
                    SELECT Id, UserId, UserName, MaDuAn, ActionCode, TargetType, TargetId,
                           DetailRedacted, IpAddress, CreatedDate
                    FROM dbo.BVTL_AUDIT_LOG " + where + @"
                    ORDER BY CreatedDate DESC, Id DESC
                    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY",
                    dataParams.ToArray()).ToList();

                result.AvailableActionCodes = db.Database.SqlQuery<string>(@"
                    SELECT DISTINCT ActionCode
                    FROM dbo.BVTL_AUDIT_LOG
                    WHERE ActionCode IS NOT NULL AND ActionCode <> ''
                    ORDER BY ActionCode ASC").ToList();
            }

            return result;
        }

        public List<AuditLogDto> GetProjectAuditLogsForArchive(string maDuAn, int maxRows = 5000)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<AuditLogDto>();
            int safeMax = maxRows > 0 && maxRows <= 10000 ? maxRows : 5000;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_AUDIT_LOG")) return new List<AuditLogDto>();

                return db.Database.SqlQuery<AuditLogDto>(@"
                    SELECT TOP (@MaxRows)
                        Id, UserId, UserName, MaDuAn, ActionCode, TargetType, TargetId,
                        DetailRedacted, IpAddress, CreatedDate
                    FROM dbo.BVTL_AUDIT_LOG
                    WHERE MaDuAn = @MaDuAn
                    ORDER BY CreatedDate DESC, Id DESC",
                    new SqlParameter("MaxRows", safeMax),
                    new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public void WriteAuditLog(AuditLogDto audit)
        {
            if (audit == null) return;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_AUDIT_LOG")) return;

                db.Database.ExecuteSqlCommand(@"
                    INSERT INTO dbo.BVTL_AUDIT_LOG
                        (UserId, UserName, MaDuAn, ActionCode, TargetType, TargetId, DetailRedacted, IpAddress, CreatedDate)
                    VALUES
                        (@UserId, @UserName, @MaDuAn, @ActionCode, @TargetType, @TargetId, @DetailRedacted, @IpAddress, @CreatedDate)",
                    new SqlParameter("UserId", (object)audit.UserId ?? DBNull.Value),
                    new SqlParameter("UserName", (object)audit.UserName ?? DBNull.Value),
                    new SqlParameter("MaDuAn", (object)audit.MaDuAn ?? DBNull.Value),
                    new SqlParameter("ActionCode", (object)audit.ActionCode ?? DBNull.Value),
                    new SqlParameter("TargetType", (object)audit.TargetType ?? DBNull.Value),
                    new SqlParameter("TargetId", (object)audit.TargetId ?? DBNull.Value),
                    new SqlParameter("DetailRedacted", (object)audit.DetailRedacted ?? DBNull.Value),
                    new SqlParameter("IpAddress", (object)audit.IpAddress ?? DBNull.Value),
                    new SqlParameter("CreatedDate", audit.CreatedDate == DateTime.MinValue ? DateTime.Now : audit.CreatedDate));
            }
        }
    }
}
