using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IApiRegistryRepository
    {
        List<ApiStoredRecordDto> GetApis(string maDuAn = null);
        ApiStoredRecordDto GetApiById(int apiId);
        ApiStoredRecordDto GetApiByCode(string apiCode);
        int InsertApi(ApiStoredRecordDto record);
        void UpdateApi(ApiStoredRecordDto record);
        void SetApiActive(int apiId, bool isActive);
        int GetLatestDictVersion(string maDuAn, int apiId);
        List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId, int? dictVersion = null);
        void SaveDataDictionaryVersion(string maDuAn, int apiId, int dictVersion, List<RedcapDataDictionaryDto> fields);
        void WriteAuditLog(AuditLogDto audit);
        void UpdateApiSyncCursors(int apiId, DateTime? incrementalCursor, DateTime? lastFullSyncAt);
    }
}
