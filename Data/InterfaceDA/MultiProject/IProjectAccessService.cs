using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectAccessService
    {
        ProjectAccessResult CheckAccess(UserLogin user, string maDuAn, DateTime? now = null);
        List<ProjectAccessResult> GetUserAccessibleProjects(UserLogin user, DateTime? now = null);
    }
}
