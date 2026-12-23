using Data.InterfaceDA.MultiProject;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;

namespace Data.MultiProject
{
    public class GenericRedcapRepository : IGenericRedcapRepository
    {
        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var count = db.Database.SqlQuery<int>(
                "SELECT COUNT(1) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = @TableName",
                new SqlParameter("TableName", tableName)).FirstOrDefault();
            return count > 0;
        }

        internal static string UniqueKey(string recordId, string repeatInstrument, int repeatInstance)
            => string.Format("{0}|{1}|{2}", recordId ?? "", repeatInstrument ?? "", repeatInstance);

        public List<RedcapRawRecordDto> GetExistingKeys(string maDuAn, int apiId)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return new List<RedcapRawRecordDto>();
                return db.Database.SqlQuery<RedcapRawRecordDto>(
                    @"SELECT Id, MaDuAn, Api_Id, RecordId,
                             ISNULL(RepeatInstrument, '') AS RepeatInstrument,
                             RepeatInstance, PayloadHash,
                             ISNULL(IsDeletedInSource, 0) AS IsDeletedInSource
                      FROM dbo.REDCAP_RAW_RECORD
                      WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId
                        AND ISNULL(IsDeletedInSource, 0) = 0",
                    new SqlParameter("MaDuAn", maDuAn),
                    new SqlParameter("ApiId", apiId)).ToList();
            }
        }

        public int InsertRawRecord(RedcapRawRecordDto record)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return 0;
                const string sql = @"
                    INSERT INTO dbo.REDCAP_RAW_RECORD
                        (MaDuAn, Api_Id, RecordId, RepeatInstrument, RepeatInstance, Dag,
                         FormCompleteStatus, PayloadJson, PayloadHash, IsDeletedInSource, SyncedAt)
                    VALUES
                        (@MaDuAn, @ApiId, @RecordId, @RepeatInstrument, @RepeatInstance, @Dag,
                         @FormCompleteStatus, @PayloadJson, @PayloadHash, 0, GETDATE());
                    SELECT CAST(SCOPE_IDENTITY() AS INT);";
                return db.Database.SqlQuery<int>(sql,
                    new SqlParameter("MaDuAn", record.MaDuAn),
                    new SqlParameter("ApiId", record.Api_Id.HasValue ? (object)record.Api_Id.Value : DBNull.Value),
                    new SqlParameter("RecordId", record.RecordId ?? ""),
                    new SqlParameter("RepeatInstrument", record.RepeatInstrument ?? ""),
                    new SqlParameter("RepeatInstance", record.RepeatInstance),
                    new SqlParameter("Dag", (object)record.Dag ?? DBNull.Value),
                    new SqlParameter("FormCompleteStatus", (object)record.FormCompleteStatus ?? DBNull.Value),
                    new SqlParameter("PayloadJson", (object)record.PayloadJson ?? DBNull.Value),
                    new SqlParameter("PayloadHash", record.PayloadHash ?? "")).FirstOrDefault();
            }
        }

        public int UpdateRawRecord(RedcapRawRecordDto record)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return 0;
                const string sql = @"
                    UPDATE dbo.REDCAP_RAW_RECORD
                    SET Dag = @Dag, FormCompleteStatus = @FormCompleteStatus,
                        PayloadJson = @PayloadJson, PayloadHash = @PayloadHash,
                        IsDeletedInSource = 0, SyncedAt = GETDATE()
                    WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId
                      AND RecordId = @RecordId
                      AND ISNULL(RepeatInstrument, '') = @RepeatInstrument
                      AND RepeatInstance = @RepeatInstance";
                return db.Database.ExecuteSqlCommand(sql,
                    new SqlParameter("Dag", (object)record.Dag ?? DBNull.Value),
                    new SqlParameter("FormCompleteStatus", (object)record.FormCompleteStatus ?? DBNull.Value),
                    new SqlParameter("PayloadJson", (object)record.PayloadJson ?? DBNull.Value),
                    new SqlParameter("PayloadHash", record.PayloadHash ?? ""),
                    new SqlParameter("MaDuAn", record.MaDuAn),
                    new SqlParameter("ApiId", record.Api_Id.HasValue ? (object)record.Api_Id.Value : DBNull.Value),
                    new SqlParameter("RecordId", record.RecordId ?? ""),
                    new SqlParameter("RepeatInstrument", record.RepeatInstrument ?? ""),
                    new SqlParameter("RepeatInstance", record.RepeatInstance));
            }
        }

        public int MarkDeletedExcept(string maDuAn, int apiId, IEnumerable<string> presentUniqueKeys)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return 0;

                var presentSet = new System.Collections.Generic.HashSet<string>(
                    presentUniqueKeys ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                if (!presentSet.Any()) return 0;

                // Load IDs of active records for this project/api
                var existing = db.Database.SqlQuery<RawRecordKeyProjection>(
                    @"SELECT Id, RecordId,
                             ISNULL(RepeatInstrument,'') AS RepeatInstrument,
                             RepeatInstance
                      FROM dbo.REDCAP_RAW_RECORD
                      WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId
                        AND ISNULL(IsDeletedInSource, 0) = 0",
                    new SqlParameter("MaDuAn", maDuAn),
                    new SqlParameter("ApiId", apiId)).ToList();

                var toDelete = existing
                    .Where(r => !presentSet.Contains(UniqueKey(r.RecordId, r.RepeatInstrument, r.RepeatInstance)))
                    .Select(r => r.Id)
                    .ToList();

                if (!toDelete.Any()) return 0;

                int total = 0;
                for (int i = 0; i < toDelete.Count; i += 500)
                {
                    var batch = toDelete.Skip(i).Take(500).ToList();
                    var parms = batch.Select((id, idx) => (object)new SqlParameter("id" + idx, id)).ToArray();
                    var inClause = string.Join(",", batch.Select((_, idx) => "@id" + idx));
                    total += db.Database.ExecuteSqlCommand(
                        "UPDATE dbo.REDCAP_RAW_RECORD SET IsDeletedInSource = 1, SyncedAt = GETDATE() WHERE Id IN (" + inClause + ")",
                        parms);
                }
                return total;
            }
        }

        private class RawRecordKeyProjection
        {
            public long Id { get; set; }
            public string RecordId { get; set; }
            public string RepeatInstrument { get; set; }
            public int RepeatInstance { get; set; }
        }
    }
}
