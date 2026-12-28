using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Mvc;

namespace WebApp.Controllers
{
    public class ErrorPageController : Controller
    {
        // GET: ErrorPage
        public ActionResult Index()
        {
            return View();
        }
        public ActionResult Error404()
        {
            return View();
        }
        public ActionResult AccessDenied()
        {
            Response.StatusCode = 403;
            return View("~/Views/ErrorPage/Error404.cshtml");
        }
        public ActionResult Forbidden(string errorCode = null)
        {
            if (Response != null)
            {
                Response.StatusCode = 403;
                Response.TrySkipIisCustomErrors = true;
            }
            ViewBag.ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? "PROJECT_ACCESS_DENIED" : errorCode.Trim();
            if (string.Equals(ViewBag.ErrorCode, "PROJECT_EXPIRED_READONLY", StringComparison.OrdinalIgnoreCase))
            {
                ViewBag.Title = "Dự án ở chế độ chỉ đọc";
                ViewBag.Message = "Dự án này đã hết hạn hoặc đang trong thời gian ân hạn. Theo chế độ Mode A, bạn vẫn có thể xem chỉ đọc và tải báo cáo khóa sổ, nhưng mọi thao tác ghi hoặc đồng bộ dữ liệu đã bị khóa.";
            }
            else if (string.Equals(ViewBag.ErrorCode, "UNIT_SCOPE_EMPTY", StringComparison.OrdinalIgnoreCase))
            {
                ViewBag.Title = "Chưa được gán đơn vị phù hợp";
                ViewBag.Message = "Tài khoản của bạn chưa có đơn vị nào được ánh xạ trong phạm vi tỉnh/đơn vị được cấp cho dự án này. Vui lòng liên hệ quản trị viên để cấu hình ánh xạ đơn vị trong Quản trị Đa dự án.";
            }
            else if (string.Equals(ViewBag.ErrorCode, "UNIT_SCOPE_ALL_REQUIRED", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(ViewBag.ErrorCode, "SNAPSHOT_SCOPE_ALL_REQUIRED", StringComparison.OrdinalIgnoreCase))
            {
                ViewBag.Title = "Phạm vi đơn vị chưa được hỗ trợ";
                ViewBag.Message = "Tài khoản có phạm vi đơn vị giới hạn (Custom/Inherit) tạm chưa được truy cập dữ liệu toàn dự án ở phiên bản v2.0. Vui lòng liên hệ quản trị viên cấp phạm vi toàn dự án (All) hoặc chờ bản v2.1.";
            }
            else
            {
                ViewBag.Title = "Không có quyền truy cập dự án";
                ViewBag.Message = "Tài khoản của bạn chưa được phân quyền truy cập dự án này hoặc dự án đang tạm ngưng hoạt động. Vui lòng liên hệ quản trị viên.";
            }
            return View();
        }
        public ActionResult Error500()
        {
            return View();
        }
    }
}
