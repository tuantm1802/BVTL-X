using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class RedcapApiRequestOptions
    {
        public string Url { get; set; }
        public string Token { get; set; }
        public string ReportId { get; set; }
        public string FormNames { get; set; }
        public string FilterLogic { get; set; }
        public bool ExportDataAccessGroups { get; set; }
        public string RawOrLabel { get; set; } = "label";
        public int TimeoutSeconds { get; set; } = 120;
        public int MaxRetries { get; set; } = 3;
        public string ExportMode { get; set; }
        public string RecordIdField { get; set; }
        public List<string> Fields { get; set; }
        public List<string> Records { get; set; }
        public List<string> Events { get; set; }
        public string DateRangeBegin { get; set; }
        public bool KeysOnly { get; set; }
    }

    public class ApiUpsertRequest
    {
        public int Api_Id { get; set; }
        public string Api_Code { get; set; }
        public string MaDuAn { get; set; }
        public string NameSyncdata { get; set; }
        public string HrefApi { get; set; }
        public string BaseServerUrl { get; set; }
        public string TypeApi { get; set; }
        public string PlainTokenApi { get; set; }
        public string TableNameSaveData { get; set; }
        public bool IsActive { get; set; } = true;
        public string ReportId { get; set; }
        public int? TimeReCall { get; set; }
        public string FormNames { get; set; }
        public string FilterLogic { get; set; }
        public bool ExportDataAccessGroups { get; set; }
        public int TimeoutSeconds { get; set; } = 120;
        public int MaxRetries { get; set; } = 3;
        public string RawOrLabel { get; set; }
        public string ExportMode { get; set; }
    }

    /// <summary>
    /// DTO an toàn để trả về API Registry UI — tuyệt đối KHÔNG chứa TokenApi plaintext hoặc ciphertext.
    /// </summary>
    public class ApiRegistryItemDto
    {
        public int Api_Id { get; set; }
        public string Api_Code { get; set; }
        public string MaDuAn { get; set; }
        public string NameSyncdata { get; set; }
        public string HrefApi { get; set; }
        public string BaseServerUrl { get; set; }
        public string TypeApi { get; set; }
        public string TableNameSaveData { get; set; }
        public bool IsActive { get; set; }
        public string ReportId { get; set; }
        public int? TimeReCall { get; set; }
        public string FormNames { get; set; }
        public string FilterLogic { get; set; }
        public bool ExportDataAccessGroups { get; set; }
        public int TimeoutSeconds { get; set; }
        public int MaxRetries { get; set; }
        public bool IsTokenEncrypted { get; set; }
        public string TokenKeyVersion { get; set; }
        public DateTime? TokenLastUpdatedAt { get; set; }
        public string TokenMaskedPreview { get; set; }
        public string LastSyncStatus { get; set; }
        public int? LastRecordCount { get; set; }
        public string RawOrLabel { get; set; }
        public string ExportMode { get; set; }
    }

    /// <summary>
    /// Projection nội bộ giữa Repository và Service — giữ TokenApi để giải mã/kiểm tra kết nối.
    /// KHÔNG trả trực tiếp ra Controller/JSON.
    /// </summary>
    public class ApiStoredRecordDto
    {
        public int Api_Id { get; set; }
        public string Api_Code { get; set; }
        public string MaDuAn { get; set; }
        public string NameSyncdata { get; set; }
        public string HrefApi { get; set; }
        public string BaseServerUrl { get; set; }
        public string TypeApi { get; set; }
        public string TokenApi { get; set; }
        public string TableNameSaveData { get; set; }
        public bool IsActive { get; set; }
        public string ReportId { get; set; }
        public int? TimeReCall { get; set; }
        public string FormNames { get; set; }
        public string FilterLogic { get; set; }
        public bool ExportDataAccessGroups { get; set; }
        public int TimeoutSeconds { get; set; }
        public int MaxRetries { get; set; }
        public bool IsTokenEncrypted { get; set; }
        public string TokenKeyVersion { get; set; }
        public DateTime? TokenLastUpdatedAt { get; set; }
        public string TokenMaskedPreview { get; set; }
        public string LastSyncStatus { get; set; }
        public int? LastRecordCount { get; set; }
        public string RawOrLabel { get; set; }
        public string ExportMode { get; set; }
        public int BatchSize { get; set; } = 500;
        public bool IncrementalEnabled { get; set; }
        public DateTime? IncrementalCursor { get; set; }
        public DateTime? LastFullSyncAt { get; set; }
    }

    public class ApiConnectionTestResult
    {
        public bool Success { get; set; }
        public int HttpStatus { get; set; }
        public long LatencyMs { get; set; }
        public string RedcapVersion { get; set; }
        public string ProjectTitle { get; set; }
        public int? FieldCount { get; set; }
        public string MessageRedacted { get; set; }
    }

    public class SchemaDriftItemDto
    {
        public string FieldName { get; set; }
        public string FormName { get; set; }
        public string ChangeType { get; set; }
        public string OldSummary { get; set; }
        public string NewSummary { get; set; }
    }

    public class MetadataSyncResultDto
    {
        public int Api_Id { get; set; }
        public string MaDuAn { get; set; }
        public int DictVersion { get; set; }
        public int TotalFields { get; set; }
        public int AddedCount { get; set; }
        public int RemovedCount { get; set; }
        public int ModifiedCount { get; set; }
        public bool HasDrift { get; set; }
        public List<SchemaDriftItemDto> DriftItems { get; set; } = new List<SchemaDriftItemDto>();
    }

    /// <summary>
    /// Dòng import hàng loạt API (Excel/CSV) — TUYỆT ĐỐI KHÔNG chứa trường token.
    /// </summary>
    public class ApiBulkImportRowDto
    {
        public int RowNumber { get; set; }
        public string MaDuAn { get; set; }
        public string Api_Code { get; set; }
        public string NameSyncdata { get; set; }
        public string HrefApi { get; set; }
        public string ExportMode { get; set; }
        public string FormNames { get; set; }
        public string ReportId { get; set; }
        public string FilterLogic { get; set; }
        public int? TimeReCall { get; set; }
        public bool? IsActive { get; set; }
    }

    public class ApiBulkImportResultDto
    {
        public int TotalRows { get; set; }
        public int CreatedCount { get; set; }
        public int UpdatedCount { get; set; }
        public int SkippedCount { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
        public List<string> Warnings { get; set; } = new List<string>();
    }
}
