using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using WebApp.Common;
using WebApp.Controllers;

namespace BVTL.Tests
{
    /// <summary>
    /// DAS-11: Multi-project scoping — ProjectUnitResolver, MenuProjectFilterService,
    /// BaseController.ResolveActiveProjectCode + ScopeProjectCodeFilter (null-HttpContext path).
    /// </summary>
    [TestClass]
    public class ProjectScopingAndMenuTests
    {
        // ========================================================================
        // Helpers — testable BaseController subclass
        // ========================================================================

        private class AdminScopingController : BaseController
        {
            protected override UserLogin GetCurrentUserSession() => new UserLogin { IsAdmin = true };
            protected override string GetCurrentProjectCode() => null;
            public string TestResolve(string requested, string fallback) => ResolveActiveProjectCode(requested, fallback);
        }

        private class NonAdminScopingController : BaseController
        {
            protected override UserLogin GetCurrentUserSession() => new UserLogin { IsAdmin = false };
            public string TestResolve(string requested, string fallback) => ResolveActiveProjectCode(requested, fallback);
        }

        private class NullSessionScopingController : BaseController
        {
            protected override UserLogin GetCurrentUserSession() => null;
            public string TestResolve(string requested, string fallback) => ResolveActiveProjectCode(requested, fallback);
        }

        private static void SetDummyHttpContext()
        {
            var req = new HttpRequest(string.Empty, "http://localhost/", string.Empty);
            var resp = new HttpResponse(TextWriter.Null);
            HttpContext.Current = new HttpContext(req, resp);
        }

        [TestCleanup]
        public void Cleanup() { HttpContext.Current = null; }

        // ========================================================================
        // 1. ResolveActiveProjectCode — null-HttpContext (unit-test) path
        // ========================================================================

        [TestMethod]
        public void ResolveActiveProjectCode_NullHttpContext_ReturnsLegacyFallback()
        {
            // No HttpContext.Current → unit-test branch returns fallback directly
            HttpContext.Current = null;
            var ctrl = new AdminScopingController();
            string result = ctrl.TestResolve(null, "CD45");
            Assert.AreEqual("CD45", result, "Without HttpContext, the legacy fallback must be returned.");
        }

        [TestMethod]
        public void ResolveActiveProjectCode_NullHttpContext_NullFallback_ReturnsNull()
        {
            HttpContext.Current = null;
            var ctrl = new AdminScopingController();
            string result = ctrl.TestResolve(null, null);
            Assert.IsNull(result, "Without HttpContext and null fallback, result must be null.");
        }

        [TestMethod]
        public void ResolveActiveProjectCode_NullHttpContext_RequestedCodeIgnored_ReturnsFallback()
        {
            HttpContext.Current = null;
            var ctrl = new AdminScopingController();
            string result = ctrl.TestResolve("OTHER_PROJECT", "CD45");
            // Unit-test branch short-circuits — no access check, returns fallback
            Assert.AreEqual("CD45", result, "In unit-test mode (no HttpContext), fallback always wins.");
        }

        // ========================================================================
        // 2. ScopeProjectCodeFilter — admin pass-through (needs real HttpContext)
        // ========================================================================

        [TestMethod]
        public void ResolveActiveProjectCode_AdminUser_WithHttpContext_PassesRequestedCode()
        {
            SetDummyHttpContext();
            var ctrl = new AdminScopingController();
            // Admin user: ScopeProjectCodeFilter returns requested code as-is
            string result = ctrl.TestResolve("PROJ_X", "CD45");
            Assert.AreEqual("PROJ_X", result, "Admin user must receive the requested project code unchanged.");
        }

        [TestMethod]
        public void ResolveActiveProjectCode_AdminUser_NullRequested_ReturnsNull()
        {
            SetDummyHttpContext();
            var ctrl = new AdminScopingController();
            // Admin + null requested: GetCurrentProjectCode() returns null (no session), admin passes null
            string result = ctrl.TestResolve(null, "CD45");
            // Admin ScopeProjectCodeFilter: IsNullOrWhiteSpace(null) → return null
            Assert.IsNull(result, "Admin with null project code returns null (no active project).");
        }

        [TestMethod]
        public void ResolveActiveProjectCode_NullUser_WithHttpContext_ReturnsNoAccess()
        {
            SetDummyHttpContext();
            var ctrl = new NullSessionScopingController();
            string result = ctrl.TestResolve("CD45", null);
            Assert.AreEqual("__NO_ACCESS__", result, "Null user (unauthenticated) must be fail-closed → __NO_ACCESS__.");
        }

        // ========================================================================
        // 3. ProjectUnitResolver — DAG mode
        // ========================================================================

        private readonly ProjectUnitResolver _resolver = new ProjectUnitResolver();

        private static DuAnV2Dto DagProject() => new DuAnV2Dto { MaDuAn = "PROJ1", UnitMappingMode = UnitMappingMode.Dag };
        private static DuAnV2Dto FieldNameProject(string field) => new DuAnV2Dto { MaDuAn = "PROJ2", UnitMappingMode = UnitMappingMode.FieldName, UnitMappingField = field };
        private static DuAnV2Dto NoneProject() => new DuAnV2Dto { MaDuAn = "PROJ3", UnitMappingMode = UnitMappingMode.None };

        [TestMethod]
        public void ProjectUnitResolver_DagMode_UsesRecordDag()
        {
            var record = new RedcapRawRecordDto { Dag = "HNO", PayloadJson = "{}" };
            var result = _resolver.Resolve(DagProject(), record);
            Assert.AreEqual("HNO", result.UnitCode);
            Assert.AreEqual(UnitMappingMode.Dag, result.MappingMode);
            Assert.IsFalse(result.IsGlobal);
        }

        [TestMethod]
        public void ProjectUnitResolver_DagMode_FallsBackToPayloadField()
        {
            var record = new RedcapRawRecordDto { Dag = null, PayloadJson = "{\"redcap_data_access_group\":\"HPG\"}" };
            var result = _resolver.Resolve(DagProject(), record);
            Assert.AreEqual("HPG", result.UnitCode);
            Assert.IsFalse(result.IsGlobal);
        }

        [TestMethod]
        public void ProjectUnitResolver_DagMode_NoDag_IsGlobal()
        {
            var record = new RedcapRawRecordDto { Dag = null, PayloadJson = "{}" };
            var result = _resolver.Resolve(DagProject(), record);
            Assert.IsTrue(result.IsGlobal, "No DAG → record is global.");
        }

        [TestMethod]
        public void ProjectUnitResolver_FieldNameMode_ExtractsField()
        {
            var record = new RedcapRawRecordDto { PayloadJson = "{\"city\":\"HCM\",\"other\":\"x\"}" };
            var result = _resolver.Resolve(FieldNameProject("city"), record);
            Assert.AreEqual("HCM", result.UnitCode);
            Assert.AreEqual(UnitMappingMode.FieldName, result.MappingMode);
            Assert.IsFalse(result.IsGlobal);
        }

        [TestMethod]
        public void ProjectUnitResolver_FieldNameMode_MissingField_IsGlobal()
        {
            var record = new RedcapRawRecordDto { PayloadJson = "{\"other\":\"x\"}" };
            var result = _resolver.Resolve(FieldNameProject("city"), record);
            Assert.IsTrue(result.IsGlobal);
        }

        [TestMethod]
        public void ProjectUnitResolver_FieldNameMode_BlankMappingField_IsGlobal()
        {
            var record = new RedcapRawRecordDto { PayloadJson = "{\"city\":\"HCM\"}" };
            var result = _resolver.Resolve(FieldNameProject(""), record);
            Assert.IsTrue(result.IsGlobal);
        }

        [TestMethod]
        public void ProjectUnitResolver_NoneMode_ReturnsAll()
        {
            var result = _resolver.Resolve(NoneProject(), null);
            Assert.AreEqual("ALL", result.UnitCode);
            Assert.IsTrue(result.IsGlobal);
            Assert.AreEqual(UnitMappingMode.None, result.MappingMode);
        }

        [TestMethod]
        public void ProjectUnitResolver_NullProject_ReturnsGlobal()
        {
            var result = _resolver.Resolve(null, new RedcapRawRecordDto { Dag = "X" });
            Assert.AreEqual("ALL", result.UnitCode);
            Assert.IsTrue(result.IsGlobal);
        }

        [TestMethod]
        public void ProjectUnitResolver_InvalidJson_IsGlobal()
        {
            var record = new RedcapRawRecordDto { Dag = null, PayloadJson = "not_json" };
            var result = _resolver.Resolve(DagProject(), record);
            // Invalid JSON: payload dict is empty → no DAG found → IsGlobal
            Assert.IsTrue(result.IsGlobal, "Invalid PayloadJson must not throw and must return global unit.");
        }

        [TestMethod]
        public void ProjectUnitResolver_FieldNameMode_CaseInsensitiveLookup()
        {
            var record = new RedcapRawRecordDto { PayloadJson = "{\"CITY\":\"HAN\"}" };
            var result = _resolver.Resolve(FieldNameProject("city"), record);
            Assert.AreEqual("HAN", result.UnitCode, "Field lookup must be case-insensitive.");
        }

        [TestMethod]
        public void ProjectUnitResolver_DagMode_CaseInsensitiveDagKeyInPayload()
        {
            var record = new RedcapRawRecordDto { Dag = null, PayloadJson = "{\"REDCAP_DATA_ACCESS_GROUP\":\"NBI\"}" };
            var result = _resolver.Resolve(DagProject(), record);
            Assert.AreEqual("NBI", result.UnitCode);
        }

        // ========================================================================
        // 4. MenuProjectFilterService — shared menus
        // ========================================================================

        private readonly MenuProjectFilterService _menuSvc = new MenuProjectFilterService();

        private static MenuModel MakeMenu(string tenDuAn, string controllerName = null) =>
            new MenuModel { TEN_DU_AN = tenDuAn, CONTROLLER_NAME = controllerName, IS_ACTIVE = true };

        private static DuAnV2Dto Cd45Project() => new DuAnV2Dto { MaDuAn = "CD45", ProjectType = ProjectType.DreamH };
        private static DuAnV2Dto GenericProject() => new DuAnV2Dto { MaDuAn = "PROJ_GR", ProjectType = ProjectType.GenericRedcap };

        [TestMethod]
        public void MenuFilter_SharedMenu_AlwaysVisible()
        {
            var menus = new List<MenuModel> { MakeMenu(""), MakeMenu("ALL"), MakeMenu("SHARED") };
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), new List<DuAnFeatureFlagDto>());
            Assert.AreEqual(3, filtered.Count, "Shared menus (empty/ALL/SHARED TEN_DU_AN) must always be included.");
        }

        [TestMethod]
        public void MenuFilter_CD45Menu_VisibleForCD45Project()
        {
            var menus = new List<MenuModel> { MakeMenu("CD45", "BaoCaoCD45") };
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), new List<DuAnFeatureFlagDto>());
            Assert.AreEqual(1, filtered.Count);
        }

        [TestMethod]
        public void MenuFilter_CD45Menu_HiddenForGenericProject()
        {
            var menus = new List<MenuModel> { MakeMenu("CD45", "BaoCaoCD45") };
            var filtered = _menuSvc.FilterMenusForProject(menus, GenericProject(), new List<DuAnFeatureFlagDto>());
            Assert.AreEqual(0, filtered.Count, "CD45 menus must be hidden for non-DREAMH projects.");
        }

        [TestMethod]
        public void MenuFilter_DreamhMenu_VisibleForCD45Project()
        {
            var menus = new List<MenuModel> { MakeMenu("DREAMH"), MakeMenu("DREAMH") };
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), new List<DuAnFeatureFlagDto>());
            Assert.AreEqual(2, filtered.Count, "DREAMH TEN_DU_AN menus are visible for CD45/DREAMH projects.");
        }

        [TestMethod]
        public void MenuFilter_GenericProjectMenu_VisibleForGenericProject()
        {
            var proj = GenericProject();
            var menus = new List<MenuModel> { MakeMenu(proj.MaDuAn) };
            var filtered = _menuSvc.FilterMenusForProject(menus, proj, new List<DuAnFeatureFlagDto>());
            Assert.AreEqual(1, filtered.Count);
        }

        [TestMethod]
        public void MenuFilter_NullMenusList_ReturnsEmpty()
        {
            var filtered = _menuSvc.FilterMenusForProject(null, Cd45Project(), null);
            Assert.IsNotNull(filtered);
            Assert.AreEqual(0, filtered.Count);
        }

        [TestMethod]
        public void MenuFilter_NullProject_ReturnsAllMenus()
        {
            var menus = new List<MenuModel> { MakeMenu("CD45"), MakeMenu("OTHER") };
            var filtered = _menuSvc.FilterMenusForProject(menus, null, null);
            Assert.AreEqual(2, filtered.Count, "Null project: no filtering applied.");
        }

        // ========================================================================
        // 5. MenuProjectFilterService — feature flag gating
        // ========================================================================

        private static List<DuAnFeatureFlagDto> Flag(string code, bool enabled) =>
            new List<DuAnFeatureFlagDto> { new DuAnFeatureFlagDto { FlagCode = code, IsEnabled = enabled } };

        [TestMethod]
        public void MenuFilter_FeatureFlag_AbsentRow_FailOpen_MenuVisible()
        {
            var menus = new List<MenuModel> { MakeMenu("CD45", "DataQuality") };
            // No flag rows at all — fail-open → menu visible
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), new List<DuAnFeatureFlagDto>());
            Assert.AreEqual(1, filtered.Count, "Absent feature flag row = fail-open (menu visible).");
        }

        [TestMethod]
        public void MenuFilter_FeatureFlag_EnabledTrue_MenuVisible()
        {
            var menus = new List<MenuModel> { MakeMenu("CD45", "DataQuality") };
            var flags = Flag(FeatureFlagCode.DataQuality, true);
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), flags);
            Assert.AreEqual(1, filtered.Count);
        }

        [TestMethod]
        public void MenuFilter_FeatureFlag_EnabledFalse_MenuHidden()
        {
            var menus = new List<MenuModel> { MakeMenu("CD45", "DataQuality") };
            var flags = Flag(FeatureFlagCode.DataQuality, false);
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), flags);
            Assert.AreEqual(0, filtered.Count, "Flag disabled → menu must be hidden.");
        }

        [TestMethod]
        public void MenuFilter_FeatureFlag_BaoCaoChiSoDisabled_MenuHidden()
        {
            var menus = new List<MenuModel> { MakeMenu("CD45", "BaoCaoChiSoCD45") };
            var flags = Flag(FeatureFlagCode.BaoCaoChiSo, false);
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), flags);
            Assert.AreEqual(0, filtered.Count);
        }

        [TestMethod]
        public void MenuFilter_FeatureFlag_NhomTcvEnabled_MenuVisible()
        {
            var menus = new List<MenuModel> { MakeMenu("CD45", "NhomTCVCD45") };
            var flags = Flag(FeatureFlagCode.NhomTcv, true);
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), flags);
            Assert.AreEqual(1, filtered.Count);
        }

        [TestMethod]
        public void MenuFilter_IsFeatureEnabled_NullFlags_ReturnsTrue()
        {
            bool result = _menuSvc.IsFeatureEnabled(null, FeatureFlagCode.DataQuality);
            Assert.IsTrue(result, "Null flag list = fail-open.");
        }

        [TestMethod]
        public void MenuFilter_IsFeatureEnabled_EmptyFlagCode_ReturnsTrue()
        {
            bool result = _menuSvc.IsFeatureEnabled(new List<DuAnFeatureFlagDto>(), "");
            Assert.IsTrue(result, "Empty flag code = fail-open.");
        }

        // ========================================================================
        // 6. CD45 backward-compatibility — resolver / menu defaults unchanged
        // ========================================================================

        [TestMethod]
        public void ProjectUnitResolver_NullMappingMode_TreatedAsNone_ReturnsAll()
        {
            var proj = new DuAnV2Dto { MaDuAn = "CD45", UnitMappingMode = null };
            var result = _resolver.Resolve(proj, null);
            Assert.AreEqual("ALL", result.UnitCode, "Null UnitMappingMode is equivalent to None → returns ALL.");
        }

        [TestMethod]
        public void MenuFilter_CD45_AllFlagsEnabled_AllMenusVisible()
        {
            var menus = new List<MenuModel>
            {
                MakeMenu("CD45", "BaoCaoChiSoCD45"),
                MakeMenu("CD45", "DataQuality"),
                MakeMenu("CD45", "NhomTCVCD45"),
                MakeMenu("CD45", "ScheduledReport"),
            };
            var flags = new List<DuAnFeatureFlagDto>
            {
                new DuAnFeatureFlagDto { FlagCode = FeatureFlagCode.BaoCaoChiSo, IsEnabled = true },
                new DuAnFeatureFlagDto { FlagCode = FeatureFlagCode.DataQuality, IsEnabled = true },
                new DuAnFeatureFlagDto { FlagCode = FeatureFlagCode.NhomTcv, IsEnabled = true },
                new DuAnFeatureFlagDto { FlagCode = FeatureFlagCode.ScheduledReport, IsEnabled = true },
            };
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), flags);
            Assert.AreEqual(4, filtered.Count, "All enabled flags → all CD45 menus visible.");
        }

        [TestMethod]
        public void MenuFilter_CD45_SharedMenusPreservedEvenWhenFlagDisabled()
        {
            var menus = new List<MenuModel>
            {
                MakeMenu("", "Home"),    // shared — no flag check
                MakeMenu("CD45", "DataQuality"),
            };
            var flags = Flag(FeatureFlagCode.DataQuality, false);
            var filtered = _menuSvc.FilterMenusForProject(menus, Cd45Project(), flags);
            // Shared menu stays; DataQuality is hidden
            Assert.AreEqual(1, filtered.Count);
            Assert.AreEqual("Home", filtered[0].CONTROLLER_NAME);
        }

        [TestMethod]
        public void MenuFilter_AdminMenuWithNoControllerName_AlwaysVisible()
        {
            // A shared menu with no controller name has no flag code — never gated
            var menus = new List<MenuModel> { MakeMenu("ALL", null) };
            var flags = new List<DuAnFeatureFlagDto>(); // no flags
            var filtered = _menuSvc.FilterMenusForProject(menus, GenericProject(), flags);
            Assert.AreEqual(1, filtered.Count);
        }

        // ========================================================================
        // 7. DAS-11 P0 completion tests (CityScopeMode, JObject payload, RequireActiveProject attrs, GetProjectMenu)
        // ========================================================================

        [TestMethod]
        public void ResolveAllowedCityCodes_CustomMode_ParsesTrimmedCodes()
        {
            var access = new ProjectAccessResult
            {
                AccessSource = AccessSource.AssignmentTable,
                EffectiveCityScopeMode = CityScopeMode.Custom,
                EffectiveCustomCityCodes = "HNO, hcm ; NAN"
            };
            var result = BaseController.ResolveAllowedCityCodesFromAccess(
                access,
                () => new HashSet<string>(new[] { "HNO", "HCM", "HPG", "NAN" }),
                () => new HashSet<string>(new[] { "HPG" }));

            Assert.AreEqual(3, result.Count);
            Assert.IsTrue(result.Contains("HNO"));
            Assert.IsTrue(result.Contains("HCM"));
            Assert.IsTrue(result.Contains("NAN"));
            Assert.IsFalse(result.Contains("HPG"));
        }

        [TestMethod]
        public void ResolveAllowedCityCodes_CustomModeBlank_FailClosedEmpty()
        {
            var access = new ProjectAccessResult
            {
                AccessSource = AccessSource.AssignmentTable,
                EffectiveCityScopeMode = CityScopeMode.Custom,
                EffectiveCustomCityCodes = "   "
            };
            var result = BaseController.ResolveAllowedCityCodesFromAccess(
                access,
                () => new HashSet<string>(new[] { "HNO" }),
                () => new HashSet<string>(new[] { "HNO" }));

            Assert.AreEqual(0, result.Count);
        }

        [TestMethod]
        public void ResolveAllowedCityCodes_AllMode_ReturnsAllCities()
        {
            var access = new ProjectAccessResult
            {
                AccessSource = AccessSource.AssignmentTable,
                EffectiveCityScopeMode = CityScopeMode.All
            };
            var result = BaseController.ResolveAllowedCityCodesFromAccess(
                access,
                () => new HashSet<string>(new[] { "HNO", "HCM", "HPG" }),
                () => new HashSet<string>(new[] { "HNO" }));

            Assert.AreEqual(3, result.Count);
        }

        [TestMethod]
        public void ResolveAllowedCityCodes_InheritOrFallback_ReturnsInherited()
        {
            var inheritAccess = new ProjectAccessResult
            {
                AccessSource = AccessSource.AssignmentTable,
                EffectiveCityScopeMode = CityScopeMode.Inherit
            };
            var csvAccess = new ProjectAccessResult
            {
                AccessSource = AccessSource.CsvFallback,
                EffectiveCityScopeMode = CityScopeMode.All
            };

            var r1 = BaseController.ResolveAllowedCityCodesFromAccess(
                inheritAccess,
                () => new HashSet<string>(new[] { "HNO", "HCM" }),
                () => new HashSet<string>(new[] { "NBI" }));
            var r2 = BaseController.ResolveAllowedCityCodesFromAccess(
                csvAccess,
                () => new HashSet<string>(new[] { "HNO", "HCM" }),
                () => new HashSet<string>(new[] { "NBI" }));

            Assert.AreEqual(1, r1.Count);
            Assert.IsTrue(r1.Contains("NBI"));
            Assert.AreEqual(1, r2.Count);
            Assert.IsTrue(r2.Contains("NBI"));
        }

        [TestMethod]
        public void ProjectUnitResolver_MixedTypeJsonPayload_ParsesWithoutThrowing()
        {
            var proj = new DuAnV2Dto { MaDuAn = "P2", UnitMappingMode = UnitMappingMode.FieldName, UnitMappingField = "site_id" };
            var rec = new RedcapRawRecordDto
            {
                PayloadJson = "{\"age\":25,\"active\":true,\"note\":null,\"site_id\":\"HN_01\",\"meta\":{\"x\":1}}"
            };

            var res = _resolver.Resolve(proj, rec);
            Assert.AreEqual("HN_01", res.UnitCode);
            Assert.IsFalse(res.IsGlobal);
        }

        [TestMethod]
        public void RequireActiveProject_AppliedWithExpectedModesOnKeyActions()
        {
            var dqRead = typeof(DataQualityController).GetMethod("GetLogs").GetCustomAttribute<RequireActiveProjectAttribute>();
            var dqWrite = typeof(DataQualityController).GetMethod("ResolveLog").GetCustomAttribute<RequireActiveProjectAttribute>();
            var tcvWrite = typeof(NhomTCVCD45Controller).GetMethod("SaveTcv").GetCustomAttribute<RequireActiveProjectAttribute>();
            var schedWrite = typeof(ScheduledReportController).GetMethod("SaveSettings").GetCustomAttribute<RequireActiveProjectAttribute>();

            Assert.IsNotNull(dqRead);
            Assert.AreEqual(ProjectAccessMode.Read, dqRead.Mode);
            Assert.IsNotNull(dqWrite);
            Assert.AreEqual(ProjectAccessMode.Write, dqWrite.Mode);
            Assert.IsNotNull(tcvWrite);
            Assert.AreEqual(ProjectAccessMode.Write, tcvWrite.Mode);
            Assert.IsNotNull(schedWrite);
            Assert.AreEqual(ProjectAccessMode.Write, schedWrite.Mode);
        }

        private class StubProjectMgmtForMenu : IProjectManagementService
        {
            public ProjectPortfolioSummaryDto GetPortfolio(bool isAdmin, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<ProjectDetailDto> GetProjectDetail(string maDuAn, bool isAdmin, DateTime? now = null)
            {
                return ProjectOperationResult<ProjectDetailDto>.Ok(new ProjectDetailDto
                {
                    Project = new DuAnV2Dto { MaDuAn = maDuAn, ProjectType = ProjectType.DreamH, LifecycleStatus = LifecycleStatus.Active },
                    Validity = new ProjectValidityResult { MaDuAn = maDuAn, CanRead = true, EffectiveLifecycleStatus = LifecycleStatus.Active },
                    FeatureFlags = new List<DuAnFeatureFlagDto>
                    {
                        new DuAnFeatureFlagDto { FlagCode = FeatureFlagCode.DataQuality, IsEnabled = true },
                        new DuAnFeatureFlagDto { FlagCode = FeatureFlagCode.BaoCaoBacSi, IsEnabled = false }
                    }
                });
            }
            public ProjectOperationResult<DuAnV2Dto> CreateProject(ProjectUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<DuAnV2Dto> UpdateProject(ProjectUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<DuAnV2Dto> ExtendProject(ProjectExtendRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public ProjectOperationResult<DuAnV2Dto> ChangeProjectStatus(ProjectStatusChangeRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public List<DuAnFeatureFlagDto> GetFeatureFlags(string maDuAn) => new List<DuAnFeatureFlagDto>();
            public ProjectOperationResult<DuAnFeatureFlagDto> SetFeatureFlag(ProjectFeatureFlagUpdateRequest request, string actorUserName, long? actorUserId, string ipAddress, DateTime? now = null) => throw new NotImplementedException();
            public List<DuAnGiaHanLogDto> GetRenewalHistory(string maDuAn) => new List<DuAnGiaHanLogDto>();
        }

        private class FakeMenuHttpContext : HttpContextBase
        {
            public override HttpSessionStateBase Session { get; } = new FakeMenuSession();
            public override HttpResponseBase Response { get; } = new FakeMenuResponse();
        }

        private class FakeMenuSession : HttpSessionStateBase
        {
            private readonly Dictionary<string, object> _s = new Dictionary<string, object>();
            public override object this[string name] { get => _s.ContainsKey(name) ? _s[name] : null; set => _s[name] = value; }
        }

        private class FakeMenuResponse : HttpResponseBase
        {
            public override int StatusCode { get; set; } = 200;
            public override bool TrySkipIisCustomErrors { get; set; }
        }

        private class TestableMenuControlProjectController : ControlProjectController
        {
            public UserLogin FakeUser { get; set; }
            public TestableMenuControlProjectController(IProjectManagementService mgmt) : base(mgmt, null, null, null, new MenuProjectFilterService()) { }
            protected override UserLogin GetCurrentUserSession() => FakeUser;
        }

        [TestMethod]
        public void ControlProject_GetProjectMenu_ReturnsProjectCodeFlagsAndFilteredMenus()
        {
            var ctrl = new TestableMenuControlProjectController(new StubProjectMgmtForMenu())
            {
                FakeUser = new UserLogin { UserID = 1, UserName = "admin", IsAdmin = true }
            };
            var ctx = new FakeMenuHttpContext();
            ctx.Session["CURRENT_PROJECT_CODE"] = "CD45";
            ctx.Session["Menus"] = new List<MenuModel>
            {
                MakeMenu("CD45", "DataQuality"),
                MakeMenu("CD45", "BaoCaoBacSiCD45"),
                MakeMenu("", "Home")
            };
            ctrl.ControllerContext = new ControllerContext(ctx, new RouteData(), ctrl);

            var res = ctrl.GetProjectMenu() as JsonResult;
            Assert.IsNotNull(res);
            object data = res.Data;
            Assert.AreEqual("CD45", (string)data.GetType().GetProperty("currentProjectCode").GetValue(data, null));
            Assert.IsTrue((bool)data.GetType().GetProperty("isValid").GetValue(data, null));
            var enabled = (List<string>)data.GetType().GetProperty("enabledFeatureFlags").GetValue(data, null);
            Assert.AreEqual(1, enabled.Count);
            Assert.AreEqual(FeatureFlagCode.DataQuality, enabled[0]);
            var filtered = (List<MenuModel>)data.GetType().GetProperty("data").GetValue(data, null);
            Assert.AreEqual(2, filtered.Count);
        }
    }
}
