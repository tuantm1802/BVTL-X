using Model.Model;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Data.InterfaceDA.Admin
{
    public interface IBVTL_NHOM_TBHDA
    {

        /// <summary>
        /// Lấy tất cả Nhóm thu thập dữ liệu theo trang
        /// </summary>
        /// <param name="modelSearch"></param>
        /// <returns></returns>
        List<NhomTBHPageModel> GetAllByPage(ModelSearch modelSearch);

        /// <summary>
        /// Lấy tất cả Nhóm thu thập dữ liệu
        /// </summary>
        /// <param name="modelSearch"></param>
        /// <returns></returns>
        List<BVTL_NHOM_TBH> GetAll(string maDuAn = "CD45");

        /// <summary>
        /// Lấy Nhóm thu thập dữ liệu theo id
        /// </summary>
        /// <param name="maNhom"></param>
        /// <returns></returns>
        BVTL_NHOM_TBH GetItemByMaNhom(string maNhom);

        /// <summary>
        /// Lấy Nhóm thu thập dữ liệu theo nhiều mã
        /// </summary>
        /// <param name="maNhoms"></param>
        /// <returns></returns>
         List<NhomTBHPageModel> GetItemByMaNhoms(string maNhoms);
         List<NhomTBHPageModel> GetItemByMaNhomMap(string maNhom);

        /// <summary>
        /// Lấy Nhóm thu thập dữ liệu theo tỉnh
        /// </summary>
        /// <param name="maNhom"></param>
        /// <returns></returns>
        List<NhomTBHPageModel> GetItemByCityCodes(string cityCodes);
        List<NhomTBHPageModel> GetItemByCityCodesMaDuAn(string cityCodes, string maDuAn);

        /// <summary>
        /// Lấy danh sách người dùng thep Nhóm thu thập dữ liệu theo id
        /// </summary>
        /// <param name="maNhom"></param>
        /// <returns></returns>
        List<BVTL_QT_NGUOI_DUNG> GetAllUserByMaNhom(string maNhom);

        /// <summary>
        /// Thêm mới
        /// </summary>
        /// <param name="BVTL_NHOM_TBH"></param>
        /// <returns></returns>
        ObjectMessage Add(BVTL_NHOM_TBH BVTL_NHOM_TBH);

        /// <summary>
        /// Chỉnh sửa
        /// </summary>
        /// <param name="BVTL_NHOM_TBH"></param>
        /// <returns></returns>
        ObjectMessage Edit(BVTL_NHOM_TBH BVTL_NHOM_TBH);

        /// <summary>
        /// Xóa
        /// </summary>
        /// <param name="maNhom"></param>
        /// <returns></returns>
        ObjectMessage Delete(string maNhom, int userId);

        /// <summary>
        /// Cập nhật Xưng danh (Prefix), Xưng danh viết tắt (ShortPrefix) và Chức danh người ký (ChucDanh) cho Nhóm CBO
        /// </summary>
        bool UpdatePrefix(string maNhom, string prefix, string shortPrefix, string chucDanh = null);
    }
}
