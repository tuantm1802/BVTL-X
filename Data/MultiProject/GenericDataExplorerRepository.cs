using Data.InterfaceDA.MultiProject;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;

namespace Data.MultiProject
{
    public class GenericDataExplorerRepository : IGenericDataExplorerRepository
    {
        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var objectId = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@TableName, 'U')", new SqlParameter("TableName", "dbo." + tableName))
                .FirstOrDefault();
            return objectId != null;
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

        public PagedRawRecordsResult QueryRawRecordsPaged(GenericExplorerQuery query, int? maxRowsOverride = null)
        {
            var result = new PagedRawRecordsResult();
            if (query == null || string.IsNullOrWhiteSpace(query.MaDuAn))
                return result;

            // Fail-closed: if AllowedUnits was explicitly supplied as an empty list, return 0 rows
            if (query.AllowedUnits != null && query.AllowedUnits.Count == 0)
                return result;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return result;

                bool hasEventName = ColumnExists(db, "REDCAP_RAW_RECORD", "EventName");
                bool hasUnitCode = ColumnExists(db, "REDCAP_RAW_RECORD", "UnitCode");
                bool hasValueTable = TableExists(db, "REDCAP_RECORD_VALUE");

                var whereClauses = new List<string>
                {
                    "r.MaDuAn = @MaDuAn",
                    "ISNULL(r.IsDeletedInSource, 0) = 0"
                };
                var parms = new List<SqlParameter>
                {
                    new SqlParameter("MaDuAn", query.MaDuAn.Trim())
                };

                if (query.ApiId.HasValue)
                {
                    whereClauses.Add("r.Api_Id = @ApiId");
                    parms.Add(new SqlParameter("ApiId", query.ApiId.Value));
                }

                if (!string.IsNullOrWhiteSpace(query.CompleteStatus))
                {
                    whereClauses.Add("r.FormCompleteStatus = @CompleteStatus");
                    parms.Add(new SqlParameter("CompleteStatus", query.CompleteStatus.Trim()));
                }

                // Unit scope filter in SQL (never trust browser filter outside AllowedUnits)
                if (hasUnitCode && query.AllowedUnits != null && query.AllowedUnits.Count > 0)
                {
                    var unitParms = new List<string>();
                    for (int i = 0; i < query.AllowedUnits.Count; i++)
                    {
                        string pName = "@AllowU" + i;
                        unitParms.Add(pName);
                        parms.Add(new SqlParameter("AllowU" + i, query.AllowedUnits[i]));
                    }
                    whereClauses.Add("r.UnitCode IN (" + string.Join(",", unitParms) + ")");
                }

                if (!string.IsNullOrWhiteSpace(query.UnitFilter))
                {
                    string uf = query.UnitFilter.Trim();
                    if (hasUnitCode)
                    {
                        whereClauses.Add("(r.UnitCode = @UnitFilter OR r.Dag = @UnitFilter)");
                    }
                    else
                    {
                        whereClauses.Add("r.Dag = @UnitFilter");
                    }
                    parms.Add(new SqlParameter("UnitFilter", uf));
                }

                if (!string.IsNullOrWhiteSpace(query.Keyword))
                {
                    string kwLike = "%" + query.Keyword.Trim() + "%";
                    parms.Add(new SqlParameter("KwLike", kwLike));

                    if (!string.IsNullOrWhiteSpace(query.SearchField) && hasValueTable)
                    {
                        parms.Add(new SqlParameter("SearchField", query.SearchField.Trim()));
                        whereClauses.Add(@"EXISTS (
                            SELECT 1 FROM dbo.REDCAP_RECORD_VALUE v
                            WHERE v.RawRecordId = r.Id
                              AND v.FieldName = @SearchField
                              AND v.ValueText LIKE @KwLike)");
                    }
                    else if (hasValueTable)
                    {
                        whereClauses.Add(@"(r.RecordId LIKE @KwLike
                            OR ISNULL(r.Dag, '') LIKE @KwLike"
                            + (hasUnitCode ? " OR ISNULL(r.UnitCode, N'') LIKE @KwLike" : "")
                            + @" OR EXISTS (
                                SELECT 1 FROM dbo.REDCAP_RECORD_VALUE v
                                WHERE v.RawRecordId = r.Id AND v.ValueText LIKE @KwLike))");
                    }
                    else
                    {
                        whereClauses.Add(@"(r.RecordId LIKE @KwLike
                            OR ISNULL(r.Dag, '') LIKE @KwLike
                            OR r.PayloadJson LIKE @KwLike)");
                    }
                }

                string whereSql = string.Join(" AND ", whereClauses);

                // Count total matching rows
                var countParms = parms.Select(p => (object)new SqlParameter(p.ParameterName, p.Value)).ToArray();
                result.TotalRows = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM dbo.REDCAP_RAW_RECORD r WHERE " + whereSql,
                    countParms).FirstOrDefault();

                if (result.TotalRows == 0)
                    return result;

                string eventSelect = hasEventName ? "ISNULL(r.EventName, '') AS EventName" : "'' AS EventName";
                string unitSelect = hasUnitCode ? "r.UnitCode" : "NULL AS UnitCode";

                string pagingSql;
                var rowParms = parms.Select(p => new SqlParameter(p.ParameterName, p.Value)).ToList();
                if (maxRowsOverride.HasValue && maxRowsOverride.Value > 0)
                {
                    pagingSql = "OFFSET 0 ROWS FETCH NEXT @FetchSize ROWS ONLY";
                    rowParms.Add(new SqlParameter("FetchSize", maxRowsOverride.Value));
                }
                else
                {
                    int pageSize = query.PageSize < 1 ? 25 : (query.PageSize > 200 ? 200 : query.PageSize);
                    int pageIndex = query.PageIndex < 1 ? 1 : query.PageIndex;
                    int offset = (pageIndex - 1) * pageSize;
                    pagingSql = "OFFSET @Offset ROWS FETCH NEXT @FetchSize ROWS ONLY";
                    rowParms.Add(new SqlParameter("Offset", offset));
                    rowParms.Add(new SqlParameter("FetchSize", pageSize));
                }

                string dataSql = string.Format(@"
                    SELECT r.Id, r.MaDuAn, r.Api_Id, r.RecordId,
                           {0},
                           {1},
                           ISNULL(r.RepeatInstrument, '') AS RepeatInstrument,
                           r.RepeatInstance, r.Dag, r.FormCompleteStatus,
                           r.PayloadJson, r.PayloadHash,
                           ISNULL(r.IsDeletedInSource, 0) AS IsDeletedInSource,
                           r.SyncedAt
                    FROM dbo.REDCAP_RAW_RECORD r
                    WHERE {2}
                    ORDER BY r.SyncedAt DESC, r.Id DESC
                    {3}", eventSelect, unitSelect, whereSql, pagingSql);

                result.Rows = db.Database.SqlQuery<RedcapRawRecordDto>(dataSql, rowParms.Cast<object>().ToArray()).ToList();
                return result;
            }
        }

        public List<RedcapRawRecordDto> GetRawRecords(string maDuAn, int? apiId = null, int maxRows = 5000)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<RedcapRawRecordDto>();
            int safeMax = maxRows > 0 && maxRows <= 10000 ? maxRows : 5000;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return new List<RedcapRawRecordDto>();

                return db.Database.SqlQuery<RedcapRawRecordDto>(@"
                    SELECT TOP (@MaxRows)
                        Id, MaDuAn, Api_Id, RecordId,
                        ISNULL(RepeatInstrument, '') AS RepeatInstrument,
                        RepeatInstance, Dag, FormCompleteStatus,
                        PayloadJson, PayloadHash,
                        ISNULL(IsDeletedInSource, 0) AS IsDeletedInSource,
                        SyncedAt
                    FROM dbo.REDCAP_RAW_RECORD
                    WHERE MaDuAn = @MaDuAn
                      AND (@ApiId IS NULL OR Api_Id = @ApiId)
                      AND ISNULL(IsDeletedInSource, 0) = 0
                    ORDER BY SyncedAt DESC, Id DESC",
                    new SqlParameter("MaxRows", safeMax),
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("ApiId", (object)apiId ?? DBNull.Value)).ToList();
            }
        }

        public List<RedcapDataDictionaryDto> GetLatestDataDictionary(string maDuAn, int? apiId = null)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<RedcapDataDictionaryDto>();

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_DATA_DICTIONARY")) return new List<RedcapDataDictionaryDto>();

                var latestVersion = db.Database.SqlQuery<int?>(@"
                    SELECT MAX(DictVersion)
                    FROM dbo.REDCAP_DATA_DICTIONARY
                    WHERE MaDuAn = @MaDuAn AND (@ApiId IS NULL OR Api_Id = @ApiId)",
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("ApiId", (object)apiId ?? DBNull.Value)).FirstOrDefault();

                if (!latestVersion.HasValue) return new List<RedcapDataDictionaryDto>();

                bool hasFieldOrder = ColumnExists(db, "REDCAP_DATA_DICTIONARY", "FieldOrder");
                bool hasIsIdentifier = ColumnExists(db, "REDCAP_DATA_DICTIONARY", "IsIdentifier");
                string extraCols =
                    (hasFieldOrder ? ", FieldOrder" : ", CAST(NULL AS INT) AS FieldOrder") +
                    (hasIsIdentifier ? ", IsIdentifier" : ", CAST(NULL AS BIT) AS IsIdentifier");
                string orderSql = hasFieldOrder ? "ORDER BY ISNULL(FieldOrder, 999999) ASC, Id ASC" : "ORDER BY Id ASC";

                return db.Database.SqlQuery<RedcapDataDictionaryDto>(string.Format(@"
                    SELECT Id, MaDuAn, Api_Id, DictVersion, FieldName, FormName, FieldType,
                           FieldLabel, ChoicesJson, ValidationType, TextMin, TextMax,
                           IsRequired, BranchingLogic, SyncedAt{0}
                    FROM dbo.REDCAP_DATA_DICTIONARY
                    WHERE MaDuAn = @MaDuAn
                      AND (@ApiId IS NULL OR Api_Id = @ApiId)
                      AND DictVersion = @DictVersion
                    {1}", extraCols, orderSql),
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("ApiId", (object)apiId ?? DBNull.Value),
                    new SqlParameter("DictVersion", latestVersion.Value)).ToList();
            }
        }

        public List<SyncLogEntry> GetRecentSyncLogs(string maDuAn, int limit = 20)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<SyncLogEntry>();
            int safeLimit = limit > 0 && limit <= 200 ? limit : 20;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_API_SYNC_LOG")) return new List<SyncLogEntry>();

                var rows = db.Database.SqlQuery<SyncLogDbRow>(@"
                    SELECT TOP (@Limit)
                        Api_Id AS ApiId, Api_Code AS ApiCode, MaDuAn, Status,
                        MessageRedacted AS Message,
                        CASE WHEN TriggerType = 'Manual' THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsManual,
                        COALESCE(StartedAt, GETDATE()) AS StartedAt
                    FROM dbo.BVTL_API_SYNC_LOG
                    WHERE MaDuAn = @MaDuAn
                    ORDER BY COALESCE(EndedAt, StartedAt) DESC, Id DESC",
                    new SqlParameter("Limit", safeLimit),
                    new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();

                return rows.Select(r => new SyncLogEntry
                {
                    ApiId = r.ApiId,
                    ApiCode = r.ApiCode,
                    MaDuAn = r.MaDuAn,
                    Status = r.Status,
                    Message = r.Message,
                    IsManual = r.IsManual,
                    StartedAt = r.StartedAt
                }).ToList();
            }
        }

        public List<AuditLogDto> GetRecentLifecycleAudits(string maDuAn, int limit = 15)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<AuditLogDto>();
            int safeLimit = limit > 0 && limit <= 100 ? limit : 15;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_AUDIT_LOG")) return new List<AuditLogDto>();

                return db.Database.SqlQuery<AuditLogDto>(@"
                    SELECT TOP (@Limit)
                        Id, UserId, UserName, MaDuAn, ActionCode, TargetType, TargetId,
                        DetailRedacted, IpAddress, CreatedDate
                    FROM dbo.BVTL_AUDIT_LOG
                    WHERE MaDuAn = @MaDuAn AND ActionCode LIKE 'LIFECYCLE_%'
                    ORDER BY CreatedDate DESC, Id DESC",
                    new SqlParameter("Limit", safeLimit),
                    new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public int CountRawRecords(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return 0;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return 0;

                return db.Database.SqlQuery<int>(@"
                    SELECT COUNT(1)
                    FROM dbo.REDCAP_RAW_RECORD
                    WHERE MaDuAn = @MaDuAn AND ISNULL(IsDeletedInSource, 0) = 0",
                    new SqlParameter("MaDuAn", maDuAn.Trim())).FirstOrDefault();
            }
        }

        private class SyncLogDbRow
        {
            public int? ApiId { get; set; }
            public string ApiCode { get; set; }
            public string MaDuAn { get; set; }
            public string Status { get; set; }
            public string Message { get; set; }
            public bool IsManual { get; set; }
            public DateTime StartedAt { get; set; }
        }
    }
}
