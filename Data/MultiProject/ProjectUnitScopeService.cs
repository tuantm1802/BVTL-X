using Data.Admin;
using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Data.MultiProject
{
    public class ProjectUnitScopeService : IProjectUnitScopeService
    {
        private readonly IProjectAccessService _accessService;
        private readonly IProjectManagementRepository _projectRepo;
        private readonly IProjectUnitRepository _unitRepo;
        private readonly Func<int, IEnumerable<string>> _inheritedCityCodesProvider;
        private readonly Func<IEnumerable<KeyValuePair<string, string>>> _cityMappingProvider;

        public ProjectUnitScopeService(
            IProjectAccessService accessService = null,
            IProjectManagementRepository projectRepo = null,
            IProjectUnitRepository unitRepo = null,
            Func<int, IEnumerable<string>> inheritedCityCodesProvider = null,
            Func<IEnumerable<KeyValuePair<string, string>>> cityMappingProvider = null)
        {
            _accessService = accessService ?? new ProjectAccessService();
            _projectRepo = projectRepo ?? new ProjectManagementRepository();
            _unitRepo = unitRepo ?? new ProjectUnitRepository();
            _inheritedCityCodesProvider = inheritedCityCodesProvider ?? DefaultInheritedCityCodes;
            _cityMappingProvider = cityMappingProvider ?? DefaultCityMappings;
        }

        public ProjectUnitScopeResult GetAllowedUnits(UserLogin user, string maDuAn, DateTime? now = null)
        {
            var result = new ProjectUnitScopeResult { MaDuAn = maDuAn };
            if (user == null)
            {
                result.IsDenied = true;
                result.DenyReason = "UNAUTHENTICATED";
                return result;
            }

            if (user.IsAdmin)
            {
                result.IsUnrestricted = true;
                return result;
            }

            if (string.IsNullOrWhiteSpace(maDuAn))
            {
                result.IsDenied = true;
                result.DenyReason = "PROJECT_ACCESS_DENIED";
                return result;
            }

            string code = maDuAn.Trim();
            var access = _accessService.CheckAccess(user, code, now);
            if (access == null || !access.CanAccess || !access.CanRead)
            {
                result.IsDenied = true;
                result.DenyReason = access?.DenyReason ?? "PROJECT_ACCESS_DENIED";
                return result;
            }

            result.MaDuAn = access.MaDuAn ?? code;

            if (string.Equals(access.EffectiveCityScopeMode, CityScopeMode.All, StringComparison.OrdinalIgnoreCase))
            {
                result.IsUnrestricted = true;
                return result;
            }

            var project = _projectRepo.GetProjectByCode(result.MaDuAn);
            if (project != null && string.Equals(project.UnitMappingMode, UnitMappingMode.None, StringComparison.OrdinalIgnoreCase))
            {
                result.IsUnrestricted = true;
                return result;
            }

            var rawTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool isCustom = string.Equals(access.EffectiveCityScopeMode, CityScopeMode.Custom, StringComparison.OrdinalIgnoreCase);

            if (isCustom)
            {
                if (!string.IsNullOrWhiteSpace(access.EffectiveCustomCityCodes))
                {
                    foreach (var part in access.EffectiveCustomCityCodes.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var t = part.Trim();
                        if (t.Length > 0) rawTokens.Add(t);
                    }
                }
            }
            else
            {
                // Inherit mode
                var inherited = _inheritedCityCodesProvider((int)user.UserID);
                if (inherited != null)
                {
                    foreach (var c in inherited)
                    {
                        var t = (c ?? string.Empty).Trim();
                        if (t.Length > 0) rawTokens.Add(t);
                    }
                }
            }

            if (rawTokens.Count == 0)
            {
                result.IsDenied = true;
                result.DenyReason = "UNIT_SCOPE_EMPTY";
                return result;
            }

            var expandedCities = ExpandWithBidirectionalProvinceMapping(rawTokens);
            var units = _unitRepo.GetUnits(result.MaDuAn, activeOnly: true) ?? new List<ProjectUnitDto>();

            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in units)
            {
                if (string.IsNullOrWhiteSpace(u.UnitCode)) continue;

                // CityCode match (units with NULL CityCode are NEVER matched via city)
                if (!string.IsNullOrWhiteSpace(u.CityCode) && expandedCities.Contains(u.CityCode.Trim()))
                {
                    allowed.Add(u.UnitCode.Trim());
                    continue;
                }

                // Custom mode also allows direct UnitCode match
                if (isCustom && rawTokens.Contains(u.UnitCode.Trim()))
                {
                    allowed.Add(u.UnitCode.Trim());
                }
            }

            if (allowed.Count == 0)
            {
                result.IsDenied = true;
                result.DenyReason = "UNIT_SCOPE_EMPTY";
                return result;
            }

            result.AllowedUnits = allowed.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            return result;
        }

        private HashSet<string> ExpandWithBidirectionalProvinceMapping(HashSet<string> inputCodes)
        {
            var expanded = new HashSet<string>(inputCodes, StringComparer.OrdinalIgnoreCase);
            IEnumerable<KeyValuePair<string, string>> mappings = null;
            try
            {
                mappings = _cityMappingProvider();
            }
            catch { }

            if (mappings == null) return expanded;

            var list = mappings.ToList();
            // New (34) -> Old (63) and Old (63) -> New (34)
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var pair in list)
                {
                    string newCode = (pair.Key ?? string.Empty).Trim();
                    string oldCode = (pair.Value ?? string.Empty).Trim();
                    if (newCode.Length == 0 || oldCode.Length == 0) continue;

                    if (expanded.Contains(newCode) && expanded.Add(oldCode))
                        changed = true;
                    if (expanded.Contains(oldCode) && expanded.Add(newCode))
                        changed = true;
                }
            }

            return expanded;
        }

        private static IEnumerable<string> DefaultInheritedCityCodes(int userId)
        {
            try
            {
                var cityDA = new CityDA();
                var list = cityDA.GetCityReport(userId);
                return list == null ? Enumerable.Empty<string>() : list.Where(c => c != null && !string.IsNullOrWhiteSpace(c.Code)).Select(c => c.Code.Trim()).ToList();
            }
            catch
            {
                return Enumerable.Empty<string>();
            }
        }

        private static IEnumerable<KeyValuePair<string, string>> DefaultCityMappings()
        {
            var cityDA = new CityDA();
            var mappings = cityDA.GetCityMappings();
            if (mappings == null) return Enumerable.Empty<KeyValuePair<string, string>>();
            return mappings.Select(m => new KeyValuePair<string, string>(m.NewCityCode, m.OldCityCode));
        }
    }
}
