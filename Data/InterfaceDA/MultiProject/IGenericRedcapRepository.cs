using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IGenericRedcapRepository
    {
        List<RedcapRawRecordDto> GetExistingKeys(string maDuAn, int apiId);
        int InsertRawRecord(RedcapRawRecordDto record);
        int UpdateRawRecord(RedcapRawRecordDto record);
        int MarkDeletedExcept(string maDuAn, int apiId, IEnumerable<string> presentUniqueKeys);
        RedcapBatchUpsertResult UpsertBatch(string maDuAn, int apiId, IList<RedcapRawRecordDto> batch);
        RedcapValueRebuildResultDto RebuildValueStore(string maDuAn, int? apiId = null);
    }
}
