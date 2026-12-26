-- ===================================================================================
-- SCRIPT NÂNG CẤP ĐA DỰ ÁN v2.1: SCHEMA SQL (BVTL-X / DAS-16)
-- Mô tả: Additive + Idempotent — REDCAP_PROJECT_PROFILE & Auto-Discovery REDCap 10.6.0
-- Chạy trên: BVTL_REPORTING_DEV (TUYỆT ĐỐI KHÔNG chạy trên PROD)
-- Tạo ngày: 2026-12-26
-- UTF-8 with BOM (EF BB BF) — đảm bảo tiếng Việt không bị mojibake
-- ===================================================================================

SET NOCOUNT ON;

-- ===================================================================================
-- §0  SAFETY GUARD — Chặn chạy trên môi trường PROD (CONTEXT_INFO flag persist qua GO)
-- ===================================================================================
DECLARE @_safe BINARY(128) = 0x01;
SET CONTEXT_INFO @_safe;

IF DB_NAME() LIKE N'%PROD%'
BEGIN
    DECLARE @_blocked BINARY(128) = 0xFF;
    SET CONTEXT_INFO @_blocked;
    RAISERROR(N'[DAS-16] An toan: Chan chay tren PROD DB. Script Nâng cấp Dự Án chi duoc chay tren DEV/Test.', 16, 1);
    RETURN;
END
PRINT N'§0 Safety guard: DB = ' + DB_NAME() + N' — OK (không phải PROD).';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-16] PROD guard — batch skipped.'; RETURN; END
SET NOCOUNT ON;
PRINT N'=== BẮT ĐẦU SCRIPT NÂNG CẤP v2.1 (DAS-16) ===';
PRINT N'=== Môi trường: ' + DB_NAME() + N' ===';
GO

-- ===================================================================================
-- §1  TẠO BẢNG MỚI: REDCAP_PROJECT_PROFILE (DAS16_Owned_REDCAP_PROJECT_PROFILE)
--     Hồ sơ dự án REDCap 10.6.0 — kết quả Auto-Discovery
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-16] PROD guard — batch skipped.'; RETURN; END
PRINT N'§1 Tạo bảng REDCAP_PROJECT_PROFILE nếu chưa tồn tại...';

IF OBJECT_ID(N'dbo.REDCAP_PROJECT_PROFILE', N'U') IS NULL
BEGIN
    PRINT N'  Tạo REDCAP_PROJECT_PROFILE...';
    CREATE TABLE [dbo].[REDCAP_PROJECT_PROFILE] (
        [Api_Id]               INT              NOT NULL,
        [MaDuAn]               VARCHAR(50)      NOT NULL,
        [RedcapVersion]        VARCHAR(30)      NULL,
        [RedcapProjectId]      INT              NULL,
        [ProjectTitle]         NVARCHAR(500)    NULL,
        [RecordIdField]        VARCHAR(150)     NULL,
        [IsLongitudinal]       BIT              NOT NULL CONSTRAINT [DF_REDCAP_PROJECT_PROFILE_IsLongitudinal] DEFAULT (0),
        [HasRepeating]         BIT              NOT NULL CONSTRAINT [DF_REDCAP_PROJECT_PROFILE_HasRepeating]   DEFAULT (0),
        [InstrumentsJson]      NVARCHAR(MAX)    NULL,
        [EventsJson]           NVARCHAR(MAX)    NULL,
        [FormEventMapJson]     NVARCHAR(MAX)    NULL,
        [RepeatingJson]        NVARCHAR(MAX)    NULL,
        [DagsJson]             NVARCHAR(MAX)    NULL,
        [ExportFieldNamesJson] NVARCHAR(MAX)    NULL,
        [ProfileHash]          VARCHAR(64)      NULL,
        [DiscoveredAt]         DATETIME         NULL,
        [WarningsJson]         NVARCHAR(MAX)    NULL,
        CONSTRAINT [PK_REDCAP_PROJECT_PROFILE] PRIMARY KEY CLUSTERED ([Api_Id] ASC)
    );
    PRINT N'  -> Đã tạo REDCAP_PROJECT_PROFILE.';
END
ELSE
    PRINT N'  REDCAP_PROJECT_PROFILE đã tồn tại — bỏ qua.';
GO

-- ===================================================================================
-- §2  BVTL_DU_AN — Thêm cột PeriodStartDay
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-16] PROD guard — batch skipped.'; RETURN; END
PRINT N'§2 BVTL_DU_AN — Thêm PeriodStartDay...';

IF COL_LENGTH(N'dbo.BVTL_DU_AN', N'PeriodStartDay') IS NULL
BEGIN
    PRINT N'  Thêm cột PeriodStartDay TINYINT NULL...';
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [PeriodStartDay] TINYINT NULL;
    PRINT N'  -> Đã thêm PeriodStartDay.';
END
ELSE
    PRINT N'  PeriodStartDay đã tồn tại — bỏ qua.';

-- Backfill: CD45 mặc định ngày 26
IF EXISTS (SELECT 1 FROM dbo.BVTL_DU_AN WHERE maduan = 'CD45' AND PeriodStartDay IS NULL)
BEGIN
    PRINT N'  Backfill PeriodStartDay=26 cho CD45...';
    UPDATE [dbo].[BVTL_DU_AN]
    SET [PeriodStartDay] = 26
    WHERE maduan = 'CD45' AND PeriodStartDay IS NULL;
    PRINT N'  -> Đã backfill CD45.';
END
GO

-- ===================================================================================
-- §3  BVTL_API — Thêm ExportMode, BatchSize, IncrementalEnabled, LastFullSyncAt, IncrementalCursor
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-16] PROD guard — batch skipped.'; RETURN; END
PRINT N'§3 BVTL_API — Thêm các cột mới...';

IF COL_LENGTH(N'dbo.BVTL_API', N'ExportMode') IS NULL
BEGIN
    PRINT N'  Thêm cột ExportMode VARCHAR(20) NOT NULL DEFAULT RECORD...';
    ALTER TABLE [dbo].[BVTL_API] ADD [ExportMode] VARCHAR(20) NOT NULL CONSTRAINT [DF_BVTL_API_ExportMode] DEFAULT ('RECORD');
    PRINT N'  -> Đã thêm ExportMode.';
END
ELSE
    PRINT N'  ExportMode đã tồn tại — bỏ qua.';

IF COL_LENGTH(N'dbo.BVTL_API', N'BatchSize') IS NULL
BEGIN
    PRINT N'  Thêm cột BatchSize INT NOT NULL DEFAULT 500...';
    ALTER TABLE [dbo].[BVTL_API] ADD [BatchSize] INT NOT NULL CONSTRAINT [DF_BVTL_API_BatchSize] DEFAULT (500);
    PRINT N'  -> Đã thêm BatchSize.';
END
ELSE
    PRINT N'  BatchSize đã tồn tại — bỏ qua.';

IF COL_LENGTH(N'dbo.BVTL_API', N'IncrementalEnabled') IS NULL
BEGIN
    PRINT N'  Thêm cột IncrementalEnabled BIT NOT NULL DEFAULT 0...';
    ALTER TABLE [dbo].[BVTL_API] ADD [IncrementalEnabled] BIT NOT NULL CONSTRAINT [DF_BVTL_API_IncrementalEnabled] DEFAULT (0);
    PRINT N'  -> Đã thêm IncrementalEnabled.';
END
ELSE
    PRINT N'  IncrementalEnabled đã tồn tại — bỏ qua.';

IF COL_LENGTH(N'dbo.BVTL_API', N'LastFullSyncAt') IS NULL
BEGIN
    PRINT N'  Thêm cột LastFullSyncAt DATETIME NULL...';
    ALTER TABLE [dbo].[BVTL_API] ADD [LastFullSyncAt] DATETIME NULL;
    PRINT N'  -> Đã thêm LastFullSyncAt.';
END
ELSE
    PRINT N'  LastFullSyncAt đã tồn tại — bỏ qua.';

IF COL_LENGTH(N'dbo.BVTL_API', N'IncrementalCursor') IS NULL
BEGIN
    PRINT N'  Thêm cột IncrementalCursor DATETIME NULL...';
    ALTER TABLE [dbo].[BVTL_API] ADD [IncrementalCursor] DATETIME NULL;
    PRINT N'  -> Đã thêm IncrementalCursor.';
END
ELSE
    PRINT N'  IncrementalCursor đã tồn tại — bỏ qua.';
GO

-- Backfill ExportMode='REPORT' nơi ReportId khác rỗng (guard cả 2 cột)
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-16] PROD guard — batch skipped.'; RETURN; END
IF COL_LENGTH(N'dbo.BVTL_API', N'ExportMode') IS NOT NULL
   AND COL_LENGTH(N'dbo.BVTL_API', N'ReportId') IS NOT NULL
BEGIN
    PRINT N'  Backfill ExportMode=REPORT nơi ReportId <> NULL/empty...';
    UPDATE [dbo].[BVTL_API]
    SET [ExportMode] = 'REPORT'
    WHERE [ReportId] IS NOT NULL
      AND [ReportId] <> ''
      AND [ExportMode] = 'RECORD';
    PRINT N'  -> Backfill ExportMode hoàn tất.';
END
GO

-- ===================================================================================
-- §4  REDCAP_DATA_DICTIONARY — Thêm FieldOrder, SectionHeader, IsIdentifier, FieldAnnotation, Source
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-16] PROD guard — batch skipped.'; RETURN; END
PRINT N'§4 REDCAP_DATA_DICTIONARY — Thêm các cột mới...';

IF OBJECT_ID(N'dbo.REDCAP_DATA_DICTIONARY', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'dbo.REDCAP_DATA_DICTIONARY', N'FieldOrder') IS NULL
    BEGIN
        PRINT N'  Thêm FieldOrder INT NULL...';
        ALTER TABLE [dbo].[REDCAP_DATA_DICTIONARY] ADD [FieldOrder] INT NULL;
        PRINT N'  -> Đã thêm FieldOrder.';
    END
    ELSE PRINT N'  FieldOrder đã tồn tại — bỏ qua.';

    IF COL_LENGTH(N'dbo.REDCAP_DATA_DICTIONARY', N'SectionHeader') IS NULL
    BEGIN
        PRINT N'  Thêm SectionHeader NVARCHAR(500) NULL...';
        ALTER TABLE [dbo].[REDCAP_DATA_DICTIONARY] ADD [SectionHeader] NVARCHAR(500) NULL;
        PRINT N'  -> Đã thêm SectionHeader.';
    END
    ELSE PRINT N'  SectionHeader đã tồn tại — bỏ qua.';

    IF COL_LENGTH(N'dbo.REDCAP_DATA_DICTIONARY', N'IsIdentifier') IS NULL
    BEGIN
        PRINT N'  Thêm IsIdentifier BIT NULL...';
        ALTER TABLE [dbo].[REDCAP_DATA_DICTIONARY] ADD [IsIdentifier] BIT NULL;
        PRINT N'  -> Đã thêm IsIdentifier.';
    END
    ELSE PRINT N'  IsIdentifier đã tồn tại — bỏ qua.';

    IF COL_LENGTH(N'dbo.REDCAP_DATA_DICTIONARY', N'FieldAnnotation') IS NULL
    BEGIN
        PRINT N'  Thêm FieldAnnotation NVARCHAR(MAX) NULL...';
        ALTER TABLE [dbo].[REDCAP_DATA_DICTIONARY] ADD [FieldAnnotation] NVARCHAR(MAX) NULL;
        PRINT N'  -> Đã thêm FieldAnnotation.';
    END
    ELSE PRINT N'  FieldAnnotation đã tồn tại — bỏ qua.';

    IF COL_LENGTH(N'dbo.REDCAP_DATA_DICTIONARY', N'Source') IS NULL
    BEGIN
        PRINT N'  Thêm Source VARCHAR(20) NOT NULL DEFAULT API...';
        ALTER TABLE [dbo].[REDCAP_DATA_DICTIONARY] ADD [Source] VARCHAR(20) NOT NULL CONSTRAINT [DF_REDCAP_DATA_DICTIONARY_Source] DEFAULT ('API');
        PRINT N'  -> Đã thêm Source.';
    END
    ELSE PRINT N'  Source đã tồn tại — bỏ qua.';
END
ELSE
    PRINT N'  Bảng REDCAP_DATA_DICTIONARY chưa tồn tại — chạy SQL_MultiProject_v2_Schema.sql trước.';
GO

-- ===================================================================================
-- §5  OWNERSHIP MARKERS — Ghi vào BVTL_SYS_SETTING (DAS16_Owned_*)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-16] PROD guard — batch skipped.'; RETURN; END
PRINT N'§5 Ghi ownership markers vào BVTL_SYS_SETTING...';

IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS16_Owned_REDCAP_PROJECT_PROFILE')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS16_Owned_REDCAP_PROJECT_PROFILE', '1', N'DAS-16: Bảng hồ sơ dự án REDCap Auto-Discovery', 'DAS-16', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS16_Owned_PeriodStartDay')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS16_Owned_PeriodStartDay', '1', N'DAS-16: Cột PeriodStartDay trên BVTL_DU_AN', 'DAS-16', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS16_Owned_ExportMode')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS16_Owned_ExportMode', '1', N'DAS-16: Cột ExportMode trên BVTL_API', 'DAS-16', GETDATE());

    -- Run marker
    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS16_1_Applied')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS16_1_Applied', '1', N'DAS-16 Gói A1 đã chạy thành công', 'DAS-16', GETDATE());

    PRINT N'  -> Đã ghi ownership markers DAS16.';
END
ELSE
    PRINT N'  Bảng BVTL_SYS_SETTING chưa tồn tại — bỏ qua ownership markers.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-16] PROD guard — batch skipped.'; RETURN; END
PRINT N'=== HOÀN TẤT SCRIPT NÂNG CẤP v2.1 (DAS-16) ===';
PRINT N'=== Môi trường: ' + DB_NAME() + N' ===';
GO
