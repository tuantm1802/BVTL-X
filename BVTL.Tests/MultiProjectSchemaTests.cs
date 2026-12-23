using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend.MultiProject;
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BVTL.Tests
{
    [TestClass]
    public class MultiProjectSchemaTests
    {
        private static string _sqlContent;
        private static string _sqlFilePath;

        [ClassInitialize]
        public static void ClassInitialize(TestContext ctx)
        {
            _sqlFilePath = LocateSqlFile();
        }

        private static string LocateSqlFile()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "WebApp.sln")))
                    return Path.Combine(dir.FullName, "SQL_MultiProject_v2_Schema.sql");
                dir = dir.Parent;
            }
            return null;
        }

        private string GetContent()
        {
            if (_sqlContent == null)
            {
                Assert.IsNotNull(_sqlFilePath, "Không tìm thấy SQL_MultiProject_v2_Schema.sql — walk-up từ BaseDirectory không tìm thấy WebApp.sln.");
                Assert.IsTrue(File.Exists(_sqlFilePath), $"File SQL không tồn tại: {_sqlFilePath}");
                _sqlContent = File.ReadAllText(_sqlFilePath, Encoding.UTF8);
            }
            return _sqlContent;
        }

        // ── P0: BOM ──────────────────────────────────────────────────────────────

        [TestMethod]
        public void P0_SqlFile_HasUtf8Bom()
        {
            Assert.IsNotNull(_sqlFilePath, "File SQL không tìm thấy.");
            Assert.IsTrue(File.Exists(_sqlFilePath), $"File không tồn tại: {_sqlFilePath}");

            var bytes = File.ReadAllBytes(_sqlFilePath);
            Assert.IsTrue(bytes.Length >= 3, "File SQL quá nhỏ, không có BOM.");
            Assert.AreEqual(0xEF, bytes[0], "Byte 0 phải là 0xEF (UTF-8 BOM).");
            Assert.AreEqual(0xBB, bytes[1], "Byte 1 phải là 0xBB (UTF-8 BOM).");
            Assert.AreEqual(0xBF, bytes[2], "Byte 2 phải là 0xBF (UTF-8 BOM).");
        }

        // ── P0: No PROD / No DROP TABLE ───────────────────────────────────────────

        [TestMethod]
        public void P0_SqlFile_NoProdDbReference()
        {
            var content = GetContent();
            Assert.IsFalse(
                content.IndexOf("BVTL_REPORTING_PROD", StringComparison.OrdinalIgnoreCase) >= 0,
                "File SQL không được chứa tên DB PROD 'BVTL_REPORTING_PROD'.");
        }

        [TestMethod]
        public void P0_SqlFile_NoDropTable()
        {
            var content = GetContent();
            Assert.IsFalse(
                content.IndexOf("DROP TABLE", StringComparison.OrdinalIgnoreCase) >= 0,
                "File SQL không được chứa 'DROP TABLE'.");
        }

        // ── P0: No mojibake ───────────────────────────────────────────────────────

        [TestMethod]
        public void P0_SqlFile_NoMojibake()
        {
            Assert.IsNotNull(_sqlFilePath, "File SQL không tìm thấy.");
            var raw = File.ReadAllBytes(_sqlFilePath);
            var decoded = Encoding.UTF8.GetString(raw);

            Assert.IsFalse(decoded.IndexOf('\uFFFD') >= 0, "File SQL chứa ký tự thay thế U+FFFD — có thể bị mojibake khi đọc UTF-8.");
            Assert.IsFalse(
                Regex.IsMatch(decoded, @"[\u00C3][\u00A0-\u00BF]|\u00C2\u00A0|\u00E1[\u00BA-\u00BB]|\u00C4\u2018"),
                "File SQL chứa chuỗi mojibake tiếng Việt (UTF-8/Windows-1252).");
            Assert.IsTrue(
                decoded.Contains("Dự Án") || decoded.Contains("dự án") || decoded.Contains("DỰ ÁN")
                || decoded.Contains("Nâng cấp") || decoded.Contains("nâng cấp"),
                "File SQL phải chứa text tiếng Việt mẫu — xác nhận encoding đúng.");
        }

        // ── P0: No literal secret ─────────────────────────────────────────────────

        [TestMethod]
        public void P0_SqlFile_NoLiteralSecret()
        {
            var content = GetContent();
            Assert.IsFalse(
                Regex.IsMatch(content, @"Password\s*=\s*['""][^'""]{4,}", RegexOptions.IgnoreCase),
                "File SQL không được chứa password cứng dạng Password='...'.");
            Assert.IsFalse(
                Regex.IsMatch(content, @"\bpwd\s*=\s*['""][^'""]{4,}", RegexOptions.IgnoreCase),
                "File SQL không được chứa pwd='...'.");
            Assert.IsFalse(
                Regex.IsMatch(content, @"enc:v\d+:[A-Za-z0-9+/=]{20,}"),
                "File SQL không được chứa token mã hóa cứng.");
        }

        // ── P1: Core schema present ───────────────────────────────────────────────

        [TestMethod]
        public void P1_SqlFile_Contains12NewTables()
        {
            var content = GetContent();
            var tables = new[]
            {
                "BVTL_SYS_SETTING",
                "BVTL_DU_AN_GIA_HAN_LOG",
                "BVTL_DU_AN_FEATURE_FLAG",
                "BVTL_DU_AN_NOTIFY_CFG",
                "BVTL_QT_NGUOI_DUNG_DU_AN",
                "BVTL_API_SYNC_LOG",
                "BVTL_API_FIELD_MAPPING",
                "REDCAP_RAW_RECORD",
                "REDCAP_DATA_DICTIONARY",
                "REDCAP_INDICATOR_DEF",
                "BVTL_AUDIT_LOG",
                "BVTL_DU_AN_SNAPSHOT"
            };
            foreach (var table in tables)
                Assert.IsTrue(content.Contains(table), $"File SQL thiếu bảng: {table}");
        }

        [TestMethod]
        public void P1_SqlFile_ContainsCoreColumns()
        {
            var content = GetContent();
            Assert.IsTrue(content.Contains("PayloadJson"), "Thiếu cột PayloadJson (REDCAP_RAW_RECORD).");
            Assert.IsTrue(content.Contains("ISJSON"), "Thiếu CHECK ISJSON (REDCAP_RAW_RECORD).");
            Assert.IsTrue(content.Contains("LifecycleStatus"), "Thiếu cột LifecycleStatus (BVTL_DU_AN).");
            Assert.IsTrue(content.Contains("GracePeriodDays"), "Thiếu cột GracePeriodDays (BVTL_DU_AN).");
            Assert.IsTrue(content.Contains("ExportDataAccessGroups"), "Thiếu cột ExportDataAccessGroups (BVTL_API).");
            Assert.IsTrue(content.Contains("AutoPauseSyncOnExpire"), "Thiếu cột AutoPauseSyncOnExpire.");
            Assert.IsTrue(content.Contains("ReadOnlyOnExpire"), "Thiếu cột ReadOnlyOnExpire.");
            Assert.IsTrue(content.Contains("MaskPiiAfterExpiry"), "Thiếu cột MaskPiiAfterExpiry.");
            Assert.IsTrue(content.Contains("UnitMappingMode"), "Thiếu cột UnitMappingMode.");
            Assert.IsTrue(content.Contains("RepeatInstrument"), "Thiếu cột RepeatInstrument.");
            Assert.IsTrue(content.Contains("RepeatInstance"), "Thiếu cột RepeatInstance.");
        }

        [TestMethod]
        public void P1_SqlFile_IsIdempotentByPattern()
        {
            var content = GetContent();
            Assert.IsTrue(
                content.IndexOf("IF OBJECT_ID", StringComparison.OrdinalIgnoreCase) >= 0,
                "File SQL phải dùng IF OBJECT_ID để kiểm tra bảng trước khi tạo.");
            Assert.IsTrue(
                content.IndexOf("COL_LENGTH", StringComparison.OrdinalIgnoreCase) >= 0,
                "File SQL phải dùng COL_LENGTH để kiểm tra cột trước khi ALTER/ADD.");
            Assert.IsFalse(
                content.IndexOf("Update-Database", StringComparison.OrdinalIgnoreCase) >= 0,
                "File SQL không được chứa 'Update-Database' (EF migration command).");
        }

        [TestMethod]
        public void P1_SqlFile_HasProdGuard()
        {
            var content = GetContent();
            Assert.IsTrue(
                content.IndexOf("PROD", StringComparison.OrdinalIgnoreCase) >= 0 &&
                content.IndexOf("RAISERROR", StringComparison.OrdinalIgnoreCase) >= 0,
                "File SQL phải có guard RAISERROR chặn chạy trên môi trường PROD.");
        }

        // ── P1: DTO defaults ──────────────────────────────────────────────────────

        [TestMethod]
        public void P1_DuAnV2Dto_Defaults_MatchSql()
        {
            var dto = new DuAnV2Dto();
            Assert.AreEqual(30, dto.GracePeriodDays, "GracePeriodDays default phải là 30.");
            Assert.IsTrue(dto.AutoPauseSyncOnExpire, "AutoPauseSyncOnExpire default phải là true.");
            Assert.IsTrue(dto.ReadOnlyOnExpire, "ReadOnlyOnExpire default phải là true.");
            Assert.IsFalse(dto.MaskPiiAfterExpiry, "MaskPiiAfterExpiry default phải là false.");
            Assert.IsTrue(dto.IsActive, "IsActive default phải là true.");
        }

        [TestMethod]
        public void P1_ApiV2Dto_Defaults_MatchSql()
        {
            var dto = new ApiV2Dto();
            Assert.AreEqual(120, dto.TimeoutSeconds, "TimeoutSeconds default phải là 120.");
            Assert.AreEqual(3, dto.MaxRetries, "MaxRetries default phải là 3.");
            Assert.IsFalse(dto.ExportDataAccessGroups, "ExportDataAccessGroups default phải là false.");
            Assert.IsFalse(dto.IsTokenEncrypted, "IsTokenEncrypted default phải là false.");
        }

        [TestMethod]
        public void P1_NguoiDungDuAnDto_Defaults_MatchSql()
        {
            var dto = new NguoiDungDuAnDto();
            Assert.AreEqual("Inherit", dto.CityScopeMode, "CityScopeMode default phải là 'Inherit'.");
            Assert.IsFalse(dto.IsDefault, "IsDefault default phải là false.");
            Assert.IsTrue(dto.IsActive, "IsActive default phải là true.");
        }

        [TestMethod]
        public void P1_RedcapRawRecordDto_Defaults_MatchSql()
        {
            var dto = new RedcapRawRecordDto();
            Assert.AreEqual(string.Empty, dto.RepeatInstrument, "RepeatInstrument default phải là empty string.");
            Assert.AreEqual(0, dto.RepeatInstance, "RepeatInstance default phải là 0.");
            Assert.IsFalse(dto.IsDeletedInSource, "IsDeletedInSource default phải là false.");
        }

        [TestMethod]
        public void P1_ApiFieldMappingDto_Default_IsActive()
        {
            var dto = new ApiFieldMappingDto();
            Assert.IsTrue(dto.IsActive, "ApiFieldMappingDto.IsActive default phải là true.");
        }

        [TestMethod]
        public void P1_SqlFile_PreservesTokenApiNotNull()
        {
            var content = GetContent();
            Assert.IsTrue(
                content.IndexOf("ALTER COLUMN [TokenApi] VARCHAR(512) NOT NULL", StringComparison.OrdinalIgnoreCase) >= 0,
                "Migration phải giữ nguyên NOT NULL cho BVTL_API.TokenApi để khớp EDMX/DB DEV.");
        }

        [TestMethod]
        public void P1_SqlFile_ContainsPerTableOwnershipMarkers()
        {
            var content = GetContent();
            var tables = new[]
            {
                "BVTL_SYS_SETTING",
                "BVTL_DU_AN_GIA_HAN_LOG",
                "BVTL_DU_AN_FEATURE_FLAG",
                "BVTL_DU_AN_NOTIFY_CFG",
                "BVTL_QT_NGUOI_DUNG_DU_AN",
                "BVTL_API_SYNC_LOG",
                "BVTL_API_FIELD_MAPPING",
                "REDCAP_RAW_RECORD",
                "REDCAP_DATA_DICTIONARY",
                "REDCAP_INDICATOR_DEF",
                "BVTL_AUDIT_LOG",
                "BVTL_DU_AN_SNAPSHOT"
            };
            foreach (var table in tables)
                Assert.IsTrue(content.Contains($"DAS03_Owned_{table}"), $"Thiếu ownership marker: DAS03_Owned_{table}");
        }

        [TestMethod]
        public void P2_ApiSyncDtos_ColumnNames_MatchSql()
        {
            var api = new ApiV2Dto { Api_Id = 1 };
            var log = new ApiSyncLogDto { Api_Id = 1, Api_Code = "A1" };
            Assert.AreEqual(1, api.Api_Id);
            Assert.AreEqual(1, log.Api_Id);
            Assert.AreEqual("A1", log.Api_Code);
        }

        // ── P2: Seed strings present ──────────────────────────────────────────────

        [TestMethod]
        public void P2_SqlFile_ContainsCd45FeatureFlags()
        {
            var content = GetContent();
            var flags = new[]
            {
                "BAO_CAO_CHI_SO",
                "BAO_CAO_BAC_SI",
                "BAO_CAO_TU_VAN",
                "DATA_QUALITY",
                "NHOM_TCV",
                "SCHEDULED_REPORT",
                "KHO_VAT_PHAM"
            };
            foreach (var flag in flags)
                Assert.IsTrue(content.Contains(flag), $"File SQL thiếu seed feature flag: {flag}");
        }

        [TestMethod]
        public void P2_SqlFile_ContainsGlobalAutoSyncEnabledSeed()
        {
            var content = GetContent();
            Assert.IsTrue(content.Contains("GlobalAutoSyncEnabled"), "File SQL phải có seed GlobalAutoSyncEnabled trong BVTL_SYS_SETTING.");
            Assert.IsTrue(content.Contains("SchedulerHostMode"), "File SQL phải có seed SchedulerHostMode trong BVTL_SYS_SETTING.");
        }
    }
}
