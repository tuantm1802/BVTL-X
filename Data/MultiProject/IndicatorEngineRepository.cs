using Data.InterfaceDA.MultiProject;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;

namespace Data.MultiProject
{
    public class IndicatorEngineRepository : IIndicatorEngineRepository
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

        public List<IndicatorDefDto> GetIndicators(string maDuAn, bool activeOnly = false)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<IndicatorDefDto>();
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_INDICATOR_DEF")) return new List<IndicatorDefDto>();
                string sql = @"
                    SELECT Id, MaDuAn, Api_Id, IndicatorCode, IndicatorName,
                           ISNULL(AggType, 'COUNT') AS AggType,
                           ISNULL(CountUnit, 'RECORD') AS CountUnit,
                           ValueField, DateField, GroupByField, FilterJson,
                           NumeratorCode, DenominatorCode, Description, FormatHint,
                           DisplayOrder, ISNULL(DefVersion, 1) AS DefVersion,
                           CAST(ISNULL(IsActive, 1) AS BIT) AS IsActive,
                           CreatedBy, CreatedDate, UpdatedBy, UpdatedDate
                    FROM dbo.REDCAP_INDICATOR_DEF
                    WHERE MaDuAn = @MaDuAn"
                    + (activeOnly ? " AND ISNULL(IsActive, 1) = 1" : "")
                    + " ORDER BY ISNULL(DisplayOrder, 999999) ASC, IndicatorCode ASC";

                return db.Database.SqlQuery<IndicatorDefDto>(sql,
                    new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public IndicatorDefDto GetIndicatorByCode(string maDuAn, string indicatorCode)
        {
            if (string.IsNullOrWhiteSpace(maDuAn) || string.IsNullOrWhiteSpace(indicatorCode))
                return null;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_INDICATOR_DEF")) return null;
                return db.Database.SqlQuery<IndicatorDefDto>(@"
                    SELECT TOP 1 Id, MaDuAn, Api_Id, IndicatorCode, IndicatorName,
                           ISNULL(AggType, 'COUNT') AS AggType,
                           ISNULL(CountUnit, 'RECORD') AS CountUnit,
                           ValueField, DateField, GroupByField, FilterJson,
                           NumeratorCode, DenominatorCode, Description, FormatHint,
                           DisplayOrder, ISNULL(DefVersion, 1) AS DefVersion,
                           CAST(ISNULL(IsActive, 1) AS BIT) AS IsActive,
                           CreatedBy, CreatedDate, UpdatedBy, UpdatedDate
                    FROM dbo.REDCAP_INDICATOR_DEF
                    WHERE MaDuAn = @MaDuAn AND IndicatorCode = @Code",
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("Code", indicatorCode.Trim())).FirstOrDefault();
            }
        }

        public IndicatorDefDto SaveIndicator(IndicatorDefDto def, string actor)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_INDICATOR_DEF"))
                    throw new InvalidOperationException("Bảng REDCAP_INDICATOR_DEF chưa tồn tại trên CSDL.");

                var existing = GetIndicatorByCode(def.MaDuAn, def.IndicatorCode);
                if (existing == null)
                {
                    def.DefVersion = 1;
                    def.CreatedBy = actor;
                    def.CreatedDate = DateTime.Now;
                    def.UpdatedBy = actor;
                    def.UpdatedDate = DateTime.Now;
                    int newId = db.Database.SqlQuery<int>(@"
                        INSERT INTO dbo.REDCAP_INDICATOR_DEF (
                            MaDuAn, Api_Id, IndicatorCode, IndicatorName, AggType, CountUnit,
                            ValueField, DateField, GroupByField, FilterJson,
                            NumeratorCode, DenominatorCode, Description, FormatHint,
                            DisplayOrder, DefVersion, IsActive, CreatedBy, CreatedDate, UpdatedBy, UpdatedDate
                        ) VALUES (
                            @MaDuAn, @ApiId, @Code, @Name, @AggType, @CountUnit,
                            @ValueField, @DateField, @GroupByField, @FilterJson,
                            @NumeratorCode, @DenominatorCode, @Description, @FormatHint,
                            @DisplayOrder, 1, @IsActive, @Actor, GETDATE(), @Actor, GETDATE()
                        );
                        SELECT CAST(SCOPE_IDENTITY() AS INT);",
                        new SqlParameter("MaDuAn", def.MaDuAn.Trim()),
                        new SqlParameter("ApiId", (object)def.Api_Id ?? DBNull.Value),
                        new SqlParameter("Code", def.IndicatorCode.Trim()),
                        new SqlParameter("Name", (object)def.IndicatorName ?? DBNull.Value),
                        new SqlParameter("AggType", def.AggType ?? "COUNT"),
                        new SqlParameter("CountUnit", def.CountUnit ?? "RECORD"),
                        new SqlParameter("ValueField", (object)def.ValueField ?? DBNull.Value),
                        new SqlParameter("DateField", (object)def.DateField ?? DBNull.Value),
                        new SqlParameter("GroupByField", (object)def.GroupByField ?? DBNull.Value),
                        new SqlParameter("FilterJson", (object)def.FilterJson ?? DBNull.Value),
                        new SqlParameter("NumeratorCode", (object)def.NumeratorCode ?? DBNull.Value),
                        new SqlParameter("DenominatorCode", (object)def.DenominatorCode ?? DBNull.Value),
                        new SqlParameter("Description", (object)def.Description ?? DBNull.Value),
                        new SqlParameter("FormatHint", (object)def.FormatHint ?? DBNull.Value),
                        new SqlParameter("DisplayOrder", (object)def.DisplayOrder ?? DBNull.Value),
                        new SqlParameter("IsActive", def.IsActive),
                        new SqlParameter("Actor", (object)actor ?? DBNull.Value)).FirstOrDefault();
                    def.Id = newId;
                    return def;
                }

                def.Id = existing.Id;
                def.DefVersion = existing.DefVersion + 1;
                def.UpdatedBy = actor;
                def.UpdatedDate = DateTime.Now;
                db.Database.ExecuteSqlCommand(@"
                    UPDATE dbo.REDCAP_INDICATOR_DEF
                    SET Api_Id = @ApiId,
                        IndicatorName = @Name,
                        AggType = @AggType,
                        CountUnit = @CountUnit,
                        ValueField = @ValueField,
                        DateField = @DateField,
                        GroupByField = @GroupByField,
                        FilterJson = @FilterJson,
                        NumeratorCode = @NumeratorCode,
                        DenominatorCode = @DenominatorCode,
                        Description = @Description,
                        FormatHint = @FormatHint,
                        DisplayOrder = @DisplayOrder,
                        DefVersion = @DefVersion,
                        IsActive = @IsActive,
                        UpdatedBy = @Actor,
                        UpdatedDate = GETDATE()
                    WHERE MaDuAn = @MaDuAn AND IndicatorCode = @Code",
                    new SqlParameter("ApiId", (object)def.Api_Id ?? DBNull.Value),
                    new SqlParameter("Name", (object)def.IndicatorName ?? DBNull.Value),
                    new SqlParameter("AggType", def.AggType ?? "COUNT"),
                    new SqlParameter("CountUnit", def.CountUnit ?? "RECORD"),
                    new SqlParameter("ValueField", (object)def.ValueField ?? DBNull.Value),
                    new SqlParameter("DateField", (object)def.DateField ?? DBNull.Value),
                    new SqlParameter("GroupByField", (object)def.GroupByField ?? DBNull.Value),
                    new SqlParameter("FilterJson", (object)def.FilterJson ?? DBNull.Value),
                    new SqlParameter("NumeratorCode", (object)def.NumeratorCode ?? DBNull.Value),
                    new SqlParameter("DenominatorCode", (object)def.DenominatorCode ?? DBNull.Value),
                    new SqlParameter("Description", (object)def.Description ?? DBNull.Value),
                    new SqlParameter("FormatHint", (object)def.FormatHint ?? DBNull.Value),
                    new SqlParameter("DisplayOrder", (object)def.DisplayOrder ?? DBNull.Value),
                    new SqlParameter("DefVersion", def.DefVersion),
                    new SqlParameter("IsActive", def.IsActive),
                    new SqlParameter("Actor", (object)actor ?? DBNull.Value),
                    new SqlParameter("MaDuAn", def.MaDuAn.Trim()),
                    new SqlParameter("Code", def.IndicatorCode.Trim()));
                return def;
            }
        }

        public bool DeactivateIndicator(string maDuAn, string indicatorCode, string actor)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_INDICATOR_DEF")) return false;
                int rows = db.Database.ExecuteSqlCommand(@"
                    UPDATE dbo.REDCAP_INDICATOR_DEF
                    SET IsActive = 0, UpdatedBy = @Actor, UpdatedDate = GETDATE()
                    WHERE MaDuAn = @MaDuAn AND IndicatorCode = @Code",
                    new SqlParameter("Actor", (object)actor ?? DBNull.Value),
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("Code", indicatorCode.Trim()));
                return rows > 0;
            }
        }

        public List<RedcapDataDictionaryDto> GetLatestDictionary(string maDuAn, int? apiId = null)
        {
            return new GenericDataExplorerRepository().GetLatestDataDictionary(maDuAn, apiId);
        }

        public List<IndicatorResultRowDto> GetCachedResults(
            string maDuAn, string indicatorCode, int defVersion, string periodType, string periodKey, List<string> allowedUnits)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_INDICATOR_RESULT")) return new List<IndicatorResultRowDto>();
                var parms = new List<SqlParameter>
                {
                    new SqlParameter("MaDuAn", maDuAn),
                    new SqlParameter("Code", indicatorCode),
                    new SqlParameter("DefVersion", defVersion),
                    new SqlParameter("PeriodType", periodType),
                    new SqlParameter("PeriodKey", periodKey)
                };
                string unitFilter = BuildUnitFilterSql("UnitCode", allowedUnits, parms);
                if (unitFilter == "1=0") return new List<IndicatorResultRowDto>();

                return db.Database.SqlQuery<IndicatorResultRowDto>(
                    @"SELECT UnitCode, Dim1Value, Dim2Value, Value, Numerator, Denominator
                      FROM dbo.REDCAP_INDICATOR_RESULT
                      WHERE MaDuAn = @MaDuAn AND IndicatorCode = @Code AND DefVersion = @DefVersion
                        AND PeriodType = @PeriodType AND PeriodKey = @PeriodKey AND " + unitFilter,
                    parms.Cast<object>().ToArray()).ToList();
            }
        }

        public void SaveCachedResults(
            string maDuAn, string indicatorCode, int defVersion, string periodType, string periodKey, List<IndicatorResultRowDto> rows)
        {
            if (rows == null || rows.Count == 0) return;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_INDICATOR_RESULT")) return;
                foreach (var r in rows)
                {
                    db.Database.ExecuteSqlCommand(@"
                        IF EXISTS (
                            SELECT 1 FROM dbo.REDCAP_INDICATOR_RESULT
                            WHERE MaDuAn = @MaDuAn AND IndicatorCode = @Code AND DefVersion = @DefVersion
                              AND PeriodType = @PeriodType AND PeriodKey = @PeriodKey
                              AND UnitCode = @UnitCode AND Dim1Value = @Dim1 AND Dim2Value = @Dim2
                        )
                            UPDATE dbo.REDCAP_INDICATOR_RESULT
                            SET Value = @Val, Numerator = @Num, Denominator = @Den, ComputedAt = GETDATE()
                            WHERE MaDuAn = @MaDuAn AND IndicatorCode = @Code AND DefVersion = @DefVersion
                              AND PeriodType = @PeriodType AND PeriodKey = @PeriodKey
                              AND UnitCode = @UnitCode AND Dim1Value = @Dim1 AND Dim2Value = @Dim2
                        ELSE
                            INSERT INTO dbo.REDCAP_INDICATOR_RESULT
                                (MaDuAn, IndicatorCode, DefVersion, PeriodType, PeriodKey, UnitCode, Dim1Value, Dim2Value, Value, Numerator, Denominator, ComputedAt)
                            VALUES
                                (@MaDuAn, @Code, @DefVersion, @PeriodType, @PeriodKey, @UnitCode, @Dim1, @Dim2, @Val, @Num, @Den, GETDATE())",
                        new SqlParameter("MaDuAn", maDuAn),
                        new SqlParameter("Code", indicatorCode),
                        new SqlParameter("DefVersion", defVersion),
                        new SqlParameter("PeriodType", periodType),
                        new SqlParameter("PeriodKey", periodKey),
                        new SqlParameter("UnitCode", r.UnitCode ?? string.Empty),
                        new SqlParameter("Dim1", r.Dim1Value ?? string.Empty),
                        new SqlParameter("Dim2", r.Dim2Value ?? string.Empty),
                        new SqlParameter("Val", (object)r.Value ?? DBNull.Value),
                        new SqlParameter("Num", (object)r.Numerator ?? DBNull.Value),
                        new SqlParameter("Den", (object)r.Denominator ?? DBNull.Value));
                }
            }
        }

        public List<IndicatorResultRowDto> ExecuteIndicatorSql(
            IndicatorDefDto def,
            CompiledFilterSql filter,
            DateTime fromInclusive,
            DateTime toExclusive,
            List<string> allowedUnits,
            string dim1Field,
            string dim2Field)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD") || !TableExists(db, "REDCAP_RECORD_VALUE"))
                    return new List<IndicatorResultRowDto>();

                bool hasUnitCode = ColumnExists(db, "REDCAP_RAW_RECORD", "UnitCode");
                string unitExpr = hasUnitCode ? "ISNULL(r.UnitCode, N'')" : "ISNULL(r.Dag, N'')";

                var parms = new List<SqlParameter>
                {
                    new SqlParameter("MaDuAn", def.MaDuAn.Trim())
                };
                foreach (var fp in filter.Parameters)
                    parms.Add(new SqlParameter(fp.ParameterName, fp.Value));

                string where = "r.MaDuAn = @MaDuAn AND ISNULL(r.IsDeletedInSource, 0) = 0";
                if (def.Api_Id.HasValue)
                {
                    where += " AND r.Api_Id = @ApiId";
                    parms.Add(new SqlParameter("ApiId", def.Api_Id.Value));
                }

                string unitFilter = BuildUnitFilterSql(unitExpr, allowedUnits, parms);
                if (unitFilter == "1=0") return new List<IndicatorResultRowDto>();
                where += " AND " + unitFilter;

                string dateJoin = string.Empty;
                if (!string.IsNullOrWhiteSpace(def.DateField))
                {
                    dateJoin = " INNER JOIN dbo.REDCAP_RECORD_VALUE d ON d.RawRecordId = r.Id AND d.FieldName = @DateField AND d.ValueDate >= @FromDate AND d.ValueDate < @ToDate ";
                    parms.Add(new SqlParameter("DateField", def.DateField.Trim()));
                    parms.Add(new SqlParameter("FromDate", fromInclusive));
                    parms.Add(new SqlParameter("ToDate", toExclusive));
                }

                string valJoin = string.Empty;
                string agg = (def.AggType ?? "COUNT").ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(def.ValueField) && (agg == "SUM" || agg == "AVG" || agg == "MIN" || agg == "MAX"))
                {
                    valJoin = " LEFT JOIN dbo.REDCAP_RECORD_VALUE mv ON mv.RawRecordId = r.Id AND mv.FieldName = @ValueField ";
                    parms.Add(new SqlParameter("ValueField", def.ValueField.Trim()));
                }

                string dim1Expr = "N''";
                string dim1Join = string.Empty;
                if (!string.IsNullOrWhiteSpace(dim1Field))
                {
                    dim1Join = " LEFT JOIN dbo.REDCAP_RECORD_VALUE g1 ON g1.RawRecordId = r.Id AND g1.FieldName = @Dim1Field ";
                    dim1Expr = "ISNULL(g1.ValueText, N'')";
                    parms.Add(new SqlParameter("Dim1Field", dim1Field.Trim()));
                }

                string dim2Expr = "N''";
                string dim2Join = string.Empty;
                if (!string.IsNullOrWhiteSpace(dim2Field))
                {
                    dim2Join = " LEFT JOIN dbo.REDCAP_RECORD_VALUE g2 ON g2.RawRecordId = r.Id AND g2.FieldName = @Dim2Field ";
                    dim2Expr = "ISNULL(g2.ValueText, N'')";
                    parms.Add(new SqlParameter("Dim2Field", dim2Field.Trim()));
                }

                string metricExpr;
                bool isRecordUnit = !string.Equals(def.CountUnit, "ROW", StringComparison.OrdinalIgnoreCase);
                switch (agg)
                {
                    case "COUNT_DISTINCT":
                        metricExpr = "CAST(COUNT(DISTINCT r.RecordId) AS DECIMAL(18,4))";
                        break;
                    case "SUM":
                        metricExpr = "CAST(ISNULL(SUM(mv.ValueNum), 0) AS DECIMAL(18,4))";
                        break;
                    case "AVG":
                        metricExpr = "CAST(AVG(mv.ValueNum) AS DECIMAL(18,4))";
                        break;
                    case "MIN":
                        metricExpr = "CAST(MIN(mv.ValueNum) AS DECIMAL(18,4))";
                        break;
                    case "MAX":
                        metricExpr = "CAST(MAX(mv.ValueNum) AS DECIMAL(18,4))";
                        break;
                    default:
                        metricExpr = isRecordUnit
                            ? "CAST(COUNT(DISTINCT r.RecordId) AS DECIMAL(18,4))"
                            : "CAST(COUNT(DISTINCT r.Id) AS DECIMAL(18,4))";
                        break;
                }

                where += " AND (" + filter.WhereSql + ")";

                string sql = string.Format(@"
                    SELECT {0} AS UnitCode,
                           {1} AS Dim1Value,
                           {2} AS Dim2Value,
                           {3} AS Value,
                           CAST(NULL AS DECIMAL(18,4)) AS Numerator,
                           CAST(NULL AS DECIMAL(18,4)) AS Denominator
                    FROM dbo.REDCAP_RAW_RECORD r
                    {4}{5}{6}{7}
                    WHERE {8}
                    GROUP BY {0}, {1}, {2}
                    ORDER BY {0}, {1}, {2}",
                    unitExpr, dim1Expr, dim2Expr, metricExpr,
                    dateJoin, valJoin, dim1Join, dim2Join, where);

                return db.Database.SqlQuery<IndicatorResultRowDto>(sql, parms.Cast<object>().ToArray()).ToList();
            }
        }

        public List<IndicatorPreviewRecordDto> QueryPreviewRecords(
            IndicatorDefDto def,
            CompiledFilterSql filter,
            DateTime fromInclusive,
            DateTime toExclusive,
            List<string> allowedUnits,
            int maxRows = 50)
        {
            int safeMax = maxRows > 0 && maxRows <= 50 ? maxRows : 50;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD") || !TableExists(db, "REDCAP_RECORD_VALUE"))
                    return new List<IndicatorPreviewRecordDto>();

                bool hasUnitCode = ColumnExists(db, "REDCAP_RAW_RECORD", "UnitCode");
                bool hasEventName = ColumnExists(db, "REDCAP_RAW_RECORD", "EventName");
                string unitExpr = hasUnitCode ? "ISNULL(r.UnitCode, N'')" : "ISNULL(r.Dag, N'')";
                string eventExpr = hasEventName ? "ISNULL(r.EventName, '')" : "''";

                var parms = new List<SqlParameter>
                {
                    new SqlParameter("MaxRows", safeMax),
                    new SqlParameter("MaDuAn", def.MaDuAn.Trim())
                };
                foreach (var fp in filter.Parameters)
                    parms.Add(new SqlParameter(fp.ParameterName, fp.Value));

                string where = "r.MaDuAn = @MaDuAn AND ISNULL(r.IsDeletedInSource, 0) = 0";
                if (def.Api_Id.HasValue)
                {
                    where += " AND r.Api_Id = @ApiId";
                    parms.Add(new SqlParameter("ApiId", def.Api_Id.Value));
                }

                string unitFilter = BuildUnitFilterSql(unitExpr, allowedUnits, parms);
                if (unitFilter == "1=0") return new List<IndicatorPreviewRecordDto>();
                where += " AND " + unitFilter;

                string dateJoin = string.Empty;
                string dateCol = "CAST(NULL AS NVARCHAR(200))";
                if (!string.IsNullOrWhiteSpace(def.DateField))
                {
                    dateJoin = " INNER JOIN dbo.REDCAP_RECORD_VALUE d ON d.RawRecordId = r.Id AND d.FieldName = @DateField AND d.ValueDate >= @FromDate AND d.ValueDate < @ToDate ";
                    dateCol = "d.ValueText";
                    parms.Add(new SqlParameter("DateField", def.DateField.Trim()));
                    parms.Add(new SqlParameter("FromDate", fromInclusive));
                    parms.Add(new SqlParameter("ToDate", toExclusive));
                }

                string valJoin = string.Empty;
                string valCol = "CAST(NULL AS NVARCHAR(200))";
                if (!string.IsNullOrWhiteSpace(def.ValueField))
                {
                    valJoin = " LEFT JOIN dbo.REDCAP_RECORD_VALUE mv ON mv.RawRecordId = r.Id AND mv.FieldName = @ValueField ";
                    valCol = "mv.ValueText";
                    parms.Add(new SqlParameter("ValueField", def.ValueField.Trim()));
                }

                where += " AND (" + filter.WhereSql + ")";

                string sql = string.Format(@"
                    SELECT TOP (@MaxRows)
                           r.Id AS RawRecordId,
                           r.RecordId,
                           {0} AS EventName,
                           ISNULL(r.RepeatInstrument, '') AS RepeatInstrument,
                           r.RepeatInstance,
                           {1} AS UnitCode,
                           {2} AS DateValue,
                           {3} AS MetricValue,
                           r.FormCompleteStatus
                    FROM dbo.REDCAP_RAW_RECORD r
                    {4}{5}
                    WHERE {6}
                    ORDER BY r.Id DESC",
                    eventExpr, unitExpr, dateCol, valCol, dateJoin, valJoin, where);

                return db.Database.SqlQuery<IndicatorPreviewRecordDto>(sql, parms.Cast<object>().ToArray()).ToList();
            }
        }

        public void WriteAuditLog(AuditLogDto audit)
        {
            new ProjectUnitRepository().WriteAuditLog(audit);
        }

        private static string BuildUnitFilterSql(string unitExpr, List<string> allowedUnits, List<SqlParameter> parms)
        {
            if (allowedUnits == null) return "1=1";
            if (allowedUnits.Count == 0) return "1=0";
            var names = new List<string>(allowedUnits.Count);
            for (int i = 0; i < allowedUnits.Count; i++)
            {
                string pn = "@IndU" + i;
                names.Add(pn);
                parms.Add(new SqlParameter("IndU" + i, allowedUnits[i]));
            }
            return unitExpr + " IN (" + string.Join(",", names) + ")";
        }
    }
}
