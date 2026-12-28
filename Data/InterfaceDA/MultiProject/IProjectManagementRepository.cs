using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectManagementRepository
    {
        List<DuAnV2Dto> GetAllProjects();
        DuAnV2Dto GetProjectByCode(string maDuAn);
        List<ProjectMetricsDto> GetAllProjectMetrics();
        ProjectMetricsDto GetProjectMetrics(string maDuAn);
        void InsertProject(DuAnV2Dto project);
        void UpdateProject(DuAnV2Dto project);
        void InsertRenewalLog(DuAnGiaHanLogDto logEntry);
        List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn);
        List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn);
        void UpsertFeatureFlag(DuAnFeatureFlagDto flag);
        void WriteAuditLog(AuditLogDto audit);
    }
}
