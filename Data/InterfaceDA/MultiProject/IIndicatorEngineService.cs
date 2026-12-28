using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IIndicatorEngineService
    {
        List<IndicatorDefDto> GetIndicators(string maDuAn, bool activeOnly = false);
        ProjectOperationResult<IndicatorDefDto> SaveIndicator(IndicatorUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress);
        ProjectOperationResult<bool> DeleteIndicator(string maDuAn, string indicatorCode, string actorUserName, long? actorUserId, string ipAddress);
        ProjectOperationResult<IndicatorExecutionResultDto> ComputeIndicator(IndicatorQueryRequest request, UserLogin user);
        ProjectOperationResult<IndicatorExecutionResultDto> PreviewIndicator(IndicatorUpsertRequest draft, IndicatorQueryRequest query, UserLogin user);
    }
}
