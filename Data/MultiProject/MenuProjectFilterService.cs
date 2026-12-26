using Data.InterfaceDA.MultiProject;
using Model.ModelExtend;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Data.MultiProject
{
    public class MenuProjectFilterService : IMenuProjectFilterService
    {
        // Map controller name (case-insensitive prefix) → feature flag code
        private static readonly Dictionary<string, string> ControllerFlagMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "BaoCaoChiSoCD45",  FeatureFlagCode.BaoCaoChiSo },
            { "BaoCaoBacSiCD45",  FeatureFlagCode.BaoCaoBacSi },
            { "BaoCaoTuVanCD45",  FeatureFlagCode.BaoCaoTuVan },
            { "DataQuality",      FeatureFlagCode.DataQuality },
            { "NhomTCVCD45",      FeatureFlagCode.NhomTcv },
            { "ScheduledReport",  FeatureFlagCode.ScheduledReport },
            { "KhoVatPham",       FeatureFlagCode.KhoVatPham },
            { "Indicator",        FeatureFlagCode.GenericIndicator },
            { "GenericReport",    FeatureFlagCode.GenericReport },
        };

        private static readonly HashSet<string> SharedTenDuAnValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "", "ALL", "SHARED"
        };

        public List<MenuModel> FilterMenusForProject(List<MenuModel> menus, DuAnV2Dto project, List<DuAnFeatureFlagDto> flags)
        {
            if (menus == null) return new List<MenuModel>();
            if (project == null) return menus;

            if (flags == null) flags = new List<DuAnFeatureFlagDto>();

            var result = new List<MenuModel>();
            foreach (var menu in menus)
            {
                string tenDuAn = (menu.TEN_DU_AN ?? "").Trim();

                // Shared/admin menus — always kept (RBAC already applied upstream)
                bool isShared = SharedTenDuAnValues.Contains(tenDuAn);
                if (!isShared)
                {
                    // Project-specific: only show when TEN_DU_AN matches active project type/code
                    bool matches = IsMenuForProject(tenDuAn, project);
                    if (!matches) continue;
                }

                // Feature-flag gating (fail-open: absent flag row = visible)
                string controllerName = (menu.CONTROLLER_NAME ?? "").Trim();
                if (!string.IsNullOrEmpty(controllerName))
                {
                    string flagCode = GetFlagCode(controllerName);
                    if (!string.IsNullOrEmpty(flagCode) && !IsFeatureEnabled(flags, flagCode))
                        continue;
                }

                result.Add(menu);
            }

            return result;
        }

        public bool IsFeatureEnabled(List<DuAnFeatureFlagDto> flags, string flagCode)
        {
            if (flags == null || string.IsNullOrWhiteSpace(flagCode)) return true; // fail-open

            var row = flags.FirstOrDefault(f => string.Equals(f.FlagCode, flagCode, StringComparison.OrdinalIgnoreCase));
            if (row == null) return true; // absent row = visible (fail-open)
            return row.IsEnabled;
        }

        private static bool IsMenuForProject(string tenDuAn, DuAnV2Dto project)
        {
            // Match by TEN_DU_AN = project MaDuAn or ProjectType
            if (string.Equals(tenDuAn, project.MaDuAn, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrWhiteSpace(project.ProjectType) &&
                string.Equals(tenDuAn, project.ProjectType, StringComparison.OrdinalIgnoreCase)) return true;

            // CD45/DREAMH specific mapping
            bool isCD45Project = string.Equals(project.MaDuAn, "CD45", StringComparison.OrdinalIgnoreCase)
                              || string.Equals(project.ProjectType, ProjectType.DreamH, StringComparison.OrdinalIgnoreCase);
            bool isCD45Menu = string.Equals(tenDuAn, "CD45", StringComparison.OrdinalIgnoreCase)
                           || string.Equals(tenDuAn, ProjectType.DreamH, StringComparison.OrdinalIgnoreCase)
                           || string.Equals(tenDuAn, "DREAMH", StringComparison.OrdinalIgnoreCase);

            if (isCD45Menu) return isCD45Project;

            return false;
        }

        private static string GetFlagCode(string controllerName)
        {
            foreach (var kv in ControllerFlagMap)
            {
                if (controllerName.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }
            return null;
        }
    }
}
