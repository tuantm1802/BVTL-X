using Model.ModelExtend.MultiProject;

namespace Data.InterfaceDA.MultiProject
{
    public interface IRedcapDiscoveryRepository
    {
        void SaveProfile(RedcapProjectProfileDto profile);
        RedcapProjectProfileDto GetProfile(int apiId);
    }
}
