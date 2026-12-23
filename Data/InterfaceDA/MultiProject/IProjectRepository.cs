using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectRepository
    {
        DuAnV2Dto GetProjectByCode(string maDuAn);
        List<DuAnV2Dto> GetAllProjects();

        /// <summary>
        /// Trả null khi bảng BVTL_QT_NGUOI_DUNG_DU_AN chưa tồn tại (tín hiệu fallback CSV).
        /// Trả danh sách rỗng khi bảng có nhưng user không có bản ghi nào.
        /// </summary>
        List<NguoiDungDuAnDto> GetUserAssignments(long userId);

        string GetUserCsvProjectCodes(long userId);
    }
}
