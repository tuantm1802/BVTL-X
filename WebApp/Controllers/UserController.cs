using ClosedXML.Excel;
using Common;
using Data.Admin;
using Model.Model;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using Common.Common;
using Data.InterfaceDA.Admin;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Model.ModelExtend.MultiProject;
using System.Net.Mail;
using System.Net;

namespace WebApp.Controllers
{
    public class UserController : BaseController
    {
        readonly IUserDA _userDA;
        readonly ICityDA _CityDA;
        readonly IDuAnDA _DuAnDA;
        readonly IBVTL_NHOM_TBHDA _BVTL_NHOM_TBHDA;
        readonly IRoleDA _RoleDA;
        readonly ISysLogDA _sysLogDA;
        readonly ISysParameterDA _sysParameterDA;
        readonly IUserProjectAssignmentDA _userProjectAssignmentDA;
        BaseController _helperController = new BaseController();

        public UserController(
            IUserDA userDA = null,
            ICityDA cityDA = null,
            IDuAnDA duAnDA = null,
            IBVTL_NHOM_TBHDA bvtlNhomTbhDA = null,
            IRoleDA roleDA = null,
            ISysLogDA sysLogDA = null,
            ISysParameterDA sysParameterDA = null,
            IUserProjectAssignmentDA userProjectAssignmentDA = null)
        {
            _userDA = userDA ?? new UserDA();
            _CityDA = cityDA ?? new CityDA();
            _DuAnDA = duAnDA ?? new DuAnDA();
            _BVTL_NHOM_TBHDA = bvtlNhomTbhDA ?? new BVTL_NHOM_TBHDA();
            _RoleDA = roleDA ?? new RoleDA();
            _sysLogDA = sysLogDA ?? new SysLogDA();
            _sysParameterDA = sysParameterDA ?? new SysParameterDA();
            _userProjectAssignmentDA = userProjectAssignmentDA ?? new UserProjectAssignmentDA();
        }
        // GET: User
        [HasCredential(ControllerName = "User")]
        public ActionResult Index()
        {
            return View();
        }
        public ActionResult GetProfile(int Id)
        {
            var currentUser = GetCurrentUserSession();
            if (!IsCurrentUserAdmin() && (currentUser == null || currentUser.UserID != Id))
            {
                return Redirect("/ErrorPage/Error404");
            }

            var model = _userDA.GetItemById(Id);
            if (model == null) return Redirect("/ErrorPage/Error404");

            if (!string.IsNullOrEmpty(model.Avartar))
                model.Avartar = GetBase64Avatar(model.Avartar);

            AddLog("Lấy dữ liệu chi tiết bảng Người dùng( ID: " + Id + ") thành công.");
            return View(model);
        }

        public ActionResult ChangePassword(int Id)
        {
            var currentUser = GetCurrentUserSession();
            if (!IsCurrentUserAdmin() && (currentUser == null || currentUser.UserID != Id))
            {
                return Redirect("/ErrorPage/Error404");
            }
            return View();
        }

        public ActionResult _Add()
        {
            return PartialView("_add");
        }
        public ActionResult _Edit()
        {
            return PartialView("_edit");
        }

        public ActionResult _ResetPassword()
        {
            return PartialView("_resetPassword");
        }

        public ActionResult _View()
        {
            return PartialView("_view");
        }
        [HttpPost]
        public ActionResult GetListUser(ModelSearch modelSearch)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            ObjectMessage obj = new ObjectMessage
            {
                Error = false
            };
            try
            {
                int totalItems = 0;
                var data = _userDA.GetAllByPage(modelSearch);
                if (data != null && data.Count > 0)
                    totalItems = data.FirstOrDefault().TotalRow;

                int systemTotalUsers = 0;
                int systemActiveUsers = 0;
                int systemInactiveUsers = 0;
                int systemDeletedUsers = 0;
                using (var dbContext = new BVTL_REPORTINGEntities())
                {
                    var baseQuery = dbContext.BVTL_QT_NGUOI_DUNG.Where(x => (x.IsAdmin == null || x.IsAdmin == false) && (x.IsActive == null || x.IsActive == true));
                    systemTotalUsers = baseQuery.Count();
                    systemActiveUsers = baseQuery.Count(x => x.Status == true);
                    systemInactiveUsers = systemTotalUsers - systemActiveUsers;
                    systemDeletedUsers = dbContext.BVTL_QT_NGUOI_DUNG.Count(x => (x.IsAdmin == null || x.IsAdmin == false) && x.IsActive == false);
                }

                AddLog("Lấy dữ liệu theo trang bảng Người dùng( keyword: " + modelSearch.KeyWord + ", page: " + modelSearch.currentPage + ") thành công.");

                return Json(new { 
                    data = data, 
                    totalItems = totalItems, 
                    systemTotalUsers = systemTotalUsers,
                    systemActiveUsers = systemActiveUsers,
                    systemInactiveUsers = systemInactiveUsers,
                    systemDeletedUsers = systemDeletedUsers,
                    Error = false, 
                    Title = "Lấy dữ liệu thành công." 
                });
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message.ToString();
                AddLog("Lấy dữ liệu theo trang bảng Người dùng( keyword: " + modelSearch.KeyWord + ", page: " + modelSearch.currentPage + ") lỗi: " + ex.Message);
                return Json(obj);
            }
        }


        [HttpPost]
        public ActionResult GetDanhMuc()
        {
            ObjectMessage obj = new ObjectMessage
            {
                Error = false
            };
            try
            {
                // danh sách nhóm quyền
                var dataRole = _RoleDA.GetAll().Select(x => new
                {
                    x.ID,
                    x.Name
                })
                .OrderBy(x => x.Name).ToList();

                // danh sách nhóm thu thập dữ liệu
                var dataTestGroup = _BVTL_NHOM_TBHDA.GetAll().Select(x => new
                {
                    Id = x.manhom_tbh,
                    Name = x.tennhom_tbh,
                    CityCode = x.city_code
                })
                .OrderBy(x => x.Name).ToList();

                dataTestGroup.Add(new
                {
                    Id = "ALL",
                    Name = "Tất cả",
                    CityCode = ""
                });

                // Lấy danh sách tỉnh
                var citys = _CityDA.GetAll().Select(x => new { Code = x.Code, Name = x.Name }).ToList();

                // Lấy danh sách du an (Chỉ active CD45, disable các dự án khác, bỏ ALL)
                var duAns = _DuAnDA.GetAll()
                    .Select(x => new
                    {
                        Code = x.maduan,
                        Name = x.tenduan + (x.IsActive == false ? " (Đã dừng)" : ""),
                        Disabled = (x.IsActive == false),
                        IsActive = (x.IsActive != false)
                    })
                    .OrderByDescending(x => x.IsActive)
                    .ThenBy(x => x.Code)
                    .ToList();

                int systemTotalUsers = 0;
                int systemActiveUsers = 0;
                int systemInactiveUsers = 0;
                int systemDeletedUsers = 0;
                using (var dbContext = new BVTL_REPORTINGEntities())
                {
                    var baseQuery = dbContext.BVTL_QT_NGUOI_DUNG.Where(x => (x.IsAdmin == null || x.IsAdmin == false) && (x.IsActive == null || x.IsActive == true));
                    systemTotalUsers = baseQuery.Count();
                    systemActiveUsers = baseQuery.Count(x => x.Status == true);
                    systemInactiveUsers = systemTotalUsers - systemActiveUsers;
                    systemDeletedUsers = dbContext.BVTL_QT_NGUOI_DUNG.Count(x => (x.IsAdmin == null || x.IsAdmin == false) && x.IsActive == false);
                }

                return Json(new
                {
                    DataRoles = dataRole,
                    DataTestGroup = dataTestGroup,
                    Citys = citys,
                    DuAns = duAns,
                    systemTotalUsers = systemTotalUsers,
                    systemActiveUsers = systemActiveUsers,
                    systemInactiveUsers = systemInactiveUsers,
                    systemDeletedUsers = systemDeletedUsers,
                    Error = false,
                    Title = "Lấy dữ liệu thành công."
                });
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message.ToString();
                return Json(obj);
            }
        }

        [HttpPost]
        public JsonResult GetItemByID(int Id)
        {
            var currentUser = GetCurrentUserSession();
            if (!CanManageUsers() && (currentUser == null || currentUser.UserID != Id))
                return AccessDeniedJson();

            try
            {
                var data = _userDA.GetItemById(Id);
                if (data == null)
                    return Json(new { Error = true, Title = "Không tìm thấy người dùng." }, JsonRequestBehavior.AllowGet);

                var dataTestGroup = _BVTL_NHOM_TBHDA.GetAll().Select(x => new
                {
                    Id = x.manhom_tbh,
                    Name = x.tennhom_tbh
                })
               .OrderBy(x => x.Name).ToList();

                // Lấy danh sách id nhóm thu thập dữ liệu
                var testGroupIds = data.TestGroups != null ? data.TestGroups.Select(x => x.manhom_tbh).ToList() : new List<string>();

                if (dataTestGroup.Count > 0 && dataTestGroup.Count == testGroupIds.Count)
                    testGroupIds = new List<string>() { "ALL" };

                var maDuAns = ResolveUserProjectCodes(Id, data.MaDuAn);

                var cityCodes = new List<string>();
                if (!string.IsNullOrEmpty(data.CityCodes))
                    cityCodes = data.CityCodes.Split(',').ToList();

                AddLog("Lấy dữ liệu theo ID bảng Người dùng( ID: " + Id + ") thành công.");
                //return Json(new { Error = false, Title = "Lấy dữ liệu thành công.", data = data, TestGroupId = testGroupIds, CityCodes = cityCodes, MaDuAns = maDuAns });
                return Json(new { Error = false, Title = "Lấy dữ liệu thành công.", data = data, TestGroupId = testGroupIds, CityCodes = cityCodes, MaDuAns = maDuAns }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                AddLog("Lấy dữ liệu theo ID bảng Người dùng( ID: " + Id + ") lỗi: " + ex.Message);
                return Json(new { Error = true, Title = ex.Message });
            }
        }

        [HttpPost]
        public object GetViewByID(int Id)
        {
            var currentUser = GetCurrentUserSession();
            if (!CanManageUsers() && (currentUser == null || currentUser.UserID != Id))
                return AccessDeniedJson();

            try
            {
                var data = _userDA.GetItemById(Id);

                AddLog("Lấy dữ liệu theo ID bảng Người dùng( ID: " + Id + ") thành công.");
                return Json(new { Error = false, Title = "Lấy dữ liệu thành công.", data = data });
            }
            catch (Exception ex)
            {
                AddLog("Lấy dữ liệu theo ID bảng Người dùng( ID: " + Id + ") lỗi: " + ex.Message);
                return Json(new { Error = true, Title = ex.Message });
            }
        }


        [HttpPost]
        public ActionResult ConvertPathImageToBase64(string path)
        {
            try
            {
                var pathRoot = Server.MapPath("~/FileUpload");

                var arrayPath = path.IndexOf("FileUpload");
                string pathGet = path.Substring(0, arrayPath) + "FileUpload";
                string patttt = path.Replace(pathGet, pathRoot);

                string base64String = "";
                try
                {
                    if (!string.IsNullOrEmpty(patttt))
                    {
                        using (Image image = Image.FromFile(patttt))
                        {
                            using (MemoryStream m = new MemoryStream())
                            {
                                image.Save(m, image.RawFormat);
                                byte[] imageBytes = m.ToArray();

                                // Convert byte[] to Base64 String
                                base64String = Convert.ToBase64String(imageBytes);
                            }
                        }
                    }
                }
                catch (Exception)
                {
                }
                var result = Json(new { data = base64String }, JsonRequestBehavior.AllowGet);
                result.MaxJsonLength = int.MaxValue;
                return result;
            }
            catch (Exception)
            {
                return Json(new { data = "" }, JsonRequestBehavior.AllowGet);
            }
        }

        public string GetBase64Avatar(string path)
        {
            string base64String = "";
            var pathRoot = Server.MapPath("~/FileUpload");

            var arrayPath = path.IndexOf("FileUpload");
            if (arrayPath >= 0)
            {
                string pathGet = path.Substring(0, arrayPath) + "FileUpload";
                string patttt = path.Replace(pathGet, pathRoot);
                try
                {
                    if (!string.IsNullOrEmpty(path))
                    {
                        using (Image image = Image.FromFile(path))
                        {
                            using (MemoryStream m = new MemoryStream())
                            {
                                image.Save(m, image.RawFormat);
                                byte[] imageBytes = m.ToArray();

                                // Convert byte[] to Base64 String
                                base64String = "data:image/jpeg;base64," + Convert.ToBase64String(imageBytes);
                            }
                        }
                    }
                }
                catch (Exception)
                {
                }
            }
            else
            {
                base64String = path;
            }

            return base64String;
        }

        [HttpPost]
        public object Add(BVTL_QT_NGUOI_DUNG user, string fileName, List<string> testGroupMa, List<string> cityCodes)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            ObjectMessage obj = new ObjectMessage();
            obj.Error = false;
            try
            {
                if (user == null || string.IsNullOrWhiteSpace(user.Name))
                {
                    obj.Error = true;
                    obj.Title = "Vui lòng nhập Họ và tên.";
                    return Json(obj);
                }

                if (string.IsNullOrWhiteSpace(user.UserName))
                {
                    obj.Error = true;
                    obj.Title = "Vui lòng nhập Tên đăng nhập.";
                    return Json(obj);
                }

                var checkTrungUser = _userDA.GetItemByUserName(user.UserName);
                if (checkTrungUser == null || checkTrungUser.ID == 0)
                {
                    if (!string.IsNullOrEmpty(user.Avartar))
                    {
                        var pathPhoto = CoppyPhoto(user.Avartar, fileName, user.UserName, user.Name);
                        user.Avartar = pathPhoto;
                    }
                    user.Status = true;
                    var userLogin = Session["USER_SESSION"] as UserLogin;
                    user.CreatedBy = userLogin.UserID.ToString();
                    user.CreatedDate = DateTime.Now;
                    if (testGroupMa == null)
                        testGroupMa = new List<string>();
                    else
                    {
                        if (testGroupMa.Contains("ALL"))
                        {
                            // danh sách nhóm thu thập dữ liệu
                            var dataTestGroup = _BVTL_NHOM_TBHDA.GetAll().Select(x => new
                            {
                                Id = x.manhom_tbh,
                                Name = x.tennhom_tbh
                            })
                            .OrderBy(x => x.Name).ToList();
                            testGroupMa = dataTestGroup.Select(x => x.Id).ToList();
                        }
                    }

                    if (string.IsNullOrWhiteSpace(user.MaDuAn) || user.MaDuAn.Trim().Equals("ALL", StringComparison.OrdinalIgnoreCase))
                    {
                        user.MaDuAn = ResolveDefaultActiveProjectsCsv();
                    }

                    // Thu thập danh sách tỉnh quản lý: từ form + tự động bổ sung từ nhóm CBO được gán (nếu có)
                    var finalCityCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (cityCodes != null && cityCodes.Count > 0)
                    {
                        foreach (var c in cityCodes)
                        {
                            if (!string.IsNullOrWhiteSpace(c))
                                finalCityCodes.Add(c.Trim());
                        }
                    }
                    if (testGroupMa != null && testGroupMa.Count > 0)
                    {
                        var allGroups = _BVTL_NHOM_TBHDA.GetAll();
                        var matchedGroups = allGroups.Where(x => testGroupMa.Contains(x.manhom_tbh)).ToList();
                        foreach (var g in matchedGroups)
                        {
                            if (!string.IsNullOrWhiteSpace(g.city_code))
                                finalCityCodes.Add(g.city_code.Trim());
                        }
                    }

                    if (finalCityCodes.Count > 0)
                        user.CityCodes = string.Join(",", finalCityCodes);
                    else
                        user.CityCodes = null;

                    obj = _userDA.Add(user, testGroupMa);
                    if (obj.Error)
                    {
                        if (!string.IsNullOrEmpty(user.Avartar))
                            DeleteAvatar(user.Avartar, user.UserName, user.Name);
                        AddLog("Thêm mới dữ liệu bảng Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") lỗi: " + obj.Title);
                    }
                    //else
                    AddLog("Thêm mới dữ liệu bảng Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") thành công.");
                }
                else
                {
                    obj.Error = true;
                    obj.Title = "Trùng tên đăng nhập.";
                    AddLog("Thêm mới dữ liệu bảng Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") lỗi: Trùng tên đăng nhập.");
                }
                return Json(obj);
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message.ToString();
                AddLog("Thêm mới dữ liệu bảng Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") lỗi: " + ex.Message);
                return Json(obj);
            }
        }

        /// <summary>
        /// Coppy ảnh lên server
        /// </summary>
        /// <param name="fileAnhCreate"></param>
        /// <returns></returns>
        public string CoppyPhoto(string base64, string fileName, string userName, string name)
        {
            string destFile = "";
            var pathFolder = Server.MapPath("~/FileUpload/Avatar");
            if (!Directory.Exists(pathFolder))
            {
                Directory.CreateDirectory(pathFolder);
            }
            var countFoleder = 0;
            var directory = System.IO.Directory.GetDirectories(pathFolder);
            if (directory != null)
                countFoleder = directory.Length + 1;
            var folder = Path.Combine(pathFolder + "\\", countFoleder.ToString());
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }
            try
            {
                destFile = Path.Combine(folder + "\\", fileName);
                var bytes = Convert.FromBase64String(base64);
                using (var imageFile = new FileStream(destFile, FileMode.Create))
                {
                    imageFile.Write(bytes, 0, bytes.Length);
                    imageFile.Flush();
                }
                AddLog("Coppy file ảnh của người dùng(UserName: " + userName + ", Name: " + name + ") thành công.");
            }
            catch (Exception ex)
            {
                destFile = "";
                AddLog("Coppy file ảnh của người dùng(UserName: " + userName + ", Name: " + name + ") lỗi: " + ex.Message);
            }

            var folderServer = Server.MapPath("~/FileUpload");
            if (!string.IsNullOrEmpty(destFile))
                destFile = "/FileUpload" + destFile.Replace(folderServer, "");

            return destFile;
        }

        /// <summary>
        /// Coppy ảnh lên server
        /// </summary>
        /// <param name="fileAnhCreate"></param>
        /// <returns></returns>
        public void DeleteAvatar(string path, string userName, string name)
        {
            try
            {
                var pathRoot = Server.MapPath("~/FileUpload");

                var arrayPath = path.IndexOf("FileUpload");
                string pathGet = path.Substring(0, arrayPath) + "FileUpload";
                string patttt = path.Replace(pathGet, pathRoot);

                System.IO.File.Delete(path);
                AddLog("Xóa file ảnh của người dùng(UserName: " + userName + ", Name: " + name + ") thành công.");
            }
            catch (Exception ex)
            {
                AddLog("Xóa file ảnh của người dùng(UserName: " + userName + ", Name: " + name + ") lỗi: " + ex.Message);
            }
        }

        [HttpPost]
        public object Edit(BVTL_QT_NGUOI_DUNG user, string fileName, List<string> testGroupMa, List<string> cityCodes)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            ObjectMessage obj = new ObjectMessage();
            obj.Error = false;
            try
            {
                if (user == null || string.IsNullOrWhiteSpace(user.Name))
                {
                    obj.Error = true;
                    obj.Title = "Vui lòng nhập Họ và tên.";
                    return Json(obj);
                }

                if (!string.IsNullOrEmpty(user.Avartar) && !string.IsNullOrEmpty(fileName))
                {
                    // xóa file cũ
                    var userOld = _userDA.GetItemById((int)user.ID);
                    if (!string.IsNullOrEmpty(userOld.Avartar))
                    {
                        DeleteAvatar(user.Avartar, user.UserName, user.Name);
                    }
                    var pathPhoto = CoppyPhoto(user.Avartar, fileName, user.UserName, user.Name);
                    user.Avartar = pathPhoto;
                }

                var userLogin = Session["USER_SESSION"] as UserLogin;
                user.ModifiedBy = userLogin.UserID.ToString();
                user.ModifiedDate = DateTime.Now;
                if (testGroupMa == null)
                    testGroupMa = new List<string>();
                else
                {
                    if (testGroupMa.Contains("ALL"))
                    {
                        // danh sách nhóm thu thập dữ liệu
                        var dataTestGroup = _BVTL_NHOM_TBHDA.GetAll().Select(x => new
                        {
                            Id = x.manhom_tbh,
                            Name = x.tennhom_tbh
                        })
                        .OrderBy(x => x.Name).ToList();
                        testGroupMa = dataTestGroup.Select(x => x.Id).ToList();
                    }
                }

                if (string.IsNullOrWhiteSpace(user.MaDuAn) || user.MaDuAn.Trim().Equals("ALL", StringComparison.OrdinalIgnoreCase))
                {
                    user.MaDuAn = ResolveDefaultActiveProjectsCsv();
                }

                // Thu thập danh sách tỉnh quản lý: từ form + tự động bổ sung từ nhóm CBO được gán (nếu có)
                var finalCityCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (cityCodes != null && cityCodes.Count > 0)
                {
                    foreach (var c in cityCodes)
                    {
                        if (!string.IsNullOrWhiteSpace(c))
                            finalCityCodes.Add(c.Trim());
                    }
                }
                if (testGroupMa != null && testGroupMa.Count > 0)
                {
                    var allGroups = _BVTL_NHOM_TBHDA.GetAll();
                    var matchedGroups = allGroups.Where(x => testGroupMa.Contains(x.manhom_tbh)).ToList();
                    foreach (var g in matchedGroups)
                    {
                        if (!string.IsNullOrWhiteSpace(g.city_code))
                            finalCityCodes.Add(g.city_code.Trim());
                    }
                }

                if (finalCityCodes.Count > 0)
                    user.CityCodes = string.Join(",", finalCityCodes);
                else
                    user.CityCodes = null;

                obj = _userDA.Edit(user, testGroupMa);


                if (obj.Error)
                {
                    if (!string.IsNullOrEmpty(user.Avartar) && !string.IsNullOrEmpty(fileName))
                        DeleteAvatar(user.Avartar, user.UserName, user.Name);
                    AddLog("Cập nhật dữ liệu bảng Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") lỗi: " + obj.Title);
                }
                //else
                AddLog("Cập nhật dữ liệu bảng Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") thành công.");
                return Json(obj);
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message.ToString();
                AddLog("Cập nhật dữ liệu bảng Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") lỗi: " + ex.Message);
                return Json(obj);
            }
        }

        [HttpPost]
        public object ResetPassword(int userId, string password)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            ObjectMessage obj = new ObjectMessage();
            obj.Error = false;
            try
            {

                obj = _userDA.ResetPassword(userId, password);
                if (obj.Error)
                    AddLog("Reset mật khẩu Người dùng(ID: " + userId + ") lỗi: " + obj.Title);
                else
                {
                    AddLog("Reset mật khẩu Người dùng(ID: " + userId + ") thành công.");
                    // Gửi Email
                    if (!string.IsNullOrEmpty(obj.Email))
                    {
                        SendNotifiResetPassword(userId, password, obj.Email);
                    }
                }

                return Json(obj);
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message.ToString();
                AddLog("Reset mật khẩu Người dùng(ID: " + userId + ") lỗi: " + ex.Message);
                return Json(obj);
            }
        }

        /// <summary>
        /// Gửi email thông báo thay đổi mật khẩu
        /// </summary>
        /// <returns></returns>
        public void SendNotifiResetPassword(int userId, string password, string emailNhan)
        {
            var AddressEmail = _sysParameterDA.GetByParamCode("EmailSend").FirstOrDefault().ParamValue;
            var PassEmail = _sysParameterDA.GetByParamCode("PassEmail").FirstOrDefault().ParamValue;

            string subject = "Reset mật khẩu";
            string body = "Mật khẩu của bạn đã được quản trị thay đổi thành: "+password+" vui lòng đăng nhập vào phần mềm và đổi lại mật khẩu khác!";
            try
            {
                using (MailMessage mail = new MailMessage())
                {
                    mail.From = new MailAddress(AddressEmail);
                    mail.To.Add(emailNhan);
                    mail.Subject = subject;
                    mail.Body = body;
                    mail.IsBodyHtml = false;

                    using (SmtpClient smtp = new SmtpClient("smtp.gmail.com", 587))
                    {
                        smtp.Credentials = new NetworkCredential(AddressEmail, PassEmail);
                        smtp.EnableSsl = true;
                        smtp.Send(mail);
                    }
                }

                AddLog("Gửi email thông báo thay đổi mật khẩu người dùng(" + userId + ") thành công!");
            }
            catch (Exception ex)
            {
                AddLog("Lỗi gửi email thông báo thay đổi mật khẩu người dùng(" + userId + "): " + ex.Message);
            }
        }


        [HttpPost]
        public JsonResult CheckCanDeleteUser(int id)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            try
            {
                var userSession = GetCurrentUserSession();
                long currentUserId = userSession != null ? userSession.UserID : 0;
                var res = _userDA.CheckCanDeleteUser(id, currentUserId);
                return Json(res);
            }
            catch (Exception ex)
            {
                return Json(new ObjectMessage { Error = true, Title = ex.Message });
            }
        }

        [HttpPost]
        public JsonResult DoDeleteUser(int id)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            try
            {
                var userSession = GetCurrentUserSession();
                long currentUserId = userSession != null ? userSession.UserID : 0;
                string currentUserName = userSession != null ? userSession.UserName : "System";
                var res = _userDA.DoDeleteUser(id, currentUserId, currentUserName);
                return Json(res);
            }
            catch (Exception ex)
            {
                return Json(new ObjectMessage { Error = true, Title = ex.Message });
            }
        }

        [HttpPost]
        public JsonResult RestoreUser(int id)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            try
            {
                var userSession = GetCurrentUserSession();
                long currentUserId = userSession != null ? userSession.UserID : 0;
                string currentUserName = userSession != null ? userSession.UserName : "System";
                var res = _userDA.RestoreUser(id, currentUserId, currentUserName);
                return Json(res);
            }
            catch (Exception ex)
            {
                return Json(new ObjectMessage { Error = true, Title = ex.Message });
            }
        }

        [HttpPost]
        public JsonResult ToggleLockUser(int id, bool isLock)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            try
            {
                var userSession = GetCurrentUserSession();
                string currentUserName = userSession != null ? userSession.UserName : "System";
                var res = _userDA.ToggleLockUser(id, isLock, currentUserName);
                return Json(res);
            }
            catch (Exception ex)
            {
                return Json(new ObjectMessage { Error = true, Title = ex.Message });
            }
        }

        [HttpPost]
        public object Delete(int Id)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            try
            {
                var userSession = GetCurrentUserSession();
                long currentUserId = userSession != null ? userSession.UserID : 0;
                string currentUserName = userSession != null ? userSession.UserName : "System";
                var obj = _userDA.DoDeleteUser(Id, currentUserId, currentUserName);
                return Json(obj);
            }
            catch (Exception ex)
            {
                return Json(new ObjectMessage { Error = true, Title = ex.Message });
            }
        }

        [HttpPost]
        public object ActiveUser(int Id)
        {
            if (!CanManageUsers())
                return AccessDeniedJson();

            try
            {
                var userSession = GetCurrentUserSession();
                string currentUserName = userSession != null ? userSession.UserName : "System";
                var obj = _userDA.ToggleLockUser(Id, false, currentUserName);
                return Json(obj);
            }
            catch (Exception ex)
            {
                return Json(new ObjectMessage { Error = true, Title = ex.Message });
            }
        }

        [HttpPost]
        public object PostChangePassword(string passOld, string passNew)
        {
            var user = GetCurrentUserSession();
            if (user == null)
            {
                if (Response != null)
                {
                    Response.StatusCode = 401;
                    Response.TrySkipIisCustomErrors = true;
                }
                return Json(new { Error = true, ErrorCode = "UNAUTHENTICATED", Title = "Vui lòng đăng nhập." });
            }
            ObjectMessage obj = new ObjectMessage();
            obj.Error = false;
            try
            {
                obj = _userDA.ChangePassword(user.UserID, passOld, passNew);

                if (obj.Error)
                {
                    AddLog("Thay đổi mật khẩu Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") lỗi: " + obj.Title);
                }
                else
                {
                    AddLog("Thay đổi mật khẩu Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") thành công.");
                    Session["USER_SESSION"] = null;
                }

                return Json(obj);
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message.ToString();
                AddLog("Thay đổi mật khẩu Người dùng(UserName: " + user.UserName + ", Name: " + user.Name + ") lỗi: " + ex.Message);
                return Json(obj);
            }
        }

        // ── User×Project RBAC Matrix Endpoints (Admin-only, Fail-Closed) ─────────

        [HttpGet]
        public JsonResult GetProjectAssignments(long? userId = null, string maDuAn = null)
        {
            if (!IsCurrentUserAdmin())
                return AccessDeniedJson();

            if (userId.HasValue && userId.Value > 0)
            {
                var byUser = _userProjectAssignmentDA.GetByUser(userId.Value) ?? new List<NguoiDungDuAnDto>();
                return Json(new { Error = false, data = byUser }, JsonRequestBehavior.AllowGet);
            }
            if (!string.IsNullOrWhiteSpace(maDuAn))
            {
                var byProj = _userProjectAssignmentDA.GetByProject(maDuAn.Trim()) ?? new List<NguoiDungDuAnDto>();
                return Json(new { Error = false, data = byProj }, JsonRequestBehavior.AllowGet);
            }
            return Json(new { Error = true, Title = "Vui lòng truyền userId hoặc maDuAn." }, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        public JsonResult UpsertProjectAssignment(UserProjectAssignmentRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AccessDeniedJson();

            if (request == null)
                return Json(new { Error = true, ErrorCode = "INVALID_REQUEST", Title = "Dữ liệu không hợp lệ." });

            var actor = GetCurrentUserSession();
            var dto = new NguoiDungDuAnDto
            {
                NguoiDungId = request.NguoiDungId,
                MaDuAn = request.MaDuAn,
                RoleId = request.RoleId,
                CityScopeMode = request.CityScopeMode,
                CustomCityCodes = request.CustomCityCodes,
                ValidFrom = request.ValidFrom,
                ValidTo = request.ValidTo,
                IsDefault = request.IsDefault,
                IsActive = request.IsActive
            };
            var res = _userProjectAssignmentDA.UpsertAssignment(
                dto,
                actor != null ? actor.UserName : "system",
                actor != null ? (long?)actor.UserID : null,
                GetClientIpAddress());

            return Json(new { Error = !res.Success, ErrorCode = res.ErrorCode, Title = res.Message, data = res.Data });
        }

        [HttpPost]
        public JsonResult RemoveProjectAssignment(long userId, string maDuAn)
        {
            if (!IsCurrentUserAdmin())
                return AccessDeniedJson();

            var actor = GetCurrentUserSession();
            var res = _userProjectAssignmentDA.RemoveAssignment(
                userId,
                maDuAn,
                actor != null ? actor.UserName : "system",
                actor != null ? (long?)actor.UserID : null,
                GetClientIpAddress());

            return Json(new { Error = !res.Success, ErrorCode = res.ErrorCode, Title = res.Message });
        }

        [HttpPost]
        public JsonResult BulkAssignUsersToProject(BulkProjectAssignRequest request)
        {
            if (!IsCurrentUserAdmin())
                return AccessDeniedJson();

            var actor = GetCurrentUserSession();
            var res = _userProjectAssignmentDA.BulkAssignToProject(
                request,
                actor != null ? actor.UserName : "system",
                actor != null ? (long?)actor.UserID : null,
                GetClientIpAddress());

            return Json(new { Error = !res.Success, ErrorCode = res.ErrorCode, Title = res.Message, count = res.Data });
        }

        [HttpGet]
        public JsonResult GetProjectAssignmentMatrix(string maDuAn = null)
        {
            if (!IsCurrentUserAdmin())
                return AccessDeniedJson();

            var users = (_userDA.GetAllByPage(new ModelSearch { currentPage = 1, pageSize = 500 }) ?? new List<UserPageModel>())
                .Select(u => new
                {
                    u.ID,
                    u.UserName,
                    u.Name,
                    u.GroupID,
                    u.IsAdmin,
                    u.MaDuAn,
                    u.IsActive
                }).ToList();

            var projects = (_DuAnDA.GetAll() ?? new List<BVTL_DU_AN>())
                .Select(p => new
                {
                    MaDuAn = p.maduan,
                    TenDuAn = p.tenduan,
                    p.IsActive
                }).OrderBy(p => p.MaDuAn).ToList();

            var roles = (_RoleDA.GetAll() ?? new List<BVTL_QT_QUYEN>())
                .Select(r => new
                {
                    r.ID,
                    r.Name
                }).OrderBy(r => r.ID).ToList();

            var assignments = new List<NguoiDungDuAnDto>();
            if (!string.IsNullOrWhiteSpace(maDuAn))
            {
                assignments = _userProjectAssignmentDA.GetByProject(maDuAn.Trim()) ?? new List<NguoiDungDuAnDto>();
            }
            else
            {
                foreach (var p in projects)
                {
                    var list = _userProjectAssignmentDA.GetByProject(p.MaDuAn);
                    if (list != null) assignments.AddRange(list);
                }
            }

            return Json(new { Error = false, users, projects, roles, assignments }, JsonRequestBehavior.AllowGet);
        }

        [HttpGet]
        public ActionResult ExportProjectMatrixExcel(string maDuAn = null)
        {
            if (!IsCurrentUserAdmin())
                return AccessDeniedJson();

            var users = _userDA.GetAllByPage(new ModelSearch { currentPage = 1, pageSize = 500 }) ?? new List<UserPageModel>();
            var userMap = users.GroupBy(u => u.ID).ToDictionary(g => g.Key, g => g.First());

            var projects = _DuAnDA.GetAll() ?? new List<BVTL_DU_AN>();
            var assignments = new List<NguoiDungDuAnDto>();
            if (!string.IsNullOrWhiteSpace(maDuAn))
            {
                assignments = _userProjectAssignmentDA.GetByProject(maDuAn.Trim()) ?? new List<NguoiDungDuAnDto>();
            }
            else
            {
                foreach (var p in projects)
                {
                    var list = _userProjectAssignmentDA.GetByProject(p.maduan);
                    if (list != null) assignments.AddRange(list);
                }
            }

            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("MaTran_User_DuAn");
                string[] headers = {
                    "MaDuAn", "NguoiDungId", "UserName", "FullName", "RoleId",
                    "CityScopeMode", "CustomCityCodes", "ValidFrom", "ValidTo", "IsDefault", "IsActive"
                };
                for (int i = 0; i < headers.Length; i++)
                {
                    var cell = ws.Cell(1, i + 1);
                    cell.Value = headers[i];
                    cell.Style.Font.Bold = true;
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#4E73DF");
                    cell.Style.Font.FontColor = XLColor.White;
                }

                int row = 2;
                foreach (var a in assignments)
                {
                    UserPageModel u = null;
                    userMap.TryGetValue(a.NguoiDungId, out u);
                    ws.Cell(row, 1).Value = a.MaDuAn ?? string.Empty;
                    ws.Cell(row, 2).Value = a.NguoiDungId;
                    ws.Cell(row, 3).Value = u != null ? u.UserName : string.Empty;
                    ws.Cell(row, 4).Value = u != null ? u.Name : string.Empty;
                    ws.Cell(row, 5).Value = a.RoleId ?? string.Empty;
                    ws.Cell(row, 6).Value = a.CityScopeMode ?? CityScopeMode.Inherit;
                    ws.Cell(row, 7).Value = a.CustomCityCodes ?? string.Empty;
                    ws.Cell(row, 8).Value = a.ValidFrom.HasValue ? a.ValidFrom.Value.ToString("yyyy-MM-dd") : string.Empty;
                    ws.Cell(row, 9).Value = a.ValidTo.HasValue ? a.ValidTo.Value.ToString("yyyy-MM-dd") : string.Empty;
                    ws.Cell(row, 10).Value = a.IsDefault ? "true" : "false";
                    ws.Cell(row, 11).Value = a.IsActive ? "true" : "false";
                    row++;
                }

                ws.Columns().AdjustToContents();
                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    string scope = string.IsNullOrWhiteSpace(maDuAn) ? "ALL" : maDuAn.Trim();
                    return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        $"MaTran_PhanQuyen_{scope}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
                }
            }
        }

        public static List<UserProjectAssignmentRequest> ParseProjectMatrixExcel(Stream excelStream, List<string> parseErrors)
        {
            var results = new List<UserProjectAssignmentRequest>();
            if (parseErrors == null) parseErrors = new List<string>();
            if (excelStream == null)
            {
                parseErrors.Add("File Excel rỗng.");
                return results;
            }

            using (var wb = new XLWorkbook(excelStream))
            {
                var ws = wb.Worksheets.FirstOrDefault();
                if (ws == null)
                {
                    parseErrors.Add("Không tìm thấy sheet dữ liệu.");
                    return results;
                }

                int lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
                for (int r = 2; r <= lastRow; r++)
                {
                    string maDuAn = ws.Cell(r, 1).GetString().Trim();
                    string uidStr = ws.Cell(r, 2).GetString().Trim();
                    string roleId = ws.Cell(r, 5).GetString().Trim();

                    if (string.IsNullOrEmpty(maDuAn) && string.IsNullOrEmpty(uidStr) && string.IsNullOrEmpty(roleId))
                        continue;

                    long userId;
                    if (!long.TryParse(uidStr, out userId) || userId <= 0)
                    {
                        parseErrors.Add($"Dòng {r}: NguoiDungId '{uidStr}' không hợp lệ.");
                        continue;
                    }
                    if (string.IsNullOrEmpty(maDuAn))
                    {
                        parseErrors.Add($"Dòng {r}: Thiếu MaDuAn.");
                        continue;
                    }
                    if (string.IsNullOrEmpty(roleId))
                    {
                        parseErrors.Add($"Dòng {r}: Thiếu RoleId.");
                        continue;
                    }

                    string scope = ws.Cell(r, 6).GetString().Trim();
                    if (string.IsNullOrEmpty(scope)) scope = CityScopeMode.Inherit;
                    string customCities = ws.Cell(r, 7).GetString().Trim();

                    DateTime? validFrom = ParseNullableDate(ws.Cell(r, 8).GetString());
                    DateTime? validTo = ParseNullableDate(ws.Cell(r, 9).GetString());
                    bool isDefault = ParseBool(ws.Cell(r, 10).GetString(), false);
                    bool isActive = ParseBool(ws.Cell(r, 11).GetString(), true);

                    results.Add(new UserProjectAssignmentRequest
                    {
                        MaDuAn = maDuAn,
                        NguoiDungId = userId,
                        RoleId = roleId,
                        CityScopeMode = scope,
                        CustomCityCodes = string.IsNullOrEmpty(customCities) ? null : customCities,
                        ValidFrom = validFrom,
                        ValidTo = validTo,
                        IsDefault = isDefault,
                        IsActive = isActive
                    });
                }
            }
            return results;
        }

        [HttpPost]
        public JsonResult ImportProjectMatrixExcel(HttpPostedFileBase file)
        {
            if (!IsCurrentUserAdmin())
                return AccessDeniedJson();

            var summary = new MatrixExcelImportResultDto();
            if (file == null || file.ContentLength <= 0)
            {
                summary.ErrorCount = 1;
                summary.Errors.Add("Vui lòng chọn file Excel (.xlsx).");
                return Json(new { Error = true, Title = "File không hợp lệ.", data = summary });
            }

            List<UserProjectAssignmentRequest> rows;
            try
            {
                rows = ParseProjectMatrixExcel(file.InputStream, summary.Errors);
            }
            catch (Exception ex)
            {
                summary.ErrorCount = 1;
                summary.Errors.Add("Không thể đọc file Excel: " + ex.Message);
                return Json(new { Error = true, Title = "Lỗi đọc file Excel.", data = summary });
            }

            var actor = GetCurrentUserSession();
            string actorName = actor != null ? actor.UserName : "system";
            long? actorId = actor != null ? (long?)actor.UserID : null;
            string ip = GetClientIpAddress();

            foreach (var req in rows)
            {
                var dto = new NguoiDungDuAnDto
                {
                    NguoiDungId = req.NguoiDungId,
                    MaDuAn = req.MaDuAn,
                    RoleId = req.RoleId,
                    CityScopeMode = req.CityScopeMode,
                    CustomCityCodes = req.CustomCityCodes,
                    ValidFrom = req.ValidFrom,
                    ValidTo = req.ValidTo,
                    IsDefault = req.IsDefault,
                    IsActive = req.IsActive
                };
                var res = _userProjectAssignmentDA.UpsertAssignment(dto, actorName, actorId, ip);
                if (res.Success)
                    summary.ImportedCount++;
                else
                    summary.Errors.Add($"{req.MaDuAn} / User {req.NguoiDungId}: {res.Message}");
            }

            summary.ErrorCount = summary.Errors.Count;
            return Json(new
            {
                Error = summary.ImportedCount == 0 && summary.ErrorCount > 0,
                Title = $"Đã nhập {summary.ImportedCount} dòng (lỗi: {summary.ErrorCount}).",
                data = summary
            });
        }

        private static DateTime? ParseNullableDate(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            DateTime dt;
            return DateTime.TryParse(raw.Trim(), out dt) ? (DateTime?)dt : null;
        }

        private static bool ParseBool(string raw, bool fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            string v = raw.Trim();
            if (v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("yes", StringComparison.OrdinalIgnoreCase)) return true;
            if (v.Equals("false", StringComparison.OrdinalIgnoreCase) || v == "0" || v.Equals("no", StringComparison.OrdinalIgnoreCase)) return false;
            return fallback;
        }

        protected virtual bool CanManageUsers()
        {
            if (IsCurrentUserAdmin()) return true;
            try
            {
                var menus = (Session != null ? Session["Menus"] : null) as List<MenuModel>;
                if (menus == null) return false;
                return menus.Any(x => !string.IsNullOrEmpty(x.HREF_URL) && x.HREF_URL.ToUpperInvariant().Contains("USER"));
            }
            catch
            {
                return false;
            }
        }

        protected virtual string GetClientIpAddress()
        {
            try
            {
                if (Request == null) return null;
                var forwarded = Request.ServerVariables["HTTP_X_FORWARDED_FOR"];
                if (!string.IsNullOrWhiteSpace(forwarded))
                    return forwarded.Split(',')[0].Trim();
                return Request.ServerVariables["REMOTE_ADDR"];
            }
            catch
            {
                return null;
            }
        }

        private List<string> ResolveUserProjectCodes(long userId, string csvFallback)
        {
            var assignments = _userProjectAssignmentDA.GetByUser(userId);
            if (assignments != null && assignments.Count > 0)
            {
                return assignments
                    .Where(a => a.IsActive && !string.IsNullOrWhiteSpace(a.MaDuAn))
                    .Select(a => a.MaDuAn.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            if (string.IsNullOrWhiteSpace(csvFallback))
                return new List<string>();

            if (csvFallback.Trim().Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                return GetActiveProjectCodesFromCatalog();
            }

            return csvFallback
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrEmpty(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private string ResolveDefaultActiveProjectsCsv()
        {
            var activeCodes = GetActiveProjectCodesFromCatalog();
            return activeCodes.Count > 0 ? string.Join(",", activeCodes) : null;
        }

        private List<string> GetActiveProjectCodesFromCatalog()
        {
            var allProjects = _DuAnDA.GetAll() ?? new List<BVTL_DU_AN>();
            return allProjects
                .Where(x => x != null && x.IsActive != false && !string.IsNullOrWhiteSpace(x.maduan))
                .Select(x => x.maduan.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private JsonResult AccessDeniedJson()
        {
            if (Response != null)
            {
                Response.StatusCode = 403;
                Response.TrySkipIisCustomErrors = true;
            }
            return Json(
                new { Error = true, ErrorCode = "ACCESS_DENIED", Title = "Bạn không có quyền thực hiện thao tác này." },
                JsonRequestBehavior.AllowGet);
        }

        private void AddLog(string content)
        {
            try
            {
                var user = GetCurrentUserSession();
                _sysLogDA.Add(
                    new BVTL_QT_LOG
                    {
                        ControllerName = "User",
                        UserName = user != null ? user.UserName : "Anonymous",
                        DateLog = DateTime.Now,
                        Content = content
                    });
            }
            catch
            {
            }
        }

        [HttpPost]
        public ActionResult GetBottomAction()
        {
            ObjectMessage obj = new ObjectMessage
            {
                Error = false
            };
            try
            {
                var menu = Session["Menus"] as List<MenuModel>;
                var controllerName = Request.RequestContext.RouteData.GetRequiredString("controller");
                var bottoms = _helperController.GetBottomRoleByController(controllerName, menu);
                AddLog("Lấy danh sách các botom được thực hiện trên from Người dùng thành công.");
                return Json(new { Buttoms = bottoms, Error = false, Title = "Lấy dữ liệu thành công." }); ;
            }
            catch (Exception ex)
            {
                obj.Error = true;
                obj.Title = ex.Message.ToString();
                AddLog("Lấy danh sách các botom được thực hiện trên from Người dùng lỗi: " + ex.Message);
                return Json(obj);
            }
        }

    }
}