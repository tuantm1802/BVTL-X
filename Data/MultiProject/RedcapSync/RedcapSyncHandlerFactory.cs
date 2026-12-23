using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.MultiProject;

namespace Data.MultiProject.RedcapSync
{
    public class RedcapSyncHandlerFactory : IRedcapSyncHandlerFactory
    {
        private readonly GenericRedcapSyncHandler _generic;
        private readonly CD45DreamhSyncHandler _cd45;
        private readonly LegacySyncHandler _legacy;

        public RedcapSyncHandlerFactory(
            GenericRedcapSyncHandler generic,
            CD45DreamhSyncHandler cd45,
            LegacySyncHandler legacy)
        {
            _generic = generic;
            _cd45 = cd45;
            _legacy = legacy;
        }

        // Order: Generic → CD45 → Legacy (Legacy is safe default fallback)
        public IRedcapSyncHandler Resolve(RedcapSyncContext ctx)
        {
            if (_generic != null && _generic.CanHandle(ctx)) return _generic;
            if (_cd45 != null && _cd45.CanHandle(ctx)) return _cd45;
            return _legacy;
        }
    }
}
