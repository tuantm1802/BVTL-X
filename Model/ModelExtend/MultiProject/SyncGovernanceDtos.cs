using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class SyncRunTicket : IDisposable
    {
        public bool Proceed { get; set; }
        public string SkipStatus { get; set; }
        public string SkipReason { get; set; }

        private IDisposable _lockHandle;
        private bool _disposed;

        public SyncRunTicket(bool proceed, string skipStatus = null, string skipReason = null, IDisposable lockHandle = null)
        {
            Proceed = proceed;
            SkipStatus = skipStatus;
            SkipReason = skipReason;
            _lockHandle = lockHandle;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _lockHandle?.Dispose();
            }
        }
    }

    public class SyncLogEntry
    {
        public string ApiCode { get; set; }
        public int? ApiId { get; set; }
        public string MaDuAn { get; set; }
        public string Status { get; set; }
        public string Message { get; set; }
        public bool IsManual { get; set; }
        public DateTime StartedAt { get; set; } = DateTime.Now;
        public long? DurationMs { get; set; }
        public string SyncMode { get; set; }
        public int? BatchCount { get; set; }
        public int? RecordsFetched { get; set; }
        public int? RecordsInserted { get; set; }
        public int? RecordsUpdated { get; set; }
        public int? RecordsSkipped { get; set; }
        public int? RecordsMarkedDeleted { get; set; }
        public int? DqWarnings { get; set; }
        public int? DqErrors { get; set; }
    }

    public class NotifyRoutingResult
    {
        public List<string> ChatIds { get; set; } = new List<string>();
        public bool FromProjectConfig { get; set; }
        public bool Suppressed { get; set; }
        public List<int> ConfigIds { get; set; } = new List<int>();
    }

    public class NotifyConfigRow
    {
        public int Id { get; set; }
        public string MaDuAn { get; set; }
        public string Channel { get; set; }
        public string TargetRef { get; set; }
        public bool IsEnabled { get; set; }
        public int CooldownMinutes { get; set; }
        public DateTime? LastSentAt { get; set; }
    }
}
