using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Data.InterfaceDA.MultiProject
{
    public interface IApiRegistryService
    {
        List<ApiRegistryItemDto> GetApisByProject(string maDuAn = null);
        ApiRegistryItemDto GetApiById(int apiId);
        ProjectOperationResult<ApiRegistryItemDto> SaveApi(ApiUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        ProjectOperationResult<bool> DeactivateApi(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        string ResolveDecryptedToken(string storedToken, string keyVersion = null);
        Task<ApiConnectionTestResult> TestConnectionAsync(int apiId, string actorUserName = null, long? actorUserId = null, string ipAddress = null);
        Task<ApiConnectionTestResult> TestConnectionRawAsync(string hrefApi, string plainToken, int timeoutSeconds = 30);
        Task<ProjectOperationResult<MetadataSyncResultDto>> SyncDataDictionaryAndDetectDriftAsync(int apiId, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        ProjectOperationResult<ApiBulkImportResultDto> ImportApisPendingToken(List<ApiBulkImportRowDto> rows, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        ProjectOperationResult<MetadataSyncResultDto> UploadDataDictionaryCsv(int apiId, string csvContent, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null);
        List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId);
    }
}
