using Model.ModelExtend.MultiProject;
using System.Threading.Tasks;

namespace Data.InterfaceDA.MultiProject
{
    public interface IRedcapSyncHandler
    {
        bool CanHandle(RedcapSyncContext ctx);
        Task<RedcapSyncExecutionResult> SyncAsync(RedcapSyncContext ctx);
    }
}
