using Data.InterfaceDA.MultiProject;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;

namespace Data.MultiProject
{
    public class ProjectUnitRepository : IProjectUnitRepository
    {
        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var id = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@T, 'U')", new SqlParameter("T", "dbo." + tableName))
                .FirstOrDefault();
            return id != null;
        }

        private static bool ColumnExists(BVTL_REPORTINGEntities db, string tableName, string colName)
        {
            var len = db.Database
                .SqlQuery<int?>("SELECT CAST(COL_LENGTH(@T, @C) AS INT)",
                    new SqlParameter("T", "dbo." + tableName),
                    new SqlParameter("C", colName))
                .FirstOrDefault();
            return len.HasValue;
        }

        public List<ProjectUnitDto> GetUnits(string maDuAn, bool activeOnly = false)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<ProjectUnitDto>();
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_UNIT")) return new List<ProjectUnitDto>();
                string sql = @"
                    SELECT MaDuAn, UnitCode, UnitName, CityCode,
                           CAST(ISNULL(IsActive, 1) AS BIT) AS IsActive,
                           CreatedAt, UpdatedBy, UpdatedDate
                    FROM dbo.BVTL_DU_AN_UNIT
                    WHERE MaDuAn = @MaDuAn"
                    + (activeOnly ? " AND ISNULL(IsActive, 1) = 1" : "")
                    + " ORDER BY UnitCode ASC";
                return db.Database.SqlQuery<ProjectUnitDto>(sql,
                    new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public void UpsertUnit(ProjectUnitDto unit, string actorUserName = null)
        {
            if (unit == null || string.IsNullOrWhiteSpace(unit.MaDuAn) || string.IsNullOrWhiteSpace(unit.UnitCode))
                return;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_UNIT")) return;
                db.Database.ExecuteSqlCommand(@"
                    IF EXISTS (SELECT 1 FROM dbo.BVTL_DU_AN_UNIT WHERE MaDuAn = @MaDuAn AND UnitCode = @UnitCode)
                        UPDATE dbo.BVTL_DU_AN_UNIT
                        SET UnitName = @UnitName,
                            CityCode = @CityCode,
                            IsActive = @IsActive,
                            UpdatedBy = @UpdatedBy,
                            UpdatedDate = GETDATE()
                        WHERE MaDuAn = @MaDuAn AND UnitCode = @UnitCode
                    ELSE
                        INSERT INTO dbo.BVTL_DU_AN_UNIT
                            (MaDuAn, UnitCode, UnitName, CityCode, IsActive, CreatedAt, UpdatedBy, UpdatedDate)
                        VALUES
                            (@MaDuAn, @UnitCode, @UnitName, @CityCode, @IsActive, GETDATE(), @UpdatedBy, GETDATE())",
                    new SqlParameter("MaDuAn", unit.MaDuAn.Trim()),
                    new SqlParameter("UnitCode", unit.UnitCode.Trim()),
                    new SqlParameter("UnitName", string.IsNullOrWhiteSpace(unit.UnitName) ? (object)DBNull.Value : unit.UnitName.Trim()),
                    new SqlParameter("CityCode", string.IsNullOrWhiteSpace(unit.CityCode) ? (object)DBNull.Value : unit.CityCode.Trim()),
                    new SqlParameter("IsActive", unit.IsActive),
                    new SqlParameter("UpdatedBy", string.IsNullOrWhiteSpace(actorUserName) ? (object)DBNull.Value : actorUserName.Trim()));
            }
        }

        public void EnsureUnitExists(string maDuAn, string unitCode, string unitName = null)
        {
            if (string.IsNullOrWhiteSpace(maDuAn) || string.IsNullOrWhiteSpace(unitCode)) return;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_UNIT")) return;
                db.Database.ExecuteSqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_DU_AN_UNIT WHERE MaDuAn = @MaDuAn AND UnitCode = @UnitCode)
                        INSERT INTO dbo.BVTL_DU_AN_UNIT
                            (MaDuAn, UnitCode, UnitName, CityCode, IsActive, CreatedAt)
                        VALUES
                            (@MaDuAn, @UnitCode, @UnitName, NULL, 1, GETDATE())",
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("UnitCode", unitCode.Trim()),
                    new SqlParameter("UnitName", string.IsNullOrWhiteSpace(unitName) ? (object)unitCode.Trim() : unitName.Trim()));
            }
        }

        public int RecalculateRawRecordUnits(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return 0;
            var projectRepo = new ProjectManagementRepository();
            var project = projectRepo.GetProjectByCode(maDuAn.Trim());
            if (project == null) return 0;

            var resolver = new ProjectUnitResolver();
            int updated = 0;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD") || !ColumnExists(db, "REDCAP_RAW_RECORD", "UnitCode"))
                    return 0;

                var rows = db.Database.SqlQuery<RedcapRawRecordDto>(@"
                    SELECT Id, MaDuAn, Api_Id, RecordId, Dag, PayloadJson, UnitCode
                    FROM dbo.REDCAP_RAW_RECORD
                    WHERE MaDuAn = @MaDuAn AND ISNULL(IsDeletedInSource, 0) = 0",
                    new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();

                var observedUnits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var r in rows)
                {
                    var res = resolver.Resolve(project, r);
                    string newUnit = res != null && !string.IsNullOrWhiteSpace(res.UnitCode) ? res.UnitCode.Trim() : null;
                    if (!string.Equals(r.UnitCode ?? "", newUnit ?? "", StringComparison.Ordinal))
                    {
                        db.Database.ExecuteSqlCommand(
                            "UPDATE dbo.REDCAP_RAW_RECORD SET UnitCode = @UnitCode WHERE Id = @Id",
                            new SqlParameter("UnitCode", (object)newUnit ?? DBNull.Value),
                            new SqlParameter("Id", r.Id));
                        updated++;
                    }
                    if (!string.IsNullOrWhiteSpace(newUnit))
                        observedUnits.Add(newUnit);
                }

                if (TableExists(db, "BVTL_DU_AN_UNIT"))
                {
                    foreach (var u in observedUnits)
                    {
                        EnsureUnitExists(maDuAn.Trim(), u, u);
                    }
                }
            }

            return updated;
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
                    new SqlParameter("CreatedDate", audit.CreatedDate));
            }
        }
    }
}
