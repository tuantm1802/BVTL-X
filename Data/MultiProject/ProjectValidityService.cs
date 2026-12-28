using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.MultiProject;
using System;

namespace Data.MultiProject
{
    public class ProjectValidityService : IProjectValidityService
    {
        private static readonly int[] WarningMilestones = { 60, 30, 14, 7, 1 };

        private readonly IProjectRepository _repo;

        public ProjectValidityService(IProjectRepository repo = null)
        {
            _repo = repo ?? new ProjectRepository();
        }

        public ProjectValidityResult GetValidity(string maDuAn, bool isAdmin, DateTime? now = null)
        {
            var project = _repo.GetProjectByCode(maDuAn);
            return Evaluate(project, isAdmin, now);
        }

        public ProjectValidityResult Evaluate(DuAnV2Dto project, bool isAdmin, DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;

            // 1. Project not found
            if (project == null)
            {
                return new ProjectValidityResult
                {
                    MaDuAn = null,
                    RawLifecycleStatus = null,
                    EffectiveLifecycleStatus = null,
                    CanRead = false, CanWrite = false, CanSync = false,
                    IsReadOnly = true, IsExpired = false, ShouldMaskPii = false,
                    EvaluatedAt = evalTime,
                    Reason = "PROJECT_NOT_FOUND"
                };
            }

            var result = new ProjectValidityResult
            {
                MaDuAn = project.MaDuAn,
                RawLifecycleStatus = project.LifecycleStatus,
                EvaluatedAt = evalTime
            };

            // 2. Archived (explicit status — always wins over date logic)
            if (string.Equals(project.LifecycleStatus, LifecycleStatus.Archived, StringComparison.OrdinalIgnoreCase))
            {
                result.EffectiveLifecycleStatus = LifecycleStatus.Archived;
                result.IsReadOnly = true;
                result.IsExpired = false;
                result.ShouldMaskPii = project.MaskPiiAfterExpiry;
                if (isAdmin)
                {
                    result.CanRead = true; result.CanWrite = true; result.CanSync = false;
                    result.Reason = "ARCHIVED_ADMIN";
                }
                else
                {
                    result.CanRead = project.ArchiveAccessUntil == null || evalTime <= project.ArchiveAccessUntil.Value;
                    result.CanWrite = false; result.CanSync = false;
                    result.Reason = result.CanRead ? "ARCHIVED" : "ARCHIVED_ACCESS_EXPIRED";
                }
                return result;
            }

            // 3. EndDate == null → treat as Active (backward compatibility with CD45)
            if (project.EndDate == null)
            {
                result.EffectiveLifecycleStatus = LifecycleStatus.Active;
                result.CanRead = true; result.CanWrite = true; result.CanSync = true;
                result.IsReadOnly = false; result.IsExpired = false; result.ShouldMaskPii = false;
                result.Reason = "ACTIVE_NO_ENDDATE";
                return result;
            }

            var endDate = project.EndDate.Value;
            var graceDays = project.GracePeriodDays > 0 ? project.GracePeriodDays : 0;
            var graceEnd = endDate.AddDays(graceDays);

            // 4. Draft or now < StartDate
            if (string.Equals(project.LifecycleStatus, LifecycleStatus.Draft, StringComparison.OrdinalIgnoreCase)
                || (project.StartDate.HasValue && evalTime < project.StartDate.Value))
            {
                result.EffectiveLifecycleStatus = LifecycleStatus.Draft;
                result.CanRead = true;
                result.CanWrite = isAdmin; result.CanSync = isAdmin;
                result.IsReadOnly = !isAdmin;
                result.IsExpired = false; result.ShouldMaskPii = false;
                result.Reason = "DRAFT_OR_NOT_STARTED";
                return result;
            }

            // 5. Expired: now > EndDate + GracePeriodDays
            //    Checked BEFORE Suspended/IsActive so an auto-deactivated expired project gets Mode A read-only,
            //    not a full deny (IsActive=false set after expiry must not hide ReadOnlyOnExpire=true).
            if (evalTime > graceEnd)
            {
                result.IsExpired = true;
                result.EffectiveLifecycleStatus = LifecycleStatus.Expired;
                result.ShouldMaskPii = project.MaskPiiAfterExpiry;
                result.IsReadOnly = true;
                if (isAdmin)
                {
                    result.CanRead = true; result.CanWrite = true; result.CanSync = false;
                    result.Reason = "EXPIRED_ADMIN";
                }
                else
                {
                    var archiveOk = project.ArchiveAccessUntil == null || evalTime <= project.ArchiveAccessUntil.Value;
                    result.CanRead = project.ReadOnlyOnExpire && archiveOk;
                    result.CanWrite = false; result.CanSync = false;
                    result.Reason = result.CanRead ? "EXPIRED_READONLY" : "EXPIRED_NO_ACCESS";
                }
                return result;
            }

            // 6. GracePeriod: GracePeriodDays>0 and endDate < evalTime <= graceEnd
            //    Also checked before Suspended/IsActive for the same reason as Expired above.
            if (graceDays > 0 && evalTime > endDate)
            {
                result.EffectiveLifecycleStatus = LifecycleStatus.GracePeriod;
                result.IsExpired = false; result.ShouldMaskPii = false;
                result.CanRead = true;
                result.CanWrite = isAdmin;
                result.CanSync = isAdmin ? !project.AutoPauseSyncOnExpire : false;
                result.IsReadOnly = !result.CanWrite;
                result.Reason = "GRACE_PERIOD";
                return result;
            }

            // 7. Suspended or IsActive=false (and NOT Expired/GracePeriod — those were handled above)
            if (string.Equals(project.LifecycleStatus, LifecycleStatus.Suspended, StringComparison.OrdinalIgnoreCase)
                || !project.IsActive)
            {
                result.EffectiveLifecycleStatus = LifecycleStatus.Suspended;
                result.IsReadOnly = true; result.IsExpired = false; result.ShouldMaskPii = false;
                if (isAdmin)
                {
                    result.CanRead = true; result.CanWrite = true; result.CanSync = false;
                    result.Reason = "SUSPENDED_ADMIN";
                }
                else
                {
                    result.CanRead = false; result.CanWrite = false; result.CanSync = false;
                    result.Reason = "SUSPENDED";
                }
                return result;
            }

            // 8. Active: StartDate <= evalTime <= endDate
            var daysLeft = (int)(endDate - evalTime).TotalDays;
            result.DaysUntilExpiry = daysLeft;
            result.CanRead = true; result.CanWrite = true; result.CanSync = true;
            result.IsReadOnly = false; result.IsExpired = false; result.ShouldMaskPii = false;

            result.EffectiveLifecycleStatus = daysLeft <= 30
                ? LifecycleStatus.ExpiringSoon
                : LifecycleStatus.Active;

            // Find the most specific (smallest) milestone that daysLeft still falls within.
            // Iterate from largest (60) to smallest (1); last assignment wins → smallest satisfying value.
            foreach (var milestone in WarningMilestones)
            {
                if (daysLeft <= milestone)
                    result.WarningMilestone = milestone;
                else
                    break; // milestones are descending; once condition is false, all smaller will also be false
            }

            result.Reason = "ACTIVE";
            return result;
        }
    }
}
