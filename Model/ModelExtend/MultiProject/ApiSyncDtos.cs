using System;

namespace Model.ModelExtend.MultiProject
{
    public class ApiV2Dto
    {
        public int Api_Id { get; set; }
        public string MaDuAn { get; set; }
        public string TokenApi { get; set; }
        public string BaseServerUrl { get; set; }
        public string FormNames { get; set; }
        public string FilterLogic { get; set; }
        public bool ExportDataAccessGroups { get; set; } = false;
        public int TimeoutSeconds { get; set; } = 120;
        public int MaxRetries { get; set; } = 3;
        public bool IsTokenEncrypted { get; set; } = false;
        public string TokenKeyVersion { get; set; }
        public DateTime? TokenLastUpdatedAt { get; set; }
        public string TokenMaskedPreview { get; set; }
        public string LastSyncStatus { get; set; }
        public int? LastRecordCount { get; set; }
    }

    public class ApiSyncLogDto
    {
        public long Id { get; set; }
        public int? Api_Id { get; set; }
        public string Api_Code { get; set; }
        public string MaDuAn { get; set; }
        public string TriggerType { get; set; }
        public string TriggeredBy { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? EndedAt { get; set; }
        public int? HttpStatus { get; set; }
        public int? RecordsFetched { get; set; }
        public int? RecordsInserted { get; set; }
        public int? RecordsUpdated { get; set; }
        public int? DqWarnings { get; set; }
        public int? DqErrors { get; set; }
        public string Status { get; set; }
        public string MessageRedacted { get; set; }
    }

    public class ApiFieldMappingDto
    {
        public int Id { get; set; }
        public int? Api_Id { get; set; }
        public string MaDuAn { get; set; }
        public string SourceField { get; set; }
        public string TargetColumn { get; set; }
        public string TransformRule { get; set; }
        public bool IsRequired { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
