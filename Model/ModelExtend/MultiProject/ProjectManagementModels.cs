using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class ProjectOperationResult<T>
    {
        public bool Success { get; set; }
        public string ErrorCode { get; set; }
        public string Message { get; set; }
        public T Data { get; set; }

        public static ProjectOperationResult<T> Ok(T data, string message = "Thành công.")
        {
            return new ProjectOperationResult<T>
            {
                Success = true,
                ErrorCode = null,
                Message = message,
                Data = data
            };
        }

        public static ProjectOperationResult<T> Fail(string errorCode, string message)
        {
            return new ProjectOperationResult<T>
            {
                Success = false,
                ErrorCode = errorCode,
                Message = message,
                Data = default(T)
            };
        }
    }

    public class ProjectUpsertRequest
    {
        public string MaDuAn { get; set; }
        public string TenDuAn { get; set; }
        public string ProjectType { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int? DurationMonths { get; set; }
        public int GracePeriodDays { get; set; } = 30;
        public string LifecycleStatus { get; set; }
        public bool AutoPauseSyncOnExpire { get; set; } = true;
        public bool ReadOnlyOnExpire { get; set; } = true;
        public DateTime? ArchiveAccessUntil { get; set; }
        public bool MaskPiiAfterExpiry { get; set; } = false;
        public string UnitMappingMode { get; set; }
        public string UnitMappingField { get; set; }
        public byte? PeriodStartDay { get; set; }
        public string ThemeColor { get; set; }
        public string LogoUrl { get; set; }
        public long? OwnerUserId { get; set; }
        public string Description { get; set; }
    }

    public class ProjectExtendRequest
    {
        public string MaDuAn { get; set; }
        public int? AddedMonths { get; set; }
        public DateTime? NewEndDate { get; set; }
        public string DecisionRef { get; set; }
        public string Reason { get; set; }
    }

    public class ProjectStatusChangeRequest
    {
        public string MaDuAn { get; set; }
        public string TargetStatus { get; set; }
        public string Reason { get; set; }
    }

    public class ProjectFeatureFlagUpdateRequest
    {
        public string MaDuAn { get; set; }
        public string FlagCode { get; set; }
        public bool IsEnabled { get; set; }
    }

    public class ProjectMetricsDto
    {
        public string MaDuAn { get; set; }
        public int ApiCount { get; set; }
        public int ActiveApiCount { get; set; }
        public int UserCount { get; set; }
        public DateTime? LastSyncAt { get; set; }
        public string LastSyncStatus { get; set; }
    }

    public class ProjectPortfolioItemDto
    {
        public DuAnV2Dto Project { get; set; }
        public ProjectValidityResult Validity { get; set; }
        public ProjectMetricsDto Metrics { get; set; }
    }

    public class ProjectPortfolioSummaryDto
    {
        public int TotalProjects { get; set; }
        public int ActiveCount { get; set; }
        public int ExpiringSoonCount { get; set; }
        public int GracePeriodCount { get; set; }
        public int ExpiredCount { get; set; }
        public int SuspendedCount { get; set; }
        public int ArchivedCount { get; set; }
        public int DraftCount { get; set; }
        public List<ProjectPortfolioItemDto> Items { get; set; } = new List<ProjectPortfolioItemDto>();
    }

    public class ProjectDetailDto
    {
        public DuAnV2Dto Project { get; set; }
        public ProjectValidityResult Validity { get; set; }
        public ProjectMetricsDto Metrics { get; set; }
        public List<DuAnFeatureFlagDto> FeatureFlags { get; set; } = new List<DuAnFeatureFlagDto>();
        public List<DuAnGiaHanLogDto> RenewalHistory { get; set; } = new List<DuAnGiaHanLogDto>();
    }
}
