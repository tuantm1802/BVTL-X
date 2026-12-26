using Data.InterfaceDA.MultiProject;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data;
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

        // DAS-18: 4-part key — adds EventName
        internal static string UniqueKey(string recordId, string eventName, string repeatInstrument, int repeatInstance)
            => string.Format("{0}|{1}|{2}|{3}", recordId ?? "", eventName ?? "", repeatInstrument ?? "", repeatInstance);

        public List<RedcapRawRecordDto> GetExistingKeys(string maDuAn, int apiId)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return new List<RedcapRawRecordDto>();

                // DAS-18: include EventName and UnitCode with additive guards
                var eventNameCol = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.REDCAP_RAW_RECORD') AND name = 'EventName'")
                    .FirstOrDefault() > 0 ? "ISNULL(EventName,'') AS EventName" : "'' AS EventName";

                var unitCodeCol = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.REDCAP_RAW_RECORD') AND name = 'UnitCode'")
                    .FirstOrDefault() > 0 ? "UnitCode" : "NULL AS UnitCode";

                var sql = string.Format(
                    @"SELECT Id, MaDuAn, Api_Id, RecordId,
                             {0},
                             {1},
                             ISNULL(RepeatInstrument, '') AS RepeatInstrument,
                             RepeatInstance, PayloadHash,
                             ISNULL(IsDeletedInSource, 0) AS IsDeletedInSource
                      FROM dbo.REDCAP_RAW_RECORD
                      WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId", eventNameCol, unitCodeCol);

                return db.Database.SqlQuery<RedcapRawRecordDto>(sql,
                    new SqlParameter("MaDuAn", maDuAn),
                    new SqlParameter("ApiId", apiId)).ToList();
            }
        }

        public int InsertRawRecord(RedcapRawRecordDto record)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return 0;

                bool hasEventName = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.REDCAP_RAW_RECORD') AND name = 'EventName'")
                    .FirstOrDefault() > 0;
                bool hasUnitCode = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.REDCAP_RAW_RECORD') AND name = 'UnitCode'")
                    .FirstOrDefault() > 0;

                var cols = "MaDuAn, Api_Id, RecordId, RepeatInstrument, RepeatInstance, Dag, FormCompleteStatus, PayloadJson, PayloadHash, IsDeletedInSource, SyncedAt";
                var vals = "@MaDuAn, @ApiId, @RecordId, @RepeatInstrument, @RepeatInstance, @Dag, @FormCompleteStatus, @PayloadJson, @PayloadHash, 0, GETDATE()";
                var parms = new List<SqlParameter>
                {
                    new SqlParameter("MaDuAn", record.MaDuAn),
                    new SqlParameter("ApiId", record.Api_Id.HasValue ? (object)record.Api_Id.Value : DBNull.Value),
                    new SqlParameter("RecordId", record.RecordId ?? ""),
                    new SqlParameter("RepeatInstrument", record.RepeatInstrument ?? ""),
                    new SqlParameter("RepeatInstance", record.RepeatInstance),
                    new SqlParameter("Dag", (object)record.Dag ?? DBNull.Value),
                    new SqlParameter("FormCompleteStatus", (object)record.FormCompleteStatus ?? DBNull.Value),
                    new SqlParameter("PayloadJson", (object)record.PayloadJson ?? DBNull.Value),
                    new SqlParameter("PayloadHash", record.PayloadHash ?? "")
                };

                if (hasEventName)
                {
                    cols += ", EventName";
                    vals += ", @EventName";
                    parms.Add(new SqlParameter("EventName", record.EventName ?? ""));
                }
                if (hasUnitCode)
                {
                    cols += ", UnitCode";
                    vals += ", @UnitCode";
                    parms.Add(new SqlParameter("UnitCode", (object)record.UnitCode ?? DBNull.Value));
                }

                var sql = string.Format(
                    "INSERT INTO dbo.REDCAP_RAW_RECORD ({0}) VALUES ({1}); SELECT CAST(SCOPE_IDENTITY() AS INT);",
                    cols, vals);

                return db.Database.SqlQuery<int>(sql, parms.Cast<object>().ToArray()).FirstOrDefault();
            }
        }

        public int UpdateRawRecord(RedcapRawRecordDto record)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return 0;

                bool hasEventName = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.REDCAP_RAW_RECORD') AND name = 'EventName'")
                    .FirstOrDefault() > 0;
                bool hasUnitCode = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.REDCAP_RAW_RECORD') AND name = 'UnitCode'")
                    .FirstOrDefault() > 0;

                var setClause = "Dag = @Dag, FormCompleteStatus = @FormCompleteStatus, PayloadJson = @PayloadJson, PayloadHash = @PayloadHash, IsDeletedInSource = 0, SyncedAt = GETDATE()";
                var parms = new List<SqlParameter>
                {
                    new SqlParameter("Dag", (object)record.Dag ?? DBNull.Value),
                    new SqlParameter("FormCompleteStatus", (object)record.FormCompleteStatus ?? DBNull.Value),
                    new SqlParameter("PayloadJson", (object)record.PayloadJson ?? DBNull.Value),
                    new SqlParameter("PayloadHash", record.PayloadHash ?? ""),
                    new SqlParameter("MaDuAn", record.MaDuAn),
                    new SqlParameter("ApiId", record.Api_Id.HasValue ? (object)record.Api_Id.Value : DBNull.Value),
                    new SqlParameter("RecordId", record.RecordId ?? ""),
                    new SqlParameter("RepeatInstrument", record.RepeatInstrument ?? ""),
                    new SqlParameter("RepeatInstance", record.RepeatInstance)
                };

                var whereClause = "MaDuAn = @MaDuAn AND Api_Id = @ApiId AND RecordId = @RecordId AND ISNULL(RepeatInstrument,'') = @RepeatInstrument AND RepeatInstance = @RepeatInstance";

                if (hasEventName)
                {
                    setClause += ", EventName = @EventName";
                    whereClause += " AND ISNULL(EventName,'') = @EventNameW";
                    parms.Add(new SqlParameter("EventName", record.EventName ?? ""));
                    parms.Add(new SqlParameter("EventNameW", record.EventName ?? ""));
                }
                if (hasUnitCode)
                {
                    setClause += ", UnitCode = @UnitCode";
                    parms.Add(new SqlParameter("UnitCode", (object)record.UnitCode ?? DBNull.Value));
                }

                var sql = string.Format("UPDATE dbo.REDCAP_RAW_RECORD SET {0} WHERE {1}", setClause, whereClause);
                return db.Database.ExecuteSqlCommand(sql, parms.Cast<object>().ToArray());
            }
        }

        public int MarkDeletedExcept(string maDuAn, int apiId, IEnumerable<string> presentUniqueKeys)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RAW_RECORD")) return 0;

                var presentSet = new HashSet<string>(
                    presentUniqueKeys ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                if (!presentSet.Any()) return 0;

                bool hasEventName = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.REDCAP_RAW_RECORD') AND name = 'EventName'")
                    .FirstOrDefault() > 0;

                var eventNameCol = hasEventName ? "ISNULL(EventName,'') AS EventName" : "'' AS EventName";

                var existing = db.Database.SqlQuery<RawRecordKeyProjection>(
                    string.Format(
                        @"SELECT Id, RecordId,
                                 {0},
                                 ISNULL(RepeatInstrument,'') AS RepeatInstrument,
                                 RepeatInstance
                          FROM dbo.REDCAP_RAW_RECORD
                          WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId
                            AND ISNULL(IsDeletedInSource, 0) = 0", eventNameCol),
                    new SqlParameter("MaDuAn", maDuAn),
                    new SqlParameter("ApiId", apiId)).ToList();

                var toDelete = existing
                    .Where(r => !presentSet.Contains(UniqueKey(r.RecordId, r.EventName, r.RepeatInstrument, r.RepeatInstance)))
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

        public RedcapBatchUpsertResult UpsertBatch(string maDuAn, int apiId, IList<RedcapRawRecordDto> batch)
        {
            if (batch == null || batch.Count == 0)
                return new RedcapBatchUpsertResult();

            // Try SP path first
            using (var db = new BVTL_REPORTINGEntities())
            {
                bool tvpExists = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.types WHERE name = 'TVP_RedcapRawRecord' AND is_user_defined = 1")
                    .FirstOrDefault() > 0;
                bool spExists = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.objects WHERE name = 'SP_REDCAP_RAW_UPSERT' AND type = 'P'")
                    .FirstOrDefault() > 0;

                if (tvpExists && spExists)
                {
                    return UpsertBatchViaSP(maDuAn, apiId, batch, db);
                }
            }

            // Row-by-row fallback
            return UpsertBatchRowByRow(maDuAn, apiId, batch);
        }

        private RedcapBatchUpsertResult UpsertBatchViaSP(string maDuAn, int apiId, IList<RedcapRawRecordDto> batch, BVTL_REPORTINGEntities db)
        {
            var dt = new DataTable();
            dt.Columns.Add("MaDuAn", typeof(string));
            dt.Columns.Add("Api_Id", typeof(int));
            dt.Columns.Add("RecordId", typeof(string));
            dt.Columns.Add("EventName", typeof(string));
            dt.Columns.Add("RepeatInstrument", typeof(string));
            dt.Columns.Add("RepeatInstance", typeof(int));
            dt.Columns.Add("Dag", typeof(string));
            dt.Columns.Add("UnitCode", typeof(string));
            dt.Columns.Add("FormCompleteStatus", typeof(string));
            dt.Columns.Add("PayloadJson", typeof(string));
            dt.Columns.Add("PayloadHash", typeof(string));

            foreach (var r in batch)
            {
                dt.Rows.Add(
                    r.MaDuAn ?? maDuAn,
                    apiId,
                    r.RecordId ?? "",
                    r.EventName ?? "",
                    r.RepeatInstrument ?? "",
                    r.RepeatInstance,
                    r.Dag ?? (object)DBNull.Value,
                    r.UnitCode ?? (object)DBNull.Value,
                    r.FormCompleteStatus ?? (object)DBNull.Value,
                    r.PayloadJson ?? (object)DBNull.Value,
                    r.PayloadHash ?? "");
            }

            var tvpParam = new SqlParameter("@Rows", SqlDbType.Structured)
            {
                TypeName = "dbo.TVP_RedcapRawRecord",
                Value = dt
            };
            var insertedParam = new SqlParameter("@Inserted", SqlDbType.Int) { Direction = ParameterDirection.Output };
            var updatedParam = new SqlParameter("@Updated", SqlDbType.Int) { Direction = ParameterDirection.Output };
            var skippedParam = new SqlParameter("@Skipped", SqlDbType.Int) { Direction = ParameterDirection.Output };

            db.Database.ExecuteSqlCommand(
                "EXEC dbo.SP_REDCAP_RAW_UPSERT @Rows, @Inserted OUTPUT, @Updated OUTPUT, @Skipped OUTPUT",
                tvpParam, insertedParam, updatedParam, skippedParam);

            return new RedcapBatchUpsertResult
            {
                Inserted = insertedParam.Value == DBNull.Value ? 0 : Convert.ToInt32(insertedParam.Value),
                Updated = updatedParam.Value == DBNull.Value ? 0 : Convert.ToInt32(updatedParam.Value),
                Skipped = skippedParam.Value == DBNull.Value ? 0 : Convert.ToInt32(skippedParam.Value),
                UsedStoredProc = true
            };
        }

        private RedcapBatchUpsertResult UpsertBatchRowByRow(string maDuAn, int apiId, IList<RedcapRawRecordDto> batch)
        {
            var existingList = GetExistingKeys(maDuAn, apiId);
            var existingMap = existingList.ToDictionary(
                e => UniqueKey(e.RecordId, e.EventName ?? "", e.RepeatInstrument ?? "", e.RepeatInstance),
                e => e,
                StringComparer.OrdinalIgnoreCase);

            int inserted = 0, updated = 0, skipped = 0;
            foreach (var r in batch)
            {
                r.MaDuAn = maDuAn;
                r.Api_Id = apiId;
                var key = UniqueKey(r.RecordId, r.EventName ?? "", r.RepeatInstrument ?? "", r.RepeatInstance);
                if (existingMap.TryGetValue(key, out var existing))
                {
                    bool unitChanged = !string.Equals(existing.UnitCode ?? "", r.UnitCode ?? "", StringComparison.Ordinal);
                    bool dagChanged = !string.Equals(existing.Dag ?? "", r.Dag ?? "", StringComparison.Ordinal);
                    if (string.Equals(existing.PayloadHash, r.PayloadHash, StringComparison.Ordinal)
                        && !existing.IsDeletedInSource
                        && !unitChanged
                        && !dagChanged)
                    {
                        skipped++;
                    }
                    else
                    {
                        UpdateRawRecord(r);
                        r.IsDeletedInSource = false;
                        existingMap[key] = r;
                        updated++;
                    }
                }
                else
                {
                    InsertRawRecord(r);
                    r.IsDeletedInSource = false;
                    existingMap[key] = r;
                    inserted++;
                }
            }
            return new RedcapBatchUpsertResult { Inserted = inserted, Updated = updated, Skipped = skipped, UsedStoredProc = false };
        }

        public RedcapValueRebuildResultDto RebuildValueStore(string maDuAn, int? apiId = null)
        {
            var res = new RedcapValueRebuildResultDto
            {
                MaDuAn = maDuAn,
                ApiId = apiId
            };
            if (string.IsNullOrWhiteSpace(maDuAn))
            {
                res.SchemaReady = false;
                res.Message = "Mã dự án không hợp lệ.";
                return res;
            }

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_RECORD_VALUE") || !TableExists(db, "REDCAP_RAW_RECORD"))
                {
                    res.SchemaReady = false;
                    res.Message = "Chưa có bảng REDCAP_RECORD_VALUE trên CSDL (vui lòng chạy SQL_MultiProject_v2_1_Schema.sql §11–§14).";
                    return res;
                }

                bool spExists = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM sys.objects WHERE name = 'SP_REDCAP_VALUE_REBUILD' AND type = 'P'")
                    .FirstOrDefault() > 0;

                if (spExists)
                {
                    var pRebuilt = new SqlParameter("@RebuiltRecords", SqlDbType.Int) { Direction = ParameterDirection.Output };
                    var pInserted = new SqlParameter("@InsertedValues", SqlDbType.Int) { Direction = ParameterDirection.Output };
                    db.Database.ExecuteSqlCommand(
                        "EXEC dbo.SP_REDCAP_VALUE_REBUILD @MaDuAn, @ApiId, @RebuiltRecords OUTPUT, @InsertedValues OUTPUT",
                        new SqlParameter("MaDuAn", maDuAn.Trim()),
                        new SqlParameter("ApiId", (object)apiId ?? DBNull.Value),
                        pRebuilt, pInserted);
                    res.RebuiltRecords = pRebuilt.Value == DBNull.Value ? 0 : Convert.ToInt32(pRebuilt.Value);
                    res.InsertedValues = pInserted.Value == DBNull.Value ? 0 : Convert.ToInt32(pInserted.Value);
                    res.UsedStoredProc = true;
                    res.Message = string.Format("Đã dựng lại {0} bản ghi ({1} giá trị) bằng SP_REDCAP_VALUE_REBUILD.", res.RebuiltRecords, res.InsertedValues);
                    return res;
                }

                // Fallback C# flattener path when table exists without SP
                db.Database.ExecuteSqlCommand(
                    "DELETE FROM dbo.REDCAP_RECORD_VALUE WHERE MaDuAn = @MaDuAn AND (@ApiId IS NULL OR Api_Id = @ApiId)",
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("ApiId", (object)apiId ?? DBNull.Value));

                var rawRows = db.Database.SqlQuery<RawPayloadRow>(@"
                    SELECT Id, MaDuAn, Api_Id, PayloadJson
                    FROM dbo.REDCAP_RAW_RECORD
                    WHERE MaDuAn = @MaDuAn
                      AND (@ApiId IS NULL OR Api_Id = @ApiId)
                      AND ISNULL(IsDeletedInSource, 0) = 0",
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("ApiId", (object)apiId ?? DBNull.Value)).ToList();

                int insertedValues = 0;
                foreach (var row in rawRows)
                {
                    if (!row.Api_Id.HasValue) continue;
                    var flat = RedcapValueFlattener.Flatten(row.Id, row.MaDuAn, row.Api_Id.Value, row.PayloadJson);
                    foreach (var v in flat)
                    {
                        db.Database.ExecuteSqlCommand(@"
                            INSERT INTO dbo.REDCAP_RECORD_VALUE
                                (RawRecordId, MaDuAn, Api_Id, FieldName, ChoiceCode, ValueText, ValueNum, ValueDate)
                            VALUES
                                (@RawRecordId, @MaDuAn, @ApiId, @FieldName, @ChoiceCode, @ValueText, @ValueNum, @ValueDate)",
                            new SqlParameter("RawRecordId", v.RawRecordId),
                            new SqlParameter("MaDuAn", v.MaDuAn),
                            new SqlParameter("ApiId", v.Api_Id),
                            new SqlParameter("FieldName", v.FieldName),
                            new SqlParameter("ChoiceCode", v.ChoiceCode ?? string.Empty),
                            new SqlParameter("ValueText", v.ValueText ?? string.Empty),
                            new SqlParameter("ValueNum", (object)v.ValueNum ?? DBNull.Value),
                            new SqlParameter("ValueDate", (object)v.ValueDate ?? DBNull.Value));
                        insertedValues++;
                    }
                }

                res.RebuiltRecords = rawRows.Count;
                res.InsertedValues = insertedValues;
                res.UsedStoredProc = false;
                res.Message = string.Format("Đã dựng lại {0} bản ghi ({1} giá trị) bằng C# flattener.", res.RebuiltRecords, res.InsertedValues);
                return res;
            }
        }

        private class RawPayloadRow
        {
            public long Id { get; set; }
            public string MaDuAn { get; set; }
            public int? Api_Id { get; set; }
            public string PayloadJson { get; set; }
        }

        private class RawRecordKeyProjection
        {
            public long Id { get; set; }
            public string RecordId { get; set; }
            public string EventName { get; set; }
            public string RepeatInstrument { get; set; }
            public int RepeatInstance { get; set; }
        }
    }
}
