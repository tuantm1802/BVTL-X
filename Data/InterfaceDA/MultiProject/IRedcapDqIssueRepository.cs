using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IRedcapDqIssueRepository
    {
        void SyncIssuesForApi(string maDuAn, int apiId, List<GenericDqIssueDto> detected);
        List<RedcapDqIssueDto> GetIssues(string maDuAn, int? apiId = null, string status = "OPEN", int limit = 200);
    }
}
