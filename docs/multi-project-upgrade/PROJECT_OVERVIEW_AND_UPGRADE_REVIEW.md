# Tổng Quan Ý Tưởng Dự Án & Kiến Trúc Nâng Cấp Hệ Thống DAS (`BVTL-X` — Từ `v1.0` Đến `v2.0` Đa Dự Án)

> **Mục đích tài liệu:** Tập hợp đầy đủ tầm nhìn sản phẩm, bản đồ nghiệp vụ gốc (`v1.0` → `v1.9.1`), toàn bộ ý tưởng – kiến trúc – kết quả của đợt nâng cấp **Đa Dự Án (`v2.0`, Waves 0–5)**, các điểm cần chốt trước Go-Live và lộ trình mở rộng `v2.1+` để chủ dự án review toàn diện.
> **Cơ sở đối chiếu:** Repo `D:\Projects\BVTL-X` — Baseline sản xuất `v1.9.1` (`913da0c`) · Nhánh nâng cấp `origin/staging` (`c3dfb11`, hoàn tất `DAS-00` → `DAS-15`).

---

## 1. Tóm Tắt Điều Hành (Executive Summary)

**DAS (`BVTL-X` — Hệ thống Báo cáo & Giám sát Dữ liệu Cộng đồng SCDI)** tại `das.scdi.org.vn` được xây dựng nhằm giải quyết bài toán cốt lõi của các chương trình can thiệp y tế cộng đồng: **biến dữ liệu thu thập hiện trường trên REDCap thành hệ thống báo cáo chuẩn hóa, kiểm soát chất lượng dữ liệu (M&E), phân quyền chặt chẽ theo địa bàn/nhóm cộng đồng và xuất báo cáo định kỳ tự động**.

Quá trình phát triển hệ thống trải qua **2 cột mốc lớn**:

1. **Giai đoạn 1 (`v1.0` → `v1.9.1`):** Chuẩn hóa vận hành cho dự án trọng điểm **`CD45` (DREAMH — Sức khỏe Tâm thần & Quần thể đích)** song song bảo toàn dữ liệu các dự án lịch sử (`BVTL`, `CD43`, `CH07`, `VIIV`). Đạt độ trưởng thành cao về báo cáo chỉ số, báo cáo bác sĩ/tư vấn/TCV, kiểm soát chất lượng dữ liệu M&E, bộ lọc 34 Tỉnh mới / 63 Tỉnh cũ, xuất báo cáo định kỳ Excel/PDF A4 và cảnh báo Telegram.
2. **Giai đoạn 2 (`v2.0` — Đợt nâng cấp Đa Dự Án vừa hoàn tất trên `staging`):** Tái kiến trúc DAS từ công cụ **đơn dự án gắn cứng `CD45`** thành **Nền tảng Báo cáo & Khai thác REDCap Đa Dự Án** có:
   - **Kiến trúc Hybrid 3 tầng** cho phép tiếp nhận ngay dự án REDCap mới có bộ câu hỏi hoàn toàn khác mà **không phải tạo bảng SQL hay viết code mới**, trong khi **giữ nguyên 100% dữ liệu & báo cáo `CD45`**.
   - **Bảo mật Fail-Closed chuẩn sản xuất** (mã hóa `TokenApi` AES-256 + HMAC, PBKDF2-v2, tách toàn bộ secret khỏi Git, chống SQL Injection / IDOR / Path Traversal).
   - **Quản trị vòng đời dự án 6/12/24 tháng & Mode A** (Watchdog 07:00 hằng ngày, ân hạn 30 ngày, hết hạn chuyển chỉ đọc & đóng gói Frozen Snapshot `.ZIP` kèm SHA-256 + tùy chọn che PII).
   - **Một bộ lập lịch duy nhất trên IIS `WebApp`** (khóa phân tán `sp_getapplock`, đóng băng `SyncApp`, tắt Auto-Sync mặc định để vận hành an toàn).

**Trạng thái kiểm chứng hiện tại (`origin/staging` @ `c3dfb11`):**
- `MSBuild WebApp.sln`: **0 lỗi** (6/6 project).
- Bộ kiểm thử tự động `BVTL.Tests`: **369/369 tests PASS** (`0 failed, 0 skipped`, bao gồm ma trận bảo mật E2E đa dự án `CD45` + `DEMO_P2` và 4 test live DB `CD45`).
- CSDL Production (`BVTL_REPORTING`) **chưa bị tác động**; sẵn sàng review, vá 3 lỗi binding UI nhỏ phát hiện khi kiểm tra chéo, chạy UAT trên DEV và phát hành `v2.0.0`.

---

## 2. Ý Tưởng Gốc & Bản Đồ Nghiệp Vụ Hệ Thống (`v1.0` → `v1.9.1`)

### 2.1 Bài toán thực tiễn tạo nên dự án DAS
Các dự án cộng đồng của SCDI triển khai trên nhiều tỉnh/thành phố với sự tham gia của mạng lưới **CBO (tổ chức dựa vào cộng đồng)**, **TCV (tiếp cận viên)**, **tư vấn viên** và **bác sĩ chuyên khoa**. Dữ liệu hiện trường được nhập trên **REDCap**, tuy nhiên bản thân REDCap gặp 5 hạn chế lớn trong vận hành thực tế:
- Không tự tính được các **chỉ số tổng hợp, chuỗi chăm sóc (Care Cascade)** và mẫu biểu báo cáo đặc thù theo yêu cầu nhà tài trợ (Excel nhiều sheet, PDF chuẩn A4 chia riêng từng TCV/bác sĩ/nhóm).
- Khó **phân quyền theo lớp quản lý Việt Nam** (Trung ương → Tỉnh/Thành phố → Nhóm CBO) và không hỗ trợ chuyển đổi song song giữa **34 Tỉnh/Thành mới (NQ 202/2025/QH15)** và **63 Tỉnh cũ**.
- Thiếu cơ chế **giám sát chất lượng dữ liệu (Data Quality / M&E)** chủ động (phát hiện trùng hồ sơ F1, thiếu thông tin TCV, sai logic nghiệp vụ, theo dõi trạng thái đã xử lý/chưa xử lý).
- Không có **báo cáo định kỳ tự động** chốt số liệu hằng tháng/quý/năm theo chu kỳ đặc thù (26 tháng trước – 25 tháng này cho TCV/Hoạt động; ngày 01 – cuối tháng cho Bác sĩ).
- Chưa có **kho lưu trữ tập trung** theo dõi lịch sử truy cập và mức độ khai thác báo cáo của các đơn vị.

### 2.2 Các phân hệ nghiệp vụ nền tảng đã hoàn thiện đến `v1.9.1`

| Nhóm phân hệ | Thành phần / Chức năng chính | Giá trị nghiệp vụ |
|---|---|---|
| **Dashboard Tổng quan (`CD45` DREAMH)** | `HomeController`: biểu đồ trực quan & bảng số liệu Sức khỏe Tâm thần (QST), Sang chấn PTSD (PCL-5), Care Cascade 1 & 2, khám chuyên khoa & chuyển gửi; xoay trục theo Quần thể (`PUD`/`PLHIV`/`TG`/`MSM`/`SW`), Giới tính, Nhóm tuổi; chuyển đổi `34 Tỉnh mới` / `63 Tỉnh cũ`. | Ban quản lý nắm ngay tình hình thực hiện chỉ tiêu toàn quốc, theo tỉnh và theo từng nhóm CBO. |
| **Bộ Báo cáo Chuyên sâu `CD45`** | `BaoCaoChiSoCD45` (v2.0), `BaoCaoCD45` (Hoạt động), `BaoCaoTuVanCD45` (L1/L2), `BaoCaoBacSiCD45` (mỗi BS 1 sheet/file), `BaoCaoTCVCD45`, `KhachHangCD45`, `NhomTCVCD45`. | Tự động hóa xuất báo cáo chuẩn mẫu tài trợ, rút ngắn thời gian tổng hợp từ nhiều ngày xuống vài giây. |
| **Giám sát & Chuẩn hóa Dữ liệu (M&E)** | `DataQualityController`: phát hiện bất thường REDCap, quét trùng hồ sơ F1, tự chuẩn hóa, chuyển trạng thái `Pending`/`Resolved`, xuất báo cáo Excel 3-sheet M&E. | Nâng cao độ tin cậy dữ liệu đầu vào trước kỳ chốt báo cáo. |
| **Báo cáo Định kỳ & Kho lưu trữ** | `ScheduledReportController` + `PeriodicReportExportJob`: chạy tự động mùng 5 lúc 08:00, xuất Excel/PDF chuẩn A4 đóng gói ZIP theo Tỉnh/Nhóm/Bác sĩ, lưu kho tải lại, bắn thông báo Telegram. | Đảm bảo chốt số liệu lịch sử đúng hẹn, có bản lưu đối chiếu khi kiểm toán. |
| **Đồng bộ REDCap & Quản trị hệ thống** | `SyncDataController`, `UserController`, `RoleController`, `SystemMonitorController` (truy cập & thống kê sử dụng chức năng), `NotificationController`. | Quản trị tập trung tài khoản, theo dõi sức khỏe đồng bộ và hành vi sử dụng. |
| **Dữ liệu Dự án Lịch sử (`LEGACY`)** | Các bảng & báo cáo lịch sử của `BVTL`, `CD43`, `CH07`, `VIIV`. | Giữ nguyên kho dữ liệu quá khứ phục vụ tra cứu và đối chiếu. |

---

## 3. Nút Thắt Của `v1.9.1` & Động Lực Nâng Cấp Lên `v2.0` Đa Dự Án

Khi tổ chức mở rộng triển khai thêm các dự án mới có thời hạn riêng (6/12/24 tháng), nhóm đối tượng riêng và bộ câu hỏi REDCap hoàn toàn khác `CD45`, khảo sát mã nguồn `v1.9.1` cho thấy **6 điểm nghẽn mang tính kiến trúc** không thể xử lý bằng cách chắp vá:

1. **Gắn cứng đơn dự án (`CD45`):** Chuỗi `"CD45"` bị hardcode trong 14 tệp C#; `ApiBase.cs` gắn cứng điều kiện `reportId == "2507"`; mỗi dự án REDCap mới buộc phải tạo thêm hàng loạt bảng SQL, sửa tệp ánh xạ thủ công `ConvertResultApiToEntity.cs` (140 KB) và lập trình mới controller/view.
2. **Rủi ro bảo mật mức P0:**
   - `BaseController.IsCurrentUserAdmin()` rơi vào trạng thái **fail-open** (`catch { return true; }`), và bước khôi phục phiên từ JWT bỏ sót `IsAdmin`, `CityCodes`, `MaDuAn`.
   - `SyncDataDA.DeleteData()` nối chuỗi SQL trực tiếp.
   - `BVTL_API.TokenApi` lưu văn bản rõ (`VARCHAR(100)`) và `ApiController` trả thẳng ra client; `BVTL_QT_NGUOI_DUNG.Password` chỉ rộng `VARCHAR(32)` không đủ lưu mã băm PBKDF2 an toàn.
   - Telegram Bot Token bị hardcode ở 4 tệp C# và mật khẩu FTP bị hardcode ở `deploy-ftp.ps1`.
3. **Trùng lặp bộ lập lịch (Dual Scheduler):** Cả `WebApp` (IIS) lẫn `SyncApp` đều chạy Quartz.NET kéo cùng bảng `BVTL_API` mà không có khóa phân tán → nguy cơ chạy chồng chéo, ghi đè dữ liệu và nhiễu nhật ký.
4. **Không quản lý vòng đời dự án:** `BVTL_DU_AN` thiếu ngày bắt đầu/kết thúc, thiếu cảnh báo sắp hết hạn, thiếu quy tắc xử lý khi dự án đóng (ngừng đồng bộ, chuyển chế độ chỉ đọc, khóa sổ bàn giao, che dữ liệu cá nhân).
5. **Cô lập người dùng giữa các dự án yếu:** Danh sách dự án lưu dạng chuỗi CSV `MaDuAn` trên bảng người dùng (`VARCHAR(50)`), thiếu vai trò và phạm vi tỉnh riêng theo từng dự án, tiềm ẩn lỗi khớp tiền tố (`CD4` lẫn sang `CD45`) và lỗ hổng IDOR tải nhầm file/log của dự án khác.
6. **Thiếu giao diện quản trị tập trung:** `ControlProjectController` bỏ trống; `ApiController` thiếu màn hình CRUD, Test Connection, kéo Data Dictionary và cảnh báo thay đổi biểu mẫu REDCap (Schema Drift).

---

## 4. Ý Tưởng & Kiến Trúc Đích Phiên Bản `v2.0` Đa Dự Án

### 4.1 Sáu trụ cột thiết kế đã chốt

| Trụ cột | Ý tưởng thiết kế & Nguyên tắc thực thi |
|---|---|
| **1. Hybrid 3 Tầng cho Dự án Mới (Zero-Touch `CD45`)** | Phân loại dự án qua `ProjectType`:<br>• **`DREAMH` (`CD45`):** giữ nguyên 100% bảng `CD45_*`, Stored Procedure `SP_CD45_*` và toàn bộ báo cáo hiện hành.<br>• **`LEGACY` (`BVTL`/`CD43`/`CH07`/`VIIV`):** chuyển trạng thái `Archived`, bảo toàn lịch sử.<br>• **`GENERIC_REDCAP` (dự án mới P2+):** vận hành trên 3 tầng — **(T1)** `REDCAP_RAW_RECORD` (lưu JSON thô + `ISJSON` + băm SHA-256 `PayloadHash` chống cập nhật thừa + đánh dấu xóa mềm/khôi phục), **(T2)** `REDCAP_DATA_DICTIONARY` (kéo `content=metadata`, quản lý `DictVersion`, tự phát hiện **Schema Drift** & chạy **Generic Metadata DQ**), **(T3)** `GenericRedcapSyncHandler` + `ProjectUnitResolver` (`DAG` / `FieldName` / `None`) + giao diện **`/GenericExplorer`** (lọc, xem JSON, xuất Excel ≤5.000 dòng) + sẵn sàng bảng `REDCAP_INDICATOR_DEF`. |
| **2. Bảo mật Fail-Closed & Bảo vệ Bí mật Toàn tuyến** | • `BaseController` fail-closed + khôi phục đầy đủ JWT claims; whitelist tên bảng/cột trong `SyncDataDA`.<br>• `ISecretProtector` (`SecretProtector`): mã hóa `TokenApi` bằng **AES-256-CBC + HMAC-SHA256** (`enc:v1:...`) từ `SecretMasterKeyBase64`, luôn trả dạng che `••••xxxx` ra UI và tự động `RedactText()` mọi chuỗi chứa secret/token trước khi ghi log.<br>• Nâng chuẩn mật khẩu người dùng lên **PBKDF2-v2** (`Password VARCHAR(256)`), tương thích ngược khi chuyển đổi.<br>• Loại bỏ hoàn toàn secret hardcode (Telegram Token, FTP Password); chuyển sang `appSettings.config` (ngoài Git) và biến môi trường `BVTL_FTP_PASS`. |
| **3. Single Scheduler Governance trên IIS `WebApp`** | • Chỉ duy nhất `WebApp` (IIS, cấu hình `AlwaysRunning`) chạy Quartz.NET; đóng băng **`SyncApp`** (fail-closed trừ khi bật opt-in khẩn cấp).<br>• Tách cờ DB **`GlobalAutoSyncEnabled = false`** mặc định (an toàn khi triển khai): chỉ tắt `AutoSyncGroup`, trong khi `PeriodicReportExportJob` (mùng 5 lúc 08:00) và `ProjectLifecycleWatchdogJob` (07:00 hằng ngày) luôn chạy độc lập trong `ReportingGroup`.<br>• Mọi lượt sync đi qua 3 cổng (`GlobalAutoSyncEnabled` → `ProjectValidity.CanSync` → khóa phân tán SQL **`sp_getapplock`** `DAS_SYNC_<ApiCode>`).<br>• Định tuyến cảnh báo Telegram theo từng dự án (`BVTL_DU_AN_NOTIFY_CFG` + `CooldownMinutes`, fallback `TelegramDefaultChatIds`). |
| **4. Vòng đời 6/12/24 Tháng & Chính sách Hết hạn Mode A** | • Máy trạng thái vòng đời: `Draft` → `Active` → `ExpiringSoon` (≤30 ngày) → `GracePeriod` (30 ngày) → `Expired` → `Archived` (và nhánh `Suspended`).<br>• **Mode A (đã phê duyệt):** khi dự án `Expired`, user thường **vẫn đăng nhập xem chỉ đọc và tải gói khóa sổ (.ZIP)** trong thời hạn `ArchiveAccessUntil`, nhưng bị chặn cứng ghi/xóa/đồng bộ ở server-side (`[RequireActiveProject]` trả HTTP `403 PROJECT_EXPIRED_READONLY`). Hỗ trợ tùy chọn **`MaskPiiAfterExpiry`** (mặc định `false`).<br>• **Watchdog 07:00 hằng ngày:** tự chuyển trạng thái, gửi cảnh báo chống lặp mốc **`T-60 / T-30 / T-14 / T-7 / T-1 / GRACE / EXPIRED`**, và tự xếp hàng **`EXPIRED_AUTO_PENDING`** khi dự án hết hạn. |
| **5. Phân quyền 3 Lớp (RBAC v2) & Cô lập Tuyệt đối** | • Bảng chuẩn **`BVTL_QT_NGUOI_DUNG_DU_AN`** quản lý `Người dùng × Dự án × Vai trò (RoleId) × Phạm vi tỉnh (CityScopeMode: Inherit/Custom/All) × Hiệu lực cá nhân (ValidFrom/ValidTo) × IsDefault`, đồng bộ 2 chiều với cột CSV cũ.<br>• So khớp mã dự án chính xác (`exact-match`, `CD4` ≠ `CD45`), chặn IDOR trên toàn bộ endpoint Snapshot, ScheduledReport, Generic Explorer, API Registry và User Matrix.<br>• Lọc menu trái động theo `ProjectType` và **7 Feature Flags** từng dự án (`MenuProjectFilterService`). |
| **6. Trải nghiệm Đa Dự Án & Khóa sổ Bàn giao Chuẩn Kiểm toán** | • **Admin Console 5 tab** (`/ControlProject/Index`): Portfolio & Vòng đời · Wizard 4 bước · API Registry/Drift/Sync · Ma trận Phân quyền & Import/Export Excel 11 cột · Frozen Snapshot, Bàn giao ZIP & Audit Trail.<br>• **Header thông minh cho User:** Smart Project Switcher + **Per-Tab Project Lock** (`sessionStorage['DAS_TAB_PROJECT']` chống nhầm tab) + **Data Freshness Badge** (`Mới ≤24h` / `Cũ ≤72h` / `Quá hạn >72h`) + **Banner Mode A** + **Notification Center** theo dự án.<br>• **Gói Bàn giao `.ZIP` (Frozen Snapshot):** đóng gói 8 tệp chuẩn (metadata, user assignments, data dictionary, raw records có hỗ trợ che PII `***MASKED***`, sync logs, audit logs, `README_HANDOVER.txt`, `manifest.json` chứa **SHA-256** từng tệp) + chặn path-traversal + **Audit Trail Viewer** xuất Excel ≤5.000 dòng. |

### 4.2 Sơ đồ kiến trúc tổng thể hệ thống `v2.0`

```mermaid
flowchart TB
    subgraph UI["Tầng Giao diện (WebApp — ASP.NET MVC 5 + AlpineJS / AngularJS)"]
        HDR["Topbar Thông minh\n(Project Switcher + Tab Lock + Freshness + Bell + Mode A Banner)"]
        ADM["Admin Console 5 Tab (/ControlProject)\n1. Portfolio & Gia hạn | 2. Wizard 4 bước\n3. API Registry & Drift | 4. User Matrix & Excel\n5. Snapshot ZIP & Audit Trail"]
        CD45_UI["Phân hệ CD45 DREAMH (Giữ 100%)\nDashboard · Báo cáo · DQ · ScheduledReport"]
        GEN_UI["Khai thác Đa dự án (/GenericExplorer)\nLọc động · Xem JSON · Xuất Excel <= 5.000 dòng"]
    end

    subgraph GUARD["Lớp Bảo vệ & Phân quyền (Server-Side Fail-Closed)"]
        AUTH["BaseController + JWT Claims + PBKDF2-v2"]
        ACCESS["IProjectAccessService + IProjectValidityService\n+ [RequireActiveProject(Read/Write/Sync)]"]
        MENU["MenuProjectFilterService (ProjectType + 7 Feature Flags)"]
        CRYPTO["SecretProtector (AES-256-CBC + HMAC + Mask + Redact)"]
    end

    subgraph ENGINE["Tầng Đồng bộ & Tác vụ Nền (Duy nhất WebApp IIS + sp_getapplock)"]
        Q_SYNC["Quartz AutoSyncGroup\n(GlobalAutoSyncEnabled = false mặc định)"]
        Q_RPT["Quartz ReportingGroup (Luôn chạy)\nPeriodicReportExportJob (Ngày 5, 08:00)\nProjectLifecycleWatchdogJob (Hằng ngày, 07:00)"]
        ROUTER["IRedcapSyncHandlerFactory"]
        H1["CD45DreamhSyncHandler (Zero-diff)"]
        H2["LegacySyncHandler (CD43/CH07/VIIV)"]
        H3["GenericRedcapSyncHandler (SHA-256 + Soft-Delete + DQ)"]
        ARCH["ProjectArchiveService (Frozen Snapshot ZIP + PII Mask + SHA-256)"]
    end

    subgraph DB["SQL Server 2019 — Schema v2 (Additive & Idempotent)"]
        DB_LIFE["Vòng đời & Quản trị\nBVTL_DU_AN (v2) · GIA_HAN_LOG · FEATURE_FLAG\nNOTIFY_CFG · SYS_SETTING · AUDIT_LOG · SNAPSHOT"]
        DB_RBAC["Phân quyền Chuẩn\nBVTL_QT_NGUOI_DUNG (v2) · BVTL_QT_NGUOI_DUNG_DU_AN"]
        DB_HYB["REDCap Hybrid 3 Tầng\nBVTL_API (v2) · API_SYNC_LOG · API_FIELD_MAPPING\nREDCAP_RAW_RECORD · REDCAP_DATA_DICTIONARY · REDCAP_INDICATOR_DEF"]
        DB_CD45["Dữ liệu CD45 & Legacy (Giữ nguyên 100%)\nCD45_* · SP_CD45_* · ScheduledReportExportLog"]
    end

    UI --> GUARD
    GUARD --> ENGINE
    GUARD --> DB
    Q_SYNC --> ROUTER
    ROUTER --> H1 & H2 & H3
    H1 --> DB_CD45
    H3 --> DB_HYB
    Q_RPT --> ARCH
    ARCH --> DB_LIFE
    ENGINE --> CRYPTO
```

---

## 5. Kiến Trúc Dữ Liệu `v2.0` (`SQL_MultiProject_v2_Schema.sql`)

Script migration được thiết kế **chỉ bổ sung (additive)**, **chạy lặp lại an toàn (idempotent)**, lưu **UTF-8 with BOM (`EF BB BF`)**, gắn marker sở hữu `DAS03_Owned_<TenBang>` để kiểm soát rollback và có safety guard `CONTEXT_INFO`.

### 5.1 Mở rộng bảng hiện có (không phá dữ liệu & khóa ngoại cũ)
- **`BVTL_API`:** nới `TokenApi` từ `VARCHAR(100)` → **`VARCHAR(512)`** (đủ chứa chuỗi `enc:v1:...`); bổ sung `BaseServerUrl`, `FormNames`, `FilterLogic`, `ExportDataAccessGroups` (backfill `= 1` cho `ReportId = '2507'`), `TimeoutSeconds`, `MaxRetries`, `IsTokenEncrypted`, `TokenKeyVersion`, `TokenLastUpdatedAt`, `TokenMaskedPreview`, `LastSyncStatus`, `LastRecordCount`.
- **`BVTL_QT_NGUOI_DUNG`:** nới `Password` từ `VARCHAR(32)` → **`VARCHAR(256)`** (cho PBKDF2-v2); nới `MaDuAn` từ `VARCHAR(50)` → **`VARCHAR(250)`** (tương thích ngược CSV).
- **`BVTL_DU_AN`:** bổ sung 21 cột quản trị vòng đời & định danh (`IsActive`, `ProjectType`, `StartDate`, `EndDate`, `DurationMonths`, `GracePeriodDays`, `LifecycleStatus`, `AutoPauseSyncOnExpire`, `ReadOnlyOnExpire`, `ArchiveAccessUntil`, `MaskPiiAfterExpiry`, `UnitMappingMode`, `UnitMappingField`, `ThemeColor`, `LogoUrl`, `OwnerUserId`, `Description`, `CreatedBy/Date`, `UpdatedBy/Date`, `ArchivedAt`).

### 5.2 Danh mục 12 bảng mới

| # | Tên bảng | Nhóm chức năng | Vai trò chính |
|---|---|---|---|
| 1 | `BVTL_SYS_SETTING` | Cấu hình hệ thống | Lưu `GlobalAutoSyncEnabled` (`false`), `SchedulerHostMode` (`WebApp`), dedup `WatchdogMilestone_*`, ownership markers `DAS03_Owned_*`. |
| 2 | `BVTL_DU_AN_GIA_HAN_LOG` | Vòng đời dự án | Nhật ký lịch sử mọi lần gia hạn (ngày cũ → ngày mới, số tháng, số QĐ, lý do, người duyệt). |
| 3 | `BVTL_DU_AN_FEATURE_FLAG` | Cấu hình dự án | Bật/tắt 7 nhóm chức năng theo từng dự án (seed sẵn đủ 7 cờ cho `CD45`). |
| 4 | `BVTL_DU_AN_NOTIFY_CFG` | Cảnh báo | Kênh Telegram riêng theo từng dự án (`TargetRef`, `CooldownMinutes`, `LastSentAt`). |
| 5 | `BVTL_QT_NGUOI_DUNG_DU_AN` | Phân quyền v2 | Bảng nối chuẩn `User × Project × RoleId × CityScopeMode × ValidFrom/ValidTo × IsDefault` (đã backfill từ CSV). |
| 6 | `BVTL_API_SYNC_LOG` | Vận hành Sync | Nhật ký từng lượt đồng bộ (`TriggerType`, số bản ghi fetch/insert/update/DQ, `Status`, `MessageRedacted`). |
| 7 | `BVTL_API_FIELD_MAPPING` | Mở rộng Mapping | Khai báo ánh xạ trường tùy biến khi cần chiếu dữ liệu cho báo cáo chuyên sâu. |
| 8 | `REDCAP_RAW_RECORD` | Hybrid Tầng 1 | Kho JSON thô chuẩn hóa (`RecordId`, `RepeatInstrument`, `RepeatInstance`, `Dag`, `PayloadJson`, `PayloadHash` SHA-256, `IsDeletedInSource`). |
| 9 | `REDCAP_DATA_DICTIONARY` | Hybrid Tầng 2 | Lưu các phiên bản từ điển câu hỏi REDCap (`DictVersion`, `FieldName`, `FormName`, `FieldType`, `FieldLabel`, `ChoicesJson`, `ValidationType`, `IsRequired`). |
| 10 | `REDCAP_INDICATOR_DEF` | Hybrid Tầng 3 | Lưu định nghĩa chỉ số đếm/phân tổ cơ bản cho dự án mới (sẵn sàng cho trình dựng KPI `v2.1`). |
| 11 | `BVTL_AUDIT_LOG` | Kiểm toán | Ghi vết toàn bộ thao tác quản trị & tải gói bàn giao (đã redact secret, kèm IP). |
| 12 | `BVTL_DU_AN_SNAPSHOT` | Khóa sổ & Bàn giao | Metadata gói Frozen Snapshot `.ZIP` (`SnapshotType`, `PeriodLabel`, `FilePath`, `Sha256Hash`, `FileSizeBytes`, hàng đợi `EXPIRED_AUTO_PENDING`). |

---

## 6. Tổng Kết Thực Thi Đợt Nâng Cấp (Waves 0–5: `DAS-00` → `DAS-15`)

Đợt nâng cấp được điều phối theo mô hình **Hybrid B** (dùng **CrossPact Cross-Model Review `Claude ↔ Codex`** cho các hạng mục P0/bảo mật/schema/core engine, kết hợp **AGY Direct** cho các hạng mục CRUD/UI và kiểm chứng `MSBuild` + `VSTest` thực tế):

| Wave | Task | Nội dung đã hoàn tất | Kênh chạy | Kiểm chứng tích lũy |
|---|---|---|---|---|
| **0** | `DAS-00` | Chuẩn hóa nhánh `staging` từ `v1.9.1` (`913da0c`), thiết lập quy tắc AI & `DISPATCH_BOARD.md`. | AGY Direct | Push `origin/staging` |
| **0** | `DAS-01` | Vá bảo mật P0: `BaseController` fail-closed + JWT claims, SQL whitelist `SyncDataDA`, gỡ hardcode Telegram Token (5 tệp) & FTP password (`deploy-ftp.ps1`). | CrossPact + AGY | 58/58 PASS |
| **0** | `DAS-02` | Xây `ISecretProtector` (AES-256-CBC + HMAC, `Mask`, `RedactText`) & nâng chuẩn PBKDF2-v2. | CrossPact (`codex` APPROVED) | 31 tests mới PASS |
| **1** | `DAS-03` | Viết `SQL_MultiProject_v2_Schema.sql` (12 bảng mới + mở rộng cột + backfill) & `SQL_MultiProject_v2_Rollback_Notes.md` + DTOs. | CrossPact + AGY | QA 260/260 PASS; chạy thử Local không mất `CD45` |
| **1** | `DAS-04` | Xây `ProjectValidityService` (6/12/24th, Grace 30d, Mode A), `ProjectAccessService` & `[RequireActiveProject]` (HTTP 401/403). | CrossPact v0.1.3 (`codex` APPROVED) | 120/120 PASS (53 tests mới) |
| **2** | `DAS-05` | Xây `ProjectManagementService`, `ControlProjectController`, `DuAnDA` v2 & đăng ký Autofac DI. | AGY Direct | 148/148 PASS (28 tests mới) |
| **2** | `DAS-06` | Xây `ApiRegistryService`, `ApiBase` (`content=metadata`, `TestConnection`, bỏ hardcode `2507`), `ApiController` Admin-only & mask token. | AGY Direct | 163/163 PASS (15 tests mới) |
| **2** | `DAS-07` | Xây `UserProjectAssignmentDA` (đồng bộ 2 chiều CSV), `UserDA` PBKDF2-v2, `UserController` chống IDOR & API ma trận phân quyền. | AGY Direct | 179/179 PASS (16 tests mới) |
| **3** | `DAS-08` | Single Scheduler `WebApp` IIS + `GlobalAutoSyncEnabled=false` DB + `sp_getapplock` + đóng băng `SyncApp` + Telegram theo dự án. | CrossPact v0.1.3 + AGY | 219/219 PASS (40 tests mới) |
| **3** | `DAS-09` | `IRedcapSyncHandlerFactory` (`CD45` zero-diff) + `GenericRedcapSyncHandler` (SHA-256, soft-delete/restore) + `GenericMetadataDqValidator`. | CrossPact + AGY | 281/281 PASS (40 tests mới + 4 live DB) |
| **3** | `DAS-10` | `ProjectLifecycleWatchdogJob` (07:00 hằng ngày, `sp_getapplock`) + cảnh báo `T-60/30/14/7/1` dedup + xếp hàng `EXPIRED_AUTO_PENDING`. | AGY Direct | 237/237 PASS (18 tests mới) |
| **4** | `DAS-11` | Gỡ hardcode `"CD45"` trên các controller/DA/`ReportExportService`, bổ sung `CityScopeMode`, `ProjectUnitResolver`, `MenuProjectFilterService`. | CrossPact + AGY | 323/323 PASS (42 tests mới) |
| **4** | `DAS-12` | Admin Console AlpineJS 4 tab đầu (`/ControlProject`: Portfolio, Wizard 4 bước, API/Drift/Dict/Sync, User Matrix + Import/Export Excel). | AGY Direct | 338/338 PASS |
| **4** | `DAS-13` | `GenericExplorerController` + UI (`/GenericExplorer`, Excel ≤5.000 dòng), Smart Project Switcher (`DAS_TAB_PROJECT`), Mode A Banner, Freshness Badge, Notification Center, trang `403 Forbidden`. | AGY Direct | 338/338 PASS (15 tests mới) |
| **5** | `DAS-14` | `ProjectArchiveService` (Frozen Snapshot ZIP 8 tệp + SHA-256 + PII Masking + chặn path-traversal), Audit Trail Viewer + Tab 5 `#archive`, `ScheduledReport` đa dự án. | AGY Direct | 345/345 PASS (7 tests mới) |
| **5** | `DAS-15` | Bộ 24 test `MultiProjectE2ESecurityMatrixTests` (cô lập `CD45`/`DEMO_P2`, Mode A, BOM/secret/migration guardrails) + `UAT_AND_GO_LIVE_CHECKLIST.md` + vá `ScheduledReportController`. | CrossPact + AGY | **369/369 PASS** (0 lỗi build) |

---

## 7. Danh Mục Điểm Cần Rà Soát & Quyết Định Trước Go-Live

Để buổi review của bạn đi thẳng vào quyết định hành động, dưới đây là toàn bộ những điểm còn mở được chia thành 3 nhóm rõ ràng:

### 7.1 Cần vá ngay trước khi chạy UAT giao diện (**Ưu tiên P1 — mới phát hiện khi rà code UI**)
Các bài test tự động 369/369 tập trung vào backend C#/.NET nên không chạy JavaScript trình duyệt. Khi rà soát trực tiếp tệp Razor để viết hướng dẫn sử dụng, đã phát hiện **3 lỗi lệch tên trường nhỏ**:
1. **Modal Gia hạn** ([Index.cshtml](../../WebApp/Views/ControlProject/Index.cshtml)): JS đang gửi `AddMonths` trong khi DTO `ProjectExtendRequest` nhận `AddedMonths` → bấm nút `+6/+12/+24 tháng` sẽ báo thiếu giá trị gia hạn nếu không chọn `NewEndDate`.
2. **Wizard Bước 3 & Modal Lưu API** ([Index.cshtml](../../WebApp/Views/ControlProject/Index.cshtml)): JS gửi `PlainToken` lên `/Api/SaveApi` trong khi DTO `ApiUpsertRequest` nhận `PlainTokenApi` → tạo API mới qua UI sẽ báo `TOKEN_REQUIRED` (riêng `/Api/TestConnection` dùng `plainToken` nên hoạt động bình thường).
3. **Chi tiết nhỏ UI:** `testWizardApi()` đọc `j.data.Message` thay vì `j.data.MessageRedacted`; menu trái [_MenuLeft.cshtml](../../WebApp/Views/Shared/_MenuLeft.cshtml) mới liệt kê 4 link nhanh (`#portfolio`, `#wizard`, `#api`, `#matrix`), nên bổ sung thêm link thứ 5 tới `#archive` (`Snapshot, Bàn giao & Audit`).

### 7.2 Hạng mục vận hành bắt buộc trước khi phát hành Production
- [ ] **Bảo mật máy chủ:** cập nhật `SecretMasterKeyBase64` (**sinh riêng cho Prod**, khác khóa Dev), `TelegramBotToken` mới (sau khi revoke token cũ tại `@BotFather`), `TelegramDefaultChatIds` vào `appSettings.config` trên IIS Dev & Prod; xác nhận đã đổi mật khẩu tài khoản FTP `Publisher` trên server `103.77.167.206`.
- [ ] **Phiên bản hiển thị:** cập nhật `version.json` từ `v1.9.1` lên **`v2.0.0`**.
- [ ] **UAT trên DEV (`BVTL_REPORTING_DEV`):** chạy đủ kịch bản [UAT_AND_GO_LIVE_CHECKLIST.md](./UAT_AND_GO_LIVE_CHECKLIST.md) (kiểm chứng `CD45` không hồi quy + khởi tạo & đồng bộ thử 1 dự án `DEMO_P2` thật + kiểm chứng Mode A & ma trận 403).
- [ ] **Hạ tầng IIS:** đặt AppPool `Start Mode = AlwaysRunning`, `Idle Time-out = 0`, Site `Preload Enabled = True`, cấp quyền ghi cho `App_Data/ProjectArchives` và **dừng hoàn toàn `SyncApp`**.
- [ ] **Chốt ngày hết hạn `CD45`:** sau khi chạy `SQL_MultiProject_v2_Schema.sql` trên Prod (đã Full Backup), cập nhật lại đúng ngày kết thúc hợp đồng thực tế của `CD45` (thay cho giá trị mặc định +12 tháng).
- [ ] **Merge & Release:** mở PR `staging` → `main` sau khi ký Sign-Off UAT.

### 7.3 Nợ kỹ thuật mức thấp (P2 — không chặn Go-Live, có thể làm ở `v2.0.1`)
- Tách nhánh `ProjectAccessMode.Admin` tường minh trong `RequireActiveProjectAttribute.GetBlockedErrorCode`.
- Tăng cường `SecretProtector.RedactText` cho chuỗi JSON có `\"`, giới hạn `iterations <= 1_000_000` trong `Encryptor.VerifyPassword`, và đưa prefix `"enc:v2:"` vào MAC input ở phiên bản khóa tương lai.
- Xử lý 2 cảnh báo console JS kế thừa từ bản cũ (`$(...).resizable` ở trang Login và `dataTables.bootstrap4.js` ở Layout).

---

## 8. Đề Xuất Lộ Trình Mở Rộng Sau Go-Live (`v2.1+`)

Sau khi `v2.0.0` vận hành ổn định trên Production, kiến trúc hiện tại đã mở sẵn nền móng cho **4 bước nâng cấp giá trị cao**:

1. **Dashboard Tổng quan Động cho Dự án `GENERIC_REDCAP`:** hiện trang chủ `/Home/Index` đang tối ưu riêng cho `CD45`. Ở `v2.1`, khi người dùng chọn dự án `GENERIC_REDCAP`, Dashboard sẽ tự hiển thị thẻ KPI động (tổng bản ghi, tỷ lệ Complete, phân bổ theo DAG/Đơn vị, xu hướng thu thập theo tuần/tháng, cảnh báo DQ).
2. **Trình Dựng Chỉ Số Không Cần Code (No-Code KPI Builder trên `REDCAP_INDICATOR_DEF`):** bảng `REDCAP_INDICATOR_DEF` đã tạo sẵn trong Schema v2 — chỉ cần bổ sung màn hình cho Admin tự định nghĩa công thức đếm, lọc và phân tổ chỉ số cho từng dự án mới mà không cần dev lập trình lại.
3. **Giao diện Quản trị Kênh Cảnh báo Telegram theo Dự án (`BVTL_DU_AN_NOTIFY_CFG`):** bổ sung mục cấu hình Chat ID và thời gian chống spam (`CooldownMinutes`) cho từng dự án ngay trên `/ControlProject` thay vì cấu hình trong SQL.
4. **Tích hợp Trang Hướng dẫn Sử dụng & Dọn dần UI Legacy:** gắn trực tiếp [USER_GUIDE.md](./USER_GUIDE.md) thành trang trợ giúp trong menu của WebApp, và tiếp tục chuyển đổi các màn hình cũ từ AngularJS 1.x sang AlpineJS/Bootstrap 5.

---

## 9. Bộ Hồ Sơ Đầy Đủ Phục Vụ Review

| Tài liệu | Đối tượng đọc | Đường dẫn trong repo `BVTL-X` |
|---|---|---|
| **Tổng quan Ý tưởng, Kiến trúc & Review (`v1.0` → `v2.0`)** *(tài liệu này)* | Chủ dự án, Quản lý chương trình, Kiến trúc sư | [PROJECT_OVERVIEW_AND_UPGRADE_REVIEW.md](./PROJECT_OVERVIEW_AND_UPGRADE_REVIEW.md) |
| **Hướng dẫn Sử dụng Hệ thống (Admin & User)** | Quản trị viên & Cán bộ dự án vận hành hằng ngày | [USER_GUIDE.md](./USER_GUIDE.md) |
| **Chỉ dẫn Vận hành Kỹ thuật & Xử lý Sự cố (SOP)** | Kỹ sư hạ tầng, DevOps, Quản trị IIS/SQL | [OPERATIONS_GUIDE.md](./OPERATIONS_GUIDE.md) |
| **Checklist UAT & Go-Live** | QA, Reviewer, Chủ dự án ký nghiệm thu | [UAT_AND_GO_LIVE_CHECKLIST.md](./UAT_AND_GO_LIVE_CHECKLIST.md) |
| **Bảng Điều phối & Nhật ký Waves 0–5** | Tech Lead / Điều phối phát triển | [DISPATCH_BOARD.md](./DISPATCH_BOARD.md) |
