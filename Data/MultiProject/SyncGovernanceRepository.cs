using Data.InterfaceDA.MultiProject;
using log4net;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity.Core.EntityClient;
using System.Data.SqlClient;
using System.Configuration;
using System.Linq;

namespace Data.MultiProject
{
    public class SyncGovernanceRepository : ISyncGovernanceRepository
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(SyncGovernanceRepository));

        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var objectId = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@TableName, 'U')", new SqlParameter("TableName", "dbo." + tableName))
                .FirstOrDefault();
            return objectId != null;
        }

        private static string GetConnectionString()
        {
            var efConn = ConfigurationManager.ConnectionStrings["BVTL_REPORTINGEntities"]?.ConnectionString;
            if (!string.IsNullOrEmpty(efConn))
            {
                try
                {
                    var builder = new EntityConnectionStringBuilder(efConn);
                    if (!string.IsNullOrEmpty(builder.ProviderConnectionString))
                        return builder.ProviderConnectionString;
                }
                catch { }
            }
            return null;
        }

        public string GetSetting(string key)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_SYS_SETTING")) return null;
                return db.Database
                    .SqlQuery<string>(
                        "SELECT TOP 1 SettingValue FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = @Key",
                        new SqlParameter("Key", key))
                    .FirstOrDefault();
            }
        }

        public void UpsertSetting(string key, string value, string updatedBy)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_SYS_SETTING")) return;
                db.Database.ExecuteSqlCommand(@"
                    IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = @Key)
                        UPDATE dbo.BVTL_SYS_SETTING SET SettingValue = @Value, UpdatedBy = @UpdatedBy, UpdatedDate = GETDATE() WHERE SettingKey = @Key
                    ELSE
                        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, UpdatedBy, UpdatedDate) VALUES (@Key, @Value, @UpdatedBy, GETDATE())",
                    new SqlParameter("Key", key),
                    new SqlParameter("Value", value),
                    new SqlParameter("UpdatedBy", (object)updatedBy ?? DBNull.Value));
            }
        }

        public IAppLockHandle TryAcquireAppLock(string resource, int timeoutMs = 0)
        {
            var connStr = GetConnectionString();
            if (string.IsNullOrEmpty(connStr))
                return new AppLockHandle(null, false);

            SqlConnection conn = null;
            try
            {
                conn = new SqlConnection(connStr);
                conn.Open();

                using (var cmd = new SqlCommand("sp_getapplock", conn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Resource", resource);
                    cmd.Parameters.AddWithValue("@LockMode", "Exclusive");
                    cmd.Parameters.AddWithValue("@LockOwner", "Session");
                    cmd.Parameters.AddWithValue("@LockTimeout", timeoutMs);

                    var returnParam = cmd.Parameters.Add("@ReturnValue", SqlDbType.Int);
                    returnParam.Direction = ParameterDirection.ReturnValue;

                    cmd.ExecuteNonQuery();
                    int returnValue = (int)returnParam.Value;

                    if (returnValue >= 0)
                    {
                        return new AppLockHandle(conn, true, resource);
                    }
                    else
                    {
                        conn.Close();
                        conn.Dispose();
                        return new AppLockHandle(null, false);
                    }
                }
            }
            catch (Exception ex)
            {
                log.Warn($"[SyncGovernanceRepository.TryAcquireAppLock] Lỗi khi lấy applock '{resource}': {ex.Message}");
                try { conn?.Dispose(); } catch { }
                return new AppLockHandle(null, false);
            }
        }

        public void InsertSyncLog(SyncLogEntry entry)
        {
            try
            {
                using (var db = new BVTL_REPORTINGEntities())
                {
                    if (!TableExists(db, "BVTL_API_SYNC_LOG")) return;
                    string triggerType = entry.IsManual ? "Manual" : "Scheduled";
                    DateTime? endedAt = entry.DurationMs.HasValue
                        ? (DateTime?)entry.StartedAt.AddMilliseconds(entry.DurationMs.Value)
                        : null;

                    var cols = "Api_Code, Api_Id, MaDuAn, TriggerType, StartedAt, EndedAt, Status, MessageRedacted";
                    var vals = "@ApiCode, @ApiId, @MaDuAn, @TriggerType, @StartedAt, @EndedAt, @Status, @MessageRedacted";
                    var parms = new List<SqlParameter>
                    {
                        new SqlParameter("ApiCode", (object)entry.ApiCode ?? DBNull.Value),
                        new SqlParameter("ApiId", (object)entry.ApiId ?? DBNull.Value),
                        new SqlParameter("MaDuAn", (object)entry.MaDuAn ?? DBNull.Value),
                        new SqlParameter("TriggerType", triggerType),
                        new SqlParameter("StartedAt", entry.StartedAt),
                        new SqlParameter("EndedAt", (object)endedAt ?? DBNull.Value),
                        new SqlParameter("Status", (object)entry.Status ?? DBNull.Value),
                        new SqlParameter("MessageRedacted", (object)entry.Message ?? DBNull.Value)
                    };

                    // DAS-18: optional v2.1 metric columns guarded with COL_LENGTH
                    Func<string, bool> hasCol = col => db.Database
                        .SqlQuery<int?>("SELECT CAST(COL_LENGTH('dbo.BVTL_API_SYNC_LOG', @Col) AS INT)", new SqlParameter("Col", col))
                        .FirstOrDefault().HasValue;

                    Action<string, object> addOpt = (col, val) =>
                    {
                        if (hasCol(col))
                        {
                            cols += ", " + col;
                            vals += ", @" + col;
                            parms.Add(new SqlParameter(col, val ?? DBNull.Value));
                        }
                    };

                    addOpt("RecordsFetched", entry.RecordsFetched);
                    addOpt("RecordsInserted", entry.RecordsInserted);
                    addOpt("RecordsUpdated", entry.RecordsUpdated);
                    addOpt("DqWarnings", entry.DqWarnings);
                    addOpt("DqErrors", entry.DqErrors);
                    addOpt("SyncMode", entry.SyncMode);
                    addOpt("BatchCount", entry.BatchCount);
                    addOpt("RecordsSkipped", entry.RecordsSkipped);
                    addOpt("RecordsMarkedDeleted", entry.RecordsMarkedDeleted);
                    addOpt("DurationMs", entry.DurationMs);

                    db.Database.ExecuteSqlCommand(
                        string.Format("INSERT INTO dbo.BVTL_API_SYNC_LOG ({0}) VALUES ({1})", cols, vals),
                        parms.Cast<object>().ToArray());
                }
            }
            catch (Exception ex)
            {
                log.Warn($"[SyncGovernanceRepository.InsertSyncLog] Lỗi ghi log: {ex.Message}");
            }
        }

        public List<NotifyConfigRow> GetNotifyConfigs(string maDuAn, string channel)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_NOTIFY_CFG")) return new List<NotifyConfigRow>();
                return db.Database.SqlQuery<NotifyConfigRow>(@"
                    SELECT Id, MaDuAn, Channel, TargetRef, CAST(IsEnabled AS BIT) AS IsEnabled,
                           ISNULL(CooldownMinutes, 0) AS CooldownMinutes, LastSentAt
                    FROM dbo.BVTL_DU_AN_NOTIFY_CFG
                    WHERE MaDuAn = @MaDuAn AND Channel = @Channel AND IsEnabled = 1",
                    new SqlParameter("MaDuAn", (object)maDuAn ?? DBNull.Value),
                    new SqlParameter("Channel", (object)channel ?? DBNull.Value))
                    .ToList();
            }
        }

        public void UpdateNotifyLastSent(IEnumerable<int> ids, DateTime now)
        {
            var idList = ids == null ? new List<int>() : new List<int>(ids);
            if (idList.Count == 0) return;
            try
            {
                using (var db = new BVTL_REPORTINGEntities())
                {
                    if (!TableExists(db, "BVTL_DU_AN_NOTIFY_CFG")) return;
                    string inClause = string.Join(",", idList);
                    db.Database.ExecuteSqlCommand(
                        $"UPDATE dbo.BVTL_DU_AN_NOTIFY_CFG SET LastSentAt = @Now WHERE Id IN ({inClause})",
                        new SqlParameter("Now", now));
                }
            }
            catch (Exception ex)
            {
                log.Warn($"[SyncGovernanceRepository.UpdateNotifyLastSent] {ex.Message}");
            }
        }

        public List<DuAnNotifyCfgDto> GetAllNotifyConfigs(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<DuAnNotifyCfgDto>();
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_NOTIFY_CFG")) return new List<DuAnNotifyCfgDto>();
                return db.Database.SqlQuery<DuAnNotifyCfgDto>(@"
                    SELECT Id, MaDuAn, Channel, TargetRef, SecretRefKey,
                           CAST(ISNULL(IsEnabled, 1) AS BIT) AS IsEnabled,
                           CooldownMinutes, LastSentAt
                    FROM dbo.BVTL_DU_AN_NOTIFY_CFG
                    WHERE MaDuAn = @MaDuAn
                    ORDER BY Id DESC",
                    new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public void UpsertNotifyConfig(DuAnNotifyCfgDto cfg)
        {
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.MaDuAn) || string.IsNullOrWhiteSpace(cfg.TargetRef))
                return;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_NOTIFY_CFG")) return;
                if (cfg.Id > 0)
                {
                    db.Database.ExecuteSqlCommand(@"
                        UPDATE dbo.BVTL_DU_AN_NOTIFY_CFG
                        SET Channel = @Channel, TargetRef = @TargetRef, SecretRefKey = @SecretRefKey,
                            IsEnabled = @IsEnabled, CooldownMinutes = @CooldownMinutes
                        WHERE Id = @Id",
                        new SqlParameter("Channel", string.IsNullOrWhiteSpace(cfg.Channel) ? "TELEGRAM" : cfg.Channel.Trim()),
                        new SqlParameter("TargetRef", cfg.TargetRef.Trim()),
                        new SqlParameter("SecretRefKey", (object)cfg.SecretRefKey ?? DBNull.Value),
                        new SqlParameter("IsEnabled", cfg.IsEnabled),
                        new SqlParameter("CooldownMinutes", cfg.CooldownMinutes.HasValue ? (object)cfg.CooldownMinutes.Value : DBNull.Value),
                        new SqlParameter("Id", cfg.Id));
                }
                else
                {
                    db.Database.ExecuteSqlCommand(@"
                        INSERT INTO dbo.BVTL_DU_AN_NOTIFY_CFG
                            (MaDuAn, Channel, TargetRef, SecretRefKey, IsEnabled, CooldownMinutes)
                        VALUES
                            (@MaDuAn, @Channel, @TargetRef, @SecretRefKey, @IsEnabled, @CooldownMinutes)",
                        new SqlParameter("MaDuAn", cfg.MaDuAn.Trim()),
                        new SqlParameter("Channel", string.IsNullOrWhiteSpace(cfg.Channel) ? "TELEGRAM" : cfg.Channel.Trim()),
                        new SqlParameter("TargetRef", cfg.TargetRef.Trim()),
                        new SqlParameter("SecretRefKey", (object)cfg.SecretRefKey ?? DBNull.Value),
                        new SqlParameter("IsEnabled", cfg.IsEnabled),
                        new SqlParameter("CooldownMinutes", cfg.CooldownMinutes.HasValue ? (object)cfg.CooldownMinutes.Value : DBNull.Value));
                }
            }
        }

        public bool DeleteNotifyConfig(int id)
        {
            if (id <= 0) return false;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_DU_AN_NOTIFY_CFG")) return false;
                return db.Database.ExecuteSqlCommand("DELETE FROM dbo.BVTL_DU_AN_NOTIFY_CFG WHERE Id = @Id",
                    new SqlParameter("Id", id)) > 0;
            }
        }

        private class AppLockHandle : IAppLockHandle
        {
            private readonly SqlConnection _conn;
            private readonly string _resource;
            private bool _disposed;

            public bool Acquired { get; }

            public AppLockHandle(SqlConnection conn, bool acquired, string resource = null)
            {
                _conn = conn;
                Acquired = acquired;
                _resource = resource;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_conn != null && _conn.State == ConnectionState.Open)
                {
                    try
                    {
                        using (var cmd = new SqlCommand("sp_releaseapplock", _conn))
                        {
                            cmd.CommandType = CommandType.StoredProcedure;
                            cmd.Parameters.AddWithValue("@Resource", _resource ?? "");
                            cmd.Parameters.AddWithValue("@LockOwner", "Session");
                            cmd.ExecuteNonQuery();
                        }
                    }
                    catch (Exception ex)
                    {
                        LogManager.GetLogger(typeof(AppLockHandle)).Warn($"sp_releaseapplock failed: {ex.Message}");
                    }
                    finally
                    {
                        try { _conn.Close(); } catch { }
                        _conn.Dispose();
                    }
                }
            }
        }
    }
}
