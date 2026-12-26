using System;

namespace Model.ModelExtend.MultiProject
{
    public static class ProjectType
    {
        public const string DreamH = "DREAMH";
        public const string Legacy = "LEGACY";
        public const string GenericRedcap = "GENERIC_REDCAP";
    }

    public static class LifecycleStatus
    {
        public const string Draft = "Draft";
        public const string Active = "Active";
        public const string ExpiringSoon = "ExpiringSoon";
        public const string GracePeriod = "GracePeriod";
        public const string Expired = "Expired";
        public const string Archived = "Archived";
        public const string Suspended = "Suspended";
    }

    public static class UnitMappingMode
    {
        public const string Dag = "DAG";
        public const string FieldName = "FieldName";
        public const string None = "None";
    }

    public static class CityScopeMode
    {
        public const string Inherit = "Inherit";
        public const string Custom = "Custom";
        public const string All = "All";
    }

    public static class FeatureFlagCode
    {
        public const string BaoCaoChiSo = "BAO_CAO_CHI_SO";
        public const string BaoCaoBacSi = "BAO_CAO_BAC_SI";
        public const string BaoCaoTuVan = "BAO_CAO_TU_VAN";
        public const string DataQuality = "DATA_QUALITY";
        public const string NhomTcv = "NHOM_TCV";
        public const string ScheduledReport = "SCHEDULED_REPORT";
        public const string KhoVatPham = "KHO_VAT_PHAM";
        public const string GenericIndicator = "GENERIC_INDICATOR";
        public const string GenericReport = "GENERIC_REPORT";
        public const string GenericDashboard = "GENERIC_DASHBOARD";
    }

    public static class SysSettingKey
    {
        public const string GlobalAutoSyncEnabled = "GlobalAutoSyncEnabled";
        public const string SchedulerHostMode = "SchedulerHostMode";
    }
}
