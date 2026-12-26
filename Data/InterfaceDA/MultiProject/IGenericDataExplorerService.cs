using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IGenericDataExplorerService
    {
        GenericExplorerPageResult QueryRecords(GenericExplorerQuery query);
        GenericExplorerPageResult ExportRecords(GenericExplorerQuery query, int maxRows = 5000);
        ProjectFreshnessDto GetProjectFreshness(string maDuAn, DateTime? now = null);
        List<ProjectNotificationItemDto> GetProjectNotifications(string maDuAn, bool isAdmin = false, int limit = 30, DateTime? now = null);
    }
}
