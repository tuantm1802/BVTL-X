# SQL_MultiProject_v2_Schema.sql — Hướng Dẫn Rollback An Toàn

**Task:** DAS-03 | **Ngày:** 2026-12-23 | **Áp dụng cho:** BVTL_REPORTING_DEV (KHÔNG PROD)

## Nguyên tắc tổng quát

- **Phương án ưu tiên (khuyến nghị số 1):** **Restore bản backup DB DEV** đã chụp ngay trước khi chạy migration.
- Rollback thủ công bên dưới **chỉ dùng cho môi trường DEV/test cô lập** khi cần dọn nhanh schema mà không có dữ liệu live.
- Script DAS-03 là **additive** — chỉ thêm cột/bảng, không xóa dữ liệu hiện có.
- Mỗi bảng mới do chính DAS-03 tạo ra sẽ có một marker sở hữu riêng `DAS03_Owned_<TenBang> = 'true'` trong `dbo.BVTL_SYS_SETTING`. Nếu bảng đã tồn tại từ trước khi chạy DAS-03 thì sẽ **không** có marker này và **tuyệt đối không được DROP**.

> **Không có script rollback tự động.** Thực hiện thủ công trên DEV/Test sau khi backup đầy đủ và kiểm tra row count từng bảng.

---

## §4b Rollback: Xóa dữ liệu backfill BVTL_QT_NGUOI_DUNG_DU_AN

```sql
-- Xóa các bản ghi được backfill bởi DAS-03 (AssignedBy = 'DAS-03')
DELETE FROM dbo.BVTL_QT_NGUOI_DUNG_DU_AN WHERE AssignedBy = 'DAS-03';
```

## §4 Rollback: Revert backfill BVTL_DU_AN & BVTL_API

```sql
-- Revert ProjectType/LifecycleStatus về NULL cho dự án legacy
UPDATE dbo.BVTL_DU_AN
SET ProjectType = NULL, LifecycleStatus = NULL, UnitMappingMode = NULL,
    DurationMonths = NULL, UpdatedBy = NULL, UpdatedDate = NULL
WHERE maduan IN ('CD45','BVTL','CD43','CH07','VIIV') AND UpdatedBy = 'DAS-03';

-- Revert ExportDataAccessGroups
UPDATE dbo.BVTL_API SET ExportDataAccessGroups = 0 WHERE ReportId = '2507';
```

## §3a Rollback: Xóa seed data (GIỮ NGUYÊN ownership markers)

```sql
DELETE FROM dbo.BVTL_DU_AN_FEATURE_FLAG WHERE UpdatedBy = 'DAS-03';

-- Chỉ xóa seed setting nghiệp vụ, KHÔNG xóa DAS03_Owned_% và DAS03_Applied để §2 còn kiểm tra quyền sở hữu
DELETE FROM dbo.BVTL_SYS_SETTING
WHERE UpdatedBy = 'DAS-03'
  AND SettingKey NOT LIKE 'DAS03_Owned_%'
  AND SettingKey <> 'DAS03_Applied';
```

## §2 Rollback: Xóa 11 bảng con/tính năng (chỉ bảng có marker `DAS03_Owned_<TenBang>`)

> **Bắt buộc kiểm tra ownership marker và dữ liệu thực tế trước khi chạy:**
>
> ```sql
> -- Xem danh sách bảng thực sự do DAS-03 tạo mới
> SELECT SettingKey, SettingValue, UpdatedDate
> FROM dbo.BVTL_SYS_SETTING
> WHERE SettingKey LIKE 'DAS03_Owned_%'
> ORDER BY SettingKey;
> ```
> Ngoài ra, kiểm tra `SELECT COUNT(*)` trên từng bảng trước khi DROP để chắc chắn không xóa dữ liệu live/test quan trọng.

```sql
-- Xóa theo thứ tự FK (bảng có FK trước) — mỗi DROP TABLE đều được guard bằng marker sở hữu riêng
IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_BVTL_DU_AN_FEATURE_FLAG' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.BVTL_DU_AN_FEATURE_FLAG','U') IS NOT NULL
    DROP TABLE dbo.BVTL_DU_AN_FEATURE_FLAG;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_BVTL_DU_AN_GIA_HAN_LOG' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.BVTL_DU_AN_GIA_HAN_LOG','U') IS NOT NULL
    DROP TABLE dbo.BVTL_DU_AN_GIA_HAN_LOG;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_BVTL_DU_AN_NOTIFY_CFG' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.BVTL_DU_AN_NOTIFY_CFG','U') IS NOT NULL
    DROP TABLE dbo.BVTL_DU_AN_NOTIFY_CFG;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_BVTL_DU_AN_SNAPSHOT' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.BVTL_DU_AN_SNAPSHOT','U') IS NOT NULL
    DROP TABLE dbo.BVTL_DU_AN_SNAPSHOT;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_BVTL_QT_NGUOI_DUNG_DU_AN' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.BVTL_QT_NGUOI_DUNG_DU_AN','U') IS NOT NULL
    DROP TABLE dbo.BVTL_QT_NGUOI_DUNG_DU_AN;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_BVTL_API_SYNC_LOG' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.BVTL_API_SYNC_LOG','U') IS NOT NULL
    DROP TABLE dbo.BVTL_API_SYNC_LOG;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_BVTL_API_FIELD_MAPPING' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.BVTL_API_FIELD_MAPPING','U') IS NOT NULL
    DROP TABLE dbo.BVTL_API_FIELD_MAPPING;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_REDCAP_RAW_RECORD' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.REDCAP_RAW_RECORD','U') IS NOT NULL
    DROP TABLE dbo.REDCAP_RAW_RECORD;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_REDCAP_DATA_DICTIONARY' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.REDCAP_DATA_DICTIONARY','U') IS NOT NULL
    DROP TABLE dbo.REDCAP_DATA_DICTIONARY;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_REDCAP_INDICATOR_DEF' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.REDCAP_INDICATOR_DEF','U') IS NOT NULL
    DROP TABLE dbo.REDCAP_INDICATOR_DEF;

IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_BVTL_AUDIT_LOG' AND SettingValue = 'true')
   AND OBJECT_ID('dbo.BVTL_AUDIT_LOG','U') IS NOT NULL
    DROP TABLE dbo.BVTL_AUDIT_LOG;
```

## §3b Rollback: Dọn markers & bảng `BVTL_SYS_SETTING` (THỰC HIỆN SAU CÙNG)

```sql
-- Chỉ DROP BVTL_SYS_SETTING khi:
--   1) chính DAS-03 tạo mới bảng này (có DAS03_Owned_BVTL_SYS_SETTING = 'true'), VÀ
--   2) không có setting nào của người dùng/tính năng khác ngoài DAS-03
IF EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE SettingKey = 'DAS03_Owned_BVTL_SYS_SETTING' AND SettingValue = 'true')
   AND NOT EXISTS (SELECT 1 FROM dbo.BVTL_SYS_SETTING WHERE ISNULL(UpdatedBy, '') <> 'DAS-03')
   AND OBJECT_ID('dbo.BVTL_SYS_SETTING','U') IS NOT NULL
BEGIN
    DROP TABLE dbo.BVTL_SYS_SETTING;
END
ELSE
BEGIN
    DELETE FROM dbo.BVTL_SYS_SETTING
    WHERE UpdatedBy = 'DAS-03'
      AND (SettingKey LIKE 'DAS03_Owned_%' OR SettingKey = 'DAS03_Applied');
END
```

## §1 Rollback: Revert cột thêm vào BVTL_DU_AN

```sql
-- Chú ý: chỉ DROP COLUMN nếu chưa có dữ liệu quan trọng trong cột đó
-- Danh sách cột thêm bởi DAS-03 (trừ IsActive đã có từ SQL_CD45_Project_Active_Upgrade.sql):
ALTER TABLE dbo.BVTL_DU_AN DROP CONSTRAINT IF EXISTS DF_BVTL_DU_AN_GracePeriodDays;
ALTER TABLE dbo.BVTL_DU_AN DROP CONSTRAINT IF EXISTS DF_BVTL_DU_AN_AutoPauseSyncOnExpire;
ALTER TABLE dbo.BVTL_DU_AN DROP CONSTRAINT IF EXISTS DF_BVTL_DU_AN_ReadOnlyOnExpire;
ALTER TABLE dbo.BVTL_DU_AN DROP CONSTRAINT IF EXISTS DF_BVTL_DU_AN_MaskPiiAfterExpiry;
ALTER TABLE dbo.BVTL_DU_AN DROP COLUMN IF EXISTS ProjectType, EndDate, StartDate,
    DurationMonths, GracePeriodDays, LifecycleStatus, AutoPauseSyncOnExpire,
    ReadOnlyOnExpire, ArchiveAccessUntil, MaskPiiAfterExpiry, UnitMappingMode,
    UnitMappingField, ThemeColor, LogoUrl, OwnerUserId, Description,
    CreatedBy, CreatedDate, UpdatedBy, UpdatedDate, ArchivedAt;
```

## §1 Rollback: Revert cột thêm vào BVTL_API

```sql
ALTER TABLE dbo.BVTL_API DROP CONSTRAINT IF EXISTS DF_BVTL_API_ExportDataAccessGroups;
ALTER TABLE dbo.BVTL_API DROP CONSTRAINT IF EXISTS DF_BVTL_API_TimeoutSeconds;
ALTER TABLE dbo.BVTL_API DROP CONSTRAINT IF EXISTS DF_BVTL_API_MaxRetries;
ALTER TABLE dbo.BVTL_API DROP CONSTRAINT IF EXISTS DF_BVTL_API_IsTokenEncrypted;
ALTER TABLE dbo.BVTL_API DROP COLUMN IF EXISTS BaseServerUrl, FormNames, FilterLogic,
    ExportDataAccessGroups, TimeoutSeconds, MaxRetries, IsTokenEncrypted,
    TokenKeyVersion, TokenLastUpdatedAt, TokenMaskedPreview, LastSyncStatus, LastRecordCount;
```

## §1a Rollback: Narrow VARCHAR (cần cẩn thận — chỉ nếu chưa có dữ liệu dài)

```sql
-- CHỈ làm nếu TokenApi chưa chứa enc:v1:... (DAS-02 chưa chạy)
-- ALTER TABLE dbo.BVTL_API ALTER COLUMN TokenApi VARCHAR(100) NOT NULL;

-- CHỈ làm nếu Password chưa chứa hash PBKDF2 dài
-- ALTER TABLE dbo.BVTL_QT_NGUOI_DUNG ALTER COLUMN Password VARCHAR(32) NULL;

-- CHỈ làm nếu MaDuAn chưa chứa CSV dài
-- ALTER TABLE dbo.BVTL_QT_NGUOI_DUNG ALTER COLUMN MaDuAn VARCHAR(50) NULL;
```

---

## Các bước kiểm tra trước khi rollback

1. **Ưu tiên số 1:** Backup toàn bộ DB DEV trước migration và restore lại khi cần rollback.
2. Nếu rollback thủ công: kiểm tra `DAS03_Owned_%` và row count từng bảng mới (`SELECT COUNT(*) ...`).
3. Chạy rollback đúng thứ tự: **§4b → §4 → §3a → §2 → §3b → §1**.
4. Sau rollback, chạy lại `msbuild WebApp.sln` và `vstest.console.exe` để đảm bảo không hồi quy.
