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

                return db.Database.SqlQuery<RedcapDataDictionaryDto>(@"
                    SELECT Id, MaDuAn, Api_Id, DictVersion, FieldName, FormName, FieldType,
                           FieldLabel, ChoicesJson, ValidationType, TextMin, TextMax,
                           IsRequired, BranchingLogic, SyncedAt
                    FROM dbo.REDCAP_DATA_DICTIONARY
                    WHERE MaDuAn = @MaDuAn
                      AND (@ApiId IS NULL OR Api_Id = @ApiId)
                      AND DictVersion = @DictVersion
                    ORDER BY Id ASC",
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
