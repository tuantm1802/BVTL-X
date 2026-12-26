using Model.ModelExtend.MultiProject;
using System;
using System.Threading.Tasks;

namespace Data.InterfaceDA.MultiProject
{
    public interface IRedcapDiscoveryService
    {
        Task<ProjectOperationResult<RedcapDiscoveryResultDto>> DiscoverAsync(
            RedcapDiscoveryRequest req,
            string actorUserName,
            long? actorUserId,
            string ip,
            DateTime? now = null);
    }
}
