using ClosedXML.Excel;
using Model.ModelExtend;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WebApp.Services
{
    /// <summary>
    /// Tạo Workbook Excel 6 Sheets khớp chuẩn Cổng nhà tài trợ 24SANIC211 cho Báo cáo Chỉ số DREAMH (CD45) v2.0.
    /// </summary>
    public static class BaoCaoChiSoCD45ExcelBuilder
    {
        private class GenderColDef
        {
            public string Key { get; set; }
            public string Header { get; set; }
            public Func<BaoCaoChiSoBreakdownRowModel, int> GetNum { get; set; }
            public Func<BaoCaoChiSoBreakdownRowModel, int> GetDen { get; set; }
        }

        public static byte[] BuildWorkbook(
            List<BaoCaoChiSoCD45Model> summaryRows,
            List<BaoCaoChiSoBreakdownRowModel> breakdownRows,
            string titleLine,
            string subtitleLine,
            string signer1Title,
            bool includeSubRows,
            bool includeMetaCols,
            bool portalOrder,
            bool includeNA)
        {
            summaryRows = summaryRows ?? new List<BaoCaoChiSoCD45Model>();
            breakdownRows = breakdownRows ?? new List<BaoCaoChiSoBreakdownRowModel>();

            var filteredSummary = includeSubRows
                ? summaryRows
                : summaryRows.Where(x => x.RowType != "SUB").ToList();

            var ageList = new List<string> { "18-24", "25-35", "36-45", "46-55", "56+" };
            if (includeNA) ageList.Add("N/A");

            var gCols = GetGenderCols(portalOrder, includeNA);

            using (var workbook = new XLWorkbook())
            {
                var wsMain = workbook.Worksheets.Add("Tong_Hop");
                var wsAge = workbook.Worksheets.Add("BD_Tuoi_Gioi");
                var ws12 = workbook.Worksheets.Add("BD_MTCT1.2_6Tinh");
                var ws13 = workbook.Worksheets.Add("BD_MTCT1.3_CanThiep");
                var wsProv = workbook.Worksheets.Add("BD_6Tinh_ToChuc");
                var wsKq3 = workbook.Worksheets.Add("BD_CanThiep_KQ3");

                var anchorMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                BuildAgeGenderSheet(wsAge, breakdownRows, ageList, gCols, anchorMap);
                BuildMtct12Sheet(ws12, breakdownRows, ageList, gCols, anchorMap);
                BuildMtct13Sheet(ws13, breakdownRows, ageList, portalOrder, includeNA, anchorMap);
                BuildProvOrgSheet(wsProv, breakdownRows, portalOrder, anchorMap);
                BuildKq3Sheet(wsKq3, breakdownRows, portalOrder, anchorMap);

                BuildSummarySheet(wsMain, filteredSummary, titleLine, subtitleLine, signer1Title,
                    includeSubRows, includeMetaCols, portalOrder, anchorMap);

                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        private static List<GenderColDef> GetGenderCols(bool portalOrder, bool includeNA, bool includeNAIfEmpty = false)
        {
            var khac = new GenderColDef { Key = "KHAC", Header = "Khác (Autre)", GetNum = r => r.Khac ?? 0, GetDen = r => r.Denom_Khac ?? 0 };
            var nu = new GenderColDef { Key = "NU", Header = "Nữ (Female)", GetNum = r => r.Nu ?? 0, GetDen = r => r.Denom_Nu ?? 0 };
            var nam = new GenderColDef { Key = "NAM", Header = "Nam (Male)", GetNum = r => r.Nam ?? 0, GetDen = r => r.Denom_Nam ?? 0 };
            var na = new GenderColDef { Key = "NA", Header = "N/A", GetNum = r => r.GioiNA ?? 0, GetDen = r => r.Denom_GioiNA ?? 0 };

            var list = portalOrder
                ? new List<GenderColDef> { khac, nu, nam }
                : new List<GenderColDef> { nam, nu, khac };

            if (includeNA || includeNAIfEmpty) list.Add(na);
            return list;
        }

        private static void BuildSummarySheet(
            IXLWorksheet ws,
            List<BaoCaoChiSoCD45Model> rows,
            string titleLine,
            string subtitleLine,
            string signer1Title,
            bool includeSubRows,
            bool includeMetaCols,
            bool portalOrder,
            Dictionary<string, string> anchorMap)
        {
            int gCount = 3; // Nam, Nu, Khac
            int totalCols = 5 + gCount + (includeMetaCols ? 2 : 0);

            ws.Cell(1, 1).Value = titleLine;
            ws.Range(1, 1, 1, totalCols).Merge();
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#1F4E78");
            ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Row(1).Height = 26;

            ws.Cell(2, 1).Value = subtitleLine;
            ws.Range(2, 1, 2, totalCols).Merge();
            ws.Cell(2, 1).Style.Font.Italic = true;
            ws.Cell(2, 1).Style.Font.FontSize = 10.5;
            ws.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Row(2).Height = 20;

            ws.Range(4, 1, 5, 1).Merge().Value = "STT";
            ws.Range(4, 2, 5, 2).Merge().Value = "Mã chỉ số (Link Breakdown)";
            ws.Range(4, 3, 5, 3).Merge().Value = "Tên chỉ số / Chỉ tiêu thành phần";
            ws.Range(4, 4, 5, 4).Merge().Value = "ĐVT";
            ws.Range(4, 5, 5, 5).Merge().Value = "Tổng số (Total)";
            ws.Range(4, 6, 4, 8).Merge().Value = "Phân tách theo Giới tính";

            string[] gHeaders = portalOrder
                ? new[] { "Khác (Autre)", "Nữ (Female)", "Nam (Male)" }
                : new[] { "Nam", "Nữ", "Khác" };
            for (int i = 0; i < 3; i++) ws.Cell(5, 6 + i).Value = gHeaders[i];

            if (includeMetaCols)
            {
                ws.Range(4, 9, 5, 9).Merge().Value = "Nguồn dữ liệu / Công thức";
                ws.Range(4, 10, 5, 10).Merge().Value = "Ghi chú";
            }

            StyleHeaderRange(ws, 4, 5, 1, totalCols, c => c <= 5 ? "#1F4E78" : (c <= 8 ? "#385723" : "#595959"));

            int rowStart = 6;
            var rowMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rows.Count; i++)
            {
                if (!string.IsNullOrEmpty(rows[i].Code))
                    rowMap[rows[i].Code] = rowStart + i;
            }

            int row = rowStart;
            foreach (var item in rows)
            {
                if (item.RowType == "SEC")
                {
                    ws.Cell(row, 1).Value = item.STT;
                    ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(row, 2, row, totalCols).Merge().Value = item.ChiTieu;
                    var secRange = ws.Range(row, 1, row, totalCols);
                    secRange.Style.Font.Bold = true;
                    secRange.Style.Font.FontColor = XLColor.FromHtml("#1F4E78");
                    secRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9E1F2");
                    ws.Row(row).Height = 24;
                    row++;
                    continue;
                }

                ws.Cell(row, 1).Value = item.STT;
                ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                var codeCell = ws.Cell(row, 2);
                codeCell.Value = item.Code;
                codeCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                if (!string.IsNullOrEmpty(item.Code) && anchorMap.TryGetValue(item.Code, out string targetAddr))
                {
                    codeCell.Hyperlink = new XLHyperlink(targetAddr);
                    codeCell.Style.Font.FontColor = XLColor.FromHtml("#0563C1");
                    codeCell.Style.Font.Underline = XLFontUnderlineValues.Single;
                }

                ws.Cell(row, 3).Value = item.ChiTieu;
                ws.Cell(row, 3).Style.Alignment.WrapText = true;
                ws.Cell(row, 4).Value = item.DonVi;
                ws.Cell(row, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                bool isPct = item.RowType == "PCT";
                bool isSub = item.RowType == "SUB";
                var rowBg = isPct ? XLColor.FromHtml("#FFF2CC") : (isSub ? XLColor.White : XLColor.FromHtml("#F2F4F8"));

                for (int c = 1; c <= totalCols; c++)
                {
                    ws.Cell(row, c).Style.Fill.BackgroundColor = rowBg;
                    ws.Cell(row, c).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    if (!isSub) ws.Cell(row, c).Style.Font.Bold = true;
                }
                if (isSub)
                {
                    ws.Cell(row, 3).Style.Alignment.Indent = 1;
                    ws.Cell(row, 3).Style.Font.Italic = true;
                }

                int?[] nums = portalOrder
                    ? new[] { item.Tong, item.Khac, item.Nu, item.Nam }
                    : new[] { item.Tong, item.Nam, item.Nu, item.Khac };
                int?[] dens = portalOrder
                    ? new[] { item.Denom_Tong, item.Denom_Khac, item.Denom_Nu, item.Denom_Nam }
                    : new[] { item.Denom_Tong, item.Denom_Nam, item.Denom_Nu, item.Denom_Khac };

                bool canFormula = isPct && includeSubRows && rowMap.ContainsKey(item.Code + "_NUM") && rowMap.ContainsKey(item.Code + "_DEN");
                int numRowIdx = canFormula ? rowMap[item.Code + "_NUM"] : 0;
                int denRowIdx = canFormula ? rowMap[item.Code + "_DEN"] : 0;

                for (int i = 0; i < 4; i++)
                {
                    int col = 5 + i;
                    var cell = ws.Cell(row, col);
                    if (isPct)
                    {
                        cell.Style.Font.FontColor = XLColor.FromHtml("#C00000");
                        cell.Style.Font.Bold = true;
                        if (dens[i].HasValue)
                        {
                            if (canFormula)
                            {
                                string colLetter = XLHelper.GetColumnLetterFromNumber(col);
                                cell.FormulaA1 = $"=IF({colLetter}{denRowIdx}>0,{colLetter}{numRowIdx}/{colLetter}{denRowIdx},0)";
                            }
                            else
                            {
                                cell.Value = dens[i].Value > 0 ? (double)(nums[i] ?? 0) / dens[i].Value : 0.0;
                            }
                            cell.Style.NumberFormat.Format = "0.0%";
                            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                        }
                        else
                        {
                            cell.Value = "-";
                            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        }
                    }
                    else if (nums[i].HasValue)
                    {
                        cell.Value = nums[i].Value;
                        cell.Style.NumberFormat.Format = "#,##0";
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    }
                    else
                    {
                        cell.Value = "-";
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }
                }

                if (includeMetaCols)
                {
                    ws.Cell(row, 9).Value = item.NguonDuLieu ?? "";
                    ws.Cell(row, 9).Style.Alignment.WrapText = true;
                    ws.Cell(row, 9).Style.Font.FontSize = 9.5;
                    string note = item.GhiChu ?? "";
                    if (isPct && item.Denom_Tong.HasValue)
                    {
                        note = $"({(item.Tong ?? 0):#,##0} / {item.Denom_Tong.Value:#,##0})" + (string.IsNullOrEmpty(note) ? "" : " — " + note);
                    }
                    ws.Cell(row, 10).Value = note;
                    ws.Cell(row, 10).Style.Alignment.WrapText = true;
                    ws.Cell(row, 10).Style.Font.FontSize = 9.5;
                }

                ws.Row(row).Height = isSub ? 20 : 28;
                row++;
            }

            var tableRange = ws.Range(4, 1, Math.Max(row - 1, 5), totalCols);
            tableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            tableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

            // Signature Footer
            row += 2;
            ws.Range(row, 1, row, 3).Merge().Value = signer1Title;
            ws.Range(row, 1, row, 3).Style.Font.Bold = true;
            ws.Range(row, 1, row, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Range(row + 1, 1, row + 1, 3).Merge().Value = "(Ký, ghi rõ họ tên)";
            ws.Range(row + 1, 1, row + 1, 3).Style.Font.Italic = true;
            ws.Range(row + 1, 1, row + 1, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Range(row, 4, row, 5).Merge().Value = "Cán bộ dự án";
            ws.Range(row, 4, row, 5).Style.Font.Bold = true;
            ws.Range(row, 4, row, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Range(row + 1, 4, row + 1, 5).Merge().Value = "(Ký, ghi rõ họ tên)";
            ws.Range(row + 1, 4, row + 1, 5).Style.Font.Italic = true;
            ws.Range(row + 1, 4, row + 1, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Range(row, 6, row, 8).Merge().Value = "MnE";
            ws.Range(row, 6, row, 8).Style.Font.Bold = true;
            ws.Range(row, 6, row, 8).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Range(row + 1, 6, row + 1, 8).Merge().Value = "(Ký, ghi rõ họ tên)";
            ws.Range(row + 1, 6, row + 1, 8).Style.Font.Italic = true;
            ws.Range(row + 1, 6, row + 1, 8).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Column(1).Width = 5.5;
            ws.Column(2).Width = 18.0;
            ws.Column(3).Width = 50.0;
            ws.Column(4).Width = 11.0;
            ws.Column(5).Width = 13.0;
            for (int c = 6; c <= 8; c++) ws.Column(c).Width = 13.0;
            if (includeMetaCols)
            {
                ws.Column(9).Width = 30.0;
                ws.Column(10).Width = 36.0;
            }

            SetupPrintLayout(ws, 5, 3, true);
        }

        private static void BuildAgeGenderSheet(
            IXLWorksheet ws,
            List<BaoCaoChiSoBreakdownRowModel> bdRows,
            List<string> ageList,
            List<GenderColDef> gCols,
            Dictionary<string, string> anchorMap)
        {
            WriteBackLink(ws, "BREAKDOWN THEO NHÓM TUỔI (24SANIC211) & GIỚI TÍNH");
            int row = 3;

            var pctDefs = new[]
            {
                Tuple.Create("MTCT1.1", "MTCT1.1 — Tỷ lệ KH nâng cao nhận thức SKTT (Truyền thông F2 / F1)"),
                Tuple.Create("MTCT1.4", "MTCT1.4 — Tỷ lệ KH QST dương tính (Mức 1 & 2) được chuyển gửi khám SKTT (F6)"),
                Tuple.Create("MTCT1.5", "MTCT1.5 — Tỷ lệ KH cải thiện vấn đề SKTT trong quá trình điều trị (Phiếu F5)")
            };

            int totalCols = 2 + gCols.Count; // Col 1: Age, Cols 2..: Genders, Last: Total

            foreach (var def in pctDefs)
            {
                anchorMap[def.Item1] = $"'BD_Tuoi_Gioi'!A{row}";
                WriteSectionTitle(ws, row++, totalCols, def.Item2);

                var dataMap = bdRows.Where(x => x.ChiSoCode == def.Item1)
                    .ToDictionary(x => x.AgeGroup ?? "", x => x, StringComparer.OrdinalIgnoreCase);

                int pctHeaderRow = row;
                int pctStartRow = pctHeaderRow + 1;
                int numStartRow = pctStartRow + ageList.Count + 2;
                int denStartRow = numStartRow + ageList.Count + 2;

                // Block 1: Tỷ lệ (%) dùng công thức động =IF(Den>0, Num/Den, 0)
                WriteBlockHeader(ws, row++, "1) Tỷ lệ (%)", gCols, true, "#1F4E78");
                for (int a = 0; a < ageList.Count; a++)
                {
                    int curPctRow = row + a;
                    int curNumRow = numStartRow + a;
                    int curDenRow = denStartRow + a;
                    ws.Cell(curPctRow, 1).Value = ageList[a];
                    for (int c = 0; c <= gCols.Count; c++)
                    {
                        string colLet = XLHelper.GetColumnLetterFromNumber(2 + c);
                        var cell = ws.Cell(curPctRow, 2 + c);
                        cell.FormulaA1 = $"=IF({colLet}{curDenRow}>0,{colLet}{curNumRow}/{colLet}{curDenRow},0)";
                        cell.Style.NumberFormat.Format = "0.0%";
                        cell.Style.Font.FontColor = XLColor.FromHtml("#C00000");
                        if (c == gCols.Count) cell.Style.Font.Bold = true;
                    }
                }
                int pctTotalRow = row + ageList.Count;
                ws.Cell(pctTotalRow, 1).Value = "Total";
                for (int c = 0; c <= gCols.Count; c++)
                {
                    string colLet = XLHelper.GetColumnLetterFromNumber(2 + c);
                    int numTot = numStartRow + ageList.Count;
                    int denTot = denStartRow + ageList.Count;
                    var cell = ws.Cell(pctTotalRow, 2 + c);
                    cell.FormulaA1 = $"=IF({colLet}{denTot}>0,{colLet}{numTot}/{colLet}{denTot},0)";
                    cell.Style.NumberFormat.Format = "0.0%";
                    cell.Style.Font.Bold = true;
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#EAEAEA");
                }
                ApplyTableBorders(ws, pctHeaderRow, pctTotalRow, 1, totalCols);
                row = pctTotalRow + 1;

                // Block 2: Tử số
                int numHdr = row;
                WriteBlockHeader(ws, row++, "2) Tử số (Số KH đạt)", gCols, true, "#2F5597");
                for (int a = 0; a < ageList.Count; a++)
                {
                    dataMap.TryGetValue(ageList[a], out var d);
                    WriteNumericAgeRow(ws, row + a, ageList[a], d, gCols, false);
                }
                WriteSumTotalRow(ws, row + ageList.Count, row, row + ageList.Count - 1, totalCols);
                ApplyTableBorders(ws, numHdr, row + ageList.Count, 1, totalCols);
                row = row + ageList.Count + 1;

                // Block 3: Mẫu số
                int denHdr = row;
                WriteBlockHeader(ws, row++, "3) Mẫu số (Tổng KH nhóm)", gCols, true, "#595959");
                for (int a = 0; a < ageList.Count; a++)
                {
                    dataMap.TryGetValue(ageList[a], out var d);
                    WriteNumericAgeRow(ws, row + a, ageList[a], d, gCols, true);
                }
                WriteSumTotalRow(ws, row + ageList.Count, row, row + ageList.Count - 1, totalCols);
                ApplyTableBorders(ws, denHdr, row + ageList.Count, 1, totalCols);
                row = row + ageList.Count + 2;
            }

            // Block 4: MTCT-KQ4.2, KQ4.3, KQ4.4 (Count only)
            var numDefs = new[]
            {
                Tuple.Create("MTCT-KQ4.2", "MTCT-KQ4.2 — Số KH được bác sĩ dự án tiếp nhận tại 6 tỉnh"),
                Tuple.Create("MTCT-KQ4.3", "MTCT-KQ4.3 — Số KH được bác sĩ phản hồi/lưu ý cho TCV sau khám"),
                Tuple.Create("MTCT-KQ4.4", "MTCT-KQ4.4 — Số KH có chỉ định điều trị được TCV hỗ trợ tuân thủ (F6 ∩ F5)")
            };
            foreach (var def in numDefs)
            {
                anchorMap[def.Item1] = $"'BD_Tuoi_Gioi'!A{row}";
                WriteSectionTitle(ws, row++, totalCols, def.Item2);
                int hdr = row;
                WriteBlockHeader(ws, row++, "Nhóm tuổi (24SANIC211)", gCols, true, "#385723");
                var dataMap = bdRows.Where(x => x.ChiSoCode == def.Item1)
                    .ToDictionary(x => x.AgeGroup ?? "", x => x, StringComparer.OrdinalIgnoreCase);
                int dataStart = row;
                for (int a = 0; a < ageList.Count; a++)
                {
                    dataMap.TryGetValue(ageList[a], out var d);
                    WriteNumericAgeRow(ws, row++, ageList[a], d, gCols, false);
                }
                WriteSumTotalRow(ws, row, dataStart, row - 1, totalCols);
                ApplyTableBorders(ws, hdr, row, 1, totalCols);
                row += 2;
            }

            ws.Column(1).Width = 26.0;
            for (int c = 2; c <= totalCols; c++) ws.Column(c).Width = 16.0;
            SetupPrintLayout(ws, 2, 1, false);
        }

        private static void BuildMtct12Sheet(
            IXLWorksheet ws,
            List<BaoCaoChiSoBreakdownRowModel> bdRows,
            List<string> ageList,
            List<GenderColDef> gCols,
            Dictionary<string, string> anchorMap)
        {
            WriteBackLink(ws, "MTCT1.2 — TỶ LỆ KH SÀNG LỌC SKTT (6 TỈNH × 5 NHÓM TUỔI × GIỚI TÍNH)");
            anchorMap["MTCT1.2"] = "'BD_MTCT1.2_6Tinh'!A3";

            var provOrder = new[]
            {
                Tuple.Create("HNO", "Hà Nội"),
                Tuple.Create("HPG", "Hải Phòng"),
                Tuple.Create("HCM", "TP. Hồ Chí Minh"),
                Tuple.Create("NAN", "Nghệ An"),
                Tuple.Create("NBI", "Ninh Bình"),
                Tuple.Create("HYE", "Thái Bình (Hưng Yên)")
            };

            int gCount = gCols.Count;
            int totalCols = 1 + (ageList.Count * gCount) + 1;
            var rows12 = bdRows.Where(x => x.ChiSoCode == "MTCT1.2")
                .ToDictionary(x => $"{x.ProvinceCode}_{x.AgeGroup}", x => x, StringComparer.OrdinalIgnoreCase);

            int pctTitleRow = 3;
            int numTitleRow = pctTitleRow + 11;
            int denTitleRow = numTitleRow + 11;

            int pctDataStart = pctTitleRow + 3;
            int numDataStart = numTitleRow + 3;
            int denDataStart = denTitleRow + 3;

            // Block 1: Percentage Matrix (Formulas wired to Num & Den matrices)
            WriteSectionTitle(ws, pctTitleRow, totalCols, "1) Tỷ lệ KH được sàng lọc QST (%) — Công thức động Tử số / Mẫu số");
            WriteMatrix3DHeader(ws, pctTitleRow + 1, ageList, gCols, "#1F4E78");
            for (int p = 0; p < provOrder.Length; p++)
            {
                int rPct = pctDataStart + p;
                int rNum = numDataStart + p;
                int rDen = denDataStart + p;
                ws.Cell(rPct, 1).Value = provOrder[p].Item2;
                ws.Cell(rPct, 1).Style.Font.Bold = true;
                for (int c = 2; c <= totalCols; c++)
                {
                    string colLet = XLHelper.GetColumnLetterFromNumber(c);
                    var cell = ws.Cell(rPct, c);
                    cell.FormulaA1 = $"=IF({colLet}{rDen}>0,{colLet}{rNum}/{colLet}{rDen},0)";
                    cell.Style.NumberFormat.Format = "0.0%";
                    cell.Style.Font.FontColor = XLColor.FromHtml("#C00000");
                    if (c == totalCols) cell.Style.Font.Bold = true;
                }
            }
            int pctTotRow = pctDataStart + provOrder.Length;
            ws.Cell(pctTotRow, 1).Value = "Total";
            for (int c = 2; c <= totalCols; c++)
            {
                string colLet = XLHelper.GetColumnLetterFromNumber(c);
                int rNumTot = numDataStart + provOrder.Length;
                int rDenTot = denDataStart + provOrder.Length;
                var cell = ws.Cell(pctTotRow, c);
                cell.FormulaA1 = $"=IF({colLet}{rDenTot}>0,{colLet}{rNumTot}/{colLet}{rDenTot},0)";
                cell.Style.NumberFormat.Format = "0.0%";
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#EAEAEA");
            }
            ApplyTableBorders(ws, pctTitleRow + 1, pctTotRow, 1, totalCols);

            // Block 2 & 3: Numerator (QST) & Denominator (Approach F1)
            WriteMtct12NumericMatrix(ws, numTitleRow, "2) Tử số — Số KH đã sàng lọc bảng hỏi QST", provOrder, ageList, gCols, rows12, false, "#2F5597");
            WriteMtct12NumericMatrix(ws, denTitleRow, "3) Mẫu số — Tổng số KH tiếp cận (F1)", provOrder, ageList, gCols, rows12, true, "#595959");

            ws.Column(1).Width = 24.0;
            for (int c = 2; c <= totalCols; c++) ws.Column(c).Width = 10.5;
            SetupPrintLayout(ws, 6, 1, true);
        }

        private static void WriteMtct12NumericMatrix(
            IXLWorksheet ws,
            int titleRow,
            string title,
            Tuple<string, string>[] provOrder,
            List<string> ageList,
            List<GenderColDef> gCols,
            Dictionary<string, BaoCaoChiSoBreakdownRowModel> rows12,
            bool isDenom,
            string hdrHex)
        {
            int gCount = gCols.Count;
            int totalCols = 1 + (ageList.Count * gCount) + 1;
            WriteSectionTitle(ws, titleRow, totalCols, title);
            WriteMatrix3DHeader(ws, titleRow + 1, ageList, gCols, hdrHex);

            int dataStart = titleRow + 3;
            for (int p = 0; p < provOrder.Length; p++)
            {
                int r = dataStart + p;
                ws.Cell(r, 1).Value = provOrder[p].Item2;
                ws.Cell(r, 1).Style.Font.Bold = true;
                int col = 2;
                for (int a = 0; a < ageList.Count; a++)
                {
                    rows12.TryGetValue($"{provOrder[p].Item1}_{ageList[a]}", out var item);
                    for (int g = 0; g < gCount; g++)
                    {
                        int val = item == null ? 0 : (isDenom ? gCols[g].GetDen(item) : gCols[g].GetNum(item));
                        var cell = ws.Cell(r, col++);
                        cell.Value = val;
                        cell.Style.NumberFormat.Format = "#,##0";
                    }
                }
                string lastColLet = XLHelper.GetColumnLetterFromNumber(totalCols - 1);
                var totCell = ws.Cell(r, totalCols);
                totCell.FormulaA1 = $"=SUM(B{r}:{lastColLet}{r})";
                totCell.Style.NumberFormat.Format = "#,##0";
                totCell.Style.Font.Bold = true;
                totCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8F9FC");
            }
            WriteSumTotalRow(ws, dataStart + provOrder.Length, dataStart, dataStart + provOrder.Length - 1, totalCols);
            ApplyTableBorders(ws, titleRow + 1, dataStart + provOrder.Length, 1, totalCols);
        }

        private static void WriteMatrix3DHeader(IXLWorksheet ws, int topRow, List<string> ageList, List<GenderColDef> gCols, string hex)
        {
            int gCount = gCols.Count;
            int totalCols = 1 + (ageList.Count * gCount) + 1;
            ws.Range(topRow, 1, topRow + 1, 1).Merge().Value = "Tỉnh / TP";
            int col = 2;
            foreach (var ag in ageList)
            {
                ws.Range(topRow, col, topRow, col + gCount - 1).Merge().Value = ag;
                for (int g = 0; g < gCount; g++) ws.Cell(topRow + 1, col + g).Value = gCols[g].Header.Split(' ')[0];
                col += gCount;
            }
            ws.Range(topRow, totalCols, topRow + 1, totalCols).Merge().Value = "Total";
            StyleHeaderRange(ws, topRow, topRow + 1, 1, totalCols, _ => hex);
        }

        private static void BuildMtct13Sheet(
            IXLWorksheet ws,
            List<BaoCaoChiSoBreakdownRowModel> bdRows,
            List<string> ageList,
            bool portalOrder,
            bool includeNA,
            Dictionary<string, string> anchorMap)
        {
            WriteBackLink(ws, "MTCT1.3 — SỐ KH NHẬN ≥1 CAN THIỆP CBO (5 NHÓM TUỔI × 4 LOẠI CAN THIỆP × GIỚI TÍNH)");
            anchorMap["MTCT1.3"] = "'BD_MTCT1.3_CanThiep'!A3";

            var intervs = new[]
            {
                Tuple.Create("COMM", "1/ Truyền thông"),
                Tuple.Create("COUNS", "2/ Tư vấn cá nhân (+ Chữa lành)"),
                Tuple.Create("REF", "3/ Chuyển gửi"),
                Tuple.Create("ADH", "4/ Hỗ trợ tuân thủ điều trị")
            };
            var gCols = GetGenderCols(portalOrder, includeNA);
            int gCount = gCols.Count;
            int totalCols = 1 + (intervs.Length * gCount) + 1;

            int hdrRow = 3;
            ws.Range(hdrRow, 1, hdrRow + 1, 1).Merge().Value = "Nhóm tuổi (24SANIC211)";
            int col = 2;
            foreach (var iv in intervs)
            {
                ws.Range(hdrRow, col, hdrRow, col + gCount - 1).Merge().Value = iv.Item2;
                for (int g = 0; g < gCount; g++) ws.Cell(hdrRow + 1, col + g).Value = gCols[g].Header.Split(' ')[0];
                col += gCount;
            }
            ws.Range(hdrRow, totalCols, hdrRow + 1, totalCols).Merge().Value = "Tổng KH duy nhất (≥1 CT)";
            StyleHeaderRange(ws, hdrRow, hdrRow + 1, 1, totalCols, _ => "#1F4E78");

            var map13 = bdRows.Where(x => x.ChiSoCode == "MTCT1.3")
                .ToDictionary(x => $"{x.AgeGroup}_{x.CategoryCode}", x => x, StringComparer.OrdinalIgnoreCase);

            int dataStart = hdrRow + 2;
            for (int a = 0; a < ageList.Count; a++)
            {
                int r = dataStart + a;
                ws.Cell(r, 1).Value = ageList[a];
                ws.Cell(r, 1).Style.Font.Bold = true;
                int c = 2;
                foreach (var iv in intervs)
                {
                    map13.TryGetValue($"{ageList[a]}_{iv.Item1}", out var d);
                    for (int g = 0; g < gCount; g++)
                    {
                        var cell = ws.Cell(r, c++);
                        cell.Value = d == null ? 0 : gCols[g].GetNum(d);
                        cell.Style.NumberFormat.Format = "#,##0";
                    }
                }
                map13.TryGetValue($"{ageList[a]}_UNIQ", out var uniq);
                var uCell = ws.Cell(r, totalCols);
                uCell.Value = uniq?.Tong ?? 0;
                uCell.Style.NumberFormat.Format = "#,##0";
                uCell.Style.Font.Bold = true;
                uCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8F9FC");
            }

            WriteSumTotalRow(ws, dataStart + ageList.Count, dataStart, dataStart + ageList.Count - 1, totalCols);
            ApplyTableBorders(ws, hdrRow, dataStart + ageList.Count, 1, totalCols);

            ws.Column(1).Width = 22.0;
            for (int c = 2; c < totalCols; c++) ws.Column(c).Width = 10.5;
            ws.Column(totalCols).Width = 18.0;
            SetupPrintLayout(ws, 4, 1, true);
        }

        private static void BuildProvOrgSheet(
            IXLWorksheet ws,
            List<BaoCaoChiSoBreakdownRowModel> bdRows,
            bool portalOrder,
            Dictionary<string, string> anchorMap)
        {
            WriteBackLink(ws, "BREAKDOWN THEO 6 TỈNH DỰ ÁN (MTCT-KQ1.1, MTCT-KQ1.3, MTCT-KQ2.2, MTCT-KQ4.1)");
            int row = 3;

            // KQ1.1, KQ2.2, KQ4.1 (1D 6 Tỉnh)
            var singleDefs = new[]
            {
                Tuple.Create("MTCT-KQ1.1", "MTCT-KQ1.1 — Số đơn vị (CBO/DNXH) tích cực áp dụng mô hình mới theo 6 Tỉnh", "Số đơn vị"),
                Tuple.Create("MTCT-KQ2.2", "MTCT-KQ2.2 — Số CBO/DNXH được SCDI nâng cao năng lực theo 6 Tỉnh", "Số CBO/DNXH"),
                Tuple.Create("MTCT-KQ4.1", "MTCT-KQ4.1 — Số cơ sở khám chữa bệnh SKTT phối hợp dự án theo 6 Tỉnh", "Số Cơ sở KCB")
            };
            foreach (var def in singleDefs)
            {
                anchorMap[def.Item1] = $"'BD_6Tinh_ToChuc'!A{row}";
                WriteSectionTitle(ws, row++, 2, def.Item2);
                int hdr = row;
                ws.Cell(row, 1).Value = "Tỉnh / TP (24SANIC211)";
                ws.Cell(row, 2).Value = def.Item3;
                StyleHeaderRange(ws, row, row, 1, 2, _ => "#1F4E78");
                row++;

                int dataStart = row;
                foreach (var item in bdRows.Where(x => x.ChiSoCode == def.Item1).OrderBy(x => x.SortOrder))
                {
                    ws.Cell(row, 1).Value = item.ProvinceName;
                    ws.Cell(row, 2).Value = item.Tong ?? 0;
                    ws.Cell(row, 2).Style.NumberFormat.Format = "#,##0";
                    row++;
                }
                WriteSumTotalRow(ws, row, dataStart, row - 1, 2);
                ApplyTableBorders(ws, hdr, row, 1, 2);
                row += 2;
            }

            // KQ1.3 (6 Tỉnh x Giới tính)
            var gCols = GetGenderCols(portalOrder, false);
            int totalCols = 2 + gCols.Count;
            anchorMap["MTCT-KQ1.3"] = $"'BD_6Tinh_ToChuc'!A{row}";
            WriteSectionTitle(ws, row++, totalCols, "MTCT-KQ1.3 — Số chuyên gia y tế tham gia xây dựng mô hình (6 Tỉnh × Giới tính)");
            int hdr13 = row;
            WriteBlockHeader(ws, row++, "Tỉnh / TP", gCols, true, "#2F5597");
            int start13 = row;
            foreach (var item in bdRows.Where(x => x.ChiSoCode == "MTCT-KQ1.3").OrderBy(x => x.SortOrder))
            {
                ws.Cell(row, 1).Value = item.ProvinceName;
                for (int g = 0; g < gCols.Count; g++)
                {
                    ws.Cell(row, 2 + g).Value = gCols[g].GetNum(item);
                    ws.Cell(row, 2 + g).Style.NumberFormat.Format = "#,##0";
                }
                string lastColLet = XLHelper.GetColumnLetterFromNumber(totalCols - 1);
                ws.Cell(row, totalCols).FormulaA1 = $"=SUM(B{row}:{lastColLet}{row})";
                ws.Cell(row, totalCols).Style.NumberFormat.Format = "#,##0";
                ws.Cell(row, totalCols).Style.Font.Bold = true;
                row++;
            }
            WriteSumTotalRow(ws, row, start13, row - 1, totalCols);
            ApplyTableBorders(ws, hdr13, row, 1, totalCols);

            ws.Column(1).Width = 28.0;
            for (int c = 2; c <= totalCols; c++) ws.Column(c).Width = 16.0;
            SetupPrintLayout(ws, 2, 1, false);
        }

        private static void BuildKq3Sheet(
            IXLWorksheet ws,
            List<BaoCaoChiSoBreakdownRowModel> bdRows,
            bool portalOrder,
            Dictionary<string, string> anchorMap)
        {
            WriteBackLink(ws, "MTCT-KQ3.1 & MTCT-KQ3.2 — CAN THIỆP CƠ BẢN VÀ CAN THIỆP CHỮA LÀNH");
            int row = 3;
            var gCols = GetGenderCols(portalOrder, false);
            int cols31 = 2 + gCols.Count;

            // KQ3.1 (Lượt & KH)
            anchorMap["MTCT-KQ3.1"] = $"'BD_CanThiep_KQ3'!A{row}";
            var kq31Defs = new[]
            {
                Tuple.Create("MTCT-KQ3.1_LUOT", "MTCT-KQ3.1 (Bảng chính - Số lượt): 5 Loại can thiệp TCV × Giới tính"),
                Tuple.Create("MTCT-KQ3.1_KH",   "MTCT-KQ3.1 (Tham chiếu - Số KH duy nhất): 5 Loại can thiệp TCV × Giới tính")
            };
            foreach (var def in kq31Defs)
            {
                WriteSectionTitle(ws, row++, cols31, def.Item2);
                int hdr = row;
                WriteBlockHeader(ws, row++, "Loại can thiệp (MH interventions)", gCols, true, "#1F4E78");
                int start = row;
                foreach (var item in bdRows.Where(x => x.ChiSoCode == def.Item1).OrderBy(x => x.SortOrder))
                {
                    ws.Cell(row, 1).Value = item.CategoryName;
                    for (int g = 0; g < gCols.Count; g++)
                    {
                        ws.Cell(row, 2 + g).Value = gCols[g].GetNum(item);
                        ws.Cell(row, 2 + g).Style.NumberFormat.Format = "#,##0";
                    }
                    string lastColLet = XLHelper.GetColumnLetterFromNumber(cols31 - 1);
                    ws.Cell(row, cols31).FormulaA1 = $"=SUM(B{row}:{lastColLet}{row})";
                    ws.Cell(row, cols31).Style.NumberFormat.Format = "#,##0";
                    ws.Cell(row, cols31).Style.Font.Bold = true;
                    row++;
                }
                WriteSumTotalRow(ws, row, start, row - 1, cols31);
                ApplyTableBorders(ws, hdr, row, 1, cols31);
                row += 2;
            }

            // KQ3.2 (Rows = Gender, Cols = Art-based, Healing circles, Others, Total)
            anchorMap["MTCT-KQ3.2"] = $"'BD_CanThiep_KQ3'!A{row}";
            int cols32 = 5;
            var kq32Defs = new[]
            {
                Tuple.Create("MTCT-KQ3.2_LUOT", "MTCT-KQ3.2 (Bảng chính - Số lượt): Giới tính × 3 Loại can thiệp chữa lành"),
                Tuple.Create("MTCT-KQ3.2_KH",   "MTCT-KQ3.2 (Tham chiếu - Số KH duy nhất): Giới tính × 3 Loại can thiệp chữa lành")
            };
            foreach (var def in kq32Defs)
            {
                WriteSectionTitle(ws, row++, cols32, def.Item2);
                int hdr = row;
                ws.Cell(row, 1).Value = "Giới tính (Gender)";
                ws.Cell(row, 2).Value = "Sinh hoạt nghệ thuật (Art-based)";
                ws.Cell(row, 3).Value = "Vòng tròn chia sẻ (Healing circles)";
                ws.Cell(row, 4).Value = "Các hình thức khác (Others)";
                ws.Cell(row, 5).Value = "Total";
                StyleHeaderRange(ws, row, row, 1, cols32, _ => "#385723");
                row++;

                var subList = bdRows.Where(x => x.ChiSoCode == def.Item1).ToList();
                var art = subList.FirstOrDefault(x => x.CategoryCode == "ART");
                var heal = subList.FirstOrDefault(x => x.CategoryCode == "HEAL");
                var other = subList.FirstOrDefault(x => x.CategoryCode == "OTHER");

                int start = row;
                foreach (var g in gCols)
                {
                    ws.Cell(row, 1).Value = g.Header;
                    ws.Cell(row, 2).Value = art != null ? g.GetNum(art) : 0;
                    ws.Cell(row, 3).Value = heal != null ? g.GetNum(heal) : 0;
                    ws.Cell(row, 4).Value = other != null ? g.GetNum(other) : 0;
                    for (int c = 2; c <= 4; c++) ws.Cell(row, c).Style.NumberFormat.Format = "#,##0";
                    ws.Cell(row, 5).FormulaA1 = $"=SUM(B{row}:D{row})";
                    ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0";
                    ws.Cell(row, 5).Style.Font.Bold = true;
                    row++;
                }
                WriteSumTotalRow(ws, row, start, row - 1, cols32);
                ApplyTableBorders(ws, hdr, row, 1, cols32);
                row += 2;
            }

            ws.Column(1).Width = 38.0;
            for (int c = 2; c <= 5; c++) ws.Column(c).Width = 22.0;
            SetupPrintLayout(ws, 2, 1, false);
        }

        private static void WriteBackLink(IXLWorksheet ws, string sheetTitle)
        {
            var backCell = ws.Cell(1, 1);
            backCell.Value = "← Quay về Tổng hợp";
            backCell.Hyperlink = new XLHyperlink("'Tong_Hop'!A1");
            backCell.Style.Font.Bold = true;
            backCell.Style.Font.FontColor = XLColor.FromHtml("#0563C1");
            backCell.Style.Font.Underline = XLFontUnderlineValues.Single;

            ws.Cell(1, 2).Value = sheetTitle;
            ws.Cell(1, 2).Style.Font.Bold = true;
            ws.Cell(1, 2).Style.Font.FontSize = 12;
            ws.Cell(1, 2).Style.Font.FontColor = XLColor.FromHtml("#1F4E78");
            ws.Row(1).Height = 22;
        }

        private static void WriteSectionTitle(IXLWorksheet ws, int row, int spanCols, string text)
        {
            var rng = ws.Range(row, 1, row, spanCols);
            rng.Merge().Value = text;
            rng.Style.Font.Bold = true;
            rng.Style.Font.FontColor = XLColor.FromHtml("#1F4E78");
            rng.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9E1F2");
            ws.Row(row).Height = 22;
        }

        private static void WriteBlockHeader(IXLWorksheet ws, int row, string firstColTitle, List<GenderColDef> gCols, bool includeTotal, string hex)
        {
            ws.Cell(row, 1).Value = firstColTitle;
            for (int i = 0; i < gCols.Count; i++) ws.Cell(row, 2 + i).Value = gCols[i].Header;
            int totalCols = 1 + gCols.Count + (includeTotal ? 1 : 0);
            if (includeTotal) ws.Cell(row, totalCols).Value = "Total";
            StyleHeaderRange(ws, row, row, 1, totalCols, _ => hex);
        }

        private static void WriteNumericAgeRow(IXLWorksheet ws, int row, string ageLabel, BaoCaoChiSoBreakdownRowModel d, List<GenderColDef> gCols, bool isDenom)
        {
            ws.Cell(row, 1).Value = ageLabel;
            for (int i = 0; i < gCols.Count; i++)
            {
                var cell = ws.Cell(row, 2 + i);
                cell.Value = d == null ? 0 : (isDenom ? gCols[i].GetDen(d) : gCols[i].GetNum(d));
                cell.Style.NumberFormat.Format = "#,##0";
            }
            int totCol = 2 + gCols.Count;
            string lastLet = XLHelper.GetColumnLetterFromNumber(totCol - 1);
            var totCell = ws.Cell(row, totCol);
            totCell.FormulaA1 = $"=SUM(B{row}:{lastLet}{row})";
            totCell.Style.NumberFormat.Format = "#,##0";
            totCell.Style.Font.Bold = true;
            totCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8F9FC");
        }

        private static void WriteSumTotalRow(IXLWorksheet ws, int row, int startRow, int endRow, int totalCols)
        {
            ws.Cell(row, 1).Value = "Total";
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#EAEAEA");
            for (int c = 2; c <= totalCols; c++)
            {
                string colLet = XLHelper.GetColumnLetterFromNumber(c);
                var cell = ws.Cell(row, c);
                cell.FormulaA1 = $"=SUM({colLet}{startRow}:{colLet}{endRow})";
                cell.Style.NumberFormat.Format = "#,##0";
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#EAEAEA");
            }
        }

        private static void StyleHeaderRange(IXLWorksheet ws, int rowFrom, int rowTo, int colFrom, int colTo, Func<int, string> hexByCol)
        {
            for (int r = rowFrom; r <= rowTo; r++)
            {
                ws.Row(r).Height = 22;
                for (int c = colFrom; c <= colTo; c++)
                {
                    var hc = ws.Cell(r, c);
                    hc.Style.Font.Bold = true;
                    hc.Style.Font.FontColor = XLColor.White;
                    hc.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    hc.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    hc.Style.Alignment.WrapText = true;
                    hc.Style.Fill.BackgroundColor = XLColor.FromHtml(hexByCol(c));
                }
            }
        }

        private static void ApplyTableBorders(IXLWorksheet ws, int r1, int r2, int c1, int c2)
        {
            var rng = ws.Range(r1, c1, r2, c2);
            rng.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            rng.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        }

        private static void SetupPrintLayout(IXLWorksheet ws, int freezeRow, int freezeCol, bool landscape)
        {
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.PageOrientation = landscape ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
            ws.PageSetup.FitToPages(1, 0);
            ws.SheetView.FreezeRows(freezeRow);
            ws.SheetView.FreezeColumns(freezeCol);
        }
    }
}
