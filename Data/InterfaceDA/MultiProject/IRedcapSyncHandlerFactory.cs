using Model.ModelExtend.MultiProject;

namespace Data.InterfaceDA.MultiProject
{
    public interface IRedcapSyncHandlerFactory
    {
        IRedcapSyncHandler Resolve(RedcapSyncContext ctx);
    }
}
