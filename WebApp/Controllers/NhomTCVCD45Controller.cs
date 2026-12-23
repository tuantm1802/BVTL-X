using ClosedXML.Excel;
using Common.Common;
using Data.InterfaceDA.Admin;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using WebApp.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Mvc;

namespace WebApp.Controllers
{
    public class NhomTCVCD45Controller : BaseController
    {
        private readonly ICD45NhomTcvDA _nhomTcvDA;
        private readonly ICityDA _cityDA;
        private readonly IBVTL_NHOM_TBHDA _nhomDA;

        public NhomTCVCD45Controller(
            ICD45NhomTcvDA nhomTcvDA,
            ICityDA cityDA,
            IBVTL_NHOM_TBHDA nhomDA)
        {
            _nhomTcvDA = nhomTcvDA;
            _cityDA = cityDA;
            _nhomDA = nhomDA;
        }

        [HasCredential(ControllerName = "NhomTCVCD45")]
        public ActionResult Index()
        {
            var user = Session["USER_SESSION"] as UserLogin;
            if (user == null) return Redirect("/Login/Index");
            return View();
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public JsonResult GetFilterData()
        {
            try
            {
                var allowedCodes = GetUserAllowedCityCodes();
                bool isAdmin = IsCurrentUserAdmin();

                var all6Provinces = new[] { "HNO", "HPG", "HYE", "NAN", "NBI", "HCM" };
                var allowedTarget = isAdmin ? all6Provinces : all6Provinces.Where(c => allowedCodes.Any(a => string.Equals(a, c, StringComparison.OrdinalIgnoreCase))).ToArray();

                var cities = _cityDA.GetAll()
                                    .Where(x => allowedTarget.Contains(x.Code))
                                    .Select(x => new { CityCode = x.Code, CityName = x.Name })
                                    .ToList();

                var scopedProject = ResolveActiveProjectCode(null, legacyUnitTestFallback: "CD45");
                var nhomsQuery = _nhomDA.GetAll().Where(x => (string.Equals(x.maduan, scopedProject, StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(x.maduan)) && !string.Equals(x.maduan, "CH07", StringComparison.OrdinalIgnoreCase));
                if (!isAdmin)
                {
                    nhomsQuery = nhomsQuery.Where(x => !string.IsNullOrEmpty(x.city_code) && allowedCodes.Any(a => string.Equals(a, x.city_code.Trim(), StringComparison.OrdinalIgnoreCase)));
                }
                var nhoms = nhomsQuery.OrderBy(x => x.city_code).ThenBy(x => x.tennhom_tbh).Select(x => new { 
                                        MaNhom = !string.IsNullOrEmpty(x.manhom_tbh_map) ? x.manhom_tbh_map : x.manhom_tbh, 
                                        TenNhom = x.tennhom_tbh, 
                                        CityCode = x.city_code,
                                        Prefix = x.GetXungDanh(),
                                        ShortPrefix = x.GetShortXungDanh(),
                                        ChucDanh = x.GetChucDanh(),
                                        DisplayName = $"[{x.GetShortXungDanh()}] {x.tennhom_tbh}"
                                    })
                                    .ToList();

                return Json(new { Success = true, Cities = cities, Nhoms = nhoms, IsAdmin = isAdmin });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = ex.Message });
            }
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public JsonResult GetList(string cityCode, string maNhom, string keyword)
        {
            try
            {
                string scopedCity = ScopeCityCodeFilter(cityCode);
                if (scopedCity == "__NO_ACCESS__")
                {
                    return Json(new { Success = true, Data = new List<object>(), Kpi = (object)null });
                }
                var list = _nhomTcvDA.GetListNhomTcv(scopedCity, maNhom, keyword);
                var kpi = _nhomTcvDA.GetKpiStats();
                return Json(new { Success = true, Data = list, Kpi = kpi });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi khi lấy danh sách: " + ex.Message });
            }
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public ActionResult ExportExcel(string cityCode, string maNhom)
        {
            try
            {
                string scopedCity = ScopeCityCodeFilter(cityCode);
                if (scopedCity == "__NO_ACCESS__")
                {
                    return Content("Bạn không có quyền truy cập dữ liệu khu vực này.");
                }
                var data = _nhomTcvDA.GetAllForExport(scopedCity, maNhom);

                using (var workbook = new XLWorkbook())
                {
                    var ws = workbook.Worksheets.Add("Nhom_TCV_CD45");
                    ws.Cell(1, 1).Value = "DANH SÁCH TIẾP CẬN VIÊN & NHÓM - DỰ ÁN CD45 (DREAMH)";
                    ws.Cell(1, 1).Style.Font.Bold = true;
                    ws.Cell(1, 1).Style.Font.FontSize = 14;

                    var headers = new string[] { "STT", "Tỉnh/Thành", "Mã Nhóm", "Xưng danh / Loại hình", "Tên Nhóm CBO", "Chức danh người ký", "Mã TCV", "Tên Tiếp Cận Viên", "Giới tính", "TCV Năm 1", "Trạng thái", "Ngày cập nhật" };

                    for (int i = 0; i < headers.Length; i++)
                    {
                        ws.Cell(3, i + 1).Value = headers[i];
                    }

                    var headerRange = ws.Range(3, 1, 3, headers.Length);
                    headerRange.Style.Font.Bold = true;
                    headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8ECEF");

                    int row = 4;
                    int stt = 1;
                    foreach (var item in data)
                    {
                        bool hasTcv = !string.IsNullOrEmpty(item.MA_TCV) || !string.IsNullOrEmpty(item.TEN_TCV);
                        ws.Cell(row, 1).Value = stt++;
                        ws.Cell(row, 2).Value = item.CityName ?? item.CITY_CODE;
                        ws.Cell(row, 3).Value = item.MA_NHOM;
                        ws.Cell(row, 4).Value = item.GetXungDanh();
                        ws.Cell(row, 5).Value = item.TEN_NHOM;
                        ws.Cell(row, 6).Value = item.GetChucDanh();
                        ws.Cell(row, 7).Value = item.MA_TCV ?? "";
                        ws.Cell(row, 8).Value = !string.IsNullOrEmpty(item.TEN_TCV) ? item.TEN_TCV : (string.IsNullOrEmpty(item.MA_TCV) ? "(Chưa có TCV)" : "");
                        ws.Cell(row, 9).Value = hasTcv ? item.GetGioiTinhText() : "";
                        ws.Cell(row, 10).Value = hasTcv ? ((item.LA_TCV_NAM_1 ?? true) ? "Có (Năm 1)" : "Không") : "";
                        ws.Cell(row, 11).Value = string.IsNullOrEmpty(item.MA_TCV) && string.IsNullOrEmpty(item.TEN_TCV) ? "Chưa có TCV" : (item.IsActive ? "Đang hoạt động" : "Ngừng hoạt động");
                        ws.Cell(row, 12).Value = item.CreatedDate != DateTime.MinValue ? item.CreatedDate.ToString("dd/MM/yyyy HH:mm") : "";
                        row++;
                    }

                    ws.Columns().AdjustToContents();

                    using (MemoryStream stream = new MemoryStream())
                    {
                        workbook.SaveAs(stream);
                        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "DanhSach_TCV_CD45_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".xlsx");
                    }
                }
            }
            catch (Exception ex)
            {
                return Content("Lỗi khi xuất Excel: " + ex.Message);
            }
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Write)]
        public JsonResult UpdateNhomPrefix(string maNhom, string prefix, string shortPrefix, string chucDanh = null)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null) return Json(new { Success = false, Message = "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại!" });

                if (string.IsNullOrEmpty(maNhom)) return Json(new { Success = false, Message = "Mã nhóm không hợp lệ." });

                bool ok = _nhomDA.UpdatePrefix(maNhom, prefix, shortPrefix, chucDanh);
                return Json(new { Success = ok, Message = ok ? "Cập nhật xưng danh & chức danh nhóm thành công!" : "Lỗi khi cập nhật thông tin nhóm." });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Write)]
        public JsonResult SaveTcv(CD45_TcvSaveModel model)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null) return Json(new { Success = false, Message = "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại!" });

                if (!IsCurrentUserAdmin() && !string.IsNullOrEmpty(model?.CITY_CODE))
                {
                    var allowedCodes = GetUserAllowedCityCodes();
                    if (!allowedCodes.Any(a => string.Equals(a, model.CITY_CODE.Trim(), StringComparison.OrdinalIgnoreCase)))
                    {
                        return Json(new { Success = false, Message = "Bạn không có quyền quản lý TCV tại tỉnh/thành này!" });
                    }
                }

                string msg;
                bool ok = _nhomTcvDA.SaveTcv(model, user.UserName, out msg);
                return Json(new { Success = ok, Message = msg });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Write)]
        public JsonResult ToggleTcvStatus(int id)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null) return Json(new { Success = false, Message = "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại!" });

                string msg;
                bool ok = _nhomTcvDA.ToggleStatus(id, user.UserName, out msg);
                return Json(new { Success = ok, Message = msg });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpPost]
        [RequireActiveProject(Mode = ProjectAccessMode.Write)]
        public JsonResult DeleteTcv(int id)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null) return Json(new { Success = false, Message = "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại!" });

                string msg;
                bool ok = _nhomTcvDA.DeleteTcv(id, user.UserName, out msg);
                return Json(new { Success = ok, Message = msg });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpGet]
        [RequireActiveProject(Mode = ProjectAccessMode.Read)]
        public JsonResult GetNextTcvCode(string maNhom)
        {
            try
            {
                string nextCode = _nhomTcvDA.GetNextTcvCode(maNhom);
                return Json(new { Success = true, NextCode = nextCode }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = ex.Message, NextCode = "1" }, JsonRequestBehavior.AllowGet);
            }
        }
    }
}
