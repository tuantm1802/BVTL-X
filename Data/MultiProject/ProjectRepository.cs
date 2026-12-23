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
    public class ProjectRepository : IProjectRepository
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private const string DuAnV2SelectCols = @"
            maduan           AS MaDuAn,
            tenduan          AS TenDuAn,
            ISNULL(IsActive, 1)                 AS IsActive,
            ISNULL(ProjectType, 'LEGACY')        AS ProjectType,
            StartDate,
            EndDate,
            DurationMonths,
            ISNULL(GracePeriodDays, 30)          AS GracePeriodDays,
            ISNULL(LifecycleStatus, 'Active')    AS LifecycleStatus,
            ISNULL(AutoPauseSyncOnExpire, 1)     AS AutoPauseSyncOnExpire,
            ISNULL(ReadOnlyOnExpire, 1)          AS ReadOnlyOnExpire,
            ArchiveAccessUntil,
            ISNULL(MaskPiiAfterExpiry, 0)        AS MaskPiiAfterExpiry,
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

        public DuAnV2Dto GetProjectByCode(string maDuAn)
        {
            try
            {
                using (var db = new BVTL_REPORTINGEntities())
                {
                    var sql = "SELECT " + DuAnV2SelectCols + " FROM BVTL_DU_AN WHERE maduan = @MaDuAn";
                    return db.Database.SqlQuery<DuAnV2Dto>(sql, new SqlParameter("MaDuAn", (object)maDuAn ?? DBNull.Value))
                             .FirstOrDefault();
                }
            }
            catch (Exception ex)
            {
                log.Error("ProjectRepository.GetProjectByCode lỗi: " + ex.Message, ex);
                return null;
            }
        }

        public List<DuAnV2Dto> GetAllProjects()
        {
            try
            {
                using (var db = new BVTL_REPORTINGEntities())
                {
                    // No IsActive filter — include Archived projects so access layer can evaluate CanRead
                    var sql = "SELECT " + DuAnV2SelectCols + " FROM BVTL_DU_AN";
                    return db.Database.SqlQuery<DuAnV2Dto>(sql).ToList();
                }
            }
            catch (Exception ex)
            {
                log.Error("ProjectRepository.GetAllProjects lỗi: " + ex.Message, ex);
                return new List<DuAnV2Dto>();
            }
        }

        public List<NguoiDungDuAnDto> GetUserAssignments(long userId)
        {
            try
            {
                using (var db = new BVTL_REPORTINGEntities())
                {
                    // Probe for table existence — returns null int? when object doesn't exist
                    var objectId = db.Database
                        .SqlQuery<int?>("SELECT OBJECT_ID('BVTL_QT_NGUOI_DUNG_DU_AN', 'U')")
                        .FirstOrDefault();

                    if (objectId == null)
                        return null; // Table absent → signal CSV fallback

                    const string sql = @"SELECT
                        Id,
                        NguoiDungId,
                        MaDuAn,
                        RoleId,
                        ISNULL(CityScopeMode, 'Inherit') AS CityScopeMode,
                        CustomCityCodes,
                        ValidFrom,
                        ValidTo,
                        ISNULL(IsDefault, 0) AS IsDefault,
                        ISNULL(IsActive,  1) AS IsActive,
                        AssignedBy,
                        AssignedDate,
                        UpdatedBy,
                        UpdatedDate
                    FROM BVTL_QT_NGUOI_DUNG_DU_AN
                    WHERE NguoiDungId = @UserId";

                    return db.Database.SqlQuery<NguoiDungDuAnDto>(sql, new SqlParameter("UserId", userId)).ToList();
                }
            }
            catch (Exception ex)
            {
                log.Error("ProjectRepository.GetUserAssignments lỗi: " + ex.Message, ex);
                // Rethrow so the service layer can fail-closed (deny) instead of falling back to CSV
                throw;
            }
        }

        public string GetUserCsvProjectCodes(long userId)
        {
            try
            {
                using (var db = new BVTL_REPORTINGEntities())
                {
                    const string sql = "SELECT ISNULL(MaDuAn, '') FROM BVTL_QT_NGUOI_DUNG WHERE ID = @UserId";
                    return db.Database.SqlQuery<string>(sql, new SqlParameter("UserId", userId)).FirstOrDefault()
                           ?? string.Empty;
                }
            }
            catch (Exception ex)
            {
                log.Error("ProjectRepository.GetUserCsvProjectCodes lỗi: " + ex.Message, ex);
                return string.Empty;
            }
        }
    }
}
