using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IGenericReportRepository
    {
        List<ReportDefDto> GetReports(string maDuAn, bool activeOnly = false);
        ReportDefDto GetReportByCode(string maDuAn, string reportCode);
        ReportDefDto SaveReport(ReportDefDto def, string actor);
        bool DeactivateReport(string maDuAn, string reportCode, string actor);
        SqlViewResultDto ExecuteRptView(string sqlViewName, string maDuAn, int maxRows = 5000);
        void WriteAuditLog(AuditLogDto audit);
    }
}
