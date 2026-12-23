using Data.InterfaceDA.MultiProject;
using log4net;
using Model.ModelExtend.MultiProject;
using System;
using System.Threading.Tasks;

namespace Data.MultiProject
{
    public class ProjectLifecycleWatchdogService : IProjectLifecycleWatchdogService
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(ProjectLifecycleWatchdogService));
        public const string DefaultLockResource = "DAS_LIFECYCLE_WATCHDOG";

        private readonly IProjectLifecycleWatchdogRepository _repo;
        private readonly IProjectValidityService _validity;
        private readonly ISyncGovernanceService _governance;

        public ProjectLifecycleWatchdogService(
            IProjectLifecycleWatchdogRepository repo = null,
            IProjectValidityService validity = null,
            ISyncGovernanceService governance = null)
        {
            _repo = repo ?? new ProjectLifecycleWatchdogRepository();
            _validity = validity ?? new ProjectValidityService();
            _governance = governance ?? new SyncGovernanceService();
        }

        public async Task<LifecycleWatchdogRunResult> RunDailyCheckAsync(
            DateTime? now = null,
            string actorUserName = "SYSTEM_WATCHDOG",
            Func<string, string, Task> sendTelegramAsync = null)
        {
            var evalTime = now ?? DateTime.Now;
            var actor = string.IsNullOrWhiteSpace(actorUserName) ? "SYSTEM_WATCHDOG" : actorUserName.Trim();
            var result = new LifecycleWatchdogRunResult { EvaluatedAt = evalTime };

            using (var lockHandle = _repo.TryAcquireWatchdogLock(DefaultLockResource, 0))
            {
                if (lockHandle == null || !lockHandle.Acquired)
                {
                    result.SkippedDueToLock = true;
                    log.Info("[LifecycleWatchdog] Bỏ qua lượt quét vì tiến trình khác đang giữ lock.");
                    return result;
                }

                var projects = _repo.GetAllProjects();
                if (projects == null || projects.Count == 0)
                {
                    return result;
                }

                foreach (var project in projects)
                {
                    if (project == null || string.IsNullOrWhiteSpace(project.MaDuAn))
                        continue;

                    // Leave explicitly Archived or Draft projects untouched
                    if (string.Equals(project.LifecycleStatus, LifecycleStatus.Archived, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(project.LifecycleStatus, LifecycleStatus.Draft, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    result.ProjectsScanned++;

                    try
                    {
                        var validity = _validity.Evaluate(project, isAdmin: false, now: evalTime);
                        var oldStatus = project.LifecycleStatus;
                        var newStatus = validity.EffectiveLifecycleStatus;

                        // 1. Sync LifecycleStatus transition
                        if (!string.IsNullOrWhiteSpace(newStatus)
                            && !string.Equals(oldStatus, newStatus, StringComparison.OrdinalIgnoreCase))
                        {
                            _repo.UpdateLifecycleStatus(project.MaDuAn, newStatus, actor);
                            _repo.WriteAuditLog(new AuditLogDto
                            {
                                UserName = actor,
                                MaDuAn = project.MaDuAn,
                                ActionCode = "LIFECYCLE_AUTO_TRANSITION",
                                TargetType = "BVTL_DU_AN",
                                TargetId = project.MaDuAn,
                                DetailRedacted = $"{oldStatus} -> {newStatus} (Reason={validity.Reason})",
                                CreatedDate = evalTime
                            });

                            result.StatusesUpdated++;
                            result.Items.Add(new LifecycleTransitionItem
                            {
                                MaDuAn = project.MaDuAn,
                                TenDuAn = project.TenDuAn,
                                OldStatus = oldStatus,
                                NewStatus = newStatus,
                                DaysUntilExpiry = validity.DaysUntilExpiry,
                                WarningMilestone = validity.WarningMilestone,
                                ActionTaken = "STATUS_UPDATED",
                                Detail = $"{oldStatus} -> {newStatus} ({validity.Reason})"
                            });
                        }

                        // 2. Notification dedup & dispatch (T-60/30/14/7/1 + GracePeriod + Expired)
                        string milestoneTag = null;
                        string alertMessage = null;

                        if (validity.WarningMilestone.HasValue)
                        {
                            milestoneTag = $"T-{validity.WarningMilestone.Value}";
                            string endDateText = project.EndDate.HasValue ? project.EndDate.Value.ToString("dd/MM/yyyy") : "—";
                            alertMessage = $"[Lifecycle Watchdog] Dự án {project.MaDuAn} ({project.TenDuAn}) sắp hết hạn (mốc {milestoneTag}).\n" +
                                           $"Ngày hết hạn: {endDateText} (còn {validity.DaysUntilExpiry ?? 0} ngày). Vui lòng xem xét gia hạn.";
                        }
                        else if (string.Equals(newStatus, LifecycleStatus.GracePeriod, StringComparison.OrdinalIgnoreCase))
                        {
                            milestoneTag = "GRACE";
                            int graceDays = project.GracePeriodDays > 0 ? project.GracePeriodDays : 0;
                            string graceEndText = project.EndDate.HasValue ? project.EndDate.Value.AddDays(graceDays).ToString("dd/MM/yyyy") : "—";
                            alertMessage = $"[Lifecycle Watchdog] Dự án {project.MaDuAn} ({project.TenDuAn}) đã bước vào thời gian ân hạn (GracePeriod).\n" +
                                           $"User thường chuyển sang chỉ đọc; hết ân hạn: {graceEndText}.";
                        }
                        else if (string.Equals(newStatus, LifecycleStatus.Expired, StringComparison.OrdinalIgnoreCase))
                        {
                            milestoneTag = "EXPIRED";
                            alertMessage = $"[Lifecycle Watchdog] Dự án {project.MaDuAn} ({project.TenDuAn}) đã HẾT HẠN (Expired).\n" +
                                           "Chế độ Mode A: chỉ đọc / tải báo cáo khóa sổ; đã xếp hàng tạo Frozen Snapshot.";
                        }

                        if (!string.IsNullOrEmpty(milestoneTag))
                        {
                            string settingKey = "WatchdogMilestone_" + project.MaDuAn;
                            string endStamp = project.EndDate.HasValue ? project.EndDate.Value.ToString("yyyyMMdd") : "NOEND";
                            string expectedVal = $"{endStamp}:{milestoneTag}";
                            string lastSentVal = _repo.GetSetting(settingKey);

                            if (!string.Equals(lastSentVal, expectedVal, StringComparison.OrdinalIgnoreCase))
                            {
                                var routing = _governance.ResolveTelegramTargets(project.MaDuAn, evalTime);
                                if (routing != null && routing.Suppressed)
                                {
                                    result.WarningsSuppressed++;
                                    result.Items.Add(new LifecycleTransitionItem
                                    {
                                        MaDuAn = project.MaDuAn,
                                        TenDuAn = project.TenDuAn,
                                        OldStatus = oldStatus,
                                        NewStatus = newStatus,
                                        DaysUntilExpiry = validity.DaysUntilExpiry,
                                        WarningMilestone = validity.WarningMilestone,
                                        ActionTaken = "WARNING_SUPPRESSED",
                                        Detail = $"Suppressed by cooldown ({milestoneTag})"
                                    });
                                }
                                else
                                {
                                    if (sendTelegramAsync != null)
                                    {
                                        await sendTelegramAsync(project.MaDuAn, alertMessage);
                                    }
                                    _repo.UpsertSetting(settingKey, expectedVal, actor);
                                    _repo.WriteAuditLog(new AuditLogDto
                                    {
                                        UserName = actor,
                                        MaDuAn = project.MaDuAn,
                                        ActionCode = "LIFECYCLE_EXPIRY_ALERT",
                                        TargetType = "BVTL_DU_AN",
                                        TargetId = project.MaDuAn,
                                        DetailRedacted = $"Milestone={expectedVal}",
                                        CreatedDate = evalTime
                                    });

                                    result.WarningsSent++;
                                    result.Items.Add(new LifecycleTransitionItem
                                    {
                                        MaDuAn = project.MaDuAn,
                                        TenDuAn = project.TenDuAn,
                                        OldStatus = oldStatus,
                                        NewStatus = newStatus,
                                        DaysUntilExpiry = validity.DaysUntilExpiry,
                                        WarningMilestone = validity.WarningMilestone,
                                        ActionTaken = "WARNING_SENT",
                                        Detail = $"Sent alert {expectedVal}"
                                    });
                                }
                            }
                        }

                        // 3. Frozen Snapshot hook on Expired (idempotent)
                        if (string.Equals(newStatus, LifecycleStatus.Expired, StringComparison.OrdinalIgnoreCase)
                            && !_repo.HasExpirySnapshotHook(project.MaDuAn))
                        {
                            string periodLabel = project.EndDate.HasValue
                                ? project.EndDate.Value.ToString("yyyy-MM")
                                : evalTime.ToString("yyyy-MM");
                            _repo.InsertExpirySnapshotHook(project.MaDuAn, periodLabel, actor);
                            _repo.WriteAuditLog(new AuditLogDto
                            {
                                UserName = actor,
                                MaDuAn = project.MaDuAn,
                                ActionCode = "LIFECYCLE_EXPIRED_SNAPSHOT_QUEUED",
                                TargetType = "BVTL_DU_AN_SNAPSHOT",
                                TargetId = project.MaDuAn,
                                DetailRedacted = $"PeriodLabel={periodLabel}; SnapshotType=EXPIRED_AUTO_PENDING",
                                CreatedDate = evalTime
                            });

                            result.SnapshotsQueued++;
                            result.Items.Add(new LifecycleTransitionItem
                            {
                                MaDuAn = project.MaDuAn,
                                TenDuAn = project.TenDuAn,
                                OldStatus = oldStatus,
                                NewStatus = newStatus,
                                DaysUntilExpiry = validity.DaysUntilExpiry,
                                ActionTaken = "SNAPSHOT_QUEUED",
                                Detail = $"Queued EXPIRED_AUTO_PENDING ({periodLabel})"
                            });
                        }
                    }
                    catch (Exception exProject)
                    {
                        string err = $"{project.MaDuAn}: {exProject.Message}";
                        result.Errors.Add(err);
                        log.Error("[LifecycleWatchdog] Lỗi xử lý dự án " + err, exProject);
                    }
                }
            }

            return result;
        }
    }
}
