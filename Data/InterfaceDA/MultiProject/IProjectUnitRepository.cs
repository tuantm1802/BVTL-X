using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectUnitRepository
    {
        List<ProjectUnitDto> GetUnits(string maDuAn, bool activeOnly = false);
        void UpsertUnit(ProjectUnitDto unit, string actorUserName = null);
        void EnsureUnitExists(string maDuAn, string unitCode, string unitName = null);
        int RecalculateRawRecordUnits(string maDuAn);
        void WriteAuditLog(AuditLogDto audit);
    }
}
