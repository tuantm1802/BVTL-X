using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectManagementService
    {
        ProjectPortfolioSummaryDto GetPortfolio(bool isAdmin, DateTime? now = null);
        ProjectOperationResult<ProjectDetailDto> GetProjectDetail(string maDuAn, bool isAdmin, DateTime? now = null);
        ProjectOperationResult<DuAnV2Dto> CreateProject(ProjectUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        ProjectOperationResult<DuAnV2Dto> UpdateProject(ProjectUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        ProjectOperationResult<DuAnV2Dto> ExtendProject(ProjectExtendRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        ProjectOperationResult<DuAnV2Dto> ChangeProjectStatus(ProjectStatusChangeRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn);
        ProjectOperationResult<DuAnFeatureFlagDto> SetFeatureFlag(ProjectFeatureFlagUpdateRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn);
    }
}
