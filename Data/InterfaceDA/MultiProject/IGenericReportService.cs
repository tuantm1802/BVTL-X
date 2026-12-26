using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IGenericReportService
    {
        List<ReportDefDto> GetReports(string maDuAn, bool activeOnly = false);
        ProjectOperationResult<ReportDefDto> SaveReport(ReportUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress);
        ProjectOperationResult<bool> DeleteReport(string maDuAn, string reportCode, string actorUserName, long? actorUserId, string ipAddress);
        ProjectOperationResult<ReportExecutionResultDto> RunReport(ReportRunRequest request, UserLogin user);
        GenericDashboardDto BuildGenericDashboard(string maDuAn, UserLogin user, DateTime? now = null);
    }
}
