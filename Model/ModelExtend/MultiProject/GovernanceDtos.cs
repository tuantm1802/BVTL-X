using System;

namespace Model.ModelExtend.MultiProject
{
    public class SysSettingDto
    {
        public string SettingKey { get; set; }
        public string SettingValue { get; set; }
        public string Description { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
    }

    public class NguoiDungDuAnDto
    {
        public int Id { get; set; }
        public long NguoiDungId { get; set; }
        public string MaDuAn { get; set; }
        public string RoleId { get; set; }
        public string CityScopeMode { get; set; } = "Inherit";
        public string CustomCityCodes { get; set; }
        public DateTime? ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }
        public bool IsDefault { get; set; } = false;
        public bool IsActive { get; set; } = true;
        public string AssignedBy { get; set; }
        public DateTime? AssignedDate { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
    }

    public class AuditLogDto
    {
        public long Id { get; set; }
        public long? UserId { get; set; }
        public string UserName { get; set; }
        public string MaDuAn { get; set; }
        public string ActionCode { get; set; }
        public string TargetType { get; set; }
        public string TargetId { get; set; }
        public string DetailRedacted { get; set; }
        public string IpAddress { get; set; }
        public DateTime CreatedDate { get; set; } = DateTime.Now;
    }
}
