using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IGenericDataExplorerRepository
    {
        List<RedcapRawRecordDto> GetRawRecords(string maDuAn, int? apiId = null, int maxRows = 5000);
        PagedRawRecordsResult QueryRawRecordsPaged(GenericExplorerQuery query, int? maxRowsOverride = null);
        List<RedcapDataDictionaryDto> GetLatestDataDictionary(string maDuAn, int? apiId = null);
        List<SyncLogEntry> GetRecentSyncLogs(string maDuAn, int limit = 20);
        List<AuditLogDto> GetRecentLifecycleAudits(string maDuAn, int limit = 15);
        int CountRawRecords(string maDuAn);
    }
}
