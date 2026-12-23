using ClosedXML.Excel;
using Common.Common;
using Data.Admin;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Model.ModelExtend;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WebApp.Services;

namespace BVTL.Tests
{
    [TestClass]
    public class BaoCaoChiSoCD45Tests
    {
        private BaoCaoChiSoCD45DA _da;

        [TestInitialize]
        public void Setup()
        {
            _da = new BaoCaoChiSoCD45DA();
        }

        [TestMethod]
        public void GetBaoCaoChiSo_Cumulative_ShouldReturnAllIndicatorsAndPassArithmeticValidation()
        {
            var data = _da.GetBaoCaoChiSo(null, "31/12/2026", null, null, true, 2026, "ALL");

            Assert.IsNotNull(data);
            Assert.IsTrue(data.Count >= 25, "Expected full v2.0 indicator hierarchy");

            string[] requiredCodes =
            {
                "MTCT1.1", "MTCT1.1_NUM", "MTCT1.1_DEN",
                "MTCT1.2", "MTCT1.2_NUM", "MTCT1.2_DEN",
                "MTCT1.3",
                "MTCT1.4", "MTCT1.4_NUM", "MTCT1.4_DEN",
                "MTCT1.5", "MTCT1.5_NUM", "MTCT1.5_DEN",
                "MTCT-KQ1.1", "MTCT-KQ1.2", "MTCT-KQ1.3",
                "MTCT-KQ2.1", "MTCT-KQ2.2",
                "MTCT-KQ3.1", "MTCT-KQ3.2",
                "MTCT-KQ4.1", "MTCT-KQ4.2", "MTCT-KQ4.3", "MTCT-KQ4.4",
                "MTCT-KQ5.1", "MTCT-KQ5.2", "MTCT-KQ5.3"
            };

            foreach (var code in requiredCodes)
            {
                Assert.IsTrue(data.Any(x => x.Code == code), $"Missing indicator code '{code}'");
            }

            string warning;
            bool isValid = ReportValidatorHelper.ValidateChiSoReportArithmetic(data, out warning);
            Assert.IsTrue(isValid, "Arithmetic validation failed: " + warning);

            var m11 = data.First(x => x.Code == "MTCT1.1");
            Assert.IsTrue((m11.Tong ?? 0) > 0 && (m11.Denom_Tong ?? 0) > 0);
            Assert.IsTrue((m11.Tong ?? 0) <= (m11.Denom_Tong ?? 0), "MTCT1.1 numerator cannot exceed denominator");

            var m14 = data.First(x => x.Code == "MTCT1.4");
            Assert.IsTrue((m14.Tong ?? 0) <= (m14.Denom_Tong ?? 0), "MTCT1.4 numerator cannot exceed denominator");
        }

        [TestMethod]
        public void GetBaoCaoChiSo_InPeriodVsCumulative_ShouldBeConsistent()
        {
            var cum = _da.GetBaoCaoChiSo("01/01/2026", "31/12/2026", null, null, true, 2026, "12T");
            var inPeriod = _da.GetBaoCaoChiSo("01/01/2026", "31/12/2026", null, null, false, 2026, "12T");

            Assert.IsNotNull(cum);
            Assert.IsNotNull(inPeriod);

            var cumF1 = cum.First(x => x.Code == "MTCT1.1_DEN").Tong ?? 0;
            var perF1 = inPeriod.First(x => x.Code == "MTCT1.1_DEN").Tong ?? 0;
            Assert.IsTrue(perF1 <= cumF1, $"In-period F1 ({perF1}) must not exceed cumulative F1 ({cumF1})");

            var cumQst = cum.First(x => x.Code == "MTCT1.1_NUM").Tong ?? 0;
            var perQst = inPeriod.First(x => x.Code == "MTCT1.1_NUM").Tong ?? 0;
            Assert.IsTrue(perQst <= cumQst, $"In-period QST ({perQst}) must not exceed cumulative QST ({cumQst})");
        }

        [TestMethod]
        public void GetBaoCaoChiSo_WithCityAndGroupFilter_ShouldNarrowScope()
        {
            var allData = _da.GetBaoCaoChiSo(null, "31/12/2026", null, null, true, 2026, "12T");
            var hnoData = _da.GetBaoCaoChiSo(null, "31/12/2026", "HNO", null, true, 2026, "12T");
            var nhomData = _da.GetBaoCaoChiSo(null, "31/12/2026", "HNO", "HN_TT", true, 2026, "12T");

            int allF1 = allData.First(x => x.Code == "MTCT1.1_DEN").Tong ?? 0;
            int hnoF1 = hnoData.First(x => x.Code == "MTCT1.1_DEN").Tong ?? 0;
            int nhomF1 = nhomData.First(x => x.Code == "MTCT1.1_DEN").Tong ?? 0;

            Assert.IsTrue(hnoF1 > 0 && hnoF1 < allF1, "HNO F1 must be > 0 and < total F1");
            Assert.IsTrue(nhomF1 > 0 && nhomF1 <= hnoF1, "Group HN_TT F1 must be > 0 and <= HNO F1");

            string warning;
            Assert.IsTrue(ReportValidatorHelper.ValidateChiSoReportArithmetic(hnoData, out warning), warning);
            Assert.IsTrue(ReportValidatorHelper.ValidateChiSoReportArithmetic(nhomData, out warning), warning);
        }

        [TestMethod]
        public void GetDrillDown_KeyIndicatorsAndDimensionFilters_ShouldMatchSummary()
        {
            var summary = _da.GetBaoCaoChiSo(null, "31/12/2026", "HNO", null, true, 2026, "12T");
            int expectedMtct14 = summary.First(x => x.Code == "MTCT1.4_NUM").Tong ?? 0;
            int expectedMtct14Msm = summary.First(x => x.Code == "MTCT1.4_NUM").MSM ?? 0;

            var dd14 = _da.GetDrillDown("MTCT1.4_NUM", null, "31/12/2026", "HNO", null, true, null, null, null);
            Assert.IsNotNull(dd14);
            Assert.AreEqual(expectedMtct14, dd14.Count, "DrillDown count for MTCT1.4_NUM (HNO) must match summary");

            var dd14Msm = _da.GetDrillDown("MTCT1.4_NUM", null, "31/12/2026", "HNO", null, true, 4, null, null);
            Assert.AreEqual(expectedMtct14Msm, dd14Msm.Count, "DrillDown count for MTCT1.4_NUM (HNO, MSM) must match MSM column");

            // MTCT-KQ4.1 (Hospital enrichment check)
            var ddHospital = _da.GetDrillDown("MTCT-KQ4.1", null, "31/12/2026", null, null, true, null, null, null);
            Assert.IsNotNull(ddHospital);
            Assert.IsTrue(ddHospital.Count > 0, "Expected MTCT-KQ4.1 hospital records");
            Assert.IsTrue(ddHospital.All(x => !string.IsNullOrEmpty(x.CHI_TIET)), "Hospital details must be enriched");

            // MTCT-KQ2.1 (TCV directory)
            int expectedTcv = summary.First(x => x.Code == "MTCT-KQ2.1").Tong ?? 0;
            var ddTcv = _da.GetDrillDown("MTCT-KQ2.1", null, "31/12/2026", "HNO", null, true, null, null, null);
            Assert.AreEqual(expectedTcv, ddTcv.Count, "MTCT-KQ2.1 drilldown count must match TCV active count");
        }

        [TestMethod]
        public void Config_GetAndSave_RoundTrip_ShouldPersistAndRestoreCleanly()
        {
            var original = _da.GetConfig(2026, "12T");
            Assert.IsNotNull(original);
            Assert.IsTrue(original.Count > 0, "Expected seeded config items for (2026, 12T)");

            var target = original.First();
            int oldVal = target.GIA_TRI ?? 0;
            int? originalNullableVal = target.GIA_TRI;
            string oldNote = target.GHI_CHU;

            try
            {
                var updatedList = original.Select(x => new CD45_ChiSoDuAnConfigModel
                {
                    MA_THAM_SO = x.MA_THAM_SO,
                    TEN_THAM_SO = x.TEN_THAM_SO,
                    CHI_SO_CODE = x.CHI_SO_CODE,
                    GIA_TRI = x.MA_THAM_SO == target.MA_THAM_SO ? oldVal + 7 : x.GIA_TRI,
                    GHI_CHU = x.MA_THAM_SO == target.MA_THAM_SO ? "UnitTest Verify" : x.GHI_CHU
                }).ToList();

                string msg;
                bool ok = _da.SaveConfig(2026, "12T", updatedList, "UnitTest", out msg);
                Assert.IsTrue(ok, "SaveConfig failed: " + msg);

                var reloaded = _da.GetConfig(2026, "12T");
                var reloadedTarget = reloaded.First(x => x.MA_THAM_SO == target.MA_THAM_SO);
                Assert.AreEqual(oldVal + 7, reloadedTarget.GIA_TRI);
            }
            finally
            {
                var restoreList = original.Select(x => new CD45_ChiSoDuAnConfigModel
                {
                    MA_THAM_SO = x.MA_THAM_SO,
                    TEN_THAM_SO = x.TEN_THAM_SO,
                    CHI_SO_CODE = x.CHI_SO_CODE,
                    GIA_TRI = x.MA_THAM_SO == target.MA_THAM_SO ? originalNullableVal : x.GIA_TRI,
                    GHI_CHU = x.MA_THAM_SO == target.MA_THAM_SO ? oldNote : x.GHI_CHU
                }).ToList();
                _da.SaveConfig(2026, "12T", restoreList, "UnitTestRestore", out _);
            }
        }

        [TestMethod]
        public void ExistingBaoCaoCD45DA_ShouldRemainUnaffected()
        {
            var legacyDa = new BaoCaoCD45DA();
            var rows = legacyDa.GetBaoCao(null, null, null, null, null);
            Assert.IsNotNull(rows);
            Assert.IsTrue(rows.Count > 0, "Existing BaoCaoCD45DA.GetBaoCao must continue returning rows without regressions");
        }

        [TestMethod]
        public void GetBaoCaoChiSoBreakdown_AllIndicators_ShouldReconcileWithSummary()
        {
            var summary = _da.GetBaoCaoChiSo(null, "31/12/2026", null, null, true, 2026, "ALL");
            var breakdowns = _da.GetBaoCaoChiSoBreakdown(null, "31/12/2026", null, null, true, 2026, "ALL");

            Assert.IsNotNull(breakdowns);
            Assert.IsTrue(breakdowns.Count >= 130, "Expected full v2.0 breakdown dataset");

            string arithWarn, reconWarn;
            Assert.IsTrue(ReportValidatorHelper.ValidateChiSoReportArithmetic(summary, out arithWarn), arithWarn);
            Assert.IsTrue(ReportValidatorHelper.ValidateChiSoBreakdownReconciliation(summary, breakdowns, out reconWarn), reconWarn);

            // Check 5 age groups + N/A on MTCT1.1
            var bd11 = breakdowns.Where(x => x.ChiSoCode == "MTCT1.1").Select(x => x.AgeGroup).ToList();
            CollectionAssert.AreEquivalent(new[] { "18-24", "25-35", "36-45", "46-55", "56+", "N/A" }, bd11);

            // Check 6 Provinces x 6 Age buckets = 36 rows on MTCT1.2
            Assert.AreEqual(36, breakdowns.Count(x => x.ChiSoCode == "MTCT1.2"));

            // Check 6 Provinces on KQ1.1, KQ1.3, KQ2.2, KQ4.1
            Assert.AreEqual(6, breakdowns.Count(x => x.ChiSoCode == "MTCT-KQ1.1"));
            Assert.AreEqual(6, breakdowns.Count(x => x.ChiSoCode == "MTCT-KQ1.3"));
            Assert.AreEqual(6, breakdowns.Count(x => x.ChiSoCode == "MTCT-KQ2.2"));
            Assert.AreEqual(6, breakdowns.Count(x => x.ChiSoCode == "MTCT-KQ4.1"));

            // Check KQ3.1 (5 interventions) & KQ3.2 (3 healing types)
            Assert.AreEqual(5, breakdowns.Count(x => x.ChiSoCode == "MTCT-KQ3.1_LUOT"));
            Assert.AreEqual(3, breakdowns.Count(x => x.ChiSoCode == "MTCT-KQ3.2_LUOT"));
        }

        [TestMethod]
        public void GetDrillDown_V2Dimensions_Prov6AndAgeGroup5AndSubType_ShouldMatchBreakdown()
        {
            var breakdowns = _da.GetBaoCaoChiSoBreakdown(null, "31/12/2026", null, null, true, 2026, "ALL");

            // 1. MTCT1.2 Numerator for HNO + Age 18-24 + Nam (1)
            var row12 = breakdowns.First(x => x.ChiSoCode == "MTCT1.2" && x.ProvinceCode == "HNO" && x.AgeGroup == "18-24");
            var dd12 = _da.GetDrillDown("MTCT1.2_NUM", null, "31/12/2026", null, null, true, null, 1, 1, "HNO", null);
            Assert.AreEqual(row12.Nam ?? 0, dd12.Count, "MTCT1.2_NUM drilldown for HNO/18-24/Nam must match breakdown cell");

            // 2. MTCT1.3 for Age 25-35 (2) + Nu (2) + COUNS
            var row13 = breakdowns.First(x => x.ChiSoCode == "MTCT1.3" && x.AgeGroup == "25-35" && x.CategoryCode == "COUNS");
            var dd13 = _da.GetDrillDown("MTCT1.3", null, "31/12/2026", null, null, true, null, 2, 2, null, "COUNS");
            Assert.AreEqual(row13.Nu ?? 0, dd13.Count, "MTCT1.3 COUNS drilldown for 25-35/Nu must match breakdown cell");

            // 3. MTCT-KQ4.1 for Thai Binh / Hung Yen (HYE)
            var row41Hye = breakdowns.First(x => x.ChiSoCode == "MTCT-KQ4.1" && x.ProvinceCode == "HYE");
            var dd41Hye = _da.GetDrillDown("MTCT-KQ4.1", null, "31/12/2026", null, null, true, null, null, null, "HYE", null);
            Assert.AreEqual(row41Hye.Tong ?? 0, dd41Hye.Count, "MTCT-KQ4.1 drilldown for HYE must match province count");
        }

        [TestMethod]
        public void ExcelBuilder_BuildWorkbook_ShouldProduce6ValidSheetsWithFormulas()
        {
            var summary = _da.GetBaoCaoChiSo(null, "31/12/2026", null, null, true, 2026, "12T");
            var breakdowns = _da.GetBaoCaoChiSoBreakdown(null, "31/12/2026", null, null, true, 2026, "12T");

            byte[] bytes = BaoCaoChiSoCD45ExcelBuilder.BuildWorkbook(
                summary, breakdowns,
                "TEST TITLE", "TEST SUBTITLE", "Đại diện dự án",
                false, true, true, false);

            Assert.IsNotNull(bytes);
            Assert.IsTrue(bytes.Length > 5000, "Generated workbook bytes must be non-empty");

            using (var ms = new MemoryStream(bytes))
            using (var wb = new XLWorkbook(ms))
            {
                string[] expectedSheets = { "Tong_Hop", "BD_Tuoi_Gioi", "BD_MTCT1.2_6Tinh", "BD_MTCT1.3_CanThiep", "BD_6Tinh_ToChuc", "BD_CanThiep_KQ3" };
                foreach (var name in expectedSheets)
                {
                    Assert.IsTrue(wb.Worksheets.Contains(name), $"Missing Excel sheet '{name}'");
                }

                // Verify hyperlinks exist on Tong_Hop and dynamic formulas exist on BD_Tuoi_Gioi / BD_MTCT1.2_6Tinh
                var wsMain = wb.Worksheet("Tong_Hop");
                var cell11 = wsMain.RowsUsed().Select(r => r.Cell(2)).FirstOrDefault(c => c.GetString() == "MTCT1.1");
                Assert.IsNotNull(cell11);
                Assert.IsTrue(cell11.HasHyperlink, "MTCT1.1 cell on Tong_Hop must link to BD_Tuoi_Gioi");

                var ws12 = wb.Worksheet("BD_MTCT1.2_6Tinh");
                Assert.IsTrue(ws12.Cell("B6").HasFormula, "BD_MTCT1.2_6Tinh percentage cell must use formula referencing Num/Den");
            }
        }
    }
}
