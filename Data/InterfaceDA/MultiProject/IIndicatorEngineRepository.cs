using Data.MultiProject;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IIndicatorEngineRepository
    {
        List<IndicatorDefDto> GetIndicators(string maDuAn, bool activeOnly = false);
        IndicatorDefDto GetIndicatorByCode(string maDuAn, string indicatorCode);
        IndicatorDefDto SaveIndicator(IndicatorDefDto def, string actor);
        bool DeactivateIndicator(string maDuAn, string indicatorCode, string actor);
        List<RedcapDataDictionaryDto> GetLatestDictionary(string maDuAn, int? apiId = null);
        List<IndicatorResultRowDto> GetCachedResults(string maDuAn, string indicatorCode, int defVersion, string periodType, string periodKey, List<string> allowedUnits);
        void SaveCachedResults(string maDuAn, string indicatorCode, int defVersion, string periodType, string periodKey, List<IndicatorResultRowDto> rows);
        List<IndicatorResultRowDto> ExecuteIndicatorSql(IndicatorDefDto def, CompiledFilterSql filter, DateTime fromInclusive, DateTime toExclusive, List<string> allowedUnits, string dim1Field, string dim2Field);
        List<IndicatorPreviewRecordDto> QueryPreviewRecords(IndicatorDefDto def, CompiledFilterSql filter, DateTime fromInclusive, DateTime toExclusive, List<string> allowedUnits, int maxRows = 50);
        void WriteAuditLog(AuditLogDto audit);
    }
}
