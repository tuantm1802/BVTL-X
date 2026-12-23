using Data.InterfaceDA.MultiProject;
using Data.MultiProject;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System.Collections.Generic;
using System.IO;
using System.Web;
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
    }
}
