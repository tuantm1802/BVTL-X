using Data.InterfaceDA.MultiProject;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;

namespace Data.MultiProject
{
    public class GenericReportRepository : IGenericReportRepository
    {
        private static readonly Regex ViewNameRegex = new Regex(@"^[A-Za-z0-9_]{1,128}$", RegexOptions.Compiled);

        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var id = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@T, 'U')", new SqlParameter("T", "dbo." + tableName))
                .FirstOrDefault();
            return id != null;
        }

        public List<ReportDefDto> GetReports(string maDuAn, bool activeOnly = false)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<ReportDefDto>();
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_REPORT_DEF")) return new List<ReportDefDto>();
                string sql = @"
                    SELECT Id, MaDuAn, ReportCode, ReportName,
                           ISNULL(SourceType, 'INDICATORS') AS SourceType,
                           SqlViewName,
                           ISNULL(LayoutType, 'TABLE') AS LayoutType,
                           DefinitionJson,
                           ISNULL(PeriodType, 'MONTH') AS PeriodType,
                           PeriodStartDay, TemplateFilePath,
                           CAST(ISNULL(IsActive, 1) AS BIT) AS IsActive,
                           CreatedBy, CreatedDate, UpdatedBy, UpdatedDate
                    FROM dbo.REDCAP_REPORT_DEF
                    WHERE MaDuAn = @MaDuAn"
                    + (activeOnly ? " AND ISNULL(IsActive, 1) = 1" : "")
                    + " ORDER BY ReportCode ASC";

                return db.Database.SqlQuery<ReportDefDto>(sql, new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public ReportDefDto GetReportByCode(string maDuAn, string reportCode)
        {
            if (string.IsNullOrWhiteSpace(maDuAn) || string.IsNullOrWhiteSpace(reportCode)) return null;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_REPORT_DEF")) return null;
                return db.Database.SqlQuery<ReportDefDto>(@"
                    SELECT TOP 1 Id, MaDuAn, ReportCode, ReportName,
                           ISNULL(SourceType, 'INDICATORS') AS SourceType,
                           SqlViewName,
                           ISNULL(LayoutType, 'TABLE') AS LayoutType,
                           DefinitionJson,
                           ISNULL(PeriodType, 'MONTH') AS PeriodType,
                           PeriodStartDay, TemplateFilePath,
                           CAST(ISNULL(IsActive, 1) AS BIT) AS IsActive,
                           CreatedBy, CreatedDate, UpdatedBy, UpdatedDate
                    FROM dbo.REDCAP_REPORT_DEF
                    WHERE MaDuAn = @MaDuAn AND ReportCode = @Code",
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("Code", reportCode.Trim())).FirstOrDefault();
            }
        }

        public ReportDefDto SaveReport(ReportDefDto def, string actor)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_REPORT_DEF"))
                    throw new InvalidOperationException("Bảng REDCAP_REPORT_DEF chưa tồn tại.");

                var existing = GetReportByCode(def.MaDuAn, def.ReportCode);
                if (existing == null)
                {
                    def.CreatedBy = actor;
                    def.CreatedDate = DateTime.Now;
                    def.UpdatedBy = actor;
                    def.UpdatedDate = DateTime.Now;
                    def.Id = db.Database.SqlQuery<int>(@"
                        INSERT INTO dbo.REDCAP_REPORT_DEF (
                            MaDuAn, ReportCode, ReportName, SourceType, SqlViewName, LayoutType,
                            DefinitionJson, PeriodType, PeriodStartDay, TemplateFilePath, IsActive,
                            CreatedBy, CreatedDate, UpdatedBy, UpdatedDate
                        ) VALUES (
                            @MaDuAn, @Code, @Name, @SourceType, @SqlViewName, @LayoutType,
                            @DefJson, @PeriodType, @PeriodStartDay, @TemplatePath, @IsActive,
                            @Actor, GETDATE(), @Actor, GETDATE()
                        );
                        SELECT CAST(SCOPE_IDENTITY() AS INT);",
                        new SqlParameter("MaDuAn", def.MaDuAn.Trim()),
                        new SqlParameter("Code", def.ReportCode.Trim()),
                        new SqlParameter("Name", def.ReportName ?? def.ReportCode),
                        new SqlParameter("SourceType", def.SourceType ?? "INDICATORS"),
                        new SqlParameter("SqlViewName", (object)def.SqlViewName ?? DBNull.Value),
                        new SqlParameter("LayoutType", def.LayoutType ?? "TABLE"),
                        new SqlParameter("DefJson", (object)def.DefinitionJson ?? DBNull.Value),
                        new SqlParameter("PeriodType", def.PeriodType ?? "MONTH"),
                        new SqlParameter("PeriodStartDay", def.PeriodStartDay.HasValue ? (object)def.PeriodStartDay.Value : DBNull.Value),
                        new SqlParameter("TemplatePath", (object)def.TemplateFilePath ?? DBNull.Value),
                        new SqlParameter("IsActive", def.IsActive),
                        new SqlParameter("Actor", (object)actor ?? DBNull.Value)).FirstOrDefault();
                    return def;
                }

                def.Id = existing.Id;
                def.UpdatedBy = actor;
                def.UpdatedDate = DateTime.Now;
                db.Database.ExecuteSqlCommand(@"
                    UPDATE dbo.REDCAP_REPORT_DEF
                    SET ReportName = @Name,
                        SourceType = @SourceType,
                        SqlViewName = @SqlViewName,
                        LayoutType = @LayoutType,
                        DefinitionJson = @DefJson,
                        PeriodType = @PeriodType,
                        PeriodStartDay = @PeriodStartDay,
                        TemplateFilePath = @TemplatePath,
                        IsActive = @IsActive,
                        UpdatedBy = @Actor,
                        UpdatedDate = GETDATE()
                    WHERE MaDuAn = @MaDuAn AND ReportCode = @Code",
                    new SqlParameter("Name", def.ReportName ?? def.ReportCode),
                    new SqlParameter("SourceType", def.SourceType ?? "INDICATORS"),
                    new SqlParameter("SqlViewName", (object)def.SqlViewName ?? DBNull.Value),
                    new SqlParameter("LayoutType", def.LayoutType ?? "TABLE"),
                    new SqlParameter("DefJson", (object)def.DefinitionJson ?? DBNull.Value),
                    new SqlParameter("PeriodType", def.PeriodType ?? "MONTH"),
                    new SqlParameter("PeriodStartDay", def.PeriodStartDay.HasValue ? (object)def.PeriodStartDay.Value : DBNull.Value),
                    new SqlParameter("TemplatePath", (object)def.TemplateFilePath ?? DBNull.Value),
                    new SqlParameter("IsActive", def.IsActive),
                    new SqlParameter("Actor", (object)actor ?? DBNull.Value),
                    new SqlParameter("MaDuAn", def.MaDuAn.Trim()),
                    new SqlParameter("Code", def.ReportCode.Trim()));
                return def;
            }
        }

        public bool DeactivateReport(string maDuAn, string reportCode, string actor)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_REPORT_DEF")) return false;
                int n = db.Database.ExecuteSqlCommand(@"
                    UPDATE dbo.REDCAP_REPORT_DEF
                    SET IsActive = 0, UpdatedBy = @Actor, UpdatedDate = GETDATE()
                    WHERE MaDuAn = @MaDuAn AND ReportCode = @Code",
                    new SqlParameter("Actor", (object)actor ?? DBNull.Value),
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("Code", reportCode.Trim()));
                return n > 0;
            }
        }

        /// <summary>
        /// Strict allowlist for rpt schema views: regex ^[A-Za-z0-9_]{1,128}$ AND exists in sys.objects(schema='rpt', type='V').
        /// </summary>
        public SqlViewResultDto ExecuteRptView(string sqlViewName, string maDuAn, int maxRows = 5000)
        {
            if (string.IsNullOrWhiteSpace(sqlViewName) || !ViewNameRegex.IsMatch(sqlViewName.Trim()))
                throw new ArgumentException("Tên SQL view không hợp lệ (chỉ cho phép [A-Za-z0-9_]).");

            string candidate = sqlViewName.Trim();
            int safeMax = maxRows > 0 && maxRows <= 20000 ? maxRows : 5000;

            using (var db = new BVTL_REPORTINGEntities())
            {
                // Verify exact object exists in schema rpt as a VIEW
                var verifiedName = db.Database.SqlQuery<string>(@"
                    SELECT TOP 1 o.name
                    FROM sys.objects o
                    WHERE o.schema_id = SCHEMA_ID(N'rpt')
                      AND o.type = N'V'
                      AND o.name = @ViewName",
                    new SqlParameter("ViewName", candidate)).FirstOrDefault();

                if (string.IsNullOrEmpty(verifiedName) || !ViewNameRegex.IsMatch(verifiedName))
                    throw new UnauthorizedAccessException("SQL view 'rpt." + candidate + "' không tồn tại trong allowlist schema rpt.");

                bool hasMaDuAn = db.Database.SqlQuery<int>(@"
                    SELECT COUNT(1)
                    FROM sys.columns c
                    WHERE c.object_id = OBJECT_ID(N'rpt.' + @ViewName)
                      AND LOWER(c.name) = 'maduan'",
                    new SqlParameter("ViewName", verifiedName)).FirstOrDefault() > 0;

                var conn = db.Database.Connection;
                bool openedHere = conn.State != ConnectionState.Open;
                if (openedHere) conn.Open();
                try
                {
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "SELECT TOP (@MaxRows) * FROM [rpt].[" + verifiedName + "]"
                            + (hasMaDuAn ? " WHERE MaDuAn = @MaDuAn" : "");
                        var pMax = cmd.CreateParameter(); pMax.ParameterName = "@MaxRows"; pMax.Value = safeMax; cmd.Parameters.Add(pMax);
                        if (hasMaDuAn)
                        {
                            var pProj = cmd.CreateParameter(); pProj.ParameterName = "@MaDuAn"; pProj.Value = maDuAn ?? string.Empty; cmd.Parameters.Add(pProj);
                        }

                        var res = new SqlViewResultDto();
                        using (var rdr = cmd.ExecuteReader())
                        {
                            for (int i = 0; i < rdr.FieldCount; i++)
                                res.Columns.Add(rdr.GetName(i));

                            while (rdr.Read())
                            {
                                var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                                for (int i = 0; i < rdr.FieldCount; i++)
                                    row[res.Columns[i]] = rdr.IsDBNull(i) ? null : rdr.GetValue(i);
                                res.Rows.Add(row);
                            }
                        }
                        return res;
                    }
                }
                finally
                {
                    if (openedHere && conn.State == ConnectionState.Open) conn.Close();
                }
            }
        }

        public void WriteAuditLog(AuditLogDto audit)
        {
            new ProjectUnitRepository().WriteAuditLog(audit);
        }
    }
}
