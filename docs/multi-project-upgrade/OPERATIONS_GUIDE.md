# Chỉ Dẫn Vận Hành Hệ Thống Báo Cáo DAS (`BVTL-X` v2 — Đa Dự Án)

> **Phiên bản tài liệu:** `v2.0` (sau hoàn tất Waves 0–5: `DAS-00` → `DAS-15` trên `origin/staging` @ `c3dfb11`)
> **Phạm vi áp dụng:** Quản trị viên hệ thống (Admin), Kỹ sư hạ tầng/DevOps (IIS, SQL Server, FTP) và Người dùng nghiệp vụ vận hành hệ thống DAS (`BVTL-X`).
> **Tài liệu liên quan:** [DISPATCH_BOARD.md](./DISPATCH_BOARD.md) · [UAT_AND_GO_LIVE_CHECKLIST.md](./UAT_AND_GO_LIVE_CHECKLIST.md) · [SQL_MultiProject_v2_Rollback_Notes.md](../../SQL_MultiProject_v2_Rollback_Notes.md) · [DEPRECATION_NOTICE.md](../../SyncApp/DEPRECATION_NOTICE.md)

---

## 1. Tổng Quan Quy Trình Mới (Trước & Sau Nâng Cấp)

### 1.1 Những thay đổi cốt lõi trong vận hành

| Hạng mục | Trước nâng cấp (`v1.9.1`) | Sau nâng cấp (`v2.0` — Đa Dự Án) |
|---|---|---|
| **Phạm vi dự án** | Hardcode `"CD45"` ở nhiều lớp xử lý; muốn thêm dự án mới phải tạo bảng SQL và viết code mới. | **3 loại dự án (`ProjectType`):** giữ nguyên 100% `DREAMH` (`CD45_*`), thêm **`GENERIC_REDCAP`** (Hybrid 3 tầng không cần tạo bảng riêng), lưu trữ `LEGACY` (`BVTL`, `CD43`, `CH07`, `VIIV`). |
| **Tiến trình đồng bộ (Scheduler)** | Tồn tại song song `SyncApp` và `WebApp` → rủi ro chạy trùng. | **Duy nhất `WebApp` (IIS)** làm chủ scheduler kèm khóa phân tán `sp_getapplock` theo `Api_Code`. **`SyncApp` bị đóng băng (deprecated & fail-closed)**. Cờ DB `GlobalAutoSyncEnabled` mặc định **`false`**. |
| **Vòng đời & Hết hạn** | Không có thời hạn dự án, không có cảnh báo hết hạn. | Chu kỳ **6 / 12 / 24 tháng** + `GracePeriodDays = 30` + Watchdog 07:00 hằng ngày (nhắc `T-60/30/14/7/1`). Hết hạn chạy **Mode A**: chỉ đọc / tải gói khóa sổ ZIP, chặn cứng ghi & đồng bộ. |
| **Phân quyền & Cô lập** | Chuỗi CSV `BVTL_QT_NGUOI_DUNG.MaDuAn` dễ lỗi khớp tiền tố, kiểm tra admin fail-open. | Bảng chuẩn **`BVTL_QT_NGUOI_DUNG_DU_AN`** (đồng bộ 2 chiều với CSV), kiểm tra fail-closed (`403`), exact-match (`CD4` ≠ `CD45`), phân quyền theo `RoleId` + `CityScopeMode` (`Inherit`/`Custom`/`All`) + `ValidFrom`/`ValidTo`. |
| **Bảo mật bí mật & API** | `TokenApi` lưu rõ; Telegram token & FTP password hardcode; mật khẩu cũ ngắn. | Mã hóa `TokenApi` dạng `enc:v1:...` (AES-256-CBC + HMAC-SHA256) qua `SecretMasterKeyBase64`, redact tự động mọi log, mật khẩu **PBKDF2-v2**, tách toàn bộ secret ra ngoài Git. |
| **Khai thác & Bàn giao** | Chỉ có bộ báo cáo cố định của `CD45`. | Thêm **`/GenericExplorer`** (khai thác động theo Data Dictionary + xuất Excel ≤5.000 dòng) và **Frozen Snapshot ZIP** kèm `manifest.json` (SHA-256), tùy chọn che PII và **Audit Trail Viewer**. |

### 1.2 Sơ đồ tổng thể vòng đời & luồng vận hành

```mermaid
flowchart LR
    A["1. Khởi tạo Dự án\n(Wizard 4 bước)"] --> B["2. Cấu hình API & Meta\n(Test + Data Dictionary)"]
    B --> C["3. Phân quyền User\n(Ma trận / Excel)"]
    C --> D["4. Vận hành & Đồng bộ\n(WebApp IIS + sp_getapplock)"]
    D --> E["5. Khai thác Dữ liệu\n(CD45 Reports / Generic Explorer)"]
    D --> F["6. Watchdog 07:00\n(T-60/30/14/7/1 + Grace)"]
    F -->|Cần tiếp tục| G["Gia hạn +6/12/24th\n(Về Active)"]
    G --> D
    F -->|Hết hạn + Ân hạn| H["7. Mode A: Chỉ đọc\n+ Xếp hàng Snapshot"]
    H --> I["8. Khóa sổ & Bàn giao\n(Frozen Snapshot ZIP + SHA-256)"]
```

### 1.3 Phân vai trách nhiệm (RACI tóm tắt)

| Vai trò | Phạm vi thao tác chính | Đường dẫn / Công cụ chính |
|---|---|---|
| **Hạ tầng / DevOps** | Backup DB, chạy migration SQL, cấu hình `appSettings.config`, IIS AppPool `AlwaysRunning`, ngừng `SyncApp`, deploy FTP, quản lý biến môi trường `BVTL_FTP_PASS`. | SSMS, IIS Manager, `deploy-ftp.ps1`, `C:\log\` |
| **Quản trị Hệ thống (Admin)** | Quản trị Portfolio dự án, tạo dự án mới (Wizard), quản lý API REDCap & Schema Drift, bật/tắt `GlobalAutoSyncEnabled`, phân quyền User × Dự án, gia hạn/tạm dừng/lưu trữ, tạo/xử lý Frozen Snapshot ZIP, kiểm tra Audit Trail. | `/ControlProject/Index` (5 tab), `/SyncData/Index`, `/DataQuality/Index` |
| **Người dùng Nghiệp vụ** | Chọn dự án làm việc qua Switcher, theo dõi độ mới dữ liệu & thông báo, xem/xuất báo cáo `CD45` hoặc khai thác dữ liệu tại Generic Explorer, tải gói báo cáo khóa sổ khi dự án ở Mode A. | Header Switcher, `/GenericExplorer/Index`, menu báo cáo `CD45`, `/ScheduledReport/Index` |

---

## 2. Quy Trình 1 — Chuẩn Bị Hạ Tầng, Bảo Mật & Go-Live (Dev → Prod)

> [!CAUTION]
> Tuyệt đối **không** commit `appSettings.config`, `connectionStrings.config`, `SecretMasterKeyBase64`, `TelegramBotToken` hoặc mật khẩu FTP vào Git. Luôn dùng **khóa `SecretMasterKeyBase64` riêng biệt** giữa môi trường Dev và Prod.

### 2.1 Cấu hình Bí mật & `appSettings.config` trên máy chủ IIS

Trên từng máy chủ (`Dev` port `8090` và `Prod` `das.scdi.org.vn`), cập nhật tệp `appSettings.config` nằm cạnh `Web.config` (đã được trỏ qua `<appSettings file="appSettings.config">`):

```xml
<appSettings>
  <add key="SecretMasterKeyBase64" value="<BASE64_32_BYTES_RIENG_CHO_MOI_TRUONG>" />
  <add key="TelegramBotToken" value="<NEW_TELEGRAM_BOT_TOKEN_TU_BOTFATHER>" />
  <add key="TelegramDefaultChatIds" value="<CHAT_ID_1>,<CHAT_ID_2>" />
</appSettings>
```

1. **Sinh khóa `SecretMasterKeyBase64` (32 bytes = 44 ký tự Base64)** bằng PowerShell:
   ```powershell
   $bytes = New-Object byte[] 32
   $rng = [System.Security.Cryptography.RNGCryptoServiceProvider]::Create()
   $rng.GetBytes($bytes)
   [Convert]::ToBase64String($bytes)
   ```
   - **Cất giữ khóa an toàn** trong kho mật khẩu nội bộ của đơn vị (Password Manager/Vault). Nếu mất khóa này, toàn bộ `TokenApi` đã mã hóa (`enc:v1:...`) trong `BVTL_API` sẽ không thể giải mã và phải nhập lại toàn bộ token REDCap.
2. **Rotate Telegram Bot Token:** vào `@BotFather` → `/mybots` → chọn bot DAS → **API Token** → **Revoke current token** → dán token mới vào `TelegramBotToken`.
3. **Rotate mật khẩu FTP (`Publisher`):** đổi mật khẩu tài khoản FTP trên máy chủ `103.77.167.206`, sau đó nạp vào biến môi trường cục bộ trên máy dùng để deploy (không truyền trực tiếp vào mã nguồn):
   ```powershell
   [Environment]::SetEnvironmentVariable("BVTL_FTP_PASS", "<MAT_KHAU_FTP_MOI>", "User")
   ```
   Kiểm tra kết nối:
   ```powershell
   .\deploy-ftp.ps1 -Mode Status
   ```

### 2.2 Chạy Migration CSDL (`SQL_MultiProject_v2_Schema.sql`)

> [!WARNING]
> Script [SQL_MultiProject_v2_Schema.sql](../../SQL_MultiProject_v2_Schema.sql) có cơ chế `CONTEXT_INFO` chặn chạy nếu `DB_NAME() LIKE N'%PROD%'`. Tên DB Production thực tế là `BVTL_REPORTING` (không chứa chữ `PROD`), do đó **bắt buộc kiểm tra kỹ kết nối SSMS và Backup Full trước khi chạy**. Không sử dụng EF `Update-Database`.

1. **Sao lưu toàn bộ CSDL** (Full Backup `.bak`) trước khi chạy migration.
2. Xác nhận tệp `SQL_MultiProject_v2_Schema.sql` giữ nguyên **UTF-8 with BOM (`EF BB BF`)** và không bị lỗi tiếng Việt.
3. Mở SSMS → kết nối đúng CSDL đích → mở script → nhấn `F5` chạy **lần 1**.
4. Chạy xác minh sau migration:
   ```sql
   -- 1. Kiểm tra số lượng bản ghi không bị mất
   SELECT 'BVTL_DU_AN' AS Tbl, COUNT(*) AS Cnt FROM dbo.BVTL_DU_AN
   UNION ALL SELECT 'BVTL_API', COUNT(*) FROM dbo.BVTL_API
   UNION ALL SELECT 'BVTL_QT_NGUOI_DUNG', COUNT(*) FROM dbo.BVTL_QT_NGUOI_DUNG
   UNION ALL SELECT 'BVTL_QT_NGUOI_DUNG_DU_AN', COUNT(*) FROM dbo.BVTL_QT_NGUOI_DUNG_DU_AN;

   -- 2. Kiểm tra độ rộng cột bảo mật & cờ hệ thống mặc định
   SELECT t.name AS TableName, c.name AS ColName, c.max_length
   FROM sys.columns c JOIN sys.tables t ON c.object_id = t.object_id
   WHERE (t.name = 'BVTL_API' AND c.name = 'TokenApi')
      OR (t.name = 'BVTL_QT_NGUOI_DUNG' AND c.name IN ('Password', 'MaDuAn'));

   SELECT SettingKey, SettingValue FROM dbo.BVTL_SYS_SETTING
   WHERE SettingKey IN ('GlobalAutoSyncEnabled', 'SchedulerHostMode');
   ```
   **Kỳ vọng bắt buộc:** `TokenApi >= 512`, `Password >= 256`, `MaDuAn >= 250`, `GlobalAutoSyncEnabled = 'false'`, `SchedulerHostMode = 'WebApp'`, dữ liệu các bảng `CD45_*` giữ nguyên 100%.
5. Trên môi trường **DEV**: chạy lại `F5` **lần 2** để xác nhận idempotency (0 lỗi trùng cột/bảng, không nhân đôi dữ liệu).
6. **Kiểm tra ngày hết hạn của `CD45` sau backfill:** script tự đặt mặc định +12 tháng tính từ ngày backfill cho `CD45` — Admin cần kiểm tra và điều chỉnh lại ngày kết thúc đúng hợp đồng thực tế tại `/ControlProject/Index#portfolio`.

### 2.3 Cấu hình IIS Single-Scheduler & Ngừng `SyncApp`

1. **Dừng hoàn toàn `SyncApp` (`SyncBVTL.Push`):**
   - Stop Site / AppPool của `SyncApp` trên IIS và tắt mọi Task Scheduler Windows gọi `SyncApp` (nếu có).
   - Không bật `SyncApp.SchedulerEnabled = true` trong `SyncApp/appSettings.config`.
2. **Cấu hình IIS cho `WebApp` (bắt buộc để Watchdog 07:00 & PeriodicReport chạy ổn định):**
   - Application Pool → Advanced Settings:
     - **`Start Mode`** = **`AlwaysRunning`**
     - **`Idle Time-out (minutes)`** = **`0`**
   - Website → Advanced Settings:
     - **`Preload Enabled`** = **`True`**
   - Cấp quyền **Modify/Write** cho tài khoản AppPool Identity vào các thư mục:
     - `<WebRoot>\App_Data\ProjectArchives` (chứa Frozen Snapshot `.zip`)
     - `<WebRoot>\App_Data\ExportedReports` (chứa báo cáo định kỳ)
     - `C:\log\` (chứa nhật ký `log4net`)
3. **Triển khai mã nguồn bằng `deploy-ftp.ps1`:**
   - Deploy lên **Dev** trước:
     ```powershell
     .\deploy-ftp.ps1 -Mode Full -Environment Dev
     ```
   - Khi có file `.dll` thay đổi, script tự upload `app_offline.htm` để giải phóng lock, đẩy file và tự gỡ `app_offline.htm`, sau đó chạy healthcheck HTTP 200 tới `/Login/Index`.
   - Mặc định script **bỏ qua** `appSettings.config`, `connectionStrings.config`, `Web.config` ở thư mục gốc để tránh ghi đè cấu hình server (chỉ upload khi chủ động truyền `-IncludeConfig`).
   - Hoàn tất toàn bộ [UAT_AND_GO_LIVE_CHECKLIST.md](./UAT_AND_GO_LIVE_CHECKLIST.md) trên Dev rồi mới merge `staging` → `main` và deploy **Prod**.

---

## 3. Quy Trình 2 — Onboarding Dự Án Mới (Wizard 4 Bước)

> **Ai thực hiện:** Quản trị viên (`Admin`) · **Đường dẫn:** `/ControlProject/Index#wizard`

1. **Bước 1 — Thông tin cơ bản:**
   - **Mã dự án (`MaDuAn`):** 2–50 ký tự, chỉ gồm chữ cái, số, `_`, `-` (hệ thống tự chuẩn hóa chữ in hoa, ví dụ `DEMO_P2`, `HIV_2026`).
   - **Tên dự án (`TenDuAn`):** tên đầy đủ hiển thị trên Switcher và biên bản bàn giao.
   - **Loại dự án (`ProjectType`):**
     - Chọn **`GENERIC_REDCAP`** cho mọi dự án REDCap mới có cấu trúc form riêng (lưu vào `REDCAP_RAW_RECORD`, khai thác ngay qua `/GenericExplorer`).
     - Chọn **`DREAMH`** chỉ khi dự án dùng chung toàn bộ schema bảng `CD45_*`.
     - Chọn **`LEGACY`** cho dự án cũ chỉ cần giữ lịch sử.
   - **Chế độ phân đơn vị (`UnitMappingMode`):**
     - `DAG`: lấy mã đơn vị từ `redcap_data_access_group` của REDCap *(yêu cầu bật `Export DAG` khi khai báo API)*.
     - `FieldName`: chỉ định tên trường JSON trong ô **Tên trường** (`UnitMappingField`, ví dụ `site_code`, `ma_tinh`).
     - `None`: dữ liệu dùng chung toàn dự án (`ALL`).
   - **Màu nhận diện (`ThemeColor`):** chọn màu phân biệt trực quan với `CD45` trên thanh Switcher.
2. **Bước 2 — Vòng đời & Chính sách hết hạn:**
   - Chọn **Ngày bắt đầu**, **Thời hạn dự án** (`6` / `12` / `24` tháng), **Số ngày ân hạn** (`GracePeriodDays`, mặc định `30`).
   - Giữ bật **`Mode A: Cho phép xem chỉ đọc khi hết hạn`** (`ReadOnlyOnExpire = true`) và **`Tự dừng đồng bộ khi hết hạn`** (`AutoPauseSyncOnExpire = true`).
   - Cân nhắc **`Che thông tin cá nhân sau khi hết hạn`** (`MaskPiiAfterExpiry`, mặc định `false`): bật nếu quy định bảo mật của dự án yêu cầu ẩn thông tin định danh cá nhân khi hết hạn/bàn giao.
3. **Bước 3 — API REDCap đầu tiên (tùy chọn, có thể thêm sau ở Tab 3):**
   - Nhập `Api_Code` (2–50 ký tự `A-Z0-9_.-`), `HrefApi` (`https://.../api/`), `API Token`, `FormNames` (CSV nếu chỉ kéo form chọn lọc), `Timeout` (5–600 giây).
   - Bấm **`Test Connection`** để xác nhận kết nối HTTP 200 tới máy chủ REDCap trước khi lưu.
4. **Bước 4 — Xác nhận & Hoàn tất hậu kỳ:**
   - Bấm **`Khởi tạo Dự án`**. Với loại `GENERIC_REDCAP`, hệ thống tự bật sẵn cờ `DATA_QUALITY`.
   - Thực hiện tiếp **4 việc sau khởi tạo**:
     1. Tại Tab **Portfolio** → bấm **`Cờ`** bật/tắt Feature Flags phù hợp (`BAO_CAO_CHI_SO`, `BAO_CAO_BAC_SI`, `BAO_CAO_TU_VAN`, `DATA_QUALITY`, `NHOM_TCV`, `SCHEDULED_REPORT`, `KHO_VAT_PHAM`).
     2. Tại Tab **API Registry** → bấm **`Drift/Meta`** kéo Data Dictionary phiên bản đầu tiên (`DictVersion = 1`).
     3. *(Tùy chọn)* Cấu hình nhóm Telegram nhận cảnh báo riêng của dự án trong bảng `BVTL_DU_AN_NOTIFY_CFG` (xem mục 4.4).
     4. Chạy đồng bộ thủ công lần đầu tại `/SyncData/Index`, kiểm tra dữ liệu xuất hiện ở `/GenericExplorer/Index`, sau đó cấp quyền người dùng theo **Quy trình 3**.

---

## 4. Quy Trình 3 — Quản Trị Phân Quyền Người Dùng × Dự Án (RBAC v2)

> **Ai thực hiện:** Quản trị viên (`Admin`) · **Đường dẫn:** `/ControlProject/Index#matrix`

### 4.1 Nguyên tắc phân quyền đa dự án
- Nguồn dữ liệu chính là bảng **`BVTL_QT_NGUOI_DUNG_DU_AN`** (mỗi cập nhật tự đồng bộ ngược 2 chiều sang cột CSV `BVTL_QT_NGUOI_DUNG.MaDuAn` để tương thích module cũ).
- Quyền truy cập được đối chiếu **khớp chính xác mã dự án** (`exact-match`, ví dụ user chỉ có `CD4` không thể mở `CD45`) và luôn **fail-closed** (mọi truy cập trái phép trả HTTP `403`).
- Phạm vi tỉnh/đơn vị theo từng dự án (`CityScopeMode`):
  - **`Inherit`:** kế thừa danh sách tỉnh (`CityCodes`) gắn trên hồ sơ tài khoản.
  - **`Custom`:** chỉ áp dụng các mã tỉnh khai báo riêng trong `CustomCityCodes` (CSV, ví dụ `HNO,HCM`) cho đúng dự án đó.
  - **`All`:** được xem toàn bộ các tỉnh/đơn vị trong dự án đó.

### 4.2 Gán / sửa / thu hồi từng tài khoản trên UI
1. Mở `/ControlProject/Index#matrix`, lọc theo dự án cần thao tác (hoặc xem tất cả).
2. Bấm **`Gán quyền`** (hoặc **`Sửa`** trên dòng có sẵn):
   - Chọn **Người dùng**, **Dự án**, **Vai trò (`RoleId`)**, **`CityScopeMode`** (và `CustomCityCodes` nếu chọn `Custom`).
   - *(Tùy chọn)* Đặt hiệu lực cá nhân **`ValidFrom` → `ValidTo`** (ví dụ cộng tác viên ngắn hạn).
   - Tick **`Dự án mặc định`** nếu muốn hệ thống tự chọn dự án này khi user đăng nhập.
3. Bấm **`Thu hồi`** khi nhân sự rời dự án → quyền truy cập bị chặn ngay ở lần yêu cầu tiếp theo.

### 4.3 Gán quyền hàng loạt bằng Excel (Export / Import)
1. Bấm **`Xuất Excel`** để tải mẫu chuẩn (`MaTran_PhanQuyen_<Scope>_<Timestamp>.xlsx`) gồm đúng **11 cột** theo thứ tự cố định:

| Cột | Tên cột | Bắt buộc | Quy tắc định dạng |
|---|---|---|---|
| 1 | `MaDuAn` | Có | Mã dự án tồn tại trong `BVTL_DU_AN` (VD: `CD45`, `DEMO_P2`) |
| 2 | `NguoiDungId` | Có | ID số nguyên dương của người dùng |
| 3 | `UserName` | Tham khảo | Chỉ để đối chiếu khi soạn file |
| 4 | `FullName` | Tham khảo | Chỉ để đối chiếu khi soạn file |
| 5 | `RoleId` | Có | Mã nhóm quyền trong `BVTL_QT_QUYEN` |
| 6 | `CityScopeMode` | Không | `Inherit` (mặc định nếu trống), `Custom`, hoặc `All` |
| 7 | `CustomCityCodes` | Khi `Custom` | Chuỗi CSV mã tỉnh (VD: `HNO,HCM`) |
| 8 | `ValidFrom` | Không | Ngày `yyyy-MM-dd` (để trống = hiệu lực ngay) |
| 9 | `ValidTo` | Không | Ngày `yyyy-MM-dd` (để trống = theo hạn dự án) |
| 10 | `IsDefault` | Không | `true`/`false` (hoặc `1`/`0`, mặc định `false`) |
| 11 | `IsActive` | Không | `true`/`false` (hoặc `1`/`0`, mặc định `true`) |

2. Chỉnh sửa / thêm dòng mới (giữ nguyên dòng tiêu đề 1) → bấm **`Import Excel`** chọn file `.xlsx`.
3. Kiểm tra thông báo kết quả (`Đã nhập X dòng (lỗi: Y)`) — các dòng hợp lệ sẽ được upsert, các dòng lỗi được liệt kê kèm số dòng để sửa lại.

---

## 5. Quy Trình 4 — Vận Hành Đồng Bộ REDCap, Data Dictionary & Schema Drift

> **Ai thực hiện:** Quản trị viên (`Admin`) · **Đường dẫn:** `/ControlProject/Index#api` và `/SyncData/Index`

### 5.1 Quản trị công tắc tổng `GlobalAutoSyncEnabled` & 3 cổng bảo vệ
- Sau nâng cấp, **`GlobalAutoSyncEnabled` mặc định là `false` (ĐANG TẮT)**.
- **Trạng thái khi TẮT:**
  - Các job đồng bộ REDCap (`AutoSyncGroup`) **không tự chạy**.
  - **`PeriodicReportExportJob`** (xuất báo cáo định kỳ ngày 5 lúc 08:00) và **`ProjectLifecycleWatchdogJob`** (quét vòng đời 07:00 hằng ngày) **vẫn chạy bình thường** trong `ReportingGroup`.
  - Admin **vẫn có thể chạy đồng bộ thủ công** (`SyncDataFromApi` / `TriggerJobNow`) cho từng API cụ thể.
- **Bật/Tắt Auto-Sync toàn hệ thống:** tại `/ControlProject/Index#api` (thanh trên cùng `Global Auto-Sync Scheduler`) hoặc `/SyncData/Index` → bấm **`Bật Auto-Sync`** / **`Tắt Auto-Sync`**. Trạng thái được lưu vào `BVTL_SYS_SETTING` nên **không bị mất khi IIS recycle**.
- **3 cổng kiểm soát trước khi gọi REDCap (`BeginSyncRun`):**
  1. **Cổng 1 — Cờ toàn cục:** chặn Auto-Sync nếu `GlobalAutoSyncEnabled = false` (`SKIPPED_GLOBAL_OFF`).
  2. **Cổng 2 — Hiệu lực dự án:** chặn nếu dự án không được phép sync (`Expired`, `Archived`, `Suspended`, hoặc `GracePeriod` khi `AutoPauseSyncOnExpire = true`) (`SKIPPED_PROJECT_INVALID`).
  3. **Cổng 3 — Khóa phân tán SQL (`sp_getapplock`):** khóa theo tên tài nguyên `DAS_SYNC_<ApiCode>` (timeout `0`); nếu tiến trình khác đang đồng bộ cùng API sẽ bỏ qua an toàn (`SKIPPED_LOCKED`).

### 5.2 Quy trình xử lý API REDCap & Rotate Token
- **Thêm / Sửa API:** tại `/ControlProject/Index#api` → bấm **`Thêm API REDCap`** hoặc **`Sửa`**.
  - Khi sửa thông tin khác (URL, `FormNames`, `FilterLogic`, `Export DAG`, `Timeout`), **để trống ô Token REDCap** để giữ nguyên token mã hóa cũ.
  - Khi cần **Rotate Token REDCap**: nhập token mới vào ô Token REDCap → lưu → hệ thống tự mã hóa lại `enc:v1:...` và cập nhật `TokenLastUpdatedAt`, `TokenMaskedPreview` (`••••xxxx`).
  - Luôn bấm **`Test`** sau khi thêm hoặc đổi token để xác nhận kết nối.
- **Vô hiệu hóa API không còn dùng:** đặt `IsActive = false` (không xóa cứng dòng cũ để bảo toàn lịch sử `BVTL_API_SYNC_LOG` và `REDCAP_RAW_RECORD`).

### 5.3 Đồng bộ Data Dictionary & phát hiện Schema Drift
Thực hiện **ngay sau khi thêm API mới** và **mỗi khi nhóm nghiên cứu chỉnh sửa biểu mẫu trên REDCap**:
1. Tại `/ControlProject/Index#api` → bấm **`Drift/Meta`** trên dòng API tương ứng.
2. Hệ thống gọi REDCap `content=metadata`, lưu phiên bản `DictVersion` kế tiếp vào `REDCAP_DATA_DICTIONARY`, so sánh với phiên bản liền trước và báo cáo:
   - `ADDED` (trường mới thêm)
   - `REMOVED` (trường bị xóa)
   - `MODIFIED` (đổi form, kiểu dữ liệu, validation, bắt buộc hoặc tập lựa chọn)
3. Bấm **`Dictionary`** để rà soát danh sách trường hiện hành.
4. Khi đồng bộ dữ liệu cho dự án `GENERIC_REDCAP`:
   - `GenericRedcapSyncHandler` tự tính `PayloadHash` (SHA-256) để chỉ cập nhật bản ghi thực sự thay đổi (`Inserted` / `Updated` / `Skipped`).
   - Nếu `FilterLogic` để trống (đồng bộ toàn tập), bản ghi bị xóa khỏi REDCap sẽ được đánh dấu mềm `IsDeletedInSource = 1` (và tự khôi phục nếu xuất hiện lại).
   - Hệ thống tự chạy **Generic Metadata DQ** đối chiếu `REDCAP_DATA_DICTIONARY` và ghi cảnh báo vào log.

### 5.4 Định tuyến thông báo Telegram theo từng dự án
- Hệ thống ưu tiên đọc cấu hình trong bảng **`BVTL_DU_AN_NOTIFY_CFG`** (`MaDuAn`, `Channel = 'Telegram'`, `TargetRef` = danh sách Chat ID ngăn cách bằng `,` hoặc `;`, `IsEnabled = 1`, `CooldownMinutes`).
- Nếu dự án chưa khai báo dòng riêng trong `BVTL_DU_AN_NOTIFY_CFG`, hệ thống tự fallback sang **`TelegramDefaultChatIds`** trong `appSettings.config`.
- Nếu tất cả cấu hình active của dự án đang nằm trong khoảng `CooldownMinutes` kể từ `LastSentAt`, tin nhắn sẽ được nén (chống spam).

---

## 6. Quy Trình 5 — Quản Trị Vòng Đời Dự Án, Watchdog & Gia Hạn

> **Ai thực hiện:** Tự động (Watchdog 07:00) & Quản trị viên (`Admin`) · **Đường dẫn:** `/ControlProject/Index#portfolio`

### 6.1 Sơ đồ trạng thái vòng đời dự án

```mermaid
stateDiagram-v2
    [*] --> Draft: Tạo trước StartDate / Draft
    Draft --> Active: Đến StartDate hoặc Admin kích hoạt
    [*] --> Active: Tạo hiệu lực ngay
    Active --> ExpiringSoon: Còn <= 30 ngày (Watchdog)
    ExpiringSoon --> GracePeriod: Quá EndDate (trong GracePeriodDays)
    GracePeriod --> Expired: Quá EndDate + GracePeriodDays
    ExpiringSoon --> Active: Admin Gia hạn (+6/12/24th)
    GracePeriod --> Active: Admin Gia hạn
    Expired --> Active: Admin Gia hạn
    Active --> Suspended: Admin Tạm dừng (cần lý do)
    Suspended --> Active: Admin Mở lại
    Expired --> Archived: Admin Khóa sổ Lưu trữ (cần lý do)
    Active --> Archived: Admin Khóa sổ Lưu trữ (cần lý do)
```

### 6.2 Ma trận quyền vận hành theo trạng thái hiệu lực (Server-Side Fail-Closed)

| Trạng thái hiệu lực | Điều kiện | User thường (`Read` / `Write` / `Sync`) | Admin (`Read` / `Write` / `Sync`) | Hành vi hệ thống & UI |
|---|---|---|---|---|
| **`Draft`** | Chưa đến `StartDate` hoặc đặt `Draft` | Đọc / **Chặn** / **Chặn** | Đọc / Ghi / Sync | Chỉ Admin cấu hình & chạy thử trước ngày bắt đầu. |
| **`Active`** | Trong hạn và còn > 30 ngày | Đọc / Ghi / Sync | Đọc / Ghi / Sync | Hoạt động đầy đủ bình thường. |
| **`ExpiringSoon`** | Trong hạn và còn ≤ 30 ngày | Đọc / Ghi / Sync | Đọc / Ghi / Sync | Banner vàng đếm ngược ngày còn lại; Watchdog nhắc mốc `T-30`, `T-14`, `T-7`, `T-1`. |
| **`GracePeriod`** | `EndDate < Now ≤ EndDate + GracePeriodDays` | Đọc / **Chặn** / **Chặn** | Đọc / Ghi / Sync *(nếu `AutoPauseSyncOnExpire=false`)* | Banner vàng `ÂN HẠN`; user thường bị chặn ghi (`403 PROJECT_EXPIRED_READONLY`). |
| **`Expired`** *(Mode A)* | `Now > EndDate + GracePeriodDays` | **Đọc*** *(nếu `ReadOnlyOnExpire=1` & còn trong `ArchiveAccessUntil`)* / **Chặn** / **Chặn** | Đọc / Ghi cấu hình / **Chặn Sync** | Banner đỏ **`MODE A — CHỈ ĐỌC`**; user vẫn xem dữ liệu & tải ZIP khóa sổ; Watchdog tự xếp hàng `EXPIRED_AUTO_PENDING`. |
| **`Suspended`** | Admin tạm dừng (`IsActive=0`) | **Chặn hết** (`403`) | Đọc / Ghi cấu hình / **Chặn Sync** | Tạm ngưng truy cập dự án khẩn cấp. |
| **`Archived`** | Admin khóa sổ lưu trữ | **Đọc*** *(nếu còn trong `ArchiveAccessUntil`)* / **Chặn** / **Chặn** | Đọc / Ghi cấu hình / **Chặn Sync** | Dự án đã bàn giao xong; áp dụng `MaskPiiAfterExpiry` nếu bật. |

### 6.3 Vận hành Lifecycle Watchdog hằng ngày
- **Lịch chạy tự động:** **07:00 mỗi ngày** (`0 0 7 * * ?`, thuộc `ReportingGroup`, dùng `sp_getapplock` với khóa `DAS_LIFECYCLE_WATCHDOG`).
- **Tác vụ tự động thực hiện:**
  1. Quét toàn bộ dự án (bỏ qua `Draft` và `Archived`), cập nhật `LifecycleStatus` nếu có chuyển pha và ghi `LIFECYCLE_AUTO_TRANSITION` vào `BVTL_AUDIT_LOG`.
  2. Gửi cảnh báo Telegram theo mốc **`T-60`, `T-30`, `T-14`, `T-7`, `T-1`, `GRACE`, `EXPIRED`**. Mỗi mốc gắn với `EndDate` hiện tại chỉ gửi **đúng 1 lần** nhờ dedup key `WatchdogMilestone_<MaDuAn>` trong `BVTL_SYS_SETTING` (tự reset khi dự án được gia hạn sang `EndDate` mới).
  3. Khi dự án bước vào `Expired`, tự chèn 1 bản ghi **`EXPIRED_AUTO_PENDING`** vào `BVTL_DU_AN_SNAPSHOT` (idempotent, không chèn trùng).
- **Chạy thủ công khi cần:** bấm nút **`Chạy Watchdog ngay`** ở góc trên phải màn hình `/ControlProject/Index`.

### 6.4 Quy trình Gia hạn / Tạm dừng / Lưu trữ dự án
- **Gia hạn dự án:**
  1. Tại `/ControlProject/Index#portfolio` → tìm dự án → bấm **`Gia hạn`**.
  2. Chọn thêm **`+6 tháng` / `+12 tháng` / `+24 tháng`** hoặc chọn trực tiếp **Ngày kết thúc mới (`NewEndDate`)**, nhập **Số QĐ / Lý do gia hạn**.
  3. Xác nhận → dự án tự quay về **`Active`** (`IsActive = 1`), lịch sử lưu vào `BVTL_DU_AN_GIA_HAN_LOG` và `BVTL_AUDIT_LOG`.
  - *Quy tắc tính ngày mới khi cộng tháng:* nếu dự án chưa quá hạn (`EndDate >= hôm nay`), hệ thống cộng từ `EndDate` cũ; nếu đã quá hạn, hệ thống cộng từ ngày hiện tại.
- **Tạm dừng (`Suspended`) hoặc Lưu trữ (`Archived`):**
  1. Bấm **`Trạng thái`** → chọn trạng thái đích (`Active` / `Suspended` / `Archived`).
  2. Bắt buộc nhập **Lý do** khi chọn `Suspended` hoặc `Archived` → lưu.
  3. *Khuyến nghị:* trước khi chuyển sang `Archived`, luôn tạo **Frozen Snapshot (`FINAL_ARCHIVE`)** ở Quy trình 6.

---

## 7. Quy Trình 6 — Khóa Sổ, Frozen Snapshot Bàn Giao (.ZIP) & Audit Trail

> **Ai thực hiện:** Quản trị viên (`Admin`) tạo/xử lý · User thuộc dự án tải bản khóa sổ (Mode A) · **Đường dẫn:** `/ControlProject/Index#archive`

### 7.1 Xử lý hàng đợi tự động & Tạo Snapshot thủ công
1. **Xử lý hàng đợi tự động (khi có dự án vừa `Expired`):**
   - Mở tab **`Snapshot, Bàn giao & Audit`** (`/ControlProject/Index#archive`).
   - Kiểm tra bộ đếm trên nút **`Xử lý Pending (N)`**. Nếu `N > 0`, bấm nút để hệ thống đóng gói toàn bộ bản ghi `EXPIRED_AUTO_PENDING` thành tệp `.zip` vật lý và chuyển loại thành `EXPIRED_FROZEN`.
2. **Tạo Snapshot chủ động (định kỳ hoặc bàn giao cuối dự án):**
   - Chọn **Mã dự án** ở bộ lọc đầu bảng.
   - Chọn loại snapshot: `MANUAL_SNAPSHOT` (chụp bất thường), `EXPIRED_FROZEN` (khóa sổ hết hạn), hoặc `FINAL_ARCHIVE` (bàn giao đóng dự án).
   - Nhập nhãn kỳ báo cáo (VD: `2026-12`), tick **`Che PII`** nếu muốn buộc ẩn thông tin cá nhân bất kể thiết lập của dự án.
   - Bấm **`Tạo Snapshot`**. File `.zip` được lưu an toàn trong `~/App_Data/ProjectArchives/<MaDuAn>/` (chặn tuyệt đối path-traversal).

### 7.2 Nội dung gói Bàn Giao `.zip` & Kiểm chứng SHA-256
Mỗi tệp `.zip` bàn giao gồm đúng **8 tệp chuẩn**:
- `project-metadata.json` — thông tin dự án, feature flags, lịch sử gia hạn, danh sách API *(đã masked token, không chứa secret)*.
- `user-assignments.json` — danh sách phân quyền người dùng của dự án.
- `data-dictionary.json` — từ điển dữ liệu REDCap mới nhất.
- `raw-records.json` — tối đa 10.000 bản ghi thô *(nếu bật `MaskPiiAfterExpiry` hoặc `ForceMaskPii`, các trường định danh như `ho_ten`, `hoten`, `fullname`, `ten_kh`, `dien_thoai`, `phone`, `sdt`, `email`, `cmnd`, `cccd`, `passport`, `dia_chi`, `address`, `ngay_sinh`, `dob` được thay bằng `***MASKED***`)*.
- `sync-logs.json` — tối đa 200 log đồng bộ gần nhất *(đã redact secret)*.
- `audit-logs.json` — tối đa 5.000 log audit gần nhất *(đã redact secret)*.
- `README_HANDOVER.txt` — biên bản tóm tắt bàn giao, chính sách Mode A và thống kê số lượng.
- `manifest.json` — metadata đóng gói và bảng mã băm **SHA-256** của từng tệp con ở trên.

**Kiểm chứng toàn vẹn tệp bàn giao trước khi giao đối tác (PowerShell):**
```powershell
Get-FileHash "D:\Downloads\DEMO_P2_FINAL_ARCHIVE_2026-12_20261225103000.zip" -Algorithm SHA256
```
Đối chiếu chuỗi SHA-256 trả về với cột **SHA-256** trên giao diện `/ControlProject/Index#archive` (và đối chiếu các tệp con bên trong với `manifest.json`).

### 7.3 Tra cứu & Xuất Audit Trail
- Tại nửa dưới tab `/ControlProject/Index#archive`, Admin có thể lọc nhật ký theo `Mã dự án`, `Hành động` (`PROJECT_CREATE`, `PROJECT_EXTEND`, `PROJECT_STATUS_CHANGE`, `API_CREATE`, `API_METADATA_SYNC`, `LIFECYCLE_AUTO_TRANSITION`, `SNAPSHOT_CREATED`, `ARCHIVE_DOWNLOADED`, v.v.), `Username`, khoảng ngày và `Từ khóa`.
- Bấm **`Xuất Excel`** để tải tệp `AuditTrail_<MaDuAn>_<Timestamp>.xlsx` (tối đa 5.000 dòng, mọi secret đã được redact).

---

## 8. Quy Trình 7 — Hướng Dẫn Làm Việc Hằng Ngày Cho Người Dùng Nghiệp Vụ

### 8.1 Chuyển đổi dự án & Khóa Tab (`Smart Project Switcher`)
1. Ngay trên thanh đầu trang (Topbar), bấm vào nút **Dự án đang chọn** (có chấm màu nhận diện và nhãn trạng thái vòng đời).
2. Chọn dự án cần làm việc. Mỗi dự án hiển thị nhãn **`Ghi`** (xanh lá — thao tác đầy đủ) hoặc **`Chỉ đọc`** (vàng — dự án đang ân hạn hoặc Mode A hết hạn).
3. Hệ thống tự nạp lại menu bên trái đúng theo `ProjectType` và **Feature Flags** của dự án mới chọn.
4. **Phòng tránh thao tác nhầm khi mở nhiều tab trình duyệt:** mỗi tab ghi nhớ mã dự án ban đầu qua `sessionStorage['DAS_TAB_PROJECT']`. Nếu bạn đổi dự án ở Tab 2, khi quay lại Tab 1 thanh Topbar sẽ hiện cảnh báo màu vàng **`Tab khác đã đổi sang <MaDuAn>`** → bấm vào nút cảnh báo để tải lại đúng ngữ cảnh trước khi xem hoặc xuất báo cáo.

### 8.2 Đọc chỉ báo độ mới dữ liệu (`Freshness Badge`) & Chuông thông báo
- **Nhãn độ mới dữ liệu** (góc trên cạnh Switcher và trên trang Generic Explorer):
  - 🟢 **`Mới (Xh)`**: lần đồng bộ thành công gần nhất ≤ 24 giờ.
  - 🟡 **`Cũ (Xh)`**: từ > 24 giờ đến ≤ 72 giờ.
  - 🔴 **`Quá hạn (Xh)`**: > 72 giờ chưa có lượt đồng bộ thành công (cần báo Admin kiểm tra).
  - ⚪ **`Chưa đồng bộ`**: chưa có bản ghi đồng bộ thành công nào.
- **Chuông Thông báo:** tự động lọc theo dự án hiện tại, hiển thị gộp cảnh báo `LIFECYCLE` (sắp hết hạn / ân hạn / hết hạn), `SYNC` (lỗi đồng bộ) và `AUDIT` (thay đổi vòng đời).

### 8.3 Khai thác dữ liệu theo từng loại dự án
- **Đối với dự án `CD45` (`DREAMH`):**
  - Toàn bộ chức năng quen thuộc (Dashboard, Báo cáo chỉ số, Báo cáo bác sĩ, Báo cáo tư vấn, Nhóm TCV, Khách hàng, Data Quality, Báo cáo định kỳ `/ScheduledReport`) giữ nguyên 100% cách sử dụng và phân quyền theo tỉnh/nhóm CBO.
- **Đối với dự án mới (`GENERIC_REDCAP`):**
  1. Chọn **`Khai thác Dữ liệu Đa dự án`** trên menu trái (`/GenericExplorer/Index`).
  2. Lọc theo **`API REDCap`**, **`Đơn vị / DAG`**, **`Trạng thái Form`** (`2 - Complete`, `1 - Unverified`, `0 - Incomplete`) hoặc nhập **`Từ khóa`** (tìm trên `RecordId`, `DAG`, đơn vị và nội dung JSON).
  3. Bấm nút **`</>`** ở cột cuối mỗi dòng để xem đầy đủ JSON nguyên bản của bản ghi.
  4. Bấm **`Xuất Excel (.xlsx)`** để tải bảng dữ liệu (hỗ trợ tối đa **5.000 dòng**, hiển thị tối đa **40 cột đầu tiên** theo thứ tự `REDCAP_DATA_DICTIONARY`).
  - *Lưu ý:* Trang `/ScheduledReport` chỉ áp dụng cho bộ mẫu cố định của `CD45`. Nếu đang ở dự án `GENERIC_REDCAP` mà kích hoạt xuất tại `/ScheduledReport`, hệ thống sẽ thông báo `REPORT_NOT_APPLICABLE_FOR_GENERIC_PROJECT` và hướng dẫn chuyển sang `/GenericExplorer` hoặc gói Frozen Snapshot.

### 8.4 Khi thấy Banner cảnh báo Hết hạn / Ân hạn (Mode A)
- **Banner vàng (`SẮP HẾT HẠN` / `ÂN HẠN`):** thông báo ngay cho Quản trị viên để thực hiện thủ tục gia hạn. Trong thời gian ân hạn, người dùng thường chỉ được xem dữ liệu, mọi nút ghi đều khóa.
- **Banner đỏ (`MODE A — CHỈ ĐỌC`):** dự án đã hết hạn; bạn vẫn có thể mở xem lại báo cáo cũ, xem `/GenericExplorer` (nếu còn trong `ArchiveAccessUntil`) và tải gói bàn giao khóa sổ `.zip` (nếu Admin đã cấp đường dẫn snapshot). Nếu truy cập chức năng ghi/xóa/sync, hệ thống trả về trang **403 (`PROJECT_EXPIRED_READONLY`)**.

---

## 9. Lịch Trình Vận Hành & Bảo Trì Định Kỳ

| Chu kỳ | Thời điểm | Công việc chuẩn | Người phụ trách |
|---|---|---|---|
| **Hằng ngày** | 07:00 – 09:00 | 1. Kiểm tra tin nhắn Telegram từ **Lifecycle Watchdog** (07:00).<br>2. Rà **Freshness Badge** các dự án đang `Active` và bảng `BVTL_API_SYNC_LOG` (xử lý ngay mọi dòng `FAILED`).<br>3. Nếu có dự án vừa chuyển `Expired`, vào `/ControlProject/Index#archive` bấm **`Xử lý Pending`**. | Admin |
| **Hằng tuần** | Sáng thứ Hai | 1. Bấm **`Drift/Meta`** cho các dự án `GENERIC_REDCAP` đang thu thập dữ liệu để phát hiện sớm thay đổi form REDCap.<br>2. Kiểm tra dung lượng đĩa trên máy chủ tại `App_Data\ProjectArchives`, `App_Data\ExportedReports` và `C:\log\`. | Admin + Hạ tầng |
| **Hằng tháng** | Ngày 5 (sau 08:30) & cuối tháng | 1. Xác nhận `PeriodicReportExportJob` xuất báo cáo định kỳ `CD45` thành công.<br>2. Rà Tab **Portfolio** các dự án còn ≤ 60 ngày (`T-60` / `T-30`) để làm thủ tục gia hạn sớm.<br>3. Xuất sao lưu Excel **Audit Trail** của tháng để lưu hồ sơ tuân thủ. | Admin |
| **Hằng quý / Đóng dự án** | Cuối quý hoặc kết thúc HĐ | 1. Tạo `FINAL_ARCHIVE` snapshot, đối chiếu SHA-256 và bàn giao gói `.zip` cho chủ nhiệm dự án.<br>2. Chuyển dự án kết thúc sang `Archived`, đặt `ArchiveAccessUntil` và rà `MaskPiiAfterExpiry`.<br>3. Rà **Ma trận Phân quyền** thu hồi tài khoản đã nghỉ việc/hết nhiệm vụ.<br>4. Kiểm tra bản backup an toàn của `SecretMasterKeyBase64`, CSDL và lịch xoay mật khẩu định kỳ. | Admin + Hạ tầng |

---

## 10. Cẩm Nang Xử Lý Sự Cố & Phục Hồi (Troubleshooting & Rollback)

### 10.1 Tra cứu nhanh lỗi thường gặp

| Mã lỗi / Triệu chứng | Nguyên nhân gốc | Cách xử lý |
|---|---|---|
| `SECRET_KEY_NOT_CONFIGURED` hoặc `SecretMasterKeyBase64 is not configured` | `appSettings.config` trên IIS chưa có khóa `SecretMasterKeyBase64` hoặc chuỗi Base64 < 32 bytes. | Bổ sung khóa Base64 đủ 32 bytes vào `appSettings.config` rồi **Recycle AppPool**. |
| `TOKEN_DECRYPT_FAILED` / `Secret integrity validation failed` | Đã thay đổi `SecretMasterKeyBase64` khác với khóa lúc mã hóa token, hoặc chuỗi `TokenApi` bị cắt ngắn. | Khôi phục đúng khóa `SecretMasterKeyBase64` gốc (hoặc nhập lại `PlainTokenApi` mới cho API) và xác nhận `BVTL_API.TokenApi` là `VARCHAR(512)`. |
| Sync log báo `SKIPPED_GLOBAL_OFF` | `GlobalAutoSyncEnabled = false` trong `BVTL_SYS_SETTING`. | Hành vi an toàn mặc định. Bấm **`Bật Auto-Sync`** ở Tab API Registry khi muốn bật đồng bộ tự động (hoặc dùng Manual Sync). |
| Sync log báo `SKIPPED_PROJECT_INVALID` | Dự án đang `Expired`, `Archived`, `Suspended`, `Draft`, hoặc `GracePeriod` với `AutoPauseSyncOnExpire = true`. | Kiểm tra trạng thái dự án ở Tab Portfolio; thực hiện **Gia hạn** hoặc mở lại `Active` nếu cần tiếp tục đồng bộ. |
| Sync log báo `SKIPPED_LOCKED` | Một tiến trình khác đang giữ `sp_getapplock` (`DAS_SYNC_<ApiCode>`). | Bình thường khi 2 lịch chồng nhau; chờ lượt trước hoàn tất. Nếu kẹt kéo dài, kiểm tra session SQL đang giữ lock qua `sys.dm_tran_locks`. |
| HTTP `403` — `PROJECT_EXPIRED_READONLY` | User thường thực hiện thao tác ghi/xóa/sync trên dự án đang `GracePeriod` hoặc `Expired` (Mode A). | Hành vi bảo vệ đúng thiết kế. Admin cần gia hạn dự án nếu dự án còn tiếp tục triển khai. |
| HTTP `403` — `PROJECT_ACCESS_DENIED` | User không được gán dự án trong `BVTL_QT_NGUOI_DUNG_DU_AN`, đã hết hạn `ValidTo`, hoặc vượt quá `ArchiveAccessUntil`. | Admin kiểm tra Tab **Ma trận Phân quyền** và `ArchiveAccessUntil` của dự án. |
| HTTP `403` — `ADMIN_REQUIRED` | Tài khoản không có quyền Admin cố gọi endpoint quản trị (`/ControlProject`, `/Api`, `/User/...Matrix...`). | Đăng nhập bằng tài khoản Admin hoặc kiểm tra lại `GroupID` / `IsAdmin`. |
| `REPORT_NOT_APPLICABLE_FOR_GENERIC_PROJECT` | Gọi xuất báo cáo cố định của `CD45` trên dự án `GENERIC_REDCAP`. | Chuyển sang `/GenericExplorer/Index` để xuất Excel động hoặc `/ControlProject/Index#archive` để xuất Frozen Snapshot. |
| `SNAPSHOT_PENDING` / `PATH_TRAVERSAL_BLOCKED` | Snapshot mới nằm trong hàng đợi `EXPIRED_AUTO_PENDING` chưa đóng gói; hoặc `FilePath` trong DB trỏ ra ngoài `~/App_Data/ProjectArchives`. | Bấm **`Xử lý Pending`** ở Tab 5; kiểm tra lại đường dẫn trong `BVTL_DU_AN_SNAPSHOT`. |
| Không nhận được cảnh báo Telegram | Chưa cấu hình `TelegramBotToken` / `TelegramDefaultChatIds`, bot chưa được add vào group, hoặc bị nén bởi `CooldownMinutes` / dedup `WatchdogMilestone_*`. | Kiểm tra `C:\log\...\bcbvtl.log` (không chứa token thật), kiểm tra `BVTL_DU_AN_NOTIFY_CFG.CooldownMinutes`, và bấm **`Chạy Watchdog ngay`** để kiểm tra. |
| Watchdog 07:00 hoặc Báo cáo ngày 5 không chạy | IIS AppPool bị idle-shutdown sau 20 phút không có truy cập. | Đặt AppPool `Start Mode = AlwaysRunning`, `Idle Time-out = 0`, Site `Preload Enabled = True`, sau đó bấm **`RestartScheduler`** tại `/SyncData/Index`. |

### 10.2 Quy trình Rollback khẩn cấp
1. **Rollback CSDL (ưu tiên số 1):** **Restore bản Full Backup** đã chụp ngay trước khi chạy `SQL_MultiProject_v2_Schema.sql`.
   - Chỉ khi cần dọn thủ công trên DEV/Test cô lập: tuân thủ đúng thứ tự FK và kiểm tra ownership marker `DAS03_Owned_%` theo [SQL_MultiProject_v2_Rollback_Notes.md](../../SQL_MultiProject_v2_Rollback_Notes.md) (`§4b → §4 → §3a → §2 → §3b → §1`).
2. **Rollback mã nguồn:** quay lại commit `v1.9.1` (`913da0c`) hoặc dùng `git revert` có kiểm soát, build lại `WebApp.sln` và deploy qua `deploy-ftp.ps1`.
3. **Phương án dự phòng scheduler khẩn cấp (chỉ khi IIS WebApp sập hoàn toàn):** mới được phép bật `<add key="SyncApp.SchedulerEnabled" value="true" />` trong `SyncApp/appSettings.config` — và **bắt buộc tắt ngay lập tức** trước khi mở lại `WebApp`.

---

## 11. Phụ Lục — Tra Cứu Nhanh & Lưu Ý Kỹ Thuật Trước UAT UI

### 11.1 Danh mục đường dẫn vận hành chính

| Chức năng | URL | Quyền truy cập |
|---|---|---|
| Admin Console — Portfolio, Gia hạn, Trạng thái, Cờ | `/ControlProject/Index#portfolio` | Admin |
| Admin Console — Wizard Tạo Dự án (4 bước) | `/ControlProject/Index#wizard` | Admin |
| Admin Console — API Registry, Drift, Dictionary, Auto-Sync | `/ControlProject/Index#api` | Admin |
| Admin Console — Ma trận Phân quyền & Import/Export Excel | `/ControlProject/Index#matrix` | Admin |
| Admin Console — Frozen Snapshot, Handover ZIP & Audit Trail | `/ControlProject/Index#archive` | Admin *(User tải ZIP Mode A qua `/ControlProject/DownloadSnapshot?id=...`)* |
| Quản lý Tiến trình Đồng bộ thủ công & Scheduler chi tiết | `/SyncData/Index` | Admin |
| Khai thác Dữ liệu REDCap Đa dự án (Generic Explorer) | `/GenericExplorer/Index` | User có quyền đọc dự án (gồm Mode A) |
| Báo cáo định kỳ (`CD45` / `DREAMH`) | `/ScheduledReport/Index` | User thuộc `CD45` |
| Trang chặn quyền / Mode A | `/ErrorPage/Forbidden?errorCode=...` | Hệ thống tự chuyển hướng |

### 11.2 Lưu ý kỹ thuật phát hiện khi đối chiếu mã nguồn UI (cần vá trước UAT trên `/ControlProject`)

> [!IMPORTANT]
> Qua đối chiếu trực tiếp giữa giao diện [WebApp/Views/ControlProject/Index.cshtml](../../WebApp/Views/ControlProject/Index.cshtml), [WebApp/Views/Shared/_MenuLeft.cshtml](../../WebApp/Views/Shared/_MenuLeft.cshtml) và các DTO backend, có **3 điểm lệch nhỏ ở lớp UI** cần vá trước khi nghiệm thu UAT trên giao diện (bộ 369 unit/E2E test backend không phủ JS phía client):
>
> 1. **Modal Gia hạn (`Index.cshtml`):** JS gửi `AddMonths` trong khi DTO `ProjectExtendRequest` nhận `AddedMonths` → *Tạm thời khi chưa vá:* chọn trực tiếp ô **Ngày kết thúc mới (`NewEndDate`)** thay vì nút `+6/+12/+24 tháng`.
> 2. **Wizard Bước 3 & Modal Lưu API (`Index.cshtml`):** JS gửi `PlainToken` lên `/Api/SaveApi` trong khi DTO `ApiUpsertRequest` nhận `PlainTokenApi` (riêng `/Api/TestConnection` dùng `plainToken` nên chạy bình thường) → *Cần đổi key JS trong `submitWizard`/`submitApi` sang `PlainTokenApi` trước khi tạo/xoay token qua UI*.
> 3. **Điều hướng nhỏ & thông báo Test:** `_MenuLeft.cshtml` đang liệt kê 4 link nhánh `#portfolio`, `#wizard`, `#api`, `#matrix` (chưa có link nhanh thứ 5 `#archive` — vẫn vào được qua thanh tab trên trang hoặc URL trực tiếp); hàm `testWizardApi()` đọc `j.data.Message` thay vì `j.data.MessageRedacted`.
