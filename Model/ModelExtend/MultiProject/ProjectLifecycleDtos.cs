using System;

namespace Model.ModelExtend.MultiProject
{
    public class DuAnV2Dto
    {
        public string MaDuAn { get; set; }
        public string TenDuAn { get; set; }
        public bool IsActive { get; set; } = true;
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
        public string CreatedBy { get; set; }
        public DateTime? CreatedDate { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public DateTime? ArchivedAt { get; set; }
    }

    public class DuAnGiaHanLogDto
    {
        public int Id { get; set; }
        public string MaDuAn { get; set; }
        public DateTime? OldEndDate { get; set; }
        public DateTime? NewEndDate { get; set; }
        public int? AddedMonths { get; set; }
        public string DecisionRef { get; set; }
        public string Reason { get; set; }
        public string ExtendedBy { get; set; }
        public DateTime? ExtendedDate { get; set; }
    }

    public class DuAnFeatureFlagDto
    {
        public int Id { get; set; }
        public string MaDuAn { get; set; }
        public string FlagCode { get; set; }
        public bool IsEnabled { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
    }

    public class DuAnNotifyCfgDto
    {
        public int Id { get; set; }
        public string MaDuAn { get; set; }
        public string Channel { get; set; }
        public string TargetRef { get; set; }
        public string SecretRefKey { get; set; }
        public bool IsEnabled { get; set; } = true;
        public int? CooldownMinutes { get; set; }
        public DateTime? LastSentAt { get; set; }
    }

    public class DuAnSnapshotDto
    {
        public long Id { get; set; }
        public string MaDuAn { get; set; }
        public string SnapshotType { get; set; }
        public string PeriodLabel { get; set; }
        public string FilePath { get; set; }
        public string Sha256Hash { get; set; }
        public long? FileSizeBytes { get; set; }
        public string CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
