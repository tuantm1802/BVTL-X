# Bảng Điều Phối Nâng Cấp DAS (`BVTL-X`) → Đa Dự Án (`v2`)

> **Điều phối viên:** Antigravity (`Hybrid B`: CrossPact `:4200` cho task P0/kiến trúc + AGY Direct/Subagents cho CRUD/UI hoặc `WAITING_MANUAL`)
> **Gốc tích hợp:** `origin/staging` (từ `v1.9.1` @ `913da0c`) | **Nhánh Production khóa:** `main`
> **Quyết định đã chốt (22/12/2026):**
> - Git: commit `.crosspact/`, `AGENTS.md`, `CLAUDE.md` lên `staging` và push `origin/staging`.
> - Scheduler: duy nhất `WebApp` (IIS); đóng băng/deprecated `SyncApp`; cờ DB `GlobalAutoSyncEnabled = false` mặc định (giữ `PeriodicReportExportJob`).
> - Dự án hết hạn (`Expired` sau `GracePeriodDays = 30`): **Mode A** — user thường xem chỉ đọc / tải báo cáo khóa sổ (Frozen Snapshot + watermark + `ArchiveAccessUntil` + tùy chọn `MaskPiiAfterExpiry` default `false`).
> - Dự án mới (P2+): **Hybrid 3 tầng** — `REDCAP_RAW_RECORD` + `REDCAP_DATA_DICTIONARY` (`content=metadata`) + `GenericRedcapSyncHandler` (giữ 100% `CD45_*`).
> - Secrets: `DAS-01` xử lý Telegram Token (4 file) + FTP password (`deploy-ftp.ps1`); chủ dự án tự rotate cả 2 secret.

---

## 1. Trạng Thái Backlog (Waves 0–5)

| Wave | Task ID | Lane / Risk | Kênh chạy | Phụ thuộc | Trạng thái | Ghi chú |
|---|---|---|---|---|---|---|
| **0** | `CP-PREP` | S / P0 | Project `CrossPact` | — | `IN_PROGRESS` | Chờ merge `v0.1.1` (`:4201`) → `main` & restart `:4200` |
| **0** | `DAS-00` | S / P0 | AGY Direct | — | `DONE` | Fast-forward `staging`, commit meta, push `origin/staging`, verify Hash config DEV & Toolchain |
| **0** | `DAS-01` | M / **P0** | **CrossPact** | `CP-PREP`, `DAS-00` | `READY_TO_DISPATCH` | Task Packet bên dưới |
| **0** | `DAS-02` | M / **P0** | **CrossPact** | `CP-PREP`, `DAS-00` | `READY_TO_DISPATCH` | Có thể chạy song song `DAS-01` |
| **1** | `DAS-03` | L / **P0** | **CrossPact** | `DAS-01`, `DAS-02` | `TODO` | Schema SQL v2 + `REDCAP_RAW_RECORD` + `REDCAP_DATA_DICTIONARY` + `BVTL_QT_NGUOI_DUNG_DU_AN` + `BVTL_DU_AN_GIA_HAN_LOG` + `BVTL_API_SYNC_LOG` + `BVTL_AUDIT_LOG` + `BVTL_SYS_SETTING` (`GlobalAutoSyncEnabled=false`) |
| **1** | `DAS-04` | M / **P0** | **CrossPact** | `DAS-03` | `TODO` | `IProjectValidityService` + `IProjectAccessService` + `[RequireActiveProject]` + unit tests |
| **2** | `DAS-05` | M / P1 | AGY Direct / CP | `DAS-04` | `TODO` | `ControlProjectController` + `DuAnDA` (CRUD, gói 6/12/24th, gia hạn, tạm dừng, Archive, `MaskPiiAfterExpiry`, `ArchiveAccessUntil`, Feature Flags) |
| **2** | `DAS-06` | M / P1 | AGY Direct / CP | `DAS-04` | `TODO` | `ApiController` + `ApiDA` + `ApiBase` (CRUD, mask token, `TestConnection`, `content=metadata` / Schema Drift, bỏ hardcode `2507`) |
| **2** | `DAS-07` | M / **P0** | **CrossPact** | `DAS-04` | `TODO` | `UserDA` + `UserController` sang `BVTL_QT_NGUOI_DUNG_DU_AN` (sync 2 chiều CSV, role riêng theo dự án, `ValidFrom/To`, chống IDOR) |
| **3** | `DAS-08` | M / P1 | **CrossPact** | `DAS-06` | `TODO` | `WebApp` Scheduler duy nhất (`GlobalAutoSyncEnabled=false` DB + `sp_getapplock` + `IsProjectSyncAllowed` + `BVTL_API_SYNC_LOG` + deprecate `SyncApp` khỏi build mặc định + notify routing theo dự án) |
| **3** | `DAS-09` | L / P1 | **CrossPact** | `DAS-06` | `TODO` | `IRedcapSyncHandler` (`CD45DreamhSyncHandler` giữ 100%, `LegacySyncHandler`, `GenericRedcapSyncHandler` → `REDCAP_RAW_RECORD` + `REDCAP_DATA_DICTIONARY` + Generic Metadata DQ) |
| **3** | `DAS-10` | S / P1 | AGY Direct / CP | `DAS-08` | `TODO` | Daily Lifecycle Watchdog Job (T-60/30/14/7/1 + Frozen Snapshot trigger khi `Expired`) |
| **4** | `DAS-11` | L / **P0** | **CrossPact** | `DAS-05`, `DAS-07`, `DAS-09` | `TODO` | Gỡ hardcode `"CD45"` (14 file), áp `ScopeProjectCodeFilter`, `UnitMappingMode` (`DAG`/`FieldName`/`None`), lọc menu theo `TEN_DU_AN` + Feature Flags |
| **4** | `DAS-12` | L / P1 | AGY Direct / CP | `DAS-11` | `TODO` | Admin UI (AlpineJS): Portfolio Dashboard, Wizard 4 bước, Project/Renewal, API Registry + Test/Drift/Data Dictionary, User×Project Matrix + Excel Import/Export |
| **4** | `DAS-13` | M / P1 | AGY Direct / CP | `DAS-11` | `TODO` | End-User UI: Smart Project Switcher (màu/logo + project lock per-tab), Countdown/Read-Only Expired Banner, Data Freshness Badge, Generic Table/Excel Explorer, Notification Center theo dự án |
| **5** | `DAS-14` | M / P1 | AGY Direct / CP | `DAS-12`, `DAS-13` | `TODO` | Frozen Snapshot + Archive Handover ZIP + Audit Trail Viewer + `ScheduledReport` đa dự án |
| **5** | `DAS-15` | L / **P0** | **CrossPact** | `DAS-14` | `TODO` | E2E / Security test matrix (`CD45` + `DEMO_P2` generic schema), dry-run migration `DEV DB`, full MSTest regression + UAT checklist |

---

## 2. Task Packets Sẵn Sàng Cho Wave 0 (Copy-Paste vào CrossPact `:4200`)

### Packet `DAS-01` — Vá Bảo Mật P0 (Auth Fail-Closed, SQL Whitelist & Gỡ Secret Hardcode)
```text
Mục tiêu: Vá các lỗ hổng bảo mật P0 trước khi triển khai đa dự án: fail-closed cho BaseController, khôi phục đủ JWT claims, chặn nối chuỗi SQL trong SyncDataDA.DeleteData(), gỡ Telegram Bot Token hardcode (4 file) và mật khẩu FTP hardcode (deploy-ftp.ps1).
Phạm vi file dự kiến:
- WebApp/Controllers/BaseController.cs
- Data/Admin/SyncDataDA.cs
- WebApp/Controllers/SyncDataController.cs
- WebApp/Services/TelegramNotifier.cs
- Data/API/GetDataFromAPI.cs
- SyncApp/ScheduleTasks/JobScheduler.cs
- deploy-ftp.ps1
- BVTL.Tests/AuthorizationTests.cs (và test mới nếu cần)
Yêu cầu chi tiết & ca biên:
- BaseController.IsCurrentUserAdmin(): đổi catch { return true; } thành catch { return false; } (giữ Unit Test fallback rõ ràng nhưng không fail-open khi HttpContext tồn tại).
- BaseController.OnActionExecuting (nhánh restore từ cookie UserToken): nạp đủ IsAdmin, GroupId, CityCodes, MaDuAn vào UserLogin session.
- Chưa ép cứng menu check cho toàn bộ controller ngoài User trong task này (chỉ lập TODO/allowlist comment rõ ràng để tránh chặn nhầm endpoint AJAX hiện hành).
- SyncDataDA.DeleteData(string tableName): bắt buộc validate theo whitelist Regex + allowlist bảng an toàn (hoặc đánh dấu Obsolete/chặn bảng hệ thống) và ghi log rõ; không nối chuỗi tự do.
- Gỡ literal Telegram Bot Token khỏi 4 file trên và chuyển sang đọc ConfigurationManager.AppSettings["TelegramBotToken"] / ["TelegramDefaultChatIds"]; nếu thiếu config thì log warn và bỏ qua an toàn (không crash sync).
- Gỡ literal mật khẩu FTP khỏi deploy-ftp.ps1: đọc từ $env:BVTL_FTP_PASS (bắt buộc truyền hoặc biến môi trường), giữ UTF-8 BOM (utf-8-sig) cho file .ps1.
- Kiểm tra SyncDataController: thêm kiểm tra quyền IsAdmin/session hợp lệ cho TriggerJobNow, SyncDataFromApi, GetSchedulerStatus (tránh user thường xem/trigger job dự án khác).
Tiêu chí nghiệm thu (kiểm chứng được):
- MSBuild WebApp.sln thành công (0 lỗi).
- vstest.console.exe chạy pass AuthorizationTests, LoginGuardTests và các unit test mới cho IsCurrentUserAdmin fail-closed, SyncDataDA whitelist, Telegram config missing fallback.
- Quét repo không còn literal Telegram Bot Token cũ hay FTP password cũ trong 7 file đã sửa; deploy-ftp.ps1 giữ đúng BOM EF BB BF.
Out-of-scope (không được đụng):
- Không thay đổi schema SQL Server hay EDMX.
- Không đọc/sửa/commit connectionStrings.config hay appSettings.config.
- Không sửa logic báo cáo CD45_* hoặc tạo bảng mới.
```

### Packet `DAS-02` — `ISecretProtector` Mã Hóa `TokenApi`, Masking Log & Nâng Chuẩn PBKDF2
```text
Mục tiêu: Xây tiện ích mã hóa/giải mã an toàn (ISecretProtector) để bảo vệ TokenApi REDCap trong CSDL, helper che giấu secret trong log/JSON, và nâng số vòng lặp PBKDF2 cho hash mật khẩu mới mà vẫn tương thích ngược 100% hash cũ.
Phạm vi file dự kiến:
- Common/ICommon/ISecretProtector.cs (mới)
- Common/Common/SecretProtector.cs (mới)
- Common/Common/Encryptor.cs
- Common/Common.csproj
- BVTL.Tests/EncryptorTests.cs
- BVTL.Tests/BVTL.Tests.csproj
Yêu cầu chi tiết & ca biên:
- ISecretProtector: Protect(plaintext, out keyVersion), Unprotect(ciphertext, keyVersion), Mask(secret) (VD: "••••A1B2", chuỗi ngắn trả "••••"), RedactText(input) (che token/password/Bearer/token=... trong log).
- Hỗ trợ mã hóa xác thực tương thích .NET Framework 4.7.2 (AES-256-CBC + HMAC-SHA256 Encrypt-then-MAC hoặc DPAPI fallback cấu hình rõ ràng), master key đọc từ AppSettings["SecretMasterKeyBase64"] (không hardcode key thật!). Hỗ trợ prefix version (VD: "enc:v1:...") để nhận diện chuỗi đã mã hóa vs chuỗi rõ cũ trong giai đoạn migration.
- Khi thiếu key hoặc dữ liệu hỏng/bị chỉnh sửa (HMAC mismatch): fail rõ ràng (throw CryptographicException hoặc InvalidOperationException có thông điệp sạch, không lộ key/plaintext).
- Encryptor.HashPassword(): hash mật khẩu mới dùng định dạng có version prefix (VD: "$pbkdf2-v2$100000$...") với ≥ 100.000 iterations; VerifyPassword() vẫn xác minh đúng cả format cũ (36 bytes Base64 10.000 vòng) lẫn MD5 cũ để zero-downtime.
- Khai báo đầy đủ file mới vào Common.csproj và BVTL.Tests.csproj.
Tiêu chí nghiệm thu (kiểm chứng được):
- MSBuild WebApp.sln thành công (0 lỗi).
- vstest.console.exe pass toàn bộ EncryptorTests (bao gồm round-trip encrypt/decrypt, tamper detection, wrong key, masking edge cases, verify password cả 3 format MD5 / PBKDF2-v1 / PBKDF2-v2).
Out-of-scope (không được đụng):
- Không sửa schema SQL hay mã hóa dữ liệu live trong DB ở task này (sẽ chạy ở Wave 1/2).
- Không sửa BaseController, LoginController, UserDA hay ApiController.
```
