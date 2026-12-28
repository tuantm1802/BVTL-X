using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectUnitScopeService
    {
        ProjectUnitScopeResult GetAllowedUnits(UserLogin user, string maDuAn, DateTime? now = null);
    }
}
