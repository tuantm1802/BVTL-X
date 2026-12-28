<!-- BEGIN:crosspact-context -->
## CrossPact Project Context (Managed — Do Not Edit Manually)
- Đọc `.crosspact/CONTEXT_ROOT.md` trước khi lập kế hoạch hoặc chỉnh sửa mã nguồn.
- Kiến trúc hệ thống: `.crosspact/memory/architecture.md`
- Danh sách bẫy kỹ thuật: `.crosspact/memory/pitfalls.md`
- Các quyết định kiến trúc (ADR): `.crosspact/memory/decisions/`
- Quy tắc cứng: Không đọc/sửa/commit file secret (`.env*`, `appsettings.Production.json`, `*.pfx`); không push trực tiếp `main`; Không chạy `Update-Database` tự động; chỉ đề xuất thay đổi migration EF6 rõ ràng để người duyệt chạy.
<!-- END:crosspact-context -->
