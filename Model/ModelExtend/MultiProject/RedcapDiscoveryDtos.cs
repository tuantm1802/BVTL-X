using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class RedcapProjectProfileDto
    {
        public int Api_Id { get; set; }
        public string MaDuAn { get; set; }
        public string RedcapVersion { get; set; }
        public int? RedcapProjectId { get; set; }
        public string ProjectTitle { get; set; }
        public string RecordIdField { get; set; }
        public bool IsLongitudinal { get; set; }
        public bool HasRepeating { get; set; }
        public string InstrumentsJson { get; set; }
        public string EventsJson { get; set; }
        public string FormEventMapJson { get; set; }
        public string RepeatingJson { get; set; }
        public string DagsJson { get; set; }
        public string ExportFieldNamesJson { get; set; }
        public string ProfileHash { get; set; }
        public DateTime? DiscoveredAt { get; set; }
        public string WarningsJson { get; set; }
    }

    public class RedcapDiscoveryRequest
    {
        public int? ApiId { get; set; }
        public string HrefApi { get; set; }
        public string PlainTokenApi { get; set; }
        public string MaDuAn { get; set; }
        public int TimeoutSeconds { get; set; } = 60;
    }

    public class RedcapFormOptionDto
    {
        public string FormName { get; set; }
        public string Label { get; set; }
        public bool Checked { get; set; }
    }

    public class RedcapDiscoveryResultDto
    {
        public string RedcapVersion { get; set; }
        public int? RedcapProjectId { get; set; }
        public string ProjectTitle { get; set; }
        public string RecordIdField { get; set; }
        public bool IsLongitudinal { get; set; }
        public bool HasRepeating { get; set; }
        public List<RedcapFormOptionDto> Forms { get; set; } = new List<RedcapFormOptionDto>();
        public string SuggestedApiCode { get; set; }
        public string SuggestedUnitMappingMode { get; set; }
        public string SuggestedUnitMappingField { get; set; }
        public List<string> UnitFieldCandidates { get; set; } = new List<string>();
        public string SuggestedExportMode { get; set; } = "RECORD";
        public string SuggestedRawOrLabel { get; set; } = "raw";
        public int IdentifierFieldCount { get; set; }
        public List<string> Warnings { get; set; } = new List<string>();
        public string ProfileHash { get; set; }
        public DateTime? DiscoveredAt { get; set; }
    }
}
