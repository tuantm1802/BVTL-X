-- ===================================================================================
-- SCRIPT NÂNG CẤP ĐA DỰ ÁN v2: SCHEMA SQL (BVTL-X / DAS-03)
-- Mô tả: Additive + Idempotent — Hiệu lực 6/12/24 tháng, REDCap Hybrid 3 tầng
-- Chạy trên: BVTL_REPORTING_DEV (TUYỆT ĐỐI KHÔNG chạy trên PROD)
-- Tạo ngày: 2026-12-23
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
    RAISERROR(N'[DAS-03] An toan: Chan chay tren PROD DB. Script chi duoc chay tren DEV/Test.', 16, 1);
    RETURN;
END
PRINT N'§0 Safety guard: DB = ' + DB_NAME() + N' — OK (không phải PROD).';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
SET NOCOUNT ON;
PRINT N'=== BẮT ĐẦU SCRIPT NÂNG CẤP ĐA DỰ ÁN v2 (DAS-03) ===';
PRINT N'=== Môi trường: ' + DB_NAME() + N' ===';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ===================================================================================
-- §1a  NỚI RỘNG CÁC CỘT VARCHAR HIỆN CÓ (Idempotent — chỉ ALTER nếu chưa đủ độ rộng)
-- ===================================================================================
PRINT N'§1a Nới rộng VARCHAR hiện có...';

-- BVTL_API.TokenApi: VARCHAR(100) -> VARCHAR(512) (cần để lưu enc:v1:... từ DAS-02)
IF EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.BVTL_API')
      AND name = N'TokenApi'
      AND max_length != -1   -- bỏ qua VARCHAR(MAX) — không cần nới
      AND max_length < 512
)
BEGIN
    PRINT N'  Nới BVTL_API.TokenApi -> VARCHAR(512)...';
    ALTER TABLE [dbo].[BVTL_API] ALTER COLUMN [TokenApi] VARCHAR(512) NOT NULL;
    PRINT N'  -> Đã nới BVTL_API.TokenApi.';
END
ELSE
    PRINT N'  BVTL_API.TokenApi đã đủ độ rộng (>= 512) hoặc cột không tồn tại.';

-- BVTL_QT_NGUOI_DUNG.Password: VARCHAR(32) -> VARCHAR(256) (PBKDF2-v1/v2)
IF EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.BVTL_QT_NGUOI_DUNG')
      AND name = N'Password'
      AND max_length != -1
      AND max_length < 256
)
BEGIN
    PRINT N'  Nới BVTL_QT_NGUOI_DUNG.Password -> VARCHAR(256)...';
    ALTER TABLE [dbo].[BVTL_QT_NGUOI_DUNG] ALTER COLUMN [Password] VARCHAR(256) NULL;
    PRINT N'  -> Đã nới BVTL_QT_NGUOI_DUNG.Password.';
END
ELSE
    PRINT N'  BVTL_QT_NGUOI_DUNG.Password đã đủ độ rộng (>= 256) hoặc cột không tồn tại.';

-- BVTL_QT_NGUOI_DUNG.MaDuAn: VARCHAR(50) -> VARCHAR(250) (tương thích CSV đa dự án)
IF EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.BVTL_QT_NGUOI_DUNG')
      AND name = N'MaDuAn'
      AND max_length != -1
      AND max_length < 250
)
BEGIN
    PRINT N'  Nới BVTL_QT_NGUOI_DUNG.MaDuAn -> VARCHAR(250)...';
    ALTER TABLE [dbo].[BVTL_QT_NGUOI_DUNG] ALTER COLUMN [MaDuAn] VARCHAR(250) NULL;
    PRINT N'  -> Đã nới BVTL_QT_NGUOI_DUNG.MaDuAn.';
END
ELSE
    PRINT N'  BVTL_QT_NGUOI_DUNG.MaDuAn đã đủ độ rộng (>= 250) hoặc cột không tồn tại.';

PRINT N'§1a Hoàn tất nới rộng VARCHAR.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ===================================================================================
-- §1b  THÊM CỘT MỚI VÀO BVTL_DU_AN (Idempotent — IF COL_LENGTH IS NULL)
-- ===================================================================================
PRINT N'§1b Thêm cột mới vào BVTL_DU_AN...';

IF COL_LENGTH('dbo.BVTL_DU_AN', 'IsActive') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [IsActive] BIT NOT NULL CONSTRAINT [DF_BVTL_DU_AN_IsActive] DEFAULT (1);
    PRINT N'  Đã thêm BVTL_DU_AN.IsActive.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'ProjectType') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [ProjectType] VARCHAR(20) NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.ProjectType.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'StartDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [StartDate] DATETIME NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.StartDate.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'EndDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [EndDate] DATETIME NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.EndDate.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'DurationMonths') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [DurationMonths] INT NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.DurationMonths.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'GracePeriodDays') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [GracePeriodDays] INT NOT NULL CONSTRAINT [DF_BVTL_DU_AN_GracePeriodDays] DEFAULT (30);
    PRINT N'  Đã thêm BVTL_DU_AN.GracePeriodDays DEFAULT 30.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'LifecycleStatus') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [LifecycleStatus] VARCHAR(20) NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.LifecycleStatus.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'AutoPauseSyncOnExpire') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [AutoPauseSyncOnExpire] BIT NOT NULL CONSTRAINT [DF_BVTL_DU_AN_AutoPauseSyncOnExpire] DEFAULT (1);
    PRINT N'  Đã thêm BVTL_DU_AN.AutoPauseSyncOnExpire DEFAULT 1.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'ReadOnlyOnExpire') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [ReadOnlyOnExpire] BIT NOT NULL CONSTRAINT [DF_BVTL_DU_AN_ReadOnlyOnExpire] DEFAULT (1);
    PRINT N'  Đã thêm BVTL_DU_AN.ReadOnlyOnExpire DEFAULT 1.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'ArchiveAccessUntil') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [ArchiveAccessUntil] DATETIME NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.ArchiveAccessUntil.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'MaskPiiAfterExpiry') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [MaskPiiAfterExpiry] BIT NOT NULL CONSTRAINT [DF_BVTL_DU_AN_MaskPiiAfterExpiry] DEFAULT (0);
    PRINT N'  Đã thêm BVTL_DU_AN.MaskPiiAfterExpiry DEFAULT 0.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'UnitMappingMode') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [UnitMappingMode] VARCHAR(20) NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.UnitMappingMode.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'UnitMappingField') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [UnitMappingField] VARCHAR(150) NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.UnitMappingField.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'ThemeColor') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [ThemeColor] VARCHAR(20) NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.ThemeColor.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'LogoUrl') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [LogoUrl] NVARCHAR(500) NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.LogoUrl.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'OwnerUserId') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [OwnerUserId] BIGINT NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.OwnerUserId.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'Description') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [Description] NVARCHAR(1000) NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.Description.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'CreatedBy') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [CreatedBy] VARCHAR(50) NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.CreatedBy.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'CreatedDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [CreatedDate] DATETIME NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.CreatedDate.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'UpdatedBy') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [UpdatedBy] VARCHAR(50) NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.UpdatedBy.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'UpdatedDate') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [UpdatedDate] DATETIME NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.UpdatedDate.';
END

IF COL_LENGTH('dbo.BVTL_DU_AN', 'ArchivedAt') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN] ADD [ArchivedAt] DATETIME NULL;
    PRINT N'  Đã thêm BVTL_DU_AN.ArchivedAt.';
END

PRINT N'§1b Hoàn tất bổ sung cột BVTL_DU_AN.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ===================================================================================
-- §1c  THÊM CỘT MỚI VÀO BVTL_API (Idempotent — IF COL_LENGTH IS NULL)
-- ===================================================================================
PRINT N'§1c Thêm cột mới vào BVTL_API...';

IF COL_LENGTH('dbo.BVTL_API', 'BaseServerUrl') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [BaseServerUrl] VARCHAR(500) NULL;
    PRINT N'  Đã thêm BVTL_API.BaseServerUrl.';
END

IF COL_LENGTH('dbo.BVTL_API', 'FormNames') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [FormNames] NVARCHAR(MAX) NULL;
    PRINT N'  Đã thêm BVTL_API.FormNames.';
END

IF COL_LENGTH('dbo.BVTL_API', 'FilterLogic') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [FilterLogic] NVARCHAR(MAX) NULL;
    PRINT N'  Đã thêm BVTL_API.FilterLogic.';
END

IF COL_LENGTH('dbo.BVTL_API', 'ExportDataAccessGroups') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [ExportDataAccessGroups] BIT NOT NULL CONSTRAINT [DF_BVTL_API_ExportDataAccessGroups] DEFAULT (0);
    PRINT N'  Đã thêm BVTL_API.ExportDataAccessGroups DEFAULT 0.';
END

IF COL_LENGTH('dbo.BVTL_API', 'TimeoutSeconds') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [TimeoutSeconds] INT NOT NULL CONSTRAINT [DF_BVTL_API_TimeoutSeconds] DEFAULT (120);
    PRINT N'  Đã thêm BVTL_API.TimeoutSeconds DEFAULT 120.';
END

IF COL_LENGTH('dbo.BVTL_API', 'MaxRetries') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [MaxRetries] INT NOT NULL CONSTRAINT [DF_BVTL_API_MaxRetries] DEFAULT (3);
    PRINT N'  Đã thêm BVTL_API.MaxRetries DEFAULT 3.';
END

IF COL_LENGTH('dbo.BVTL_API', 'IsTokenEncrypted') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [IsTokenEncrypted] BIT NOT NULL CONSTRAINT [DF_BVTL_API_IsTokenEncrypted] DEFAULT (0);
    PRINT N'  Đã thêm BVTL_API.IsTokenEncrypted DEFAULT 0.';
END

IF COL_LENGTH('dbo.BVTL_API', 'TokenKeyVersion') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [TokenKeyVersion] VARCHAR(20) NULL;
    PRINT N'  Đã thêm BVTL_API.TokenKeyVersion.';
END

IF COL_LENGTH('dbo.BVTL_API', 'TokenLastUpdatedAt') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [TokenLastUpdatedAt] DATETIME NULL;
    PRINT N'  Đã thêm BVTL_API.TokenLastUpdatedAt.';
END

IF COL_LENGTH('dbo.BVTL_API', 'TokenMaskedPreview') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [TokenMaskedPreview] VARCHAR(30) NULL;
    PRINT N'  Đã thêm BVTL_API.TokenMaskedPreview.';
END

IF COL_LENGTH('dbo.BVTL_API', 'LastSyncStatus') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [LastSyncStatus] VARCHAR(30) NULL;
    PRINT N'  Đã thêm BVTL_API.LastSyncStatus.';
END

IF COL_LENGTH('dbo.BVTL_API', 'LastRecordCount') IS NULL
BEGIN
    ALTER TABLE [dbo].[BVTL_API] ADD [LastRecordCount] INT NULL;
    PRINT N'  Đã thêm BVTL_API.LastRecordCount.';
END

PRINT N'§1c Hoàn tất bổ sung cột BVTL_API.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ===================================================================================
-- §2  TẠO 12 BẢNG MỚI (Idempotent — IF OBJECT_ID IS NULL)
-- ===================================================================================
PRINT N'§2 Tạo 12 bảng mới...';

-- ── BVTL_SYS_SETTING ───────────────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng BVTL_SYS_SETTING...';
    CREATE TABLE [dbo].[BVTL_SYS_SETTING] (
        [SettingKey]   VARCHAR(100)   NOT NULL,
        [SettingValue] NVARCHAR(1000) NULL,
        [Description]  NVARCHAR(500)  NULL,
        [UpdatedBy]    VARCHAR(50)    NULL,
        [UpdatedDate]  DATETIME       NULL,
        CONSTRAINT [PK_BVTL_SYS_SETTING] PRIMARY KEY CLUSTERED ([SettingKey] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_SYS_SETTING.';
    EXEC sp_executesql N'
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES (''DAS03_Owned_BVTL_SYS_SETTING'', ''true'', N''Ownership marker: bảng BVTL_SYS_SETTING được tạo mới bởi DAS-03.'', ''DAS-03'', GETDATE());
    ';
END
ELSE
    PRINT N'  BVTL_SYS_SETTING đã tồn tại.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── BVTL_DU_AN_GIA_HAN_LOG ────────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.BVTL_DU_AN_GIA_HAN_LOG', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng BVTL_DU_AN_GIA_HAN_LOG...';
    CREATE TABLE [dbo].[BVTL_DU_AN_GIA_HAN_LOG] (
        [Id]           INT            IDENTITY(1,1) NOT NULL,
        [MaDuAn]       VARCHAR(50)    NOT NULL,
        [OldEndDate]   DATETIME       NULL,
        [NewEndDate]   DATETIME       NULL,
        [AddedMonths]  INT            NULL,
        [DecisionRef]  VARCHAR(100)   NULL,
        [Reason]       NVARCHAR(500)  NULL,
        [ExtendedBy]   VARCHAR(50)    NULL,
        [ExtendedDate] DATETIME       NULL,
        CONSTRAINT [PK_BVTL_DU_AN_GIA_HAN_LOG] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_DU_AN_GIA_HAN_LOG.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_BVTL_DU_AN_GIA_HAN_LOG')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_BVTL_DU_AN_GIA_HAN_LOG', 'true', N'Ownership marker: bảng BVTL_DU_AN_GIA_HAN_LOG được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  BVTL_DU_AN_GIA_HAN_LOG đã tồn tại.';

IF NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_BVTL_DU_AN_GIA_HAN_LOG_DU_AN'
)
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN_GIA_HAN_LOG]
        ADD CONSTRAINT [FK_BVTL_DU_AN_GIA_HAN_LOG_DU_AN]
        FOREIGN KEY ([MaDuAn]) REFERENCES [dbo].[BVTL_DU_AN] ([maduan]);
    PRINT N'  -> FK BVTL_DU_AN_GIA_HAN_LOG -> BVTL_DU_AN đã tạo.';
END
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── BVTL_DU_AN_FEATURE_FLAG ───────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.BVTL_DU_AN_FEATURE_FLAG', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng BVTL_DU_AN_FEATURE_FLAG...';
    CREATE TABLE [dbo].[BVTL_DU_AN_FEATURE_FLAG] (
        [Id]          INT          IDENTITY(1,1) NOT NULL,
        [MaDuAn]      VARCHAR(50)  NOT NULL,
        [FlagCode]    VARCHAR(80)  NOT NULL,
        [IsEnabled]   BIT          NOT NULL CONSTRAINT [DF_BVTL_DU_AN_FEATURE_FLAG_IsEnabled] DEFAULT (0),
        [UpdatedBy]   VARCHAR(50)  NULL,
        [UpdatedDate] DATETIME     NULL,
        CONSTRAINT [PK_BVTL_DU_AN_FEATURE_FLAG] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [UQ_BVTL_DU_AN_FEATURE_FLAG] UNIQUE NONCLUSTERED ([MaDuAn] ASC, [FlagCode] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_DU_AN_FEATURE_FLAG.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_BVTL_DU_AN_FEATURE_FLAG')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_BVTL_DU_AN_FEATURE_FLAG', 'true', N'Ownership marker: bảng BVTL_DU_AN_FEATURE_FLAG được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  BVTL_DU_AN_FEATURE_FLAG đã tồn tại.';

IF NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_BVTL_DU_AN_FEATURE_FLAG_DU_AN'
)
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN_FEATURE_FLAG]
        ADD CONSTRAINT [FK_BVTL_DU_AN_FEATURE_FLAG_DU_AN]
        FOREIGN KEY ([MaDuAn]) REFERENCES [dbo].[BVTL_DU_AN] ([maduan]);
    PRINT N'  -> FK BVTL_DU_AN_FEATURE_FLAG -> BVTL_DU_AN đã tạo.';
END
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── BVTL_DU_AN_NOTIFY_CFG ────────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.BVTL_DU_AN_NOTIFY_CFG', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng BVTL_DU_AN_NOTIFY_CFG...';
    CREATE TABLE [dbo].[BVTL_DU_AN_NOTIFY_CFG] (
        [Id]              INT          IDENTITY(1,1) NOT NULL,
        [MaDuAn]          VARCHAR(50)  NOT NULL,
        [Channel]         VARCHAR(30)  NULL,
        [TargetRef]       VARCHAR(200) NULL,
        [SecretRefKey]    VARCHAR(100) NULL,
        [IsEnabled]       BIT          NOT NULL CONSTRAINT [DF_BVTL_DU_AN_NOTIFY_CFG_IsEnabled] DEFAULT (1),
        [CooldownMinutes] INT          NULL,
        [LastSentAt]      DATETIME     NULL,
        CONSTRAINT [PK_BVTL_DU_AN_NOTIFY_CFG] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_DU_AN_NOTIFY_CFG.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_BVTL_DU_AN_NOTIFY_CFG')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_BVTL_DU_AN_NOTIFY_CFG', 'true', N'Ownership marker: bảng BVTL_DU_AN_NOTIFY_CFG được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  BVTL_DU_AN_NOTIFY_CFG đã tồn tại.';

IF NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_BVTL_DU_AN_NOTIFY_CFG_DU_AN'
)
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN_NOTIFY_CFG]
        ADD CONSTRAINT [FK_BVTL_DU_AN_NOTIFY_CFG_DU_AN]
        FOREIGN KEY ([MaDuAn]) REFERENCES [dbo].[BVTL_DU_AN] ([maduan]);
    PRINT N'  -> FK BVTL_DU_AN_NOTIFY_CFG -> BVTL_DU_AN đã tạo.';
END
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── BVTL_QT_NGUOI_DUNG_DU_AN ─────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.BVTL_QT_NGUOI_DUNG_DU_AN', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng BVTL_QT_NGUOI_DUNG_DU_AN...';
    CREATE TABLE [dbo].[BVTL_QT_NGUOI_DUNG_DU_AN] (
        [Id]             INT          IDENTITY(1,1) NOT NULL,
        [NguoiDungId]    BIGINT       NOT NULL,
        [MaDuAn]         VARCHAR(50)  NOT NULL,
        [RoleId]         VARCHAR(50)  NULL,
        [CityScopeMode]  VARCHAR(20)  NOT NULL CONSTRAINT [DF_BVTL_QT_NGUOI_DUNG_DU_AN_CityScopeMode] DEFAULT ('Inherit'),
        [CustomCityCodes] VARCHAR(250) NULL,
        [ValidFrom]      DATETIME     NULL,
        [ValidTo]        DATETIME     NULL,
        [IsDefault]      BIT          NOT NULL CONSTRAINT [DF_BVTL_QT_NGUOI_DUNG_DU_AN_IsDefault] DEFAULT (0),
        [IsActive]       BIT          NOT NULL CONSTRAINT [DF_BVTL_QT_NGUOI_DUNG_DU_AN_IsActive] DEFAULT (1),
        [AssignedBy]     VARCHAR(50)  NULL,
        [AssignedDate]   DATETIME     NULL,
        [UpdatedBy]      VARCHAR(50)  NULL,
        [UpdatedDate]    DATETIME     NULL,
        CONSTRAINT [PK_BVTL_QT_NGUOI_DUNG_DU_AN] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [UQ_BVTL_QT_NGUOI_DUNG_DU_AN] UNIQUE NONCLUSTERED ([NguoiDungId] ASC, [MaDuAn] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_QT_NGUOI_DUNG_DU_AN.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_BVTL_QT_NGUOI_DUNG_DU_AN')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_BVTL_QT_NGUOI_DUNG_DU_AN', 'true', N'Ownership marker: bảng BVTL_QT_NGUOI_DUNG_DU_AN được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  BVTL_QT_NGUOI_DUNG_DU_AN đã tồn tại.';

IF NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_BVTL_QT_NGUOI_DUNG_DU_AN_NGUOI_DUNG'
)
BEGIN
    ALTER TABLE [dbo].[BVTL_QT_NGUOI_DUNG_DU_AN]
        ADD CONSTRAINT [FK_BVTL_QT_NGUOI_DUNG_DU_AN_NGUOI_DUNG]
        FOREIGN KEY ([NguoiDungId]) REFERENCES [dbo].[BVTL_QT_NGUOI_DUNG] ([ID]);
    PRINT N'  -> FK BVTL_QT_NGUOI_DUNG_DU_AN -> BVTL_QT_NGUOI_DUNG đã tạo.';
END

IF NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_BVTL_QT_NGUOI_DUNG_DU_AN_DU_AN'
)
BEGIN
    ALTER TABLE [dbo].[BVTL_QT_NGUOI_DUNG_DU_AN]
        ADD CONSTRAINT [FK_BVTL_QT_NGUOI_DUNG_DU_AN_DU_AN]
        FOREIGN KEY ([MaDuAn]) REFERENCES [dbo].[BVTL_DU_AN] ([maduan]);
    PRINT N'  -> FK BVTL_QT_NGUOI_DUNG_DU_AN -> BVTL_DU_AN đã tạo.';
END

IF NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_BVTL_QT_NGUOI_DUNG_DU_AN_QUYEN'
)
BEGIN
    ALTER TABLE [dbo].[BVTL_QT_NGUOI_DUNG_DU_AN]
        ADD CONSTRAINT [FK_BVTL_QT_NGUOI_DUNG_DU_AN_QUYEN]
        FOREIGN KEY ([RoleId]) REFERENCES [dbo].[BVTL_QT_QUYEN] ([ID]);
    PRINT N'  -> FK BVTL_QT_NGUOI_DUNG_DU_AN.RoleId -> BVTL_QT_QUYEN đã tạo.';
END
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── BVTL_API_SYNC_LOG ────────────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.BVTL_API_SYNC_LOG', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng BVTL_API_SYNC_LOG...';
    CREATE TABLE [dbo].[BVTL_API_SYNC_LOG] (
        [Id]              BIGINT         IDENTITY(1,1) NOT NULL,
        [Api_Id]          INT            NULL,
        [Api_Code]        VARCHAR(50)    NULL,
        [MaDuAn]          VARCHAR(50)    NULL,
        [TriggerType]     VARCHAR(20)    NULL,
        [TriggeredBy]     NVARCHAR(100)  NULL,
        [StartedAt]       DATETIME       NULL,
        [EndedAt]         DATETIME       NULL,
        [HttpStatus]      INT            NULL,
        [RecordsFetched]  INT            NULL,
        [RecordsInserted] INT            NULL,
        [RecordsUpdated]  INT            NULL,
        [DqWarnings]      INT            NULL,
        [DqErrors]        INT            NULL,
        [Status]          VARCHAR(30)    NULL,
        [MessageRedacted] NVARCHAR(MAX)  NULL,
        CONSTRAINT [PK_BVTL_API_SYNC_LOG] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_API_SYNC_LOG.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_BVTL_API_SYNC_LOG')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_BVTL_API_SYNC_LOG', 'true', N'Ownership marker: bảng BVTL_API_SYNC_LOG được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  BVTL_API_SYNC_LOG đã tồn tại.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── BVTL_API_FIELD_MAPPING ───────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.BVTL_API_FIELD_MAPPING', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng BVTL_API_FIELD_MAPPING...';
    CREATE TABLE [dbo].[BVTL_API_FIELD_MAPPING] (
        [Id]            INT           IDENTITY(1,1) NOT NULL,
        [Api_Id]        INT           NULL,
        [MaDuAn]        VARCHAR(50)   NULL,
        [SourceField]   VARCHAR(150)  NOT NULL,
        [TargetColumn]  VARCHAR(150)  NOT NULL,
        [TransformRule] NVARCHAR(500) NULL,
        [IsRequired]    BIT           NOT NULL CONSTRAINT [DF_BVTL_API_FIELD_MAPPING_IsRequired] DEFAULT (0),
        [IsActive]      BIT           NOT NULL CONSTRAINT [DF_BVTL_API_FIELD_MAPPING_IsActive] DEFAULT (1),
        CONSTRAINT [PK_BVTL_API_FIELD_MAPPING] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_API_FIELD_MAPPING.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_BVTL_API_FIELD_MAPPING')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_BVTL_API_FIELD_MAPPING', 'true', N'Ownership marker: bảng BVTL_API_FIELD_MAPPING được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  BVTL_API_FIELD_MAPPING đã tồn tại.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── REDCAP_RAW_RECORD (Hybrid Tầng 1 — Raw JSON Landing Zone) ─────────────────────
IF OBJECT_ID(N'dbo.REDCAP_RAW_RECORD', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng REDCAP_RAW_RECORD (Hybrid Tầng 1)...';
    CREATE TABLE [dbo].[REDCAP_RAW_RECORD] (
        [Id]                 BIGINT       IDENTITY(1,1) NOT NULL,
        [MaDuAn]             VARCHAR(50)  NOT NULL,
        [Api_Id]             INT          NOT NULL,
        [RecordId]           VARCHAR(100) NOT NULL,
        [RepeatInstrument]   VARCHAR(150) NOT NULL CONSTRAINT [DF_REDCAP_RAW_RECORD_RepeatInstrument] DEFAULT (''),
        [RepeatInstance]     INT          NOT NULL CONSTRAINT [DF_REDCAP_RAW_RECORD_RepeatInstance] DEFAULT (0),
        [Dag]                VARCHAR(150) NULL,
        [FormCompleteStatus] VARCHAR(50)  NULL,
        [PayloadJson]        NVARCHAR(MAX) NOT NULL
            CONSTRAINT [CK_REDCAP_RAW_RECORD_PayloadJson] CHECK (ISJSON([PayloadJson]) = 1),
        [PayloadHash]        VARCHAR(64)  NULL,
        [IsDeletedInSource]  BIT          NOT NULL CONSTRAINT [DF_REDCAP_RAW_RECORD_IsDeletedInSource] DEFAULT (0),
        [SyncedAt]           DATETIME     NULL,
        CONSTRAINT [PK_REDCAP_RAW_RECORD] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [UQ_REDCAP_RAW_RECORD] UNIQUE NONCLUSTERED (
            [MaDuAn] ASC, [Api_Id] ASC, [RecordId] ASC,
            [RepeatInstrument] ASC, [RepeatInstance] ASC
        )
    );
    PRINT N'  -> Đã tạo REDCAP_RAW_RECORD.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_REDCAP_RAW_RECORD')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_REDCAP_RAW_RECORD', 'true', N'Ownership marker: bảng REDCAP_RAW_RECORD được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  REDCAP_RAW_RECORD đã tồn tại.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── REDCAP_DATA_DICTIONARY (Hybrid Tầng 2 — Schema & Metadata) ───────────────────
IF OBJECT_ID(N'dbo.REDCAP_DATA_DICTIONARY', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng REDCAP_DATA_DICTIONARY (Hybrid Tầng 2)...';
    CREATE TABLE [dbo].[REDCAP_DATA_DICTIONARY] (
        [Id]             INT            IDENTITY(1,1) NOT NULL,
        [MaDuAn]         VARCHAR(50)    NOT NULL,
        [Api_Id]         INT            NULL,
        [DictVersion]    INT            NULL,
        [FieldName]      VARCHAR(150)   NOT NULL,
        [FormName]       VARCHAR(150)   NULL,
        [FieldType]      VARCHAR(50)    NULL,
        [FieldLabel]     NVARCHAR(1000) NULL,
        [ChoicesJson]    NVARCHAR(MAX)  NULL,
        [ValidationType] VARCHAR(100)   NULL,
        [TextMin]        VARCHAR(100)   NULL,
        [TextMax]        VARCHAR(100)   NULL,
        [IsRequired]     BIT            NULL,
        [BranchingLogic] NVARCHAR(1000) NULL,
        [SyncedAt]       DATETIME       NULL,
        CONSTRAINT [PK_REDCAP_DATA_DICTIONARY] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo REDCAP_DATA_DICTIONARY.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_REDCAP_DATA_DICTIONARY')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_REDCAP_DATA_DICTIONARY', 'true', N'Ownership marker: bảng REDCAP_DATA_DICTIONARY được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  REDCAP_DATA_DICTIONARY đã tồn tại.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── REDCAP_INDICATOR_DEF (Hybrid Tầng 3 — Chỉ số & Báo cáo) ─────────────────────
IF OBJECT_ID(N'dbo.REDCAP_INDICATOR_DEF', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng REDCAP_INDICATOR_DEF (Hybrid Tầng 3)...';
    CREATE TABLE [dbo].[REDCAP_INDICATOR_DEF] (
        [Id]            INT            IDENTITY(1,1) NOT NULL,
        [MaDuAn]        VARCHAR(50)    NOT NULL,
        [IndicatorCode] VARCHAR(80)    NOT NULL,
        [IndicatorName] NVARCHAR(500)  NULL,
        [GroupByField]  VARCHAR(150)   NULL,
        [FilterJson]    NVARCHAR(MAX)  NULL,
        [DisplayOrder]  INT            NULL,
        [IsActive]      BIT            NOT NULL CONSTRAINT [DF_REDCAP_INDICATOR_DEF_IsActive] DEFAULT (1),
        CONSTRAINT [PK_REDCAP_INDICATOR_DEF] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo REDCAP_INDICATOR_DEF.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_REDCAP_INDICATOR_DEF')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_REDCAP_INDICATOR_DEF', 'true', N'Ownership marker: bảng REDCAP_INDICATOR_DEF được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  REDCAP_INDICATOR_DEF đã tồn tại.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── BVTL_AUDIT_LOG ───────────────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.BVTL_AUDIT_LOG', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng BVTL_AUDIT_LOG...';
    CREATE TABLE [dbo].[BVTL_AUDIT_LOG] (
        [Id]             BIGINT        IDENTITY(1,1) NOT NULL,
        [UserId]         BIGINT        NULL,
        [UserName]       VARCHAR(50)   NULL,
        [MaDuAn]         VARCHAR(50)   NULL,
        [ActionCode]     VARCHAR(80)   NULL,
        [TargetType]     VARCHAR(80)   NULL,
        [TargetId]       VARCHAR(150)  NULL,
        [DetailRedacted] NVARCHAR(MAX) NULL,
        [IpAddress]      VARCHAR(64)   NULL,
        [CreatedDate]    DATETIME      NOT NULL CONSTRAINT [DF_BVTL_AUDIT_LOG_CreatedDate] DEFAULT (GETDATE()),
        CONSTRAINT [PK_BVTL_AUDIT_LOG] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_AUDIT_LOG.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_BVTL_AUDIT_LOG')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_BVTL_AUDIT_LOG', 'true', N'Ownership marker: bảng BVTL_AUDIT_LOG được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  BVTL_AUDIT_LOG đã tồn tại.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ── BVTL_DU_AN_SNAPSHOT ──────────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.BVTL_DU_AN_SNAPSHOT', N'U') IS NULL
BEGIN
    PRINT N'  Tạo bảng BVTL_DU_AN_SNAPSHOT...';
    CREATE TABLE [dbo].[BVTL_DU_AN_SNAPSHOT] (
        [Id]            BIGINT         IDENTITY(1,1) NOT NULL,
        [MaDuAn]        VARCHAR(50)    NOT NULL,
        [SnapshotType]  VARCHAR(30)    NULL,
        [PeriodLabel]   VARCHAR(50)    NULL,
        [FilePath]      NVARCHAR(500)  NULL,
        [Sha256Hash]    VARCHAR(64)    NULL,
        [FileSizeBytes] BIGINT         NULL,
        [CreatedBy]     VARCHAR(50)    NULL,
        [CreatedAt]     DATETIME       NOT NULL CONSTRAINT [DF_BVTL_DU_AN_SNAPSHOT_CreatedAt] DEFAULT (GETDATE()),
        CONSTRAINT [PK_BVTL_DU_AN_SNAPSHOT] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
    PRINT N'  -> Đã tạo BVTL_DU_AN_SNAPSHOT.';
    IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Owned_BVTL_DU_AN_SNAPSHOT')
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Owned_BVTL_DU_AN_SNAPSHOT', 'true', N'Ownership marker: bảng BVTL_DU_AN_SNAPSHOT được tạo mới bởi DAS-03.', 'DAS-03', GETDATE());
END
ELSE
    PRINT N'  BVTL_DU_AN_SNAPSHOT đã tồn tại.';

IF NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_BVTL_DU_AN_SNAPSHOT_DU_AN'
)
BEGIN
    ALTER TABLE [dbo].[BVTL_DU_AN_SNAPSHOT]
        ADD CONSTRAINT [FK_BVTL_DU_AN_SNAPSHOT_DU_AN]
        FOREIGN KEY ([MaDuAn]) REFERENCES [dbo].[BVTL_DU_AN] ([maduan]);
    PRINT N'  -> FK BVTL_DU_AN_SNAPSHOT -> BVTL_DU_AN đã tạo.';
END

PRINT N'§2 Hoàn tất tạo 12 bảng mới.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ===================================================================================
-- §3  SEED IDEMPOTENT (IF NOT EXISTS → INSERT)
-- ===================================================================================
PRINT N'§3 Seed dữ liệu khởi tạo...';

-- ── BVTL_SYS_SETTING ─────────────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'GlobalAutoSyncEnabled')
BEGIN
    INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
    VALUES ('GlobalAutoSyncEnabled', 'false',
            N'Bật/tắt toàn bộ auto-sync. Mặc định false — Admin kích hoạt thủ công sau khi xác nhận an toàn.',
            'DAS-03', GETDATE());
    PRINT N'  Đã seed GlobalAutoSyncEnabled = false.';
END

IF NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'SchedulerHostMode')
BEGIN
    INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
    VALUES ('SchedulerHostMode', 'WebApp',
            N'Scheduler chạy trong WebApp (IIS) — không dùng SyncApp deprecated.',
            'DAS-03', GETDATE());
    PRINT N'  Đã seed SchedulerHostMode = WebApp.';
END

-- ── BVTL_DU_AN_FEATURE_FLAG: 7 cờ cho dự án CD45 ──────────────────────────────
DECLARE @cd45Flags TABLE ([FlagCode] VARCHAR(80));
INSERT INTO @cd45Flags VALUES
    ('BAO_CAO_CHI_SO'),
    ('BAO_CAO_BAC_SI'),
    ('BAO_CAO_TU_VAN'),
    ('DATA_QUALITY'),
    ('NHOM_TCV'),
    ('SCHEDULED_REPORT'),
    ('KHO_VAT_PHAM');

INSERT INTO [dbo].[BVTL_DU_AN_FEATURE_FLAG] ([MaDuAn], [FlagCode], [IsEnabled], [UpdatedBy], [UpdatedDate])
SELECT 'CD45', f.[FlagCode], 1, 'DAS-03', GETDATE()
FROM @cd45Flags f
WHERE NOT EXISTS (
    SELECT 1 FROM [dbo].[BVTL_DU_AN_FEATURE_FLAG] ff
    WHERE ff.[MaDuAn] = 'CD45' AND ff.[FlagCode] = f.[FlagCode]
);

PRINT N'§3 Hoàn tất seed dữ liệu.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ===================================================================================
-- §4  BACKFILL IDEMPOTENT (Không mất dữ liệu, chỉ UPDATE/INSERT nếu chưa có)
-- ===================================================================================
PRINT N'§4 Backfill dữ liệu dự án và người dùng...';

-- ── CD45 → DREAMH / Active ───────────────────────────────────────────────────────
PRINT N'  §4.1 Backfill CD45 -> ProjectType=DREAMH, LifecycleStatus=Active...';
UPDATE [dbo].[BVTL_DU_AN]
SET
    [ProjectType]           = 'DREAMH',
    [LifecycleStatus]       = 'Active',
    [IsActive]              = 1,
    [UnitMappingMode]       = 'DAG',
    [DurationMonths]        = 12,
    -- Chỉ điền ngày khi đang NULL — Admin có thể ghi đè sau khi xác nhận ngày chính thức
    [StartDate]             = CASE WHEN [StartDate] IS NULL THEN GETDATE() ELSE [StartDate] END,
    [EndDate]               = CASE WHEN [EndDate] IS NULL THEN DATEADD(MONTH, 12, GETDATE()) ELSE [EndDate] END,
    [UpdatedBy]             = 'DAS-03',
    [UpdatedDate]           = GETDATE()
WHERE [maduan] = 'CD45';

PRINT N'  LUU Y: StartDate/EndDate CD45 da duoc dat tu GETDATE(). Admin nen cap nhat lai ngay hieu luc chinh thuc qua: UPDATE BVTL_DU_AN SET StartDate=<ngay>, EndDate=<ngay> WHERE maduan=''CD45''';

-- ── BVTL, CD43, CH07, VIIV → LEGACY / Archived ───────────────────────────────────
PRINT N'  §4.2 Backfill BVTL/CD43/CH07/VIIV -> ProjectType=LEGACY, Archived...';
UPDATE [dbo].[BVTL_DU_AN]
SET
    [ProjectType]     = 'LEGACY',
    [LifecycleStatus] = 'Archived',
    [IsActive]        = 0,
    [UpdatedBy]       = 'DAS-03',
    [UpdatedDate]     = GETDATE()
WHERE [maduan] IN ('BVTL', 'CD43', 'CH07', 'VIIV');

-- ── BVTL_API: ExportDataAccessGroups=1 cho ReportId='2507' ──────────────────────
PRINT N'  §4.3 Set ExportDataAccessGroups=1 cho API có ReportId=2507...';
IF COL_LENGTH('dbo.BVTL_API', 'ExportDataAccessGroups') IS NOT NULL
    AND COL_LENGTH('dbo.BVTL_API', 'ReportId') IS NOT NULL
BEGIN
    UPDATE [dbo].[BVTL_API]
    SET [ExportDataAccessGroups] = 1
    WHERE [ReportId] = '2507'
      AND ([ExportDataAccessGroups] IS NULL OR [ExportDataAccessGroups] = 0);
    PRINT N'  -> Đã cập nhật ExportDataAccessGroups=1 cho API ReportId=2507.';
END
ELSE
    PRINT N'  Bỏ qua §4.3: Cột ExportDataAccessGroups hoặc ReportId chưa sẵn sàng.';

PRINT N'§4 Hoàn tất backfill dự án.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ===================================================================================
-- §4b  BACKFILL BVTL_QT_NGUOI_DUNG_DU_AN từ CSV MaDuAn (STRING_SPLIT)
-- ===================================================================================
PRINT N'§4b Backfill BVTL_QT_NGUOI_DUNG_DU_AN từ chuỗi CSV MaDuAn...';

-- Chỉ backfill users có GroupID khớp FK BVTL_QT_QUYEN — users không có GroupID hợp lệ bị bỏ qua,
-- tránh vi phạm FK constraint mới thêm. Admin gán quyền thủ công cho các user bị bỏ qua.
INSERT INTO [dbo].[BVTL_QT_NGUOI_DUNG_DU_AN]
    ([NguoiDungId], [MaDuAn], [RoleId], [CityScopeMode], [IsDefault], [IsActive],
     [AssignedBy], [AssignedDate])
SELECT DISTINCT
    u.[ID]                       AS [NguoiDungId],
    LTRIM(RTRIM(s.[value]))      AS [MaDuAn],
    CAST(u.[GroupID] AS VARCHAR(50)) AS [RoleId],
    'Inherit'                    AS [CityScopeMode],
    0                            AS [IsDefault],
    1                            AS [IsActive],
    'DAS-03'                     AS [AssignedBy],
    GETDATE()                    AS [AssignedDate]
FROM [dbo].[BVTL_QT_NGUOI_DUNG] u
CROSS APPLY STRING_SPLIT(u.[MaDuAn], ',') s
INNER JOIN [dbo].[BVTL_DU_AN] da ON da.[maduan] = LTRIM(RTRIM(s.[value]))
-- Chỉ lấy users có GroupID hợp lệ (FK BVTL_QT_QUYEN) — bỏ qua GroupID NULL hoặc không khớp
INNER JOIN [dbo].[BVTL_QT_QUYEN] q ON q.[ID] = u.[GroupID]
WHERE u.[MaDuAn] IS NOT NULL
  AND LTRIM(RTRIM(s.[value])) != ''
  AND NOT EXISTS (
      SELECT 1 FROM [dbo].[BVTL_QT_NGUOI_DUNG_DU_AN] nd
      WHERE nd.[NguoiDungId] = u.[ID]
        AND nd.[MaDuAn] = LTRIM(RTRIM(s.[value]))
  );

PRINT N'  -> Đã backfill BVTL_QT_NGUOI_DUNG_DU_AN từ CSV. Users không có GroupID hợp lệ bị bỏ qua — Admin gán quyền thủ công.';
PRINT N'§4b Hoàn tất backfill BVTL_QT_NGUOI_DUNG_DU_AN.';
GO

IF SUBSTRING(ISNULL(CONTEXT_INFO(), 0x00), 1, 1) = 0xFF BEGIN PRINT N'[DAS-03] PROD guard — batch skipped.'; RETURN; END
-- ===================================================================================
-- §END  TỔNG KẾT
-- ===================================================================================

-- Ghi marker hoàn tất chạy script (run-completion marker). Quyền sở hữu từng bảng được ghi riêng bằng DAS03_Owned_<TenBang> trong §2.
IF OBJECT_ID(N'dbo.BVTL_SYS_SETTING', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [dbo].[BVTL_SYS_SETTING] WHERE [SettingKey] = 'DAS03_Applied')
    BEGIN
        INSERT INTO [dbo].[BVTL_SYS_SETTING] ([SettingKey], [SettingValue], [Description], [UpdatedBy], [UpdatedDate])
        VALUES ('DAS03_Applied', 'true', N'Run-completion marker: script SQL_MultiProject_v2_Schema.sql đã chạy hoàn tất (quyền sở hữu bảng theo dõi qua DAS03_Owned_*).', 'DAS-03', GETDATE());
        PRINT N'  -> Đã ghi DAS03_Applied marker.';
    END
END

PRINT N'';
PRINT N'=================================================================';
PRINT N'=== Script DAS-03 đã chạy thành công trên: ' + DB_NAME();
PRINT N'=== Kiểm tra lại:';
PRINT N'===   1. Admin xác nhận và cập nhật StartDate/EndDate cho CD45.';
PRINT N'===   2. Kiểm tra BVTL_QT_NGUOI_DUNG_DU_AN: users có GroupID không hợp lệ đã bị bỏ qua, Admin gán quyền thủ công nếu cần.';
PRINT N'===   3. Chạy lại script lần 2 để xác nhận idempotent (không có lỗi, không có INSERT/UPDATE dư).';
PRINT N'=================================================================';
GO
