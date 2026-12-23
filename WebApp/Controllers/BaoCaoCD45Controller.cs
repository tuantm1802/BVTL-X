using ClosedXML.Excel;
using Common;
using Common.Common;
using Data.InterfaceDA;
using Data.InterfaceDA.Admin;
using Model.Model;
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
    public class BaoCaoCD45Controller : BaseController
    {
        readonly ICityDA _CityDA;
        readonly IBVTL_NHOM_TBHDA _BVTL_NHOM_TBHDA;
        readonly IBaoCaoCD45DA _BaoCaoCD45DA;
        readonly IDuAnDA _DuAnDA;

        public BaoCaoCD45Controller(
            ICityDA cityDA,
            IBVTL_NHOM_TBHDA bvtlNhomTbhDA,
            IBaoCaoCD45DA baoCaoCD45DA,
            IDuAnDA duAnDA)
        {
            _CityDA = cityDA;
            _BVTL_NHOM_TBHDA = bvtlNhomTbhDA;
            _BaoCaoCD45DA = baoCaoCD45DA;
            _DuAnDA = duAnDA;
        }

        [HasCredential(ControllerName = "BaoCaoCD45")]
        public ActionResult Index()
        {
            var user = Session["USER_SESSION"] as UserLogin;
            if (user == null) return Redirect("/Login/Index");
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
                                   .Select(x => new { 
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
                                      .Select(x => new { 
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
                var nhoms = nhomsQuery.ToList();

                return Json(new { Success = true, Cities = cities, Nhoms = nhoms, IsAdmin = isAdmin });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = ex.Message });
            }
        }

        [HttpPost]
        public JsonResult SearchBaoCao(string FromDate, string ToDate, string MaTinh, string MaNhom, string LoaiBaoCao, int displayMode = 1)
        {
            try
            {
                if (!ValidateDateRange(FromDate, ToDate, out var dateError))
                {
                    return Json(new { Success = false, Message = dateError });
                }

                string scopedCity = ScopeCityCodeFilter(MaTinh);
                if (scopedCity == "__NO_ACCESS__")
                {
                    return Json(new { Success = true, Data = new List<BaoCaoCD45Model>(), Warning = (string)null });
                }

                // Khi LoaiBaoCao = "TuyChon" hoặc rỗng → truyền null để hiển thị tất cả chỉ tiêu
                string loaiFilter = (LoaiBaoCao == "TuyChon" || string.IsNullOrEmpty(LoaiBaoCao)) ? null : LoaiBaoCao;
                var data = _BaoCaoCD45DA.GetBaoCao(FromDate, ToDate, scopedCity, MaNhom, null, loaiFilter);

                // VR-01: Kiểm toán cấu trúc số học theo displayMode (1: Quần thể, 2: Giới tính, 3: Tuổi)
                ReportValidatorHelper.ValidateReportArithmetic(data, out string arithmeticWarning, displayMode);

                var jsonResult = Json(new { Success = true, Data = data, Warning = arithmeticWarning });
                jsonResult.MaxJsonLength = int.MaxValue;
                return jsonResult;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
                return Json(new { Success = false, Message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpPost]
        public JsonResult GetDrillDownData(string ChiTieuCode, string FromDate, string ToDate, string MaTinh, string MaNhom, int? DoiTuong)
        {
            try
            {
                if (!ValidateDateRange(FromDate, ToDate, out var dateError))
                {
                    return Json(new { Success = false, Message = dateError });
                }

                string scopedCity = ScopeCityCodeFilter(MaTinh);
                if (scopedCity == "__NO_ACCESS__")
                {
                    return Json(new { Success = true, Data = new List<object>(), Total = 0 });
                }

                var list = _BaoCaoCD45DA.GetDrillDown(ChiTieuCode, FromDate, ToDate, scopedCity, MaNhom, null, DoiTuong);
                var jsonResult = Json(new { Success = true, Data = list, Total = list.Count });
                jsonResult.MaxJsonLength = int.MaxValue;
                return jsonResult;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
                return Json(new { Success = false, Message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [AcceptVerbs(HttpVerbs.Get | HttpVerbs.Post)]
        public ActionResult ExportExcel(string FromDate, string ToDate, string MaTinh, string MaNhom, string LoaiBaoCao, int displayMode = 1)
        {
            if (!ValidateDateRange(FromDate, ToDate, out var dateError))
            {
                return Content("<script>alert('" + dateError.Replace("'", "\\'") + "'); window.history.back();</script>", "text/html; charset=utf-8");
            }

            string scopedCity = ScopeCityCodeFilter(MaTinh);
            if (scopedCity == "__NO_ACCESS__")
            {
                return Content("<script>alert('Bạn không có quyền truy cập dữ liệu địa bàn này!'); window.history.back();</script>", "text/html; charset=utf-8");
            }

            // Khi LoaiBaoCao = "TuyChon" hoặc rỗng → hiển thị tất cả chỉ tiêu
            string loaiFilter = (LoaiBaoCao == "TuyChon" || string.IsNullOrEmpty(LoaiBaoCao)) ? null : LoaiBaoCao;
            var data = _BaoCaoCD45DA.GetBaoCao(FromDate, ToDate, scopedCity, MaNhom, null, loaiFilter);

            // VR-01 [BLOCKING]: Chặn xuất báo cáo nếu có bất kỳ dòng nào vi phạm Tổng = các cột thành phần
            if (!ReportValidatorHelper.ValidateReportArithmetic(data, out var arithmeticError, displayMode))
            {
                return Content("<script>alert('" + arithmeticError.Replace("'", "\\'") + "'); window.history.back();</script>", "text/html; charset=utf-8");
            }

            // Nhãn và tiêu đề kỳ báo cáo
            string kyLabel = loaiFilter == null ? "TuyChon" :
                             loaiFilter == "Thang" ? "Thang" :
                             loaiFilter == "Quy" ? "Quy" :
                             loaiFilter == "6T" ? "6Thang" : "Nam12T";
            string kyTitle = loaiFilter == null ? "Tùy chọn ngày" :
                             loaiFilter == "Thang" ? "Báo cáo Tháng" :
                             loaiFilter == "Quy" ? "Báo cáo Quý" :
                             loaiFilter == "6T" ? "Báo cáo 6 Tháng" : "Báo cáo Năm (12T)";

            string modeTitle = displayMode == 2 ? " (THEO GIỚI TÍNH)" :
                               displayMode == 3 ? " (THEO NHÓM TUỔI)" : "";

            string tenTinh = "Toàn quốc";
            if (!string.IsNullOrEmpty(MaTinh))
            {
                var city = _CityDA.GetAll()?.FirstOrDefault(x => string.Equals(x.Code, MaTinh, StringComparison.OrdinalIgnoreCase));
                tenTinh = city != null ? city.Name : MaTinh;
            }

            string tenNhom = "Tất cả nhóm";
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
                if (string.IsNullOrEmpty(MaTinh) && nhom != null && !string.IsNullOrEmpty(nhom.city_code))
                {
                    MaTinh = nhom.city_code;
                    var city = _CityDA.GetAll()?.FirstOrDefault(x => string.Equals(x.Code, MaTinh, StringComparison.OrdinalIgnoreCase));
                    tenTinh = city != null ? city.Name : MaTinh;
                }
            }

            int numCols = (displayMode == 2 || displayMode == 3) ? 6 : 8;

            using (var workbook = new XLWorkbook())
            {
                var ws = workbook.Worksheets.Add("BaoCao");
                ws.Cell(1, 1).Value = "BÁO CÁO KẾT QUẢ HOẠT ĐỘNG (DỰ ÁN CD45 - DREAMH)" + modeTitle;
                ws.Cell(1, 1).Style.Font.Bold = true;
                ws.Cell(1, 1).Style.Font.FontSize = 14;
                ws.Range(1, 1, 1, numCols).Row(1).Merge();

                ws.Cell(2, 1).Value = ExcelTuVanHelper.FormatReportMonth(ToDate, FromDate);
                ws.Cell(2, 1).Style.Font.Bold = true;
                ws.Cell(2, 1).Style.Font.FontSize = 12;
                ws.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Range(2, 1, 2, numCols).Row(1).Merge();

                ws.Cell(3, 1).Value = $"Kỳ báo cáo: {kyTitle}   |   Từ ngày: {FromDate} đến ngày: {ToDate}   |   Tỉnh/Thành: {tenTinh}   |   {xungDanh}: {tenNhom}";
                ws.Cell(3, 1).Style.Font.Italic = true;
                ws.Range(3, 1, 3, numCols).Row(1).Merge();

                ws.Cell(5, 1).Value = "STT";
                ws.Cell(5, 2).Value = "Thông tin báo cáo";
                ws.Cell(5, 3).Value = "Tổng";

                if (displayMode == 2)
                {
                    ws.Cell(5, 4).Value = "Nam";
                    ws.Cell(5, 5).Value = "Nữ";
                    ws.Cell(5, 6).Value = "Khác";
                }
                else if (displayMode == 3)
                {
                    ws.Cell(5, 4).Value = "18-25";
                    ws.Cell(5, 5).Value = "26-35";
                    ws.Cell(5, 6).Value = ">=36";
                }
                else
                {
                    ws.Cell(5, 4).Value = "PUD";
                    ws.Cell(5, 5).Value = "PLHIV";
                    ws.Cell(5, 6).Value = "TG";
                    ws.Cell(5, 7).Value = "SW";
                    ws.Cell(5, 8).Value = "MSM";
                }

                var headerRange = ws.Range(5, 1, 5, numCols);
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Fill.BackgroundColor = XLColor.LightGray;

                Action<IXLCell, int?> setVal = (c, val) =>
                {
                    if (val.HasValue && val.Value > 0)
                    {
                        c.Value = val.Value;
                        c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    }
                    else
                    {
                        c.Value = "-";
                        c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }
                };

                int row = 6;
                foreach (var item in data)
                {
                    ws.Cell(row, 1).Value = item.STT;
                    ws.Cell(row, 2).Value = item.ChiTieu;

                    if (item.IsBold)
                    {
                        for (int c = 3; c <= numCols; c++) ws.Cell(row, c).Value = "";
                        ws.Range(row, 1, row, numCols).Style.Font.Bold = true;
                        ws.Range(row, 1, row, numCols).Style.Fill.BackgroundColor = XLColor.Yellow;
                    }
                    else
                    {
                        setVal(ws.Cell(row, 3), item.Tong);
                        if (displayMode == 2)
                        {
                            setVal(ws.Cell(row, 4), item.Nam);
                            setVal(ws.Cell(row, 5), item.Nu);
                            setVal(ws.Cell(row, 6), item.Khac);
                        }
                        else if (displayMode == 3)
                        {
                            setVal(ws.Cell(row, 4), item.Tuoi_18_25);
                            setVal(ws.Cell(row, 5), item.Tuoi_26_35);
                            setVal(ws.Cell(row, 6), item.Tuoi_Tren35);
                        }
                        else
                        {
                            setVal(ws.Cell(row, 4), item.PUD);
                            setVal(ws.Cell(row, 5), item.PLHIV);
                            setVal(ws.Cell(row, 6), item.TG);
                            setVal(ws.Cell(row, 7), item.SW);
                            setVal(ws.Cell(row, 8), item.MSM);
                        }
                    }
                    row++;
                }

                var dataTableRange = ws.Range(5, 1, Math.Max(row - 1, 6), numCols);
                dataTableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                dataTableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

                // Signature Footer
                row += 2;
                int signTitleRow = row;
                int signNoteRow = row + 1;

                string signer1Title;
                if (!string.IsNullOrEmpty(MaNhom) && tenNhom != "Tất cả nhóm" && !tenNhom.StartsWith("Toàn tỉnh"))
                {
                    string cleanTen = (tenNhom ?? "").Replace("\"", "").Trim();
                    signer1Title = $"{chucDanh ?? "Trưởng nhóm"} {cleanTen}".Trim();
                }
                else if (!string.IsNullOrEmpty(MaTinh) && tenTinh != "Toàn quốc")
                {
                    signer1Title = !string.IsNullOrWhiteSpace(chucDanh) && chucDanh != "Trưởng nhóm" ? chucDanh : "Đại diện đơn vị";
                }
                else
                {
                    signer1Title = !string.IsNullOrWhiteSpace(chucDanh) && chucDanh != "Trưởng nhóm" ? chucDanh : "Đại diện dự án";
                }

                if (displayMode == 2 || displayMode == 3)
                {
                    ws.Range(signTitleRow, 1, signTitleRow, 2).Merge();
                    ws.Cell(signTitleRow, 1).Value = signer1Title;
                    ws.Cell(signTitleRow, 1).Style.Font.Bold = true;
                    ws.Cell(signTitleRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(signNoteRow, 1, signNoteRow, 2).Merge();
                    ws.Cell(signNoteRow, 1).Value = "(Ký, ghi rõ họ tên)";
                    ws.Cell(signNoteRow, 1).Style.Font.Italic = true;
                    ws.Cell(signNoteRow, 1).Style.Font.FontSize = 9;
                    ws.Cell(signNoteRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    ws.Range(signTitleRow, 3, signTitleRow, 4).Merge();
                    ws.Cell(signTitleRow, 3).Value = "Cán bộ dự án";
                    ws.Cell(signTitleRow, 3).Style.Font.Bold = true;
                    ws.Cell(signTitleRow, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(signNoteRow, 3, signNoteRow, 4).Merge();
                    ws.Cell(signNoteRow, 3).Value = "(Ký, ghi rõ họ tên)";
                    ws.Cell(signNoteRow, 3).Style.Font.Italic = true;
                    ws.Cell(signNoteRow, 3).Style.Font.FontSize = 9;
                    ws.Cell(signNoteRow, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    ws.Range(signTitleRow, 5, signTitleRow, 6).Merge();
                    ws.Cell(signTitleRow, 5).Value = "MnE";
                    ws.Cell(signTitleRow, 5).Style.Font.Bold = true;
                    ws.Cell(signTitleRow, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(signNoteRow, 5, signNoteRow, 6).Merge();
                    ws.Cell(signNoteRow, 5).Value = "(Ký, ghi rõ họ tên)";
                    ws.Cell(signNoteRow, 5).Style.Font.Italic = true;
                    ws.Cell(signNoteRow, 5).Style.Font.FontSize = 9;
                    ws.Cell(signNoteRow, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                }
                else
                {
                    ws.Range(signTitleRow, 1, signTitleRow, 2).Merge();
                    ws.Cell(signTitleRow, 1).Value = signer1Title;
                    ws.Cell(signTitleRow, 1).Style.Font.Bold = true;
                    ws.Cell(signTitleRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(signNoteRow, 1, signNoteRow, 2).Merge();
                    ws.Cell(signNoteRow, 1).Value = "(Ký, ghi rõ họ tên)";
                    ws.Cell(signNoteRow, 1).Style.Font.Italic = true;
                    ws.Cell(signNoteRow, 1).Style.Font.FontSize = 9;
                    ws.Cell(signNoteRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    ws.Range(signTitleRow, 3, signTitleRow, 5).Merge();
                    ws.Cell(signTitleRow, 3).Value = "Cán bộ dự án";
                    ws.Cell(signTitleRow, 3).Style.Font.Bold = true;
                    ws.Cell(signTitleRow, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(signNoteRow, 3, signNoteRow, 5).Merge();
                    ws.Cell(signNoteRow, 3).Value = "(Ký, ghi rõ họ tên)";
                    ws.Cell(signNoteRow, 3).Style.Font.Italic = true;
                    ws.Cell(signNoteRow, 3).Style.Font.FontSize = 9;
                    ws.Cell(signNoteRow, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    ws.Range(signTitleRow, 6, signTitleRow, 8).Merge();
                    ws.Cell(signTitleRow, 6).Value = "MnE";
                    ws.Cell(signTitleRow, 6).Style.Font.Bold = true;
                    ws.Cell(signTitleRow, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(signNoteRow, 6, signNoteRow, 8).Merge();
                    ws.Cell(signNoteRow, 6).Value = "(Ký, ghi rõ họ tên)";
                    ws.Cell(signNoteRow, 6).Style.Font.Italic = true;
                    ws.Cell(signNoteRow, 6).Style.Font.FontSize = 9;
                    ws.Cell(signNoteRow, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                }

                // Thiết lập độ rộng cột (Column Widths)
                ws.Column(1).Width = 5.5;  // Cột # (STT)
                ws.Column(2).Width = 44.0; // Cột Thông tin báo cáo
                ws.Column(2).Style.Alignment.WrapText = true;

                // Các cột số liệu
                for (int c = 3; c <= numCols; c++)
                {
                    ws.Column(c).Width = (displayMode == 2 || displayMode == 3) ? 12.0 : 10.0;
                }

                // Cấu hình trang in chuẩn A4 dọc vừa vặn trong 1 trang ngang
                ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
                ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
                ws.PageSetup.FitToPages(1, 0);
                ws.PageSetup.Margins.Left = 0.4;
                ws.PageSetup.Margins.Right = 0.4;
                ws.PageSetup.Margins.Top = 0.6;
                ws.PageSetup.Margins.Bottom = 0.6;

                string scopeTag = !string.IsNullOrEmpty(MaNhom) ? $"_{MaTinh}_{MaNhom}" : (!string.IsNullOrEmpty(MaTinh) ? $"_{MaTinh}" : "_TOANQUOC");
                string fileName = $"BaoCao_CD45_{kyLabel}{scopeTag}_{DateTime.Now:yyyyMMdd}.xlsx";

                using (MemoryStream stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
                }
            }
        }

        // ========== QUẢN TRỊ CẤU HÌNH CHỈ TIÊU ==========

        [HasCredential(ControllerName = "BaoCaoCD45")]
        public ActionResult CauHinhChiTieu()
        {
            var user = Session["USER_SESSION"] as UserLogin;
            if (user == null) return Redirect("/Login/Index");
            return View();
        }

        [HttpPost]
        public JsonResult GetCauHinhChiTieu()
        {
            try
            {
                var data = _BaoCaoCD45DA.GetCauHinhChiTieu();
                return Json(new { Success = true, Data = data });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi tải cấu hình: " + ex.Message });
            }
        }

        [HttpPost]
        public JsonResult SaveCauHinhChiTieu(List<CD45_BcTieuCauHinhModel> items)
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                string updatedBy = user?.UserName ?? "System";
                bool ok = _BaoCaoCD45DA.SaveCauHinhChiTieu(items, updatedBy);
                return Json(new { Success = ok, Message = ok ? "Lưu cấu hình thành công!" : "Không có dữ liệu để lưu." });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi lưu cấu hình: " + ex.Message });
            }
        }

        [HttpPost]
        public JsonResult ResetCauHinhMacDinh()
        {
            try
            {
                var user = Session["USER_SESSION"] as UserLogin;
                string updatedBy = user?.UserName ?? "System";
                bool ok = _BaoCaoCD45DA.ResetCauHinhMacDinh(updatedBy);
                var data = _BaoCaoCD45DA.GetCauHinhChiTieu();
                return Json(new { Success = ok, Message = "Đã khôi phục cấu hình mặc định thành công!", Data = data });
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = "Lỗi khôi phục cấu hình mặc định: " + ex.Message });
            }
        }
    }
}
