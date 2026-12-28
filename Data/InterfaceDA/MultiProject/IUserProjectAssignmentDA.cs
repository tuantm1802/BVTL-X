using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IUserProjectAssignmentDA
    {
        List<NguoiDungDuAnDto> GetByUser(long userId);
        List<NguoiDungDuAnDto> GetByProject(string maDuAn);
        ProjectOperationResult<NguoiDungDuAnDto> UpsertAssignment(NguoiDungDuAnDto dto, string actorUserName, long? actorUserId = null, string ipAddress = null);
        ProjectOperationResult<bool> RemoveAssignment(long userId, string maDuAn, string actorUserName, long? actorUserId = null, string ipAddress = null);
        ProjectOperationResult<int> SyncUserProjectList(long userId, IEnumerable<string> maDuAns, string defaultRoleId, string actorUserName);
        ProjectOperationResult<int> BulkAssignToProject(BulkProjectAssignRequest request, string actorUserName, long? actorUserId = null, string ipAddress = null);
    }
}
