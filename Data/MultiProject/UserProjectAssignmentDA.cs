using Data.InterfaceDA.MultiProject;
using log4net;
using Model.Model;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;

namespace Data.MultiProject
{
    public class UserProjectAssignmentDA : IUserProjectAssignmentDA
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private static readonly HashSet<string> ValidCityScopeModes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            CityScopeMode.Inherit,
            CityScopeMode.Custom,
            CityScopeMode.All
        };

        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var objectId = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@TableName, 'U')", new SqlParameter("TableName", "dbo." + tableName))
                .FirstOrDefault();
            return objectId != null;
        }

        public static bool ValidateAssignment(NguoiDungDuAnDto dto, out string errorCode, out string errorMessage)
        {
            errorCode = null;
            errorMessage = null;

            if (dto == null)
            {
                errorCode = "INVALID_REQUEST";
                errorMessage = "Dữ liệu phân quyền dự án không được để trống.";
                return false;
            }
            if (dto.NguoiDungId <= 0)
            {
                errorCode = "INVALID_USER";
                errorMessage = "NguoiDungId không hợp lệ.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(dto.MaDuAn))
            {
                errorCode = "INVALID_PROJECT";
                errorMessage = "Mã dự án không được để trống.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(dto.RoleId))
            {
                errorCode = "INVALID_ROLE";
                errorMessage = "RoleId không được để trống.";
                return false;
            }
            var scope = string.IsNullOrWhiteSpace(dto.CityScopeMode) ? CityScopeMode.Inherit : dto.CityScopeMode.Trim();
            if (!ValidCityScopeModes.Contains(scope))
            {
                errorCode = "INVALID_CITY_SCOPE_MODE";
                errorMessage = "CityScopeMode chỉ hỗ trợ Inherit, Custom hoặc All.";
                return false;
            }
            if (dto.ValidFrom.HasValue && dto.ValidTo.HasValue && dto.ValidFrom.Value > dto.ValidTo.Value)
            {
                errorCode = "INVALID_DATE_RANGE";
                errorMessage = "ValidFrom không được lớn hơn ValidTo.";
                return false;
            }
            return true;
        }

        public static string BuildSyncedProjectCsv(IEnumerable<NguoiDungDuAnDto> assignments, int maxLength = 250)
        {
            if (assignments == null) return string.Empty;
            var codes = assignments
                .Where(a => a != null && a.IsActive && !string.IsNullOrWhiteSpace(a.MaDuAn))
                .Select(a => a.MaDuAn.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (codes.Count == 0) return string.Empty;

            var result = string.Join(",", codes);
            if (result.Length <= maxLength) return result;

            var fitted = new List<string>();
            int totalLen = 0;
            foreach (var code in codes)
            {
                int added = (fitted.Count == 0 ? 0 : 1) + code.Length;
                if (totalLen + added > maxLength) break;
                fitted.Add(code);
                totalLen += added;
            }
            return string.Join(",", fitted);
        }

        public List<NguoiDungDuAnDto> GetByUser(long userId)
        {
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_QT_NGUOI_DUNG_DU_AN"))
                    return null;

                const string sql = @"
                    SELECT Id, NguoiDungId, MaDuAn, RoleId,
                           ISNULL(CityScopeMode, 'Inherit') AS CityScopeMode,
                           CustomCityCodes, ValidFrom, ValidTo,
                           ISNULL(IsDefault, 0) AS IsDefault,
                           ISNULL(IsActive, 1) AS IsActive,
                           AssignedBy, AssignedDate, UpdatedBy, UpdatedDate
                    FROM dbo.BVTL_QT_NGUOI_DUNG_DU_AN
                    WHERE NguoiDungId = @UserId
                    ORDER BY IsDefault DESC, MaDuAn ASC";

                return db.Database.SqlQuery<NguoiDungDuAnDto>(sql, new SqlParameter("UserId", userId)).ToList();
            }
        }

        public List<NguoiDungDuAnDto> GetByProject(string maDuAn)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<NguoiDungDuAnDto>();
            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_QT_NGUOI_DUNG_DU_AN"))
                    return new List<NguoiDungDuAnDto>();

                const string sql = @"
                    SELECT Id, NguoiDungId, MaDuAn, RoleId,
                           ISNULL(CityScopeMode, 'Inherit') AS CityScopeMode,
                           CustomCityCodes, ValidFrom, ValidTo,
                           ISNULL(IsDefault, 0) AS IsDefault,
                           ISNULL(IsActive, 1) AS IsActive,
                           AssignedBy, AssignedDate, UpdatedBy, UpdatedDate
                    FROM dbo.BVTL_QT_NGUOI_DUNG_DU_AN
                    WHERE MaDuAn = @MaDuAn
                    ORDER BY IsActive DESC, NguoiDungId ASC";

                return db.Database.SqlQuery<NguoiDungDuAnDto>(sql, new SqlParameter("MaDuAn", maDuAn.Trim())).ToList();
            }
        }

        public ProjectOperationResult<NguoiDungDuAnDto> UpsertAssignment(
            NguoiDungDuAnDto dto,
            string actorUserName,
            long? actorUserId = null,
            string ipAddress = null)
        {
            string errCode, errMsg;
            if (!ValidateAssignment(dto, out errCode, out errMsg))
                return ProjectOperationResult<NguoiDungDuAnDto>.Fail(errCode, errMsg);

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_QT_NGUOI_DUNG_DU_AN"))
                    return ProjectOperationResult<NguoiDungDuAnDto>.Fail("SCHEMA_NOT_READY", "Bảng BVTL_QT_NGUOI_DUNG_DU_AN chưa tồn tại.");

                var roleExists = db.Database.SqlQuery<int>(
                    "SELECT COUNT(1) FROM dbo.BVTL_QT_QUYEN WHERE ID = @RoleId",
                    new SqlParameter("RoleId", dto.RoleId.Trim())).FirstOrDefault() > 0;
                if (!roleExists)
                    return ProjectOperationResult<NguoiDungDuAnDto>.Fail("INVALID_ROLE", "RoleId không tồn tại trong BVTL_QT_QUYEN: " + dto.RoleId);

                var normalizedScope = ValidCityScopeModes.First(m =>
                    string.Equals(m, string.IsNullOrWhiteSpace(dto.CityScopeMode) ? CityScopeMode.Inherit : dto.CityScopeMode.Trim(), StringComparison.OrdinalIgnoreCase));

                var maDuAn = dto.MaDuAn.Trim();
                var roleId = dto.RoleId.Trim();
                var now = DateTime.Now;

                using (var tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        if (dto.IsDefault)
                        {
                            db.Database.ExecuteSqlCommand(
                                "UPDATE dbo.BVTL_QT_NGUOI_DUNG_DU_AN SET IsDefault = 0, UpdatedBy = @Actor, UpdatedDate = @Now WHERE NguoiDungId = @UserId AND MaDuAn <> @MaDuAn",
                                new SqlParameter("Actor", (object)actorUserName ?? DBNull.Value),
                                new SqlParameter("Now", now),
                                new SqlParameter("UserId", dto.NguoiDungId),
                                new SqlParameter("MaDuAn", maDuAn));
                        }

                        const string upsertSql = @"
                            IF EXISTS (SELECT 1 FROM dbo.BVTL_QT_NGUOI_DUNG_DU_AN WHERE NguoiDungId = @UserId AND MaDuAn = @MaDuAn)
                            BEGIN
                                UPDATE dbo.BVTL_QT_NGUOI_DUNG_DU_AN
                                SET RoleId          = @RoleId,
                                    CityScopeMode   = @CityScopeMode,
                                    CustomCityCodes = @CustomCityCodes,
                                    ValidFrom       = @ValidFrom,
                                    ValidTo         = @ValidTo,
                                    IsDefault       = @IsDefault,
                                    IsActive        = @IsActive,
                                    UpdatedBy       = @Actor,
                                    UpdatedDate     = @Now
                                WHERE NguoiDungId = @UserId AND MaDuAn = @MaDuAn;
                            END
                            ELSE
                            BEGIN
                                INSERT INTO dbo.BVTL_QT_NGUOI_DUNG_DU_AN (
                                    NguoiDungId, MaDuAn, RoleId, CityScopeMode, CustomCityCodes,
                                    ValidFrom, ValidTo, IsDefault, IsActive,
                                    AssignedBy, AssignedDate, UpdatedBy, UpdatedDate
                                ) VALUES (
                                    @UserId, @MaDuAn, @RoleId, @CityScopeMode, @CustomCityCodes,
                                    @ValidFrom, @ValidTo, @IsDefault, @IsActive,
                                    @Actor, @Now, @Actor, @Now
                                );
                            END";

                        db.Database.ExecuteSqlCommand(upsertSql,
                            new SqlParameter("UserId", dto.NguoiDungId),
                            new SqlParameter("MaDuAn", maDuAn),
                            new SqlParameter("RoleId", roleId),
                            new SqlParameter("CityScopeMode", normalizedScope),
                            new SqlParameter("CustomCityCodes", (object)dto.CustomCityCodes ?? DBNull.Value),
                            new SqlParameter("ValidFrom", (object)dto.ValidFrom ?? DBNull.Value),
                            new SqlParameter("ValidTo", (object)dto.ValidTo ?? DBNull.Value),
                            new SqlParameter("IsDefault", dto.IsDefault),
                            new SqlParameter("IsActive", dto.IsActive),
                            new SqlParameter("Actor", (object)actorUserName ?? DBNull.Value),
                            new SqlParameter("Now", now));

                        SyncCsvColumnInTransaction(db, dto.NguoiDungId);
                        WriteAuditBestEffort(db, actorUserId, actorUserName, maDuAn, "USER_PROJECT_UPSERT",
                            dto.NguoiDungId.ToString(),
                            string.Format("Role={0};Scope={1};Active={2};Default={3}", roleId, normalizedScope, dto.IsActive, dto.IsDefault),
                            ipAddress, now);

                        tx.Commit();

                        dto.MaDuAn = maDuAn;
                        dto.RoleId = roleId;
                        dto.CityScopeMode = normalizedScope;
                        dto.UpdatedBy = actorUserName;
                        dto.UpdatedDate = now;
                        return ProjectOperationResult<NguoiDungDuAnDto>.Ok(dto, "Đã cập nhật phân quyền dự án.");
                    }
                    catch (Exception ex)
                    {
                        tx.Rollback();
                        log.Error("UpsertAssignment error: " + ex.Message, ex);
                        return ProjectOperationResult<NguoiDungDuAnDto>.Fail("DB_ERROR", ex.Message);
                    }
                }
            }
        }

        public ProjectOperationResult<bool> RemoveAssignment(
            long userId,
            string maDuAn,
            string actorUserName,
            long? actorUserId = null,
            string ipAddress = null)
        {
            if (userId <= 0 || string.IsNullOrWhiteSpace(maDuAn))
                return ProjectOperationResult<bool>.Fail("INVALID_REQUEST", "Thông tin user hoặc mã dự án không hợp lệ.");

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_QT_NGUOI_DUNG_DU_AN"))
                    return ProjectOperationResult<bool>.Fail("SCHEMA_NOT_READY", "Bảng BVTL_QT_NGUOI_DUNG_DU_AN chưa tồn tại.");

                var code = maDuAn.Trim();
                var now = DateTime.Now;
                using (var tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        db.Database.ExecuteSqlCommand(
                            "UPDATE dbo.BVTL_QT_NGUOI_DUNG_DU_AN SET IsActive = 0, IsDefault = 0, UpdatedBy = @Actor, UpdatedDate = @Now WHERE NguoiDungId = @UserId AND MaDuAn = @MaDuAn",
                            new SqlParameter("Actor", (object)actorUserName ?? DBNull.Value),
                            new SqlParameter("Now", now),
                            new SqlParameter("UserId", userId),
                            new SqlParameter("MaDuAn", code));

                        SyncCsvColumnInTransaction(db, userId);
                        WriteAuditBestEffort(db, actorUserId, actorUserName, code, "USER_PROJECT_REMOVE",
                            userId.ToString(), "Soft-revoked project access", ipAddress, now);

                        tx.Commit();
                        return ProjectOperationResult<bool>.Ok(true, "Đã thu hồi quyền dự án.");
                    }
                    catch (Exception ex)
                    {
                        tx.Rollback();
                        log.Error("RemoveAssignment error: " + ex.Message, ex);
                        return ProjectOperationResult<bool>.Fail("DB_ERROR", ex.Message);
                    }
                }
            }
        }

        public ProjectOperationResult<int> SyncUserProjectList(
            long userId,
            IEnumerable<string> maDuAns,
            string defaultRoleId,
            string actorUserName)
        {
            if (userId <= 0)
                return ProjectOperationResult<int>.Fail("INVALID_USER", "NguoiDungId không hợp lệ.");

            var desired = new HashSet<string>(
                (maDuAns ?? Enumerable.Empty<string>())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim()),
                StringComparer.OrdinalIgnoreCase);

            using (var db = new BVTL_REPORTINGEntities())
            {
                if (!TableExists(db, "BVTL_QT_NGUOI_DUNG_DU_AN"))
                    return ProjectOperationResult<int>.Fail("SCHEMA_NOT_READY", "Bảng BVTL_QT_NGUOI_DUNG_DU_AN chưa tồn tại.");

                var now = DateTime.Now;
                using (var tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        var existing = db.Database.SqlQuery<NguoiDungDuAnDto>(
                            "SELECT Id, NguoiDungId, MaDuAn, RoleId, CityScopeMode, CustomCityCodes, ValidFrom, ValidTo, IsDefault, IsActive, AssignedBy, AssignedDate, UpdatedBy, UpdatedDate FROM dbo.BVTL_QT_NGUOI_DUNG_DU_AN WHERE NguoiDungId = @UserId",
                            new SqlParameter("UserId", userId)).ToList();

                        int changed = 0;
                        foreach (var row in existing)
                        {
                            bool shouldBeActive = desired.Contains(row.MaDuAn);
                            if (row.IsActive != shouldBeActive)
                            {
                                db.Database.ExecuteSqlCommand(
                                    "UPDATE dbo.BVTL_QT_NGUOI_DUNG_DU_AN SET IsActive = @Active, UpdatedBy = @Actor, UpdatedDate = @Now WHERE Id = @Id",
                                    new SqlParameter("Active", shouldBeActive),
                                    new SqlParameter("Actor", (object)actorUserName ?? DBNull.Value),
                                    new SqlParameter("Now", now),
                                    new SqlParameter("Id", row.Id));
                                changed++;
                            }
                            desired.Remove(row.MaDuAn);
                        }

                        if (desired.Count > 0 && !string.IsNullOrWhiteSpace(defaultRoleId))
                        {
                            var roleValid = db.Database.SqlQuery<int>(
                                "SELECT COUNT(1) FROM dbo.BVTL_QT_QUYEN WHERE ID = @RoleId",
                                new SqlParameter("RoleId", defaultRoleId.Trim())).FirstOrDefault() > 0;

                            if (roleValid)
                            {
                                foreach (var code in desired)
                                {
                                    db.Database.ExecuteSqlCommand(@"
                                        INSERT INTO dbo.BVTL_QT_NGUOI_DUNG_DU_AN (
                                            NguoiDungId, MaDuAn, RoleId, CityScopeMode, IsDefault, IsActive,
                                            AssignedBy, AssignedDate, UpdatedBy, UpdatedDate
                                        ) VALUES (
                                            @UserId, @MaDuAn, @RoleId, @Scope, 0, 1,
                                            @Actor, @Now, @Actor, @Now
                                        )",
                                        new SqlParameter("UserId", userId),
                                        new SqlParameter("MaDuAn", code),
                                        new SqlParameter("RoleId", defaultRoleId.Trim()),
                                        new SqlParameter("Scope", CityScopeMode.Inherit),
                                        new SqlParameter("Actor", (object)actorUserName ?? DBNull.Value),
                                        new SqlParameter("Now", now));
                                    changed++;
                                }
                            }
                        }

                        SyncCsvColumnInTransaction(db, userId);
                        tx.Commit();
                        return ProjectOperationResult<int>.Ok(changed, "Đồng bộ danh sách dự án thành công.");
                    }
                    catch (Exception ex)
                    {
                        tx.Rollback();
                        log.Error("SyncUserProjectList error: " + ex.Message, ex);
                        return ProjectOperationResult<int>.Fail("DB_ERROR", ex.Message);
                    }
                }
            }
        }

        public ProjectOperationResult<int> BulkAssignToProject(
            BulkProjectAssignRequest request,
            string actorUserName,
            long? actorUserId = null,
            string ipAddress = null)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.MaDuAn) || request.UserIds == null || request.UserIds.Count == 0)
                return ProjectOperationResult<int>.Fail("INVALID_REQUEST", "Thiếu mã dự án hoặc danh sách người dùng.");

            int succeeded = 0;
            foreach (var uid in request.UserIds.Where(u => u > 0).Distinct())
            {
                var res = UpsertAssignment(new NguoiDungDuAnDto
                {
                    NguoiDungId = uid,
                    MaDuAn = request.MaDuAn,
                    RoleId = request.RoleId,
                    CityScopeMode = request.CityScopeMode,
                    CustomCityCodes = request.CustomCityCodes,
                    ValidFrom = request.ValidFrom,
                    ValidTo = request.ValidTo,
                    IsActive = true,
                    IsDefault = false
                }, actorUserName, actorUserId, ipAddress);

                if (!res.Success)
                    return ProjectOperationResult<int>.Fail(res.ErrorCode, "Lỗi gán user " + uid + ": " + res.Message);
                succeeded++;
            }

            return ProjectOperationResult<int>.Ok(succeeded, "Đã gán " + succeeded + " người dùng vào dự án " + request.MaDuAn + ".");
        }

        private static void SyncCsvColumnInTransaction(BVTL_REPORTINGEntities db, long userId)
        {
            var rows = db.Database.SqlQuery<NguoiDungDuAnDto>(
                "SELECT Id, NguoiDungId, MaDuAn, RoleId, CityScopeMode, CustomCityCodes, ValidFrom, ValidTo, IsDefault, IsActive, AssignedBy, AssignedDate, UpdatedBy, UpdatedDate FROM dbo.BVTL_QT_NGUOI_DUNG_DU_AN WHERE NguoiDungId = @UserId",
                new SqlParameter("UserId", userId)).ToList();

            var csv = BuildSyncedProjectCsv(rows, 250);
            db.Database.ExecuteSqlCommand(
                "UPDATE dbo.BVTL_QT_NGUOI_DUNG SET MaDuAn = @Csv WHERE ID = @UserId",
                new SqlParameter("Csv", string.IsNullOrEmpty(csv) ? (object)DBNull.Value : csv),
                new SqlParameter("UserId", userId));
        }

        private static void WriteAuditBestEffort(
            BVTL_REPORTINGEntities db,
            long? userId,
            string userName,
            string maDuAn,
            string actionCode,
            string targetId,
            string detail,
            string ipAddress,
            DateTime now)
        {
            try
            {
                if (!TableExists(db, "BVTL_AUDIT_LOG")) return;

                db.Database.ExecuteSqlCommand(@"
                    INSERT INTO dbo.BVTL_AUDIT_LOG (
                        UserId, UserName, MaDuAn, ActionCode, TargetType, TargetId, DetailRedacted, IpAddress, CreatedDate
                    ) VALUES (
                        @UserId, @UserName, @MaDuAn, @ActionCode, @TargetType, @TargetId, @DetailRedacted, @IpAddress, @CreatedDate
                    )",
                    new SqlParameter("UserId", (object)userId ?? DBNull.Value),
                    new SqlParameter("UserName", (object)userName ?? DBNull.Value),
                    new SqlParameter("MaDuAn", (object)maDuAn ?? DBNull.Value),
                    new SqlParameter("ActionCode", actionCode),
                    new SqlParameter("TargetType", "USER_PROJECT"),
                    new SqlParameter("TargetId", targetId ?? string.Empty),
                    new SqlParameter("DetailRedacted", (object)detail ?? DBNull.Value),
                    new SqlParameter("IpAddress", (object)ipAddress ?? DBNull.Value),
                    new SqlParameter("CreatedDate", now));
            }
            catch (Exception ex)
            {
                log.Warn("UserProjectAssignmentDA.WriteAuditBestEffort failed: " + ex.Message);
            }
        }
    }
}
