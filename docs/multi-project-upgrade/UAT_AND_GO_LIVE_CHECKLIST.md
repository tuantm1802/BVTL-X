# UAT va Go-Live Checklist — Nang cap Da Du An DAS (Waves 0-5)

> **Phien ban:** DAS-15 | **Nhanh:** staging @ `70f619c` | **Ngay:** 2026-12-23
> **Moi truong kiem thu:** BVTL_REPORTING_DEV (SQL Server 2019, compatibility level 150)
> **TUYET DOI KHONG su dung checklist nay tren BVTL_REPORTING_PROD.**

---

## 1. Pham vi & Moi truong

| Hang muc | Gia tri |
|---|---|
| Nhanh nguon | staging @ `70f619c` |
| DB kiem thu | BVTL_REPORTING_DEV (SQL Server 2019) |
| DB san xuat | BVTL_REPORTING_PROD **(KHONG CHAM)** |
| Du an thu 1 | CD45 — DREAMH (ProjectType=DREAMH, LifecycleStatus=Active) |
| Du an thu 2 | DEMO_P2 — GENERIC_REDCAP (REDCap Hybrid 3 tang) |
| Script migration | SQL_MultiProject_v2_Schema.sql |
| Rollback notes | SQL_MultiProject_v2_Rollback_Notes.md |

---

## 2. Dry-Run Migration (Thu cong — KHONG tu dong hoa)

> Khong chay `Update-Database` hay `database update`. Mo SSMS, ket noi DEV, chay bang tay.

### 2.1 Dieu kien tien quyet

- [ ] Xac nhan chuoi ket noi tro toi BVTL_REPORTING_DEV (khong phai PROD)
- [ ] Backup BVTL_REPORTING_DEV (khuyen nghi truoc moi dry-run)
- [ ] File SQL_MultiProject_v2_Schema.sql: kiem tra 3 byte dau = EF BB BF (UTF-8 BOM)

### 2.2 Chay lan 1

1. Mo SSMS -> ket noi BVTL_REPORTING_DEV
2. File > Open > SQL_MultiProject_v2_Schema.sql
3. Nhan F5 chay toan bo script

Ky vong output dau tien:
```
S0 Safety guard: DB = BVTL_REPORTING_DEV -- OK
```

- [ ] Lan 1 chay khong co loi
- [ ] Output dau tien xac nhan DB la DEV (khong phai PROD)

### 2.3 Kiem tra row count sau lan 1

```sql
SELECT 'BVTL_DU_AN' tbl, COUNT(*) cnt FROM BVTL_DU_AN
UNION ALL SELECT 'BVTL_API', COUNT(*) FROM BVTL_API
UNION ALL SELECT 'BVTL_QT_NGUOI_DUNG', COUNT(*) FROM BVTL_QT_NGUOI_DUNG;
```

| Bang | Row count ky vong |
|---|---|
| BVTL_DU_AN | 5 |
| BVTL_API | 106 |
| BVTL_QT_NGUOI_DUNG | 40 |
| CD45_* (tat ca bang) | Khong doi (100%) |

- [ ] BVTL_DU_AN = 5
- [ ] BVTL_API = 106
- [ ] BVTL_QT_NGUOI_DUNG = 40
- [ ] Toan bo bang CD45_* giu nguyen so luong ban ghi

### 2.4 Chay lan 2 — Idempotency

Chay lai F5 lan 2 tren cung phien SSMS (hoac mo lai file).

- [ ] Lan 2 khong co loi (khong co "object already exists", "column already exists")
- [ ] Row count giu nguyen nhu sau lan 1

### 2.5 Kiem tra PROD guard (tuy chon, tren moi truong test co DB ten chua "PROD")

Neu co DB test ten la `BVTL_REPORTING_PROD_TEST`:
- Ky vong: RAISERROR duoc raise, batch dung lai, khong co thay doi nao.
- [ ] (N/A neu khong co moi truong test ten PROD)

---

## 3. UAT CD45 (DREAMH) — Khong thay doi hanh vi hien tai

Muc tieu: xac nhan nang cap da du an KHONG pha vo chuc nang hien co cua CD45.

- [ ] Dang nhap bang tai khoan user CD45 thanh cong
- [ ] Menu hien thi day du: Bao cao thang, Bao cao quy, Nhom TCV, Du lieu khach hang, Scheduled Report
- [ ] Feature flag BAO_CAO_CHI_SO = enabled
- [ ] Feature flag BAO_CAO_BAC_SI = enabled
- [ ] Feature flag SCHEDULED_REPORT = enabled
- [ ] Bao cao thang: chon thang, chon don vi -> Grid hien thi du lieu -> Xuat Excel thanh cong
- [ ] Bao cao quy: tuong tu bao cao thang
- [ ] Nhom TCV: hien thi danh sach, search hoat dong
- [ ] Scheduled Report: tao lich moi, trigger thu cong (TriggerExportNow), download file ZIP thanh cong
- [ ] Lich su download (DownloadFile) cua user CD45 khong hien log cua DEMO_P2

---

## 4. UAT DEMO_P2 (GENERIC_REDCAP)

### 4.1 Tao du an moi qua Wizard

- [ ] Vao trang quan ly du an -> Tao moi
- [ ] Wizard buoc 1: Nhap ten, chon ProjectType = GENERIC_REDCAP
- [ ] Wizard buoc 2: Cau hinh API REDCap (URL endpoint + Token)
- [ ] Wizard buoc 3: Test connection -> HTTP 200 OK tu REDCap server
- [ ] Wizard buoc 4: Xac nhan -> Du an DEMO_P2 duoc tao thanh cong
- [ ] Token hien thi bi mask trong UI (hien `enc:v1:...` hoac `****`)

### 4.2 API Registry

- [ ] Trang API Registry hien thi endpoint REDCap da cau hinh
- [ ] Nhan "Test Connection" -> 200 OK
- [ ] Sua Token -> token moi duoc ma hoa (enc:v1:...)
- [ ] Deactivate endpoint -> hien trang Inactive
- [ ] Activate lai endpoint -> hien trang Active

### 4.3 Sync Metadata & Data Dictionary

- [ ] Chay sync metadata -> HTTP 200 OK
- [ ] Data Dictionary cap nhat danh sach truong REDCap
- [ ] Bang REDCAP_RAW_RECORD co ban ghi moi sau sync
- [ ] SHA-256 hash cua ban ghi khop voi payload goc

### 4.4 Generic Explorer

- [ ] Vao Generic Explorer, chon du an DEMO_P2
- [ ] Danh sach ban ghi hien thi (lenh toi 5000 dong)
- [ ] Loc theo truong/gia tri hoat dong
- [ ] Xuat Excel <= 5000 dong -> file duoc tai xuong thanh cong
- [ ] User CD45 KHONG the truy cap Generic Explorer cua DEMO_P2 (403)

---

## 5. Co lap Fail-Closed 403 Matrix

> Tat ca cac kiem tra duoi day phai thuc hien voi tai khoan user DEMO_P2 (chi duoc gan du an DEMO_P2).

| Action | Tai nguyen | Actor | Ky vong |
|---|---|---|---|
| GetSnapshots("CD45") | CD45 snapshots | p2user | 403 PROJECT_ACCESS_DENIED |
| DownloadSnapshot(cd45Id) | CD45 snapshot file | p2user | 403 PROJECT_ACCESS_DENIED |
| DownloadFile(cd45LogId) | CD45 scheduled log | p2user | 403 PROJECT_ACCESS_DENIED |
| DeleteLog(cd45LogId) | CD45 scheduled log | p2user | 403 PROJECT_ACCESS_DENIED |
| Generic Explorer CD45 | CD45 explorer data | p2user | 403 PROJECT_ACCESS_DENIED |

- [ ] GetSnapshots("CD45") voi p2user -> 403
- [ ] DownloadSnapshot(cd45SnapshotId) voi p2user -> 403
- [ ] DownloadFile(cd45LogId) voi p2user -> 403
- [ ] DeleteLog(cd45LogId) voi p2user -> 403
- [ ] Generic Explorer CD45 voi p2user -> 403
- [ ] User CSV co gia tri "CD4" KHONG mo duoc du an "CD45" (exact-match, khong prefix-match)
- [ ] GetRegistry/SaveApi/DeactivateApi/SyncMetadata voi non-admin -> 403 ADMIN_REQUIRED
- [ ] Test E2E_Isolation_ProjectAccess_NoPrefixMatch_CD4CannotAccessCD45 PASS

---

## 6. Mode A — Du an Het Han (Expired + GracePeriod)

### 6.1 GracePeriod (endDate < now <= graceEnd)

- [ ] Banner "Che do Chi Doc — Du an dang trong thoi gian gia han" hien thi
- [ ] User thuong: CanRead=true, CanWrite=false, CanSync=false
- [ ] Admin: CanRead=true, CanWrite=true, CanSync=true (neu AutoPauseSyncOnExpire=false)
- [ ] User thuong khong the ghi/xoa -> RequireActiveProject(Write) tra 403 PROJECT_EXPIRED_READONLY
- [ ] ScheduledReportController.TriggerExportNow -> 403 (blocked server-side)
- [ ] ScheduledReportController.DeleteLog -> 403 (blocked server-side)

### 6.2 Expired (now > graceEnd, ReadOnlyOnExpire=true, ArchiveAccessUntil con han)

- [ ] CanRead=true (vi ArchiveAccessUntil con han)
- [ ] Download Frozen Snapshot ZIP -> 200 OK, file ZIP hop le
- [ ] RequireActiveProject(Write) -> 403 PROJECT_EXPIRED_READONLY
- [ ] RequireActiveProject(Sync) -> 403 PROJECT_EXPIRED_READONLY

### 6.3 Expired (ArchiveAccessUntil da qua)

- [ ] CanRead=false -> EXPIRED_NO_ACCESS
- [ ] DownloadSnapshot -> 403 EXPIRED_NO_ACCESS

### 6.4 PII Masking + SHA-256 Manifest

- [ ] MaskPiiAfterExpiry=true: manifest.MaskPiiApplied=true
- [ ] Cac truong PII (ho_ten, dien_thoai, email, cmnd, dia_chi) -> `***MASKED***` trong ZIP
- [ ] Gia tri non-PII (score, id, so lieu) giu nguyen
- [ ] SHA-256 tung entry trong ZIP khop voi manifest.FileChecksumsSha256
- [ ] Sha256Hex(toandbo file ZIP) == res.Data.Sha256Hash
- [ ] Test E2E_ModeA_MaskPiiAndSha256_FrozenSnapshot_Convergence PASS

---

## 7. Bao mat P0 — Truoc Go-Live

### 7.1 Secret Rotation (Chu du an thuc hien thu cong)

- [ ] **Telegram Bot Token**: tao token moi tai BotFather, cap nhat trong appSettings.config (khoa `TelegramBotToken`)
- [ ] **FTP Password**: cap nhat mat khau FTP trong deploy-ftp.ps1 hoac bien moi truong CI/CD
- [ ] Xac nhan KHONG co secret nao con hardcode trong Wave 0-5 files

### 7.2 Kiem tra tu dong (Test suite)

- [ ] Test Sec_NoHardcodedSecrets_InWave05Files PASS
- [ ] Test Sec_Utf8BomAndNoMojibake_Wave05SqlAndPs1 PASS
- [ ] Test Sec_PathTraversal_DotDotEscape_IsBlocked PASS
- [ ] Test Sec_PathTraversal_DotDotInSubdir_IsBlocked PASS
- [ ] Test Sec_PathTraversal_EmptyFilePath_ReturnsPending PASS
- [ ] Test Mig_SqlFile_HasProdGuard_ContextInfoAndRaiserror PASS
- [ ] Test Mig_SqlFile_NoDropTable_NoUseProdDb_NoDatabaseUpdate PASS
- [ ] Test Mig_SqlFile_Idempotent_UsesIfObjectIdAndSysColumns PASS
- [ ] Test Mig_SqlFile_Additive_TokenApiVarchar512Preserved PASS

### 7.3 Path Traversal

- [ ] LoadSnapshotForDownload voi FilePath ngoai archiveRoot -> ErrorCode="PATH_TRAVERSAL_BLOCKED"
- [ ] LoadSnapshotForDownload voi FilePath rong -> ErrorCode="SNAPSHOT_PENDING"
- [ ] Khong the truy cap file ngoai thu muc cho phep qua dau "..\" hay "../"

---

## 8. Van hanh — IIS WebApp Single-Scheduler

- [ ] **SyncApp (SyncBVTL.Push) DUNG** — khong deploy len Production, phan loai "deprecated"
- [ ] Scheduler chi chay duy nhat trong IIS WebApp process (khong co process SyncApp song song)
- [ ] `sp_getapplock` hoat dong dung: chi 1 instance chay sync tai mot thoi diem
- [ ] Khong co loi "already locked" trong Event Log / Log\ thu muc
- [ ] `GlobalAutoSyncEnabled = false` trong bang BVTL_SYS_SETTING
- [ ] PeriodicReportExportJob chay dung lich cu (kiem tra log sau 24h)
- [ ] IIS AppPool recycle khong lam mat scheduled job (Quartz.NET re-schedule sau restart)

---

## 9. Rollback Plan

### 9.1 Thu tu rollback DB (an toan theo FK order)

> Chi thuc hien khi co su co nghiem trong. Khong tu dong hoa.

1. Xoa bang moi (theo thu tu FK):
   - `REDCAP_DATA_DICTIONARY`
   - `REDCAP_RAW_RECORD`
   - `BVTL_DU_AN_SNAPSHOT` (neu co)
2. Revert ALTER COLUMN (neu da chay ALTER):
   - `TokenApi` -> `VARCHAR(100)`
   - `Password` -> `VARCHAR(32)`
3. Xoa cot moi them vao bang BVTL_DU_AN, BVTL_API
4. Tham khao: `SQL_MultiProject_v2_Rollback_Notes.md`

### 9.2 Rollback code

```bash
git revert --no-commit edb2aff..70f619c
# Kiem tra, review, roi commit tay
```

### 9.3 Tieu chi Go / No-Go

| Tieu chi | Go | No-Go |
|---|---|---|
| MSBuild WebApp.sln | 0 loi | >= 1 loi |
| vstest BVTL.Tests | >= 345 tests PASS | Bat ky test FAIL |
| Dry-run SQL x2 | Idempotent, 0 loi | Loi hoac data loss |
| Isolation 403 | Tat ca truong hop PASS | Bat ky truong hop FAIL |
| Mode A CanRead | Dung gia tri khi Expired | CanRead sai |
| PII Masking | 0 PII lo ra ngoai | PII hien thi trong snapshot |
| Secret Hardcode | 0 secret phat hien | Phat hien secret |
| UTF-8 BOM | EF BB BF xac nhan | Thieu BOM hoac mojibake |

---

## 10. Sign-Off

| Vai tro | Ten | Ngay | Chu ky |
|---|---|---|---|
| Business Analyst | | | |
| Architect / Tech Lead | | | |
| Chu du an | | | |
| QA / Security Reviewer | | | |

---

*Checklist tao boi DAS-15 (CrossPact CODER) — 2026-12-23. UTF-8 with BOM (EF BB BF).*
