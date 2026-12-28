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
    public class ProjectManagementRepository : IProjectManagementRepository
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private const string DuAnV2SelectCols = @"
            maduan                              AS MaDuAn,
            tenduan                             AS TenDuAn,
            ISNULL(IsActive, 1)                 AS IsActive,
            ISNULL(ProjectType, 'LEGACY')       AS ProjectType,
            StartDate,
            EndDate,
            DurationMonths,
            ISNULL(GracePeriodDays, 30)         AS GracePeriodDays,
            ISNULL(LifecycleStatus, 'Active')   AS LifecycleStatus,
            ISNULL(AutoPauseSyncOnExpire, 1)    AS AutoPauseSyncOnExpire,
            ISNULL(ReadOnlyOnExpire, 1)         AS ReadOnlyOnExpire,
            ArchiveAccessUntil,
            ISNULL(MaskPiiAfterExpiry, 0)       AS MaskPiiAfterExpiry,
            UnitMappingMode,
            UnitMappingField,
            ThemeColor,
            LogoUrl,
            OwnerUserId,
            Description,
            CreatedBy,
            CreatedDate,
            UpdatedBy,
            UpdatedDate,
            ArchivedAt";

        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var objectId = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@TableName, 'U')", new SqlParameter("TableName", "dbo." + tableName))
                .FirstOrDefault();
            return objectId != null;
        }

        private static bool ColumnExists(BVTL_REPORTINGEntities db, string tableName, string columnName)
        {
            var len = db.Database
                .SqlQuery<int?>("SELECT CAST(COL_LENGTH(@T, @C) AS INT)",
                    new SqlParameter("T", "dbo." + tableName),
                    new SqlParameter("C", columnName))
                .FirstOrDefault();
            return len.HasValue;
        }

        private static string GetDuAnSelectCols(BVTL_REPORTINGEntities db)
        {
            return DuAnV2SelectCols + (ColumnExists(db, "BVTL_DU_AN", "PeriodStartDay")
                ? ",\n            PeriodStartDay"
                : ",\n            CAST(NULL AS TINYINT) AS PeriodStartDay");
        }

        public List<DuAnV2Dto> GetAllProjects()
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                var sql = "SELECT " + GetDuAnSelectCols(db) + " FROM dbo.BVTL_DU_AN ORDER BY maduan ASC";
                return db.Database.SqlQuery<DuAnV2Dto>(sql).ToList();
            }
        }

        public DuAnV2Dto GetProjectByCode(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return null;
            using (var db = new BVTL_REPORTINGEntities())
            {
                var sql = "SELECT " + GetDuAnSelectCols(db) + " FROM dbo.BVTL_DU_AN WHERE maduan = @MaDuAn";
                return db.Database.SqlQuery<DuAnV2Dto>(sql, new SqlParameter("MaDuAn", maDuAn.Trim()))
                    .FirstOrDefault();
            }
        }

        public List<ProjectMetricsDto> GetAllProjectMetrics()
        {
            var metricsMap = new Dictionary<string, ProjectMetricsDto>(StringComparer.OrdinalIgnoreCase);

            using (var db = new BVTL_REPORTINGEntities())
            {
                var apiRows = db.Database.SqlQuery<ApiCountRow>(@"
                    SELECT
                        maduan AS MaDuAn,
                        COUNT(1) AS ApiCount,
                        SUM(CASE WHEN ISNULL(IsActive, 1) = 1 THEN 1 ELSE 0 END) AS ActiveApiCount
                    FROM dbo.BVTL_API
                    WHERE maduan IS NOT NULL
                    GROUP BY maduan").ToList();

                foreach (var row in apiRows)
                {
                    if (string.IsNullOrWhiteSpace(row.MaDuAn)) continue;
                    var dto = GetOrCreateMetrics(metricsMap, row.MaDuAn);
                    dto.ApiCount = row.ApiCount;
                    dto.ActiveApiCount = row.ActiveApiCount;
                }

                if (TableExists(db, "BVTL_QT_NGUOI_DUNG_DU_AN"))
                {
                    var userRows = db.Database.SqlQuery<UserCountRow>(@"
                        SELECT MaDuAn, COUNT(DISTINCT NguoiDungId) AS UserCount
                        FROM dbo.BVTL_QT_NGUOI_DUNG_DU_AN
                        WHERE IsActive = 1
                        GROUP BY MaDuAn").ToList();

                    foreach (var row in userRows)
                    {
                        if (string.IsNullOrWhiteSpace(row.MaDuAn)) continue;
                        var dto = GetOrCreateMetrics(metricsMap, row.MaDuAn);
                        dto.UserCount = row.UserCount;
                    }
                }

                if (TableExists(db, "BVTL_API_SYNC_LOG"))
                {
                    var syncRows = db.Database.SqlQuery<LastSyncRow>(@"
                        ;WITH Ranked AS (
                            SELECT
                                MaDuAn,
                                COALESCE(EndedAt, StartedAt) AS SyncTime,
                                Status,
                                ROW_NUMBER() OVER (PARTITION BY MaDuAn ORDER BY COALESCE(EndedAt, StartedAt) DESC, Id DESC) AS Rn
                            FROM dbo.BVTL_API_SYNC_LOG
                            WHERE MaDuAn IS NOT NULL
                        )
                        SELECT MaDuAn, SyncTime, Status
                        FROM Ranked
                        WHERE Rn = 1").ToList();

                    foreach (var row in syncRows)
                    {
                        if (string.IsNullOrWhiteSpace(row.MaDuAn)) continue;
                        var dto = GetOrCreateMetrics(metricsMap, row.MaDuAn);
                        dto.LastSyncAt = row.SyncTime;
                        dto.LastSyncStatus = row.Status;
                    }
                }
            }

            return metricsMap.Values.ToList();
        }

        public ProjectMetricsDto GetProjectMetrics(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn))
                return new ProjectMetricsDto();

            var all = GetAllProjectMetrics();
            var match = all.FirstOrDefault(x => string.Equals(x.MaDuAn, maDuAn.Trim(), StringComparison.OrdinalIgnoreCase));
            return match ?? new ProjectMetricsDto { MaDuAn = maDuAn.Trim() };
        }

        public void InsertProject(DuAnV2Dto project)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                const string sql = @"
                    INSERT INTO dbo.BVTL_DU_AN (
                        maduan, tenduan, IsActive, ProjectType,
                        StartDate, EndDate, DurationMonths, GracePeriodDays,
                        LifecycleStatus, AutoPauseSyncOnExpire, ReadOnlyOnExpire,
                        ArchiveAccessUntil, MaskPiiAfterExpiry,
                        UnitMappingMode, UnitMappingField,
                        ThemeColor, LogoUrl, OwnerUserId, Description,
                        CreatedBy, CreatedDate, UpdatedBy, UpdatedDate, ArchivedAt
                    ) VALUES (
                        @MaDuAn, @TenDuAn, @IsActive, @ProjectType,
                        @StartDate, @EndDate, @DurationMonths, @GracePeriodDays,
                        @LifecycleStatus, @AutoPauseSyncOnExpire, @ReadOnlyOnExpire,
                        @ArchiveAccessUntil, @MaskPiiAfterExpiry,
                        @UnitMappingMode, @UnitMappingField,
                        @ThemeColor, @LogoUrl, @OwnerUserId, @Description,
                        @CreatedBy, @CreatedDate, @UpdatedBy, @UpdatedDate, @ArchivedAt
                    )";

                db.Database.ExecuteSqlCommand(sql, BuildProjectParameters(project));
                if (ColumnExists(db, "BVTL_DU_AN", "PeriodStartDay"))
                {
                    db.Database.ExecuteSqlCommand(
                        "UPDATE dbo.BVTL_DU_AN SET PeriodStartDay = @P WHERE maduan = @MaDuAn",
                        new SqlParameter("P", project.PeriodStartDay.HasValue ? (object)project.PeriodStartDay.Value : DBNull.Value),
                        new SqlParameter("MaDuAn", project.MaDuAn));
                }
            }
        }

        public void UpdateProject(DuAnV2Dto project)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                const string sql = @"
                    UPDATE dbo.BVTL_DU_AN
                    SET
                        tenduan               = @TenDuAn,
                        IsActive              = @IsActive,
                        ProjectType           = @ProjectType,
                        StartDate             = @StartDate,
                        EndDate               = @EndDate,
                        DurationMonths        = @DurationMonths,
                        GracePeriodDays       = @GracePeriodDays,
                        LifecycleStatus       = @LifecycleStatus,
                        AutoPauseSyncOnExpire = @AutoPauseSyncOnExpire,
                        ReadOnlyOnExpire      = @ReadOnlyOnExpire,
                        ArchiveAccessUntil    = @ArchiveAccessUntil,
                        MaskPiiAfterExpiry    = @MaskPiiAfterExpiry,
                        UnitMappingMode       = @UnitMappingMode,
                        UnitMappingField      = @UnitMappingField,
                        ThemeColor            = @ThemeColor,
                        LogoUrl               = @LogoUrl,
                        OwnerUserId           = @OwnerUserId,
                        Description           = @Description,
                        UpdatedBy             = @UpdatedBy,
                        UpdatedDate           = @UpdatedDate,
                        ArchivedAt            = @ArchivedAt
                    WHERE maduan = @MaDuAn";

                db.Database.ExecuteSqlCommand(sql, BuildProjectParameters(project));
                if (ColumnExists(db, "BVTL_DU_AN", "PeriodStartDay"))
                {
                    db.Database.ExecuteSqlCommand(
                        "UPDATE dbo.BVTL_DU_AN SET PeriodStartDay = @P WHERE maduan = @MaDuAn",
                        new SqlParameter("P", project.PeriodStartDay.HasValue ? (object)project.PeriodStartDay.Value : DBNull.Value),
                        new SqlParameter("MaDuAn", project.MaDuAn));
                }
            }
        }

        public void InsertRenewalLog(DuAnGiaHanLogDto logEntry)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_GIA_HAN_LOG")) return;

                const string sql = @"
                    INSERT INTO dbo.BVTL_DU_AN_GIA_HAN_LOG (
                        MaDuAn, OldEndDate, NewEndDate, AddedMonths,
                        DecisionRef, Reason, ExtendedBy, ExtendedDate
                    ) VALUES (
                        @MaDuAn, @OldEndDate, @NewEndDate, @AddedMonths,
                        @DecisionRef, @Reason, @ExtendedBy, @ExtendedDate
                    )";

                db.Database.ExecuteSqlCommand(sql,
                    new SqlParameter("MaDuAn", logEntry.MaDuAn),
                    new SqlParameter("OldEndDate", (object)logEntry.OldEndDate ?? DBNull.Value),
                    new SqlParameter("NewEndDate", (object)logEntry.NewEndDate ?? DBNull.Value),
                    new SqlParameter("AddedMonths", (object)logEntry.AddedMonths ?? DBNull.Value),
                    new SqlParameter("DecisionRef", (object)logEntry.DecisionRef ?? DBNull.Value),
                    new SqlParameter("Reason", (object)logEntry.Reason ?? DBNull.Value),
                    new SqlParameter("ExtendedBy", (object)logEntry.ExtendedBy ?? DBNull.Value),
                    new SqlParameter("ExtendedDate", (object)logEntry.ExtendedDate ?? DateTime.Now));
            }
        }

        public List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<DuAnGiaHanLogDto>();
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_GIA_HAN_LOG"))
                    return new List<DuAnGiaHanLogDto>();

                const string sql = @"
                    SELECT Id, MaDuAn, OldEndDate, NewEndDate, AddedMonths, DecisionRef, Reason, ExtendedBy, ExtendedDate
                    FROM dbo.BVTL_DU_AN_GIA_HAN_LOG
                    WHERE MaDuAn = @MaDuAn
                    ORDER BY ExtendedDate DESC, Id DESC";

                return db.Database.SqlQuery<DuAnGiaHanLogDto>(sql, new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<DuAnFeatureFlagDto>();
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_FEATURE_FLAG"))
                    return new List<DuAnFeatureFlagDto>();

                const string sql = @"
                    SELECT Id, MaDuAn, FlagCode, IsEnabled, UpdatedBy, UpdatedDate
                    FROM dbo.BVTL_DU_AN_FEATURE_FLAG
                    WHERE MaDuAn = @MaDuAn
                    ORDER BY FlagCode ASC";

                return db.Database.SqlQuery<DuAnFeatureFlagDto>(sql, new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public void UpsertFeatureFlag(DuAnFeatureFlagDto flag)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_FEATURE_FLAG"))
                    throw new InvalidOperationException("Bảng BVTL_DU_AN_FEATURE_FLAG chưa tồn tại.");

                const string sql = @"
                    IF EXISTS (SELECT 1 FROM dbo.BVTL_DU_AN_FEATURE_FLAG WHERE MaDuAn = @MaDuAn AND FlagCode = @FlagCode)
                    BEGIN
                        UPDATE dbo.BVTL_DU_AN_FEATURE_FLAG
                        SET IsEnabled = @IsEnabled, UpdatedBy = @UpdatedBy, UpdatedDate = @UpdatedDate
                        WHERE MaDuAn = @MaDuAn AND FlagCode = @FlagCode;
                    END
                    ELSE
                    BEGIN
                        INSERT INTO dbo.BVTL_DU_AN_FEATURE_FLAG (MaDuAn, FlagCode, IsEnabled, UpdatedBy, UpdatedDate)
                        VALUES (@MaDuAn, @FlagCode, @IsEnabled, @UpdatedBy, @UpdatedDate);
                    END";

                db.Database.ExecuteSqlCommand(sql,
                    new SqlParameter("MaDuAn", flag.MaDuAn),
                    new SqlParameter("FlagCode", flag.FlagCode),
                    new SqlParameter("IsEnabled", flag.IsEnabled),
                    new SqlParameter("UpdatedBy", (object)flag.UpdatedBy ?? DBNull.Value),
                    new SqlParameter("UpdatedDate", (object)flag.UpdatedDate ?? DateTime.Now));
            }
        }

        public void WriteAuditLog(AuditLogDto audit)
        {
            try
            {
                using (var db = new BVTL_REPORTINGEntities())
                {
                    if (!TableExists(db, "BVTL_AUDIT_LOG")) return;

                    const string sql = @"
                        INSERT INTO dbo.BVTL_AUDIT_LOG (
                            UserId, UserName, MaDuAn, ActionCode, TargetType, TargetId, DetailRedacted, IpAddress, CreatedDate
                        ) VALUES (
                            @UserId, @UserName, @MaDuAn, @ActionCode, @TargetType, @TargetId, @DetailRedacted, @IpAddress, @CreatedDate
                        )";

                    db.Database.ExecuteSqlCommand(sql,
                        new SqlParameter("UserId", (object)audit.UserId ?? DBNull.Value),
                        new SqlParameter("UserName", (object)audit.UserName ?? DBNull.Value),
                        new SqlParameter("MaDuAn", (object)audit.MaDuAn ?? DBNull.Value),
                        new SqlParameter("ActionCode", (object)audit.ActionCode ?? DBNull.Value),
                        new SqlParameter("TargetType", (object)audit.TargetType ?? DBNull.Value),
                        new SqlParameter("TargetId", (object)audit.TargetId ?? DBNull.Value),
                        new SqlParameter("DetailRedacted", (object)audit.DetailRedacted ?? DBNull.Value),
                        new SqlParameter("IpAddress", (object)audit.IpAddress ?? DBNull.Value),
                        new SqlParameter("CreatedDate", audit.CreatedDate));
                }
            }
            catch (Exception ex)
            {
                log.Warn("ProjectManagementRepository.WriteAuditLog best-effort failed: " + ex.Message);
            }
        }

        private static object[] BuildProjectParameters(DuAnV2Dto project)
        {
            return new object[]
            {
                new SqlParameter("MaDuAn", project.MaDuAn),
                new SqlParameter("TenDuAn", (object)project.TenDuAn ?? DBNull.Value),
                new SqlParameter("IsActive", project.IsActive),
                new SqlParameter("ProjectType", (object)project.ProjectType ?? DBNull.Value),
                new SqlParameter("StartDate", (object)project.StartDate ?? DBNull.Value),
                new SqlParameter("EndDate", (object)project.EndDate ?? DBNull.Value),
                new SqlParameter("DurationMonths", (object)project.DurationMonths ?? DBNull.Value),
                new SqlParameter("GracePeriodDays", project.GracePeriodDays),
                new SqlParameter("LifecycleStatus", (object)project.LifecycleStatus ?? DBNull.Value),
                new SqlParameter("AutoPauseSyncOnExpire", project.AutoPauseSyncOnExpire),
                new SqlParameter("ReadOnlyOnExpire", project.ReadOnlyOnExpire),
                new SqlParameter("ArchiveAccessUntil", (object)project.ArchiveAccessUntil ?? DBNull.Value),
                new SqlParameter("MaskPiiAfterExpiry", project.MaskPiiAfterExpiry),
                new SqlParameter("UnitMappingMode", (object)project.UnitMappingMode ?? DBNull.Value),
                new SqlParameter("UnitMappingField", (object)project.UnitMappingField ?? DBNull.Value),
                new SqlParameter("ThemeColor", (object)project.ThemeColor ?? DBNull.Value),
                new SqlParameter("LogoUrl", (object)project.LogoUrl ?? DBNull.Value),
                new SqlParameter("OwnerUserId", (object)project.OwnerUserId ?? DBNull.Value),
                new SqlParameter("Description", (object)project.Description ?? DBNull.Value),
                new SqlParameter("CreatedBy", (object)project.CreatedBy ?? DBNull.Value),
                new SqlParameter("CreatedDate", (object)project.CreatedDate ?? DBNull.Value),
                new SqlParameter("UpdatedBy", (object)project.UpdatedBy ?? DBNull.Value),
                new SqlParameter("UpdatedDate", (object)project.UpdatedDate ?? DBNull.Value),
                new SqlParameter("ArchivedAt", (object)project.ArchivedAt ?? DBNull.Value)
            };
        }

        private static ProjectMetricsDto GetOrCreateMetrics(Dictionary<string, ProjectMetricsDto> map, string maDuAn)
        {
            var key = maDuAn.Trim();
            ProjectMetricsDto dto;
            if (!map.TryGetValue(key, out dto))
            {
                dto = new ProjectMetricsDto { MaDuAn = key };
                map[key] = dto;
            }
            return dto;
        }

        private class ApiCountRow
        {
            public string MaDuAn { get; set; }
            public int ApiCount { get; set; }
            public int ActiveApiCount { get; set; }
        }

        private class UserCountRow
        {
            public string MaDuAn { get; set; }
            public int UserCount { get; set; }
        }

        private class LastSyncRow
        {
            public string MaDuAn { get; set; }
            public DateTime? SyncTime { get; set; }
            public string Status { get; set; }
        }
    }
}
