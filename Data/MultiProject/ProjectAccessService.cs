using Data.InterfaceDA.MultiProject;
using log4net;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Data.MultiProject
{
    public class ProjectAccessService : IProjectAccessService
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private readonly IProjectRepository _repo;
        private readonly IProjectValidityService _validity;

        public ProjectAccessService(IProjectRepository repo = null, IProjectValidityService validity = null)
        {
            _repo = repo ?? new ProjectRepository();
            _validity = validity ?? new ProjectValidityService(_repo);
        }

        public ProjectAccessResult CheckAccess(UserLogin user, string maDuAn, DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;

            if (user == null)
                return DenyResult(maDuAn, "USER_NOT_FOUND", AccessSource.None, null);

            // Admin: always has access; validity attached for downstream awareness
            if (user.IsAdmin)
            {
                var validity = _validity.GetValidity(maDuAn, isAdmin: true, now: evalTime);
                return new ProjectAccessResult
                {
                    CanAccess = true,
                    MaDuAn = maDuAn,
                    EffectiveRoleId = !string.IsNullOrEmpty(user.GroupId) ? user.GroupId : "QT",
                    EffectiveCityScopeMode = CityScopeMode.All,
                    EffectiveCustomCityCodes = null,
                    CanRead = validity.CanRead,
                    CanWrite = validity.CanWrite,
                    CanSync = validity.CanSync,
                    DenyReason = null,
                    AccessSource = AccessSource.Admin,
                    Validity = validity
                };
            }

            // Non-admin: priority = assignment table; fallback = CSV
            // Fail-closed: if GetUserAssignments throws (DB error), deny rather than fall through to CSV
            List<NguoiDungDuAnDto> assignments;
            try
            {
                assignments = _repo.GetUserAssignments(user.UserID);
            }
            catch (Exception ex)
            {
                log.Error("ProjectAccessService.CheckAccess: GetUserAssignments DB error (fail-closed deny): " + ex.Message, ex);
                var vErr = _validity.GetValidity(maDuAn, isAdmin: false, now: evalTime);
                return DenyResult(maDuAn, "DB_ERROR", AccessSource.None, vErr);
            }

            NguoiDungDuAnDto matchedAssignment = null;
            AccessSource source;

            if (assignments != null && assignments.Any())
            {
                // Table has records for this user — use table ONLY (no CSV fallback)
                matchedAssignment = assignments.FirstOrDefault(a =>
                    string.Equals(a.MaDuAn, maDuAn, StringComparison.OrdinalIgnoreCase)
                    && a.IsActive
                    && (a.ValidFrom == null || a.ValidFrom.Value <= evalTime)
                    && (a.ValidTo == null || evalTime <= a.ValidTo.Value));

                if (matchedAssignment == null)
                {
                    var v = _validity.GetValidity(maDuAn, isAdmin: false, now: evalTime);
                    return DenyResult(maDuAn, "PROJECT_ACCESS_DENIED", AccessSource.AssignmentTable, v);
                }
                source = AccessSource.AssignmentTable;
            }
            else
            {
                // Fallback: CSV from BVTL_QT_NGUOI_DUNG.MaDuAn
                // MUST use exact match — string.Contains would allow "CD4" to match "CD45"
                var csv = _repo.GetUserCsvProjectCodes(user.UserID);
                var codes = BuildExactCodeSet(csv);

                var hasAccess = codes.Any(c => string.Equals(c, maDuAn, StringComparison.OrdinalIgnoreCase));
                if (!hasAccess)
                {
                    var v = _validity.GetValidity(maDuAn, isAdmin: false, now: evalTime);
                    return DenyResult(maDuAn, "PROJECT_ACCESS_DENIED", AccessSource.CsvFallback, v);
                }
                source = AccessSource.CsvFallback;
            }

            var projectValidity = _validity.GetValidity(maDuAn, isAdmin: false, now: evalTime);

            return new ProjectAccessResult
            {
                CanAccess = projectValidity.CanRead,
                MaDuAn = maDuAn,
                EffectiveRoleId = matchedAssignment?.RoleId ?? "Member",
                EffectiveCityScopeMode = matchedAssignment?.CityScopeMode ?? CityScopeMode.Inherit,
                EffectiveCustomCityCodes = matchedAssignment?.CustomCityCodes,
                CanRead = projectValidity.CanRead,
                CanWrite = projectValidity.CanWrite,
                CanSync = projectValidity.CanSync,
                DenyReason = projectValidity.CanRead ? null : projectValidity.Reason,
                AccessSource = source,
                Validity = projectValidity
            };
        }

        public List<ProjectAccessResult> GetUserAccessibleProjects(UserLogin user, DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            var results = new List<ProjectAccessResult>();
            if (user == null) return results;

            var allProjects = _repo.GetAllProjects();

            if (user.IsAdmin)
            {
                foreach (var p in allProjects)
                    results.Add(CheckAccess(user, p.MaDuAn, evalTime));
                return results;
            }

            List<NguoiDungDuAnDto> assignments;
            try
            {
                assignments = _repo.GetUserAssignments(user.UserID);
            }
            catch (Exception ex)
            {
                log.Error("ProjectAccessService.GetUserAccessibleProjects: GetUserAssignments DB error (fail-closed, returning empty): " + ex.Message, ex);
                return results;
            }

            if (assignments != null && assignments.Any())
            {
                var activeCodes = new HashSet<string>(
                    assignments
                        .Where(a => a.IsActive
                            && (a.ValidFrom == null || a.ValidFrom.Value <= evalTime)
                            && (a.ValidTo == null || evalTime <= a.ValidTo.Value))
                        .Select(a => a.MaDuAn),
                    StringComparer.OrdinalIgnoreCase);

                foreach (var p in allProjects.Where(p => activeCodes.Contains(p.MaDuAn)))
                    results.Add(CheckAccess(user, p.MaDuAn, evalTime));
            }
            else
            {
                var csv = _repo.GetUserCsvProjectCodes(user.UserID);
                var codes = BuildExactCodeSet(csv);

                foreach (var p in allProjects.Where(p => codes.Any(c => string.Equals(c, p.MaDuAn, StringComparison.OrdinalIgnoreCase))))
                    results.Add(CheckAccess(user, p.MaDuAn, evalTime));
            }

            return results;
        }

        // Split CSV, trim, deduplicate; exact-match only — no Contains
        private static HashSet<string> BuildExactCodeSet(string csv)
        {
            if (string.IsNullOrEmpty(csv))
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            return new HashSet<string>(
                csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                   .Select(x => x.Trim())
                   .Where(x => x.Length > 0),
                StringComparer.OrdinalIgnoreCase);
        }

        private static ProjectAccessResult DenyResult(string maDuAn, string reason, AccessSource source, ProjectValidityResult validity)
        {
            return new ProjectAccessResult
            {
                CanAccess = false, MaDuAn = maDuAn,
                EffectiveRoleId = null, EffectiveCityScopeMode = null, EffectiveCustomCityCodes = null,
                CanRead = false, CanWrite = false, CanSync = false,
                DenyReason = reason, AccessSource = source, Validity = validity
            };
        }
    }
}
