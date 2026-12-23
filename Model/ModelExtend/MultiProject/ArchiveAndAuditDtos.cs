using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public static class SnapshotTypes
    {
        public const string ExpiredAutoPending = "EXPIRED_AUTO_PENDING";
        public const string ExpiredFrozen = "EXPIRED_FROZEN";
        public const string ManualSnapshot = "MANUAL_SNAPSHOT";
        public const string FinalArchive = "FINAL_ARCHIVE";
    }

    public class SnapshotCreateRequest
    {
        public string MaDuAn { get; set; }
        public string SnapshotType { get; set; }
        public string PeriodLabel { get; set; }
        public bool ForceMaskPii { get; set; }
    }

    public class SnapshotDownloadResult
    {
        public long SnapshotId { get; set; }
        public string MaDuAn { get; set; }
        public string FileName { get; set; }
        public string ContentType { get; set; }
        public byte[] ContentBytes { get; set; }
        public string Sha256Hash { get; set; }
    }

    public class SnapshotProcessPendingResult
    {
        public int PendingFound { get; set; }
        public int Processed { get; set; }
        public int Failed { get; set; }
        public List<string> Messages { get; set; } = new List<string>();
    }

    public class AuditLogFilterRequest
    {
        public string MaDuAn { get; set; }
        public string ActionCode { get; set; }
        public string UserName { get; set; }
        public string Keyword { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 30;
    }

    public class AuditLogPagedResult
    {
        public List<AuditLogDto> Items { get; set; } = new List<AuditLogDto>();
        public int TotalRows { get; set; }
        public int PageIndex { get; set; }
        public int PageSize { get; set; }
        public int TotalPages { get; set; }
        public List<string> AvailableActionCodes { get; set; } = new List<string>();
    }

    public class SnapshotManifest
    {
        public string SchemaVersion { get; set; } = "DAS-MP-v2";
        public string MaDuAn { get; set; }
        public string TenDuAn { get; set; }
        public string ProjectType { get; set; }
        public string LifecycleStatus { get; set; }
        public string SnapshotType { get; set; }
        public string PeriodLabel { get; set; }
        public bool MaskPiiApplied { get; set; }
        public string GeneratedBy { get; set; }
        public DateTime GeneratedAtUtc { get; set; }
        public int ApiCount { get; set; }
        public int UserAssignmentCount { get; set; }
        public int DataDictionaryFieldCount { get; set; }
        public int RawRecordCount { get; set; }
        public int SyncLogCount { get; set; }
        public int AuditLogCount { get; set; }
        public Dictionary<string, string> FileChecksumsSha256 { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }
}
