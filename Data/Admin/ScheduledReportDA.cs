using Data.InterfaceDA.Admin;
using log4net;
using Model.ModelExtend.Report;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;

namespace Data.Admin
{
    public class ScheduledReportDA : IScheduledReportDA
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private readonly string _connectionString = GetEffectiveConnectionString();

        private static string GetEffectiveConnectionString()
        {
            var connStr = ConfigurationManager.AppSettings["ConnectionString"];
            if (!string.IsNullOrEmpty(connStr)) return connStr;

            var efConn = ConfigurationManager.ConnectionStrings["BVTL_REPORTINGEntities"]?.ConnectionString;
            if (!string.IsNullOrEmpty(efConn))
            {
                try
                {
                    var efBuilder = new System.Data.Entity.Core.EntityClient.EntityConnectionStringBuilder(efConn);
                    if (!string.IsNullOrEmpty(efBuilder.ProviderConnectionString))
                        return efBuilder.ProviderConnectionString;
                }
                catch { }
            }
            return "Data Source=103.77.167.206;Persist Security Info=True;Initial Catalog=BVTL_REPORTING_DEV;User ID=sa;Password=GLy74MwZ;";
        }

        public long AddExportLog(ExportedReportLogModel model)
        {
            try
            {
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();
                    const string sql = @"
                    INSERT INTO [dbo].[BVTL_EXPORTED_REPORT_LOG]
                    (
                        [ReportType], [ReportName], [PeriodType], [PeriodValue], [Year], [Month],
                        [MaDuAn], [CityCode], [MaNhom], [FileName], [FilePath], [FileSizeKb],
                        [TotalRecords], [Status], [ErrorMessage], [ExecutionTimeMs], [TelegramSent],
                        [TriggerType], [CreatedBy], [CreatedDate], [FileFormat]
                    )
                    VALUES
                    (
                        @ReportType, @ReportName, @PeriodType, @PeriodValue, @Year, @Month,
                        @MaDuAn, @CityCode, @MaNhom, @FileName, @FilePath, @FileSizeKb,
                        @TotalRecords, @Status, @ErrorMessage, @ExecutionTimeMs, @TelegramSent,
                        @TriggerType, @CreatedBy, @CreatedDate, @FileFormat
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS BIGINT);";

                    using (var cmd = new SqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@ReportType", (object)model.ReportType ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@ReportName", (object)model.ReportName ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@PeriodType", (object)model.PeriodType ?? "Month");
                        cmd.Parameters.AddWithValue("@PeriodValue", (object)model.PeriodValue ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@Year", model.Year);
                        cmd.Parameters.AddWithValue("@Month", (object)model.Month ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@MaDuAn", (object)model.MaDuAn ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@CityCode", (object)model.CityCode ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@MaNhom", (object)model.MaNhom ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@FileName", (object)model.FileName ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@FilePath", (object)model.FilePath ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@FileSizeKb", model.FileSizeKb);
                        cmd.Parameters.AddWithValue("@TotalRecords", model.TotalRecords);
                        cmd.Parameters.AddWithValue("@Status", (object)model.Status ?? "Success");
                        cmd.Parameters.AddWithValue("@ErrorMessage", (object)model.ErrorMessage ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@ExecutionTimeMs", model.ExecutionTimeMs);
                        cmd.Parameters.AddWithValue("@TelegramSent", model.TelegramSent);
                        cmd.Parameters.AddWithValue("@TriggerType", (object)model.TriggerType ?? "AutoSchedule");
                        cmd.Parameters.AddWithValue("@CreatedBy", (object)model.CreatedBy ?? "QuartzScheduler");
                        cmd.Parameters.AddWithValue("@CreatedDate", model.CreatedDate == DateTime.MinValue ? DateTime.Now : model.CreatedDate);
                        string fFormat = !string.IsNullOrEmpty(model.FileFormat) ? model.FileFormat.ToUpperInvariant() : model.Format;
                        cmd.Parameters.AddWithValue("@FileFormat", (object)fFormat ?? "EXCEL");

                        var id = Convert.ToInt64(cmd.ExecuteScalar());
                        model.Id = id;
                        return id;
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("Lỗi AddExportLog: " + ex.Message, ex);
                return 0;
            }
        }

        public long SaveOrUpdateExportLog(ExportedReportLogModel model)
        {
            try
            {
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();

                    string reqFormat = !string.IsNullOrEmpty(model.FileFormat) ? model.FileFormat.ToUpperInvariant() : model.Format;

                    // Tìm các bản ghi cũ cùng kỳ & cùng loại báo cáo & bộ lọc & CÙNG ĐỊNH DẠNG (Excel hoặc PDF)
                    const string findSql = @"
                    SELECT [Id], [FilePath], [FileName]
                    FROM [dbo].[BVTL_EXPORTED_REPORT_LOG]
                    WHERE [ReportType] = @ReportType
                      AND [Year] = @Year
                      AND ISNULL([Month], 0) = ISNULL(@Month, 0)
                      AND ISNULL([PeriodType], 'Month') = ISNULL(@PeriodType, 'Month')
                      AND ISNULL([MaDuAn], '') = ISNULL(@MaDuAn, '')
                      AND ISNULL([CityCode], '') = ISNULL(@CityCode, '')
                      AND ISNULL([MaNhom], '') = ISNULL(@MaNhom, '')
                      AND (
                          (@ReqFormat = 'PDF' AND (ISNULL([FileFormat], '') = 'PDF' OR [FileName] LIKE '%_PDF.zip' OR [FileName] LIKE '%.pdf'))
                          OR
                          (@ReqFormat <> 'PDF' AND (ISNULL([FileFormat], 'EXCEL') <> 'PDF' AND [FileName] NOT LIKE '%_PDF.zip' AND [FileName] NOT LIKE '%.pdf'))
                      )
                    ORDER BY [Id] DESC;";

                    var existingLogs = new List<Tuple<long, string, string>>();
                    using (var findCmd = new SqlCommand(findSql, conn))
                    {
                        findCmd.Parameters.AddWithValue("@ReportType", (object)model.ReportType ?? DBNull.Value);
                        findCmd.Parameters.AddWithValue("@Year", model.Year);
                        findCmd.Parameters.AddWithValue("@Month", (object)model.Month ?? DBNull.Value);
                        findCmd.Parameters.AddWithValue("@PeriodType", (object)model.PeriodType ?? "Month");
                        findCmd.Parameters.AddWithValue("@MaDuAn", (object)model.MaDuAn ?? DBNull.Value);
                        findCmd.Parameters.AddWithValue("@CityCode", (object)model.CityCode ?? DBNull.Value);
                        findCmd.Parameters.AddWithValue("@MaNhom", (object)model.MaNhom ?? DBNull.Value);
                        findCmd.Parameters.AddWithValue("@ReqFormat", reqFormat);

                        using (var r = findCmd.ExecuteReader())
                        {
                            while (r.Read())
                            {
                                existingLogs.Add(Tuple.Create(
                                    r.GetInt64(0),
                                    r.IsDBNull(1) ? null : r.GetString(1),
                                    r.IsDBNull(2) ? null : r.GetString(2)
                                ));
                            }
                        }
                    }

                    if (existingLogs.Count > 0)
                    {
                        var mainRecord = existingLogs[0];
                        long targetId = mainRecord.Item1;
                        string oldFilePath = mainRecord.Item2;

                        // Nếu có file vật lý cũ khác với file mới, xóa file cũ
                        if (!string.IsNullOrEmpty(oldFilePath) &&
                            !string.Equals(oldFilePath, model.FilePath, StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                if (System.IO.File.Exists(oldFilePath))
                                {
                                    System.IO.File.Delete(oldFilePath);
                                    log.Info($"Đã xóa file báo cáo cũ: {oldFilePath}");
                                }
                            }
                            catch (Exception exFile)
                            {
                                log.Warn($"Không thể xóa file cũ {oldFilePath}: {exFile.Message}");
                            }
                        }

                        // Xóa các bản ghi trùng thừa (nếu có từ trước) và file vật lý của chúng
                        for (int i = 1; i < existingLogs.Count; i++)
                        {
                            var dup = existingLogs[i];
                            try
                            {
                                if (!string.IsNullOrEmpty(dup.Item2) &&
                                    !string.Equals(dup.Item2, model.FilePath, StringComparison.OrdinalIgnoreCase) &&
                                    System.IO.File.Exists(dup.Item2))
                                {
                                    System.IO.File.Delete(dup.Item2);
                                }
                            }
                            catch { }

                            using (var delCmd = new SqlCommand("DELETE FROM [dbo].[BVTL_EXPORTED_REPORT_LOG] WHERE Id = @Id", conn))
                            {
                                delCmd.Parameters.AddWithValue("@Id", dup.Item1);
                                delCmd.ExecuteNonQuery();
                            }
                        }

                        // UPDATE bản ghi chính thành dữ liệu mới nhất
                        const string updateSql = @"
                        UPDATE [dbo].[BVTL_EXPORTED_REPORT_LOG]
                        SET [ReportName] = @ReportName,
                            [PeriodType] = @PeriodType,
                            [PeriodValue] = @PeriodValue,
                            [FileName] = @FileName,
                            [FilePath] = @FilePath,
                            [FileSizeKb] = @FileSizeKb,
                            [TotalRecords] = @TotalRecords,
                            [Status] = @Status,
                            [ErrorMessage] = @ErrorMessage,
                            [ExecutionTimeMs] = @ExecutionTimeMs,
                            [TelegramSent] = @TelegramSent,
                            [TriggerType] = @TriggerType,
                            [CreatedBy] = @CreatedBy,
                            [CreatedDate] = @CreatedDate,
                            [FileFormat] = @FileFormat
                        WHERE [Id] = @Id;";

                        using (var upCmd = new SqlCommand(updateSql, conn))
                        {
                            upCmd.Parameters.AddWithValue("@Id", targetId);
                            upCmd.Parameters.AddWithValue("@ReportName", (object)model.ReportName ?? DBNull.Value);
                            upCmd.Parameters.AddWithValue("@PeriodType", (object)model.PeriodType ?? "Month");
                            upCmd.Parameters.AddWithValue("@PeriodValue", (object)model.PeriodValue ?? DBNull.Value);
                            upCmd.Parameters.AddWithValue("@FileName", (object)model.FileName ?? DBNull.Value);
                            upCmd.Parameters.AddWithValue("@FilePath", (object)model.FilePath ?? DBNull.Value);
                            upCmd.Parameters.AddWithValue("@FileSizeKb", model.FileSizeKb);
                            upCmd.Parameters.AddWithValue("@TotalRecords", model.TotalRecords);
                            upCmd.Parameters.AddWithValue("@Status", (object)model.Status ?? "Success");
                            upCmd.Parameters.AddWithValue("@ErrorMessage", (object)model.ErrorMessage ?? DBNull.Value);
                            upCmd.Parameters.AddWithValue("@ExecutionTimeMs", model.ExecutionTimeMs);
                            upCmd.Parameters.AddWithValue("@TelegramSent", model.TelegramSent);
                            upCmd.Parameters.AddWithValue("@TriggerType", (object)model.TriggerType ?? "AutoSchedule");
                            upCmd.Parameters.AddWithValue("@CreatedBy", (object)model.CreatedBy ?? "QuartzScheduler");
                            upCmd.Parameters.AddWithValue("@CreatedDate", model.CreatedDate == DateTime.MinValue ? DateTime.Now : model.CreatedDate);
                            upCmd.Parameters.AddWithValue("@FileFormat", reqFormat);

                            upCmd.ExecuteNonQuery();
                        }

                        model.Id = targetId;
                        return targetId;
                    }
                    else
                    {
                        return AddExportLog(model);
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("Lỗi SaveOrUpdateExportLog: " + ex.Message, ex);
                return 0;
            }
        }

        public bool DeleteExportLog(long id, out string filePath)
        {
            filePath = null;
            try
            {
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();

                    const string selectSql = "SELECT [FilePath] FROM [dbo].[BVTL_EXPORTED_REPORT_LOG] WHERE Id = @Id;";
                    using (var selCmd = new SqlCommand(selectSql, conn))
                    {
                        selCmd.Parameters.AddWithValue("@Id", id);
                        var obj = selCmd.ExecuteScalar();
                        if (obj != null && obj != DBNull.Value)
                        {
                            filePath = obj.ToString();
                        }
                    }

                    const string delSql = "DELETE FROM [dbo].[BVTL_EXPORTED_REPORT_LOG] WHERE Id = @Id;";
                    using (var delCmd = new SqlCommand(delSql, conn))
                    {
                        delCmd.Parameters.AddWithValue("@Id", id);
                        int affected = delCmd.ExecuteNonQuery();
                        return affected > 0;
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("Lỗi DeleteExportLog: " + ex.Message, ex);
                return false;
            }
        }

        public List<ExportedReportLogModel> GetExportLogs(string reportType, int? year, int? month, int pageIndex, int pageSize, out int totalRows, string periodType = null, string format = null, string maDuAn = null)
        {
            var list = new List<ExportedReportLogModel>();
            totalRows = 0;

            try
            {
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();

                    string countSql = "SELECT COUNT(*) FROM [BVTL_EXPORTED_REPORT_LOG] WHERE (TriggerType IS NULL OR TriggerType <> 'UnitTest')";
                    string dataSql = "SELECT * FROM [BVTL_EXPORTED_REPORT_LOG] WHERE (TriggerType IS NULL OR TriggerType <> 'UnitTest')";

                    string filter = "";
                    var parameters = new List<SqlParameter>();

                    if (!string.IsNullOrEmpty(reportType))
                    {
                        filter += " AND ReportType = @ReportType";
                        parameters.Add(new SqlParameter("@ReportType", reportType));
                    }
                    if (!string.IsNullOrWhiteSpace(maDuAn))
                    {
                        filter += " AND MaDuAn = @MaDuAn";
                        parameters.Add(new SqlParameter("@MaDuAn", maDuAn.Trim()));
                    }
                    if (!string.IsNullOrEmpty(periodType))
                    {
                        filter += " AND PeriodType = @PeriodType";
                        parameters.Add(new SqlParameter("@PeriodType", periodType));
                    }
                    if (year.HasValue && year.Value > 0)
                    {
                        filter += " AND [Year] = @Year";
                        parameters.Add(new SqlParameter("@Year", year.Value));
                    }
                    if (month.HasValue && month.Value > 0)
                    {
                        filter += " AND [Month] = @Month";
                        parameters.Add(new SqlParameter("@Month", month.Value));
                    }
                    if (!string.IsNullOrEmpty(format))
                    {
                        string fmtUpper = format.ToUpperInvariant();
                        if (fmtUpper == "PDF")
                        {
                            filter += " AND ((FileFormat = 'PDF') OR [FileName] LIKE '%_PDF.zip' OR [FileName] LIKE '%.pdf')";
                        }
                        else if (fmtUpper == "EXCEL")
                        {
                            filter += " AND ((FileFormat = 'EXCEL' OR FileFormat IS NULL) AND [FileName] NOT LIKE '%_PDF.zip' AND [FileName] NOT LIKE '%.pdf')";
                        }
                    }

                    countSql += filter;
                    using (var cmdCount = new SqlCommand(countSql, conn))
                    {
                        foreach (var p in parameters) cmdCount.Parameters.Add(new SqlParameter(p.ParameterName, p.Value));
                        totalRows = Convert.ToInt32(cmdCount.ExecuteScalar());
                    }

                    dataSql += filter + " ORDER BY Id DESC OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";
                    using (var cmdData = new SqlCommand(dataSql, conn))
                    {
                        foreach (var p in parameters) cmdData.Parameters.Add(new SqlParameter(p.ParameterName, p.Value));
                        cmdData.Parameters.AddWithValue("@Offset", (pageIndex - 1) * pageSize);
                        cmdData.Parameters.AddWithValue("@PageSize", pageSize);

                        using (var reader = cmdData.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                list.Add(new ExportedReportLogModel
                                {
                                    Id = reader.GetInt64(reader.GetOrdinal("Id")),
                                    ReportType = reader["ReportType"]?.ToString(),
                                    ReportName = reader["ReportName"]?.ToString(),
                                    PeriodType = reader["PeriodType"]?.ToString(),
                                    PeriodValue = reader["PeriodValue"]?.ToString(),
                                    Year = reader.GetInt32(reader.GetOrdinal("Year")),
                                    Month = reader["Month"] != DBNull.Value ? (int?)Convert.ToInt32(reader["Month"]) : null,
                                    MaDuAn = reader["MaDuAn"]?.ToString(),
                                    CityCode = reader["CityCode"]?.ToString(),
                                    MaNhom = reader["MaNhom"]?.ToString(),
                                    FileName = reader["FileName"]?.ToString(),
                                    FilePath = reader["FilePath"]?.ToString(),
                                    FileSizeKb = Convert.ToInt64(reader["FileSizeKb"]),
                                    TotalRecords = Convert.ToInt32(reader["TotalRecords"]),
                                    Status = reader["Status"]?.ToString(),
                                    ErrorMessage = reader["ErrorMessage"]?.ToString(),
                                    ExecutionTimeMs = Convert.ToInt32(reader["ExecutionTimeMs"]),
                                    TelegramSent = Convert.ToBoolean(reader["TelegramSent"]),
                                    TriggerType = reader["TriggerType"]?.ToString(),
                                    CreatedBy = reader["CreatedBy"]?.ToString(),
                                    CreatedDate = reader.GetDateTime(reader.GetOrdinal("CreatedDate")),
                                    FileFormat = HasColumn(reader, "FileFormat") && reader["FileFormat"] != DBNull.Value ? reader["FileFormat"].ToString() : null
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("Lỗi GetExportLogs: " + ex.Message, ex);
            }

            return list;
        }

        public ExportedReportLogModel GetById(long id)
        {
            try
            {
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();
                    const string sql = "SELECT * FROM [BVTL_EXPORTED_REPORT_LOG] WHERE Id = @Id";
                    using (var cmd = new SqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@Id", id);
                        using (var reader = cmd.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                return new ExportedReportLogModel
                                {
                                    Id = reader.GetInt64(reader.GetOrdinal("Id")),
                                    ReportType = reader["ReportType"]?.ToString(),
                                    ReportName = reader["ReportName"]?.ToString(),
                                    PeriodType = reader["PeriodType"]?.ToString(),
                                    PeriodValue = reader["PeriodValue"]?.ToString(),
                                    Year = reader.GetInt32(reader.GetOrdinal("Year")),
                                    Month = reader["Month"] != DBNull.Value ? (int?)Convert.ToInt32(reader["Month"]) : null,
                                    MaDuAn = reader["MaDuAn"]?.ToString(),
                                    CityCode = reader["CityCode"]?.ToString(),
                                    MaNhom = reader["MaNhom"]?.ToString(),
                                    FileName = reader["FileName"]?.ToString(),
                                    FilePath = reader["FilePath"]?.ToString(),
                                    FileSizeKb = Convert.ToInt64(reader["FileSizeKb"]),
                                    TotalRecords = Convert.ToInt32(reader["TotalRecords"]),
                                    Status = reader["Status"]?.ToString(),
                                    ErrorMessage = reader["ErrorMessage"]?.ToString(),
                                    ExecutionTimeMs = Convert.ToInt32(reader["ExecutionTimeMs"]),
                                    TelegramSent = Convert.ToBoolean(reader["TelegramSent"]),
                                    TriggerType = reader["TriggerType"]?.ToString(),
                                    CreatedBy = reader["CreatedBy"]?.ToString(),
                                    CreatedDate = reader.GetDateTime(reader.GetOrdinal("CreatedDate")),
                                    FileFormat = HasColumn(reader, "FileFormat") && reader["FileFormat"] != DBNull.Value ? reader["FileFormat"].ToString() : null
                                };
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("Lỗi GetById: " + ex.Message, ex);
            }
            return null;
        }

        public ScheduledReportSettingModel GetSettings()
        {
            var model = new ScheduledReportSettingModel();
            try
            {
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();
                    const string sql = "SELECT ParamCode, ParamValue FROM [BVTL_QT_THAM_SO] WHERE ParamCode IN ('NotifiBCT', 'NotifiBCT_Hour', 'AutoExportReport_Active', 'TelegramChatId')";
                    using (var cmd = new SqlCommand(sql, conn))
                    {
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                var code = reader["ParamCode"].ToString();
                                var val = reader["ParamValue"]?.ToString();

                                if (code == "NotifiBCT" && int.TryParse(val, out int day)) model.RunDay = day;
                                if (code == "NotifiBCT_Hour" && int.TryParse(val, out int hour)) model.RunHour = hour;
                                if (code == "AutoExportReport_Active") model.IsActive = (val == "1" || val?.ToLower() == "true");
                                if (code == "TelegramChatId" && !string.IsNullOrEmpty(val)) model.TelegramChatId = val;
                            }
                        }
                    }

                    // Query last run time and count
                    const string statSql = @"
                    SELECT 
                        MAX(CreatedDate) AS LastRun,
                        COUNT(*) AS TotalCount
                    FROM [BVTL_EXPORTED_REPORT_LOG] 
                    WHERE Status = 'Success';";

                    using (var cmdStat = new SqlCommand(statSql, conn))
                    {
                        using (var reader = cmdStat.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                if (reader["LastRun"] != DBNull.Value) model.LastRunTime = Convert.ToDateTime(reader["LastRun"]);
                                if (reader["TotalCount"] != DBNull.Value) model.TotalExportedFiles = Convert.ToInt32(reader["TotalCount"]);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("Lỗi GetSettings: " + ex.Message, ex);
            }

            // Calculate next run time (5th of next/current month at RunHour)
            var now = DateTime.Now;
            var targetRun = new DateTime(now.Year, now.Month, Math.Min(model.RunDay, DateTime.DaysInMonth(now.Year, now.Month)), model.RunHour, 0, 0);
            if (now > targetRun)
            {
                var nextMonth = now.AddMonths(1);
                model.NextRunTime = new DateTime(nextMonth.Year, nextMonth.Month, Math.Min(model.RunDay, DateTime.DaysInMonth(nextMonth.Year, nextMonth.Month)), model.RunHour, 0, 0);
            }
            else
            {
                model.NextRunTime = targetRun;
            }

            return model;
        }

        public bool UpdateSettings(int runDay, int runHour, bool isActive)
        {
            try
            {
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();
                    const string sql = @"
                    UPDATE [BVTL_QT_THAM_SO] SET [ParamValue] = @Day WHERE [ParamCode] = 'NotifiBCT';
                    UPDATE [BVTL_QT_THAM_SO] SET [ParamValue] = @Hour WHERE [ParamCode] = 'NotifiBCT_Hour';
                    UPDATE [BVTL_QT_THAM_SO] SET [ParamValue] = @Active WHERE [ParamCode] = 'AutoExportReport_Active';";

                    using (var cmd = new SqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@Day", runDay.ToString());
                        cmd.Parameters.AddWithValue("@Hour", runHour.ToString());
                        cmd.Parameters.AddWithValue("@Active", isActive ? "1" : "0");
                        cmd.ExecuteNonQuery();
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("Lỗi UpdateSettings: " + ex.Message, ex);
                return false;
            }
        }

        private static bool HasColumn(IDataRecord dr, string columnName)
        {
            for (int i = 0; i < dr.FieldCount; i++)
            {
                if (dr.GetName(i).Equals(columnName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public bool CheckDataAvailability(string reportType, int year, int month, string periodType = "Month")
        {
            try
            {
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();

                    DateTime fromDate;
                    DateTime toDate;

                    if (reportType == "BACSI_CD45")
                    {
                        // Báo cáo Bác sĩ: Kỳ tính theo tháng dương lịch (từ ngày 01 đến ngày cuối tháng)
                        if (periodType == "Quarter" || periodType == "Quy")
                        {
                            switch (month)
                            {
                                case 1:
                                    fromDate = new DateTime(year, 1, 1, 0, 0, 0);
                                    toDate = new DateTime(year, 3, 31, 23, 59, 59);
                                    break;
                                case 2:
                                    fromDate = new DateTime(year, 4, 1, 0, 0, 0);
                                    toDate = new DateTime(year, 6, 30, 23, 59, 59);
                                    break;
                                case 3:
                                    fromDate = new DateTime(year, 7, 1, 0, 0, 0);
                                    toDate = new DateTime(year, 9, 30, 23, 59, 59);
                                    break;
                                case 4:
                                default:
                                    fromDate = new DateTime(year, 10, 1, 0, 0, 0);
                                    toDate = new DateTime(year, 12, 31, 23, 59, 59);
                                    break;
                            }
                        }
                        else if (periodType == "Year" || periodType == "Nam" || periodType == "12Thang")
                        {
                            fromDate = new DateTime(year, 1, 1, 0, 0, 0);
                            toDate = new DateTime(year, 12, 31, 23, 59, 59);
                        }
                        else // Month: từ ngày 01 đến ngày cuối cùng của tháng
                        {
                            int daysInMonth = DateTime.DaysInMonth(year, month);
                            fromDate = new DateTime(year, month, 1, 0, 0, 0);
                            toDate = new DateTime(year, month, daysInMonth, 23, 59, 59);
                        }
                    }
                    else
                    {
                        // Các báo cáo khác (TCV, Hoạt động CD45): Chu kỳ 26 tháng trước đến 25 tháng này
                        if (periodType == "Quarter" || periodType == "Quy")
                        {
                            switch (month)
                            {
                                case 1:
                                    fromDate = new DateTime(year - 1, 12, 26, 0, 0, 0);
                                    toDate = new DateTime(year, 3, 25, 23, 59, 59);
                                    break;
                                case 2:
                                    fromDate = new DateTime(year, 3, 26, 0, 0, 0);
                                    toDate = new DateTime(year, 6, 25, 23, 59, 59);
                                    break;
                                case 3:
                                    fromDate = new DateTime(year, 6, 26, 0, 0, 0);
                                    toDate = new DateTime(year, 9, 25, 23, 59, 59);
                                    break;
                                case 4:
                                default:
                                    fromDate = new DateTime(year, 9, 26, 0, 0, 0);
                                    toDate = new DateTime(year, 12, 25, 23, 59, 59);
                                    break;
                            }
                        }
                        else if (periodType == "Year" || periodType == "Nam" || periodType == "12Thang")
                        {
                            fromDate = new DateTime(year - 1, 12, 26, 0, 0, 0);
                            toDate = new DateTime(year, 12, 25, 23, 59, 59);
                        }
                        else // Month (Tháng: từ 26 tháng trước đến 25 tháng này)
                        {
                            int prevMonth = month == 1 ? 12 : month - 1;
                            int prevYear = month == 1 ? year - 1 : year;
                            fromDate = new DateTime(prevYear, prevMonth, 26, 0, 0, 0);
                            toDate = new DateTime(year, month, 25, 23, 59, 59);
                        }
                    }

                    if (reportType == "TCV_CD45" || reportType == "HOATDONG_CD45")
                    {
                        // Kiểm tra dữ liệu qua SP_CD45_GetBaoCao
                        const string spSql = "EXEC SP_CD45_GetBaoCao @FromDate, @ToDate, NULL, NULL, NULL";
                        using (var cmdSp = new SqlCommand(spSql, conn))
                        {
                            cmdSp.Parameters.AddWithValue("@FromDate", fromDate);
                            cmdSp.Parameters.AddWithValue("@ToDate", toDate);
                            using (var r = cmdSp.ExecuteReader())
                            {
                                while (r.Read())
                                {
                                    var tong = r["Tong"] != DBNull.Value ? Convert.ToInt32(r["Tong"]) : 0;
                                    if (tong > 0) return true;
                                }
                            }
                        }
                        return false;
                    }
                    else if (reportType == "BACSI_CD45")
                    {
                        const string sqlBacSi = "SELECT TOP 1 1 FROM [CD45_CHAN_DOAN] WHERE COMPLETE_STATUS = '2' AND NGAY_KHAM >= @FromDate AND NGAY_KHAM <= @ToDate";
                        using (var cmdBs = new SqlCommand(sqlBacSi, conn))
                        {
                            cmdBs.Parameters.AddWithValue("@FromDate", fromDate);
                            cmdBs.Parameters.AddWithValue("@ToDate", toDate);
                            var val = cmdBs.ExecuteScalar();
                            return val != null;
                        }
                    }
                    else // TONGHOP_BVTL
                    {
                        const string sqlBvtl = @"
                        SELECT TOP 1 1 
                        FROM [BVTL_PHIEU_TU_VAN] 
                        WHERE CreatedDate >= @FromDate AND CreatedDate <= @ToDate";

                        using (var cmd = new SqlCommand(sqlBvtl, conn))
                        {
                            cmd.Parameters.AddWithValue("@FromDate", fromDate);
                            cmd.Parameters.AddWithValue("@ToDate", toDate);
                            var val = cmd.ExecuteScalar();
                            return val != null;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error($"Lỗi CheckDataAvailability ({reportType}, {month}/{year}, {periodType}): " + ex.Message);
                // Nếu lỗi query, trả về true để cho phép chạy thay vì chặn hoàn toàn
                return true;
            }
        }
    }
}
