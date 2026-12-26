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
GO

-- Backfill: CD45 mặc định ngày 26 (batch riêng sau khi cột đã tồn tại)
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-16] PROD guard — batch skipped.'; RETURN; END
IF COL_LENGTH(N'dbo.BVTL_DU_AN', N'PeriodStartDay') IS NOT NULL
   AND EXISTS (SELECT 1 FROM dbo.BVTL_DU_AN WHERE maduan = 'CD45' AND PeriodStartDay IS NULL)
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

-- ===================================================================================
-- §6  REDCAP_RAW_RECORD — Thêm EventName, UnitCode & nâng UQ_REDCAP_RAW_RECORD lên 6 cột (DAS-18)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-18] PROD guard — batch skipped.'; RETURN; END
PRINT N'§6 REDCAP_RAW_RECORD — Thêm EventName và UnitCode...';

IF OBJECT_ID(N'dbo.REDCAP_RAW_RECORD', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'dbo.REDCAP_RAW_RECORD', N'EventName') IS NULL
    BEGIN
        PRINT N'  Thêm EventName VARCHAR(150) NOT NULL DEFAULT (empty)...';
        ALTER TABLE [dbo].[REDCAP_RAW_RECORD]
            ADD [EventName] VARCHAR(150) NOT NULL CONSTRAINT [DF_REDCAP_RAW_RECORD_EventName] DEFAULT ('');
        PRINT N'  -> Đã thêm EventName.';
    END
    ELSE PRINT N'  EventName đã tồn tại — bỏ qua.';

    IF COL_LENGTH(N'dbo.REDCAP_RAW_RECORD', N'UnitCode') IS NULL
    BEGIN
        PRINT N'  Thêm UnitCode NVARCHAR(150) NULL...';
        ALTER TABLE [dbo].[REDCAP_RAW_RECORD]
            ADD [UnitCode] NVARCHAR(150) NULL;
        PRINT N'  -> Đã thêm UnitCode.';
    END
    ELSE PRINT N'  UnitCode đã tồn tại — bỏ qua.';
END
ELSE
    PRINT N'  Bảng REDCAP_RAW_RECORD chưa tồn tại — chạy SQL_MultiProject_v2_Schema.sql trước.';
GO

-- Batch riêng sau khi cột EventName đã chắc chắn tồn tại: nâng UQ_REDCAP_RAW_RECORD lên 6 cột
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-18] PROD guard — batch skipped.'; RETURN; END
IF OBJECT_ID(N'dbo.REDCAP_RAW_RECORD', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.REDCAP_RAW_RECORD', N'EventName') IS NOT NULL
BEGIN
    DECLARE @HasEventNameInUq BIT = 0;
    IF EXISTS (
        SELECT 1
        FROM sys.indexes i
        INNER JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        INNER JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.object_id = OBJECT_ID(N'dbo.REDCAP_RAW_RECORD')
          AND i.name = N'UQ_REDCAP_RAW_RECORD'
          AND c.name = N'EventName'
    )
        SET @HasEventNameInUq = 1;

    IF @HasEventNameInUq = 0
    BEGIN
        IF EXISTS (
            SELECT 1 FROM sys.key_constraints
            WHERE parent_object_id = OBJECT_ID(N'dbo.REDCAP_RAW_RECORD')
              AND name = N'UQ_REDCAP_RAW_RECORD'
        )
        BEGIN
            PRINT N'  Gỡ constraint cũ UQ_REDCAP_RAW_RECORD (5 cột)...';
            ALTER TABLE [dbo].[REDCAP_RAW_RECORD] DROP CONSTRAINT [UQ_REDCAP_RAW_RECORD];
        END
        ELSE IF EXISTS (
            SELECT 1 FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.REDCAP_RAW_RECORD')
              AND name = N'UQ_REDCAP_RAW_RECORD'
        )
        BEGIN
            PRINT N'  Gỡ index cũ UQ_REDCAP_RAW_RECORD (5 cột)...';
            DROP INDEX [UQ_REDCAP_RAW_RECORD] ON [dbo].[REDCAP_RAW_RECORD];
        END

        PRINT N'  Tạo lại UQ_REDCAP_RAW_RECORD (6 cột: MaDuAn, Api_Id, RecordId, EventName, RepeatInstrument, RepeatInstance)...';
        ALTER TABLE [dbo].[REDCAP_RAW_RECORD]
            ADD CONSTRAINT [UQ_REDCAP_RAW_RECORD] UNIQUE NONCLUSTERED
                ([MaDuAn], [Api_Id], [RecordId], [EventName], [RepeatInstrument], [RepeatInstance]);
        PRINT N'  -> Đã cập nhật UQ_REDCAP_RAW_RECORD 6 cột.';
    END
    ELSE
        PRINT N'  UQ_REDCAP_RAW_RECORD đã gồm EventName — bỏ qua.';
END
GO

-- ===================================================================================
-- §7  BVTL_API_SYNC_LOG — Thêm 5 cột metric Sync Engine v2 (DAS-18)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-18] PROD guard — batch skipped.'; RETURN; END
PRINT N'§7 BVTL_API_SYNC_LOG — Thêm các cột metric v2...';

IF OBJECT_ID(N'dbo.BVTL_API_SYNC_LOG', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'dbo.BVTL_API_SYNC_LOG', N'SyncMode') IS NULL
        ALTER TABLE [dbo].[BVTL_API_SYNC_LOG] ADD [SyncMode] VARCHAR(20) NULL;
    IF COL_LENGTH(N'dbo.BVTL_API_SYNC_LOG', N'BatchCount') IS NULL
        ALTER TABLE [dbo].[BVTL_API_SYNC_LOG] ADD [BatchCount] INT NULL;
    IF COL_LENGTH(N'dbo.BVTL_API_SYNC_LOG', N'RecordsSkipped') IS NULL
        ALTER TABLE [dbo].[BVTL_API_SYNC_LOG] ADD [RecordsSkipped] INT NULL;
    IF COL_LENGTH(N'dbo.BVTL_API_SYNC_LOG', N'RecordsMarkedDeleted') IS NULL
        ALTER TABLE [dbo].[BVTL_API_SYNC_LOG] ADD [RecordsMarkedDeleted] INT NULL;
    IF COL_LENGTH(N'dbo.BVTL_API_SYNC_LOG', N'DurationMs') IS NULL
        ALTER TABLE [dbo].[BVTL_API_SYNC_LOG] ADD [DurationMs] BIGINT NULL;
    PRINT N'  -> Đã kiểm tra/bổ sung 5 cột metric BVTL_API_SYNC_LOG.';
END
ELSE
    PRINT N'  Bảng BVTL_API_SYNC_LOG chưa tồn tại — chạy SQL_MultiProject_v2_Schema.sql trước.';
GO

-- ===================================================================================
-- §8  TVP dbo.TVP_RedcapRawRecord (DAS-18)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-18] PROD guard — batch skipped.'; RETURN; END
PRINT N'§8 Tạo TVP dbo.TVP_RedcapRawRecord nếu chưa tồn tại...';

IF TYPE_ID(N'dbo.TVP_RedcapRawRecord') IS NULL
BEGIN
    CREATE TYPE [dbo].[TVP_RedcapRawRecord] AS TABLE (
        [MaDuAn]             VARCHAR(50)    NOT NULL,
        [Api_Id]             INT            NOT NULL,
        [RecordId]           VARCHAR(100)   NOT NULL,
        [EventName]          VARCHAR(150)   NOT NULL,
        [RepeatInstrument]   VARCHAR(150)   NOT NULL,
        [RepeatInstance]     INT            NOT NULL,
        [Dag]                VARCHAR(150)   NULL,
        [UnitCode]           NVARCHAR(150)  NULL,
        [FormCompleteStatus] VARCHAR(50)    NULL,
        [PayloadJson]        NVARCHAR(MAX)  NULL,
        [PayloadHash]        VARCHAR(64)    NOT NULL
    );
    PRINT N'  -> Đã tạo TVP dbo.TVP_RedcapRawRecord.';
END
ELSE
    PRINT N'  TVP dbo.TVP_RedcapRawRecord đã tồn tại — bỏ qua.';
GO

-- ===================================================================================
-- §9  SP dbo.SP_REDCAP_RAW_UPSERT — Upsert theo lô bằng TVP (DAS-18)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-18] PROD guard — batch skipped.'; RETURN; END
PRINT N'§9 Tạo/cập nhật SP dbo.SP_REDCAP_RAW_UPSERT...';

IF OBJECT_ID(N'dbo.SP_REDCAP_RAW_UPSERT', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [dbo].[SP_REDCAP_RAW_UPSERT] AS BEGIN SET NOCOUNT ON; END');
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-18] PROD guard — batch skipped.'; RETURN; END
EXEC(N'ALTER PROCEDURE [dbo].[SP_REDCAP_RAW_UPSERT]
    @Rows     [dbo].[TVP_RedcapRawRecord] READONLY,
    @Inserted INT OUTPUT,
    @Updated  INT OUTPUT,
    @Skipped  INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Actions TABLE (Act NVARCHAR(10));
    DECLARE @TotalDistinct INT = (
        SELECT COUNT(*)
        FROM (
            SELECT DISTINCT MaDuAn, Api_Id, RecordId, EventName, RepeatInstrument, RepeatInstance
            FROM @Rows
        ) d
    );

    ;WITH Dedup AS (
        SELECT
            MaDuAn,
            Api_Id,
            RecordId,
            EventName,
            RepeatInstrument,
            RepeatInstance,
            Dag,
            UnitCode,
            FormCompleteStatus,
            PayloadJson,
            PayloadHash,
            ROW_NUMBER() OVER (
                PARTITION BY MaDuAn, Api_Id, RecordId, EventName, RepeatInstrument, RepeatInstance
                ORDER BY (SELECT NULL)
            ) AS rn
        FROM @Rows
    )
    MERGE [dbo].[REDCAP_RAW_RECORD] AS t
    USING (SELECT * FROM Dedup WHERE rn = 1) AS s
       ON t.MaDuAn = s.MaDuAn
      AND t.Api_Id = s.Api_Id
      AND t.RecordId = s.RecordId
      AND ISNULL(t.EventName, '''') = ISNULL(s.EventName, '''')
      AND ISNULL(t.RepeatInstrument, '''') = ISNULL(s.RepeatInstrument, '''')
      AND t.RepeatInstance = s.RepeatInstance
    WHEN MATCHED AND (
        t.PayloadHash <> s.PayloadHash
        OR ISNULL(t.UnitCode, N'''') <> ISNULL(s.UnitCode, N'''')
        OR ISNULL(t.Dag, '''') <> ISNULL(s.Dag, '''')
        OR ISNULL(t.IsDeletedInSource, 0) = 1
    ) THEN
        UPDATE SET
            t.Dag = s.Dag,
            t.UnitCode = s.UnitCode,
            t.FormCompleteStatus = s.FormCompleteStatus,
            t.PayloadJson = s.PayloadJson,
            t.PayloadHash = s.PayloadHash,
            t.IsDeletedInSource = 0,
            t.SyncedAt = GETDATE()
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (
            MaDuAn, Api_Id, RecordId, EventName, RepeatInstrument, RepeatInstance,
            Dag, UnitCode, FormCompleteStatus, PayloadJson, PayloadHash,
            IsDeletedInSource, SyncedAt
        )
        VALUES (
            s.MaDuAn, s.Api_Id, s.RecordId, s.EventName, s.RepeatInstrument, s.RepeatInstance,
            s.Dag, s.UnitCode, s.FormCompleteStatus, s.PayloadJson, s.PayloadHash,
            0, GETDATE()
        )
    OUTPUT $action INTO @Actions;

    SELECT
        @Inserted = ISNULL(SUM(CASE WHEN Act = N''INSERT'' THEN 1 ELSE 0 END), 0),
        @Updated  = ISNULL(SUM(CASE WHEN Act = N''UPDATE'' THEN 1 ELSE 0 END), 0)
    FROM @Actions;

    SET @Skipped = @TotalDistinct - @Inserted - @Updated;
    IF @Skipped < 0 SET @Skipped = 0;
END');
GO

-- ===================================================================================
-- §10 OWNERSHIP MARKERS — DAS-18 (BVTL_SYS_SETTING)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-18] PROD guard — batch skipped.'; RETURN; END
PRINT N'§10 Ghi ownership markers DAS-18 vào BVTL_SYS_SETTING...';

IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS18_Owned_EventName')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS18_Owned_EventName', '1', N'DAS-18: Cột EventName và UQ 6 cột trên REDCAP_RAW_RECORD', 'DAS-18', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS18_Owned_UnitCode')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS18_Owned_UnitCode', '1', N'DAS-18: Cột UnitCode trên REDCAP_RAW_RECORD', 'DAS-18', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS18_Owned_TVP_RedcapRawRecord')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS18_Owned_TVP_RedcapRawRecord', '1', N'DAS-18: TVP dbo.TVP_RedcapRawRecord', 'DAS-18', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS18_Owned_SP_REDCAP_RAW_UPSERT')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS18_Owned_SP_REDCAP_RAW_UPSERT', '1', N'DAS-18: SP dbo.SP_REDCAP_RAW_UPSERT', 'DAS-18', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS18_Applied')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS18_Applied', '1', N'DAS-18 Gói B (Sync Engine v2) đã chạy thành công', 'DAS-18', GETDATE());

    PRINT N'  -> Đã ghi ownership markers DAS18.';
END
ELSE
    PRINT N'  Bảng BVTL_SYS_SETTING chưa tồn tại — bỏ qua ownership markers DAS-18.';
GO

-- ===================================================================================
-- §11 REDCAP_RECORD_VALUE — Kho giá trị phẳng (Page Compression, DAS-19)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-19] PROD guard — batch skipped.'; RETURN; END
PRINT N'§11 Tạo bảng REDCAP_RECORD_VALUE (DATA_COMPRESSION = PAGE)...';

IF OBJECT_ID(N'dbo.REDCAP_RECORD_VALUE', N'U') IS NULL
BEGIN
    IF OBJECT_ID(N'dbo.REDCAP_RAW_RECORD', N'U') IS NOT NULL
    BEGIN
        CREATE TABLE [dbo].[REDCAP_RECORD_VALUE] (
            [RawRecordId] BIGINT         NOT NULL,
            [MaDuAn]      VARCHAR(50)    NOT NULL,
            [Api_Id]      INT            NOT NULL,
            [FieldName]   VARCHAR(150)   NOT NULL,
            [ChoiceCode]  VARCHAR(50)    NOT NULL CONSTRAINT [DF_REDCAP_RECORD_VALUE_ChoiceCode] DEFAULT (''),
            [ValueText]   NVARCHAR(200)  NOT NULL,
            [ValueNum]    DECIMAL(18,4)  NULL,
            [ValueDate]   DATETIME       NULL,
            CONSTRAINT [PK_REDCAP_RECORD_VALUE] PRIMARY KEY CLUSTERED ([RawRecordId], [FieldName], [ChoiceCode])
                WITH (DATA_COMPRESSION = PAGE),
            CONSTRAINT [FK_REDCAP_RECORD_VALUE_RAW] FOREIGN KEY ([RawRecordId])
                REFERENCES [dbo].[REDCAP_RAW_RECORD]([Id]) ON DELETE CASCADE
        );
        PRINT N'  -> Đã tạo REDCAP_RECORD_VALUE.';
    END
    ELSE
        PRINT N'  Bảng REDCAP_RAW_RECORD chưa tồn tại — chạy SQL_MultiProject_v2_Schema.sql trước.';
END
ELSE
    PRINT N'  REDCAP_RECORD_VALUE đã tồn tại — bỏ qua.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-19] PROD guard — batch skipped.'; RETURN; END
IF OBJECT_ID(N'dbo.REDCAP_RECORD_VALUE', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_RECORD_VALUE') AND name = N'IX_REDCAP_RECORD_VALUE_Lookup')
        CREATE NONCLUSTERED INDEX [IX_REDCAP_RECORD_VALUE_Lookup]
            ON [dbo].[REDCAP_RECORD_VALUE] ([MaDuAn], [Api_Id], [FieldName], [ValueText])
            INCLUDE ([RawRecordId], [ChoiceCode], [ValueNum], [ValueDate])
            WITH (DATA_COMPRESSION = PAGE);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_RECORD_VALUE') AND name = N'IX_REDCAP_RECORD_VALUE_Num')
        CREATE NONCLUSTERED INDEX [IX_REDCAP_RECORD_VALUE_Num]
            ON [dbo].[REDCAP_RECORD_VALUE] ([MaDuAn], [Api_Id], [FieldName], [ValueNum])
            INCLUDE ([RawRecordId])
            WHERE [ValueNum] IS NOT NULL
            WITH (DATA_COMPRESSION = PAGE);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_RECORD_VALUE') AND name = N'IX_REDCAP_RECORD_VALUE_Date')
        CREATE NONCLUSTERED INDEX [IX_REDCAP_RECORD_VALUE_Date]
            ON [dbo].[REDCAP_RECORD_VALUE] ([MaDuAn], [Api_Id], [FieldName], [ValueDate])
            INCLUDE ([RawRecordId])
            WHERE [ValueDate] IS NOT NULL
            WITH (DATA_COMPRESSION = PAGE);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_RECORD_VALUE') AND name = N'IX_REDCAP_RECORD_VALUE_Choice')
        CREATE NONCLUSTERED INDEX [IX_REDCAP_RECORD_VALUE_Choice]
            ON [dbo].[REDCAP_RECORD_VALUE] ([MaDuAn], [Api_Id], [FieldName], [ChoiceCode])
            INCLUDE ([RawRecordId])
            WHERE [ChoiceCode] <> ''
            WITH (DATA_COMPRESSION = PAGE);

    PRINT N'  -> Đã kiểm tra/tạo 4 chỉ mục nén trang trên REDCAP_RECORD_VALUE.';
END
GO

-- ===================================================================================
-- §12 TVP dbo.TVP_RedcapRecordValue (DAS-19)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-19] PROD guard — batch skipped.'; RETURN; END
PRINT N'§12 Tạo TVP dbo.TVP_RedcapRecordValue nếu chưa tồn tại...';

IF TYPE_ID(N'dbo.TVP_RedcapRecordValue') IS NULL
BEGIN
    CREATE TYPE [dbo].[TVP_RedcapRecordValue] AS TABLE (
        [RawRecordId] BIGINT         NOT NULL,
        [MaDuAn]      VARCHAR(50)    NOT NULL,
        [Api_Id]      INT            NOT NULL,
        [FieldName]   VARCHAR(150)   NOT NULL,
        [ChoiceCode]  VARCHAR(50)    NOT NULL,
        [ValueText]   NVARCHAR(200)  NOT NULL,
        [ValueNum]    DECIMAL(18,4)  NULL,
        [ValueDate]   DATETIME       NULL
    );
    PRINT N'  -> Đã tạo TVP dbo.TVP_RedcapRecordValue.';
END
ELSE
    PRINT N'  TVP dbo.TVP_RedcapRecordValue đã tồn tại — bỏ qua.';
GO

-- ===================================================================================
-- §13 Cập nhật SP_REDCAP_RAW_UPSERT (tự làm phẳng) & thêm SP_REDCAP_VALUE_REBUILD (DAS-19)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-19] PROD guard — batch skipped.'; RETURN; END
PRINT N'§13 Cập nhật SP_REDCAP_RAW_UPSERT để đồng bộ REDCAP_RECORD_VALUE...';

IF OBJECT_ID(N'dbo.SP_REDCAP_RAW_UPSERT', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [dbo].[SP_REDCAP_RAW_UPSERT] AS BEGIN SET NOCOUNT ON; END');
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-19] PROD guard — batch skipped.'; RETURN; END
EXEC(N'ALTER PROCEDURE [dbo].[SP_REDCAP_RAW_UPSERT]
    @Rows     [dbo].[TVP_RedcapRawRecord] READONLY,
    @Inserted INT OUTPUT,
    @Updated  INT OUTPUT,
    @Skipped  INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Actions TABLE (Act NVARCHAR(10), RawRecordId BIGINT);
    DECLARE @TotalDistinct INT = (
        SELECT COUNT(*)
        FROM (
            SELECT DISTINCT MaDuAn, Api_Id, RecordId, EventName, RepeatInstrument, RepeatInstance
            FROM @Rows
        ) d
    );

    ;WITH Dedup AS (
        SELECT
            MaDuAn,
            Api_Id,
            RecordId,
            EventName,
            RepeatInstrument,
            RepeatInstance,
            Dag,
            UnitCode,
            FormCompleteStatus,
            PayloadJson,
            PayloadHash,
            ROW_NUMBER() OVER (
                PARTITION BY MaDuAn, Api_Id, RecordId, EventName, RepeatInstrument, RepeatInstance
                ORDER BY (SELECT NULL)
            ) AS rn
        FROM @Rows
    )
    MERGE [dbo].[REDCAP_RAW_RECORD] AS t
    USING (SELECT * FROM Dedup WHERE rn = 1) AS s
       ON t.MaDuAn = s.MaDuAn
      AND t.Api_Id = s.Api_Id
      AND t.RecordId = s.RecordId
      AND ISNULL(t.EventName, '''') = ISNULL(s.EventName, '''')
      AND ISNULL(t.RepeatInstrument, '''') = ISNULL(s.RepeatInstrument, '''')
      AND t.RepeatInstance = s.RepeatInstance
    WHEN MATCHED AND (
        t.PayloadHash <> s.PayloadHash
        OR ISNULL(t.UnitCode, N'''') <> ISNULL(s.UnitCode, N'''')
        OR ISNULL(t.Dag, '''') <> ISNULL(s.Dag, '''')
        OR ISNULL(t.IsDeletedInSource, 0) = 1
    ) THEN
        UPDATE SET
            t.Dag = s.Dag,
            t.UnitCode = s.UnitCode,
            t.FormCompleteStatus = s.FormCompleteStatus,
            t.PayloadJson = s.PayloadJson,
            t.PayloadHash = s.PayloadHash,
            t.IsDeletedInSource = 0,
            t.SyncedAt = GETDATE()
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (
            MaDuAn, Api_Id, RecordId, EventName, RepeatInstrument, RepeatInstance,
            Dag, UnitCode, FormCompleteStatus, PayloadJson, PayloadHash,
            IsDeletedInSource, SyncedAt
        )
        VALUES (
            s.MaDuAn, s.Api_Id, s.RecordId, s.EventName, s.RepeatInstrument, s.RepeatInstance,
            s.Dag, s.UnitCode, s.FormCompleteStatus, s.PayloadJson, s.PayloadHash,
            0, GETDATE()
        )
    OUTPUT $action, inserted.Id INTO @Actions;

    SELECT
        @Inserted = ISNULL(SUM(CASE WHEN Act = N''INSERT'' THEN 1 ELSE 0 END), 0),
        @Updated  = ISNULL(SUM(CASE WHEN Act = N''UPDATE'' THEN 1 ELSE 0 END), 0)
    FROM @Actions;

    SET @Skipped = @TotalDistinct - @Inserted - @Updated;
    IF @Skipped < 0 SET @Skipped = 0;

    -- Làm phẳng các bản ghi vừa INSERT/UPDATE vào REDCAP_RECORD_VALUE (bản không đổi giữ nguyên)
    IF OBJECT_ID(N''dbo.REDCAP_RECORD_VALUE'', N''U'') IS NOT NULL
       AND EXISTS (SELECT 1 FROM @Actions WHERE RawRecordId IS NOT NULL)
    BEGIN
        DELETE v
        FROM [dbo].[REDCAP_RECORD_VALUE] v
        INNER JOIN @Actions a ON a.RawRecordId = v.RawRecordId;

        ;WITH RawChanged AS (
            SELECT r.Id AS RawRecordId, r.MaDuAn, r.Api_Id, r.PayloadJson
            FROM [dbo].[REDCAP_RAW_RECORD] r
            INNER JOIN (SELECT DISTINCT RawRecordId FROM @Actions WHERE RawRecordId IS NOT NULL) a
                ON a.RawRecordId = r.Id
            WHERE ISJSON(r.PayloadJson) = 1
        ),
        Parsed AS (
            SELECT
                rc.RawRecordId,
                rc.MaDuAn,
                rc.Api_Id,
                CAST(j.[key] AS VARCHAR(250)) AS RawKey,
                LTRIM(RTRIM(ISNULL(CAST(j.[value] AS NVARCHAR(MAX)), N''''))) AS RawVal
            FROM RawChanged rc
            CROSS APPLY OPENJSON(rc.PayloadJson) j
            WHERE j.[value] IS NOT NULL
              AND LOWER(j.[key]) NOT IN (''redcap_event_name'', ''redcap_repeat_instrument'', ''redcap_repeat_instance'', ''redcap_data_access_group'')
        ),
        Normalized AS (
            SELECT
                p.RawRecordId,
                p.MaDuAn,
                p.Api_Id,
                LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN LEFT(p.RawKey, CHARINDEX(''___'', p.RawKey) - 1) ELSE p.RawKey END, 150) AS FieldName,
                LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN SUBSTRING(p.RawKey, CHARINDEX(''___'', p.RawKey) + 3, 50) ELSE '''' END, 50) AS ChoiceCode,
                LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN N''1'' ELSE p.RawVal END, 200) AS ValueText,
                CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN NULL ELSE TRY_CONVERT(DECIMAL(18,4), p.RawVal) END AS ValueNum,
                CASE
                    WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN NULL
                    WHEN LEN(p.RawVal) >= 8 AND p.RawVal LIKE ''[12][0-9][0-9][0-9]-%''
                        THEN COALESCE(TRY_CONVERT(DATETIME, p.RawVal, 126), TRY_CONVERT(DATETIME, p.RawVal))
                    ELSE NULL
                END AS ValueDate,
                ROW_NUMBER() OVER (
                    PARTITION BY
                        p.RawRecordId,
                        LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN LEFT(p.RawKey, CHARINDEX(''___'', p.RawKey) - 1) ELSE p.RawKey END, 150),
                        LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN SUBSTRING(p.RawKey, CHARINDEX(''___'', p.RawKey) + 3, 50) ELSE '''' END, 50)
                    ORDER BY (SELECT NULL)
                ) AS rn
            FROM Parsed p
            WHERE p.RawVal <> N''''
              AND (
                    CHARINDEX(''___'', p.RawKey) <= 1
                    OR LOWER(p.RawVal) IN (N''1'', N''checked'', N''true'')
                  )
        )
        INSERT INTO [dbo].[REDCAP_RECORD_VALUE]
            (RawRecordId, MaDuAn, Api_Id, FieldName, ChoiceCode, ValueText, ValueNum, ValueDate)
        SELECT RawRecordId, MaDuAn, Api_Id, FieldName, ChoiceCode, ValueText, ValueNum, ValueDate
        FROM Normalized
        WHERE rn = 1;
    END
END');
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-19] PROD guard — batch skipped.'; RETURN; END
PRINT N'  Tạo/cập nhật SP dbo.SP_REDCAP_VALUE_REBUILD...';

IF OBJECT_ID(N'dbo.SP_REDCAP_VALUE_REBUILD', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [dbo].[SP_REDCAP_VALUE_REBUILD] AS BEGIN SET NOCOUNT ON; END');
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-19] PROD guard — batch skipped.'; RETURN; END
EXEC(N'ALTER PROCEDURE [dbo].[SP_REDCAP_VALUE_REBUILD]
    @MaDuAn         VARCHAR(50),
    @ApiId          INT = NULL,
    @RebuiltRecords INT OUTPUT,
    @InsertedValues INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET @RebuiltRecords = 0;
    SET @InsertedValues = 0;

    IF OBJECT_ID(N''dbo.REDCAP_RECORD_VALUE'', N''U'') IS NULL
       OR OBJECT_ID(N''dbo.REDCAP_RAW_RECORD'', N''U'') IS NULL
        RETURN;

    DELETE FROM [dbo].[REDCAP_RECORD_VALUE]
    WHERE MaDuAn = @MaDuAn
      AND (@ApiId IS NULL OR Api_Id = @ApiId);

    SELECT @RebuiltRecords = COUNT(1)
    FROM [dbo].[REDCAP_RAW_RECORD]
    WHERE MaDuAn = @MaDuAn
      AND (@ApiId IS NULL OR Api_Id = @ApiId)
      AND ISNULL(IsDeletedInSource, 0) = 0
      AND ISJSON(PayloadJson) = 1;

    ;WITH RawSource AS (
        SELECT Id AS RawRecordId, MaDuAn, Api_Id, PayloadJson
        FROM [dbo].[REDCAP_RAW_RECORD]
        WHERE MaDuAn = @MaDuAn
          AND (@ApiId IS NULL OR Api_Id = @ApiId)
          AND ISNULL(IsDeletedInSource, 0) = 0
          AND ISJSON(PayloadJson) = 1
    ),
    Parsed AS (
        SELECT
            rc.RawRecordId,
            rc.MaDuAn,
            rc.Api_Id,
            CAST(j.[key] AS VARCHAR(250)) AS RawKey,
            LTRIM(RTRIM(ISNULL(CAST(j.[value] AS NVARCHAR(MAX)), N''''))) AS RawVal
        FROM RawSource rc
        CROSS APPLY OPENJSON(rc.PayloadJson) j
        WHERE j.[value] IS NOT NULL
          AND LOWER(j.[key]) NOT IN (''redcap_event_name'', ''redcap_repeat_instrument'', ''redcap_repeat_instance'', ''redcap_data_access_group'')
    ),
    Normalized AS (
        SELECT
            p.RawRecordId,
            p.MaDuAn,
            p.Api_Id,
            LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN LEFT(p.RawKey, CHARINDEX(''___'', p.RawKey) - 1) ELSE p.RawKey END, 150) AS FieldName,
            LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN SUBSTRING(p.RawKey, CHARINDEX(''___'', p.RawKey) + 3, 50) ELSE '''' END, 50) AS ChoiceCode,
            LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN N''1'' ELSE p.RawVal END, 200) AS ValueText,
            CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN NULL ELSE TRY_CONVERT(DECIMAL(18,4), p.RawVal) END AS ValueNum,
            CASE
                WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN NULL
                WHEN LEN(p.RawVal) >= 8 AND p.RawVal LIKE ''[12][0-9][0-9][0-9]-%''
                    THEN COALESCE(TRY_CONVERT(DATETIME, p.RawVal, 126), TRY_CONVERT(DATETIME, p.RawVal))
                ELSE NULL
            END AS ValueDate,
            ROW_NUMBER() OVER (
                PARTITION BY
                    p.RawRecordId,
                    LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN LEFT(p.RawKey, CHARINDEX(''___'', p.RawKey) - 1) ELSE p.RawKey END, 150),
                    LEFT(CASE WHEN CHARINDEX(''___'', p.RawKey) > 1 THEN SUBSTRING(p.RawKey, CHARINDEX(''___'', p.RawKey) + 3, 50) ELSE '''' END, 50)
                ORDER BY (SELECT NULL)
            ) AS rn
        FROM Parsed p
        WHERE p.RawVal <> N''''
          AND (
                CHARINDEX(''___'', p.RawKey) <= 1
                OR LOWER(p.RawVal) IN (N''1'', N''checked'', N''true'')
              )
    )
    INSERT INTO [dbo].[REDCAP_RECORD_VALUE]
        (RawRecordId, MaDuAn, Api_Id, FieldName, ChoiceCode, ValueText, ValueNum, ValueDate)
    SELECT RawRecordId, MaDuAn, Api_Id, FieldName, ChoiceCode, ValueText, ValueNum, ValueDate
    FROM Normalized
    WHERE rn = 1;

    SET @InsertedValues = @@ROWCOUNT;
END');
GO

-- ===================================================================================
-- §14 OWNERSHIP MARKERS — DAS-19 (BVTL_SYS_SETTING)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-19] PROD guard — batch skipped.'; RETURN; END
PRINT N'§14 Ghi ownership markers DAS-19 vào BVTL_SYS_SETTING...';

IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS19_Owned_REDCAP_RECORD_VALUE')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS19_Owned_REDCAP_RECORD_VALUE', '1', N'DAS-19: Bảng kho giá trị phẳng REDCAP_RECORD_VALUE (nén trang)', 'DAS-19', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS19_Owned_TVP_RedcapRecordValue')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS19_Owned_TVP_RedcapRecordValue', '1', N'DAS-19: TVP dbo.TVP_RedcapRecordValue', 'DAS-19', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS19_Owned_SP_REDCAP_VALUE_REBUILD')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS19_Owned_SP_REDCAP_VALUE_REBUILD', '1', N'DAS-19: SP dbo.SP_REDCAP_VALUE_REBUILD', 'DAS-19', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS19_Applied')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS19_Applied', '1', N'DAS-19 Gói C (REDCAP_RECORD_VALUE) đã chạy thành công', 'DAS-19', GETDATE());

    PRINT N'  -> Đã ghi ownership markers DAS19.';
END
ELSE
    PRINT N'  Bảng BVTL_SYS_SETTING chưa tồn tại — bỏ qua ownership markers DAS-19.';
GO

-- ===================================================================================
-- §15 BVTL_DU_AN_UNIT — Danh mục đơn vị theo dự án (ánh xạ CityCode, DAS-20)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-20] PROD guard — batch skipped.'; RETURN; END
PRINT N'§15 Tạo bảng BVTL_DU_AN_UNIT nếu chưa tồn tại...';

IF OBJECT_ID(N'dbo.BVTL_DU_AN_UNIT', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[BVTL_DU_AN_UNIT] (
        [MaDuAn]      VARCHAR(50)    NOT NULL,
        [UnitCode]    NVARCHAR(150)  NOT NULL,
        [UnitName]    NVARCHAR(250)  NULL,
        [CityCode]    VARCHAR(50)    NULL,
        [IsActive]    BIT            NOT NULL CONSTRAINT [DF_BVTL_DU_AN_UNIT_IsActive] DEFAULT (1),
        [CreatedAt]   DATETIME       NOT NULL CONSTRAINT [DF_BVTL_DU_AN_UNIT_CreatedAt] DEFAULT (GETDATE()),
        [UpdatedBy]   VARCHAR(100)   NULL,
        [UpdatedDate] DATETIME       NULL,
        CONSTRAINT [PK_BVTL_DU_AN_UNIT] PRIMARY KEY CLUSTERED ([MaDuAn] ASC, [UnitCode] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_DU_AN_UNIT.';
END
ELSE
    PRINT N'  BVTL_DU_AN_UNIT đã tồn tại — bỏ qua.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-20] PROD guard — batch skipped.'; RETURN; END
IF OBJECT_ID(N'dbo.BVTL_DU_AN_UNIT', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.BVTL_DU_AN_UNIT') AND name = N'IX_BVTL_DU_AN_UNIT_City')
BEGIN
    CREATE NONCLUSTERED INDEX [IX_BVTL_DU_AN_UNIT_City]
        ON [dbo].[BVTL_DU_AN_UNIT] ([MaDuAn], [CityCode])
        WHERE [CityCode] IS NOT NULL;
    PRINT N'  -> Đã tạo IX_BVTL_DU_AN_UNIT_City.';
END
GO

-- ===================================================================================
-- §16 OWNERSHIP MARKERS — DAS-20 (BVTL_SYS_SETTING)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-20] PROD guard — batch skipped.'; RETURN; END
PRINT N'§16 Ghi ownership markers DAS-20 vào BVTL_SYS_SETTING...';

IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS20_Owned_BVTL_DU_AN_UNIT')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS20_Owned_BVTL_DU_AN_UNIT', '1', N'DAS-20: Bảng danh mục đơn vị dự án BVTL_DU_AN_UNIT', 'DAS-20', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS20_Applied')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS20_Applied', '1', N'DAS-20 Gói D (Phân quyền đơn vị & Khai thác Dữ liệu v2) đã chạy thành công', 'DAS-20', GETDATE());

    PRINT N'  -> Đã ghi ownership markers DAS20.';
END
ELSE
    PRINT N'  Bảng BVTL_SYS_SETTING chưa tồn tại — bỏ qua ownership markers DAS-20.';
GO

-- ===================================================================================
-- §17 REDCAP_INDICATOR_DEF — Mở rộng cột Engine Chỉ Số v2.1 (DAS-21)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-21] PROD guard — batch skipped.'; RETURN; END
PRINT N'§17 REDCAP_INDICATOR_DEF — Mở rộng các cột chỉ số v2.1...';

IF OBJECT_ID(N'dbo.REDCAP_INDICATOR_DEF', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'Api_Id') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [Api_Id] INT NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'AggType') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [AggType] VARCHAR(20) NOT NULL CONSTRAINT [DF_REDCAP_INDICATOR_DEF_AggType] DEFAULT ('COUNT');
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'CountUnit') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [CountUnit] VARCHAR(20) NOT NULL CONSTRAINT [DF_REDCAP_INDICATOR_DEF_CountUnit] DEFAULT ('RECORD');
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'ValueField') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [ValueField] VARCHAR(150) NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'DateField') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [DateField] VARCHAR(150) NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'NumeratorCode') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [NumeratorCode] VARCHAR(80) NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'DenominatorCode') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [DenominatorCode] VARCHAR(80) NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'Description') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [Description] NVARCHAR(500) NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'FormatHint') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [FormatHint] VARCHAR(50) NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'DefVersion') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [DefVersion] INT NOT NULL CONSTRAINT [DF_REDCAP_INDICATOR_DEF_DefVersion] DEFAULT (1);
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'CreatedBy') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [CreatedBy] VARCHAR(100) NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'CreatedDate') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [CreatedDate] DATETIME NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'UpdatedBy') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [UpdatedBy] VARCHAR(100) NULL;
    IF COL_LENGTH(N'dbo.REDCAP_INDICATOR_DEF', N'UpdatedDate') IS NULL
        ALTER TABLE [dbo].[REDCAP_INDICATOR_DEF] ADD [UpdatedDate] DATETIME NULL;
    PRINT N'  -> Đã kiểm tra/bổ sung cột REDCAP_INDICATOR_DEF v2.1.';
END
ELSE
    PRINT N'  Bảng REDCAP_INDICATOR_DEF chưa tồn tại — chạy SQL_MultiProject_v2_Schema.sql trước.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-21] PROD guard — batch skipped.'; RETURN; END
IF OBJECT_ID(N'dbo.REDCAP_INDICATOR_DEF', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_INDICATOR_DEF') AND name = N'UQ_REDCAP_INDICATOR_DEF_Code')
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_REDCAP_INDICATOR_DEF_Code]
        ON [dbo].[REDCAP_INDICATOR_DEF] ([MaDuAn], [IndicatorCode]);
    PRINT N'  -> Đã tạo UQ_REDCAP_INDICATOR_DEF_Code.';
END
GO

-- ===================================================================================
-- §18 REDCAP_INDICATOR_RESULT — Cache kết quả chỉ số theo đơn vị & DefVersion (DAS-21)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-21] PROD guard — batch skipped.'; RETURN; END
PRINT N'§18 Tạo bảng REDCAP_INDICATOR_RESULT nếu chưa tồn tại...';

IF OBJECT_ID(N'dbo.REDCAP_INDICATOR_RESULT', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[REDCAP_INDICATOR_RESULT] (
        [Id]            BIGINT         IDENTITY(1,1) NOT NULL,
        [MaDuAn]        VARCHAR(50)    NOT NULL,
        [IndicatorCode] VARCHAR(80)    NOT NULL,
        [DefVersion]    INT            NOT NULL,
        [PeriodType]    VARCHAR(20)    NOT NULL,
        [PeriodKey]     VARCHAR(30)    NOT NULL,
        [UnitCode]      NVARCHAR(150)  NOT NULL CONSTRAINT [DF_REDCAP_INDICATOR_RESULT_UnitCode] DEFAULT (N''),
        [Dim1Value]     NVARCHAR(150)  NOT NULL CONSTRAINT [DF_REDCAP_INDICATOR_RESULT_Dim1Value] DEFAULT (N''),
        [Dim2Value]     NVARCHAR(150)  NOT NULL CONSTRAINT [DF_REDCAP_INDICATOR_RESULT_Dim2Value] DEFAULT (N''),
        [Value]         DECIMAL(18,4)  NULL,
        [Numerator]     DECIMAL(18,4)  NULL,
        [Denominator]   DECIMAL(18,4)  NULL,
        [ComputedAt]    DATETIME       NOT NULL CONSTRAINT [DF_REDCAP_INDICATOR_RESULT_ComputedAt] DEFAULT (GETDATE()),
        [SyncLogId]     BIGINT         NULL,
        CONSTRAINT [PK_REDCAP_INDICATOR_RESULT] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo REDCAP_INDICATOR_RESULT.';
END
ELSE
    PRINT N'  REDCAP_INDICATOR_RESULT đã tồn tại — bỏ qua.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-21] PROD guard — batch skipped.'; RETURN; END
IF OBJECT_ID(N'dbo.REDCAP_INDICATOR_RESULT', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_INDICATOR_RESULT') AND name = N'UQ_REDCAP_INDICATOR_RESULT_Key')
        CREATE UNIQUE NONCLUSTERED INDEX [UQ_REDCAP_INDICATOR_RESULT_Key]
            ON [dbo].[REDCAP_INDICATOR_RESULT] ([MaDuAn], [IndicatorCode], [DefVersion], [PeriodType], [PeriodKey], [UnitCode], [Dim1Value], [Dim2Value]);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_INDICATOR_RESULT') AND name = N'IX_REDCAP_INDICATOR_RESULT_Lookup')
        CREATE NONCLUSTERED INDEX [IX_REDCAP_INDICATOR_RESULT_Lookup]
            ON [dbo].[REDCAP_INDICATOR_RESULT] ([MaDuAn], [PeriodType], [PeriodKey], [IndicatorCode]);

    PRINT N'  -> Đã kiểm tra/tạo chỉ mục REDCAP_INDICATOR_RESULT.';
END
GO

-- ===================================================================================
-- §19 OWNERSHIP MARKERS — DAS-21 (BVTL_SYS_SETTING)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-21] PROD guard — batch skipped.'; RETURN; END
PRINT N'§19 Ghi ownership markers DAS-21 vào BVTL_SYS_SETTING...';

IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS21_Owned_REDCAP_INDICATOR_DEF_v2')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS21_Owned_REDCAP_INDICATOR_DEF_v2', '1', N'DAS-21: Mở rộng cột Engine chỉ số v2.1 trên REDCAP_INDICATOR_DEF', 'DAS-21', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS21_Owned_REDCAP_INDICATOR_RESULT')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS21_Owned_REDCAP_INDICATOR_RESULT', '1', N'DAS-21: Bảng cache kết quả chỉ số REDCAP_INDICATOR_RESULT', 'DAS-21', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS21_Applied')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS21_Applied', '1', N'DAS-21 Gói E (Engine Chỉ Số) đã chạy thành công', 'DAS-21', GETDATE());

    PRINT N'  -> Đã ghi ownership markers DAS21.';
END
ELSE
    PRINT N'  Bảng BVTL_SYS_SETTING chưa tồn tại — bỏ qua ownership markers DAS-21.';
GO

-- ===================================================================================
-- §20 REDCAP_REPORT_DEF — Định nghĩa mẫu báo cáo động v2.1 (DAS-22)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-22] PROD guard — batch skipped.'; RETURN; END
PRINT N'§20 Tạo bảng REDCAP_REPORT_DEF nếu chưa tồn tại...';

IF OBJECT_ID(N'dbo.REDCAP_REPORT_DEF', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[REDCAP_REPORT_DEF] (
        [Id]               INT            IDENTITY(1,1) NOT NULL,
        [MaDuAn]           VARCHAR(50)    NOT NULL,
        [ReportCode]       VARCHAR(80)    NOT NULL,
        [ReportName]       NVARCHAR(300)  NOT NULL,
        [SourceType]       VARCHAR(20)    NOT NULL CONSTRAINT [DF_REDCAP_REPORT_DEF_SourceType] DEFAULT ('INDICATORS'),
        [SqlViewName]      VARCHAR(150)   NULL,
        [LayoutType]       VARCHAR(20)    NOT NULL CONSTRAINT [DF_REDCAP_REPORT_DEF_LayoutType] DEFAULT ('TABLE'),
        [DefinitionJson]   NVARCHAR(MAX)  NULL,
        [PeriodType]       VARCHAR(20)    NOT NULL CONSTRAINT [DF_REDCAP_REPORT_DEF_PeriodType] DEFAULT ('MONTH'),
        [PeriodStartDay]   TINYINT        NULL,
        [TemplateFilePath] NVARCHAR(500)  NULL,
        [IsActive]         BIT            NOT NULL CONSTRAINT [DF_REDCAP_REPORT_DEF_IsActive] DEFAULT (1),
        [CreatedBy]        VARCHAR(100)   NULL,
        [CreatedDate]      DATETIME       NULL,
        [UpdatedBy]        VARCHAR(100)   NULL,
        [UpdatedDate]      DATETIME       NULL,
        CONSTRAINT [PK_REDCAP_REPORT_DEF] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo REDCAP_REPORT_DEF.';
END
ELSE
    PRINT N'  REDCAP_REPORT_DEF đã tồn tại — bỏ qua.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-22] PROD guard — batch skipped.'; RETURN; END
IF OBJECT_ID(N'dbo.REDCAP_REPORT_DEF', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_REPORT_DEF') AND name = N'UQ_REDCAP_REPORT_DEF_Code')
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_REDCAP_REPORT_DEF_Code]
        ON [dbo].[REDCAP_REPORT_DEF] ([MaDuAn], [ReportCode]);
    PRINT N'  -> Đã tạo UQ_REDCAP_REPORT_DEF_Code.';
END
GO

-- ===================================================================================
-- §21 OWNERSHIP MARKERS — DAS-22 & DAS-23 (BVTL_SYS_SETTING)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-22] PROD guard — batch skipped.'; RETURN; END
PRINT N'§21 Ghi ownership markers DAS-22 / DAS-23 vào BVTL_SYS_SETTING...';

IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS22_Owned_REDCAP_REPORT_DEF')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS22_Owned_REDCAP_REPORT_DEF', '1', N'DAS-22: Bảng định nghĩa báo cáo REDCAP_REPORT_DEF', 'DAS-22', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS22_Applied')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS22_Applied', '1', N'DAS-22 Gói F1 (Báo cáo động & mẫu Excel) đã chạy thành công', 'DAS-22', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS23_Applied')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS23_Applied', '1', N'DAS-23 Gói F2 (Dashboard động) đã chạy thành công', 'DAS-23', GETDATE());

    PRINT N'  -> Đã ghi ownership markers DAS22/DAS23.';
END
GO

-- ===================================================================================
-- §22 REDCAP_DQ_ISSUE — Lưu trữ & tự đóng cảnh báo chất lượng dữ liệu (DAS-24)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-24] PROD guard — batch skipped.'; RETURN; END
PRINT N'§22 Tạo bảng REDCAP_DQ_ISSUE nếu chưa tồn tại...';

IF OBJECT_ID(N'dbo.REDCAP_DQ_ISSUE', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[REDCAP_DQ_ISSUE] (
        [Id]              BIGINT         IDENTITY(1,1) NOT NULL,
        [MaDuAn]          VARCHAR(50)    NOT NULL,
        [Api_Id]          INT            NOT NULL,
        [RawRecordId]     BIGINT         NULL,
        [RecordId]        VARCHAR(100)   NOT NULL,
        [FieldName]       VARCHAR(150)   NOT NULL,
        [RuleCode]        VARCHAR(60)    NOT NULL,
        [Severity]        VARCHAR(20)    NOT NULL,
        [MessageRedacted] NVARCHAR(500)  NULL,
        [Status]          VARCHAR(20)    NOT NULL CONSTRAINT [DF_REDCAP_DQ_ISSUE_Status] DEFAULT ('OPEN'),
        [FirstDetectedAt] DATETIME       NOT NULL CONSTRAINT [DF_REDCAP_DQ_ISSUE_FirstDetectedAt] DEFAULT (GETDATE()),
        [LastSeenAt]      DATETIME       NOT NULL CONSTRAINT [DF_REDCAP_DQ_ISSUE_LastSeenAt] DEFAULT (GETDATE()),
        [ResolvedAt]      DATETIME       NULL,
        CONSTRAINT [PK_REDCAP_DQ_ISSUE] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo REDCAP_DQ_ISSUE.';
END
ELSE
    PRINT N'  REDCAP_DQ_ISSUE đã tồn tại — bỏ qua.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-24] PROD guard — batch skipped.'; RETURN; END
IF OBJECT_ID(N'dbo.REDCAP_DQ_ISSUE', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_DQ_ISSUE') AND name = N'IX_REDCAP_DQ_ISSUE_Lookup')
        CREATE NONCLUSTERED INDEX [IX_REDCAP_DQ_ISSUE_Lookup]
            ON [dbo].[REDCAP_DQ_ISSUE] ([MaDuAn], [Api_Id], [Status], [Severity]);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.REDCAP_DQ_ISSUE') AND name = N'IX_REDCAP_DQ_ISSUE_Key')
        CREATE NONCLUSTERED INDEX [IX_REDCAP_DQ_ISSUE_Key]
            ON [dbo].[REDCAP_DQ_ISSUE] ([MaDuAn], [Api_Id], [RecordId], [FieldName], [RuleCode]);

    PRINT N'  -> Đã kiểm tra/tạo chỉ mục REDCAP_DQ_ISSUE.';
END
GO

-- ===================================================================================
-- §23 OWNERSHIP MARKERS — DAS-24 (BVTL_SYS_SETTING)
-- ===================================================================================
IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-24] PROD guard — batch skipped.'; RETURN; END
PRINT N'§23 Ghi ownership markers DAS-24 vào BVTL_SYS_SETTING...';

IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS24_Owned_REDCAP_DQ_ISSUE')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS24_Owned_REDCAP_DQ_ISSUE', '1', N'DAS-24: Bảng lưu trữ cảnh báo DQ REDCAP_DQ_ISSUE', 'DAS-24', GETDATE());

    IF NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS24_Applied')
        INSERT INTO dbo.BVTL_SYS_SETTING (SettingKey, SettingValue, Description, UpdatedBy, UpdatedDate)
        VALUES ('DAS24_Applied', '1', N'DAS-24 Gói G (DQ Issues, Streaming Snapshot & Notify UI) đã chạy thành công', 'DAS-24', GETDATE());

    PRINT N'  -> Đã ghi ownership markers DAS24.';
END
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-24] PROD guard — batch skipped.'; RETURN; END
PRINT N'=== HOÀN TẤT SCRIPT NÂNG CẤP v2.1 (DAS-16..DAS-24) ===';
PRINT N'=== Môi trường: ' + DB_NAME() + N' ===';
GO
