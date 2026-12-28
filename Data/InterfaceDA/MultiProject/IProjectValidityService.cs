using Model.ModelExtend.MultiProject;
using System;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectValidityService
    {
        ProjectValidityResult Evaluate(DuAnV2Dto project, bool isAdmin, DateTime? now = null);
        ProjectValidityResult GetValidity(string maDuAn, bool isAdmin, DateTime? now = null);
    }
}
