using Common;
using Data.InterfaceDA.Admin;
using log4net;
using Model.Model;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Data.Admin
{
    public class SyncDataDA: ISyncDataDA
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        BVTL_REPORTINGEntities db = new BVTL_REPORTINGEntities();

        /// <summary>
        /// Lấy tất cả Nhóm thu thập dữ liệu theo trang
        /// </summary>
        /// <param name="modelSearch"></param>
        /// <returns></returns>
        public List<BVTL_API> GetAllByPage(ModelSearch modelSearch, ref int totalRow, string status = "1")
        {
            db.Configuration.ProxyCreationEnabled = false;
            int pageSize = modelSearch.pageSize > 0 ? modelSearch.pageSize : 10;
            int skipRows = (modelSearch.currentPage - 1) * pageSize;

            var query = db.BVTL_API.AsQueryable();

            // Lọc theo trạng thái Kích hoạt / Hủy
            if (status == "1" || status == "active")
            {
                query = query.Where(x => x.IsActive == true);
            }
            else if (status == "0" || status == "inactive")
            {
                query = query.Where(x => x.IsActive == false);
            }
            // Nếu status == "all" hoặc "-1" -> lấy tất cả

            if (!string.IsNullOrEmpty(modelSearch.KeyWord))
            {
                string kw = modelSearch.KeyWord.Trim().ToLower();
                query = query.Where(x => (x.NameSyncdata != null && x.NameSyncdata.ToLower().Contains(kw))
                                      || (x.Api_Code != null && x.Api_Code.ToLower().Contains(kw))
                                      || (x.ReportId != null && x.ReportId.ToLower().Contains(kw)));
            }

            totalRow = query.Count();
            var queryResultPage = query.OrderBy(x => x.Api_Id).Skip(skipRows).Take(pageSize).ToList();
            return queryResultPage;
        }


        /// <summary>
        /// Thêm dữ liệu bảng SKTTTest
        /// </summary>
        /// <param name="dataInsert"></param>
        /// <returns></returns>
        public ObjectMessage InsertDataFromApi(DataTable dattableInsert, string tableName, string stringConnect)
        {
            ObjectMessage obj = new ObjectMessage();

            SqlConnection conn = new SqlConnection(stringConnect);
            SqlTransaction transaction;

            if (conn.State == ConnectionState.Closed) conn.Open();
            transaction = conn.BeginTransaction();

            try
            {
                //Bulk insert into table 
                using (SqlBulkCopy bulkcopy = new SqlBulkCopy(conn, SqlBulkCopyOptions.Default, transaction))
                {
                    bulkcopy.DestinationTableName = "dbo."+ tableName;
                    bulkcopy.WriteToServer(dattableInsert);
                    bulkcopy.Close();
                }
                transaction.Commit();
                conn.Close();

                obj.Error = false;
            }
            catch (Exception ex)
            {
                transaction.Rollback();
                conn.Close();
                log.Error("InsertDataDA - Thêm "+ tableName + ": " + ex.Message);
                obj.Error = true;
                obj.Title = ex.Message;
            }
            finally
            {
                conn.Close();
            }
            return obj;
        }

        /// <summary>
        /// Kiểm tra tên bảng hợp lệ theo whitelist an toàn trước khi xóa.
        /// Chặn SQL injection, dấu chấm, khoảng trắng và các tiền tố bảng hệ thống nhạy cảm.
        /// </summary>
        public static bool IsValidSyncTableName(string tableName)
        {
            if (string.IsNullOrWhiteSpace(tableName)) return false;

            // Chỉ cho phép tên bảng đơn giản: bắt đầu bằng chữ/gạch dưới, không có ký tự đặc biệt
            if (!Regex.IsMatch(tableName, @"^[A-Za-z_][A-Za-z0-9_]{0,127}$"))
                return false;

            // Chặn các tiền tố bảng hệ thống và bảo mật nhạy cảm
            var blocked = new[] { "sys", "BVTL_QT_", "__MigrationHistory", "aspnet" };
            foreach (var prefix in blocked)
            {
                if (tableName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            return true;
        }

        /// <summary>
        ///Xóa dữ liệu — tên bảng bắt buộc qua whitelist trước khi thực thi SQL.
        /// </summary>
        public ObjectMessage DeleteData(string tableName)
        {
            ObjectMessage obj = new ObjectMessage();

            if (!IsValidSyncTableName(tableName))
            {
                log.Warn("SyncDataDA.DeleteData: Tên bảng không hợp lệ hoặc nằm trong danh sách cấm: [" + tableName + "]. Hủy thao tác xóa.");
                obj.Error = true;
                obj.Title = "Tên bảng không hợp lệ: " + tableName;
                return obj;
            }

            try
            {
                log.Info("SyncDataDA.DeleteData: Xóa dữ liệu bảng [" + tableName + "].");
                var sqlString = "DELETE FROM [" + tableName + "]";
                db.Database.ExecuteSqlCommand(sqlString);
                obj.Error = false;
            }
            catch (Exception ex)
            {
                log.Error("SyncDataDA - Xóa dữ liệu bảng [" + tableName + "]: " + ex.Message);
                obj.Error = true;
                obj.Title = ex.Message;
            }
            return obj;
        }


    }
}
