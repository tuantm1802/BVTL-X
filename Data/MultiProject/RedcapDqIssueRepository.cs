using Data.InterfaceDA.MultiProject;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;

namespace Data.MultiProject
{
    public class RedcapDqIssueRepository : IRedcapDqIssueRepository
    {
        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var id = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@T, 'U')", new SqlParameter("T", "dbo." + tableName))
                .FirstOrDefault();
            return id != null;
        }

        public void SyncIssuesForApi(string maDuAn, int apiId, List<GenericDqIssueDto> detected)
        {
            if (string.IsNullOrWhiteSpace(maDuAn) || apiId <= 0) return;
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_DQ_ISSUE")) return;

                var list = detected ?? new List<GenericDqIssueDto>();
                var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var issue in list)
                {
                    string recId = (issue.RecordId ?? string.Empty).Trim();
                    string field = (issue.FieldName ?? string.Empty).Trim();
                    string rule = (issue.RuleCode ?? string.Empty).Trim();
                    if (recId.Length == 0 || rule.Length == 0) continue;

                    string k = recId + "\0" + field + "\0" + rule;
                    if (!activeKeys.Add(k)) continue;

                    string msg = issue.MessageRedacted ?? string.Empty;
                    if (msg.Length > 500) msg = msg.Substring(0, 500);

                    db.Database.ExecuteSqlCommand(@"
                        IF EXISTS (
                            SELECT 1 FROM dbo.REDCAP_DQ_ISSUE
                            WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId
                              AND RecordId = @RecId AND FieldName = @Field AND RuleCode = @Rule
                        )
                            UPDATE dbo.REDCAP_DQ_ISSUE
                            SET Severity = @Sev,
                                MessageRedacted = @Msg,
                                Status = 'OPEN',
                                LastSeenAt = GETDATE(),
                                ResolvedAt = NULL
                            WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId
                              AND RecordId = @RecId AND FieldName = @Field AND RuleCode = @Rule
                        ELSE
                            INSERT INTO dbo.REDCAP_DQ_ISSUE
                                (MaDuAn, Api_Id, RecordId, FieldName, RuleCode, Severity, MessageRedacted, Status, FirstDetectedAt, LastSeenAt)
                            VALUES
                                (@MaDuAn, @ApiId, @RecId, @Field, @Rule, @Sev, @Msg, 'OPEN', GETDATE(), GETDATE())",
                        new SqlParameter("MaDuAn", maDuAn.Trim()),
                        new SqlParameter("ApiId", apiId),
                        new SqlParameter("RecId", recId),
                        new SqlParameter("Field", field),
                        new SqlParameter("Rule", rule),
                        new SqlParameter("Sev", issue.Severity ?? "WARNING"),
                        new SqlParameter("Msg", msg));
                }

                // Auto-close previously OPEN issues that are no longer detected
                var openRows = db.Database.SqlQuery<OpenIssueKey>(@"
                    SELECT Id, RecordId, FieldName, RuleCode
                    FROM dbo.REDCAP_DQ_ISSUE
                    WHERE MaDuAn = @MaDuAn AND Api_Id = @ApiId AND Status = 'OPEN'",
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("ApiId", apiId)).ToList();

                foreach (var row in openRows)
                {
                    string k = (row.RecordId ?? "") + "\0" + (row.FieldName ?? "") + "\0" + (row.RuleCode ?? "");
                    if (!activeKeys.Contains(k))
                    {
                        db.Database.ExecuteSqlCommand(
                            "UPDATE dbo.REDCAP_DQ_ISSUE SET Status = 'RESOLVED', ResolvedAt = GETDATE() WHERE Id = @Id",
                            new SqlParameter("Id", row.Id));
                    }
                }
            }
        }

        public List<RedcapDqIssueDto> GetIssues(string maDuAn, int? apiId = null, string status = "OPEN", int limit = 200)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<RedcapDqIssueDto>();
            int safeLimit = limit > 0 && limit <= 1000 ? limit : 200;

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "REDCAP_DQ_ISSUE")) return new List<RedcapDqIssueDto>();
                return db.Database.SqlQuery<RedcapDqIssueDto>(@"
                    SELECT TOP (@Limit)
                        Id, MaDuAn, Api_Id, RawRecordId, RecordId, FieldName, RuleCode,
                        Severity, MessageRedacted, Status, FirstDetectedAt, LastSeenAt, ResolvedAt
                    FROM dbo.REDCAP_DQ_ISSUE
                    WHERE MaDuAn = @MaDuAn
                      AND (@ApiId IS NULL OR Api_Id = @ApiId)
                      AND (@Status IS NULL OR @Status = '' OR Status = @Status)
                    ORDER BY LastSeenAt DESC, Id DESC",
                    new SqlParameter("Limit", safeLimit),
                    new SqlParameter("MaDuAn", maDuAn.Trim()),
                    new SqlParameter("ApiId", (object)apiId ?? DBNull.Value),
                    new SqlParameter("Status", (object)status ?? DBNull.Value)).ToList();
            }
        }

        private class OpenIssueKey
        {
            public long Id { get; set; }
            public string RecordId { get; set; }
            public string FieldName { get; set; }
            public string RuleCode { get; set; }
        }
    }
}
