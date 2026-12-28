using System;

namespace Model.ModelExtend.MultiProject
{
    public class RedcapRawRecordDto
    {
        public long Id { get; set; }
        public string MaDuAn { get; set; }
        public int? Api_Id { get; set; }
        public string RecordId { get; set; }
        public string EventName { get; set; } = string.Empty;
        public string RepeatInstrument { get; set; } = string.Empty;
        public int RepeatInstance { get; set; } = 0;
        public string Dag { get; set; }
        public string UnitCode { get; set; }
        public string FormCompleteStatus { get; set; }
        public string PayloadJson { get; set; }
        public string PayloadHash { get; set; }
        public bool IsDeletedInSource { get; set; } = false;
        public DateTime? SyncedAt { get; set; }
    }

    public class RedcapBatchUpsertResult
    {
        public int Inserted { get; set; }
        public int Updated { get; set; }
        public int Skipped { get; set; }
        public bool UsedStoredProc { get; set; }
    }

    public class RedcapRecordValueDto
    {
        public long RawRecordId { get; set; }
        public string MaDuAn { get; set; }
        public int Api_Id { get; set; }
        public string FieldName { get; set; }
        public string ChoiceCode { get; set; } = string.Empty;
        public string ValueText { get; set; }
        public decimal? ValueNum { get; set; }
        public DateTime? ValueDate { get; set; }
    }

    public class RedcapValueRebuildResultDto
    {
        public string MaDuAn { get; set; }
        public int? ApiId { get; set; }
        public int RebuiltRecords { get; set; }
        public int InsertedValues { get; set; }
        public bool UsedStoredProc { get; set; }
        public bool SchemaReady { get; set; } = true;
        public string Message { get; set; }
    }

    public class RedcapDqIssueDto
    {
        public long Id { get; set; }
        public string MaDuAn { get; set; }
        public int Api_Id { get; set; }
        public long? RawRecordId { get; set; }
        public string RecordId { get; set; }
        public string FieldName { get; set; }
        public string RuleCode { get; set; }
        public string Severity { get; set; }
        public string MessageRedacted { get; set; }
        public string Status { get; set; } = "OPEN";
        public DateTime FirstDetectedAt { get; set; }
        public DateTime LastSeenAt { get; set; }
        public DateTime? ResolvedAt { get; set; }
    }

    public class RedcapDataDictionaryDto
    {
        public int Id { get; set; }
        public string MaDuAn { get; set; }
        public int? Api_Id { get; set; }
        public int? DictVersion { get; set; }
        public string FieldName { get; set; }
        public string FormName { get; set; }
        public string FieldType { get; set; }
        public string FieldLabel { get; set; }
        public string ChoicesJson { get; set; }
        public string ValidationType { get; set; }
        public string TextMin { get; set; }
        public string TextMax { get; set; }
        public bool? IsRequired { get; set; }
        public string BranchingLogic { get; set; }
        public DateTime? SyncedAt { get; set; }
        public int? FieldOrder { get; set; }
        public string SectionHeader { get; set; }
        public bool? IsIdentifier { get; set; }
        public string FieldAnnotation { get; set; }
        public string Source { get; set; }
    }

    public class RedcapIndicatorDefDto
    {
        public int Id { get; set; }
        public string MaDuAn { get; set; }
        public string IndicatorCode { get; set; }
        public string IndicatorName { get; set; }
        public string GroupByField { get; set; }
        public string FilterJson { get; set; }
        public int? DisplayOrder { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
