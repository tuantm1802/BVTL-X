using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class IndicatorDefDto
    {
        public int Id { get; set; }
        public string MaDuAn { get; set; }
        public int? Api_Id { get; set; }
        public string IndicatorCode { get; set; }
        public string IndicatorName { get; set; }
        public string AggType { get; set; } = "COUNT";
        public string CountUnit { get; set; } = "RECORD";
        public string ValueField { get; set; }
        public string DateField { get; set; }
        public string GroupByField { get; set; }
        public string FilterJson { get; set; }
        public string NumeratorCode { get; set; }
        public string DenominatorCode { get; set; }
        public string Description { get; set; }
        public string FormatHint { get; set; }
        public int? DisplayOrder { get; set; }
        public int DefVersion { get; set; } = 1;
        public bool IsActive { get; set; } = true;
        public string CreatedBy { get; set; }
        public DateTime? CreatedDate { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
    }

    public class IndicatorUpsertRequest
    {
        public string MaDuAn { get; set; }
        public int? Api_Id { get; set; }
        public string IndicatorCode { get; set; }
        public string IndicatorName { get; set; }
        public string AggType { get; set; } = "COUNT";
        public string CountUnit { get; set; } = "RECORD";
        public string ValueField { get; set; }
        public string DateField { get; set; }
        public string GroupByField { get; set; }
        public string FilterJson { get; set; }
        public string NumeratorCode { get; set; }
        public string DenominatorCode { get; set; }
        public string Description { get; set; }
        public string FormatHint { get; set; }
        public int? DisplayOrder { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class IndicatorFilterNode
    {
        public string Scope { get; set; } = "record";
        public List<IndicatorFilterNode> All { get; set; }
        public List<IndicatorFilterNode> Any { get; set; }
        public IndicatorFilterNode Not { get; set; }
        public string Field { get; set; }
        public string Form { get; set; }
        public string Op { get; set; }
        public object Value { get; set; }
    }

    public class IndicatorQueryRequest
    {
        public string MaDuAn { get; set; }
        public string IndicatorCode { get; set; }
        public string PeriodType { get; set; } = "MONTH";
        public string PeriodKey { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string Dim1Field { get; set; }
        public string Dim2Field { get; set; }
        public bool UseCache { get; set; } = true;
    }

    public class IndicatorPreviewRequest
    {
        public IndicatorUpsertRequest Draft { get; set; }
        public IndicatorQueryRequest Query { get; set; }
    }

    public class IndicatorResultRowDto
    {
        public string UnitCode { get; set; } = string.Empty;
        public string Dim1Value { get; set; } = string.Empty;
        public string Dim2Value { get; set; } = string.Empty;
        public decimal? Value { get; set; }
        public decimal? Numerator { get; set; }
        public decimal? Denominator { get; set; }
    }

    public class IndicatorPreviewRecordDto
    {
        public long RawRecordId { get; set; }
        public string RecordId { get; set; }
        public string EventName { get; set; }
        public string RepeatInstrument { get; set; }
        public int RepeatInstance { get; set; }
        public string UnitCode { get; set; }
        public string DateValue { get; set; }
        public string MetricValue { get; set; }
        public string FormCompleteStatus { get; set; }
    }

    public class IndicatorExecutionResultDto
    {
        public string MaDuAn { get; set; }
        public string IndicatorCode { get; set; }
        public string IndicatorName { get; set; }
        public string AggType { get; set; }
        public int DefVersion { get; set; }
        public string PeriodType { get; set; }
        public string PeriodKey { get; set; }
        public string PeriodLabel { get; set; }
        public DateTime FromInclusive { get; set; }
        public DateTime ToExclusive { get; set; }
        public bool FromCache { get; set; }
        public decimal? TotalValue { get; set; }
        public decimal? TotalNumerator { get; set; }
        public decimal? TotalDenominator { get; set; }
        public List<IndicatorResultRowDto> Rows { get; set; } = new List<IndicatorResultRowDto>();
        public List<IndicatorPreviewRecordDto> PreviewRecords { get; set; } = new List<IndicatorPreviewRecordDto>();
    }
}
