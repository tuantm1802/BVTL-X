using System;

namespace Model.ModelExtend.MultiProject
{
    public enum ProjectAccessMode
    {
        Read,
        Write,
        Sync,
        Admin
    }

    public enum AccessSource
    {
        AssignmentTable,
        CsvFallback,
        Admin,
        None
    }

    public class ProjectValidityResult
    {
        public string MaDuAn { get; set; }
        public string RawLifecycleStatus { get; set; }
        public string EffectiveLifecycleStatus { get; set; }
        public bool CanRead { get; set; }
        public bool CanWrite { get; set; }
        public bool CanSync { get; set; }
        public bool IsReadOnly { get; set; }
        public bool IsExpired { get; set; }
        public bool ShouldMaskPii { get; set; }
        public int? DaysUntilExpiry { get; set; }
        public int? WarningMilestone { get; set; }
        public DateTime EvaluatedAt { get; set; }
        public string Reason { get; set; }
    }

    public class ProjectAccessResult
    {
        public bool CanAccess { get; set; }
        public string MaDuAn { get; set; }
        public string EffectiveRoleId { get; set; }
        public string EffectiveCityScopeMode { get; set; }
        public string EffectiveCustomCityCodes { get; set; }
        public bool CanRead { get; set; }
        public bool CanWrite { get; set; }
        public bool CanSync { get; set; }
        public string DenyReason { get; set; }
        public AccessSource AccessSource { get; set; }
        public ProjectValidityResult Validity { get; set; }
    }
}
