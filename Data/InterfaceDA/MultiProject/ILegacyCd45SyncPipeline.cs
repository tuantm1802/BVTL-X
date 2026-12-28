using Model.ModelExtend;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Data.InterfaceDA.MultiProject
{
    public interface ILegacyCd45SyncPipeline
    {
        Task<BaseResult> ExecuteAsync(string urlApi, string token, string reportId, string maDuAn, List<string> tableNames, string apiCode, string rawOrLabel);
    }
}
