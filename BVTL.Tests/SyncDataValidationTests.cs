using Data.Admin;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BVTL.Tests
{
    [TestClass]
    public class SyncDataValidationTests
    {
        [TestMethod]
        public void IsValidSyncTableName_ValidNames_ReturnTrue()
        {
            Assert.IsTrue(SyncDataDA.IsValidSyncTableName("CD45_data"));
            Assert.IsTrue(SyncDataDA.IsValidSyncTableName("ValidTable123"));
            Assert.IsTrue(SyncDataDA.IsValidSyncTableName("my_table"));
            Assert.IsTrue(SyncDataDA.IsValidSyncTableName("SyncData"));
            Assert.IsTrue(SyncDataDA.IsValidSyncTableName("_underscore_start"));
        }

        [TestMethod]
        public void IsValidSyncTableName_SqlInjectionPayloads_ReturnFalse()
        {
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("x; DROP TABLE y"), "Payload SQL injection với dấu chấm phẩy phải bị từ chối.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("a--"), "Comment SQL (--) phải bị từ chối.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("dbo.table"), "Tên có dấu chấm (schema.table) phải bị từ chối.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("table name"), "Tên có khoảng trắng phải bị từ chối.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("1StartWithDigit"), "Tên bắt đầu bằng chữ số phải bị từ chối.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("table/*comment*/"), "Block comment phải bị từ chối.");
        }

        [TestMethod]
        public void IsValidSyncTableName_SystemTablePrefixes_ReturnFalse()
        {
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("sysobjects"), "Tiền tố 'sys' phải bị chặn.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("SysConfig"), "Tiền tố 'sys' (case-insensitive) phải bị chặn.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("BVTL_QT_users"), "Tiền tố 'BVTL_QT_' phải bị chặn.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("__MigrationHistory"), "Bảng migration EF phải bị chặn.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("aspnet_Users"), "Bảng ASP.NET membership phải bị chặn.");
        }

        [TestMethod]
        public void IsValidSyncTableName_NullOrEmpty_ReturnFalse()
        {
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName(null), "null phải bị từ chối.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName(string.Empty), "Chuỗi rỗng phải bị từ chối.");
            Assert.IsFalse(SyncDataDA.IsValidSyncTableName("   "), "Chuỗi chỉ có khoảng trắng phải bị từ chối.");
        }
    }
}
