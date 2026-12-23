using ClosedXML.Excel;
using Common;
using Common.Common;
using Data.InterfaceDA.Admin;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Mvc;
using WebApp.Services;

namespace WebApp.Controllers
{
    public class BaoCaoChiSoCD45Controller : BaseController
    {
        private readonly ICityDA _CityDA;
        private readonly IBVTL_NHOM_TBHDA _BVTL_NHOM_TBHDA;
        private readonly IBaoCaoChiSoCD45DA _BaoCaoChiSoCD45DA;

        public BaoCaoChiSoCD45Controller(
            ICityDA cityDA,
            IBVTL_NHOM_TBHDA bvtlNhomTbhDA,
            IBaoCaoChiSoCD45DA baoCaoChiSoCD45DA)
        {
            _CityDA = cityDA;
            _BVTL_NHOM_TBHDA = bvtlNhomTbhDA;
            _BaoCaoChiSoCD45DA = baoCaoChiSoCD45DA;
        }

        [HasCredential(ControllerName = "BaoCaoChiSoCD45")]
        public ActionResult Index()
        {
            var user = Session["USER_SESSION"] as UserLogin;
            if (user == null) return Redirect("/Login/Index");
            ViewBag.IsAdmin = IsCurrentUserAdmin();
            return View();
        }

        [HttpPost]
        public JsonResult GetFilterData(string cityMode = "NEW34")
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null) return Json(new { Success = false, Message = "Chưa đăng nhập" });

                var allowedCodes = GetUserAllowedCityCodes();
                bool isAdmin = IsCurrentUserAdmin();

                object cities;
                if (string.Equals(cityMode, "OLD63", StringComparison.OrdinalIgnoreCase))
                {
                    var allOld = _CityDA.GetAll();
                    if (!isAdmin)
                    {
                        allOld = allOld.Where(x => allowedCodes.Contains(x.Code)).ToList();
                    }
                    cities = allOld.OrderByDescending(x => !string.IsNullOrEmpty(x.Code_Map))
                                   .ThenBy(x => x.Name)
                                   .Select(x => new
                                   {
                                       CityCode = x.Code,
                                       CityName = (!string.IsNullOrEmpty(x.Code_Map) ? "⭐ " : "") + x.Name + (!string.IsNullOrEmpty(x.Code_Map) ? " (" + x.Code_Map + ")" : ""),
                                       IsKey = !string.IsNullOrEmpty(x.Code_Map),
                                       OldCodes = new[] { x.Code }
                                   })
                                   .ToList();
                }
                else
                {
                    var newCities = _CityDA.GetAllNewCities();
                    var mappings = _CityDA.GetCityMappings();
                    var mapGroup = mappings.GroupBy(m => m.NewCityCode).ToDictionary(g => g.Key, g => g.Select(m => m.OldCityCode).ToArray(), StringComparer.OrdinalIgnoreCase);

                    if (!isAdmin)
                    {
                        newCities = newCities.Where(x => allowedCodes.Contains(x.Code) ||
                            (mapGroup.ContainsKey(x.Code) && mapGroup[x.Code].Any(old => allowedCodes.Contains(old)))).ToList();
                    }

                    cities = newCities.OrderByDescending(x => x.IsKeyProvince)
                                      .ThenBy(x => x.DisplayOrder)
                                      .ThenBy(x => x.Name)
                                      .Select(x => new
                                      {
                                          CityCode = x.Code,
                                          CityName = (x.IsKeyProvince ? "⭐ " : "") + x.Name + (x.OldCount > 1 ? string.Format(" ({0} tỉnh gộp)", x.OldCount) : ""),
                                          IsKey = x.IsKeyProvince,
                                          OldCodes = mapGroup.ContainsKey(x.Code) ? mapGroup[x.Code] : new[] { x.Code }
                                      })
                                      .ToList();
                }

                var scopedProject = ResolveActiveProjectCode(null, legacyUnitTestFallback: "CD45");
                var nhomsQuery = _BVTL_NHOM_TBHDA.GetAll().Where(x => string.Equals(x.maduan, scopedProject, StringComparison.OrdinalIgnoreCase));
                if (!isAdmin)
                {
                    nhomsQuery = nhomsQuery.Where(x => !string.IsNullOrEmpty(x.city_code) && allowedCodes.Contains(x.city_code.Trim()));
                }
                var nhoms = nhomsQuery.OrderBy(x => x.city_code).ThenBy(x => x.tennhom_tbh).ToList();

                return Json(new { Success = true, Cities = cities, Nhoms = nhoms, IsAdmin = isAdmin });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = ex.Message });
            }
        }

        [HttpPost]
        public JsonResult SearchBaoCao(string FromDate, string ToDate, string MaTinh, string MaNhom, bool IsCumulative = true, int? Nam = null, string MaKy = "12T")
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(FromDate) || !string.IsNullOrWhiteSpace(ToDate))
                {
                    if (!ValidateDateRange(FromDate, ToDate, out var dateError))
                    {
                        return Json(new { Success = false, Message = dateError });
                    }
                }

                string scopedCity = ScopeCityCodeFilter(MaTinh);
                if (scopedCity == "__NO_ACCESS__")
                {
                    return Json(new { Success = true, Data = new List<BaoCaoChiSoCD45Model>(), Warning = (string)null });
                }

                var data = _BaoCaoChiSoCD45DA.GetBaoCaoChiSo(FromDate, ToDate, scopedCity, MaNhom, IsCumulative, Nam, MaKy);
                var breakdowns = _BaoCaoChiSoCD45DA.GetBaoCaoChiSoBreakdown(FromDate, ToDate, scopedCity, MaNhom, IsCumulative, Nam, MaKy);

                ReportValidatorHelper.ValidateChiSoReportArithmetic(data, out string arithmeticWarning);
                ReportValidatorHelper.ValidateChiSoBreakdownReconciliation(data, breakdowns, out string reconWarning);
                string combinedWarning = string.Join(" | ", new[] { arithmeticWarning, reconWarning }.Where(w => !string.IsNullOrWhiteSpace(w)));

                var jsonResult = Json(new
                {
                    Success = true,
                    Data = data,
                    Breakdowns = breakdowns,
                    Warning = string.IsNullOrWhiteSpace(combinedWarning) ? null : combinedWarning
                });
                jsonResult.MaxJsonLength = int.MaxValue;
                return jsonResult;
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpPost]
        public JsonResult GetDrillDownData(string ChiTieuCode, string FromDate, string ToDate, string MaTinh, string MaNhom, bool IsCumulative = true, int? DoiTuong = null, int? GioiTinh = null, int? NhomTuoi = null, string Prov6 = null, string SubType = null)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(FromDate) || !string.IsNullOrWhiteSpace(ToDate))
                {
                    if (!ValidateDateRange(FromDate, ToDate, out var dateError))
                    {
                        return Json(new { Success = false, Message = dateError });
                    }
                }

                string scopedCity = ScopeCityCodeFilter(MaTinh);
                if (scopedCity == "__NO_ACCESS__")
                {
                    return Json(new { Success = true, Data = new List<object>(), Total = 0 });
                }

                var list = _BaoCaoChiSoCD45DA.GetDrillDown(ChiTieuCode, FromDate, ToDate, scopedCity, MaNhom, IsCumulative, DoiTuong, GioiTinh, NhomTuoi, Prov6, SubType);
                var jsonResult = Json(new { Success = true, Data = list, Total = list.Count });
                jsonResult.MaxJsonLength = int.MaxValue;
                return jsonResult;
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [AcceptVerbs(HttpVerbs.Get | HttpVerbs.Post)]
        public ActionResult ExportDrillDownExcel(string ChiTieuCode, string FromDate, string ToDate, string MaTinh, string MaNhom, bool IsCumulative = true, int? DoiTuong = null, int? GioiTinh = null, int? NhomTuoi = null, string Prov6 = null, string SubType = null)
        {
            try
            {
                string scopedCity = ScopeCityCodeFilter(MaTinh);
                if (scopedCity == "__NO_ACCESS__")
                {
                    return Content("<script>alert('Bạn không có quyền truy cập dữ liệu địa bàn này!'); window.history.back();</script>", "text/html; charset=utf-8");
                }

                var list = _BaoCaoChiSoCD45DA.GetDrillDown(ChiTieuCode, FromDate, ToDate, scopedCity, MaNhom, IsCumulative, DoiTuong, GioiTinh, NhomTuoi, Prov6, SubType);

                using (var workbook = new XLWorkbook())
                {
                    var ws = workbook.Worksheets.Add("ChiTiet");
                    ws.Cell(1, 1).Value = $"DANH SÁCH CHI TIẾT CHỈ SỐ [{ChiTieuCode}] - DỰ ÁN CD45 (DREAMH)";
                    ws.Cell(1, 1).Style.Font.Bold = true;
                    ws.Cell(1, 1).Style.Font.FontSize = 13;

                    var headers = new[] { "STT", "Mã KH / Đối tượng", "Tỉnh / Thành", "Nhóm CBO", "Tiếp cận viên", "Nhóm KP / Phân loại", "Ngày thực hiện", "Chi tiết" };
                    for (int i = 0; i < headers.Length; i++)
                    {
                        var cell = ws.Cell(3, i + 1);
                        cell.Value = headers[i];
                        cell.Style.Font.Bold = true;
                        cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E78");
                        cell.Style.Font.FontColor = XLColor.White;
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }

                    int row = 4;
                    int stt = 1;
                    foreach (var d in list)
                    {
                        ws.Cell(row, 1).Value = stt++;
                        ws.Cell(row, 2).Value = d.RECORD_ID;
                        ws.Cell(row, 3).Value = d.TEN_TINH ?? d.CITY_CODE;
                        ws.Cell(row, 4).Value = d.TEN_NHOM ?? d.MA_NHOM;
                        ws.Cell(row, 5).Value = d.TEN_TCV ?? d.MA_TCV ?? "-";
                        ws.Cell(row, 6).Value = d.DOI_TUONG_TEXT;
                        ws.Cell(row, 7).Value = d.NGAY_THUC_HIEN;
                        ws.Cell(row, 8).Value = d.CHI_TIET;
                        row++;
                    }

                    var rng = ws.Range(3, 1, Math.Max(row - 1, 3), headers.Length);
                    rng.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    rng.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                    ws.Columns().AdjustToContents();

                    using (var stream = new MemoryStream())
                    {
                        workbook.SaveAs(stream);
                        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                            $"ChiTiet_{ChiTieuCode}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
                    }
                }
            }
            catch (Exception ex)
            {
                return Content("Lỗi xuất Excel chi tiết: " + ex.Message);
            }
        }

        [HttpPost]
        public JsonResult GetConfig(int Nam, string MaKy)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null) return Json(new { Success = false, Message = "Chưa đăng nhập" });

                var data = _BaoCaoChiSoCD45DA.GetConfig(Nam, MaKy);
                return Json(new { Success = true, Data = data, IsAdmin = IsCurrentUserAdmin() });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi tải cấu hình: " + ex.Message });
            }
        }

        [HttpPost]
        public JsonResult SaveConfig(int Nam, string MaKy, List<CD45_ChiSoDuAnConfigModel> Items)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                if (user == null) return Json(new { Success = false, Message = "Phiên làm việc đã hết hạn!" });

                if (!IsCurrentUserAdmin())
                {
                    return Json(new { Success = false, Message = "Chỉ Quản trị viên (Admin / M&E) mới có quyền cập nhật cấu hình chỉ số dự án." });
                }

                string msg;
                bool ok = _BaoCaoChiSoCD45DA.SaveConfig(Nam, MaKy, Items, user.UserName, out msg);
                return Json(new { Success = ok, Message = msg });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi khi lưu cấu hình: " + ex.Message });
            }
        }

        [AcceptVerbs(HttpVerbs.Get | HttpVerbs.Post)]
        public ActionResult ExportExcel(string FromDate, string ToDate, string MaTinh, string MaNhom, bool IsCumulative = true, int? Nam = null, string MaKy = "12T", bool IncludeSubRows = false, bool IncludeMetaCols = true, bool PortalOrder = true, bool IncludeNA = false)
        {
            if (!string.IsNullOrWhiteSpace(FromDate) || !string.IsNullOrWhiteSpace(ToDate))
            {
                if (!ValidateDateRange(FromDate, ToDate, out var dateError))
                {
                    return Content("<script>alert('" + dateError.Replace("'", "\\'") + "'); window.history.back();</script>", "text/html; charset=utf-8");
                }
            }

            string scopedCity = ScopeCityCodeFilter(MaTinh);
            if (scopedCity == "__NO_ACCESS__")
            {
                return Content("<script>alert('Bạn không có quyền truy cập dữ liệu địa bàn này!'); window.history.back();</script>", "text/html; charset=utf-8");
            }

            var data = _BaoCaoChiSoCD45DA.GetBaoCaoChiSo(FromDate, ToDate, scopedCity, MaNhom, IsCumulative, Nam, MaKy);
            var breakdowns = _BaoCaoChiSoCD45DA.GetBaoCaoChiSoBreakdown(FromDate, ToDate, scopedCity, MaNhom, IsCumulative, Nam, MaKy);

            string tenTinh = "Toàn dự án (6 Tỉnh/TP)";
            if (!string.IsNullOrEmpty(MaTinh))
            {
                var newCity = _CityDA.GetAllNewCities()?.FirstOrDefault(x => string.Equals(x.Code, MaTinh, StringComparison.OrdinalIgnoreCase));
                var oldCity = _CityDA.GetAll()?.FirstOrDefault(x => string.Equals(x.Code, MaTinh, StringComparison.OrdinalIgnoreCase));
                tenTinh = newCity?.Name ?? oldCity?.Name ?? MaTinh;
            }

            string tenNhom = "Tất cả CBO / DNXH";
            string xungDanh = "Nhóm";
            string chucDanh = "Trưởng nhóm";
            if (!string.IsNullOrEmpty(MaNhom))
            {
                var nhom = _BVTL_NHOM_TBHDA.GetAll()?.FirstOrDefault(x =>
                    string.Equals(x.manhom_tbh, MaNhom, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(x.manhom_tbh_map, MaNhom, StringComparison.OrdinalIgnoreCase));
                tenNhom = nhom != null ? nhom.tennhom_tbh : MaNhom;
                xungDanh = nhom != null ? nhom.GetXungDanh() : "Nhóm";
                chucDanh = nhom != null ? nhom.GetChucDanh() : "Trưởng nhóm";
            }

            string kyTitle = MaKy == "6T" ? "Báo cáo 6 Tháng" : (MaKy == "ALL" ? "Lũy kế toàn dự án" : (MaKy == "TuyChon" ? "Tùy chọn ngày" : "Báo cáo Năm (12T)"));
            string modeCalc = IsCumulative ? "Lũy kế đến cuối kỳ" : "Phát sinh trong kỳ";
            string dateDesc = (!string.IsNullOrWhiteSpace(FromDate) && !string.IsNullOrWhiteSpace(ToDate))
                ? $"Từ ngày: {FromDate} đến ngày: {ToDate}"
                : (!string.IsNullOrWhiteSpace(ToDate) ? $"Tính đến ngày: {ToDate}" : "Toàn bộ thời gian dự án");

            string signer1Title = (!string.IsNullOrEmpty(MaNhom) && tenNhom != "Tất cả CBO / DNXH")
                ? $"{chucDanh} {tenNhom.Replace("\"", "").Trim()}"
                : (!string.IsNullOrEmpty(MaTinh) ? "Đại diện đơn vị / Tỉnh" : "Đại diện dự án");

            string titleLine = "DỰ ÁN DREAMH (CD45) — BÁO CÁO KẾT QUẢ THỰC HIỆN CÁC CHỈ SỐ DỰ ÁN (v2.0)";
            string subtitleLine = $"{kyTitle} ({modeCalc})   |   {dateDesc}   |   Địa bàn: {tenTinh}   |   {xungDanh}: {tenNhom}";

            byte[] bytes = BaoCaoChiSoCD45ExcelBuilder.BuildWorkbook(
                data, breakdowns, titleLine, subtitleLine, signer1Title,
                IncludeSubRows, IncludeMetaCols, PortalOrder, IncludeNA);

            string scopeTag = !string.IsNullOrEmpty(MaNhom) ? $"_{MaTinh}_{MaNhom}" : (!string.IsNullOrEmpty(MaTinh) ? $"_{MaTinh}" : "_TOANQUOC");
            string fileName = $"BaoCao_ChiSo_DREAMH_v2_{MaKy}{scopeTag}_{DateTime.Now:yyyyMMdd}.xlsx";

            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
    }
}
