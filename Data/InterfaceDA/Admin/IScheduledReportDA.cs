using Model.ModelExtend.Report;
using System.Collections.Generic;

namespace Data.InterfaceDA.Admin
{
    public interface IScheduledReportDA
    {
        long AddExportLog(ExportedReportLogModel model);
        long SaveOrUpdateExportLog(ExportedReportLogModel model);
        bool DeleteExportLog(long id, out string filePath);
        List<ExportedReportLogModel> GetExportLogs(string reportType, int? year, int? month, int pageIndex, int pageSize, out int totalRows, string periodType = null, string format = null, string maDuAn = null);
        ExportedReportLogModel GetById(long id);
        ScheduledReportSettingModel GetSettings();
        bool UpdateSettings(int runDay, int runHour, bool isActive);
        bool CheckDataAvailability(string reportType, int year, int month, string periodType = "Month");
    }
}
