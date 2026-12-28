using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Data.MultiProject
{
    public class ProjectManagementService : IProjectManagementService
    {
        private static readonly Regex ProjectCodeRegex = new Regex("^[A-Za-z0-9_-]{2,50}$", RegexOptions.Compiled);
        private static readonly Regex FlagCodeRegex = new Regex("^[A-Z0-9_]{2,80}$", RegexOptions.Compiled);

        private static readonly HashSet<string> ValidProjectTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ProjectType.DreamH,
            ProjectType.Legacy,
            ProjectType.GenericRedcap
        };

        private static readonly HashSet<string> ValidUnitMappingModes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            UnitMappingMode.Dag,
            UnitMappingMode.FieldName,
            UnitMappingMode.None
        };

        private static readonly HashSet<string> AllowedStatusTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            LifecycleStatus.Active,
            LifecycleStatus.Suspended,
            LifecycleStatus.Archived
        };

        private readonly IProjectManagementRepository _repo;
        private readonly IProjectValidityService _validityService;

        public ProjectManagementService(
            IProjectManagementRepository repo = null,
            IProjectValidityService validityService = null)
        {
            _repo = repo ?? new ProjectManagementRepository();
            _validityService = validityService ?? new ProjectValidityService();
        }

        public ProjectPortfolioSummaryDto GetPortfolio(bool isAdmin, DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            var projects = _repo.GetAllProjects() ?? new List<DuAnV2Dto>();
            var metricsMap = (_repo.GetAllProjectMetrics() ?? new List<ProjectMetricsDto>())
                .Where(m => !string.IsNullOrWhiteSpace(m.MaDuAn))
                .ToDictionary(m => m.MaDuAn.Trim(), StringComparer.OrdinalIgnoreCase);

            var summary = new ProjectPortfolioSummaryDto();
            var items = new List<ProjectPortfolioItemDto>();

            foreach (var p in projects)
            {
                var validity = _validityService.Evaluate(p, isAdmin, evalTime);
                ProjectMetricsDto metrics;
                if (p.MaDuAn == null || !metricsMap.TryGetValue(p.MaDuAn.Trim(), out metrics))
                {
                    metrics = new ProjectMetricsDto { MaDuAn = p.MaDuAn };
                }

                items.Add(new ProjectPortfolioItemDto
                {
                    Project = p,
                    Validity = validity,
                    Metrics = metrics
                });

                summary.TotalProjects++;
                switch (validity.EffectiveLifecycleStatus)
                {
                    case LifecycleStatus.Active:
                        summary.ActiveCount++;
                        break;
                    case LifecycleStatus.ExpiringSoon:
                        summary.ExpiringSoonCount++;
                        break;
                    case LifecycleStatus.GracePeriod:
                        summary.GracePeriodCount++;
                        break;
                    case LifecycleStatus.Expired:
                        summary.ExpiredCount++;
                        break;
                    case LifecycleStatus.Suspended:
                        summary.SuspendedCount++;
                        break;
                    case LifecycleStatus.Archived:
                        summary.ArchivedCount++;
                        break;
                    case LifecycleStatus.Draft:
                        summary.DraftCount++;
                        break;
                }
            }

            summary.Items = items
                .OrderBy(i => GetLifecycleSortRank(i.Validity != null ? i.Validity.EffectiveLifecycleStatus : null))
                .ThenBy(i => i.Project != null ? i.Project.MaDuAn : string.Empty, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return summary;
        }

        public ProjectOperationResult<ProjectDetailDto> GetProjectDetail(string maDuAn, bool isAdmin, DateTime? now = null)
        {
            if (string.IsNullOrWhiteSpace(maDuAn))
                return ProjectOperationResult<ProjectDetailDto>.Fail("INVALID_CODE", "Mã dự án không hợp lệ.");

            var project = _repo.GetProjectByCode(maDuAn.Trim());
            if (project == null)
                return ProjectOperationResult<ProjectDetailDto>.Fail("PROJECT_NOT_FOUND", "Không tìm thấy dự án.");

            var detail = new ProjectDetailDto
            {
                Project = project,
                Validity = _validityService.Evaluate(project, isAdmin, now ?? DateTime.Now),
                Metrics = _repo.GetProjectMetrics(project.MaDuAn) ?? new ProjectMetricsDto { MaDuAn = project.MaDuAn },
                FeatureFlags = _repo.GetFeatureFlags(project.MaDuAn) ?? new List<DuAnFeatureFlagDto>(),
                RenewalHistory = _repo.GetRenewalHistory(project.MaDuAn) ?? new List<DuAnGiaHanLogDto>()
            };

            return ProjectOperationResult<ProjectDetailDto>.Ok(detail);
        }

        public ProjectOperationResult<DuAnV2Dto> CreateProject(
            ProjectUpsertRequest request,
            string actorUserName,
            long? actorUserId,
            string ipAddress,
            DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            var validationError = ValidateUpsertRequest(request, true);
            if (validationError != null)
                return validationError;

            var code = request.MaDuAn.Trim().ToUpperInvariant();
            if (_repo.GetProjectByCode(code) != null)
                return ProjectOperationResult<DuAnV2Dto>.Fail("DUPLICATE_PROJECT_CODE", "Mã dự án đã tồn tại: " + code);

            var startDate = request.StartDate ?? evalTime.Date;
            DateTime? endDate = request.EndDate;
            int? durationMonths = request.DurationMonths;

            if (endDate == null && durationMonths.HasValue)
            {
                endDate = startDate.AddMonths(durationMonths.Value);
            }
            if (endDate.HasValue && endDate.Value < startDate)
            {
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_DATE_RANGE", "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");
            }

            var projectType = NormalizeProjectType(request.ProjectType);
            var unitMode = NormalizeUnitMappingMode(request.UnitMappingMode, projectType);
            var initialStatus = NormalizeCreateLifecycleStatus(request.LifecycleStatus);

            var dto = new DuAnV2Dto
            {
                MaDuAn = code,
                TenDuAn = request.TenDuAn.Trim(),
                IsActive = !string.Equals(initialStatus, LifecycleStatus.Suspended, StringComparison.OrdinalIgnoreCase)
                           && !string.Equals(initialStatus, LifecycleStatus.Archived, StringComparison.OrdinalIgnoreCase),
                ProjectType = projectType,
                StartDate = startDate,
                EndDate = endDate,
                DurationMonths = durationMonths,
                GracePeriodDays = request.GracePeriodDays,
                LifecycleStatus = initialStatus,
                AutoPauseSyncOnExpire = request.AutoPauseSyncOnExpire,
                ReadOnlyOnExpire = request.ReadOnlyOnExpire,
                ArchiveAccessUntil = request.ArchiveAccessUntil,
                MaskPiiAfterExpiry = request.MaskPiiAfterExpiry,
                UnitMappingMode = unitMode,
                UnitMappingField = string.IsNullOrWhiteSpace(request.UnitMappingField) ? null : request.UnitMappingField.Trim(),
                ThemeColor = string.IsNullOrWhiteSpace(request.ThemeColor) ? null : request.ThemeColor.Trim(),
                LogoUrl = string.IsNullOrWhiteSpace(request.LogoUrl) ? null : request.LogoUrl.Trim(),
                OwnerUserId = request.OwnerUserId,
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                CreatedBy = actorUserName,
                CreatedDate = evalTime,
                UpdatedBy = actorUserName,
                UpdatedDate = evalTime,
                ArchivedAt = string.Equals(initialStatus, LifecycleStatus.Archived, StringComparison.OrdinalIgnoreCase) ? (DateTime?)evalTime : null
            };

            _repo.InsertProject(dto);

            if (string.Equals(projectType, ProjectType.GenericRedcap, StringComparison.OrdinalIgnoreCase))
            {
                _repo.UpsertFeatureFlag(new DuAnFeatureFlagDto
                {
                    MaDuAn = code,
                    FlagCode = FeatureFlagCode.DataQuality,
                    IsEnabled = true,
                    UpdatedBy = actorUserName,
                    UpdatedDate = evalTime
                });
            }

            WriteAudit(actorUserId, actorUserName, code, "PROJECT_CREATE", code,
                string.Format("Type={0};Duration={1};EndDate={2:yyyy-MM-dd}", dto.ProjectType, dto.DurationMonths, dto.EndDate),
                ipAddress, evalTime);

            return ProjectOperationResult<DuAnV2Dto>.Ok(dto, "Tạo dự án thành công.");
        }

        public ProjectOperationResult<DuAnV2Dto> UpdateProject(
            ProjectUpsertRequest request,
            string actorUserName,
            long? actorUserId,
            string ipAddress,
            DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            var validationError = ValidateUpsertRequest(request, false);
            if (validationError != null)
                return validationError;

            var code = request.MaDuAn.Trim();
            var existing = _repo.GetProjectByCode(code);
            if (existing == null)
                return ProjectOperationResult<DuAnV2Dto>.Fail("PROJECT_NOT_FOUND", "Không tìm thấy dự án: " + code);

            var startDate = request.StartDate ?? existing.StartDate;
            var endDate = request.EndDate ?? existing.EndDate;
            var durationMonths = request.DurationMonths ?? existing.DurationMonths;

            if (request.EndDate == null && request.DurationMonths.HasValue && startDate.HasValue && request.StartDate.HasValue)
            {
                endDate = startDate.Value.AddMonths(request.DurationMonths.Value);
            }
            if (startDate.HasValue && endDate.HasValue && endDate.Value < startDate.Value)
            {
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_DATE_RANGE", "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");
            }

            existing.TenDuAn = request.TenDuAn.Trim();
            existing.ProjectType = string.IsNullOrWhiteSpace(request.ProjectType)
                ? existing.ProjectType
                : NormalizeProjectType(request.ProjectType);
            existing.StartDate = startDate;
            existing.EndDate = endDate;
            existing.DurationMonths = durationMonths;
            existing.GracePeriodDays = request.GracePeriodDays;
            existing.AutoPauseSyncOnExpire = request.AutoPauseSyncOnExpire;
            existing.ReadOnlyOnExpire = request.ReadOnlyOnExpire;
            existing.ArchiveAccessUntil = request.ArchiveAccessUntil;
            existing.MaskPiiAfterExpiry = request.MaskPiiAfterExpiry;
            existing.UnitMappingMode = string.IsNullOrWhiteSpace(request.UnitMappingMode)
                ? existing.UnitMappingMode
                : NormalizeUnitMappingMode(request.UnitMappingMode, existing.ProjectType);
            existing.UnitMappingField = string.IsNullOrWhiteSpace(request.UnitMappingField) ? null : request.UnitMappingField.Trim();
            existing.ThemeColor = string.IsNullOrWhiteSpace(request.ThemeColor) ? null : request.ThemeColor.Trim();
            existing.LogoUrl = string.IsNullOrWhiteSpace(request.LogoUrl) ? null : request.LogoUrl.Trim();
            existing.OwnerUserId = request.OwnerUserId;
            existing.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            existing.UpdatedBy = actorUserName;
            existing.UpdatedDate = evalTime;

            _repo.UpdateProject(existing);

            WriteAudit(actorUserId, actorUserName, existing.MaDuAn, "PROJECT_UPDATE", existing.MaDuAn,
                string.Format("TenDuAn={0};EndDate={1:yyyy-MM-dd};GraceDays={2};MaskPii={3}",
                    existing.TenDuAn, existing.EndDate, existing.GracePeriodDays, existing.MaskPiiAfterExpiry),
                ipAddress, evalTime);

            return ProjectOperationResult<DuAnV2Dto>.Ok(existing, "Cập nhật dự án thành công.");
        }

        public ProjectOperationResult<DuAnV2Dto> ExtendProject(
            ProjectExtendRequest request,
            string actorUserName,
            long? actorUserId,
            string ipAddress,
            DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            if (request == null || string.IsNullOrWhiteSpace(request.MaDuAn))
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_CODE", "Mã dự án không được để trống.");

            var existing = _repo.GetProjectByCode(request.MaDuAn.Trim());
            if (existing == null)
                return ProjectOperationResult<DuAnV2Dto>.Fail("PROJECT_NOT_FOUND", "Không tìm thấy dự án.");

            var oldEndDate = existing.EndDate;
            DateTime newEndDate;
            int? addedMonths = null;

            if (request.NewEndDate.HasValue)
            {
                newEndDate = request.NewEndDate.Value.Date;
                if (newEndDate <= evalTime.Date)
                    return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_END_DATE", "Ngày kết thúc mới phải sau ngày hiện tại.");
                if (oldEndDate.HasValue && newEndDate <= oldEndDate.Value.Date)
                    return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_END_DATE", "Ngày kết thúc mới phải lớn hơn ngày kết thúc hiện tại.");
            }
            else if (request.AddedMonths.HasValue)
            {
                if (request.AddedMonths.Value < 1 || request.AddedMonths.Value > 120)
                    return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_DURATION", "Số tháng gia hạn phải từ 1 đến 120.");

                addedMonths = request.AddedMonths.Value;
                var baseDate = (oldEndDate.HasValue && oldEndDate.Value.Date >= evalTime.Date)
                    ? oldEndDate.Value.Date
                    : evalTime.Date;
                newEndDate = baseDate.AddMonths(addedMonths.Value);
            }
            else
            {
                return ProjectOperationResult<DuAnV2Dto>.Fail("MISSING_EXTENSION_VALUE", "Vui lòng chọn số tháng gia hạn hoặc ngày kết thúc mới.");
            }

            existing.EndDate = newEndDate;
            existing.DurationMonths = (existing.DurationMonths ?? 0) + (addedMonths ?? 0);
            if (!request.AddedMonths.HasValue && existing.DurationMonths == 0)
            {
                existing.DurationMonths = null;
            }
            existing.LifecycleStatus = LifecycleStatus.Active;
            existing.IsActive = true;
            existing.ArchivedAt = null;
            existing.UpdatedBy = actorUserName;
            existing.UpdatedDate = evalTime;

            _repo.UpdateProject(existing);

            _repo.InsertRenewalLog(new DuAnGiaHanLogDto
            {
                MaDuAn = existing.MaDuAn,
                OldEndDate = oldEndDate,
                NewEndDate = newEndDate,
                AddedMonths = addedMonths,
                DecisionRef = string.IsNullOrWhiteSpace(request.DecisionRef) ? null : request.DecisionRef.Trim(),
                Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
                ExtendedBy = actorUserName,
                ExtendedDate = evalTime
            });

            WriteAudit(actorUserId, actorUserName, existing.MaDuAn, "PROJECT_EXTEND", existing.MaDuAn,
                string.Format("OldEnd={0:yyyy-MM-dd};NewEnd={1:yyyy-MM-dd};AddedMonths={2};Ref={3}",
                    oldEndDate, newEndDate, addedMonths, request.DecisionRef),
                ipAddress, evalTime);

            return ProjectOperationResult<DuAnV2Dto>.Ok(existing, "Gia hạn dự án thành công.");
        }

        public ProjectOperationResult<DuAnV2Dto> ChangeProjectStatus(
            ProjectStatusChangeRequest request,
            string actorUserName,
            long? actorUserId,
            string ipAddress,
            DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            if (request == null || string.IsNullOrWhiteSpace(request.MaDuAn))
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_CODE", "Mã dự án không được để trống.");

            if (string.IsNullOrWhiteSpace(request.TargetStatus) || !AllowedStatusTargets.Contains(request.TargetStatus.Trim()))
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_STATUS", "Trạng thái đích chỉ hỗ trợ Active, Suspended hoặc Archived.");

            var normalizedTarget = AllowedStatusTargets.First(s => string.Equals(s, request.TargetStatus.Trim(), StringComparison.OrdinalIgnoreCase));
            bool requiresReason = normalizedTarget == LifecycleStatus.Suspended || normalizedTarget == LifecycleStatus.Archived;
            if (requiresReason && string.IsNullOrWhiteSpace(request.Reason))
                return ProjectOperationResult<DuAnV2Dto>.Fail("REASON_REQUIRED", "Bắt buộc nhập lý do khi tạm dừng hoặc lưu trữ dự án.");

            var existing = _repo.GetProjectByCode(request.MaDuAn.Trim());
            if (existing == null)
                return ProjectOperationResult<DuAnV2Dto>.Fail("PROJECT_NOT_FOUND", "Không tìm thấy dự án.");

            var oldStatus = existing.LifecycleStatus;
            existing.LifecycleStatus = normalizedTarget;
            existing.IsActive = normalizedTarget == LifecycleStatus.Active;
            existing.ArchivedAt = normalizedTarget == LifecycleStatus.Archived ? (DateTime?)evalTime : null;
            existing.UpdatedBy = actorUserName;
            existing.UpdatedDate = evalTime;

            _repo.UpdateProject(existing);

            WriteAudit(actorUserId, actorUserName, existing.MaDuAn, "PROJECT_STATUS_CHANGE", existing.MaDuAn,
                string.Format("From={0};To={1};Reason={2}", oldStatus, normalizedTarget, request.Reason),
                ipAddress, evalTime);

            return ProjectOperationResult<DuAnV2Dto>.Ok(existing, "Đã cập nhật trạng thái dự án thành " + normalizedTarget + ".");
        }

        public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn))
                return new List<DuAnFeatureFlagDto>();
            return _repo.GetFeatureFlags(maDuAn.Trim()) ?? new List<DuAnFeatureFlagDto>();
        }

        public ProjectOperationResult<DuAnFeatureFlagDto> SetFeatureFlag(
            ProjectFeatureFlagUpdateRequest request,
            string actorUserName,
            long? actorUserId,
            string ipAddress,
            DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            if (request == null || string.IsNullOrWhiteSpace(request.MaDuAn))
                return ProjectOperationResult<DuAnFeatureFlagDto>.Fail("INVALID_CODE", "Mã dự án không được để trống.");

            var flagCode = (request.FlagCode ?? string.Empty).Trim().ToUpperInvariant();
            if (!FlagCodeRegex.IsMatch(flagCode))
                return ProjectOperationResult<DuAnFeatureFlagDto>.Fail("INVALID_FLAG_CODE", "Mã feature flag không hợp lệ (chỉ A-Z, 0-9, _ độ dài 2-80).");

            var existing = _repo.GetProjectByCode(request.MaDuAn.Trim());
            if (existing == null)
                return ProjectOperationResult<DuAnFeatureFlagDto>.Fail("PROJECT_NOT_FOUND", "Không tìm thấy dự án.");

            var flag = new DuAnFeatureFlagDto
            {
                MaDuAn = existing.MaDuAn,
                FlagCode = flagCode,
                IsEnabled = request.IsEnabled,
                UpdatedBy = actorUserName,
                UpdatedDate = evalTime
            };

            _repo.UpsertFeatureFlag(flag);

            WriteAudit(actorUserId, actorUserName, existing.MaDuAn, "PROJECT_FLAG_UPDATE", flagCode,
                "IsEnabled=" + flag.IsEnabled, ipAddress, evalTime);

            return ProjectOperationResult<DuAnFeatureFlagDto>.Ok(flag, "Đã cập nhật feature flag.");
        }

        public List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn))
                return new List<DuAnGiaHanLogDto>();
            return _repo.GetRenewalHistory(maDuAn.Trim()) ?? new List<DuAnGiaHanLogDto>();
        }

        private ProjectOperationResult<DuAnV2Dto> ValidateUpsertRequest(ProjectUpsertRequest request, bool isCreate)
        {
            if (request == null)
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_REQUEST", "Dữ liệu dự án không được để trống.");

            if (string.IsNullOrWhiteSpace(request.MaDuAn) || !ProjectCodeRegex.IsMatch(request.MaDuAn.Trim()))
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_CODE", "Mã dự án chỉ gồm chữ, số, _, - (độ dài 2-50 ký tự).");

            if (string.IsNullOrWhiteSpace(request.TenDuAn))
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_NAME", "Tên dự án không được để trống.");

            if (request.GracePeriodDays < 0 || request.GracePeriodDays > 365)
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_GRACE_DAYS", "Số ngày ân hạn (GracePeriodDays) phải từ 0 đến 365.");

            if (request.DurationMonths.HasValue && (request.DurationMonths.Value < 1 || request.DurationMonths.Value > 120))
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_DURATION", "Thời hạn dự án (DurationMonths) phải từ 1 đến 120 tháng.");

            if ((isCreate || !string.IsNullOrWhiteSpace(request.ProjectType))
                && !string.IsNullOrWhiteSpace(request.ProjectType)
                && !ValidProjectTypes.Contains(request.ProjectType.Trim()))
            {
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_PROJECT_TYPE", "Loại dự án không hợp lệ (DREAMH, LEGACY, GENERIC_REDCAP).");
            }

            if (!string.IsNullOrWhiteSpace(request.UnitMappingMode)
                && !ValidUnitMappingModes.Contains(request.UnitMappingMode.Trim()))
            {
                return ProjectOperationResult<DuAnV2Dto>.Fail("INVALID_UNIT_MODE", "UnitMappingMode không hợp lệ (DAG, FieldName, None).");
            }

            return null;
        }

        private static string NormalizeProjectType(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return ProjectType.GenericRedcap;
            return ValidProjectTypes.First(t => string.Equals(t, raw.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static string NormalizeUnitMappingMode(string raw, string projectType)
        {
            if (!string.IsNullOrWhiteSpace(raw))
                return ValidUnitMappingModes.First(m => string.Equals(m, raw.Trim(), StringComparison.OrdinalIgnoreCase));

            return string.Equals(projectType, ProjectType.DreamH, StringComparison.OrdinalIgnoreCase)
                ? UnitMappingMode.Dag
                : UnitMappingMode.None;
        }

        private static string NormalizeCreateLifecycleStatus(string raw)
        {
            if (string.Equals(raw, LifecycleStatus.Draft, StringComparison.OrdinalIgnoreCase))
                return LifecycleStatus.Draft;
            if (string.Equals(raw, LifecycleStatus.Suspended, StringComparison.OrdinalIgnoreCase))
                return LifecycleStatus.Suspended;
            if (string.Equals(raw, LifecycleStatus.Archived, StringComparison.OrdinalIgnoreCase))
                return LifecycleStatus.Archived;
            return LifecycleStatus.Active;
        }

        private static int GetLifecycleSortRank(string status)
        {
            switch (status)
            {
                case LifecycleStatus.GracePeriod: return 1;
                case LifecycleStatus.ExpiringSoon: return 2;
                case LifecycleStatus.Active: return 3;
                case LifecycleStatus.Draft: return 4;
                case LifecycleStatus.Expired: return 5;
                case LifecycleStatus.Suspended: return 6;
                case LifecycleStatus.Archived: return 7;
                default: return 9;
            }
        }

        private void WriteAudit(long? userId, string userName, string maDuAn, string actionCode, string targetId, string detail, string ip, DateTime now)
        {
            _repo.WriteAuditLog(new AuditLogDto
            {
                UserId = userId,
                UserName = userName,
                MaDuAn = maDuAn,
                ActionCode = actionCode,
                TargetType = "PROJECT",
                TargetId = targetId,
                DetailRedacted = detail,
                IpAddress = ip,
                CreatedDate = now
            });
        }
    }
}
