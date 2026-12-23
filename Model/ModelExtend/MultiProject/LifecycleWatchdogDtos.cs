using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class LifecycleTransitionItem
    {
        public string MaDuAn { get; set; }
        public string TenDuAn { get; set; }
        public string OldStatus { get; set; }
        public string NewStatus { get; set; }
        public int? DaysUntilExpiry { get; set; }
        public int? WarningMilestone { get; set; }
        public string ActionTaken { get; set; }
        public string Detail { get; set; }
    }

    public class LifecycleWatchdogRunResult
    {
        public DateTime EvaluatedAt { get; set; }
        public bool SkippedDueToLock { get; set; }
        public int ProjectsScanned { get; set; }
        public int StatusesUpdated { get; set; }
        public int WarningsSent { get; set; }
        public int WarningsSuppressed { get; set; }
        public int SnapshotsQueued { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
        public List<LifecycleTransitionItem> Items { get; set; } = new List<LifecycleTransitionItem>();
    }
}
