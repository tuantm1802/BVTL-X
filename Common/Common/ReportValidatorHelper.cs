using System;
using System.Collections.Generic;
using System.Linq;
using Model.ModelExtend;

namespace Common.Common
{
    public static class ReportValidatorHelper
    {
        /// <summary>
        /// VR-01 [BLOCKING]: Kiểm tra cấu trúc tổng bằng các cột thành phần:
        /// - Mode 1 (Quần thể): Tổng = PUD + PLHIV + TG + SW + MSM
        /// - Mode 2 (Giới tính): Tổng = Nam + Nữ
        /// - Mode 3 (Nhóm tuổi): Tổng = 18-25 + 26-35 + >=36
        /// Chặn xuất báo cáo nếu có bất kỳ dòng nào vi phạm.
        /// </summary>
        public static bool ValidateReportArithmetic(IEnumerable<BaoCaoCD45Model> rows, out string errorMessage, int displayMode = 1)
        {
            errorMessage = null;
            if (rows == null) return true;

            foreach (var r in rows)
            {
                // Bỏ qua dòng tiêu đề nhóm Section (Ví dụ: 'I', 'II', 'SEC_I'...)
                if (r.IsBold && (string.IsNullOrEmpty(r.Code) || r.Code.StartsWith("SEC_")))
                {
                    continue;
                }

                // Nếu dòng có STT nhưng không phải tiêu đề nhóm, hoặc có dữ liệu số
                if (!string.IsNullOrEmpty(r.STT) && !r.STT.StartsWith("SEC_"))
                {
                    int tong = r.Tong ?? 0;

                    if (displayMode == 2)
                    {
                        int nam = r.Nam ?? 0;
                        int nu = r.Nu ?? 0;
                        int khac = r.Khac ?? 0;
                        int sumSex = nam + nu + khac;
                        if (tong != sumSex)
                        {
                            errorMessage = $"Vi phạm VR-01 [BLOCKING]: Chỉ tiêu [{r.STT}] '{r.ChiTieu}' có cột Tổng ({tong:N0}) không bằng tổng giới tính ({sumSex:N0} = Nam:{nam} + Nữ:{nu} + Khác:{khac}). Tự động chặn xuất báo cáo.";
                            return false;
                        }
                    }
                    else if (displayMode == 3)
                    {
                        int t1 = r.Tuoi_18_25 ?? 0;
                        int t2 = r.Tuoi_26_35 ?? 0;
                        int t3 = r.Tuoi_Tren35 ?? 0;
                        int sumAge = t1 + t2 + t3;
                        if (tong != sumAge)
                        {
                            errorMessage = $"Vi phạm VR-01 [BLOCKING]: Chỉ tiêu [{r.STT}] '{r.ChiTieu}' có cột Tổng ({tong:N0}) không bằng tổng nhóm tuổi ({sumAge:N0} = 18-25:{t1} + 26-35:{t2} + >=36:{t3}). Tự động chặn xuất báo cáo.";
                            return false;
                        }
                    }
                    else
                    {
                        int p = r.PUD ?? 0;
                        int pl = r.PLHIV ?? 0;
                        int tg = r.TG ?? 0;
                        int sw = r.SW ?? 0;
                        int msm = r.MSM ?? 0;
                        int sum5 = p + pl + tg + sw + msm;

                        if (tong != sum5)
                        {
                            errorMessage = $"Vi phạm VR-01 [BLOCKING]: Chỉ tiêu [{r.STT}] '{r.ChiTieu}' có cột Tổng ({tong:N0}) không bằng tổng 5 cột phân nhóm ({sum5:N0} = PUD:{p} + PLHIV:{pl} + TG:{tg} + SW:{sw} + MSM:{msm}). Tự động chặn xuất báo cáo.";
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Kiểm toán số học (VR-01) cho Báo cáo Chỉ số CD45:
        /// Kiểm tra Tong = sum(KP) = sum(GioiTinh) = sum(Tuoi) cho các dòng cấp Khách hàng (PCT, MAIN, SUB có KP/Tuổi),
        /// và Tong = Nam + Nu + Khac cho các dòng TCV.
        /// Đồng thời kiểm tra Tử số <= Mẫu số trên các dòng PCT.
        /// </summary>
        public static bool ValidateChiSoReportArithmetic(IEnumerable<BaoCaoChiSoCD45Model> rows, out string errorMessage)
        {
            errorMessage = null;
            if (rows == null) return true;

            foreach (var r in rows)
            {
                if (r.RowType == "SEC" || r.RowType == "ORG" || r.Tong == null) continue;

                int tong = r.Tong ?? 0;

                if (r.RowType == "TCV")
                {
                    int sumSex = (r.Nam ?? 0) + (r.Nu ?? 0) + (r.Khac ?? 0);
                    if (tong != sumSex)
                    {
                        errorMessage = $"Vi phạm VR-01 [Chỉ số TCV]: [{r.Code}] Tổng ({tong}) != Nam + Nữ + Khác ({sumSex}).";
                        return false;
                    }
                    continue;
                }

                // Các dòng cấp Khách hàng (PCT, MAIN, SUB có phân tách)
                if (r.PUD.HasValue || r.PLHIV.HasValue || r.TG.HasValue || r.SW.HasValue || r.MSM.HasValue)
                {
                    int sumKp = (r.PUD ?? 0) + (r.PLHIV ?? 0) + (r.TG ?? 0) + (r.SW ?? 0) + (r.MSM ?? 0);
                    if (tong != sumKp)
                    {
                        errorMessage = $"Vi phạm VR-01 [Nhóm KP]: [{r.Code}] Tổng ({tong}) != Tổng 5 nhóm KP ({sumKp}).";
                        return false;
                    }
                }

                if (r.Nam.HasValue || r.Nu.HasValue || r.Khac.HasValue)
                {
                    int sumSex = (r.Nam ?? 0) + (r.Nu ?? 0) + (r.Khac ?? 0);
                    if (tong != sumSex)
                    {
                        errorMessage = $"Vi phạm VR-01 [Giới tính]: [{r.Code}] Tổng ({tong}) != Nam + Nữ + Khác ({sumSex}).";
                        return false;
                    }
                }

                if (r.Tuoi_18_25.HasValue || r.Tuoi_26_35.HasValue || r.Tuoi_Tren35.HasValue)
                {
                    int sumAge = (r.Tuoi_18_25 ?? 0) + (r.Tuoi_26_35 ?? 0) + (r.Tuoi_Tren35 ?? 0);
                    if (tong != sumAge)
                    {
                        errorMessage = $"Vi phạm VR-01 [Nhóm tuổi]: [{r.Code}] Tổng ({tong}) != Tổng 3 nhóm tuổi ({sumAge}).";
                        return false;
                    }
                }

                if (r.RowType == "PCT" && r.Denom_Tong.HasValue && tong > r.Denom_Tong.Value)
                {
                    errorMessage = $"Vi phạm Cohort [{r.Code}]: Tử số ({tong}) lớn hơn Mẫu số ({r.Denom_Tong.Value}).";
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Kiểm toán đối khớp tổng giữa Bảng chính (v2.0 theo Giới tính) và các ma trận Breakdown chi tiết.
        /// </summary>
        public static bool ValidateChiSoBreakdownReconciliation(
            IEnumerable<BaoCaoChiSoCD45Model> summaryRows,
            IEnumerable<BaoCaoChiSoBreakdownRowModel> breakdownRows,
            out string errorMessage)
        {
            errorMessage = null;
            if (summaryRows == null || breakdownRows == null) return true;

            var summaryMap = summaryRows.Where(x => !string.IsNullOrEmpty(x.Code))
                .ToDictionary(x => x.Code, x => x, StringComparer.OrdinalIgnoreCase);
            var bdList = breakdownRows.ToList();

            string[] directCodes = { "MTCT1.1", "MTCT1.2", "MTCT1.4", "MTCT1.5", "MTCT-KQ1.1", "MTCT-KQ2.2", "MTCT-KQ4.1", "MTCT-KQ4.2", "MTCT-KQ4.3", "MTCT-KQ4.4" };
            foreach (var code in directCodes)
            {
                if (!summaryMap.TryGetValue(code, out var s) || !s.Tong.HasValue) continue;
                var rows = bdList.Where(b => string.Equals(b.ChiSoCode, code, StringComparison.OrdinalIgnoreCase)).ToList();
                if (rows.Count == 0) continue;

                int bdSum = rows.Sum(b => b.Tong ?? 0);
                // Riêng MTCT-KQ4.1 có thể một CSYT tiếp nhận KH từ 2 nguồn tỉnh nên Tổng <= Tổng các tỉnh (thực tế khớp 100%)
                if (code != "MTCT-KQ4.1" && s.Tong.Value != bdSum)
                {
                    errorMessage = $"Lệch đối khớp Breakdown [{code}]: Bảng chính ({s.Tong.Value}) != Tổng Breakdown ({bdSum}).";
                    return false;
                }
            }

            if (summaryMap.TryGetValue("MTCT1.3", out var s13) && s13.Tong.HasValue)
            {
                var uniq13 = bdList.Where(b => b.ChiSoCode == "MTCT1.3" && b.CategoryCode == "UNIQ").Sum(b => b.Tong ?? 0);
                if (s13.Tong.Value != uniq13)
                {
                    errorMessage = $"Lệch đối khớp Breakdown [MTCT1.3]: Bảng chính ({s13.Tong.Value}) != Tổng KH duy nhất ({uniq13}).";
                    return false;
                }
            }

            if (summaryMap.TryGetValue("MTCT-KQ3.1", out var s31) && s31.Tong.HasValue)
            {
                var sum31 = bdList.Where(b => b.ChiSoCode == "MTCT-KQ3.1_LUOT").Sum(b => b.Tong ?? 0);
                if (s31.Tong.Value != sum31)
                {
                    errorMessage = $"Lệch đối khớp Breakdown [MTCT-KQ3.1]: Bảng chính ({s31.Tong.Value}) != Tổng lượt Breakdown ({sum31}).";
                    return false;
                }
            }

            if (summaryMap.TryGetValue("MTCT-KQ3.2", out var s32) && s32.Tong.HasValue)
            {
                var sum32 = bdList.Where(b => b.ChiSoCode == "MTCT-KQ3.2_LUOT").Sum(b => b.Tong ?? 0);
                if (s32.Tong.Value != sum32)
                {
                    errorMessage = $"Lệch đối khớp Breakdown [MTCT-KQ3.2]: Bảng chính ({s32.Tong.Value}) != Tổng lượt Breakdown ({sum32}).";
                    return false;
                }
            }

            return true;
        }
    }
}
