-- ============================================================================
-- SCRIPT NÂNG CẤP BÁO CÁO CHỈ SỐ DỰ ÁN DREAMH (CD45) - PHIÊN BẢN 2.0
-- Yêu cầu mới (Bao_cao_chi_so_v2.0.xlsx / Portal 24SANIC211):
--   1. Phân nhóm tuổi chuẩn 5 nhóm + N/A: 18-24, 25-35, 36-45, 46-55, 56+, N/A
--   2. Bổ sung 18 tham số CFG_KQ1_3_{TINH}_{GT} (6 Tỉnh x 3 Giới tính) & CFG_KQ5_2
--   3. Cập nhật SP_CD45_GetBaoCaoChiSo (giữ tương thích, bổ sung KQ1.3 theo Giới & 5 nhóm tuổi)
--   4. Tạo mới SP_CD45_GetBaoCaoChiSo_Breakdown trả về ma trận chi tiết theo đúng 13 ảnh mẫu
--   5. Mở rộng SP_CD45_GetBaoCaoChiSo_DrillDown lọc theo 5 nhóm tuổi mới, 6 Tỉnh & Loại can thiệp
-- An toàn tuyệt đối: Không ảnh hưởng đến các báo cáo/module khác đang chạy ổn định.
-- ============================================================================

SET NOCOUNT ON;

-- 1. Seed 18 tham số ma trận MTCT-KQ1.3 (6 Tỉnh x 3 Giới tính) và CFG_KQ5_2
;WITH SeedPeriods AS (
    SELECT 2026 AS NAM, '6T' AS MA_KY
    UNION ALL SELECT 2026, '12T'
    UNION ALL SELECT 2026, 'ALL'
),
SeedParamsV2 AS (
    -- MTCT-KQ1.3: Chuyên gia y tế theo 6 Tỉnh x Giới tính (Khác / Nữ / Nam) - tổng seed mặc định = 30
    SELECT 'CFG_KQ1_3_HNO_NAM'  AS MA_THAM_SO, 'MTCT-KQ1.3' AS CHI_SO_CODE, N'Chuyên gia y tế - Hà Nội (Nam)' AS TEN_THAM_SO, 5 AS GIA_TRI, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)' AS GHI_CHU, 21 AS SORT_ORDER
    UNION ALL SELECT 'CFG_KQ1_3_HNO_NU',   'MTCT-KQ1.3', N'Chuyên gia y tế - Hà Nội (Nữ)', 3, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 22
    UNION ALL SELECT 'CFG_KQ1_3_HNO_KHAC', 'MTCT-KQ1.3', N'Chuyên gia y tế - Hà Nội (Khác)', 0, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 23
    UNION ALL SELECT 'CFG_KQ1_3_HPG_NAM',  'MTCT-KQ1.3', N'Chuyên gia y tế - Hải Phòng (Nam)', 3, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 24
    UNION ALL SELECT 'CFG_KQ1_3_HPG_NU',   'MTCT-KQ1.3', N'Chuyên gia y tế - Hải Phòng (Nữ)', 2, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 25
    UNION ALL SELECT 'CFG_KQ1_3_HPG_KHAC', 'MTCT-KQ1.3', N'Chuyên gia y tế - Hải Phòng (Khác)', 0, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 26
    UNION ALL SELECT 'CFG_KQ1_3_HCM_NAM',  'MTCT-KQ1.3', N'Chuyên gia y tế - TP. Hồ Chí Minh (Nam)', 4, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 27
    UNION ALL SELECT 'CFG_KQ1_3_HCM_NU',   'MTCT-KQ1.3', N'Chuyên gia y tế - TP. Hồ Chí Minh (Nữ)', 3, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 28
    UNION ALL SELECT 'CFG_KQ1_3_HCM_KHAC', 'MTCT-KQ1.3', N'Chuyên gia y tế - TP. Hồ Chí Minh (Khác)', 0, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 29
    UNION ALL SELECT 'CFG_KQ1_3_NAN_NAM',  'MTCT-KQ1.3', N'Chuyên gia y tế - Nghệ An (Nam)', 2, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 30
    UNION ALL SELECT 'CFG_KQ1_3_NAN_NU',   'MTCT-KQ1.3', N'Chuyên gia y tế - Nghệ An (Nữ)', 2, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 31
    UNION ALL SELECT 'CFG_KQ1_3_NAN_KHAC', 'MTCT-KQ1.3', N'Chuyên gia y tế - Nghệ An (Khác)', 0, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 32
    UNION ALL SELECT 'CFG_KQ1_3_NBI_NAM',  'MTCT-KQ1.3', N'Chuyên gia y tế - Ninh Bình (Nam)', 2, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 33
    UNION ALL SELECT 'CFG_KQ1_3_NBI_NU',   'MTCT-KQ1.3', N'Chuyên gia y tế - Ninh Bình (Nữ)', 1, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 34
    UNION ALL SELECT 'CFG_KQ1_3_NBI_KHAC', 'MTCT-KQ1.3', N'Chuyên gia y tế - Ninh Bình (Khác)', 0, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 35
    UNION ALL SELECT 'CFG_KQ1_3_HYE_NAM',  'MTCT-KQ1.3', N'Chuyên gia y tế - Thái Bình / Hưng Yên (Nam)', 2, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 36
    UNION ALL SELECT 'CFG_KQ1_3_HYE_NU',   'MTCT-KQ1.3', N'Chuyên gia y tế - Thái Bình / Hưng Yên (Nữ)', 1, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 37
    UNION ALL SELECT 'CFG_KQ1_3_HYE_KHAC', 'MTCT-KQ1.3', N'Chuyên gia y tế - Thái Bình / Hưng Yên (Khác)', 0, N'6 Tỉnh x Giới tính (MTCT-KQ1.3)', 38
    UNION ALL SELECT 'CFG_KQ5_2',          'MTCT-KQ5.2', N'Tổng số đối tác / các bên liên quan tham gia đóng góp, phản hồi dự án', 0, N'Nhập tổng trực tiếp (v2.0 không cần breakdown TW/ĐP)', 12
)
INSERT INTO dbo.CD45_CHI_SO_DU_AN_CONFIG (NAM, MA_KY, MA_THAM_SO, CHI_SO_CODE, TEN_THAM_SO, GIA_TRI, GHI_CHU, SORT_ORDER, UPDATED_AT, UPDATED_BY)
SELECT p.NAM, p.MA_KY, s.MA_THAM_SO, s.CHI_SO_CODE, s.TEN_THAM_SO, s.GIA_TRI, s.GHI_CHU, s.SORT_ORDER, GETDATE(), 'SYSTEM_SEED_V2'
FROM SeedPeriods p
CROSS JOIN SeedParamsV2 s
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.CD45_CHI_SO_DU_AN_CONFIG c
    WHERE c.NAM = p.NAM AND c.MA_KY = p.MA_KY AND c.MA_THAM_SO = s.MA_THAM_SO
);
GO

-- ============================================================================
-- 2. CẬP NHẬT SP_CD45_GetBaoCaoChiSo (Bảng chính v2.0 + giữ tương thích model)
-- ============================================================================
CREATE OR ALTER PROC dbo.SP_CD45_GetBaoCaoChiSo
    @FromDate     DATE         = NULL,
    @ToDate       DATE         = NULL,
    @CityCode     VARCHAR(100) = NULL,
    @MaNhom       VARCHAR(100) = NULL,
    @IsCumulative BIT          = 1,
    @Nam          INT          = NULL,
    @MaKy         VARCHAR(20)  = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @EffFromDate DATE = CASE WHEN @IsCumulative = 1 THEN NULL ELSE @FromDate END;
    DECLARE @RefYear INT = YEAR(ISNULL(@ToDate, GETDATE()));
    DECLARE @CfgYear INT = ISNULL(@Nam, YEAR(ISNULL(@ToDate, GETDATE())));
    DECLARE @CfgKy VARCHAR(20) = CASE
        WHEN @MaKy IN ('6T', '12T', 'ALL') THEN @MaKy
        WHEN @IsCumulative = 1 AND @FromDate IS NULL THEN 'ALL'
        ELSE '12T'
    END;
    DECLARE @IsNationalScope BIT = CASE WHEN (NULLIF(LTRIM(RTRIM(@CityCode)), '') IS NULL AND NULLIF(LTRIM(RTRIM(@MaNhom)), '') IS NULL) THEN 1 ELSE 0 END;
    DECLARE @HasGroupFilter BIT = CASE WHEN NULLIF(LTRIM(RTRIM(@MaNhom)), '') IS NOT NULL THEN 1 ELSE 0 END;

    -- Resolve biến thể mã nhóm CBO
    DECLARE @Var_MaNhomStd VARCHAR(50) = @MaNhom;
    DECLARE @Var_MaNhomMap VARCHAR(50) = @MaNhom;
    IF @MaNhom IS NOT NULL AND @MaNhom <> ''
    BEGIN
        SELECT TOP 1 @Var_MaNhomStd = manhom_tbh, @Var_MaNhomMap = manhom_tbh_map
        FROM dbo.BVTL_NHOM_TBH
        WHERE manhom_tbh = @MaNhom OR manhom_tbh_map = @MaNhom;
    END

    -- Resolve @CityCode mapping (34 tỉnh mới / 63 tỉnh cũ)
    DECLARE @MappedCityCodes TABLE (Code VARCHAR(10));
    IF @CityCode IS NOT NULL AND @CityCode <> ''
    BEGIN
        INSERT INTO @MappedCityCodes(Code)
        SELECT DISTINCT m.OldCityCode
        FROM STRING_SPLIT(@CityCode, ',') s
        JOIN dbo.BVTL_MAP_TINH_CU_MOI m ON LTRIM(RTRIM(s.value)) = m.NewCityCode
        UNION
        SELECT DISTINCT LTRIM(RTRIM(s.value))
        FROM STRING_SPLIT(@CityCode, ',') s
        WHERE NOT EXISTS (SELECT 1 FROM dbo.BVTL_MAP_TINH_CU_MOI m WHERE m.NewCityCode = LTRIM(RTRIM(s.value)))
          AND LTRIM(RTRIM(s.value)) <> '';
    END

    -- Chuẩn hóa giới tính (1=Nam, 2=Nữ, 3=Khác/N/A) và nhóm tuổi chuẩn v2.0
    SELECT
        kh.RECORD_ID,
        kh.CITY_CODE,
        CASE
            WHEN kh.CITY_CODE IN ('HDU', 'HPG') THEN 'HPG'
            WHEN kh.CITY_CODE IN ('BDU', 'VTB', 'HCM') THEN 'HCM'
            WHEN kh.CITY_CODE IN ('HNA', 'NDH', 'NBI') THEN 'NBI'
            WHEN kh.CITY_CODE IN ('TBH', 'HYE') THEN 'HYE'
            ELSE kh.CITY_CODE
        END AS PROV6,
        kh.MA_NHOM,
        kh.REDCAP_DAG,
        kh.DOI_TUONG,
        kh.NGAY_THAM_GIA,
        CASE
            WHEN kh.GIOI_TINH_TU_XD IN (3, 4) OR kh.GIOI_TINH_KHAI_SINH = 3 THEN 3
            WHEN kh.GIOI_TINH_TU_XD = 1 OR (kh.GIOI_TINH_TU_XD IS NULL AND kh.GIOI_TINH_KHAI_SINH = 1) THEN 1
            WHEN kh.GIOI_TINH_TU_XD = 2 OR (kh.GIOI_TINH_TU_XD IS NULL AND kh.GIOI_TINH_KHAI_SINH = 2) THEN 2
            ELSE 3
        END AS GIOI_TINH,
        CASE
            WHEN kh.NAM_SINH IS NULL OR kh.NAM_SINH < 1900 OR kh.NAM_SINH > @RefYear OR (@RefYear - kh.NAM_SINH) < 18 THEN 9
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 18 AND 24 THEN 1
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 25 AND 35 THEN 2
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 36 AND 45 THEN 3
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 46 AND 55 THEN 4
            ELSE 5
        END AS AGE_GRP5
    INTO #TmpKH
    FROM dbo.CD45_KH kh
    WHERE (@CityCode IS NULL OR @CityCode = '' OR kh.CITY_CODE IN (SELECT Code FROM @MappedCityCodes))
      AND (@MaNhom IS NULL OR @MaNhom = '' OR kh.MA_NHOM IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom) OR kh.REDCAP_DAG IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom))
      AND kh.COMPLETE_STATUS = '2';

    CREATE CLUSTERED INDEX IX_TmpKH_RecId ON #TmpKH(RECORD_ID);

    CREATE TABLE #Res (
        SortOrder INT IDENTITY(1,1),
        STT NVARCHAR(20),
        Code NVARCHAR(50),
        ChiTieu NVARCHAR(500),
        DonVi NVARCHAR(50),
        RowType VARCHAR(20),
        ParentCode NVARCHAR(50),
        Tong INT NULL,
        PUD INT NULL,
        PLHIV INT NULL,
        TG INT NULL,
        SW INT NULL,
        MSM INT NULL,
        Nam INT NULL,
        Nu INT NULL,
        Khac INT NULL,
        Tuoi_18_25 INT NULL,
        Tuoi_26_35 INT NULL,
        Tuoi_Tren35 INT NULL,
        Denom_Tong INT NULL,
        Denom_PUD INT NULL,
        Denom_PLHIV INT NULL,
        Denom_TG INT NULL,
        Denom_SW INT NULL,
        Denom_MSM INT NULL,
        Denom_Nam INT NULL,
        Denom_Nu INT NULL,
        Denom_Khac INT NULL,
        Denom_Tuoi_18_25 INT NULL,
        Denom_Tuoi_26_35 INT NULL,
        Denom_Tuoi_Tren35 INT NULL,
        NguonDuLieu NVARCHAR(500),
        GhiChu NVARCHAR(500),
        IsBold BIT DEFAULT 0,
        IndentLevel INT DEFAULT 0,
        CanDrillDown BIT DEFAULT 0
    );

    -- A. Tập KH tiếp cận (F1)
    SELECT DISTINCT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #Cohort_Approach
    FROM #TmpKH kh
    WHERE (
        @IsCumulative = 1
        AND (@ToDate IS NULL OR kh.NGAY_THAM_GIA IS NULL OR kh.NGAY_THAM_GIA <= @ToDate)
    )
    OR (
        @IsCumulative = 0
        AND (
            ((@EffFromDate IS NULL OR kh.NGAY_THAM_GIA >= @EffFromDate) AND (@ToDate IS NULL OR kh.NGAY_THAM_GIA <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_HOAT_DONG h WHERE h.RECORD_ID = kh.RECORD_ID AND h.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_QST q WHERE q.RECORD_ID = kh.RECORD_ID AND q.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_CHAN_DOAN c WHERE c.RECORD_ID = kh.RECORD_ID AND c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L1 t1 WHERE t1.RECORD_ID = kh.RECORD_ID AND t1.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t1.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t1.NGAY_TU_VAN <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L2 t2 WHERE t2.RECORD_ID = kh.RECORD_ID AND t2.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t2.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t2.NGAY_TU_VAN <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = kh.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_HO_TRO_XH xh WHERE xh.RECORD_ID = kh.RECORD_ID AND xh.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR xh.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR xh.NGAY_HO_TRO <= @ToDate))
        )
    );

    -- B. Tập KH Truyền thông (F2 LOAI_DV = 1)
    SELECT DISTINCT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #Cohort_TruyenThong
    FROM #Cohort_Approach kh
    INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
    WHERE h.COMPLETE_STATUS = '2' AND h.LOAI_DV = 1
      AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate)
      AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate);

    -- C. Tập KH Sàng lọc QST (F3)
    SELECT DISTINCT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #Cohort_QST
    FROM #Cohort_Approach kh
    INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
    WHERE q.COMPLETE_STATUS = '2'
      AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate)
      AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate);

    -- D. Tập KH MTCT1.3 (QST ∩ ít nhất 1 trong 4 can thiệp CBO: Truyền thông, Tư vấn+Chữa lành, Chuyển gửi F6, Hỗ trợ tuân thủ F5)
    SELECT DISTINCT q.RECORD_ID, q.DOI_TUONG, q.GIOI_TINH, q.AGE_GRP5
    INTO #Cohort_MTCT13_All
    FROM #Cohort_QST q
    WHERE EXISTS (SELECT 1 FROM dbo.CD45_HOAT_DONG h WHERE h.RECORD_ID = q.RECORD_ID AND h.COMPLETE_STATUS = '2' AND h.LOAI_DV IN (1, 2, 3, 4) AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate))
       OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L1 t1 WHERE t1.RECORD_ID = q.RECORD_ID AND t1.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t1.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t1.NGAY_TU_VAN <= @ToDate))
       OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L2 t2 WHERE t2.RECORD_ID = q.RECORD_ID AND t2.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t2.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t2.NGAY_TU_VAN <= @ToDate))
       OR EXISTS (SELECT 1 FROM dbo.CD45_CHAN_DOAN c WHERE c.RECORD_ID = q.RECORD_ID AND c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate))
       OR EXISTS (SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = q.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate));

    -- E. Tập KH QST Dương tính Mức 1 & 2 và Đã khám F6 (MTCT1.4)
    SELECT DISTINCT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #Cohort_QST_Pos
    FROM #TmpKH kh
    INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
    WHERE q.COMPLETE_STATUS = '2' AND q.MUC_QST IN (1, 2)
      AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate)
      AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate);

    SELECT DISTINCT p.RECORD_ID, p.DOI_TUONG, p.GIOI_TINH, p.AGE_GRP5
    INTO #Cohort_QST_Pos_F6
    FROM #Cohort_QST_Pos p
    INNER JOIN dbo.CD45_CHAN_DOAN c ON p.RECORD_ID = c.RECORD_ID
    WHERE c.COMPLETE_STATUS = '2' AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate);

    -- F. Tập KH đang điều trị có Phiếu F5 (MTCT1.5)
    ;WITH CTE_F5_Ranked AS (
        SELECT
            kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5, tt.TINH_TRANG_SKTT,
            ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY tt.NGAY_HO_TRO DESC, ISNULL(tt.REPEAT_INSTANCE, 1) DESC, tt.ID DESC) AS rn
        FROM #TmpKH kh
        INNER JOIN dbo.CD45_TUAN_THU tt ON kh.RECORD_ID = tt.RECORD_ID
        WHERE tt.COMPLETE_STATUS = '2'
          AND ISNULL(tt.HINH_THUC_DIEU_TRI, 0) IN (1, 2, 3, 5)
          AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate)
          AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate)
    )
    SELECT RECORD_ID, DOI_TUONG, GIOI_TINH, AGE_GRP5, TINH_TRANG_SKTT
    INTO #Cohort_F5_Latest
    FROM CTE_F5_Ranked
    WHERE rn = 1;

    -- Đọc cấu hình từ CD45_CHI_SO_DU_AN_CONFIG
    DECLARE @Cfg_GF_Denom INT = 0, @Cfg_KQ1_1_Override INT = 0, @Cfg_KQ1_3_Legacy INT = 30,
            @Cfg_KQ5_1 INT = 9, @Cfg_KQ5_2 INT = 0, @Cfg_KQ5_2_TW INT = 0, @Cfg_KQ5_2_DP INT = 0,
            @Cfg_KQ5_2_YT INT = 0, @Cfg_KQ5_2_CQ INT = 0, @Cfg_KQ5_2_CA INT = 0, @Cfg_KQ5_2_HT INT = 0,
            @Cfg_KQ5_3 INT = 0;
    DECLARE @KQ13_Nam INT = 0, @KQ13_Nu INT = 0, @KQ13_Khac INT = 0, @KQ13_MatrixSum INT = 0;

    DECLARE @ResolvedCfgYear INT = (SELECT TOP 1 NAM FROM dbo.CD45_CHI_SO_DU_AN_CONFIG WHERE MA_KY = @CfgKy ORDER BY CASE WHEN NAM = @CfgYear THEN 0 ELSE 1 END, NAM DESC);
    IF @ResolvedCfgYear IS NOT NULL
    BEGIN
        SELECT
            @Cfg_GF_Denom       = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_GF_DENOM' THEN GIA_TRI END), 0),
            @Cfg_KQ1_1_Override = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ1_1_OVERRIDE' THEN GIA_TRI END), 0),
            @Cfg_KQ1_3_Legacy   = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ1_3' THEN GIA_TRI END), 30),
            @Cfg_KQ5_1          = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ5_1' THEN GIA_TRI END), 9),
            @Cfg_KQ5_2          = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ5_2' THEN GIA_TRI END), 0),
            @Cfg_KQ5_2_TW       = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ5_2_TW' THEN GIA_TRI END), 0),
            @Cfg_KQ5_2_DP       = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ5_2_DP' THEN GIA_TRI END), 0),
            @Cfg_KQ5_2_YT       = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ5_2_YT' THEN GIA_TRI END), 0),
            @Cfg_KQ5_2_CQ       = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ5_2_CQ' THEN GIA_TRI END), 0),
            @Cfg_KQ5_2_CA       = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ5_2_CA' THEN GIA_TRI END), 0),
            @Cfg_KQ5_2_HT       = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ5_2_HT' THEN GIA_TRI END), 0),
            @Cfg_KQ5_3          = ISNULL(MAX(CASE WHEN MA_THAM_SO = 'CFG_KQ5_3' THEN GIA_TRI END), 0)
        FROM dbo.CD45_CHI_SO_DU_AN_CONFIG
        WHERE NAM = @ResolvedCfgYear AND MA_KY = @CfgKy;

        -- Cộng tổng MTCT-KQ1.3 theo 6 Tỉnh (tôn trọng bộ lọc @CityCode nếu có)
        DECLARE @FilterProv6 TABLE (ProvCode VARCHAR(10));
        IF @CityCode IS NULL OR @CityCode = ''
            INSERT INTO @FilterProv6 VALUES ('HNO'),('HPG'),('HCM'),('NAN'),('NBI'),('HYE');
        ELSE
            INSERT INTO @FilterProv6
            SELECT DISTINCT CASE
                WHEN Code IN ('HDU','HPG') THEN 'HPG'
                WHEN Code IN ('BDU','VTB','HCM') THEN 'HCM'
                WHEN Code IN ('HNA','NDH','NBI') THEN 'NBI'
                WHEN Code IN ('TBH','HYE') THEN 'HYE'
                ELSE Code END
            FROM @MappedCityCodes;

        SELECT
            @KQ13_Nam  = ISNULL(SUM(CASE WHEN c.MA_THAM_SO = 'CFG_KQ1_3_' + p.ProvCode + '_NAM'  THEN ISNULL(c.GIA_TRI, 0) ELSE 0 END), 0),
            @KQ13_Nu   = ISNULL(SUM(CASE WHEN c.MA_THAM_SO = 'CFG_KQ1_3_' + p.ProvCode + '_NU'   THEN ISNULL(c.GIA_TRI, 0) ELSE 0 END), 0),
            @KQ13_Khac = ISNULL(SUM(CASE WHEN c.MA_THAM_SO = 'CFG_KQ1_3_' + p.ProvCode + '_KHAC' THEN ISNULL(c.GIA_TRI, 0) ELSE 0 END), 0)
        FROM dbo.CD45_CHI_SO_DU_AN_CONFIG c
        INNER JOIN @FilterProv6 p ON c.MA_THAM_SO IN ('CFG_KQ1_3_' + p.ProvCode + '_NAM', 'CFG_KQ1_3_' + p.ProvCode + '_NU', 'CFG_KQ1_3_' + p.ProvCode + '_KHAC')
        WHERE c.NAM = @ResolvedCfgYear AND c.MA_KY = @CfgKy AND c.CHI_SO_CODE = 'MTCT-KQ1.3';

        SET @KQ13_MatrixSum = @KQ13_Nam + @KQ13_Nu + @KQ13_Khac;
    END

    -- =========================================================================
    -- NHÓM I: CÁC CHỈ SỐ MỤC TIÊU CỤ THỂ (MTCT1.1 - MTCT1.5)
    -- =========================================================================
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, IsBold, IndentLevel)
    VALUES ('I', 'SEC_I', N'NHÓM I: CÁC CHỈ SỐ MỤC TIÊU CỤ THỂ (MTCT1.1 – MTCT1.5)', '', 'SEC', 1, 0);

    DECLARE @App_T INT,@App_P INT,@App_PL INT,@App_TG INT,@App_SW INT,@App_M INT,@App_Nam INT,@App_Nu INT,@App_Khac INT,@App_T1 INT,@App_T2 INT,@App_T3 INT;
    SELECT @App_T=COUNT(*),
           @App_P=ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           @App_PL=ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           @App_TG=ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           @App_SW=ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           @App_M=ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           @App_Nam=ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           @App_Nu=ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           @App_Khac=ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           @App_T1=ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           @App_T2=ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           @App_T3=ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0)
    FROM #Cohort_Approach;

    -- 1. MTCT1.1
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode,
                      Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
                      Denom_Tong, Denom_PUD, Denom_PLHIV, Denom_TG, Denom_SW, Denom_MSM,
                      Denom_Nam, Denom_Nu, Denom_Khac, Denom_Tuoi_18_25, Denom_Tuoi_26_35, Denom_Tuoi_Tren35,
                      NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '1', 'MTCT1.1',
           N'Tỷ lệ KH được tiếp cận, được nâng cao nhận thức về sức khoẻ tâm thần (= được nhận thông tin)',
           N'%', 'PCT', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0),
           @App_T, @App_P, @App_PL, @App_TG, @App_SW, @App_M, @App_Nam, @App_Nu, @App_Khac, @App_T1, @App_T2, @App_T3,
           N'Tử: Phiếu F2 (LOAI_DV=1) / Mẫu: KH tiếp cận F1',
           N'Mở rộng để xem Breakdown 5 nhóm tuổi × Giới tính', 1, 0, 1
    FROM #Cohort_TruyenThong;

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '', 'MTCT1.1_NUM', N'+ Tử số: Số KH được tham gia truyền thông nâng cao nhận thức SKTT', N'Khách hàng', 'SUB', 'MTCT1.1',
           Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
           N'CD45_HOAT_DONG (LOAI_DV = 1)', '', 0, 1, 1
    FROM #Res WHERE Code = 'MTCT1.1';

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('', 'MTCT1.1_DEN', N'+ Mẫu số: Tổng số KH được tiếp cận bởi dự án', N'Khách hàng', 'SUB', 'MTCT1.1',
            @App_T, @App_P, @App_PL, @App_TG, @App_SW, @App_M, @App_Nam, @App_Nu, @App_Khac, @App_T1, @App_T2, @App_T3,
            N'CD45_KH (COMPLETE_STATUS = 2)', '', 0, 1, 1);

    -- 2. MTCT1.2 (v2.0: luôn dùng Tập F1 để khớp Breakdown 6 Tỉnh x 5 Tuổi x Giới; chỉ dùng CFG_GF_DENOM nếu Admin chủ động nhập > 0)
    DECLARE @UseGfOverride BIT = CASE WHEN (@IsNationalScope = 1 AND @Cfg_GF_Denom > 0) THEN 1 ELSE 0 END;

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode,
                      Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
                      Denom_Tong, Denom_PUD, Denom_PLHIV, Denom_TG, Denom_SW, Denom_MSM,
                      Denom_Nam, Denom_Nu, Denom_Khac, Denom_Tuoi_18_25, Denom_Tuoi_26_35, Denom_Tuoi_Tren35,
                      NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '2', 'MTCT1.2',
           N'Tỷ lệ KH được sàng lọc sức khoẻ tâm thần so với tổng số KH được tiếp cận bởi dự án Quỹ toàn cầu tại 6 tỉnh',
           N'%', 'PCT', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0),
           CASE WHEN @UseGfOverride = 1 THEN @Cfg_GF_Denom ELSE @App_T END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_P END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_PL END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_TG END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_SW END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_M END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_Nam END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_Nu END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_Khac END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_T1 END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_T2 END,
           CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_T3 END,
           N'Tử: Phiếu F3 (QST) / Mẫu: KH tiếp cận F1',
           N'Mở rộng để xem Breakdown 6 Tỉnh × 5 nhóm tuổi × Giới tính', 1, 0, 1
    FROM #Cohort_QST;

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '', 'MTCT1.2_NUM', N'+ Tử số: Số KH được sàng lọc bảng hỏi QST ít nhất 1 lần', N'Khách hàng', 'SUB', 'MTCT1.2',
           Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
           N'CD45_QST (COMPLETE_STATUS = 2)', '', 0, 1, 1
    FROM #Res WHERE Code = 'MTCT1.2';

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('', 'MTCT1.2_DEN', N'+ Mẫu số: Tổng số KH được tiếp cận tại 6 tỉnh', N'Khách hàng', 'SUB', 'MTCT1.2',
            CASE WHEN @UseGfOverride = 1 THEN @Cfg_GF_Denom ELSE @App_T END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_P END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_PL END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_TG END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_SW END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_M END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_Nam END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_Nu END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_Khac END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_T1 END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_T2 END,
            CASE WHEN @UseGfOverride = 1 THEN NULL ELSE @App_T3 END,
            N'CD45_KH (COMPLETE_STATUS = 2)', '', 0, 1, CASE WHEN @UseGfOverride = 1 THEN 0 ELSE 1 END);

    -- 3. MTCT1.3
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '3', 'MTCT1.3',
           N'Số KH được nhận ít nhất một can thiệp cung cấp bởi CBO trong số những KH được sàng lọc SKTT (1/truyền thông, 2/tư vấn cá nhân & chữa lành, 3/chuyển gửi, 4/hỗ trợ tuân thủ)',
           N'Khách hàng', 'MAIN', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0),
           N'QST ∩ (Truyền thông ∪ Tư vấn & Chữa lành ∪ Chuyển gửi F6 ∪ Tuân thủ F5)',
           N'Mở rộng để xem ma trận 5 Nhóm tuổi × 4 Loại can thiệp × Giới tính', 1, 0, 1
    FROM #Cohort_MTCT13_All;

    -- 4. MTCT1.4
    DECLARE @Pos_T INT,@Pos_P INT,@Pos_PL INT,@Pos_TG INT,@Pos_SW INT,@Pos_M INT,@Pos_Nam INT,@Pos_Nu INT,@Pos_Khac INT,@Pos_T1 INT,@Pos_T2 INT,@Pos_T3 INT;
    SELECT @Pos_T=COUNT(*),
           @Pos_P=ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           @Pos_PL=ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           @Pos_TG=ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           @Pos_SW=ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           @Pos_M=ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           @Pos_Nam=ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           @Pos_Nu=ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           @Pos_Khac=ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           @Pos_T1=ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           @Pos_T2=ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           @Pos_T3=ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0)
    FROM #Cohort_QST_Pos;

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode,
                      Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
                      Denom_Tong, Denom_PUD, Denom_PLHIV, Denom_TG, Denom_SW, Denom_MSM,
                      Denom_Nam, Denom_Nu, Denom_Khac, Denom_Tuoi_18_25, Denom_Tuoi_26_35, Denom_Tuoi_Tren35,
                      NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '4', 'MTCT1.4',
           N'Tỷ lệ KH có kết quả sàng lọc QST dương tính (mức 1 và mức 2) đồng ý và được chuyển gửi khám SKTT ít nhất 1 lần',
           N'%', 'PCT', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0),
           @Pos_T, @Pos_P, @Pos_PL, @Pos_TG, @Pos_SW, @Pos_M, @Pos_Nam, @Pos_Nu, @Pos_Khac, @Pos_T1, @Pos_T2, @Pos_T3,
           N'Tử: QST(+) ∩ F6 / Mẫu: Tổng KH QST mức 1 & 2',
           N'Mở rộng để xem Breakdown 5 nhóm tuổi × Giới tính', 1, 0, 1
    FROM #Cohort_QST_Pos_F6;

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '', 'MTCT1.4_NUM', N'+ Tử số: Số KH QST dương tính (Mức 1, 2) đã được chuyển gửi và khám SKTT (Phiếu F6)', N'Khách hàng', 'SUB', 'MTCT1.4',
           Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
           N'CD45_QST (MUC_QST IN 1,2) ∩ CD45_CHAN_DOAN', '', 0, 1, 1
    FROM #Res WHERE Code = 'MTCT1.4';

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('', 'MTCT1.4_DEN', N'+ Mẫu số: Tổng số KH có kết quả sàng lọc QST dương tính (Mức 1 và Mức 2)', N'Khách hàng', 'SUB', 'MTCT1.4',
            @Pos_T, @Pos_P, @Pos_PL, @Pos_TG, @Pos_SW, @Pos_M, @Pos_Nam, @Pos_Nu, @Pos_Khac, @Pos_T1, @Pos_T2, @Pos_T3,
            N'CD45_QST (MUC_QST IN 1,2)', '', 0, 1, 1);

    -- 5. MTCT1.5
    DECLARE @F5_T INT,@F5_P INT,@F5_PL INT,@F5_TG INT,@F5_SW INT,@F5_M INT,@F5_Nam INT,@F5_Nu INT,@F5_Khac INT,@F5_T1 INT,@F5_T2 INT,@F5_T3 INT;
    SELECT @F5_T=COUNT(*),
           @F5_P=ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           @F5_PL=ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           @F5_TG=ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           @F5_SW=ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           @F5_M=ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           @F5_Nam=ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           @F5_Nu=ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           @F5_Khac=ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           @F5_T1=ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           @F5_T2=ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           @F5_T3=ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0)
    FROM #Cohort_F5_Latest;

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode,
                      Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
                      Denom_Tong, Denom_PUD, Denom_PLHIV, Denom_TG, Denom_SW, Denom_MSM,
                      Denom_Nam, Denom_Nu, Denom_Khac, Denom_Tuoi_18_25, Denom_Tuoi_26_35, Denom_Tuoi_Tren35,
                      NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '5', 'MTCT1.5',
           N'Tỷ lệ KH cải thiện vấn đề SKTT trong quá trình điều trị',
           N'%', 'PCT', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0),
           @F5_T, @F5_P, @F5_PL, @F5_TG, @F5_SW, @F5_M, @F5_Nam, @F5_Nu, @F5_Khac, @F5_T1, @F5_T2, @F5_T3,
           N'Tử: Phiếu F5 f5_feeling=1 / Mẫu: KH đang điều trị có F5',
           N'Mở rộng để xem Breakdown 5 nhóm tuổi × Giới tính', 1, 0, 1
    FROM #Cohort_F5_Latest WHERE TINH_TRANG_SKTT = 1;

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '', 'MTCT1.5_NUM', N'+ Tử số: Số KH đang điều trị có đánh giá SKTT "Tốt hơn" (Phiếu F5)', N'Khách hàng', 'SUB', 'MTCT1.5',
           Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
           N'CD45_TUAN_THU (TINH_TRANG_SKTT = 1)', '', 0, 1, 1
    FROM #Res WHERE Code = 'MTCT1.5';

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('', 'MTCT1.5_DEN', N'+ Mẫu số: Tổng số KH đang trong quá trình điều trị được theo dõi (Phiếu F5)', N'Khách hàng', 'SUB', 'MTCT1.5',
            @F5_T, @F5_P, @F5_PL, @F5_TG, @F5_SW, @F5_M, @F5_Nam, @F5_Nu, @F5_Khac, @F5_T1, @F5_T2, @F5_T3,
            N'CD45_TUAN_THU (HINH_THUC_DIEU_TRI IN 1,2,3,5)', '', 0, 1, 1);

    -- =========================================================================
    -- NHÓM II: CÁC CHỈ SỐ KẾT QUẢ ĐẦU RA (MTCT-KQ1.1 - MTCT-KQ5.3)
    -- =========================================================================
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, IsBold, IndentLevel)
    VALUES ('II', 'SEC_II', N'NHÓM II: CÁC CHỈ SỐ KẾT QUẢ ĐẦU RA (MTCT-KQ1.1 – MTCT-KQ5.3)', '', 'SEC', 1, 0);

    -- 6. MTCT-KQ1.1
    DECLARE @ActiveCBOs INT = 0, @ActiveHospitals INT = 0;
    ;WITH CTE_ActiveGroups AS (
        SELECT DISTINCT kh.MA_NHOM FROM #TmpKH kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
        WHERE h.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)
        UNION
        SELECT DISTINCT kh.MA_NHOM FROM #TmpKH kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
        WHERE q.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate)
        UNION
        SELECT DISTINCT kh.MA_NHOM FROM #TmpKH kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
        WHERE c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
    )
    SELECT @ActiveCBOs = COUNT(DISTINCT MA_NHOM) FROM CTE_ActiveGroups WHERE MA_NHOM IS NOT NULL AND MA_NHOM <> '';

    SELECT @ActiveHospitals = COUNT(DISTINCT LTRIM(RTRIM(c.CO_SO_Y_TE)))
    FROM dbo.CD45_CHAN_DOAN c INNER JOIN #TmpKH kh ON c.RECORD_ID = kh.RECORD_ID
    WHERE c.COMPLETE_STATUS = '2' AND c.CO_SO_Y_TE IS NOT NULL AND LTRIM(RTRIM(c.CO_SO_Y_TE)) <> ''
      AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate);

    DECLARE @KQ11_Val INT = CASE WHEN (@IsNationalScope = 1 AND @Cfg_KQ1_1_Override > 0) THEN @Cfg_KQ1_1_Override ELSE @ActiveCBOs END;

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('6', 'MTCT-KQ1.1',
            N'Số đơn vị đang tích cực áp dụng mô hình mới, bao gồm các công cụ, quy trình chuẩn (SOP) và tài liệu có nhạy cảm giới và các nhóm KP khác',
            N'Đơn vị', 'ORG', NULL, @KQ11_Val,
            N'CBO/DNXH có hoạt động trong kỳ', N'Mở rộng để xem Breakdown 6 Tỉnh (chỉ số lượng)', 1, 0, 1);

    -- 7. MTCT-KQ1.2
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, Nam, Nu, Khac, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '7', 'MTCT-KQ1.2',
           N'Số lượng TCV đã tham gia xây dựng mô hình can thiệp và các công cụ của dự án (phân tách theo giới tính)',
           N'TCV', 'TCV', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN tcv.GIOI_TINH = 1 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN tcv.GIOI_TINH = 2 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN ISNULL(tcv.GIOI_TINH, 3) NOT IN (1, 2) THEN 1 ELSE 0 END), 0),
           N'CD45_NHOM_TCV (LA_TCV_NAM_1 = 1)', N'Đã phân tách Nam/Nữ/Khác ngay bảng chính', 1, 0, 1
    FROM dbo.CD45_NHOM_TCV tcv
    WHERE tcv.MADUAN = 'CD45' AND ISNULL(tcv.LA_TCV_NAM_1, 1) = 1
      AND (@CityCode IS NULL OR @CityCode = '' OR tcv.CITY_CODE IN (SELECT Code FROM @MappedCityCodes))
      AND (@MaNhom IS NULL OR @MaNhom = '' OR tcv.MA_NHOM IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom));

    -- 8. MTCT-KQ1.3 (Tính theo ma trận 6 Tỉnh x Giới tính trong Config; fallback Legacy nếu chưa nhập ma trận)
    DECLARE @UseMatrixKQ13 BIT = CASE WHEN @KQ13_MatrixSum > 0 THEN 1 ELSE 0 END;
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, Nam, Nu, Khac, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('8', 'MTCT-KQ1.3',
            N'Số lượng chuyên gia y tế tham gia xây dựng mô hình can thiệp và các công cụ của dự án',
            N'Chuyên gia', 'TCV', NULL,
            CASE WHEN @HasGroupFilter = 1 THEN NULL ELSE (CASE WHEN @UseMatrixKQ13 = 1 THEN @KQ13_MatrixSum ELSE @Cfg_KQ1_3_Legacy END) END,
            CASE WHEN @HasGroupFilter = 1 OR @UseMatrixKQ13 = 0 THEN NULL ELSE @KQ13_Nam END,
            CASE WHEN @HasGroupFilter = 1 OR @UseMatrixKQ13 = 0 THEN NULL ELSE @KQ13_Nu END,
            CASE WHEN @HasGroupFilter = 1 OR @UseMatrixKQ13 = 0 THEN NULL ELSE @KQ13_Khac END,
            N'CD45_CHI_SO_DU_AN_CONFIG (6 Tỉnh × Giới)',
            CASE WHEN @HasGroupFilter = 1 THEN N'N/A (Chỉ số cấp tỉnh/dự án)' ELSE N'Mở rộng để xem Breakdown 6 Tỉnh × Giới tính' END,
            1, 0, 0);

    -- 9. MTCT-KQ2.1
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, Nam, Nu, Khac, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '9', 'MTCT-KQ2.1',
           N'Số lượng TCV đáp ứng tiêu chí của dự án để cung cấp các can thiệp SKTT cơ bản theo mô hình mới (phân tách theo giới tính)',
           N'TCV', 'TCV', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN tcv.GIOI_TINH = 1 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN tcv.GIOI_TINH = 2 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN ISNULL(tcv.GIOI_TINH, 3) NOT IN (1, 2) THEN 1 ELSE 0 END), 0),
           N'CD45_NHOM_TCV (IsActive = 1)', N'Đã phân tách Nam/Nữ/Khác ngay bảng chính', 1, 0, 1
    FROM dbo.CD45_NHOM_TCV tcv
    WHERE tcv.MADUAN = 'CD45' AND tcv.IsActive = 1
      AND (@CityCode IS NULL OR @CityCode = '' OR tcv.CITY_CODE IN (SELECT Code FROM @MappedCityCodes))
      AND (@MaNhom IS NULL OR @MaNhom = '' OR tcv.MA_NHOM IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom));

    -- 10. MTCT-KQ2.2
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '10', 'MTCT-KQ2.2',
           N'Số lượng CBO/DNXH được SCDI nâng cao năng lực để triển khai các can thiệp SKTT theo mô hình mới thông qua các TCV',
           N'CBO/DNXH', 'ORG', NULL,
           COUNT(DISTINCT n.manhom_tbh),
           N'BVTL_NHOM_TBH (maduan = CD45, IS_ACTIVE = 1)',
           N'Mở rộng để xem Breakdown 6 Tỉnh', 1, 0, 1
    FROM dbo.BVTL_NHOM_TBH n
    WHERE n.maduan = 'CD45' AND ISNULL(n.IS_ACTIVE, 1) = 1
      AND (@CityCode IS NULL OR @CityCode = '' OR n.city_code IN (SELECT Code FROM @MappedCityCodes))
      AND (@MaNhom IS NULL OR @MaNhom = '' OR n.manhom_tbh IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom) OR n.manhom_tbh_map IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom));

    -- 11. MTCT-KQ3.1
    SELECT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5, 1 AS LoaiCT
    INTO #CT_CoBan
    FROM #TmpKH kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
    WHERE q.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5, 2 AS LoaiCT
    FROM #TmpKH kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
    WHERE h.COMPLETE_STATUS = '2' AND h.LOAI_DV = 1 AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5, 3 AS LoaiCT
    FROM #TmpKH kh INNER JOIN dbo.CD45_TU_VAN_L1 t1 ON kh.RECORD_ID = t1.RECORD_ID
    WHERE t1.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t1.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t1.NGAY_TU_VAN <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5, 3 AS LoaiCT
    FROM #TmpKH kh INNER JOIN dbo.CD45_TU_VAN_L2 t2 ON kh.RECORD_ID = t2.RECORD_ID
    WHERE t2.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t2.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t2.NGAY_TU_VAN <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5, 4 AS LoaiCT
    FROM #TmpKH kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
    WHERE c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5, 5 AS LoaiCT
    FROM #TmpKH kh INNER JOIN dbo.CD45_TUAN_THU tt ON kh.RECORD_ID = tt.RECORD_ID
    WHERE tt.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate);

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '11', 'MTCT-KQ3.1',
           N'Số lượng can thiệp được TCV triển khai theo mô hình SKTT mới (1/sàng lọc, 2/truyền thông, 3/tư vấn cá nhân, 4/chuyển gửi, 5/hỗ trợ tuân thủ điều trị)',
           N'Lượt', 'MAIN', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0),
           N'Tổng hợp F2, F3, F5, F6, F7, F8',
           N'Mở rộng để xem Breakdown 5 Loại can thiệp × Giới tính (Số lượt / Số KH)', 1, 0, 0
    FROM #CT_CoBan;

    -- 12. MTCT-KQ3.2
    SELECT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5, h.LOAI_DV
    INTO #CT_ChuaLanh
    FROM #TmpKH kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
    WHERE h.COMPLETE_STATUS = '2' AND h.LOAI_DV IN (2, 3, 4)
      AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate)
      AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate);

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '12', 'MTCT-KQ3.2',
           N'Số can thiệp chữa lành theo mô hình mới được CBO/DNXH thực hiện (1/vòng tròn chia sẻ, 2/sinh hoạt dựa vào nghệ thuật, 3/các can thiệp khác khi có)',
           N'Lượt', 'MAIN', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0),
           N'Phiếu F2 (CD45_HOAT_DONG: LOAI_DV IN 2, 3, 4)',
           N'Mở rộng để xem Breakdown Giới tính × 3 Loại chữa lành (Số lượt / Số KH)', 1, 0, 0
    FROM #CT_ChuaLanh;

    -- 13. MTCT-KQ4.1
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('13', 'MTCT-KQ4.1',
            N'Số lượng cơ sở khám chữa bệnh về sức khoẻ tâm thần phối hợp với dự án và thường xuyên tiếp nhận KH dự án tại mỗi tỉnh',
            N'Cơ sở KCB', 'ORG', NULL, @ActiveHospitals,
            N'CD45_CHAN_DOAN (CO_SO_Y_TE)', N'Mở rộng để xem Breakdown 6 Tỉnh', 1, 0, 1);

    -- 14. MTCT-KQ4.2
    SELECT DISTINCT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #Cohort_F6
    FROM #TmpKH kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
    WHERE c.COMPLETE_STATUS = '2'
      AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate)
      AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate);

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '14', 'MTCT-KQ4.2',
           N'Số lượng KH do CBO/DNXH chuyển gửi và được các bác sĩ của dự án tiếp nhận tại 6 tỉnh',
           N'Người', 'MAIN', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0),
           N'CD45_CHAN_DOAN (Phiếu F6)', N'Mở rộng để xem Breakdown 5 nhóm tuổi × Giới tính', 1, 0, 1
    FROM #Cohort_F6;

    -- 15. MTCT-KQ4.3
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '15', 'MTCT-KQ4.3',
           N'Số lượng KH được bác sĩ phản hồi/lưu ý cho TCV sau khám và trong quá trình tuân thủ điều trị',
           N'Người', 'MAIN', NULL,
           Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
           N'CD45_CHAN_DOAN (Mục lưu ý bác sĩ F6)', N'Mở rộng để xem Breakdown 5 nhóm tuổi × Giới tính', 1, 0, 1
    FROM #Res WHERE Code = 'MTCT-KQ4.2';

    -- 16. MTCT-KQ4.4
    SELECT DISTINCT kh.RECORD_ID, kh.DOI_TUONG, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #Cohort_KQ44
    FROM #TmpKH kh
    INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
    WHERE c.COMPLETE_STATUS = '2'
      AND (c.HINH_THUC_DIEU_TRI LIKE '%1%' OR c.HINH_THUC_DIEU_TRI LIKE '%2%')
      AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate)
      AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
      AND EXISTS (SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = kh.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate));

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, PUD, PLHIV, TG, SW, MSM, Nam, Nu, Khac, Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    SELECT '16', 'MTCT-KQ4.4',
           N'Số lượng KH được chỉ định điều trị (ngoại trú + nội trú) được TCV hỗ trợ tuân thủ điều trị',
           N'Người', 'MAIN', NULL,
           COUNT(*),
           ISNULL(SUM(CASE WHEN DOI_TUONG=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=5 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN DOI_TUONG=4 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN GIOI_TINH=3 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=1 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5=2 THEN 1 ELSE 0 END),0),
           ISNULL(SUM(CASE WHEN AGE_GRP5 IN (3,4,5,9) THEN 1 ELSE 0 END),0),
           N'Phiếu F6 (Ngoại/Nội trú) ∩ Phiếu F5', N'Mở rộng để xem Breakdown 5 nhóm tuổi × Giới tính', 1, 0, 1
    FROM #Cohort_KQ44;

    -- 17. MTCT-KQ5.1 (Không cần breakdown)
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('17', 'MTCT-KQ5.1',
            N'Số lượng đối tác ký biên bản ghi nhớ (MOU) để phối hợp triển khai dự án',
            N'Đối tác', 'ORG', NULL,
            CASE WHEN @HasGroupFilter = 1 THEN NULL ELSE @Cfg_KQ5_1 END,
            N'CD45_CHI_SO_DU_AN_CONFIG (CFG_KQ5_1)',
            CASE WHEN @HasGroupFilter = 1 THEN N'N/A (Chỉ số cấp dự án)' ELSE N'Chỉ số tổng — không cần breakdown' END,
            1, 0, 0);

    -- 18. MTCT-KQ5.2 (Không cần breakdown — dùng CFG_KQ5_2 nếu > 0, ngược lại cộng tham số legacy)
    DECLARE @KQ52_LegacySum INT = CASE
        WHEN (@Cfg_KQ5_2_TW + @Cfg_KQ5_2_DP) > 0 THEN (@Cfg_KQ5_2_TW + @Cfg_KQ5_2_DP)
        ELSE (@Cfg_KQ5_2_YT + @Cfg_KQ5_2_CQ + @Cfg_KQ5_2_CA + @Cfg_KQ5_2_HT)
    END;
    DECLARE @KQ52_Final INT = CASE WHEN @Cfg_KQ5_2 > 0 THEN @Cfg_KQ5_2 ELSE @KQ52_LegacySum END;

    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('18', 'MTCT-KQ5.2',
            N'Số lượng đối tác/các bên liên quan tham gia dự án thông qua việc thường xuyên đóng góp ý kiến, tham gia triển khai, rà soát và phản hồi cho dự án',
            N'Đối tác', 'ORG', NULL,
            CASE WHEN @HasGroupFilter = 1 THEN NULL ELSE @KQ52_Final END,
            N'CD45_CHI_SO_DU_AN_CONFIG (CFG_KQ5_2)',
            CASE WHEN @HasGroupFilter = 1 THEN N'N/A (Chỉ số cấp dự án)' ELSE N'Chỉ số tổng — không cần breakdown' END,
            1, 0, 0);

    -- 19. MTCT-KQ5.3 (Không cần breakdown)
    INSERT INTO #Res (STT, Code, ChiTieu, DonVi, RowType, ParentCode, Tong, NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown)
    VALUES ('19', 'MTCT-KQ5.3',
            N'Số tài liệu dự án được xây dựng liên quan đến giám sát và đánh giá (thu thập số liệu), tài liệu kỹ thuật, giới, vận động chính sách và truyền thông đã được thẩm định và phổ biến',
            N'Tài liệu', 'ORG', NULL,
            CASE WHEN @HasGroupFilter = 1 THEN NULL ELSE @Cfg_KQ5_3 END,
            N'CD45_CHI_SO_DU_AN_CONFIG (CFG_KQ5_3)',
            CASE WHEN @HasGroupFilter = 1 THEN N'N/A (Chỉ số cấp dự án)' ELSE N'Chỉ số tổng — không cần breakdown' END,
            1, 0, 0);

    SELECT
        STT, Code, ChiTieu, DonVi, RowType, ParentCode,
        Tong, PUD, PLHIV, TG, SW, MSM,
        Nam, Nu, Khac,
        Tuoi_18_25, Tuoi_26_35, Tuoi_Tren35,
        Denom_Tong, Denom_PUD, Denom_PLHIV, Denom_TG, Denom_SW, Denom_MSM,
        Denom_Nam, Denom_Nu, Denom_Khac,
        Denom_Tuoi_18_25, Denom_Tuoi_26_35, Denom_Tuoi_Tren35,
        NguonDuLieu, GhiChu, IsBold, IndentLevel, CanDrillDown
    FROM #Res
    ORDER BY SortOrder;

    DROP TABLE #TmpKH, #Cohort_Approach, #Cohort_TruyenThong, #Cohort_QST,
               #Cohort_MTCT13_All, #Cohort_QST_Pos, #Cohort_QST_Pos_F6, #Cohort_F5_Latest,
               #CT_CoBan, #CT_ChuaLanh, #Cohort_F6, #Cohort_KQ44, #Res;
END
GO

-- ============================================================================
-- 3. STORED PROCEDURE MỚI: SP_CD45_GetBaoCaoChiSo_Breakdown
-- Trả về đầy đủ ma trận Breakdown chuẩn hóa theo 13 hình ảnh Cổng 24SANIC211
-- ============================================================================
CREATE OR ALTER PROC dbo.SP_CD45_GetBaoCaoChiSo_Breakdown
    @FromDate     DATE         = NULL,
    @ToDate       DATE         = NULL,
    @CityCode     VARCHAR(100) = NULL,
    @MaNhom       VARCHAR(100) = NULL,
    @IsCumulative BIT          = 1,
    @Nam          INT          = NULL,
    @MaKy         VARCHAR(20)  = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @EffFromDate DATE = CASE WHEN @IsCumulative = 1 THEN NULL ELSE @FromDate END;
    DECLARE @RefYear INT = YEAR(ISNULL(@ToDate, GETDATE()));
    DECLARE @CfgYear INT = ISNULL(@Nam, YEAR(ISNULL(@ToDate, GETDATE())));
    DECLARE @CfgKy VARCHAR(20) = CASE
        WHEN @MaKy IN ('6T', '12T', 'ALL') THEN @MaKy
        WHEN @IsCumulative = 1 AND @FromDate IS NULL THEN 'ALL'
        ELSE '12T'
    END;
    DECLARE @HasGroupFilter BIT = CASE WHEN NULLIF(LTRIM(RTRIM(@MaNhom)), '') IS NOT NULL THEN 1 ELSE 0 END;

    DECLARE @Var_MaNhomStd VARCHAR(50) = @MaNhom;
    DECLARE @Var_MaNhomMap VARCHAR(50) = @MaNhom;
    IF @MaNhom IS NOT NULL AND @MaNhom <> ''
    BEGIN
        SELECT TOP 1 @Var_MaNhomStd = manhom_tbh, @Var_MaNhomMap = manhom_tbh_map
        FROM dbo.BVTL_NHOM_TBH WHERE manhom_tbh = @MaNhom OR manhom_tbh_map = @MaNhom;
    END

    DECLARE @MappedCityCodes TABLE (Code VARCHAR(10));
    IF @CityCode IS NOT NULL AND @CityCode <> ''
    BEGIN
        INSERT INTO @MappedCityCodes(Code)
        SELECT DISTINCT m.OldCityCode
        FROM STRING_SPLIT(@CityCode, ',') s
        JOIN dbo.BVTL_MAP_TINH_CU_MOI m ON LTRIM(RTRIM(s.value)) = m.NewCityCode
        UNION
        SELECT DISTINCT LTRIM(RTRIM(s.value))
        FROM STRING_SPLIT(@CityCode, ',') s
        WHERE NOT EXISTS (SELECT 1 FROM dbo.BVTL_MAP_TINH_CU_MOI m WHERE m.NewCityCode = LTRIM(RTRIM(s.value)))
          AND LTRIM(RTRIM(s.value)) <> '';
    END

    -- Danh mục 6 Tỉnh & 6 Nhóm tuổi chuẩn Cổng nhà tài trợ 24SANIC211
    DECLARE @ProvDim TABLE (SortOrd INT, ProvCode VARCHAR(10), ProvName NVARCHAR(100));
    INSERT INTO @ProvDim VALUES
        (1, 'HNO', N'Hà Nội'),
        (2, 'HPG', N'Hải Phòng'),
        (3, 'HCM', N'TP. Hồ Chí Minh'),
        (4, 'NAN', N'Nghệ An'),
        (5, 'NBI', N'Ninh Bình'),
        (6, 'HYE', N'Thái Bình (Hưng Yên)');

    DECLARE @AgeDim TABLE (AgeCode TINYINT, AgeLabel VARCHAR(20), SortOrd INT);
    INSERT INTO @AgeDim VALUES
        (1, '18-24', 1),
        (2, '25-35', 2),
        (3, '36-45', 3),
        (4, '46-55', 4),
        (5, '56+',   5),
        (9, 'N/A',   6);

    -- Tập KH cơ sở theo bộ lọc
    SELECT
        kh.RECORD_ID,
        kh.CITY_CODE,
        CASE
            WHEN kh.CITY_CODE IN ('HDU', 'HPG') THEN 'HPG'
            WHEN kh.CITY_CODE IN ('BDU', 'VTB', 'HCM') THEN 'HCM'
            WHEN kh.CITY_CODE IN ('HNA', 'NDH', 'NBI') THEN 'NBI'
            WHEN kh.CITY_CODE IN ('TBH', 'HYE') THEN 'HYE'
            ELSE kh.CITY_CODE
        END AS PROV6,
        kh.MA_NHOM,
        kh.NGAY_THAM_GIA,
        CASE
            WHEN kh.GIOI_TINH_TU_XD IN (3, 4) OR kh.GIOI_TINH_KHAI_SINH = 3 THEN 3
            WHEN kh.GIOI_TINH_TU_XD = 1 OR (kh.GIOI_TINH_TU_XD IS NULL AND kh.GIOI_TINH_KHAI_SINH = 1) THEN 1
            WHEN kh.GIOI_TINH_TU_XD = 2 OR (kh.GIOI_TINH_TU_XD IS NULL AND kh.GIOI_TINH_KHAI_SINH = 2) THEN 2
            ELSE 9
        END AS GIOI_TINH,
        CASE
            WHEN kh.NAM_SINH IS NULL OR kh.NAM_SINH < 1900 OR kh.NAM_SINH > @RefYear OR (@RefYear - kh.NAM_SINH) < 18 THEN 9
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 18 AND 24 THEN 1
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 25 AND 35 THEN 2
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 36 AND 45 THEN 3
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 46 AND 55 THEN 4
            ELSE 5
        END AS AGE_GRP5
    INTO #BD_KH
    FROM dbo.CD45_KH kh
    WHERE (@CityCode IS NULL OR @CityCode = '' OR kh.CITY_CODE IN (SELECT Code FROM @MappedCityCodes))
      AND (@MaNhom IS NULL OR @MaNhom = '' OR kh.MA_NHOM IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom) OR kh.REDCAP_DAG IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom))
      AND kh.COMPLETE_STATUS = '2';

    CREATE CLUSTERED INDEX IX_BD_KH ON #BD_KH(RECORD_ID);

    -- Bảng kết quả chung
    CREATE TABLE #BD_Out (
        ID INT IDENTITY(1,1),
        ChiSoCode VARCHAR(30),
        BreakdownType VARCHAR(30),
        ProvinceCode VARCHAR(10),
        ProvinceName NVARCHAR(100),
        AgeGroup VARCHAR(20),
        CategoryCode VARCHAR(30),
        CategoryName NVARCHAR(150),
        SortOrder INT,
        Nam INT NULL,
        Nu INT NULL,
        Khac INT NULL,
        GioiNA INT NULL,
        Tong INT NULL,
        Denom_Nam INT NULL,
        Denom_Nu INT NULL,
        Denom_Khac INT NULL,
        Denom_GioiNA INT NULL,
        Denom_Tong INT NULL
    );

    -- Cohorts chuẩn hóa đồng nhất với SP_CD45_GetBaoCaoChiSo
    SELECT DISTINCT kh.RECORD_ID, kh.PROV6, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #BD_Approach
    FROM #BD_KH kh
    WHERE (
        @IsCumulative = 1 AND (@ToDate IS NULL OR kh.NGAY_THAM_GIA IS NULL OR kh.NGAY_THAM_GIA <= @ToDate)
    )
    OR (
        @IsCumulative = 0 AND (
            ((@EffFromDate IS NULL OR kh.NGAY_THAM_GIA >= @EffFromDate) AND (@ToDate IS NULL OR kh.NGAY_THAM_GIA <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_HOAT_DONG h WHERE h.RECORD_ID = kh.RECORD_ID AND h.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_QST q WHERE q.RECORD_ID = kh.RECORD_ID AND q.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_CHAN_DOAN c WHERE c.RECORD_ID = kh.RECORD_ID AND c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L1 t1 WHERE t1.RECORD_ID = kh.RECORD_ID AND t1.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t1.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t1.NGAY_TU_VAN <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L2 t2 WHERE t2.RECORD_ID = kh.RECORD_ID AND t2.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t2.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t2.NGAY_TU_VAN <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = kh.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_HO_TRO_XH xh WHERE xh.RECORD_ID = kh.RECORD_ID AND xh.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR xh.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR xh.NGAY_HO_TRO <= @ToDate))
        )
    );

    SELECT DISTINCT kh.RECORD_ID, kh.PROV6, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #BD_F2Comm
    FROM #BD_Approach kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
    WHERE h.COMPLETE_STATUS = '2' AND h.LOAI_DV = 1
      AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate);

    SELECT DISTINCT kh.RECORD_ID, kh.PROV6, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #BD_QST
    FROM #BD_Approach kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
    WHERE q.COMPLETE_STATUS = '2'
      AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate);

    SELECT DISTINCT kh.RECORD_ID, kh.PROV6, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #BD_QST_Pos
    FROM #BD_KH kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
    WHERE q.COMPLETE_STATUS = '2' AND q.MUC_QST IN (1, 2)
      AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate);

    SELECT DISTINCT p.RECORD_ID, p.PROV6, p.GIOI_TINH, p.AGE_GRP5
    INTO #BD_QST_Pos_F6
    FROM #BD_QST_Pos p INNER JOIN dbo.CD45_CHAN_DOAN c ON p.RECORD_ID = c.RECORD_ID
    WHERE c.COMPLETE_STATUS = '2' AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate);

    ;WITH CTE_F5 AS (
        SELECT kh.RECORD_ID, kh.PROV6, kh.GIOI_TINH, kh.AGE_GRP5, tt.TINH_TRANG_SKTT,
               ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY tt.NGAY_HO_TRO DESC, ISNULL(tt.REPEAT_INSTANCE, 1) DESC, tt.ID DESC) AS rn
        FROM #BD_KH kh INNER JOIN dbo.CD45_TUAN_THU tt ON kh.RECORD_ID = tt.RECORD_ID
        WHERE tt.COMPLETE_STATUS = '2' AND ISNULL(tt.HINH_THUC_DIEU_TRI, 0) IN (1, 2, 3, 5)
          AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate)
    )
    SELECT RECORD_ID, PROV6, GIOI_TINH, AGE_GRP5, TINH_TRANG_SKTT INTO #BD_F5 FROM CTE_F5 WHERE rn = 1;

    -- -------------------------------------------------------------------------
    -- 1. MTCT1.1, MTCT1.4, MTCT1.5: Breakdown 5 Nhóm tuổi (+N/A) x Giới tính (% + Tử/Mẫu)
    ;WITH Num11 AS (
        SELECT AGE_GRP5,
               SUM(CASE WHEN GIOI_TINH = 1 THEN 1 ELSE 0 END) AS Nam,
               SUM(CASE WHEN GIOI_TINH = 2 THEN 1 ELSE 0 END) AS Nu,
               SUM(CASE WHEN GIOI_TINH = 3 THEN 1 ELSE 0 END) AS Khac,
               SUM(CASE WHEN GIOI_TINH = 9 THEN 1 ELSE 0 END) AS GioiNA,
               COUNT(*) AS Tong
        FROM #BD_F2Comm GROUP BY AGE_GRP5
    ),
    Den11 AS (
        SELECT AGE_GRP5,
               SUM(CASE WHEN GIOI_TINH = 1 THEN 1 ELSE 0 END) AS Nam,
               SUM(CASE WHEN GIOI_TINH = 2 THEN 1 ELSE 0 END) AS Nu,
               SUM(CASE WHEN GIOI_TINH = 3 THEN 1 ELSE 0 END) AS Khac,
               SUM(CASE WHEN GIOI_TINH = 9 THEN 1 ELSE 0 END) AS GioiNA,
               COUNT(*) AS Tong
        FROM #BD_Approach GROUP BY AGE_GRP5
    )
    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, AgeGroup, SortOrder,
                         Nam, Nu, Khac, GioiNA, Tong,
                         Denom_Nam, Denom_Nu, Denom_Khac, Denom_GioiNA, Denom_Tong)
    SELECT 'MTCT1.1', 'AGE_GENDER_PCT', a.AgeLabel, a.SortOrd,
           ISNULL(n.Nam, 0), ISNULL(n.Nu, 0), ISNULL(n.Khac, 0), ISNULL(n.GioiNA, 0), ISNULL(n.Tong, 0),
           ISNULL(d.Nam, 0), ISNULL(d.Nu, 0), ISNULL(d.Khac, 0), ISNULL(d.GioiNA, 0), ISNULL(d.Tong, 0)
    FROM @AgeDim a
    LEFT JOIN Num11 n ON n.AGE_GRP5 = a.AgeCode
    LEFT JOIN Den11 d ON d.AGE_GRP5 = a.AgeCode;

    ;WITH Num14 AS (
        SELECT AGE_GRP5,
               SUM(CASE WHEN GIOI_TINH = 1 THEN 1 ELSE 0 END) AS Nam,
               SUM(CASE WHEN GIOI_TINH = 2 THEN 1 ELSE 0 END) AS Nu,
               SUM(CASE WHEN GIOI_TINH = 3 THEN 1 ELSE 0 END) AS Khac,
               SUM(CASE WHEN GIOI_TINH = 9 THEN 1 ELSE 0 END) AS GioiNA,
               COUNT(*) AS Tong
        FROM #BD_QST_Pos_F6 GROUP BY AGE_GRP5
    ),
    Den14 AS (
        SELECT AGE_GRP5,
               SUM(CASE WHEN GIOI_TINH = 1 THEN 1 ELSE 0 END) AS Nam,
               SUM(CASE WHEN GIOI_TINH = 2 THEN 1 ELSE 0 END) AS Nu,
               SUM(CASE WHEN GIOI_TINH = 3 THEN 1 ELSE 0 END) AS Khac,
               SUM(CASE WHEN GIOI_TINH = 9 THEN 1 ELSE 0 END) AS GioiNA,
               COUNT(*) AS Tong
        FROM #BD_QST_Pos GROUP BY AGE_GRP5
    )
    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, AgeGroup, SortOrder,
                         Nam, Nu, Khac, GioiNA, Tong,
                         Denom_Nam, Denom_Nu, Denom_Khac, Denom_GioiNA, Denom_Tong)
    SELECT 'MTCT1.4', 'AGE_GENDER_PCT', a.AgeLabel, a.SortOrd,
           ISNULL(n.Nam, 0), ISNULL(n.Nu, 0), ISNULL(n.Khac, 0), ISNULL(n.GioiNA, 0), ISNULL(n.Tong, 0),
           ISNULL(d.Nam, 0), ISNULL(d.Nu, 0), ISNULL(d.Khac, 0), ISNULL(d.GioiNA, 0), ISNULL(d.Tong, 0)
    FROM @AgeDim a
    LEFT JOIN Num14 n ON n.AGE_GRP5 = a.AgeCode
    LEFT JOIN Den14 d ON d.AGE_GRP5 = a.AgeCode;

    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, AgeGroup, SortOrder,
                         Nam, Nu, Khac, GioiNA, Tong,
                         Denom_Nam, Denom_Nu, Denom_Khac, Denom_GioiNA, Denom_Tong)
    SELECT 'MTCT1.5', 'AGE_GENDER_PCT', a.AgeLabel, a.SortOrd,
           ISNULL(SUM(CASE WHEN d.TINH_TRANG_SKTT = 1 AND d.GIOI_TINH = 1 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.TINH_TRANG_SKTT = 1 AND d.GIOI_TINH = 2 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.TINH_TRANG_SKTT = 1 AND d.GIOI_TINH = 3 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.TINH_TRANG_SKTT = 1 AND d.GIOI_TINH = 9 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.TINH_TRANG_SKTT = 1 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 1 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 2 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 3 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 9 THEN 1 ELSE 0 END), 0),
           COUNT(d.RECORD_ID)
    FROM @AgeDim a
    LEFT JOIN #BD_F5 d ON d.AGE_GRP5 = a.AgeCode
    GROUP BY a.AgeCode, a.AgeLabel, a.SortOrd;

    -- -------------------------------------------------------------------------
    -- 2. MTCT1.2: Breakdown 3 chiều (6 Tỉnh x 5 Nhóm tuổi (+N/A) x Giới tính)
    -- -------------------------------------------------------------------------
    ;WITH Num12 AS (
        SELECT PROV6, AGE_GRP5,
               SUM(CASE WHEN GIOI_TINH = 1 THEN 1 ELSE 0 END) AS Nam,
               SUM(CASE WHEN GIOI_TINH = 2 THEN 1 ELSE 0 END) AS Nu,
               SUM(CASE WHEN GIOI_TINH = 3 THEN 1 ELSE 0 END) AS Khac,
               SUM(CASE WHEN GIOI_TINH = 9 THEN 1 ELSE 0 END) AS GioiNA,
               COUNT(*) AS Tong
        FROM #BD_QST GROUP BY PROV6, AGE_GRP5
    ),
    Den12 AS (
        SELECT PROV6, AGE_GRP5,
               SUM(CASE WHEN GIOI_TINH = 1 THEN 1 ELSE 0 END) AS Nam,
               SUM(CASE WHEN GIOI_TINH = 2 THEN 1 ELSE 0 END) AS Nu,
               SUM(CASE WHEN GIOI_TINH = 3 THEN 1 ELSE 0 END) AS Khac,
               SUM(CASE WHEN GIOI_TINH = 9 THEN 1 ELSE 0 END) AS GioiNA,
               COUNT(*) AS Tong
        FROM #BD_Approach GROUP BY PROV6, AGE_GRP5
    )
    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, ProvinceCode, ProvinceName, AgeGroup, SortOrder,
                         Nam, Nu, Khac, GioiNA, Tong,
                         Denom_Nam, Denom_Nu, Denom_Khac, Denom_GioiNA, Denom_Tong)
    SELECT 'MTCT1.2', 'PROV_AGE_GENDER_PCT', p.ProvCode, p.ProvName, a.AgeLabel, (p.SortOrd * 10 + a.SortOrd),
           ISNULL(n.Nam, 0), ISNULL(n.Nu, 0), ISNULL(n.Khac, 0), ISNULL(n.GioiNA, 0), ISNULL(n.Tong, 0),
           ISNULL(d.Nam, 0), ISNULL(d.Nu, 0), ISNULL(d.Khac, 0), ISNULL(d.GioiNA, 0), ISNULL(d.Tong, 0)
    FROM @ProvDim p
    CROSS JOIN @AgeDim a
    LEFT JOIN Num12 n ON n.PROV6 = p.ProvCode AND n.AGE_GRP5 = a.AgeCode
    LEFT JOIN Den12 d ON d.PROV6 = p.ProvCode AND d.AGE_GRP5 = a.AgeCode;

    -- -------------------------------------------------------------------------
    -- 3. MTCT1.3: Breakdown 5 Nhóm tuổi (+N/A) x 4 Loại can thiệp x Giới tính
    -- -------------------------------------------------------------------------
    SELECT q.RECORD_ID, q.AGE_GRP5, q.GIOI_TINH,
           CASE WHEN EXISTS (SELECT 1 FROM dbo.CD45_HOAT_DONG h WHERE h.RECORD_ID = q.RECORD_ID AND h.COMPLETE_STATUS = '2' AND h.LOAI_DV = 1 AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)) THEN 1 ELSE 0 END AS HasComm,
           CASE WHEN EXISTS (SELECT 1 FROM dbo.CD45_HOAT_DONG h WHERE h.RECORD_ID = q.RECORD_ID AND h.COMPLETE_STATUS = '2' AND h.LOAI_DV IN (2,3,4) AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate))
                  OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L1 t1 WHERE t1.RECORD_ID = q.RECORD_ID AND t1.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t1.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t1.NGAY_TU_VAN <= @ToDate))
                  OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L2 t2 WHERE t2.RECORD_ID = q.RECORD_ID AND t2.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t2.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t2.NGAY_TU_VAN <= @ToDate)) THEN 1 ELSE 0 END AS HasCouns,
           CASE WHEN EXISTS (SELECT 1 FROM dbo.CD45_CHAN_DOAN c WHERE c.RECORD_ID = q.RECORD_ID AND c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)) THEN 1 ELSE 0 END AS HasRef,
           CASE WHEN EXISTS (SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = q.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate)) THEN 1 ELSE 0 END AS HasAdh
    INTO #BD_MTCT13_Flags
    FROM #BD_QST q;

    ;WITH Cat13 AS (
        SELECT 1 AS Ord, 'COMM' AS CatCode, N'1/ Truyền thông' AS CatName
        UNION ALL SELECT 2, 'COUNS', N'2/ Tư vấn cá nhân (+ Chữa lành)'
        UNION ALL SELECT 3, 'REF',   N'3/ Chuyển gửi'
        UNION ALL SELECT 4, 'ADH',   N'4/ Hỗ trợ tuân thủ điều trị'
        UNION ALL SELECT 5, 'UNIQ',  N'Tổng KH duy nhất (≥1 can thiệp)'
    ),
    Agg13 AS (
        SELECT f.AGE_GRP5,
               'COMM' AS CatCode,
               SUM(CASE WHEN f.HasComm=1 AND f.GIOI_TINH=1 THEN 1 ELSE 0 END) AS Nam,
               SUM(CASE WHEN f.HasComm=1 AND f.GIOI_TINH=2 THEN 1 ELSE 0 END) AS Nu,
               SUM(CASE WHEN f.HasComm=1 AND f.GIOI_TINH=3 THEN 1 ELSE 0 END) AS Khac,
               SUM(CASE WHEN f.HasComm=1 AND f.GIOI_TINH=9 THEN 1 ELSE 0 END) AS GioiNA,
               SUM(f.HasComm) AS Tong
        FROM #BD_MTCT13_Flags f GROUP BY f.AGE_GRP5
        UNION ALL
        SELECT f.AGE_GRP5, 'COUNS',
               SUM(CASE WHEN f.HasCouns=1 AND f.GIOI_TINH=1 THEN 1 ELSE 0 END),
               SUM(CASE WHEN f.HasCouns=1 AND f.GIOI_TINH=2 THEN 1 ELSE 0 END),
               SUM(CASE WHEN f.HasCouns=1 AND f.GIOI_TINH=3 THEN 1 ELSE 0 END),
               SUM(CASE WHEN f.HasCouns=1 AND f.GIOI_TINH=9 THEN 1 ELSE 0 END),
               SUM(f.HasCouns)
        FROM #BD_MTCT13_Flags f GROUP BY f.AGE_GRP5
        UNION ALL
        SELECT f.AGE_GRP5, 'REF',
               SUM(CASE WHEN f.HasRef=1 AND f.GIOI_TINH=1 THEN 1 ELSE 0 END),
               SUM(CASE WHEN f.HasRef=1 AND f.GIOI_TINH=2 THEN 1 ELSE 0 END),
               SUM(CASE WHEN f.HasRef=1 AND f.GIOI_TINH=3 THEN 1 ELSE 0 END),
               SUM(CASE WHEN f.HasRef=1 AND f.GIOI_TINH=9 THEN 1 ELSE 0 END),
               SUM(f.HasRef)
        FROM #BD_MTCT13_Flags f GROUP BY f.AGE_GRP5
        UNION ALL
        SELECT f.AGE_GRP5, 'ADH',
               SUM(CASE WHEN f.HasAdh=1 AND f.GIOI_TINH=1 THEN 1 ELSE 0 END),
               SUM(CASE WHEN f.HasAdh=1 AND f.GIOI_TINH=2 THEN 1 ELSE 0 END),
               SUM(CASE WHEN f.HasAdh=1 AND f.GIOI_TINH=3 THEN 1 ELSE 0 END),
               SUM(CASE WHEN f.HasAdh=1 AND f.GIOI_TINH=9 THEN 1 ELSE 0 END),
               SUM(f.HasAdh)
        FROM #BD_MTCT13_Flags f GROUP BY f.AGE_GRP5
        UNION ALL
        SELECT f.AGE_GRP5, 'UNIQ',
               SUM(CASE WHEN (f.HasComm=1 OR f.HasCouns=1 OR f.HasRef=1 OR f.HasAdh=1) AND f.GIOI_TINH=1 THEN 1 ELSE 0 END),
               SUM(CASE WHEN (f.HasComm=1 OR f.HasCouns=1 OR f.HasRef=1 OR f.HasAdh=1) AND f.GIOI_TINH=2 THEN 1 ELSE 0 END),
               SUM(CASE WHEN (f.HasComm=1 OR f.HasCouns=1 OR f.HasRef=1 OR f.HasAdh=1) AND f.GIOI_TINH=3 THEN 1 ELSE 0 END),
               SUM(CASE WHEN (f.HasComm=1 OR f.HasCouns=1 OR f.HasRef=1 OR f.HasAdh=1) AND f.GIOI_TINH=9 THEN 1 ELSE 0 END),
               SUM(CASE WHEN (f.HasComm=1 OR f.HasCouns=1 OR f.HasRef=1 OR f.HasAdh=1) THEN 1 ELSE 0 END)
        FROM #BD_MTCT13_Flags f GROUP BY f.AGE_GRP5
    )
    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, AgeGroup, CategoryCode, CategoryName, SortOrder, Nam, Nu, Khac, GioiNA, Tong)
    SELECT 'MTCT1.3', 'AGE_INTERV_GENDER', a.AgeLabel, c.CatCode, c.CatName, (a.SortOrd * 10 + c.Ord),
           ISNULL(g.Nam, 0), ISNULL(g.Nu, 0), ISNULL(g.Khac, 0), ISNULL(g.GioiNA, 0), ISNULL(g.Tong, 0)
    FROM @AgeDim a
    CROSS JOIN Cat13 c
    LEFT JOIN Agg13 g ON g.AGE_GRP5 = a.AgeCode AND g.CatCode = c.CatCode;

    -- -------------------------------------------------------------------------
    -- 4. MTCT-KQ1.1, MTCT-KQ2.2, MTCT-KQ4.1: Breakdown theo 6 Tỉnh (chỉ số tổng)
    -- -------------------------------------------------------------------------
    ;WITH KQ11_Agg AS (
        SELECT PROV6, COUNT(DISTINCT MA_NHOM) AS Cnt
        FROM (
            SELECT kh.PROV6, kh.MA_NHOM FROM #BD_KH kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
            WHERE h.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)
            UNION
            SELECT kh.PROV6, kh.MA_NHOM FROM #BD_KH kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
            WHERE q.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate)
            UNION
            SELECT kh.PROV6, kh.MA_NHOM FROM #BD_KH kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
            WHERE c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
        ) t
        WHERE t.MA_NHOM IS NOT NULL AND t.MA_NHOM <> ''
        GROUP BY PROV6
    )
    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, ProvinceCode, ProvinceName, SortOrder, Tong)
    SELECT 'MTCT-KQ1.1', 'PROV_ONLY', p.ProvCode, p.ProvName, p.SortOrd, ISNULL(k.Cnt, 0)
    FROM @ProvDim p LEFT JOIN KQ11_Agg k ON k.PROV6 = p.ProvCode;

    ;WITH KQ22_Agg AS (
        SELECT CASE
                   WHEN n.city_code IN ('HDU','HPG') THEN 'HPG'
                   WHEN n.city_code IN ('BDU','VTB','HCM') THEN 'HCM'
                   WHEN n.city_code IN ('HNA','NDH','NBI') THEN 'NBI'
                   WHEN n.city_code IN ('TBH','HYE') THEN 'HYE'
                   ELSE n.city_code
               END AS PROV6,
               COUNT(DISTINCT n.manhom_tbh) AS Cnt
        FROM dbo.BVTL_NHOM_TBH n
        WHERE n.maduan = 'CD45' AND ISNULL(n.IS_ACTIVE, 1) = 1
          AND (@CityCode IS NULL OR @CityCode = '' OR n.city_code IN (SELECT Code FROM @MappedCityCodes))
          AND (@MaNhom IS NULL OR @MaNhom = '' OR n.manhom_tbh IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom) OR n.manhom_tbh_map IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom))
        GROUP BY CASE
                   WHEN n.city_code IN ('HDU','HPG') THEN 'HPG'
                   WHEN n.city_code IN ('BDU','VTB','HCM') THEN 'HCM'
                   WHEN n.city_code IN ('HNA','NDH','NBI') THEN 'NBI'
                   WHEN n.city_code IN ('TBH','HYE') THEN 'HYE'
                   ELSE n.city_code
               END
    )
    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, ProvinceCode, ProvinceName, SortOrder, Tong)
    SELECT 'MTCT-KQ2.2', 'PROV_ONLY', p.ProvCode, p.ProvName, p.SortOrd, ISNULL(k.Cnt, 0)
    FROM @ProvDim p LEFT JOIN KQ22_Agg k ON k.PROV6 = p.ProvCode;

    ;WITH KQ41_Agg AS (
        SELECT kh.PROV6, COUNT(DISTINCT LTRIM(RTRIM(c.CO_SO_Y_TE))) AS Cnt
        FROM dbo.CD45_CHAN_DOAN c INNER JOIN #BD_KH kh ON c.RECORD_ID = kh.RECORD_ID
        WHERE c.COMPLETE_STATUS = '2' AND c.CO_SO_Y_TE IS NOT NULL AND LTRIM(RTRIM(c.CO_SO_Y_TE)) <> ''
          AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
        GROUP BY kh.PROV6
    )
    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, ProvinceCode, ProvinceName, SortOrder, Tong)
    SELECT 'MTCT-KQ4.1', 'PROV_ONLY', p.ProvCode, p.ProvName, p.SortOrd, ISNULL(k.Cnt, 0)
    FROM @ProvDim p LEFT JOIN KQ41_Agg k ON k.PROV6 = p.ProvCode;

    -- -------------------------------------------------------------------------
    -- 5. MTCT-KQ1.3: Breakdown 6 Tỉnh x Giới tính (từ Cấu hình Dự án)
    -- -------------------------------------------------------------------------
    DECLARE @ResolvedCfgYear INT = (SELECT TOP 1 NAM FROM dbo.CD45_CHI_SO_DU_AN_CONFIG WHERE MA_KY = @CfgKy ORDER BY CASE WHEN NAM = @CfgYear THEN 0 ELSE 1 END, NAM DESC);
    IF @HasGroupFilter = 0 AND @ResolvedCfgYear IS NOT NULL
    BEGIN
        DECLARE @FilterProv6 TABLE (ProvCode VARCHAR(10));
        IF @CityCode IS NULL OR @CityCode = ''
            INSERT INTO @FilterProv6 VALUES ('HNO'),('HPG'),('HCM'),('NAN'),('NBI'),('HYE');
        ELSE
            INSERT INTO @FilterProv6
            SELECT DISTINCT CASE
                WHEN Code IN ('HDU','HPG') THEN 'HPG'
                WHEN Code IN ('BDU','VTB','HCM') THEN 'HCM'
                WHEN Code IN ('HNA','NDH','NBI') THEN 'NBI'
                WHEN Code IN ('TBH','HYE') THEN 'HYE'
                ELSE Code END
            FROM @MappedCityCodes;

        ;WITH KQ13_Agg AS (
            SELECT fp.ProvCode,
                   ISNULL(MAX(CASE WHEN c.MA_THAM_SO = 'CFG_KQ1_3_' + fp.ProvCode + '_NAM'  THEN c.GIA_TRI END), 0) AS Nam,
                   ISNULL(MAX(CASE WHEN c.MA_THAM_SO = 'CFG_KQ1_3_' + fp.ProvCode + '_NU'   THEN c.GIA_TRI END), 0) AS Nu,
                   ISNULL(MAX(CASE WHEN c.MA_THAM_SO = 'CFG_KQ1_3_' + fp.ProvCode + '_KHAC' THEN c.GIA_TRI END), 0) AS Khac
            FROM @FilterProv6 fp
            LEFT JOIN dbo.CD45_CHI_SO_DU_AN_CONFIG c
              ON c.NAM = @ResolvedCfgYear AND c.MA_KY = @CfgKy AND c.CHI_SO_CODE = 'MTCT-KQ1.3'
             AND c.MA_THAM_SO IN ('CFG_KQ1_3_' + fp.ProvCode + '_NAM', 'CFG_KQ1_3_' + fp.ProvCode + '_NU', 'CFG_KQ1_3_' + fp.ProvCode + '_KHAC')
            GROUP BY fp.ProvCode
        )
        INSERT INTO #BD_Out (ChiSoCode, BreakdownType, ProvinceCode, ProvinceName, SortOrder, Nam, Nu, Khac, GioiNA, Tong)
        SELECT 'MTCT-KQ1.3', 'PROV_GENDER', p.ProvCode, p.ProvName, p.SortOrd,
               ISNULL(a.Nam, 0), ISNULL(a.Nu, 0), ISNULL(a.Khac, 0), 0, (ISNULL(a.Nam, 0) + ISNULL(a.Nu, 0) + ISNULL(a.Khac, 0))
        FROM @ProvDim p LEFT JOIN KQ13_Agg a ON a.ProvCode = p.ProvCode;
    END

    -- -------------------------------------------------------------------------
    -- 6. MTCT-KQ3.1: Breakdown 5 Loại can thiệp x Giới tính (Lượt & KH duy nhất)
    -- -------------------------------------------------------------------------
    SELECT kh.RECORD_ID, kh.GIOI_TINH, 2 AS LoaiCT INTO #BD_KQ31 FROM #BD_KH kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID WHERE h.COMPLETE_STATUS = '2' AND h.LOAI_DV = 1 AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.GIOI_TINH, 3 AS LoaiCT FROM #BD_KH kh INNER JOIN dbo.CD45_TU_VAN_L1 t1 ON kh.RECORD_ID = t1.RECORD_ID WHERE t1.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t1.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t1.NGAY_TU_VAN <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.GIOI_TINH, 3 AS LoaiCT FROM #BD_KH kh INNER JOIN dbo.CD45_TU_VAN_L2 t2 ON kh.RECORD_ID = t2.RECORD_ID WHERE t2.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t2.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t2.NGAY_TU_VAN <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.GIOI_TINH, 4 AS LoaiCT FROM #BD_KH kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID WHERE c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.GIOI_TINH, 1 AS LoaiCT FROM #BD_KH kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID WHERE q.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate)
    UNION ALL
    SELECT kh.RECORD_ID, kh.GIOI_TINH, 5 AS LoaiCT FROM #BD_KH kh INNER JOIN dbo.CD45_TUAN_THU tt ON kh.RECORD_ID = tt.RECORD_ID WHERE tt.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate);

    DECLARE @Map31 TABLE (LoaiCT INT, SortOrd INT, CatCode VARCHAR(20), CatName NVARCHAR(150));
    INSERT INTO @Map31 VALUES
        (2, 1, 'COMM',   N'Truyền thông (Communication)'),
        (3, 2, 'COUNS',  N'Tư vấn cá nhân (Individual counselling)'),
        (4, 3, 'REF',    N'Chuyển gửi (Referrals)'),
        (1, 4, 'SCREEN', N'Sàng lọc (Screening)'),
        (5, 5, 'ADH',    N'Hỗ trợ tuân thủ điều trị (Treatment adherence)');

    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, CategoryCode, CategoryName, SortOrder, Nam, Nu, Khac, GioiNA, Tong)
    SELECT 'MTCT-KQ3.1_LUOT', 'KQ31_INTERV', m.CatCode, m.CatName, m.SortOrd,
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 1 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 2 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 3 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 9 THEN 1 ELSE 0 END), 0),
           COUNT(d.RECORD_ID)
    FROM @Map31 m LEFT JOIN #BD_KQ31 d ON d.LoaiCT = m.LoaiCT
    GROUP BY m.LoaiCT, m.SortOrd, m.CatCode, m.CatName;

    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, CategoryCode, CategoryName, SortOrder, Nam, Nu, Khac, GioiNA, Tong)
    SELECT 'MTCT-KQ3.1_KH', 'KQ31_INTERV', m.CatCode, m.CatName, m.SortOrd,
           COUNT(DISTINCT CASE WHEN d.GIOI_TINH = 1 THEN d.RECORD_ID END),
           COUNT(DISTINCT CASE WHEN d.GIOI_TINH = 2 THEN d.RECORD_ID END),
           COUNT(DISTINCT CASE WHEN d.GIOI_TINH = 3 THEN d.RECORD_ID END),
           COUNT(DISTINCT CASE WHEN d.GIOI_TINH = 9 THEN d.RECORD_ID END),
           COUNT(DISTINCT d.RECORD_ID)
    FROM @Map31 m LEFT JOIN #BD_KQ31 d ON d.LoaiCT = m.LoaiCT
    GROUP BY m.LoaiCT, m.SortOrd, m.CatCode, m.CatName;

    -- -------------------------------------------------------------------------
    -- 7. MTCT-KQ3.2: Breakdown 3 Loại chữa lành x Giới tính (Lượt & KH)
    -- -------------------------------------------------------------------------
    SELECT kh.RECORD_ID, kh.GIOI_TINH, h.LOAI_DV
    INTO #BD_KQ32
    FROM #BD_KH kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
    WHERE h.COMPLETE_STATUS = '2' AND h.LOAI_DV IN (2, 3, 4)
      AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate)
      AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate);

    DECLARE @Map32 TABLE (LoaiDV TINYINT, SortOrd INT, CatCode VARCHAR(20), CatName NVARCHAR(150));
    INSERT INTO @Map32 VALUES
        (4, 1, 'ART',   N'Sinh hoạt dựa vào nghệ thuật (Art-based therapy)'),
        (3, 2, 'HEAL',  N'Vòng tròn chia sẻ (Healing circles)'),
        (2, 3, 'OTHER', N'Các hình thức khác / Sinh hoạt nhóm (Others)');

    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, CategoryCode, CategoryName, SortOrder, Nam, Nu, Khac, GioiNA, Tong)
    SELECT 'MTCT-KQ3.2_LUOT', 'KQ32_HEALING', m.CatCode, m.CatName, m.SortOrd,
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 1 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 2 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 3 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 9 THEN 1 ELSE 0 END), 0),
           COUNT(d.RECORD_ID)
    FROM @Map32 m LEFT JOIN #BD_KQ32 d ON d.LOAI_DV = m.LoaiDV
    GROUP BY m.LoaiDV, m.SortOrd, m.CatCode, m.CatName;

    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, CategoryCode, CategoryName, SortOrder, Nam, Nu, Khac, GioiNA, Tong)
    SELECT 'MTCT-KQ3.2_KH', 'KQ32_HEALING', m.CatCode, m.CatName, m.SortOrd,
           COUNT(DISTINCT CASE WHEN d.GIOI_TINH = 1 THEN d.RECORD_ID END),
           COUNT(DISTINCT CASE WHEN d.GIOI_TINH = 2 THEN d.RECORD_ID END),
           COUNT(DISTINCT CASE WHEN d.GIOI_TINH = 3 THEN d.RECORD_ID END),
           COUNT(DISTINCT CASE WHEN d.GIOI_TINH = 9 THEN d.RECORD_ID END),
           COUNT(DISTINCT d.RECORD_ID)
    FROM @Map32 m LEFT JOIN #BD_KQ32 d ON d.LOAI_DV = m.LoaiDV
    GROUP BY m.LoaiDV, m.SortOrd, m.CatCode, m.CatName;

    -- -------------------------------------------------------------------------
    -- 8. MTCT-KQ4.2, KQ4.3, KQ4.4: Breakdown 5 Nhóm tuổi (+N/A) x Giới tính
    -- -------------------------------------------------------------------------
    SELECT DISTINCT kh.RECORD_ID, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #BD_F6
    FROM #BD_KH kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
    WHERE c.COMPLETE_STATUS = '2'
      AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate)
      AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate);

    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, AgeGroup, SortOrder, Nam, Nu, Khac, GioiNA, Tong)
    SELECT 'MTCT-KQ4.2', 'AGE_GENDER_NUM', a.AgeLabel, a.SortOrd,
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 1 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 2 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 3 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 9 THEN 1 ELSE 0 END), 0),
           COUNT(d.RECORD_ID)
    FROM @AgeDim a LEFT JOIN #BD_F6 d ON d.AGE_GRP5 = a.AgeCode
    GROUP BY a.AgeCode, a.AgeLabel, a.SortOrd;

    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, AgeGroup, SortOrder, Nam, Nu, Khac, GioiNA, Tong)
    SELECT 'MTCT-KQ4.3', BreakdownType, AgeGroup, SortOrder, Nam, Nu, Khac, GioiNA, Tong
    FROM #BD_Out WHERE ChiSoCode = 'MTCT-KQ4.2';

    SELECT DISTINCT kh.RECORD_ID, kh.GIOI_TINH, kh.AGE_GRP5
    INTO #BD_KQ44
    FROM #BD_KH kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
    WHERE c.COMPLETE_STATUS = '2'
      AND (c.HINH_THUC_DIEU_TRI LIKE '%1%' OR c.HINH_THUC_DIEU_TRI LIKE '%2%')
      AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
      AND EXISTS (SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = kh.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate));

    INSERT INTO #BD_Out (ChiSoCode, BreakdownType, AgeGroup, SortOrder, Nam, Nu, Khac, GioiNA, Tong)
    SELECT 'MTCT-KQ4.4', 'AGE_GENDER_NUM', a.AgeLabel, a.SortOrd,
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 1 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 2 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 3 THEN 1 ELSE 0 END), 0),
           ISNULL(SUM(CASE WHEN d.GIOI_TINH = 9 THEN 1 ELSE 0 END), 0),
           COUNT(d.RECORD_ID)
    FROM @AgeDim a LEFT JOIN #BD_KQ44 d ON d.AGE_GRP5 = a.AgeCode
    GROUP BY a.AgeCode, a.AgeLabel, a.SortOrd;

    SELECT
        ChiSoCode, BreakdownType, ProvinceCode, ProvinceName, AgeGroup,
        CategoryCode, CategoryName, SortOrder,
        Nam, Nu, Khac, GioiNA, Tong,
        Denom_Nam, Denom_Nu, Denom_Khac, Denom_GioiNA, Denom_Tong
    FROM #BD_Out
    ORDER BY ChiSoCode, SortOrder, ID;

    DROP TABLE #BD_KH, #BD_Out, #BD_Approach, #BD_F2Comm, #BD_QST, #BD_QST_Pos,
               #BD_QST_Pos_F6, #BD_F5, #BD_MTCT13_Flags, #BD_KQ31, #BD_KQ32, #BD_F6, #BD_KQ44;
END
GO

-- ============================================================================
-- 4. CẬP NHẬT SP_CD45_GetBaoCaoChiSo_DrillDown (Hỗ trợ 5 nhóm tuổi mới, 6 Tỉnh & Loại CT)
-- ============================================================================
CREATE OR ALTER PROC dbo.SP_CD45_GetBaoCaoChiSo_DrillDown
    @ChiTieuCode  VARCHAR(50),
    @FromDate     DATE         = NULL,
    @ToDate       DATE         = NULL,
    @CityCode     VARCHAR(100) = NULL,
    @MaNhom       VARCHAR(100) = NULL,
    @IsCumulative BIT          = 1,
    @DoiTuong     INT          = NULL,
    @GioiTinh     INT          = NULL,
    @NhomTuoi     INT          = NULL, -- 1=18-24, 2=25-35, 3=36-45, 4=46-55, 5=56+, 9=N/A
    @Prov6        VARCHAR(10)  = NULL, -- HNO, HPG, HCM, NAN, NBI, HYE
    @SubType      VARCHAR(30)  = NULL  -- COMM, COUNS, REF, SCREEN, ADH, ART, HEAL, OTHER
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @EffFromDate DATE = CASE WHEN @IsCumulative = 1 THEN NULL ELSE @FromDate END;
    DECLARE @RefYear INT = YEAR(ISNULL(@ToDate, GETDATE()));

    DECLARE @Var_MaNhomStd VARCHAR(50) = @MaNhom;
    DECLARE @Var_MaNhomMap VARCHAR(50) = @MaNhom;
    IF @MaNhom IS NOT NULL AND @MaNhom <> ''
    BEGIN
        SELECT TOP 1 @Var_MaNhomStd = manhom_tbh, @Var_MaNhomMap = manhom_tbh_map
        FROM dbo.BVTL_NHOM_TBH WHERE manhom_tbh = @MaNhom OR manhom_tbh_map = @MaNhom;
    END

    DECLARE @MappedCityCodes TABLE (Code VARCHAR(10));
    IF @CityCode IS NOT NULL AND @CityCode <> ''
    BEGIN
        INSERT INTO @MappedCityCodes(Code)
        SELECT DISTINCT m.OldCityCode
        FROM STRING_SPLIT(@CityCode, ',') s
        JOIN dbo.BVTL_MAP_TINH_CU_MOI m ON LTRIM(RTRIM(s.value)) = m.NewCityCode
        UNION
        SELECT DISTINCT LTRIM(RTRIM(s.value))
        FROM STRING_SPLIT(@CityCode, ',') s
        WHERE NOT EXISTS (SELECT 1 FROM dbo.BVTL_MAP_TINH_CU_MOI m WHERE m.NewCityCode = LTRIM(RTRIM(s.value)))
          AND LTRIM(RTRIM(s.value)) <> '';
    END

    -- Drill-down TCV (MTCT-KQ1.2, MTCT-KQ2.1)
    IF @ChiTieuCode IN ('MTCT-KQ1.2', 'MTCT-KQ2.1')
    BEGIN
        SELECT
            CAST(tcv.MA_TCV AS VARCHAR(50)) AS RECORD_ID,
            tcv.CITY_CODE,
            tcv.MA_NHOM,
            tcv.MA_TCV,
            CASE tcv.GIOI_TINH WHEN 1 THEN N'Nam' WHEN 2 THEN N'Nữ' ELSE N'Khác / Chưa rõ' END AS DOI_TUONG_TEXT,
            CONVERT(VARCHAR(10), ISNULL(tcv.CreatedDate, GETDATE()), 103) AS NGAY_THUC_HIEN,
            tcv.TEN_TCV + CASE WHEN tcv.IsActive = 1 THEN N' (Đang hoạt động)' ELSE N' (Ngừng hoạt động)' END AS CHI_TIET
        FROM dbo.CD45_NHOM_TCV tcv
        WHERE tcv.MADUAN = 'CD45'
          AND (@ChiTieuCode <> 'MTCT-KQ1.2' OR ISNULL(tcv.LA_TCV_NAM_1, 1) = 1)
          AND (@ChiTieuCode <> 'MTCT-KQ2.1' OR tcv.IsActive = 1)
          AND (@CityCode IS NULL OR @CityCode = '' OR tcv.CITY_CODE IN (SELECT Code FROM @MappedCityCodes))
          AND (@MaNhom IS NULL OR @MaNhom = '' OR tcv.MA_NHOM IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom))
          AND (@GioiTinh IS NULL OR @GioiTinh = 0 OR (@GioiTinh = 1 AND tcv.GIOI_TINH = 1) OR (@GioiTinh = 2 AND tcv.GIOI_TINH = 2) OR (@GioiTinh = 3 AND ISNULL(tcv.GIOI_TINH, 3) NOT IN (1, 2)))
        ORDER BY tcv.CITY_CODE, tcv.MA_NHOM, TRY_CAST(tcv.MA_TCV AS INT);
        RETURN;
    END

    -- Tập KH chuẩn v2.0 (thêm PROV6 và 5 nhóm tuổi + N/A)
    SELECT
        kh.RECORD_ID,
        kh.CITY_CODE,
        CASE
            WHEN kh.CITY_CODE IN ('HDU', 'HPG') THEN 'HPG'
            WHEN kh.CITY_CODE IN ('BDU', 'VTB', 'HCM') THEN 'HCM'
            WHEN kh.CITY_CODE IN ('HNA', 'NDH', 'NBI') THEN 'NBI'
            WHEN kh.CITY_CODE IN ('TBH', 'HYE') THEN 'HYE'
            ELSE kh.CITY_CODE
        END AS PROV6,
        kh.MA_NHOM,
        kh.DOI_TUONG,
        CASE kh.DOI_TUONG
            WHEN 1 THEN 'PUD' WHEN 2 THEN 'PLHIV' WHEN 3 THEN 'TG'
            WHEN 4 THEN 'MSM' WHEN 5 THEN 'SW' ELSE N'Khác'
        END AS DOI_TUONG_TEXT,
        kh.NGAY_THAM_GIA,
        CASE
            WHEN kh.GIOI_TINH_TU_XD IN (3, 4) OR kh.GIOI_TINH_KHAI_SINH = 3 THEN 3
            WHEN kh.GIOI_TINH_TU_XD = 1 OR (kh.GIOI_TINH_TU_XD IS NULL AND kh.GIOI_TINH_KHAI_SINH = 1) THEN 1
            WHEN kh.GIOI_TINH_TU_XD = 2 OR (kh.GIOI_TINH_TU_XD IS NULL AND kh.GIOI_TINH_KHAI_SINH = 2) THEN 2
            ELSE 9
        END AS GIOI_TINH,
        CASE
            WHEN kh.NAM_SINH IS NULL OR kh.NAM_SINH < 1900 OR kh.NAM_SINH > @RefYear OR (@RefYear - kh.NAM_SINH) < 18 THEN 9
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 18 AND 24 THEN 1
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 25 AND 35 THEN 2
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 36 AND 45 THEN 3
            WHEN (@RefYear - kh.NAM_SINH) BETWEEN 46 AND 55 THEN 4
            ELSE 5
        END AS AGE_GRP5
    INTO #TmpKH_Full
    FROM dbo.CD45_KH kh
    WHERE (@CityCode IS NULL OR @CityCode = '' OR kh.CITY_CODE IN (SELECT Code FROM @MappedCityCodes))
      AND (@MaNhom IS NULL OR @MaNhom = '' OR kh.MA_NHOM IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom) OR kh.REDCAP_DAG IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom))
      AND kh.COMPLETE_STATUS = '2';

    SELECT * INTO #TmpKH FROM #TmpKH_Full
    WHERE (@DoiTuong IS NULL OR @DoiTuong = 0 OR DOI_TUONG = @DoiTuong)
      AND (@GioiTinh IS NULL OR @GioiTinh = 0 OR (@GioiTinh = 3 AND GIOI_TINH IN (3, 9)) OR GIOI_TINH = @GioiTinh)
      AND (@NhomTuoi IS NULL OR @NhomTuoi = 0 OR AGE_GRP5 = @NhomTuoi)
      AND (@Prov6 IS NULL OR @Prov6 = '' OR PROV6 = @Prov6);

    CREATE CLUSTERED INDEX IX_DD_TmpKH ON #TmpKH(RECORD_ID);

    -- Drill-down CBO (MTCT-KQ1.1, KQ1.1_CBO, MTCT-KQ2.2) hỗ trợ @Prov6
    IF @ChiTieuCode IN ('MTCT-KQ1.1', 'KQ1.1_CBO', 'MTCT-KQ2.2')
    BEGIN
        IF @ChiTieuCode = 'MTCT-KQ2.2'
        BEGIN
            SELECT n.manhom_tbh AS RECORD_ID, n.city_code AS CITY_CODE, ISNULL(n.manhom_tbh_map, n.manhom_tbh) AS MA_NHOM,
                   '' AS MA_TCV, N'CBO/DNXH' AS DOI_TUONG_TEXT, '' AS NGAY_THUC_HIEN, n.tennhom_tbh AS CHI_TIET
            FROM dbo.BVTL_NHOM_TBH n
            WHERE n.maduan = 'CD45' AND ISNULL(n.IS_ACTIVE, 1) = 1
              AND (@CityCode IS NULL OR @CityCode = '' OR n.city_code IN (SELECT Code FROM @MappedCityCodes))
              AND (@MaNhom IS NULL OR @MaNhom = '' OR n.manhom_tbh IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom) OR n.manhom_tbh_map IN (@Var_MaNhomStd, @Var_MaNhomMap, @MaNhom))
              AND (@Prov6 IS NULL OR @Prov6 = '' OR (
                    CASE WHEN n.city_code IN ('HDU','HPG') THEN 'HPG'
                         WHEN n.city_code IN ('BDU','VTB','HCM') THEN 'HCM'
                         WHEN n.city_code IN ('HNA','NDH','NBI') THEN 'NBI'
                         WHEN n.city_code IN ('TBH','HYE') THEN 'HYE'
                         ELSE n.city_code END) = @Prov6)
            ORDER BY n.city_code, n.tennhom_tbh;
        END
        ELSE
        BEGIN
            ;WITH CTE_ActiveGroups AS (
                SELECT DISTINCT kh.MA_NHOM, kh.CITY_CODE, kh.PROV6 FROM #TmpKH_Full kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
                WHERE h.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)
                UNION
                SELECT DISTINCT kh.MA_NHOM, kh.CITY_CODE, kh.PROV6 FROM #TmpKH_Full kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
                WHERE q.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate)
                UNION
                SELECT DISTINCT kh.MA_NHOM, kh.CITY_CODE, kh.PROV6 FROM #TmpKH_Full kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
                WHERE c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
            )
            SELECT DISTINCT g.MA_NHOM AS RECORD_ID, g.CITY_CODE, g.MA_NHOM, '' AS MA_TCV, N'CBO/DNXH' AS DOI_TUONG_TEXT,
                   '' AS NGAY_THUC_HIEN, ISNULL(n.tennhom_tbh, g.MA_NHOM) AS CHI_TIET
            FROM CTE_ActiveGroups g
            LEFT JOIN dbo.BVTL_NHOM_TBH n ON n.maduan = 'CD45' AND (n.manhom_tbh = g.MA_NHOM OR n.manhom_tbh_map = g.MA_NHOM)
            WHERE g.MA_NHOM IS NOT NULL AND g.MA_NHOM <> ''
              AND (@Prov6 IS NULL OR @Prov6 = '' OR g.PROV6 = @Prov6)
            ORDER BY g.CITY_CODE, g.MA_NHOM;
        END
        RETURN;
    END

    -- Drill-down Cơ sở y tế (MTCT-KQ4.1, KQ1.1_CSYT) hỗ trợ @Prov6
    IF @ChiTieuCode IN ('MTCT-KQ4.1', 'KQ1.1_CSYT')
    BEGIN
        SELECT
            LTRIM(RTRIM(c.CO_SO_Y_TE)) AS RECORD_ID,
            MAX(kh.CITY_CODE) AS CITY_CODE,
            '' AS MA_NHOM,
            '' AS MA_TCV,
            N'Cơ sở KCB' AS DOI_TUONG_TEXT,
            CONVERT(VARCHAR(10), MAX(c.NGAY_KHAM), 103) AS NGAY_THUC_HIEN,
            N'Lần khám: 1 - Cơ sở: ' + LTRIM(RTRIM(c.CO_SO_Y_TE)) + N' (' + CAST(COUNT(DISTINCT c.RECORD_ID) AS VARCHAR) + N' KH)' AS CHI_TIET
        FROM dbo.CD45_CHAN_DOAN c
        INNER JOIN #TmpKH_Full kh ON c.RECORD_ID = kh.RECORD_ID
        WHERE c.COMPLETE_STATUS = '2'
          AND c.CO_SO_Y_TE IS NOT NULL AND LTRIM(RTRIM(c.CO_SO_Y_TE)) <> ''
          AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
          AND (@Prov6 IS NULL OR @Prov6 = '' OR kh.PROV6 = @Prov6)
        GROUP BY LTRIM(RTRIM(c.CO_SO_Y_TE))
        ORDER BY RECORD_ID;
        RETURN;
    END

    -- Cohort Approach cho MTCT1.1 - 1.3
    SELECT DISTINCT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, kh.DOI_TUONG_TEXT, kh.NGAY_THAM_GIA
    INTO #DD_Approach
    FROM #TmpKH kh
    WHERE (
        @IsCumulative = 1 AND (@ToDate IS NULL OR kh.NGAY_THAM_GIA IS NULL OR kh.NGAY_THAM_GIA <= @ToDate)
    )
    OR (
        @IsCumulative = 0 AND (
            ((@EffFromDate IS NULL OR kh.NGAY_THAM_GIA >= @EffFromDate) AND (@ToDate IS NULL OR kh.NGAY_THAM_GIA <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_HOAT_DONG h WHERE h.RECORD_ID = kh.RECORD_ID AND h.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_QST q WHERE q.RECORD_ID = kh.RECORD_ID AND q.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_CHAN_DOAN c WHERE c.RECORD_ID = kh.RECORD_ID AND c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L1 t1 WHERE t1.RECORD_ID = kh.RECORD_ID AND t1.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t1.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t1.NGAY_TU_VAN <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L2 t2 WHERE t2.RECORD_ID = kh.RECORD_ID AND t2.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t2.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t2.NGAY_TU_VAN <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = kh.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate))
            OR EXISTS (SELECT 1 FROM dbo.CD45_HO_TRO_XH xh WHERE xh.RECORD_ID = kh.RECORD_ID AND xh.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR xh.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR xh.NGAY_HO_TRO <= @ToDate))
        )
    );

    -- MTCT1.1_DEN / MTCT1.2_DEN
    IF @ChiTieuCode IN ('MTCT1.1_DEN', 'MTCT1.2_DEN')
    BEGIN
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, '' AS MA_TCV, DOI_TUONG_TEXT,
               CONVERT(VARCHAR(10), NGAY_THAM_GIA, 103) AS NGAY_THUC_HIEN,
               N'Hồ sơ khách hàng tiếp cận (F1)' AS CHI_TIET
        FROM #DD_Approach ORDER BY NGAY_THAM_GIA DESC, RECORD_ID;
    END
    -- MTCT1.1 / MTCT1.1_NUM / KQ3.1_2_KH
    ELSE IF @ChiTieuCode IN ('MTCT1.1', 'MTCT1.1_NUM', 'KQ3.1_2_KH')
         OR (@ChiTieuCode IN ('MTCT-KQ3.1_KH') AND @SubType = 'COMM')
    BEGIN
        ;WITH CTE AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, h.MA_TCV, kh.DOI_TUONG_TEXT, h.NGAY_HOAT_DONG,
                   CONVERT(VARCHAR(10), h.NGAY_HOAT_DONG, 103) AS NGAY_THUC_HIEN,
                   N'Truyền thông: ' + ISNULL(h.CHU_DE, '') AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY h.NGAY_HOAT_DONG DESC, h.REPEAT_INSTANCE DESC) AS rn
            FROM #DD_Approach kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
            WHERE h.COMPLETE_STATUS = '2' AND h.LOAI_DV = 1
              AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE WHERE rn = 1 ORDER BY NGAY_HOAT_DONG DESC, RECORD_ID;
    END
    -- KQ3.1_2_LUOT
    ELSE IF @ChiTieuCode = 'KQ3.1_2_LUOT'
         OR (@ChiTieuCode IN ('MTCT-KQ3.1_LUOT', 'MTCT-KQ3.1') AND @SubType = 'COMM')
    BEGIN
        SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, h.MA_TCV, kh.DOI_TUONG_TEXT,
               CONVERT(VARCHAR(10), h.NGAY_HOAT_DONG, 103) AS NGAY_THUC_HIEN,
               N'Lần ' + CAST(ISNULL(h.REPEAT_INSTANCE, 1) AS VARCHAR) + N' - Truyền thông: ' + ISNULL(h.CHU_DE, '') AS CHI_TIET
        FROM #TmpKH kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
        WHERE h.COMPLETE_STATUS = '2' AND h.LOAI_DV = 1
          AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)
        ORDER BY h.NGAY_HOAT_DONG DESC, kh.RECORD_ID;
    END
    -- MTCT1.2 / MTCT1.2_NUM / KQ3.1_1_KH
    ELSE IF @ChiTieuCode IN ('MTCT1.2', 'MTCT1.2_NUM', 'KQ3.1_1_KH')
         OR (@ChiTieuCode = 'MTCT-KQ3.1_KH' AND @SubType = 'SCREEN')
    BEGIN
        ;WITH CTE AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, q.MA_TCV, kh.DOI_TUONG_TEXT, q.NGAY_SANG_LOC,
                   CONVERT(VARCHAR(10), q.NGAY_SANG_LOC, 103) AS NGAY_THUC_HIEN,
                   N'Điểm QST: ' + CAST(ISNULL(q.DIEM_QST, 0) AS VARCHAR) + N' (Mức ' + CAST(ISNULL(q.MUC_QST, 0) AS VARCHAR) + ')' AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY q.NGAY_SANG_LOC DESC, q.REPEAT_INSTANCE DESC) AS rn
            FROM #DD_Approach kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
            WHERE q.COMPLETE_STATUS = '2'
              AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate)
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE WHERE rn = 1 ORDER BY NGAY_SANG_LOC DESC, RECORD_ID;
    END
    -- KQ3.1_1_LUOT
    ELSE IF @ChiTieuCode = 'KQ3.1_1_LUOT'
         OR (@ChiTieuCode IN ('MTCT-KQ3.1_LUOT', 'MTCT-KQ3.1') AND @SubType = 'SCREEN')
    BEGIN
        SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, q.MA_TCV, kh.DOI_TUONG_TEXT,
               CONVERT(VARCHAR(10), q.NGAY_SANG_LOC, 103) AS NGAY_THUC_HIEN,
               N'Lần ' + CAST(ISNULL(q.REPEAT_INSTANCE, 1) AS VARCHAR) + N' - Điểm QST: ' + CAST(ISNULL(q.DIEM_QST, 0) AS VARCHAR) + N' (Mức ' + CAST(ISNULL(q.MUC_QST, 0) AS VARCHAR) + ')' AS CHI_TIET
        FROM #TmpKH kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
        WHERE q.COMPLETE_STATUS = '2'
          AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate)
        ORDER BY q.NGAY_SANG_LOC DESC, kh.RECORD_ID;
    END
    -- MTCT1.3 (hỗ trợ lọc theo từng trụ cột @SubType = COMM / COUNS / REF / ADH / UNIQ - 1 dòng / KH)
    ELSE IF @ChiTieuCode IN ('MTCT1.3', 'MTCT1.3_SUB')
    BEGIN
        ;WITH CTE_M13 AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, '' AS MA_TCV, kh.DOI_TUONG_TEXT, q.NGAY_SANG_LOC,
                   CONVERT(VARCHAR(10), q.NGAY_SANG_LOC, 103) AS NGAY_THUC_HIEN,
                   CASE @SubType
                       WHEN 'COMM'  THEN N'Đã QST & nhận Truyền thông (F2)'
                       WHEN 'COUNS' THEN N'Đã QST & nhận Tư vấn cá nhân / Chữa lành'
                       WHEN 'REF'   THEN N'Đã QST & được Chuyển gửi khám (F6)'
                       WHEN 'ADH'   THEN N'Đã QST & nhận Hỗ trợ tuân thủ (F5)'
                       ELSE N'Đã QST & nhận >= 1 can thiệp CBO'
                   END AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY q.NGAY_SANG_LOC DESC, q.REPEAT_INSTANCE DESC) AS rn
            FROM #DD_Approach kh
            INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID AND q.COMPLETE_STATUS = '2'
              AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate)
            WHERE (
                (@SubType = 'COMM' AND EXISTS (SELECT 1 FROM dbo.CD45_HOAT_DONG h WHERE h.RECORD_ID = kh.RECORD_ID AND h.COMPLETE_STATUS = '2' AND h.LOAI_DV = 1 AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)))
                OR (@SubType = 'COUNS' AND (
                    EXISTS (SELECT 1 FROM dbo.CD45_HOAT_DONG h WHERE h.RECORD_ID = kh.RECORD_ID AND h.COMPLETE_STATUS = '2' AND h.LOAI_DV IN (2,3,4) AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate))
                    OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L1 t1 WHERE t1.RECORD_ID = kh.RECORD_ID AND t1.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t1.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t1.NGAY_TU_VAN <= @ToDate))
                    OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L2 t2 WHERE t2.RECORD_ID = kh.RECORD_ID AND t2.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t2.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t2.NGAY_TU_VAN <= @ToDate))
                ))
                OR (@SubType = 'REF' AND EXISTS (SELECT 1 FROM dbo.CD45_CHAN_DOAN c WHERE c.RECORD_ID = kh.RECORD_ID AND c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)))
                OR (@SubType = 'ADH' AND EXISTS (SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = kh.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate)))
                OR (ISNULL(@SubType, 'UNIQ') IN ('', 'UNIQ') AND (
                    EXISTS (SELECT 1 FROM dbo.CD45_HOAT_DONG h WHERE h.RECORD_ID = kh.RECORD_ID AND h.COMPLETE_STATUS = '2' AND h.LOAI_DV IN (1,2,3,4) AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate))
                    OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L1 t1 WHERE t1.RECORD_ID = kh.RECORD_ID AND t1.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t1.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t1.NGAY_TU_VAN <= @ToDate))
                    OR EXISTS (SELECT 1 FROM dbo.CD45_TU_VAN_L2 t2 WHERE t2.RECORD_ID = kh.RECORD_ID AND t2.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR t2.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR t2.NGAY_TU_VAN <= @ToDate))
                    OR EXISTS (SELECT 1 FROM dbo.CD45_CHAN_DOAN c WHERE c.RECORD_ID = kh.RECORD_ID AND c.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate))
                    OR EXISTS (SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = kh.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate))
                ))
            )
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE_M13 WHERE rn = 1 ORDER BY NGAY_SANG_LOC DESC, RECORD_ID;
    END
    -- MTCT1.4_DEN
    ELSE IF @ChiTieuCode = 'MTCT1.4_DEN'
    BEGIN
        ;WITH CTE AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, q.MA_TCV, kh.DOI_TUONG_TEXT, q.NGAY_SANG_LOC,
                   CONVERT(VARCHAR(10), q.NGAY_SANG_LOC, 103) AS NGAY_THUC_HIEN,
                   N'QST Dương tính - Điểm: ' + CAST(ISNULL(q.DIEM_QST, 0) AS VARCHAR) + N' (Mức ' + CAST(ISNULL(q.MUC_QST, 0) AS VARCHAR) + ')' AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY q.MUC_QST ASC, q.NGAY_SANG_LOC DESC) AS rn
            FROM #TmpKH kh INNER JOIN dbo.CD45_QST q ON kh.RECORD_ID = q.RECORD_ID
            WHERE q.COMPLETE_STATUS = '2' AND q.MUC_QST IN (1, 2)
              AND (@EffFromDate IS NULL OR q.NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR q.NGAY_SANG_LOC <= @ToDate)
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE WHERE rn = 1 ORDER BY NGAY_SANG_LOC DESC, RECORD_ID;
    END
    -- MTCT1.4 / MTCT1.4_NUM
    ELSE IF @ChiTieuCode IN ('MTCT1.4', 'MTCT1.4_NUM')
    BEGIN
        ;WITH CTE_Pos AS (
            SELECT DISTINCT RECORD_ID FROM dbo.CD45_QST
            WHERE COMPLETE_STATUS = '2' AND MUC_QST IN (1, 2)
              AND (@EffFromDate IS NULL OR NGAY_SANG_LOC >= @EffFromDate) AND (@ToDate IS NULL OR NGAY_SANG_LOC <= @ToDate)
        ),
        CTE AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, c.MA_TCV, kh.DOI_TUONG_TEXT, c.NGAY_KHAM,
                   CONVERT(VARCHAR(10), c.NGAY_KHAM, 103) AS NGAY_THUC_HIEN,
                   N'Lần khám: ' + CAST(ISNULL(c.LAN_KHAM, 1) AS VARCHAR) + N' - Cơ sở: ' + ISNULL(c.CO_SO_Y_TE, '') + CASE WHEN c.CHAN_DOAN_CHINH IS NOT NULL AND c.CHAN_DOAN_CHINH <> '' THEN N' - Chẩn đoán: ' + c.CHAN_DOAN_CHINH ELSE N'' END AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY c.NGAY_KHAM DESC) AS rn
            FROM #TmpKH kh INNER JOIN CTE_Pos p ON kh.RECORD_ID = p.RECORD_ID
            INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
            WHERE c.COMPLETE_STATUS = '2' AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE WHERE rn = 1 ORDER BY NGAY_KHAM DESC, RECORD_ID;
    END
    -- MTCT1.5 / MTCT1.5_NUM / MTCT1.5_DEN
    ELSE IF @ChiTieuCode IN ('MTCT1.5', 'MTCT1.5_NUM', 'MTCT1.5_DEN')
    BEGIN
        ;WITH CTE_F5 AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, tt.MA_TCV, kh.DOI_TUONG_TEXT, tt.NGAY_HO_TRO, tt.TINH_TRANG_SKTT,
                   CONVERT(VARCHAR(10), tt.NGAY_HO_TRO, 103) AS NGAY_THUC_HIEN,
                   CASE tt.TINH_TRANG_SKTT WHEN 1 THEN N'SKTT hiện tại: Tốt hơn' WHEN 2 THEN N'SKTT hiện tại: Không thay đổi' WHEN 3 THEN N'SKTT hiện tại: Xấu hơn' ELSE N'Chưa có đánh giá f5_feeling' END AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY tt.NGAY_HO_TRO DESC, ISNULL(tt.REPEAT_INSTANCE, 1) DESC, tt.ID DESC) AS rn
            FROM #TmpKH kh INNER JOIN dbo.CD45_TUAN_THU tt ON kh.RECORD_ID = tt.RECORD_ID
            WHERE tt.COMPLETE_STATUS = '2' AND ISNULL(tt.HINH_THUC_DIEU_TRI, 0) IN (1, 2, 3, 5)
              AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate)
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE_F5 WHERE rn = 1 AND (@ChiTieuCode = 'MTCT1.5_DEN' OR TINH_TRANG_SKTT = 1)
        ORDER BY NGAY_HO_TRO DESC, RECORD_ID;
    END
    -- KQ3.1_3 (Tư vấn cá nhân)
    ELSE IF @ChiTieuCode IN ('KQ3.1_3_KH', 'KQ3.1_3_LUOT')
         OR (@ChiTieuCode IN ('MTCT-KQ3.1_KH', 'MTCT-KQ3.1_LUOT', 'MTCT-KQ3.1') AND @SubType = 'COUNS')
    BEGIN
        ;WITH CTE_TV AS (
            SELECT RECORD_ID, NGAY_TU_VAN, MA_TCV, N'Tư vấn lần 1 (F7)' AS LOAI FROM dbo.CD45_TU_VAN_L1 WHERE COMPLETE_STATUS = '2'
            UNION ALL
            SELECT RECORD_ID, NGAY_TU_VAN, MA_TCV, N'Tư vấn lần 2+ (F8)' AS LOAI FROM dbo.CD45_TU_VAN_L2 WHERE COMPLETE_STATUS = '2'
        ),
        CTE_R AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, tv.MA_TCV, kh.DOI_TUONG_TEXT, tv.NGAY_TU_VAN,
                   CONVERT(VARCHAR(10), tv.NGAY_TU_VAN, 103) AS NGAY_THUC_HIEN, tv.LOAI AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY tv.NGAY_TU_VAN DESC) AS rn
            FROM #TmpKH kh INNER JOIN CTE_TV tv ON kh.RECORD_ID = tv.RECORD_ID
            WHERE (@EffFromDate IS NULL OR tv.NGAY_TU_VAN >= @EffFromDate) AND (@ToDate IS NULL OR tv.NGAY_TU_VAN <= @ToDate)
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE_R WHERE (@ChiTieuCode LIKE '%_LUOT' OR @ChiTieuCode = 'MTCT-KQ3.1' OR rn = 1)
        ORDER BY NGAY_TU_VAN DESC, RECORD_ID;
    END
    -- KQ3.1_4 / MTCT-KQ4.2 / MTCT-KQ4.3 (Khám SKTT F6)
    ELSE IF @ChiTieuCode IN ('KQ3.1_4_KH', 'KQ3.1_4_LUOT', 'MTCT-KQ4.2', 'MTCT-KQ4.3')
         OR (@ChiTieuCode IN ('MTCT-KQ3.1_KH', 'MTCT-KQ3.1_LUOT', 'MTCT-KQ3.1') AND @SubType = 'REF')
    BEGIN
        ;WITH CTE_R AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, c.MA_TCV, kh.DOI_TUONG_TEXT, c.NGAY_KHAM,
                   CONVERT(VARCHAR(10), c.NGAY_KHAM, 103) AS NGAY_THUC_HIEN,
                   N'Lần khám: ' + CAST(ISNULL(c.LAN_KHAM, 1) AS VARCHAR) + N' - Cơ sở: ' + ISNULL(c.CO_SO_Y_TE, '') + CASE WHEN c.CHAN_DOAN_CHINH IS NOT NULL AND c.CHAN_DOAN_CHINH <> '' THEN N' - Chẩn đoán: ' + c.CHAN_DOAN_CHINH ELSE N'' END AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY c.NGAY_KHAM DESC, c.REPEAT_INSTANCE DESC) AS rn
            FROM #TmpKH kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
            WHERE c.COMPLETE_STATUS = '2'
              AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE_R WHERE (@ChiTieuCode LIKE '%_LUOT' OR @ChiTieuCode = 'MTCT-KQ3.1' OR rn = 1)
        ORDER BY NGAY_KHAM DESC, RECORD_ID;
    END
    -- KQ3.1_5 (Hỗ trợ tuân thủ F5)
    ELSE IF @ChiTieuCode IN ('KQ3.1_5_KH', 'KQ3.1_5_LUOT')
         OR (@ChiTieuCode IN ('MTCT-KQ3.1_KH', 'MTCT-KQ3.1_LUOT', 'MTCT-KQ3.1') AND @SubType = 'ADH')
    BEGIN
        ;WITH CTE_R AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, tt.MA_TCV, kh.DOI_TUONG_TEXT, tt.NGAY_HO_TRO,
                   CONVERT(VARCHAR(10), tt.NGAY_HO_TRO, 103) AS NGAY_THUC_HIEN,
                   N'Hỗ trợ tuân thủ điều trị (Lần ' + CAST(ISNULL(tt.REPEAT_INSTANCE, 1) AS VARCHAR) + ')' AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY tt.NGAY_HO_TRO DESC, tt.REPEAT_INSTANCE DESC) AS rn
            FROM #TmpKH kh INNER JOIN dbo.CD45_TUAN_THU tt ON kh.RECORD_ID = tt.RECORD_ID
            WHERE tt.COMPLETE_STATUS = '2'
              AND (@EffFromDate IS NULL OR tt.NGAY_HO_TRO >= @EffFromDate) AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate)
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE_R WHERE (@ChiTieuCode LIKE '%_LUOT' OR @ChiTieuCode = 'MTCT-KQ3.1' OR rn = 1)
        ORDER BY NGAY_HO_TRO DESC, RECORD_ID;
    END
    -- KQ3.2 (Chữa lành & Sinh hoạt nhóm F2)
    ELSE IF @ChiTieuCode IN ('KQ3.2_1_KH', 'KQ3.2_1_LUOT', 'KQ3.2_2_KH', 'KQ3.2_2_LUOT', 'KQ3.2_3_KH', 'KQ3.2_3_LUOT', 'MTCT-KQ3.2', 'MTCT-KQ3.2_LUOT', 'MTCT-KQ3.2_KH')
    BEGIN
        DECLARE @TargetLoaiDV INT = CASE
            WHEN @SubType = 'ART' OR @ChiTieuCode LIKE 'KQ3.2_2%' THEN 4
            WHEN @SubType = 'HEAL' OR @ChiTieuCode LIKE 'KQ3.2_1%' THEN 3
            ELSE 2
        END;
        ;WITH CTE_R AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, h.MA_TCV, kh.DOI_TUONG_TEXT, h.NGAY_HOAT_DONG,
                   CONVERT(VARCHAR(10), h.NGAY_HOAT_DONG, 103) AS NGAY_THUC_HIEN,
                   CASE h.LOAI_DV WHEN 2 THEN N'Sinh hoạt nhóm (Khác)' WHEN 3 THEN N'Vòng tròn chia sẻ' ELSE N'Trị liệu nghệ thuật' END + ISNULL(N' - ' + h.CHU_DE, '') AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY h.NGAY_HOAT_DONG DESC, h.REPEAT_INSTANCE DESC) AS rn
            FROM #TmpKH kh INNER JOIN dbo.CD45_HOAT_DONG h ON kh.RECORD_ID = h.RECORD_ID
            WHERE h.COMPLETE_STATUS = '2' AND h.LOAI_DV = @TargetLoaiDV
              AND (@EffFromDate IS NULL OR h.NGAY_HOAT_DONG >= @EffFromDate) AND (@ToDate IS NULL OR h.NGAY_HOAT_DONG <= @ToDate)
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE_R WHERE (@ChiTieuCode LIKE '%_LUOT' OR @ChiTieuCode = 'MTCT-KQ3.2' OR rn = 1)
        ORDER BY NGAY_HOAT_DONG DESC, RECORD_ID;
    END
    -- MTCT-KQ4.4 / MTCT-KQ4.4_REF
    ELSE IF @ChiTieuCode IN ('MTCT-KQ4.4', 'MTCT-KQ4.4_REF')
    BEGIN
        ;WITH CTE_F6 AS (
            SELECT kh.RECORD_ID, kh.CITY_CODE, kh.MA_NHOM, c.MA_TCV, kh.DOI_TUONG_TEXT, c.NGAY_KHAM,
                   CONVERT(VARCHAR(10), c.NGAY_KHAM, 103) AS NGAY_THUC_HIEN,
                   N'Lần khám: ' + CAST(ISNULL(c.LAN_KHAM, 1) AS VARCHAR) + N' - Cơ sở: ' + ISNULL(c.CO_SO_Y_TE, '') + CASE WHEN c.CHAN_DOAN_CHINH IS NOT NULL AND c.CHAN_DOAN_CHINH <> '' THEN N' - Chẩn đoán: ' + c.CHAN_DOAN_CHINH ELSE N'' END AS CHI_TIET,
                   ROW_NUMBER() OVER (PARTITION BY kh.RECORD_ID ORDER BY c.NGAY_KHAM DESC) AS rn
            FROM #TmpKH kh INNER JOIN dbo.CD45_CHAN_DOAN c ON kh.RECORD_ID = c.RECORD_ID
            WHERE c.COMPLETE_STATUS = '2'
              AND (c.HINH_THUC_DIEU_TRI LIKE '%1%' OR c.HINH_THUC_DIEU_TRI LIKE '%2%')
              AND (@EffFromDate IS NULL OR c.NGAY_KHAM >= @EffFromDate) AND (@ToDate IS NULL OR c.NGAY_KHAM <= @ToDate)
              AND (@ChiTieuCode = 'MTCT-KQ4.4_REF' OR EXISTS (
                  SELECT 1 FROM dbo.CD45_TUAN_THU tt WHERE tt.RECORD_ID = kh.RECORD_ID AND tt.COMPLETE_STATUS = '2' AND (@ToDate IS NULL OR tt.NGAY_HO_TRO <= @ToDate)
              ))
        )
        SELECT RECORD_ID, CITY_CODE, MA_NHOM, MA_TCV, DOI_TUONG_TEXT, NGAY_THUC_HIEN, CHI_TIET
        FROM CTE_F6 WHERE rn = 1 ORDER BY NGAY_KHAM DESC, RECORD_ID;
    END

    DROP TABLE #TmpKH_Full, #TmpKH, #DD_Approach;
END
GO
