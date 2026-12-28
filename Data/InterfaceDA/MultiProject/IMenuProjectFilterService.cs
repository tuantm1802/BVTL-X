using Model.ModelExtend;
using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IMenuProjectFilterService
    {
        List<MenuModel> FilterMenusForProject(List<MenuModel> menus, DuAnV2Dto project, List<DuAnFeatureFlagDto> flags);
        bool IsFeatureEnabled(List<DuAnFeatureFlagDto> flags, string flagCode);
    }
}
