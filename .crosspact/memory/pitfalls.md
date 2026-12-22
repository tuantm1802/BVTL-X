# Pitfalls & Known Gotchas — Bảo vệ tương lai (BVTL-X / DAS)

- **Encoding bắt buộc (UTF-8 with BOM / `utf-8-sig`):** Mọi file `.sql`, `.cshtml`, `.ps1` phải đọc/ghi bằng `utf-8-sig`. Tuyệt đối không dùng PowerShell `Get-Content`/`Set-Content` mặc định (làm hỏng dấu tiếng Việt / mojibake). Kiểm tra file không chứa ký tự mojibake trước commit.
- **Bảo mật file `.config`:** `*connectionStrings.config` và `*appSettings.config` nằm trong `.gitignore`; chỉ dùng bản **DEV/Test** trong worktree cô lập, **không bao giờ** đọc/commit/ghi log secret hay trỏ PROD DB.
- **Hardcode secrets cũ (đang xử lý ở Wave 0 `DAS-01`):** Không sao chép mẫu hardcode token/password cũ; mọi secret phải đi qua `appSettings.config` / env var / `ISecretProtector`.
- **Fail-Closed Auth:** Không bao giờ `catch { return true; }` trong kiểm tra quyền (`BaseController.IsCurrentUserAdmin()`). Không nới lỏng kiểm tra `MaDuAn`/`CityCodes` phía server.
- **Menu check trong `BaseController`:** Khi mở rộng kiểm tra menu ra ngoài controller `User`, phải lập allowlist đầy đủ (`Home`, `Login`, `ErrorPage`, `Notification`, `BaseNoRole`, endpoint cá nhân/AJAX) để không chặn nhầm trang `CD45` đang chạy.
- **Xung đột `.csproj` (.NET Framework 4.7.2):** Mọi file `.cs`/`.cshtml`/`.js` mới phải khai báo vào `.csproj` tương ứng; các task chạy song song cần rebase `.csproj` cẩn thận trước khi merge `staging`.
- **Duplicate Scheduler & IIS Idle:** `SyncApp` là bản cũ (deprecated); Scheduler chạy trong `WebApp` (IIS) cần `sp_getapplock` theo `Api_Code` để tránh chồng lấn khi AppPool recycle/deploy.
- **EF6 EDMX & SQL Server:** Mọi thay đổi schema SQL phải **additive + idempotent** (`IF NOT EXISTS` / `IF COL_LENGTH(...) IS NULL`), không chạy `Update-Database` hay script tự động lên PROD DB.
