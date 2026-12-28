using Data.Admin;
using Data.InterfaceDA.Admin;
using DocumentFormat.OpenXml.Drawing.Charts;
using log4net;
using Model.Model;
using Model.ModelExtend;
using Model.ModelExtend.Base;

using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using WebApp.Service;

namespace WebApp.Controllers
{
    public class HomeController : BaseController
    {
        readonly ISysLogDA _sysLogDA;
        readonly IBaoCaoTongHopDA _BaoCaoTongHopDA;
        readonly IDashboardCD45DA _dashboardCD45DA;
        readonly ICityDA _cityDA;
        readonly IBVTL_NHOM_TBHDA _nhomDA;

        public HomeController(
            ISysLogDA sysLogDA, 
            IBaoCaoTongHopDA BaoCaoTongHopDA,
            IDashboardCD45DA dashboardCD45DA,
            ICityDA cityDA,
            IBVTL_NHOM_TBHDA nhomDA)
        {
            _sysLogDA = sysLogDA;
            _BaoCaoTongHopDA = BaoCaoTongHopDA;
            _dashboardCD45DA = dashboardCD45DA;
            _cityDA = cityDA;
            _nhomDA = nhomDA;
        }

        public ActionResult Index()
        {
            try
            {
                string activeCode = ResolveActiveProjectCode(null, legacyUnitTestFallback: "CD45");
                if (!string.IsNullOrWhiteSpace(activeCode) && activeCode != "__NO_ACCESS__")
                {
                    var project = new Data.MultiProject.ProjectManagementRepository().GetProjectByCode(activeCode);
                    if (project != null && string.Equals(project.ProjectType, Model.ModelExtend.MultiProject.ProjectType.GenericRedcap, StringComparison.OrdinalIgnoreCase))
                    {
                        ViewBag.ActiveProjectCode = activeCode;
                        AddLog("Truy cập Dashboard động dự án " + activeCode + ".");
                        return View("GenericDashboard");
                    }
                }
            }
            catch { }

            AddLog("Truy cập trang chủ Dashboard CD45.");
            return View();
        }

        [HttpGet]
        [WebApp.Common.RequireActiveProject(Mode = Model.ModelExtend.MultiProject.ProjectAccessMode.Read)]
        public ActionResult GetGenericDashboard(string maDuAn = null)
        {
            string scoped = ResolveActiveProjectCode(maDuAn, legacyUnitTestFallback: "DEMO_P2");
            if (scoped == "__NO_ACCESS__")
            {
                if (Response != null) { Response.StatusCode = 403; Response.TrySkipIisCustomErrors = true; }
                return Json(new { success = false, errorCode = "PROJECT_ACCESS_DENIED", message = "Bạn không có quyền truy cập dự án này." }, JsonRequestBehavior.AllowGet);
            }

            var svc = new Data.MultiProject.GenericReportService();
            var data = svc.BuildGenericDashboard(scoped, GetCurrentUserSession());
            return Json(new { success = true, data }, JsonRequestBehavior.AllowGet);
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
                    var allOld = _cityDA.GetAll();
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
                    var newCities = _cityDA.GetAllNewCities();
                    var mappings = _cityDA.GetCityMappings();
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
                var nhomsQuery = _nhomDA.GetAll().Where(x => string.Equals(x.maduan, scopedProject, StringComparison.OrdinalIgnoreCase));
                if (!isAdmin)
                {
                    nhomsQuery = nhomsQuery.Where(x => !string.IsNullOrEmpty(x.city_code) && allowedCodes.Contains(x.city_code.Trim()));
                }
                var nhoms = nhomsQuery.OrderBy(x => x.city_code)
                                    .ThenBy(x => x.tennhom_tbh)
                                    .Select(x => new { 
                                        MaNhom = x.manhom_tbh, 
                                        MaNhomMap = x.manhom_tbh_map, 
                                        TenNhom = x.tennhom_tbh, 
                                        CityCode = x.city_code 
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
        public JsonResult GetDashboardCD45Data(string cityCode, string maNhom, string fromDate, string toDate, string nhomTuoiTable1 = null, string cityMode = "NEW34", int? gioiTinhFilter = null, string nhomTuoiFilter = null, int? doiTuongFilter = null, int dimensionMode = 1)
        {
            try
            {
                string scopedCity = ScopeCityCodeFilter(cityCode);
                if (scopedCity == "__NO_ACCESS__")
                {
                    return Json(new { Success = true, Data = (object)null, Error = false, Title = "Lấy dữ liệu thành công." });
                }

                var data = _dashboardCD45DA.GetDashboardData(scopedCity, maNhom, fromDate, toDate, nhomTuoiTable1, cityMode, gioiTinhFilter, nhomTuoiFilter, doiTuongFilter, dimensionMode);
                var jsonResult = Json(new { Success = true, Data = data, Error = false, Title = "Lấy dữ liệu thành công." });
                jsonResult.MaxJsonLength = int.MaxValue;
                return jsonResult;
            }
            catch (Exception ex)
            {
                return Json(new { Success = false, Message = ex.Message, Error = true });
            }
        }

        public ActionResult About()
        {
            ViewBag.Message = "Your application description page.";

            return View();
        }

        [HttpPost]
        public JsonResult GetTanSuatChemsex3ThangTheoDoTuoi(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetTanSuatChemsex3ThangTheoDoTuoi(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
        
        [HttpPost]
        public JsonResult GetTanSuatChemsex3ThangTheoDiemAssist(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetTanSuatChemsex3ThangTheoDiemAssist(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
        
        [HttpPost]
        public JsonResult GetTanSuatChemsex3ThangTheoDiemACE(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetTanSuatChemsex3ThangTheoDiemACE(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
        
        [HttpPost]
        public JsonResult GetSuDungDaChatTrongChemsexTheoDoTuoi(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetSuDungDaChatTrongChemsexTheoDoTuoi(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
         
        [HttpPost]
        public JsonResult GetSuDungDaChatTrongChemsexTheoDoiTuongQHTD(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetSuDungDaChatTrongChemsexTheoDoiTuongQHTD(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
         
        [HttpPost]
        public JsonResult GetSuDungDaChatTrongChemsexTheoQHTDTT(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetSuDungDaChatTrongChemsexTheoQHTDTT(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
         
        [HttpPost]
        public JsonResult GetSuDungDaChatTrongChemsexTheoBanDam(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetSuDungDaChatTrongChemsexTheoBanDam(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
        
        [HttpPost]
        public JsonResult GetSuDungDaChatTrongChemsexTheoDiemAssistMaTuyDa(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetSuDungDaChatTrongChemsexTheoDiemAssistMaTuyDa(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
        
        [HttpPost]
        public JsonResult GetSuDungDaChatTrongChemsexTheoDiemACE(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetSuDungDaChatTrongChemsexTheoDiemACE(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
        
        [HttpPost]
        public JsonResult GetSuDungDaChatTrongChemsexTheoDiemQST(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetSuDungDaChatTrongChemsexTheoDiemQST(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }
        
        [HttpPost]
        public JsonResult GetTanSuatChemsexTrong3ThangTheoDiemQST(string maNhom, string maTinh)
        {
            var lsDashboard = _BaoCaoTongHopDA.GetTanSuatChemsexTrong3ThangTheoDiemQST(maNhom, maTinh);
            return Json(new { data = lsDashboard, Error = false, Title = "Lấy dữ liệu thành công." });
        }

        public ActionResult Contact()
        {
            ViewBag.Message = "Your contact page.";

            return View();
        }
        public ActionResult HomeOther()
        {
            return View();
        }

        [HttpGet]
        public JsonResult GetSystemVersion()
        {
            var info = global::Common.Common.AppVersionHelper.GetVersionInfo();
            return Json(new { Success = true, Data = info }, JsonRequestBehavior.AllowGet);
        }

        private void AddLog(string content)
        {
            _sysLogDA.Add(
                    new BVTL_QT_LOG
                    {
                        ControllerName = "Login",
                        UserName = "",
                        DateLog = DateTime.Now,
                        Content = content
                    }
                    );
        }
    }
}