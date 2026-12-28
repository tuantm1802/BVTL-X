using Model.ModelExtend;
using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class RedcapSyncContext
    {
        public string UrlApi { get; set; }
        public string Token { get; set; }
        public string ReportId { get; set; }
        public string MaDuAn { get; set; }
        public List<string> TableNames { get; set; } = new List<string>();
        public string ApiCode { get; set; }
        public string RawOrLabel { get; set; }
        public string ProjectType { get; set; }
        public int ApiId { get; set; }
        public string FormNames { get; set; }
        public string FilterLogic { get; set; }
        public bool ExportDataAccessGroups { get; set; }
        public int TimeoutSeconds { get; set; } = 60;
        public int MaxRetries { get; set; } = 1;
        public string ExportMode { get; set; } = "RECORD";
        public int BatchSize { get; set; } = 500;
        public bool IncrementalEnabled { get; set; }
        public DateTime? IncrementalCursor { get; set; }
        public string RecordIdField { get; set; }
        public bool IsLongitudinal { get; set; }
    }

    public class RedcapSyncExecutionResult
    {
        public bool Success { get; set; }
        public string MessageRedacted { get; set; }
        public int RecordsFetched { get; set; }
        public int RecordsInserted { get; set; }
        public int RecordsUpdated { get; set; }
        public int RecordsMarkedDeleted { get; set; }
        public int RecordsSkipped { get; set; }
        public int DqWarnings { get; set; }
        public int DqErrors { get; set; }
        public List<GenericDqIssueDto> Issues { get; set; } = new List<GenericDqIssueDto>();
        public string SyncMode { get; set; }
        public int BatchCount { get; set; }
        public long DurationMs { get; set; }

        public BaseResult ToBaseResult()
        {
            string msg;
            if (RecordsFetched > 0 || RecordsInserted > 0 || RecordsUpdated > 0)
            {
                msg = string.Format(
                    "Fetched:{0} Inserted:{1} Updated:{2} Skipped:{3} Deleted:{4} DqWarn:{5} DqErr:{6} — {7}",
                    RecordsFetched, RecordsInserted, RecordsUpdated, RecordsSkipped,
                    RecordsMarkedDeleted, DqWarnings, DqErrors, MessageRedacted);
            }
            else
            {
                msg = MessageRedacted;
            }
            return new BaseResult { Success = Success, Message = msg };
        }
    }

    public class GenericDqIssueDto
    {
        public string RecordId { get; set; }
        public string FieldName { get; set; }
        public string FormName { get; set; }
        public string Severity { get; set; }
        public string RuleCode { get; set; }
        public string MessageRedacted { get; set; }
    }
}
