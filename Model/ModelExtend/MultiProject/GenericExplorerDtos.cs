using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class ProjectUnitDto
    {
        public string MaDuAn { get; set; }
        public string UnitCode { get; set; }
        public string UnitName { get; set; }
        public string CityCode { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime? CreatedAt { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
    }

    public class ProjectUnitScopeResult
    {
        public string MaDuAn { get; set; }
        public bool IsUnrestricted { get; set; }
        public bool IsDenied { get; set; }
        public string DenyReason { get; set; }
        public List<string> AllowedUnits { get; set; } = new List<string>();
    }

    public class PagedRawRecordsResult
    {
        public int TotalRows { get; set; }
        public List<RedcapRawRecordDto> Rows { get; set; } = new List<RedcapRawRecordDto>();
    }

    public class GenericExplorerColumnDto
    {
        public string FieldName { get; set; }
        public string FieldLabel { get; set; }
        public string FieldType { get; set; }
        public string FormName { get; set; }
        public string ChoicesJson { get; set; }
        public bool IsIdentifier { get; set; }
        public int? FieldOrder { get; set; }
    }

    public class GenericExplorerRowDto
    {
        public long Id { get; set; }
        public int? ApiId { get; set; }
        public string RecordId { get; set; }
        public string EventName { get; set; }
        public string RepeatInstrument { get; set; }
        public int RepeatInstance { get; set; }
        public string Dag { get; set; }
        public string ResolvedUnit { get; set; }
        public string FormCompleteStatus { get; set; }
        public DateTime? SyncedAt { get; set; }
        public string PayloadJson { get; set; }
        public Dictionary<string, string> Values { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public class GenericExplorerQuery
    {
        public string MaDuAn { get; set; }
        public int? ApiId { get; set; }
        public string Keyword { get; set; }
        public string SearchField { get; set; }
        public string FormFilter { get; set; }
        public string SelectedFields { get; set; }
        public bool ShowLabels { get; set; } = true;
        public string UnitFilter { get; set; }
        public List<string> AllowedUnits { get; set; }
        public string CompleteStatus { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class GenericExplorerPageResult
    {
        public string MaDuAn { get; set; }
        public int? ApiId { get; set; }
        public string ProjectType { get; set; }
        public string UnitMappingMode { get; set; }
        public int TotalRows { get; set; }
        public int PageIndex { get; set; }
        public int PageSize { get; set; }
        public bool ShowLabels { get; set; } = true;
        public int ExportRowLimit { get; set; } = 5000;
        public bool ExportCsvRecommended { get; set; }
        public List<GenericExplorerColumnDto> Columns { get; set; } = new List<GenericExplorerColumnDto>();
        public List<string> AvailableForms { get; set; } = new List<string>();
        public List<GenericExplorerRowDto> Rows { get; set; } = new List<GenericExplorerRowDto>();
        public List<string> AvailableUnits { get; set; } = new List<string>();
        public List<ApiRegistryItemDto> AvailableApis { get; set; } = new List<ApiRegistryItemDto>();
    }

    public class ProjectFreshnessDto
    {
        public string MaDuAn { get; set; }
        public DateTime? LastSyncTime { get; set; }
        public string LastSyncStatus { get; set; }
        public double? HoursSinceSync { get; set; }
        public string FreshnessLevel { get; set; }
        public int ActiveApiCount { get; set; }
        public int RawRecordCount { get; set; }
    }

    public class ProjectNotificationItemDto
    {
        public string Id { get; set; }
        public string MaDuAn { get; set; }
        public string Category { get; set; }
        public string Severity { get; set; }
        public string Title { get; set; }
        public string Message { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class MatrixExcelImportResultDto
    {
        public int ImportedCount { get; set; }
        public int SkippedCount { get; set; }
        public int ErrorCount { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
    }
}
