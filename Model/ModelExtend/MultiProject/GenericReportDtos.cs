using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class ReportDefDto
    {
        public int Id { get; set; }
        public string MaDuAn { get; set; }
        public string ReportCode { get; set; }
        public string ReportName { get; set; }
        public string SourceType { get; set; } = "INDICATORS";
        public string SqlViewName { get; set; }
        public string LayoutType { get; set; } = "TABLE";
        public string DefinitionJson { get; set; }
        public string PeriodType { get; set; } = "MONTH";
        public byte? PeriodStartDay { get; set; }
        public string TemplateFilePath { get; set; }
        public bool IsActive { get; set; } = true;
        public string CreatedBy { get; set; }
        public DateTime? CreatedDate { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
    }

    public class ReportUpsertRequest
    {
        public string MaDuAn { get; set; }
        public string ReportCode { get; set; }
        public string ReportName { get; set; }
        public string SourceType { get; set; } = "INDICATORS";
        public string SqlViewName { get; set; }
        public string LayoutType { get; set; } = "TABLE";
        public string DefinitionJson { get; set; }
        public string PeriodType { get; set; } = "MONTH";
        public byte? PeriodStartDay { get; set; }
        public string TemplateFilePath { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class ReportDefinitionSpec
    {
        public List<string> IndicatorCodes { get; set; } = new List<string>();
    }

    public class ReportRunRequest
    {
        public string MaDuAn { get; set; }
        public string ReportCode { get; set; }
        public string PeriodType { get; set; }
        public string PeriodKey { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
    }

    public class ReportRowDto
    {
        public string IndicatorCode { get; set; }
        public string IndicatorName { get; set; }
        public string AggType { get; set; }
        public decimal? Value { get; set; }
        public decimal? Numerator { get; set; }
        public decimal? Denominator { get; set; }
    }

    public class SqlViewResultDto
    {
        public List<string> Columns { get; set; } = new List<string>();
        public List<Dictionary<string, object>> Rows { get; set; } = new List<Dictionary<string, object>>();
    }

    public class ReportExecutionResultDto
    {
        public string MaDuAn { get; set; }
        public string ReportCode { get; set; }
        public string ReportName { get; set; }
        public string SourceType { get; set; }
        public string PeriodType { get; set; }
        public string PeriodKey { get; set; }
        public string PeriodLabel { get; set; }
        public string TemplateFilePath { get; set; }
        public List<ReportRowDto> IndicatorRows { get; set; } = new List<ReportRowDto>();
        public List<string> Columns { get; set; } = new List<string>();
        public List<Dictionary<string, object>> TableRows { get; set; } = new List<Dictionary<string, object>>();
    }

    public class DashboardIndicatorCardDto
    {
        public string IndicatorCode { get; set; }
        public string IndicatorName { get; set; }
        public string AggType { get; set; }
        public decimal? Value { get; set; }
        public string PeriodLabel { get; set; }
        public string FormatHint { get; set; }
    }

    public class GenericDashboardDto
    {
        public string MaDuAn { get; set; }
        public string TenDuAn { get; set; }
        public string ProjectType { get; set; }
        public string LifecycleStatus { get; set; }
        public byte? PeriodStartDay { get; set; }
        public int TotalRecords { get; set; }
        public int ActiveApiCount { get; set; }
        public int UnitCount { get; set; }
        public ProjectFreshnessDto Freshness { get; set; }
        public List<DashboardIndicatorCardDto> IndicatorCards { get; set; } = new List<DashboardIndicatorCardDto>();
        public List<SyncLogEntry> RecentSyncLogs { get; set; } = new List<SyncLogEntry>();
        public List<ReportDefDto> AvailableReports { get; set; } = new List<ReportDefDto>();
    }
}
