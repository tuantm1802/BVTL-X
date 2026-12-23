# CONTEXT_ROOT — Bảo vệ tương lai (BVTL-X)
- **Slug:** `bvtl-x`
- **Stack:** dotnet-framework, ef6
- **Integration Branch:** `staging`
- **Production Branch (Locked):** `main`
- **Solution / Entry:** `WebApp.sln`
## Nguyên tắc làm việc
1. Đọc kỹ Plan đã được duyệt và các ADR trong `memory/decisions/` trước khi chỉnh sửa.
2. Không chỉnh sửa/commit secret, connection string production, hoặc dữ liệu thật.
3. Chỉ ghi thay đổi đúng phạm vi task; giữ tương thích ngược nếu chưa có ADR thay đổi.