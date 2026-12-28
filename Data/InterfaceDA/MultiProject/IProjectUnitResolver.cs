using Model.ModelExtend.MultiProject;
using System.Collections.Generic;

namespace Data.InterfaceDA.MultiProject
{
    public interface IProjectUnitResolver
    {
        UnitResolution Resolve(DuAnV2Dto project, RedcapRawRecordDto record);
        UnitResolution ResolveFromPayload(string unitMappingMode, string unitMappingField, string dag, IDictionary<string, string> payload);
    }
}
