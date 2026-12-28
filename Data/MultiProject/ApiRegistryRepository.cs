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
    public class ApiRegistryRepository : IApiRegistryRepository
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private const string ApiSelectCols = @"
            Api_Id,
            Api_Code,
            maduan                              AS MaDuAn,
            NameSyncdata,
            HrefApi,
            BaseServerUrl,
            TypeApi,
            TokenApi,
            TableNameSaveData,
            ISNULL(IsActive, 1)                 AS IsActive,
            ReportId,
            TimeReCall,
            FormNames,
            FilterLogic,
            ISNULL(ExportDataAccessGroups, 0)   AS ExportDataAccessGroups,
            ISNULL(TimeoutSeconds, 120)         AS TimeoutSeconds,
            ISNULL(MaxRetries, 3)               AS MaxRetries,
            ISNULL(IsTokenEncrypted, 0)         AS IsTokenEncrypted,
            TokenKeyVersion,
            TokenLastUpdatedAt,
            TokenMaskedPreview,
            LastSyncStatus,
            LastRecordCount,
            RawOrLabel";

        private const string ApiSelectColsWithExportMode = ApiSelectCols + @",
            ISNULL(ExportMode, 'RECORD')        AS ExportMode";

        private static bool ColumnExists(BVTL_REPORTINGEntities db, string tableName, string columnName)

        {
            var len = db.Database
                .SqlQuery<int?>("SELECT CAST(COL_LENGTH(@TableName, @ColumnName) AS INT)",
                    new SqlParameter("TableName", "dbo." + tableName),
                    new SqlParameter("ColumnName", columnName))
                .FirstOrDefault();
            return len != null;
        }

        private static string GetApiSelectCols(BVTL_REPORTINGEntities db)
        {
            var cols = ColumnExists(db, "BVTL_API", "ExportMode") ? ApiSelectColsWithExportMode : ApiSelectCols;

            // DAS-18: v2 incremental/batch columns — additive with ColumnExists guards
            cols += ColumnExists(db, "BVTL_API", "BatchSize")
                ? ",\n            ISNULL(BatchSize, 500)               AS BatchSize"
                : ",\n            500                                  AS BatchSize";
            cols += ColumnExists(db, "BVTL_API", "IncrementalEnabled")
                ? ",\n            ISNULL(IncrementalEnabled, 0)        AS IncrementalEnabled"
                : ",\n            CAST(0 AS BIT)                       AS IncrementalEnabled";
            cols += ColumnExists(db, "BVTL_API", "IncrementalCursor")
                ? ",\n            IncrementalCursor"
                : ",\n            CAST(NULL AS DATETIME)               AS IncrementalCursor";
            cols += ColumnExists(db, "BVTL_API", "LastFullSyncAt")
                ? ",\n            LastFullSyncAt"
                : ",\n            CAST(NULL AS DATETIME)               AS LastFullSyncAt";

            return cols;
        }

        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var objectId = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@TableName, 'U')", new SqlParameter("TableName", "dbo." + tableName))
                .FirstOrDefault();
            return objectId != null;
        }

        public List<ApiStoredRecordDto> GetApis(string maDuAn = null)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                var cols = GetApiSelectCols(db);
                if (string.IsNullOrWhiteSpace(maDuAn))
                {
                    var sqlAll = "SELECT " + cols + " FROM dbo.BVTL_API ORDER BY maduan ASC, Api_Code ASC";
                    return db.Database.SqlQuery<ApiStoredRecordDto>(sqlAll).ToList();
                }

                var sql = "SELECT " + cols + " FROM dbo.BVTL_API WHERE maduan = @MaDuAn ORDER BY Api_Code ASC";
                return db.Database.SqlQuery<ApiStoredRecordDto>(sql, new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public ApiStoredRecordDto GetApiById(int apiId)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                var sql = "SELECT " + GetApiSelectCols(db) + " FROM dbo.BVTL_API WHERE Api_Id = @ApiId";
                return db.Database.SqlQuery<ApiStoredRecordDto>(sql, new SqlParameter("ApiId", apiId)).FirstOrDefault();
            }
        }

        public ApiStoredRecordDto GetApiByCode(string apiCode)
        {
            if (string.IsNullOrWhiteSpace(apiCode)) return null;
            using (var db = new BVTL_REPORTINGEntities())
            {
                var sql = "SELECT " + GetApiSelectCols(db) + " FROM dbo.BVTL_API WHERE Api_Code = @ApiCode";
                return db.Database.SqlQuery<ApiStoredRecordDto>(sql, new SqlParameter("ApiCode", apiCode.Trim())).FirstOrDefault();
            }
        }

        public int InsertApi(ApiStoredRecordDto record)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                bool hasExportMode = ColumnExists(db, "BVTL_API", "ExportMode");
                string sql = hasExportMode
                    ? @"
                    INSERT INTO dbo.BVTL_API (
                        Api_Code, maduan, NameSyncdata, HrefApi, BaseServerUrl, TypeApi,
                        TokenApi, TableNameSaveData, IsActive, ReportId, TimeReCall,
                        FormNames, FilterLogic, ExportDataAccessGroups, TimeoutSeconds, MaxRetries,
                        IsTokenEncrypted, TokenKeyVersion, TokenLastUpdatedAt, TokenMaskedPreview, RawOrLabel,
                        ExportMode
                    ) VALUES (
                        @Api_Code, @MaDuAn, @NameSyncdata, @HrefApi, @BaseServerUrl, @TypeApi,
                        @TokenApi, @TableNameSaveData, @IsActive, @ReportId, @TimeReCall,
                        @FormNames, @FilterLogic, @ExportDataAccessGroups, @TimeoutSeconds, @MaxRetries,
                        @IsTokenEncrypted, @TokenKeyVersion, @TokenLastUpdatedAt, @TokenMaskedPreview, @RawOrLabel,
                        @ExportMode
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);"
                    : @"
                    INSERT INTO dbo.BVTL_API (
                        Api_Code, maduan, NameSyncdata, HrefApi, BaseServerUrl, TypeApi,
                        TokenApi, TableNameSaveData, IsActive, ReportId, TimeReCall,
                        FormNames, FilterLogic, ExportDataAccessGroups, TimeoutSeconds, MaxRetries,
                        IsTokenEncrypted, TokenKeyVersion, TokenLastUpdatedAt, TokenMaskedPreview, RawOrLabel
                    ) VALUES (
                        @Api_Code, @MaDuAn, @NameSyncdata, @HrefApi, @BaseServerUrl, @TypeApi,
                        @TokenApi, @TableNameSaveData, @IsActive, @ReportId, @TimeReCall,
                        @FormNames, @FilterLogic, @ExportDataAccessGroups, @TimeoutSeconds, @MaxRetries,
                        @IsTokenEncrypted, @TokenKeyVersion, @TokenLastUpdatedAt, @TokenMaskedPreview, @RawOrLabel
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);";

                return db.Database.SqlQuery<int>(sql, BuildApiParameters(record, hasExportMode)).FirstOrDefault();
            }
        }

        public void UpdateApi(ApiStoredRecordDto record)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                bool hasExportMode = ColumnExists(db, "BVTL_API", "ExportMode");
                string sql = @"
                    UPDATE dbo.BVTL_API
                    SET
                        Api_Code               = @Api_Code,
                        maduan                 = @MaDuAn,
                        NameSyncdata           = @NameSyncdata,
                        HrefApi                = @HrefApi,
                        BaseServerUrl          = @BaseServerUrl,
                        TypeApi                = @TypeApi,
                        TokenApi               = @TokenApi,
                        TableNameSaveData      = @TableNameSaveData,
                        IsActive               = @IsActive,
                        ReportId               = @ReportId,
                        TimeReCall             = @TimeReCall,
                        FormNames              = @FormNames,
                        FilterLogic            = @FilterLogic,
                        ExportDataAccessGroups = @ExportDataAccessGroups,
                        TimeoutSeconds         = @TimeoutSeconds,
                        MaxRetries             = @MaxRetries,
                        IsTokenEncrypted       = @IsTokenEncrypted,
                        TokenKeyVersion        = @TokenKeyVersion,
                        TokenLastUpdatedAt     = @TokenLastUpdatedAt,
                        TokenMaskedPreview     = @TokenMaskedPreview,
                        RawOrLabel             = @RawOrLabel"
                    + (hasExportMode ? ",\r\n                        ExportMode             = @ExportMode" : string.Empty)
                    + "\r\n                    WHERE Api_Id = @Api_Id";

                var list = new List<object>(BuildApiParameters(record, hasExportMode))
                {
                    new SqlParameter("Api_Id", record.Api_Id)
                };
                db.Database.ExecuteSqlCommand(sql, list.ToArray());
            }
        }

        public void SetApiActive(int apiId, bool isActive)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                db.Database.ExecuteSqlCommand(
                    "UPDATE dbo.BVTL_API SET IsActive = @IsActive WHERE Api_Id = @ApiId",
                    new SqlParameter("IsActive", isActive),
                    new SqlParameter("ApiId", apiId));
            }
        }

        public int GetLatestDictVersion(string maDuAn, int apiId)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_DATA_DICTIONARY")) return 0;

                var max = db.Database.SqlQuery<int?>(
                    "SELECT MAX(DictVersion) FROM dbo.REDCAP_DATA_DICTIONARY WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId",
                    new SqlParameter("MaDuAn", maDuAn),
                    new SqlParameter("ApiId", apiId)).FirstOrDefault();

                return max ?? 0;
            }
        }

        public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId, int? dictVersion = null)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_DATA_DICTIONARY"))
                    return new List<RedcapDataDictionaryDto>();

                var targetVersion = dictVersion ?? GetLatestDictVersion(maDuAn, apiId);
                if (targetVersion <= 0)
                    return new List<RedcapDataDictionaryDto>();

                bool hasV21Cols = ColumnExists(db, "REDCAP_DATA_DICTIONARY", "Source");
                string sql = hasV21Cols
                    ? @"
                    SELECT Id, MaDuAn, Api_Id, DictVersion, FieldName, FormName, FieldType,
                           FieldLabel, ChoicesJson, ValidationType, TextMin, TextMax,
                           IsRequired, BranchingLogic, SyncedAt,
                           FieldOrder, SectionHeader, IsIdentifier, FieldAnnotation, Source
                    FROM dbo.REDCAP_DATA_DICTIONARY
                    WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId AND DictVersion = @DictVersion
                    ORDER BY ISNULL(FieldOrder, Id) ASC, Id ASC"
                    : @"
                    SELECT Id, MaDuAn, Api_Id, DictVersion, FieldName, FormName, FieldType,
                           FieldLabel, ChoicesJson, ValidationType, TextMin, TextMax,
                           IsRequired, BranchingLogic, SyncedAt
                    FROM dbo.REDCAP_DATA_DICTIONARY
                    WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId AND DictVersion = @DictVersion
                    ORDER BY Id ASC";

                return db.Database.SqlQuery<RedcapDataDictionaryDto>(
                    sql,
                    new SqlParameter("MaDuAn", maDuAn),
                    new SqlParameter("ApiId", apiId),
                    new SqlParameter("DictVersion", targetVersion)).ToList();
            }
        }

        public void SaveDataDictionaryVersion(string maDuAn, int apiId, int dictVersion, List<RedcapDataDictionaryDto> fields)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_DATA_DICTIONARY"))
                    throw new InvalidOperationException("Bảng REDCAP_DATA_DICTIONARY chưa tồn tại.");

                bool hasV21Cols = ColumnExists(db, "REDCAP_DATA_DICTIONARY", "Source");

                using (var tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        string insertSql = hasV21Cols
                            ? @"
                            INSERT INTO dbo.REDCAP_DATA_DICTIONARY (
                                MaDuAn, Api_Id, DictVersion, FieldName, FormName, FieldType,
                                FieldLabel, ChoicesJson, ValidationType, TextMin, TextMax,
                                IsRequired, BranchingLogic, SyncedAt,
                                FieldOrder, SectionHeader, IsIdentifier, FieldAnnotation, Source
                            ) VALUES (
                                @MaDuAn, @ApiId, @DictVersion, @FieldName, @FormName, @FieldType,
                                @FieldLabel, @ChoicesJson, @ValidationType, @TextMin, @TextMax,
                                @IsRequired, @BranchingLogic, @SyncedAt,
                                @FieldOrder, @SectionHeader, @IsIdentifier, @FieldAnnotation, @Source
                            )"
                            : @"
                            INSERT INTO dbo.REDCAP_DATA_DICTIONARY (
                                MaDuAn, Api_Id, DictVersion, FieldName, FormName, FieldType,
                                FieldLabel, ChoicesJson, ValidationType, TextMin, TextMax,
                                IsRequired, BranchingLogic, SyncedAt
                            ) VALUES (
                                @MaDuAn, @ApiId, @DictVersion, @FieldName, @FormName, @FieldType,
                                @FieldLabel, @ChoicesJson, @ValidationType, @TextMin, @TextMax,
                                @IsRequired, @BranchingLogic, @SyncedAt
                            )";

                        var now = DateTime.Now;
                        foreach (var f in fields ?? new List<RedcapDataDictionaryDto>())
                        {
                            var parameters = new List<object>
                            {
                                new SqlParameter("MaDuAn", maDuAn),
                                new SqlParameter("ApiId", apiId),
                                new SqlParameter("DictVersion", dictVersion),
                                new SqlParameter("FieldName", f.FieldName ?? string.Empty),
                                new SqlParameter("FormName", (object)f.FormName ?? DBNull.Value),
                                new SqlParameter("FieldType", (object)f.FieldType ?? DBNull.Value),
                                new SqlParameter("FieldLabel", (object)f.FieldLabel ?? DBNull.Value),
                                new SqlParameter("ChoicesJson", (object)f.ChoicesJson ?? DBNull.Value),
                                new SqlParameter("ValidationType", (object)f.ValidationType ?? DBNull.Value),
                                new SqlParameter("TextMin", (object)f.TextMin ?? DBNull.Value),
                                new SqlParameter("TextMax", (object)f.TextMax ?? DBNull.Value),
                                new SqlParameter("IsRequired", (object)f.IsRequired ?? DBNull.Value),
                                new SqlParameter("BranchingLogic", (object)f.BranchingLogic ?? DBNull.Value),
                                new SqlParameter("SyncedAt", f.SyncedAt ?? now)
                            };
                            if (hasV21Cols)
                            {
                                parameters.Add(new SqlParameter("FieldOrder", (object)f.FieldOrder ?? DBNull.Value));
                                parameters.Add(new SqlParameter("SectionHeader", (object)f.SectionHeader ?? DBNull.Value));
                                parameters.Add(new SqlParameter("IsIdentifier", (object)f.IsIdentifier ?? DBNull.Value));
                                parameters.Add(new SqlParameter("FieldAnnotation", (object)f.FieldAnnotation ?? DBNull.Value));
                                parameters.Add(new SqlParameter("Source", string.IsNullOrWhiteSpace(f.Source) ? "API" : f.Source.Trim()));
                            }
                            db.Database.ExecuteSqlCommand(insertSql, parameters.ToArray());
                        }

                        tx.Commit();
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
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
                log.Warn("ApiRegistryRepository.WriteAuditLog best-effort failed: " + ex.Message);
            }
        }

        public void UpdateApiSyncCursors(int apiId, DateTime? incrementalCursor, DateTime? lastFullSyncAt)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                bool hasIncrCursor = ColumnExists(db, "BVTL_API", "IncrementalCursor");
                bool hasLastFull = ColumnExists(db, "BVTL_API", "LastFullSyncAt");

                if (!hasIncrCursor && !hasLastFull) return;

                var setClauses = new List<string>();
                var parms = new List<object>();

                if (hasIncrCursor && incrementalCursor.HasValue)
                {
                    setClauses.Add("IncrementalCursor = @IncrementalCursor");
                    parms.Add(new SqlParameter("IncrementalCursor", incrementalCursor.Value));
                }
                if (hasLastFull && lastFullSyncAt.HasValue)
                {
                    setClauses.Add("LastFullSyncAt = @LastFullSyncAt");
                    parms.Add(new SqlParameter("LastFullSyncAt", lastFullSyncAt.Value));
                }

                if (!setClauses.Any()) return;

                parms.Add(new SqlParameter("ApiId", apiId));
                db.Database.ExecuteSqlCommand(
                    "UPDATE dbo.BVTL_API SET " + string.Join(", ", setClauses) + " WHERE Api_Id = @ApiId",
                    parms.ToArray());
            }
        }

        private static object[] BuildApiParameters(ApiStoredRecordDto record, bool includeExportMode = true)
        {
            var list = new List<object>
            {
                new SqlParameter("Api_Code", record.Api_Code ?? string.Empty),
                new SqlParameter("MaDuAn", (object)record.MaDuAn ?? DBNull.Value),
                new SqlParameter("NameSyncdata", (object)record.NameSyncdata ?? DBNull.Value),
                new SqlParameter("HrefApi", (object)record.HrefApi ?? DBNull.Value),
                new SqlParameter("BaseServerUrl", (object)record.BaseServerUrl ?? DBNull.Value),
                new SqlParameter("TypeApi", string.IsNullOrWhiteSpace(record.TypeApi) ? "json" : record.TypeApi.Trim()),
                new SqlParameter("TokenApi", record.TokenApi ?? string.Empty),
                new SqlParameter("TableNameSaveData", (object)record.TableNameSaveData ?? DBNull.Value),
                new SqlParameter("IsActive", record.IsActive),
                new SqlParameter("ReportId", (object)record.ReportId ?? DBNull.Value),
                new SqlParameter("TimeReCall", (object)record.TimeReCall ?? DBNull.Value),
                new SqlParameter("FormNames", (object)record.FormNames ?? DBNull.Value),
                new SqlParameter("FilterLogic", (object)record.FilterLogic ?? DBNull.Value),
                new SqlParameter("ExportDataAccessGroups", record.ExportDataAccessGroups),
                new SqlParameter("TimeoutSeconds", record.TimeoutSeconds),
                new SqlParameter("MaxRetries", record.MaxRetries),
                new SqlParameter("IsTokenEncrypted", record.IsTokenEncrypted),
                new SqlParameter("TokenKeyVersion", (object)record.TokenKeyVersion ?? DBNull.Value),
                new SqlParameter("TokenLastUpdatedAt", (object)record.TokenLastUpdatedAt ?? DBNull.Value),
                new SqlParameter("TokenMaskedPreview", (object)record.TokenMaskedPreview ?? DBNull.Value),
                new SqlParameter("RawOrLabel", (object)record.RawOrLabel ?? DBNull.Value)
            };
            if (includeExportMode)
                list.Add(new SqlParameter("ExportMode", (object)record.ExportMode ?? "RECORD"));
            return list.ToArray();
        }
    }
}
