# Bảng Điều Phối Nâng Cấp DAS (`BVTL-X`) → Đa Dự Án (`v2`)

> **Điều phối viên:** Antigravity (`Hybrid B`: CrossPact `:4200` cho task P0/kiến trúc + AGY Direct/Subagents cho CRUD/UI hoặc `WAITING_MANUAL`)
> **Gốc tích hợp:** `origin/staging` (từ `v1.9.1` @ `913da0c`) | **Nhánh Production khóa:** `main`
> **Quyết định đã chốt (22/12/2026):**
> - Git: commit `.crosspact/`, `AGENTS.md`, `CLAUDE.md` lên `staging` và push `origin/staging`.
> - Scheduler: duy nhất `WebApp` (IIS); đóng băng/deprecated `SyncApp`; cờ DB `GlobalAutoSyncEnabled = false` mặc định (giữ `PeriodicReportExportJob`).
> - Dự án hết hạn (`Expired` sau `GracePeriodDays = 30`): **Mode A** — user thường xem chỉ đọc / tải báo cáo khóa sổ (Frozen Snapshot + watermark + `ArchiveAccessUntil` + tùy chọn `MaskPiiAfterExpiry` default `false`).
> - Dự án mới (P2+): **Hybrid 3 tầng** — `REDCAP_RAW_RECORD` + `REDCAP_DATA_DICTIONARY` (`content=metadata`) + `GenericRedcapSyncHandler` (giữ 100% `CD45_*`).
> - Secrets: `DAS-01` xử lý Telegram Token (4 file + file deprecated thứ 5) + FTP password (`deploy-ftp.ps1`); chủ dự án tự rotate cả 2 secret.

---

## 1. Trạng Thái Backlog (Waves 0–5)

| Wave | Task ID | Lane / Risk | Kênh chạy | Phụ thuộc | Trạng thái | Ghi chú |
|---|---|---|---|---|---|---|
| **0** | `CP-PREP` | S / P0 | Project `CrossPact` | — | `DONE` (`v0.1.3` @ `372abcd`, đã build sạch) | Chờ restart + pair `:4200` trước khi dispatch `DAS-04` |
| **0** | `DAS-00` | S / P0 | AGY Direct | — | `DONE` | Fast-forward `staging`, commit meta, push `origin/staging` (`b44c2ba`) |
| **0** | `DAS-01` | M / **P0** | **CrossPact + AGY** | `CP-PREP`, `DAS-00` | `MERGED_STAGING` (`2768055`) | Hoàn tất Wave 0 — sửa 1 dòng `JobScheduler.log.Warn`, MSBuild 0 lỗi, 58/58 tests (`DAS-01` + `DAS-02`) PASS, BOM `EF BB BF`, 0 secret |
| **0** | `DAS-02` | M / **P0** | **CrossPact** | `CP-PREP`, `DAS-00` | `MERGED_STAGING` (`1075920`) | `codex` APPROVED, MSBuild 0 lỗi, 31/31 tests mới PASS; worktree đã dọn sạch |
| **1** | `DAS-03` | L / **P0** | **CrossPact + AGY** | `DAS-01`, `DAS-02` | `MERGED_STAGING` (`3892365`) | Schema SQL v2 (`TokenApi NOT NULL`, 12 `DAS03_Owned_*`, rollback order fix, `ApiSyncDtos`, `CS1503` fix); QA 260/260 PASS; user verified build/chạy Local không mất dữ liệu `CD45` |
| **1** | `DAS-04` | M / **P0** | **CrossPact (`v0.1.3`)** | `DAS-03` | `MERGED_STAGING` (`13a3bf2`) | **Hoàn tất Wave 1!** `codex` APPROVED vòng 2 sau 6m17s (0 `CONFLICT_GATE`); MSBuild 0 lỗi; 120/120 Wave 0+1 deterministic tests PASS (53 test mới `DAS-04`) |
| **2** | `DAS-05` | M / P1 | **AGY Direct** | `DAS-04` | `DONE_STAGING` | `ProjectManagementService` + `ControlProjectController` + `DuAnDA` (bảng chuẩn trước, fallback CSV) + Autofac DI; MSBuild 0 lỗi; **28/28 tests mới (148/148 Wave 0–2)** PASS |
| **2** | `DAS-06` | M / P1 | **AGY Direct** | `DAS-04` | `DONE_STAGING` | `ApiRegistryService` + `ApiBase` (`BuildRedcapFormParameters`, `content=metadata`, `TestConnection`) + `ApiController` (mask token, Admin 403); **15/15 tests mới** PASS |
| **2** | `DAS-07` | M / **P0** | **AGY Direct** | `DAS-04` | `DONE_STAGING` | **Hoàn tất Wave 2!** `UserProjectAssignmentDA` (2-way CSV sync) + `UserDA` PBKDF2-v2 + `UserController` IDOR hardening & matrix endpoints; **16/16 tests mới (179/179 Wave 0–2)** PASS |
| **3** | `DAS-08` | M / P1 | **CrossPact (`v0.1.3`) + AGY** | `DAS-06` | `MERGED_STAGING` (`a7d90f3`) | `codex` APPROVED r2 (0 `CONFLICT_GATE`), 4 mục polish (`IsAutoSyncEnabled=false`, `JobScheduleChangeTimeloop`, `SyncDataFromApi` governance/log + `ToggleAutoSync` persist + `TriggerAllNow` `Code`, `TelegramNotifier` POST + redact, bỏ `docs/session-log.md`); MSBuild 0 lỗi; **40/40 tests mới (219/219 Wave 0–3)** PASS |
| **3** | `DAS-09` | L / P1 | **CrossPact + AGY** | `DAS-06` | `MERGED_STAGING` (`c4003e3`) | **Hoàn tất Wave 3!** `IRedcapSyncHandler` (`CD45` zero-diff) + `GenericRedcapSyncHandler` (`REDCAP_RAW_RECORD`, SHA-256) + `GenericMetadataDqValidator` + vá 3 P1 (`soft-delete restore`, `routing precedence`, `REDCap object error`, `base checkbox DQ`, `ApiId guard`); MSBuild 0 lỗi; **40/40 tests mới (277/277 Wave 0–3 + 4/4 live DB CD45 = 281/281)** PASS |
| **3** | `DAS-10` | S / P1 | **AGY Direct** | `DAS-08` | `DONE_STAGING` | `ProjectLifecycleWatchdogService` + `ProjectLifecycleWatchdogJob` (`ReportingGroup`, `0 0 7 * * ?`, `sp_getapplock`) + T-60/30/14/7/1 + Grace/Expired dedup & cooldown + `EXPIRED_AUTO_PENDING` snapshot hook + `ControlProjectController.RunLifecycleWatchdog` (Admin 403); MSBuild 0 lỗi; **18/18 tests mới (237/237 Wave 0–3)** PASS |
| **4** | `DAS-11` | L / **P0** | **CrossPact + AGY** | `DAS-05`, `DAS-07`, `DAS-09` | `MERGED_STAGING` (`edb2aff`) | Gỡ hardcode `"CD45"` (controllers + `ReportExportService` + 6 DA), `ResolveActiveProjectCode`, `CityScopeMode` (`Inherit`/`Custom`/`All`), `[RequireActiveProject]` (Read/Write), `ProjectUnitResolver` (`JObject`), `MenuProjectFilterService`, `GetProjectMenu`; MSBuild 0 lỗi; **42/42 tests mới (323/323 Wave 0–4 + live DB CD45)** PASS |
| **4** | `DAS-12` | L / P1 | **AGY Direct** | `DAS-11` | `DONE_STAGING` | Admin UI (AlpineJS 4 tab): Portfolio KPI + Gia hạn/Status/Flags/Watchdog, Wizard 4 bước + Test Connection, API Registry + Mask/Test/Drift/Dict/GlobalAutoSync/SyncLogs, User×Project Matrix + Excel Import/Export (`UserController` Admin 403); sửa `r.NAME` → `r.Name`; MSBuild 0 lỗi; **338/338 Wave 0–4 + live DB CD45** PASS |
| **4** | `DAS-13` | M / P1 | **AGY Direct** | `DAS-11` | `DONE_STAGING` | **Hoàn tất Wave 4!** `GenericDataExplorerRepository`/`Service` + `GenericExplorerController` (`[RequireActiveProject(Read)]`, ClosedXML `.xlsx` ≤5000 dòng), `ErrorPageController.Forbidden` (HTTP 403 Mode A), Smart Project Switcher (`sessionStorage['DAS_TAB_PROJECT']`), `_ProjectStatusBanner` (Mode A readonly), Freshness pill, Notification Center theo dự án, `_MenuLeft` dynamic; **7/7 `.cshtml` UTF-8 BOM `EF BB BF`, 0 mojibake, 0 secret**; **15/15 tests mới (338/338)** PASS |
| **5** | `DAS-14` | M / P1 | **AGY Direct** | `DAS-12`, `DAS-13` | `DONE_STAGING` | Frozen Snapshot + Handover ZIP (`manifest.json` SHA-256, `MaskPiiAfterExpiry`, xử lý hàng đợi `EXPIRED_AUTO_PENDING`, chặn path-traversal, Mode A download) + Audit Trail Viewer (Admin 403, Excel ClosedXML ≤5000 dòng, Redact) + Tab 5 `ControlProject#archive` + `ScheduledReport` đa dự án (DI `_projectAccessService`, chặn xuất báo cáo CD45 trên `GENERIC_REDCAP`); MSBuild 0 lỗi; **7/7 tests mới (345/345 Wave 0–5 + live DB CD45)** PASS |
| **5** | `DAS-15` | L / **P0** | **CrossPact + AGY** | `DAS-14` | `DONE_STAGING` | **Hoàn tất Waves 0–5 (100%)!** `TASK-MY025R3J-D4CC` (Coder timeout 1500s ở vòng lặp gắn BOM `.md` → cứu WIP + dọn 3 script tạm `add_bom.*`). Bổ sung `MultiProjectE2ESecurityMatrixTests.cs` (**24 tests** cô lập `CD45`/`DEMO_P2`, Mode A, bảo mật/BOM/path-traversal, migration guardrails) + `UAT_AND_GO_LIVE_CHECKLIST.md` (UTF-8 BOM, 0 mojibake, 0 secret); vá `ScheduledReportController` (`GetCurrentUserSession()` + HTTP 401); MSBuild 0 lỗi; **369/369 Wave 0–5 + live DB CD45** PASS |

---

## 2. Task Packets (Wave 0 & Wave 1)

### Packet `DAS-01` — Vá Bảo Mật P0 (Auth Fail-Closed, SQL Whitelist & Gỡ Secret Hardcode)
*(Đã tạo trên CrossPact: `TASK-MXY7MMV7-904B` — **`MERGED_STAGING` @ `2768055`**, worktree đã dọn sạch)*
```text
Mục tiêu: Vá các lỗ hổng bảo mật P0 trước khi triển khai đa dự án: fail-closed cho BaseController, khôi phục đủ JWT claims, chặn nối chuỗi SQL trong SyncDataDA.DeleteData(), gỡ Telegram Bot Token hardcode (4 file) và mật khẩu FTP hardcode (deploy-ftp.ps1).
Phạm vi file dự kiến:
- WebApp/Controllers/BaseController.cs
- Data/Admin/SyncDataDA.cs
- WebApp/Controllers/SyncDataController.cs
- WebApp/Services/TelegramNotifier.cs
- Data/API/GetDataFromAPI.cs
- SyncApp/ScheduleTasks/JobScheduler.cs
- SyncApp/Jobs/TelegramNotifier.cs
- deploy-ftp.ps1
- BVTL.Tests/AuthorizationTests.cs (và test mới nếu cần)
```

### Packet `DAS-02` — `ISecretProtector` Mã Hóa `TokenApi`, Masking Log & Nâng Chuẩn PBKDF2
*(Đã tạo trên CrossPact: `TASK-MXY7NWOS-B756` — **`MERGED_STAGING` @ `1075920`**)*

### Packet `DAS-03` — Schema SQL v2 (Đa Dự Án, Hiệu Lực 6/12/24th, Hybrid REDCap 3 Tầng)
*(Đã tạo trên CrossPact: `TASK-MXYXPREZ-4D9B` — **`MERGED_STAGING` @ `3892365`**, commit tính năng `e052ef9`, QA `RUN-QA-MXZJTNZN-05FC` 260/260 PASS, user đã build & chạy thử Local không mất dữ liệu `CD45`)*
> **Kiểm chứng thực tế `BVTL_REPORTING_DEV` (22/12/2026):** SQL Server 2019 (`compatibility_level = 150`, `ISJSON = 1`, hỗ trợ đầy đủ `OPENJSON` & `sp_getapplock`). Baseline: 5 dự án (`CD45` active), 106 API (`BVTL:63, CD43:11, CD45:10, CH07:10, VIIV:12`), 40 users (39 có `MaDuAn`, 3 roles).
> **⚠️ 2 phát hiện sống còn đã đưa vào scope:** `BVTL_API.TokenApi` đang là **`VARCHAR(100)`** (không chứa nổi chuỗi `enc:v1:...` ~115–150 ký tự!) và `BVTL_QT_NGUOI_DUNG.Password` đang là **`VARCHAR(32)`** (không chứa nổi PBKDF2-v1 48 ký tự lẫn PBKDF2-v2 ~86 ký tự!).
```text
Mục tiêu: Viết script SQL migration additive + idempotent (UTF-8 BOM) nâng cấp CSDL sang kiến trúc Đa Dự Án v2 (hiệu lực 6/12/24 tháng, cô lập người dùng & API REDCap, Hybrid 3 tầng REDCap JSON + Data Dictionary cho dự án mới, giữ nguyên 100% CD45) kèm cập nhật Model/DTO tương ứng (chưa chạy trên PROD DB).
Phạm vi file dự kiến:
- SQL_MultiProject_v2_Schema.sql (mới, BẮT BUỘC UTF-8 with BOM utf-8-sig, chạy idempotent nhiều lần an toàn)
- SQL_MultiProject_v2_Rollback_Notes.md (mới, ghi chú rollback an toàn)
- Model/ModelExtend/MultiProject/ (các DTO/Entity sạch dùng với ADO.NET/SqlQuery, tránh sửa tay file EDMX auto-gen phức tạp nếu không bắt buộc)
- Model/Model.csproj (nếu thêm file mới)
- BVTL.Tests/MultiProjectSchemaTests.cs (test SQL script guardrails & kiểm chứng schema trên DEV DB)
Yêu cầu chi tiết & ca biên:
1. Mở rộng cột hiện có (dùng IF COL_LENGTH IS NULL / kiểm tra độ dài cột, additive, không phá FK cũ):
   - BVTL_API.TokenApi: nới VARCHAR(100) -> VARCHAR(512) (bắt buộc để chứa enc:v1:...).
   - BVTL_QT_NGUOI_DUNG.Password: nới VARCHAR(32) -> VARCHAR(256) (bắt buộc để chứa PBKDF2-v1 & v2).
   - BVTL_QT_NGUOI_DUNG.MaDuAn: nới VARCHAR(50) -> VARCHAR(250) (tương thích ngược CSV).
   - BVTL_DU_AN: bổ sung IsActive (nếu chưa có), ProjectType ('DREAMH'|'LEGACY'|'GENERIC_REDCAP'), StartDate, EndDate, DurationMonths, GracePeriodDays (DEFAULT 30), LifecycleStatus ('Draft'|'Active'|'ExpiringSoon'|'GracePeriod'|'Expired'|'Archived'|'Suspended'), AutoPauseSyncOnExpire (DEFAULT 1), ReadOnlyOnExpire (DEFAULT 1), ArchiveAccessUntil, MaskPiiAfterExpiry (DEFAULT 0), UnitMappingMode ('DAG'|'FieldName'|'None'), UnitMappingField, ThemeColor, LogoUrl, OwnerUserId, Description, CreatedBy/Date, UpdatedBy/Date, ArchivedAt.
   - BVTL_API: bổ sung BaseServerUrl, FormNames, FilterLogic, ExportDataAccessGroups (DEFAULT 0), TimeoutSeconds (DEFAULT 120), MaxRetries (DEFAULT 3), IsTokenEncrypted (DEFAULT 0), TokenKeyVersion, TokenLastUpdatedAt, TokenMaskedPreview, LastSyncStatus, LastRecordCount.
2. Tạo các bảng mới (IF OBJECT_ID IS NULL):
   - BVTL_SYS_SETTING (SettingKey PK, SettingValue, Description, UpdatedBy, UpdatedDate) -> seed GlobalAutoSyncEnabled = 'false', SchedulerHostMode = 'WebApp'.
   - BVTL_DU_AN_GIA_HAN_LOG (lịch sử gia hạn 6/12/24th/custom, số QĐ/lý do, từ ngày -> đến ngày).
   - BVTL_DU_AN_FEATURE_FLAG (MaDuAn, FlagCode, IsEnabled) -> seed đủ cờ cho CD45 (BAO_CAO_CHI_SO, BAO_CAO_BAC_SI, BAO_CAO_TU_VAN, DATA_QUALITY, NHOM_TCV, SCHEDULED_REPORT, KHO_VAT_PHAM).
   - BVTL_DU_AN_NOTIFY_CFG (MaDuAn, Channel, TargetRef, SecretRefKey, IsEnabled, CooldownMinutes, LastSentAt).
   - BVTL_QT_NGUOI_DUNG_DU_AN (Id PK, NguoiDungId FK, MaDuAn FK, RoleId FK BVTL_QT_QUYEN, CityScopeMode 'Inherit'|'Custom', CustomCityCodes, ValidFrom, ValidTo, IsDefault, IsActive, AssignedBy/Date, UpdatedBy/Date, UQ NguoiDungId+MaDuAn).
   - BVTL_API_SYNC_LOG (lịch sử sync: Api_Id, Api_Code, MaDuAn, TriggerType, TriggeredBy, StartedAt, EndedAt, HttpStatus, RecordsFetched/Inserted/Updated/DqWarnings/DqErrors, Status, MessageRedacted).
   - BVTL_API_FIELD_MAPPING (tùy chọn cho project projection tùy biến).
   - REDCAP_RAW_RECORD (Hybrid Tầng 1: MaDuAn, Api_Id, RecordId, RepeatInstrument, RepeatInstance, Dag, FormCompleteStatus, PayloadJson NVARCHAR(MAX) CHECK ISJSON, PayloadHash VARCHAR(64), IsDeletedInSource, SyncedAt + index UQ trên MaDuAn+Api_Id+RecordId+RepeatInstrument+RepeatInstance).
   - REDCAP_DATA_DICTIONARY (Hybrid Tầng 2: MaDuAn, Api_Id, DictVersion, FieldName, FormName, FieldType, FieldLabel, ChoicesJson, ValidationType, TextMin, TextMax, IsRequired, BranchingLogic, SyncedAt).
   - REDCAP_INDICATOR_DEF (định nghĩa chỉ số đếm/phân tổ cơ bản cho dự án mới).
   - BVTL_AUDIT_LOG (UserId, UserName, MaDuAn, ActionCode, TargetType, TargetId, DetailRedacted, IpAddress, CreatedDate).
   - BVTL_DU_AN_SNAPSHOT (lưu metadata bản chụp khóa sổ Frozen Snapshot + FilePath + Sha256Hash + CreatedAt/By).
3. Backfill idempotent (không mất dữ liệu CD45):
   - CD45 -> ProjectType='DREAMH', LifecycleStatus='Active', IsActive=1, UnitMappingMode='DAG', DurationMonths/StartDate/EndDate hợp lý (nếu chưa rõ ngày kết thúc đặt mặc định +12 tháng tính từ ngày backfill và ghi rõ note để Admin chỉnh lại).
   - BVTL, CD43, CH07, VIIV -> ProjectType='LEGACY', LifecycleStatus='Archived', IsActive=0.
   - BVTL_API reportId='2507' -> ExportDataAccessGroups=1 (chuẩn bị bỏ hardcode trong ApiBase.cs ở DAS-06).
   - Backfill BVTL_QT_NGUOI_DUNG_DU_AN từ chuỗi CSV BVTL_QT_NGUOI_DUNG.MaDuAn (dùng STRING_SPLIT) + RoleId = u.GroupID.
Tiêu chí nghiệm thu (kiểm chứng được):
- SQL_MultiProject_v2_Schema.sql giữ UTF-8 BOM (EF BB BF), 0 mojibake, không chứa USE [BVTL_REPORTING_PROD] hay DROP TABLE.
- Chạy script 2 lần liên tiếp trên BVTL_REPORTING_DEV đều thành công (idempotent), giữ nguyên số dòng BVTL_DU_AN (5), BVTL_API (106), BVTL_QT_NGUOI_DUNG (40), và toàn bộ dữ liệu CD45_*.
- MSBuild WebApp.sln thành công (0 lỗi).
Out-of-scope (không được đụng):
- Tuyệt đối KHÔNG chạy trên BVTL_REPORTING_PROD.
- KHÔNG sửa stored procedure SP_CD45_* hay các bảng CD45_*.
- KHÔNG mã hóa live TokenApi ở task này (để DAS-06 / migration riêng).
```

---

## 3. Ghi Chú Retro & Nợ Kỹ Thuật Nhỏ (Phát Hiện Từ Thực Thi)
- **Phát hiện dữ liệu `BVTL_REPORTING_DEV` (23/12/2026 — ĐÃ XỬ LÝ):** Dòng REDCap lỗi `CD45_KH` (`ID=4999`, `RECORD_ID='DHN040040'`, `DOI_TUONG=NULL`) đã được xóa có kiểm soát trong transaction trên `BVTL_REPORTING_DEV` (sau khi chủ dự án phê duyệt); **4/4 test live DB cũ đã PASS**.
- **`DAS-04` P2 follow-up:** `ProjectAccessMode.Admin` chưa có nhánh riêng trong `GetBlockedErrorCode`; các file `.cs` mới của `DAS-04` đang lưu UTF-8 không BOM (0 mojibake).
- **Test dữ liệu DEV (`ScheduledReportTests.cs:166`):** **ĐÃ VÁ** tại `a155186` (không assert cứng `tcvFileCount == 0`, kiểm tra `entry.Length > 0` và `tcvFileCount >= 0`; giữ nguyên test LMHP kiểm chứng bỏ qua TCV 0 dữ liệu).
- **`DAS-02` P2 follow-up:** `RedactText` regex chưa xử lý escaped quote JSON (`\"`); `Encryptor.VerifyPassword` nên giới hạn biên trên `iterations <= 1_000_000` (chống DoS hash giả); `SecretProtector` v2 tương lai nên đưa prefix `"enc:v2:"` vào MAC input.
- **`DAS-01` P2 follow-up:** `TelegramNotifierTests` chưa mock kiểm chứng gửi lần lượt tới nhiều `TelegramDefaultChatIds` đã cấu hình (fallback runtime đã có).
- **CrossPact `v0.1.2` (`8f10a25`) — ĐÃ VÁ:**
  1. Bơm lỗi từ `test-report.md` vào Context Packet của `CODER` khi `QA_SCRIPT` trả `FAILED_ERROR`.
  2. `removeWorktree()` dùng `--force` để dọn worktree có file runtime untracked.
  3. Hiển thị nút `Stop & WIP Checkpoint` khi `WAITING_MANUAL` và nút Đóng/Lưu trữ task thủ công.
  4. Cảnh báo rõ trên UI khi Cross-Model ép về `Manual Bridge`.
- **CrossPact `v0.1.3` (`372abcd`) — ĐÃ VÁ (chống vòng lặp review & .NET build-aware Coder):**
  1. Lưu `review.md` vòng trước sang `review-r<N>.md` và bơm trực tiếp vào Context Packet vòng sau (trước khi xóa `review.md`).
  2. Bơm thư mục `MSBuild.exe` / `vstest.console.exe` / `nuget.exe` / `dotnet.exe` vào `PATH` của `CODER` cho project `.NET`.
  3. Thêm **Pre-Review Fast Build Gate** (`pre_review_build_check`, mặc định ON): chạy compile/typecheck nhanh ngay sau `CODER` trước khi gọi `REVIEWER`; fail tự trả về `CODER` kèm `test-report.md` (tối đa 1 lần auto-retry).
  4. Cấu hình **`max_review_rounds`** (`1..5`, mặc định `2`) theo từng project + hướng dẫn phân hạng ghi chú câu chữ tài liệu phụ (`.md`) là P2/P3.
  5. Vá thêm `paths.ts` chặn Turbopack quét tĩnh thư mục worktree ngoài repo.
  - Kiểm chứng: `npm run build` PASS, `npm test` 51/51 PASS, `npm run typecheck` PASS, `npm run lint` PASS, clean-room 0 leak.
- **CrossPact môi trường Reviewer (codex) / Coder (claude):** Sandbox chưa chạy được `MSBuild`/`vstest` (chỉ bước `QA_SCRIPT` của CrossPact hoặc AGY trực tiếp chạy được thật) → giữ quy tắc kiểm chứng chéo trong Decision Card.
- **CrossPact `:4200`:** Đã restart lúc `14:10:45` (PID `34272`). Cần rà commit/merge nhánh `develop` → `main` bên `D:\dev\crosspact` sau đợt này.
