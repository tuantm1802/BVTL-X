using System;
using System.Collections.Generic;

namespace Model.ModelExtend.MultiProject
{
    public class UserProjectAssignmentRequest
    {
        public long NguoiDungId { get; set; }
        public string MaDuAn { get; set; }
        public string RoleId { get; set; }
        public string CityScopeMode { get; set; } = "Inherit";
        public string CustomCityCodes { get; set; }
        public DateTime? ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }
        public bool IsDefault { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class BulkProjectAssignRequest
    {
        public string MaDuAn { get; set; }
        public List<long> UserIds { get; set; } = new List<long>();
        public string RoleId { get; set; }
        public string CityScopeMode { get; set; } = "Inherit";
        public string CustomCityCodes { get; set; }
        public DateTime? ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }
    }
}
