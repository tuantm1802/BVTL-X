# Hướng Dẫn Sử Dụng Hệ Thống Báo Cáo DAS (`BVTL-X` — Phiên Bản Đa Dự Án)

> **Đối tượng sử dụng:** Quản trị viên hệ thống (**Admin**) và Cán bộ dự án / Người dùng nghiệp vụ (**User**).
> **Mục đích:** Hướng dẫn thao tác trực tiếp từng bước trên giao diện web DAS sau khi nâng cấp hỗ trợ quản lý đồng thời nhiều dự án (giữ nguyên toàn bộ dự án `CD45 DREAMH` và cho phép thêm mới nhanh các dự án REDCap khác).

---

## 1. Làm Quen Với Giao Diện Mới Sau Nâng Cấp

Sau khi đăng nhập vào hệ thống DAS, bạn sẽ thấy **4 điểm mới quan trọng** trên giao diện:

1. **Bộ chuyển đổi Dự án (góc trái thanh trên cùng):**
   - Hiển thị dấu chấm màu nhận diện, **Mã dự án đang làm việc** (ví dụ `CD45`, `DEMO_P2`) và trạng thái vòng đời (`Active`, `ExpiringSoon`, `GracePeriod`, `Expired`…).
   - Bấm vào để chuyển nhanh sang các dự án khác mà tài khoản của bạn được phân quyền. Bên cạnh mỗi dự án có nhãn **`Ghi`** (màu xanh — thao tác đầy đủ) hoặc **`Chỉ đọc`** (màu vàng — chỉ xem và tải báo cáo).
2. **Nhãn độ mới dữ liệu (ngay cạnh Bộ chuyển đổi Dự án):**
   - Cho biết dữ liệu của dự án hiện tại vừa được kéo từ REDCap cách đây bao lâu:
     - 🟢 **`Mới (Xh)`**: mới đồng bộ trong vòng 24 giờ.
     - 🟡 **`Cũ (Xh)`**: đã quá 24 giờ đến 72 giờ chưa đồng bộ mới.
     - 🔴 **`Quá hạn (Xh)`**: quá 72 giờ chưa có lượt đồng bộ thành công.
     - ⚪ **`Chưa đồng bộ`**: dự án mới tạo, chưa chạy đồng bộ lần nào.
3. **Chuông Thông báo 🔔 (góc phải thanh trên cùng):**
   - Tự động hiển thị thông báo **riêng theo dự án đang chọn**: nhắc sắp hết hạn, cảnh báo lỗi đồng bộ, sự kiện thay đổi vòng đời và thông báo hệ thống.
4. **Menu bên trái thông minh:**
   - Có thêm mục **`Khai thác Dữ liệu Đa dự án`** dùng cho tất cả dự án REDCap mới.
   - Các mục báo cáo tự động **ẩn/hiện theo dự án đang chọn** (ví dụ chọn `CD45` sẽ hiện đầy đủ bộ báo cáo `CD45`; chọn dự án REDCap mới sẽ gọn gàng đúng chức năng được bật).
   - Riêng tài khoản **Admin** có thêm nhóm **`QUẢN TRỊ ĐA DỰ ÁN → Đa dự án & Vòng đời`** dẫn tới trung tâm quản trị 5 tab.

---

# PHẦN A — HƯỚNG DẪN DÀNH CHO QUẢN TRỊ VIÊN (ADMIN)

Khi tiếp nhận một dự án mới cần đưa lên hệ thống DAS, Quản trị viên thực hiện theo đúng **7 bước nối tiếp** dưới đây:

```mermaid
flowchart LR
    B1["Bước 1\nThêm mới Dự án\n(Wizard 4 bước)"] --> B2["Bước 2\nKết nối API REDCap\n& Kéo Từ điển"]
    B2 --> B3["Bước 3\nBật/Tắt Cờ\ntính năng"]
    B3 --> B4["Bước 4\nĐồng bộ dữ liệu\n& Cài lịch chạy"]
    B4 --> B5["Bước 5\nPhân quyền\nNgười dùng"]
    B5 --> B6["Bước 6\nTheo dõi hạn\n& Gia hạn"]
    B6 --> B7["Bước 7\nKhóa sổ .ZIP\n& Tra cứu Audit"]
```

---

## Bước 1: Thêm mới Dự án bằng Trình hướng dẫn 4 bước (Wizard)

**Đường dẫn:** Menu trái → **`QUẢN TRỊ ĐA DỰ ÁN` → `Đa dự án & Vòng đời` → `Wizard Tạo Dự án`** *(hoặc bấm nút xanh **`+ Tạo dự án mới (Wizard)`** ở góc trên phải màn hình `/ControlProject/Index`)*.

### 1.1 Bước 1/4 — Thông tin cơ bản
Điền đầy đủ các trường:
- **Mã dự án (`*`):** viết ngắn gọn, chữ in hoa không dấu, chỉ gồm chữ cái, số, `_` hoặc `-` (ví dụ: `DEMO_P2`, `HIV_2026`). Mã này dùng để định danh duy nhất trên toàn hệ thống.
- **Tên dự án (`*`):** tên đầy đủ dễ nhớ của dự án (ví dụ: `Dự án Hỗ trợ Cộng đồng P2`).
- **Loại dự án:**
  - Chọn **`GENERIC_REDCAP (Schema linh hoạt 3 tầng)`** cho **mọi dự án REDCap mới** có cấu trúc bộ câu hỏi riêng — hệ thống sẽ tự tiếp nhận dữ liệu và hiển thị ngay trên màn hình Khai thác Dữ liệu mà không cần lập trình thêm.
  - Chỉ chọn **`DREAMH (Chuẩn CD45)`** nếu dự án dùng y nguyên bộ biểu mẫu và bảng dữ liệu của `CD45`.
  - Chọn **`LEGACY`** với dự án cũ chỉ cần lưu trữ.
- **Chế độ phân đơn vị (`UnitMappingMode`):** quyết định cách hệ thống nhận diện đơn vị/tỉnh của từng bản ghi REDCap:
  - **`DAG (Data Access Group)`:** dùng khi dự án trên REDCap đã chia nhóm `Data Access Group` *(nhớ bật tùy chọn `Export DAG` ở phần cấu hình API)*.
  - **`FieldName (Theo trường JSON)`:** dùng khi đơn vị được lưu trong một câu hỏi/trường riêng của REDCap → nhập chính xác tên biến REDCap vào ô **Tên trường** hiện ra bên cạnh (ví dụ: `site_code`, `ma_tinh`).
  - **`None (Toàn cục)`:** dùng khi dự án không chia theo đơn vị con.
- **Màu nhận diện:** chọn 1 màu đặc trưng khác với dự án `CD45` để người dùng dễ nhìn trên thanh chuyển đổi dự án.
- **Mô tả:** ghi chú ngắn về mục tiêu dự án / nhà tài trợ.

→ Bấm **`Tiếp tục`**.

### 1.2 Bước 2/4 — Vòng đời & Chính sách hết hạn
- **Ngày bắt đầu:** chọn ngày dự án bắt đầu hoạt động trên hệ thống *(nếu đặt ngày trong tương lai, dự án sẽ ở trạng thái Nháp `Draft` — chỉ Admin thao tác trước cho đến ngày bắt đầu)*.
- **Thời hạn dự án:** chọn **`6 tháng`**, **`12 tháng`** hoặc **`24 tháng`** (hệ thống tự tính Ngày kết thúc).
- **Số ngày ân hạn (`GracePeriodDays`):** mặc định **`30` ngày** — là khoảng thời gian đệm sau ngày kết thúc để kịp làm thủ tục gia hạn.
- **3 công tắc chính sách khi hết hạn:**
  - **`Mode A: Cho phép xem chỉ đọc khi hết hạn`** *(khuyên BẬT)*: sau khi hết hạn và hết ân hạn, người dùng vẫn đăng nhập xem được số liệu cũ và tải gói khóa sổ, nhưng không được chỉnh sửa hay đồng bộ mới.
  - **`Tự dừng đồng bộ khi hết hạn`** *(khuyên BẬT)*: hệ thống tự ngừng gọi API kéo dữ liệu REDCap khi dự án hết hạn để tiết kiệm tài nguyên và giữ nguyên số liệu chốt sổ.
  - **`Che thông tin cá nhân sau khi hết hạn`** *(mặc định TẮT)*: chỉ BẬT nếu dự án yêu cầu ẩn toàn bộ họ tên, số điện thoại, email, CCCD, địa chỉ, ngày sinh trong gói bàn giao sau khi kết thúc dự án.

→ Bấm **`Tiếp tục`**.

### 1.3 Bước 3/4 — Kết nối API REDCap đầu tiên *(có thể bỏ qua và thêm ở Bước 2)*
> **Cách lấy thông tin từ REDCap:** Đăng nhập vào dự án trên hệ thống REDCap → chọn mục **`API`** ở menu bên trái → sao chép **API URL** (thường kết thúc bằng `/api/`) và **API Token** (nếu chưa có, bấm *Request API token* hoặc *Generate API token*).

Điền vào biểu mẫu:
- **Mã API:** đặt mã gợi nhớ, không dấu (ví dụ: `API_DEMO_P2_MAIN`).
- **REDCap Endpoint URL:** dán đường dẫn API của máy chủ REDCap (VD: `https://redcap.example.org/api/`).
- **API Token:** dán Token REDCap vào ô mật khẩu *(khi lưu, hệ thống tự động mã hóa bảo mật và chỉ hiện 4 ký tự cuối dạng `••••xxxx`, không bao giờ hiển thị lại token gốc)*.
- **FormNames (CSV):** nếu chỉ muốn lấy một vài biểu mẫu cụ thể trên REDCap thì điền tên form cách nhau bằng dấu phẩy (VD: `thong_tin_chung,khao_sat`); **để trống** nếu muốn lấy toàn bộ biểu mẫu.
- **Timeout (giây):** mặc định `60` giây (tăng lên `120`–`300` nếu dự án có rất nhiều bản ghi).
- Bấm nút **`Test Connection`** để kiểm tra ngay xem DAS có kết nối được tới máy chủ REDCap hay không → chờ dòng thông báo xanh thành công.

→ Bấm **`Tiếp tục`**.

### 1.4 Bước 4/4 — Xác nhận & Khởi tạo
- Rà soát lại tên dự án, loại dự án, thời hạn, chế độ đơn vị và API đầu tiên.
- Bấm nút xanh **`Khởi tạo Dự án`**. Hệ thống tự tạo dự án, lưu API (nếu đã nhập) và tự kéo từ điển dữ liệu lần đầu, sau đó chuyển bạn về màn hình **Portfolio & Vòng đời**.

---

## Bước 2: Thêm/Sửa API REDCap, Kiểm tra kết nối & Kéo Từ điển Dữ liệu (Data Dictionary)

**Đường dẫn:** Menu trái → **`QUẢN TRỊ ĐA DỰ ÁN` → `API Registry & Sync`** *(hoặc bấm Tab **`API Registry, Drift & Sync`**)*.

Bạn vào màn hình này khi cần thêm API thứ 2/thứ 3 cho một dự án, sửa cấu hình, thay Token REDCap, hoặc cập nhật khi nhóm dự án sửa câu hỏi trên REDCap.

### 2.1 Thêm API mới hoặc Chỉnh sửa API
1. Bấm **`+ Thêm API REDCap`** (hoặc bấm **`Sửa`** trên dòng API muốn điều chỉnh).
2. Điền các thông tin:
   - **Dự án, Mã API, Tên mô tả, URL Endpoint.**
   - **ReportId (tùy chọn):** chỉ điền nếu bạn muốn kéo dữ liệu theo 1 mã *Report* đã tạo sẵn trên REDCap (giống cách làm cũ của `CD45`). Với dự án REDCap mới kéo trực tiếp toàn bộ bản ghi/form thì **để trống**.
   - **Token REDCap:**
     - Khi **tạo mới**: bắt buộc nhập.
     - Khi **sửa API đã có**: nếu không đổi Token thì **để trống** (hệ thống tự giữ nguyên Token đã mã hóa cũ); nếu muốn xoay sang Token mới thì dán Token mới vào.
   - **FormNames (CSV)** & **FilterLogic:** điền điều kiện lọc REDCap nếu cần (ví dụ `[tuoi] >= 18`); để trống để kéo toàn bộ dữ liệu *(lưu ý: khi `FilterLogic` để trống, những bản ghi bị xóa bên REDCap cũng sẽ tự được đánh dấu đã xóa trong DAS)*.
   - **Export DAG:** **bắt buộc tích chọn** nếu dự án dùng chế độ phân đơn vị theo `DAG`.
   - **Active:** tích chọn để cho phép API hoạt động.
3. Bấm **`Lưu API`**.

### 2.2 Ba nút kiểm tra quan trọng trên mỗi dòng API
- Nút **`Test`**: gọi thử sang REDCap bằng Token đã lưu để xác nhận kết nối vẫn thông suốt (không bị hết hạn/thu hồi Token).
- Nút **`Drift/Meta`**: kéo danh sách câu hỏi mới nhất (**Data Dictionary**) từ REDCap về DAS và tự so sánh với phiên bản trước đó để phát hiện **Schema Drift** (câu hỏi mới thêm, câu hỏi bị xóa, câu hỏi đổi kiểu/danh sách chọn).
  > **Khi nào cần bấm `Drift/Meta`?**
  > 1. Ngay sau khi thêm mới một API cho dự án `GENERIC_REDCAP` (để màn hình Khai thác Dữ liệu hiển thị đúng nhãn tiếng Việt của từng cột).
  > 2. Bất kỳ khi nào nhóm nghiên cứu thông báo vừa sửa/thêm/xóa câu hỏi trên REDCap.
- Nút **`Dictionary`**: mở cửa sổ xem chi tiết toàn bộ danh sách trường (`FieldName`), biểu mẫu (`Form`), kiểu dữ liệu (`Type`), nhãn câu hỏi (`Label`), bắt buộc (`Required`) và quy tắc kiểm tra (`Validation`) vừa kéo về.

---

## Bước 3: Bật / Tắt Tính năng hiển thị cho Dự án (Feature Flags)

**Đường dẫn:** Tab **`Portfolio & Vòng đời`** → tìm dòng dự án → bấm nút **`Cờ`**.

Trong cửa sổ bật lên, bạn bật/tắt công tắc cho từng nhóm tính năng của dự án đó:
- `BAO_CAO_CHI_SO` — Báo cáo chỉ số (dành cho `CD45`)
- `BAO_CAO_BAC_SI` — Báo cáo bác sĩ (dành cho `CD45`)
- `BAO_CAO_TU_VAN` — Báo cáo tư vấn (dành cho `CD45`)
- `DATA_QUALITY` — Giám sát & Chuẩn hóa chất lượng dữ liệu
- `NHOM_TCV` — Quản lý Nhóm TCV (dành cho `CD45`)
- `SCHEDULED_REPORT` — Báo cáo định kỳ tự động (dành cho `CD45`)
- `KHO_VAT_PHAM` — Kho vật phẩm (nếu dùng)

> **Gợi ý:** Với dự án `GENERIC_REDCAP` mới, chỉ nên bật `DATA_QUALITY` và tắt các cờ báo cáo đặc thù của `CD45` để menu bên trái của người dùng gọn gàng, đúng trọng tâm.

---

## Bước 4: Đồng bộ Dữ liệu từ REDCap (Chạy ngay & Đặt lịch tự động)

Sau khi đã khai báo Dự án và API, dữ liệu trên DAS vẫn đang trống cho đến khi bạn chạy đồng bộ lần đầu.

### 4.1 Chạy đồng bộ thủ công ngay để lấy dữ liệu lần đầu
1. Vào menu trái → **`Quản lý Đồng bộ Dữ liệu Tự động`** (`/SyncData/Index`).
2. Nhập Mã API hoặc Tên tiến trình vào ô tìm kiếm → bấm **`Tìm kiếm`**.
3. Trên dòng API của dự án mới, bạn có 2 nút chạy ngay:
   - **`Đồng bộ`** *(nút xanh dương)*: kéo dữ liệu trực tiếp ngay lập tức và chờ thông báo kết quả trên màn hình (phù hợp khi test API mới hoặc dữ liệu vừa/nhỏ).
   - **`Chạy ngầm`** *(nút vàng)*: đẩy tiến trình vào chạy nền, bạn có thể chuyển sang làm việc khác (phù hợp với API rất nhiều bản ghi).
4. Quan sát cột **Kết quả đồng bộ** chuyển sang huy hiệu xanh lá thành công. Bạn cũng có thể xem toàn bộ lịch sử chi tiết tại bảng **`Nhật ký Đồng bộ gần đây`** ở cuối Tab **`API Registry, Drift & Sync`**.
5. **Kiểm tra thành quả:** chọn dự án mới trên Bộ chuyển đổi Dự án ở góc trên → bấm **`Khai thác Dữ liệu Đa dự án`** bên menu trái để thấy bảng dữ liệu thực tế đã đổ vào.

### 4.2 Đặt lịch chạy riêng cho từng API
1. Tại `/SyncData/Index`, bấm nút **bánh răng (`⚙`)** ở cuối dòng API.
2. Cấu hình:
   - **Chu kỳ đồng bộ (`TimeLoop`):**
     - Nhập số từ **`0` đến `23`**: hệ thống chạy cố định mỗi ngày 1 lần vào đúng giờ đó (ví dụ nhập `2` → chạy lúc 02:00 sáng hằng ngày; nhập `12` → chạy lúc 12:00 trưa hằng ngày).
     - Nhập số từ **`30` trở lên**: hệ thống chạy lặp lại sau mỗi N giây (ví dụ `3600` = mỗi 1 tiếng).
   - **Trạng thái kích hoạt (`Active`):** bật để đưa API vào lịch tự động, hoặc tắt để tạm ngưng riêng API này.
3. Lưu lại — cột **Lịch chạy kế tiếp** sẽ tự cập nhật thời điểm chạy tiếp theo.

### 4.3 Bật / Tắt Tự động Đồng bộ toàn hệ thống (`Auto-Sync`)
- Sau nâng cấp, công tắc **`Global Auto-Sync`** mặc định ở trạng thái **ĐANG TẮT** để đảm bảo an toàn khi bàn giao.
- Khi đã kiểm tra xong các API và sẵn sàng cho hệ thống tự kéo dữ liệu hằng ngày:
  - Vào Tab **`API Registry, Drift & Sync`** → bấm nút xanh **`Bật Auto-Sync`** ở thanh trên cùng *(hoặc bấm **`Kích hoạt Auto-Sync`** trong thẻ màu tối ở đầu trang `/SyncData/Index`)*.
- Khi cần bảo trì hoặc tạm dừng toàn bộ việc kéo REDCap tự động, bấm **`Tắt Auto-Sync`** *(việc này không ảnh hưởng đến lịch xuất báo cáo định kỳ ngày mùng 5 và lịch kiểm tra hạn dự án 07:00 hằng ngày; Admin vẫn bấm chạy Đồng bộ thủ công từng API được bình thường)*.

---

## Bước 5: Tạo Tài khoản & Phân quyền Người dùng vào Dự án

Một người dùng mới tạo ra sẽ **chỉ nhìn thấy và truy cập được đúng những dự án đã được Admin cấp quyền**.

### 5.1 Tạo tài khoản người dùng mới *(nếu chưa có trong hệ thống)*
- Vào menu **`Quản lý Người dùng`** (`/User/Index`) → bấm **`+ Thêm mới`** → điền Họ tên, Tên đăng nhập, Mật khẩu, Nhóm quyền và Tỉnh quản lý mặc định → lưu lại.

### 5.2 Phân quyền Người dùng × Dự án *(Ma trận Phân quyền)*
**Đường dẫn:** Menu trái → **`QUẢN TRỊ ĐA DỰ ÁN` → `Ma trận Phân quyền`** *(hoặc Tab **`Ma trận Phân quyền & Excel`**)*.

#### Cách 1 — Gán quyền từng người trên giao diện
1. Bấm nút xanh **`+ Gán quyền`** (hoặc bấm **`Sửa`** trên một dòng đã có).
2. Điền thông tin trong cửa sổ bật lên:
   - **Người dùng:** chọn tài khoản cần cấp quyền.
   - **Dự án:** chọn dự án muốn cho phép truy cập.
   - **Vai trò (`RoleId`):** chọn nhóm quyền của người này trong dự án đó *(một người có thể làm Quản lý ở Dự án A nhưng chỉ làm Xem báo cáo ở Dự án B)*.
   - **Phạm vi tỉnh / đơn vị (`CityScopeMode`):**
     - **`Inherit`:** tự dùng danh sách tỉnh đã gắn sẵn trên tài khoản người dùng.
     - **`Custom`:** cấp phạm vi tỉnh riêng cho dự án này → điền mã tỉnh cách nhau bằng dấu phẩy vào ô **`CustomCityCodes`** (ví dụ: `HNO,HCM`).
     - **`All`:** được xem số liệu toàn bộ các tỉnh/đơn vị của dự án này.
   - **`ValidFrom` / `ValidTo` *(tùy chọn)*:** đặt ngày bắt đầu và ngày kết thúc quyền riêng cho người dùng (ví dụ tư vấn viên chỉ tham gia dự án 3 tháng). Để trống nếu hưởng theo toàn bộ thời hạn dự án.
   - **Dự án mặc định:** tích chọn nếu muốn hệ thống mở sẵn dự án này ngay khi người dùng đăng nhập.
   - **Đang hiệu lực:** giữ tích chọn để quyền có tác dụng.
3. Bấm **`Lưu phân quyền`**.

#### Cách 2 — Phân quyền hàng loạt bằng Excel *(nhanh khi dự án có hàng chục nhân sự)*
1. Lọc theo dự án (hoặc để `Tất cả dự án`) → bấm nút **`Xuất Excel`** để tải về file mẫu `.xlsx`.
2. Mở file Excel — giữ nguyên dòng tiêu đề 1 và điền/chỉnh sửa dữ liệu theo 11 cột có sẵn:
   - Bắt buộc điền: **`MaDuAn`** (mã dự án), **`NguoiDungId`** (mã số ID người dùng), **`RoleId`** (mã nhóm quyền).
   - Các cột tùy chọn: **`CityScopeMode`** (`Inherit` / `Custom` / `All`), **`CustomCityCodes`** (VD `HNO,HCM`), **`ValidFrom`** & **`ValidTo`** (định dạng `yyyy-MM-dd`, VD `2026-12-31`), **`IsDefault`** (`true`/`false`), **`IsActive`** (`true`/`false`).
   - Hai cột `UserName`, `FullName` chỉ để bạn dễ tra cứu khi soạn file.
3. Lưu file Excel → quay lại màn hình, bấm **`Import Excel`** và chọn file vừa chỉnh sửa → xem thông báo số dòng nhập thành công và sửa lại các dòng báo lỗi (nếu có).

#### Thu hồi quyền khi nhân sự nghỉ việc hoặc kết thúc nhiệm vụ
- Tìm đúng dòng Người dùng + Dự án trong bảng → bấm nút đỏ **`Thu hồi`** → xác nhận. Người dùng sẽ không còn truy cập được dự án đó nữa.

---

## Bước 6: Theo dõi Vòng đời, Cảnh báo Hết hạn & Gia hạn Dự án

**Đường dẫn:** Tab **`Portfolio & Vòng đời`** (`/ControlProject/Index#portfolio`).

### 6.1 Nắm bắt tình trạng toàn bộ dự án
- **4 thẻ KPI đầu trang** cho biết nhanh: **Tổng số dự án**, số dự án **Đang hoạt động**, số dự án **Sắp hết hạn / Ân hạn** (cần xử lý sớm) và **Hết hạn / Lưu trữ**.
- **Hệ thống tự động nhắc nhở (Watchdog):** mỗi ngày lúc **07:00 sáng**, hệ thống tự rà hạn tất cả dự án và gửi tin nhắn cảnh báo qua Telegram ở các mốc còn **60 ngày, 30 ngày, 14 ngày, 7 ngày, 1 ngày**, khi bước vào **Ân hạn** và khi **Hết hạn**.
- Bất cứ lúc nào muốn cập nhật trạng thái hạn tức thì (không chờ đến 07:00 sáng hôm sau), bấm nút vàng **`Chạy Watchdog ngay`** ở góc trên phải màn hình.

### 6.2 Các trạng thái vòng đời và tác động thực tế

| Trạng thái hiển thị | Ý nghĩa | Quyền của Người dùng thường | Quyền của Admin |
|---|---|---|---|
| 🟢 **`Active`** | Đang hoạt động (còn > 30 ngày) | Xem, thao tác, xuất báo cáo đầy đủ | Toàn quyền |
| 🟡 **`ExpiringSoon`** | Sắp hết hạn (còn ≤ 30 ngày) | Hoạt động bình thường + hiện thanh vàng nhắc liên hệ gia hạn | Toàn quyền |
| 🟡 **`GracePeriod`** | Đang trong thời gian ân hạn (mặc định 30 ngày sau ngày kết thúc) | **Chỉ xem**, không được ghi/xóa/tạo mới | Toàn quyền cấu hình & gia hạn |
| 🔴 **`Expired`** *(Mode A)* | Đã hết hạn chính thức | **Chỉ xem & tải gói khóa sổ (.ZIP)**, chặn cứng mọi thao tác ghi/đồng bộ | Vào gia hạn hoặc đóng gói bàn giao; tự khóa đồng bộ |
| ⚫ **`Suspended`** | Admin tạm dừng đột xuất | Bị chặn hoàn toàn | Xem/sửa cấu hình & mở lại `Active` |
| ⚫ **`Archived`** | Đã khóa sổ lưu trữ | Chỉ xem/tải gói khóa sổ trong thời hạn lưu trữ | Xem cấu hình & tải gói lưu trữ |

### 6.3 Gia hạn Dự án (khi có quyết định/phụ lục gia hạn)
1. Trong danh sách Tab **Portfolio & Vòng đời**, tìm dòng dự án → bấm nút xanh **`Gia hạn`**.
2. Chọn thời gian cộng thêm (**`+6 tháng`**, **`+12 tháng`**, **`+24 tháng`**) **hoặc** chọn trực tiếp ngày kết thúc mới ở ô **Hoặc chọn ngày kết thúc mới**.
3. Nhập **Số QĐ / Lý do gia hạn** (ví dụ: `Gia hạn 12 tháng theo PLHĐ số 03/2026`).
4. Bấm **`Xác nhận gia hạn`** → dự án lập tức chuyển lại **`Active`**, toàn bộ người dùng của dự án làm việc bình thường trở lại và lịch sử gia hạn được lưu vết đầy đủ.

### 6.4 Tạm dừng (`Suspended`) hoặc Lưu trữ (`Archived`)
1. Tìm dòng dự án → bấm nút vàng **`Trạng thái`**.
2. Chọn trạng thái mới: **`Active` (Hoạt động)**, **`Suspended` (Tạm dừng)** hoặc **`Archived` (Lưu trữ khóa sổ)**.
3. **Bắt buộc nhập Lý do** nếu chọn Tạm dừng hoặc Lưu trữ → bấm **`Lưu trạng thái`**.
   > *Khuyên dùng:* Trước khi chuyển một dự án sang **`Archived`**, hãy thực hiện **Bước 7** bên dưới để đóng gói sẵn tệp bàn giao `.ZIP`.

---

## Bước 7: Khóa sổ Dự án, Đóng gói Bàn giao (.ZIP) & Xem Nhật ký Hệ thống (Audit Trail)

**Đường dẫn:** Tab **`Snapshot, Bàn giao & Audit`** (`/ControlProject/Index#archive`).

### 7.1 Đóng gói tự động cho dự án vừa hết hạn (`Xử lý Pending`)
- Khi dự án hết hạn, hệ thống tự tạo sẵn 1 dòng chờ đóng gói có nhãn vàng **`EXPIRED_AUTO_PENDING`**.
- Khi thấy số trên nút **`Xử lý Pending (N)`** lớn hơn 0, Admin chỉ cần bấm nút đó — hệ thống sẽ tự nén toàn bộ dữ liệu thành tệp `.ZIP` khóa sổ để cả Admin và người dùng của dự án tải về.

### 7.2 Tạo gói Snapshot / Bàn giao thủ công bất cứ lúc nào
1. Chọn **Dự án** ở ô lọc đầu bảng (bắt buộc chọn 1 dự án cụ thể).
2. Chọn loại gói:
   - **`Manual Snapshot`**: chụp sao lưu bất thường / theo yêu cầu.
   - **`Expired Frozen`**: gói khóa sổ khi hết hạn.
   - **`Final Archive`**: gói bàn giao chính thức khi đóng dự án.
3. Nhập nhãn **Kỳ** (ví dụ: `2026-12`).
4. Tích ô **`Che PII`** nếu muốn ẩn toàn bộ họ tên, số điện thoại, email, CCCD, địa chỉ, ngày sinh thành `***MASKED***` trong file dữ liệu bàn giao.
5. Bấm **`Tạo Snapshot`**.
6. Khi dòng mới hiện ra trong bảng, bấm nút **`ZIP`** để tải gói bàn giao về máy. Bên trong file `.ZIP` có sẵn:
   - Dữ liệu bản ghi (`raw-records.json`) & Từ điển câu hỏi (`data-dictionary.json`)
   - Thông tin dự án, cờ tính năng, lịch sử gia hạn, danh sách API đã ẩn Token (`project-metadata.json`)
   - Danh sách phân quyền người dùng (`user-assignments.json`)
   - Nhật ký đồng bộ & Nhật ký hoạt động (`sync-logs.json`, `audit-logs.json`)
   - Biên bản tóm tắt (`README_HANDOVER.txt`) & Mã kiểm chứng toàn vẹn (`manifest.json` — SHA-256).

### 7.3 Tra cứu & Xuất Nhật ký Hệ thống (Audit Trail)
Ở nửa dưới của Tab **`Snapshot, Bàn giao & Audit`**, bạn có thể kiểm tra lại toàn bộ thao tác quan trọng (ai tạo dự án, ai gia hạn, ai đổi trạng thái, ai thêm/sửa API, ai tải gói bàn giao, vào lúc nào, từ địa chỉ IP nào):
1. Chọn điều kiện lọc theo **Mã dự án**, **Hành động**, **Username**, **Từ ngày – Đến ngày** hoặc nhập **Từ khóa** → bấm **`Lọc`**.
2. Bấm nút xanh **`Xuất Excel`** để tải danh sách nhật ký về lưu trữ (tối đa 5.000 dòng, mọi thông tin mật khẩu/token đã được che).

---

# PHẦN B — HƯỚNG DẪN DÀNH CHO NGƯỜI DÙNG NGHIỆP VỤ (USER)

## 1. Chọn đúng Dự án trước khi làm việc
1. Sau khi đăng nhập, nhìn lên **góc trái thanh trên cùng** → bấm vào nút tên Dự án đang hiển thị.
2. Chọn dự án bạn muốn làm việc từ danh sách xổ xuống. Trang sẽ tự tải lại và hiển thị đúng thanh menu của dự án đó.
3. **Lưu ý rất quan trọng khi mở nhiều tab trình duyệt cùng lúc:**
   - Nếu bạn đang mở Dự án A ở Tab 1, rồi sang Tab 2 chuyển sang Dự án B, thì khi quay lại Tab 1 bạn sẽ thấy xuất hiện nút cảnh báo màu vàng: **`Tab khác đã đổi sang <Mã Dự Án B>`**.
   - Hãy **bấm vào nút cảnh báo màu vàng đó** để đồng bộ lại màn hình trước khi xem hoặc xuất báo cáo, tránh nhầm lẫn số liệu giữa 2 dự án.

## 2. Kiểm tra độ mới của dữ liệu & Thông báo dự án
- Nhìn huy hiệu màu ngay cạnh tên dự án:
  - 🟢 **Mới:** dữ liệu mới cập nhật (≤ 24 giờ), yên tâm sử dụng lập báo cáo.
  - 🟡 **Cũ** hoặc 🔴 **Quá hạn:** dữ liệu đã lâu chưa kéo mới từ REDCap — bạn nên báo Quản trị viên kiểm tra đồng bộ trước khi xuất số liệu chốt.
- Bấm biểu tượng **Chuông 🔔** trên góc phải để đọc các thông báo riêng của dự án đang chọn (nhắc sắp hết hạn, cảnh báo đồng bộ…).

## 3. Làm việc với Dự án `CD45 (DREAMH)`
- Khi chọn **`CD45`** trên Bộ chuyển đổi Dự án, toàn bộ màn hình quen thuộc (**Dashboard tổng quan**, **Báo cáo chỉ số**, **Báo cáo bác sĩ**, **Báo cáo tư vấn**, **Báo cáo TCV**, **Nhóm TCV**, **Khách hàng**, **Giám sát & Chuẩn hóa Dữ liệu**, **Báo cáo định kỳ & Kho lưu trữ**) hoạt động **hoàn toàn giống như trước đây**.
- Danh sách Tỉnh/Thành phố, Nhóm CBO và Kho lưu trữ báo cáo định kỳ đều tự động giới hạn đúng theo phạm vi dự án và địa bàn bạn được phân quyền.

## 4. Khai thác dữ liệu trên Dự án REDCap mới (`Khai thác Dữ liệu Đa dự án`)
Với các dự án mới ngoài `CD45`, bạn xem và tải dữ liệu trực tiếp qua màn hình **Khai thác Dữ liệu Đa dự án**:
1. Chọn dự án mới ở góc trái trên cùng → bấm menu **`Khai thác Dữ liệu Đa dự án`** ở cột trái.
2. Sử dụng thanh bộ lọc phía trên:
   - **API REDCap:** chọn nguồn dữ liệu cụ thể (hoặc để `Tất cả API`).
   - **Đơn vị / DAG:** lọc theo từng tỉnh/nhóm đơn vị.
   - **Trạng thái Form:** lọc hồ sơ đã hoàn tất (`2 - Complete`), chưa duyệt (`1 - Unverified`) hoặc chưa xong (`0 - Incomplete`).
   - **Từ khóa:** gõ mã khách hàng/hồ sơ (`RecordId`), tên đơn vị hoặc bất kỳ nội dung nào bên trong phiếu trả lời.
   - Bấm **`Lọc`** (hoặc bấm nút **`↺`** để xóa bộ lọc về mặc định).
3. **Xem trọn bộ câu hỏi của 1 hồ sơ:** bấm biểu tượng **`</>`** ở cột `JSON` cuối mỗi dòng để mở cửa sổ xem chi tiết toàn bộ câu trả lời của phiếu đó.
4. **Xuất dữ liệu ra Excel:** bấm nút xanh **`Xuất Excel (.xlsx)`** ở góc trên phải để tải bảng dữ liệu đang lọc về máy tính (hỗ trợ tối đa **5.000 dòng** mỗi lần xuất, cột tiêu đề tự lấy theo câu hỏi REDCap).
   - *Lưu ý:* Với dự án mới, bạn xuất Excel trực tiếp tại đây thay vì vào mục *Báo cáo định kỳ* (mục đó chỉ áp dụng riêng cho mẫu báo cáo của `CD45`).

## 5. Cần làm gì khi thấy thanh cảnh báo Hết hạn / Chỉ đọc (Mode A)?
- **Thanh vàng `SẮP HẾT HẠN`:** dự án còn dưới 30 ngày sử dụng — thông báo sớm cho Quản trị viên để gia hạn.
- **Thanh vàng `ÂN HẠN (GRACE)`:** dự án vừa quá hạn; bạn vẫn vào xem số liệu được nhưng các nút tạo mới/chỉnh sửa/xóa đã bị khóa tạm thời.
- **Thanh đỏ `MODE A — CHỈ ĐỌC`:** dự án đã hết hạn chính thức. Bạn **vẫn xem lại được dữ liệu cũ, xuất Excel ở mục Khai thác Dữ liệu và tải gói khóa sổ (.ZIP)** trong thời gian cho phép; nếu cố thao tác ghi/xóa, hệ thống sẽ hiện màn hình ổ khóa màu vàng thông báo chế độ Chỉ đọc.

---

# PHẦN C — HỎI ĐÁP NHANH (FAQ)

1. **Admin vừa tạo dự án mới và thêm API REDCap xong, nhưng vào `Khai thác Dữ liệu Đa dự án` thấy bảng trống?**
   → Hãy kiểm tra 2 bước: (1) Vào Tab **`API Registry, Drift & Sync`** bấm **`Drift/Meta`** để kéo bộ câu hỏi; (2) Vào **`Quản lý Đồng bộ Dữ liệu Tự động`** (`/SyncData/Index`) bấm nút **`Đồng bộ`** cho API đó để kéo dữ liệu lần đầu (vì công tắc Auto-Sync mặc định đang tắt).
2. **Đã tạo tài khoản cho nhân sự mới nhưng đăng nhập vào không thấy dự án mới?**
   → Cần vào Tab **`Ma trận Phân quyền & Excel`** → bấm **`+ Gán quyền`** để gán tài khoản đó vào đúng dự án (kèm Vai trò và Phạm vi tỉnh).
3. **Nhóm dự án vừa thêm câu hỏi mới trên REDCap, sao trên bảng Khai thác Dữ liệu chưa hiện cột mới?**
   → Admin vào Tab **`API Registry, Drift & Sync`** → bấm **`Drift/Meta`** trên dòng API tương ứng để cập nhật từ điển dữ liệu mới nhất, sau đó chạy **`Đồng bộ`** lại.
4. **Admin muốn sửa tên mô tả hoặc URL của API nhưng không nhớ lại Token REDCap cũ?**
   → Khi bấm **`Sửa`**, cứ **để trống ô Token REDCap** — hệ thống sẽ tự động giữ nguyên Token mã hóa cũ.
5. **Dự án đã hết hạn (`Expired`) rồi thì người dùng có còn lấy được số liệu báo cáo cũ không?**
   → **Có** (theo chế độ Mode A). Người dùng vẫn đăng nhập xem chỉ đọc, tải Excel trên Khai thác Dữ liệu và tải gói bàn giao `.ZIP` khóa sổ miễn còn trong thời hạn lưu trữ (`ArchiveAccessUntil`). Nếu dự án tiếp tục triển khai, Admin chỉ cần bấm **`Gia hạn`** ở Tab Portfolio là mọi quyền được mở lại ngay.
6. **Tại sao đang ở dự án mới mà vào `Báo cáo định kỳ` bấm Xuất báo cáo lại bị từ chối?**
   → Mục *Báo cáo định kỳ* được thiết kế cố định cho 3 mẫu báo cáo đặc thù của dự án `CD45`. Với các dự án REDCap mới, hãy xuất Excel tại **`Khai thác Dữ liệu Đa dự án`** hoặc yêu cầu Admin tạo gói **`Snapshot .ZIP`**.

---

> [!NOTE]
> **Ghi chú dành riêng cho đợt kiểm thử UAT trước khi bàn giao chính thức:** Hiện trên bản `staging` vừa phát hiện 3 lỗi nhỏ về tên trường kết nối ở giao diện `/ControlProject/Index` (`AddMonths` thay vì `AddedMonths` ở nút `+6/+12/+24 tháng` trong cửa sổ Gia hạn; `PlainToken` thay vì `PlainTokenApi` khi lưu Token API qua UI; link nhanh Tab 5 `#archive` ở menu trái). Khi chưa vá 3 điểm này, thao tác Gia hạn vẫn dùng được ngay bằng ô **Hoặc chọn ngày kết thúc mới** và Tab 5 mở bằng nút tab **`Snapshot, Bàn giao & Audit`** trực tiếp trên trang.
