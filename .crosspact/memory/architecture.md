# Architecture — Bảo vệ tương lai (BVTL-X / DAS)

## Stack & Thành phần chính
- **Runtime:** ASP.NET MVC 5.2.7, .NET Framework 4.7.2, EF6 (EDMX Database-First `BVTL_REPORTING.edmx`), SQL Server (`BVTL_REPORTING_DEV` / `BVTL_REPORTING_PROD`)
- **DI & Jobs:** Autofac (`WebApp/App_Start/AutofacConfig.cs`), Quartz.NET 3.0.7 (`WebApp/Services/ScheduleTasks/JobScheduler.cs` — **chủ sở hữu Scheduler duy nhất**)
- **UI & Report:** AlpineJS (màn hình mới), AngularJS (màn hình legacy), ClosedXML (Excel), RDLC (ReportViewer)
- **Tests:** MSTest (`BVTL.Tests/`, 194+ tests) — dùng `MSBuild.exe` + `vstest.console.exe`
- **Package manager:** `nuget` (ưu tiên `nuget.exe` tại root repo)
- **Branches:** Tích hợp `staging` (origin/staging) | Production bị khóa `main` | Release hiện hành `TUANTM_BVTL_V1.0` (`v1.9.1` @ `913da0c`)

## Ranh giới module & Quy ước
- `Model/` — Entities (EDMX `Model/Model/`) & ViewModels/DTOs (`Model/ModelExtend/`)
- `Common/` — Helpers, Encryptor, Attributes (`HasCredentialAttribute`), API clients (`ApiBase`)
- `Data/` — Interface (`Data/InterfaceDA/`) + Triển khai (`Data/Admin/`, `Data/API/`)
- `WebApp/` — MVC Controllers (`BaseController`), Services (`ScheduleTasks`, `Jobs`, Excel Builders), Views (`.cshtml`), JS (`WebApp/app/`)
- `SyncApp/` — **DEPRECATED** (giữ mã nguồn đối chiếu lịch sử, không dùng làm Scheduler chạy Production)
- `BVTL.Tests/` — Unit & Integration tests (dùng config DEV/Test, tuyệt đối không trỏ PROD)

## Kiến trúc đích Đa Dự Án (v2 — Đã chốt)
1. **Giữ nguyên 100% `CD45` (DreamH):** Mọi bảng `CD45_*`, `SP_CD45_*`, `BaoCaoChiSoCD45` không đổi hành vi.
2. **Dự án REDCap mới (Hybrid 3 tầng):** `REDCAP_RAW_RECORD` (Raw JSON Landing Zone) + `REDCAP_DATA_DICTIONARY` (`content=metadata`, Schema Drift, Generic DQ) + `GenericRedcapSyncHandler` (`OPENJSON` explorer / `REDCAP_INDICATOR_DEF` / optional report plugin).
3. **Hiệu lực dự án (6/12/24 tháng + Custom):** `Draft` → `Active` → `ExpiringSoon` → `GracePeriod` (30 ngày) → `Expired` (Read-Only + Frozen Snapshot + watermark + tùy chọn `MaskPiiAfterExpiry`) → `Archived` / `Suspended`.
4. **Phân quyền 3 tầng (Fail-Closed):** `BVTL_QT_NGUOI_DUNG_DU_AN` (`SuperAdmin` / `ProjectAdmin` / `Member`), giao thoa `MaDuAn ∩ CityCodes ∩ NhomTBH`, mặc định từ chối khi lỗi.
5. **Auto-Sync Scheduler:** Duy nhất `WebApp` (IIS) kèm `sp_getapplock`, cờ DB `GlobalAutoSyncEnabled` mặc định **`false`** (vẫn giữ `PeriodicReportExportJob`).
