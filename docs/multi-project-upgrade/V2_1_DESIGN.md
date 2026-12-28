# Thiết Kế DAS v2.1 — Đồng Bộ, Cấu Hình API Và Báo Cáo Động Cho Dự Án `GENERIC_REDCAP`

> **Trạng thái:** Bản nháp để review · **Ngày:** 2026-12-25
> **Cơ sở:** repo `BVTL-X`, nhánh `staging` @ `c3dfb11` (sau `DAS-00` → `DAS-15`)
> **Tiếp nối:** các hạng mục đánh số `DAS-16` → `DAS-24`, chia thành Waves 6–9
> **Vị trí đề xuất trong repo:** `docs/multi-project-upgrade/V2_1_DESIGN.md`

---

## 1. Mục tiêu và phạm vi

### 1.1 Vấn đề cần giải quyết

Bản v2.0 lưu được JSON thô của dự án REDCap mới và hiển thị dạng bảng. Ba việc sau vẫn chưa làm được nếu không sửa code:

1. Đồng bộ một dự án REDCap có cấu trúc khác giả định hiện tại (khóa không tên `record_id`, có nhiều đợt thu thập, dữ liệu lớn).
2. Nạp cấu hình API mà không phải gõ tay từng trường.
3. Dựng chỉ số, báo cáo, dashboard cho dự án mới.

### 1.2 Mục tiêu v2.1

| # | Mục tiêu | Thước đo |
|---|---|---|
| M1 | Đồng bộ đúng mọi kiểu dự án REDCap phổ biến | 3 dự án mẫu (classic, repeating, longitudinal có DAG) đồng bộ không lỗi, số bản ghi khớp REDCap |
| M2 | Thêm dự án mới chỉ cần URL và token | Admin không phải gõ tên form, tên trường khóa, chế độ đơn vị |
| M3 | Báo cáo dạng đếm, tổng, tỷ lệ, phân tổ không cần code | Admin tự tạo được chỉ số và báo cáo định kỳ cho dự án thí điểm |
| M4 | Phân quyền theo đơn vị có hiệu lực với dự án mới | User phạm vi `Custom` chỉ thấy bản ghi của đơn vị được gán, ở mọi màn hình |
| M5 | Không ảnh hưởng `CD45` | Bộ test hiện có vẫn đạt 100%, bảng `CD45_*` và `SP_CD45_*` không đổi |

### 1.3 Ngoài phạm vi

- Nguồn dữ liệu không phải REDCap. Thiết kế có để sẵn điểm mở rộng (mục 4.5) nhưng không hiện thực.
- Chuyển các báo cáo `CD45` sang engine mới.
- Ghép dữ liệu giữa nhiều dự án hoặc nhiều API trong một chỉ số.
- Trình soạn công thức tự do. Chỉ số v2.1 dùng tập phép toán cố định (mục 8.2).

---

## 2. Nguyên tắc thiết kế

1. **Chỉ bổ sung.** Mọi thay đổi schema là thêm bảng, thêm cột, script chạy lặp lại an toàn, theo đúng quy ước của `SQL_MultiProject_v2_Schema.sql`.
2. **Không sinh DDL lúc chạy.** Không tạo bảng hay cột theo từng dự án. Tên trường REDCap luôn là *dữ liệu*, không bao giờ là định danh SQL.
3. **Fail-closed.** Khi không xác định được phạm vi đơn vị của user thì không trả dữ liệu.
4. **Cấu hình có phiên bản và có nhật ký.** Định nghĩa chỉ số, mẫu báo cáo, hồ sơ dự án đều tăng version khi sửa và ghi `BVTL_AUDIT_LOG`.
5. **Bật theo cờ.** Mỗi năng lực mới gắn một Feature Flag theo dự án, mặc định tắt.
6. **Kiểm chứng bằng REDCap thật.** Mỗi wave có tiêu chí nghiệm thu chạy trên một dự án REDCap thử nghiệm, không chỉ test giả lập HTTP.

---

## 3. Kiến trúc tổng thể

```mermaid
flowchart TB
    subgraph SRC["REDCap"]
        R1["content=project / metadata / instrument\nevent / dag / repeatingFormsEvents"]
        R2["content=record (theo lô)"]
    end

    subgraph CFG["Gói A — Cấu hình tự động"]
        A1["Discovery Service"]
        A2["REDCAP_PROJECT_PROFILE"]
        A3["REDCAP_DATA_DICTIONARY (mở rộng)"]
        A4["Import Excel/CSV · Upload Dictionary CSV · JSON mẫu"]
    end

    subgraph SYNC["Gói B + C — Đồng bộ và kho dữ liệu"]
        B1["Sync Engine v2\n(lô, tăng dần, upsert theo khối)"]
        B2["REDCAP_RAW_RECORD (+EventName, +UnitCode)"]
        B3["REDCAP_RECORD_VALUE (kho giá trị phẳng)"]
    end

    subgraph SEC["Gói D — Phạm vi đơn vị"]
        D1["BVTL_DU_AN_UNIT"]
        D2["ProjectUnitScopeService"]
    end

    subgraph RPT["Gói E + F — Chỉ số và báo cáo"]
        E1["REDCAP_INDICATOR_DEF (mở rộng)"]
        E2["Indicator Engine"]
        E3["REDCAP_INDICATOR_RESULT"]
        F1["REDCAP_REPORT_DEF"]
        F2["Report Renderer · Dashboard · Excel · Định kỳ"]
    end

    subgraph OPS["Gói G"]
        G1["REDCAP_DQ_ISSUE"]
        G2["Snapshot đầy đủ · PII theo identifier"]
    end

    R1 --> A1 --> A2 & A3
    A4 --> A3
    A2 --> B1
    R2 --> B1 --> B2 --> B3
    A2 --> D1
    D1 --> D2
    B3 --> E2
    E1 --> E2 --> E3 --> F2
    F1 --> F2
    D2 --> E2 & F2
    B3 --> G1
    B2 --> G2
```

---

## 4. Gói A — Hồ sơ dự án REDCap và tự nạp cấu hình API (`DAS-16`, `DAS-17`)

### 4.1 Hiện trạng

- Admin gõ tay `Api_Code`, URL, token, `FormNames`, `ReportId`, `Export DAG`.
- Hệ thống không biết trường khóa, dự án có nhiều đợt hay không, có form lặp hay không.
- `BVTL_API.RawOrLabel` không được ghi khi tạo API qua `ApiRegistryRepository`, nên mặc định thành `label`.

### 4.2 Bảng mới `REDCAP_PROJECT_PROFILE`

Một dòng cho mỗi `Api_Id`, là kết quả khám phá từ REDCap.

| Cột | Kiểu | Nguồn REDCap |
|---|---|---|
| `Api_Id` (PK) | INT | |
| `MaDuAn` | VARCHAR(50) | |
| `RedcapVersion` | VARCHAR(30) | `content=version` |
| `RedcapProjectId`, `ProjectTitle` | INT, NVARCHAR(500) | `content=project` |
| `RecordIdField` | VARCHAR(150) | trường đầu tiên của `content=metadata` |
| `IsLongitudinal`, `HasRepeating` | BIT | `content=project` |
| `InstrumentsJson` | NVARCHAR(MAX) | `content=instrument` |
| `EventsJson`, `FormEventMapJson` | NVARCHAR(MAX) | `content=event`, `content=formEventMapping` (chỉ khi longitudinal) |
| `RepeatingJson` | NVARCHAR(MAX) | `content=repeatingFormsEvents` (chỉ khi có lặp) |
| `DagsJson` | NVARCHAR(MAX) | `content=dag` |
| `ExportFieldNamesJson` | NVARCHAR(MAX) | `content=exportFieldNames` (ánh xạ checkbox) |
| `ProfileHash`, `DiscoveredAt`, `WarningsJson` | | tính nội bộ |

Mỗi lệnh gọi được phép thất bại riêng (token thiếu quyền). Khi đó hồ sơ vẫn được lưu kèm cảnh báo trong `WarningsJson`, trừ `metadata` là bắt buộc.

> **Cần xác nhận:** tên tham số và phiên bản REDCap tối thiểu của các lệnh trên phải đối chiếu với máy chủ REDCap đang dùng trước khi code.

### 4.3 Mở rộng bảng hiện có

`BVTL_API` thêm:

| Cột | Ý nghĩa | Mặc định |
|---|---|---|
| `ExportMode` | `RECORD` hoặc `REPORT` | `RECORD` cho API mới; backfill `REPORT` cho API đang có `ReportId` |
| `BatchSize` | số bản ghi mỗi lô | 500 |
| `IncrementalEnabled` | cho phép kéo phần thay đổi | 0 |
| `LastFullSyncAt`, `IncrementalCursor` | mốc đồng bộ | NULL |

`RawOrLabel` đã có sẵn, chỉ cần ghi giá trị `raw` khi tạo API cho dự án `GENERIC_REDCAP`.

`REDCAP_DATA_DICTIONARY` thêm: `FieldOrder`, `SectionHeader`, `IsIdentifier` (cột `identifier` của REDCap), `FieldAnnotation`, `Source` (`API` / `UPLOAD` / `INFERRED`).

### 4.4 Bốn đường nạp cấu hình

**(1) Tự khám phá từ URL và token — đường chính.**

```mermaid
sequenceDiagram
    participant AD as Admin
    participant UI as Wizard bước 3
    participant SV as Discovery Service
    participant RC as REDCap
    AD->>UI: Nhập URL + token
    UI->>SV: POST /Api/Discover (token chưa lưu)
    SV->>RC: version, project, metadata, instrument, dag, ...
    RC-->>SV: Hồ sơ dự án
    SV-->>UI: Đề xuất cấu hình + cảnh báo
    AD->>UI: Tick form cần lấy, xác nhận
    UI->>SV: POST /Api/SaveApi (kèm hồ sơ)
    SV->>SV: Lưu API, PROFILE, DICTIONARY v1, danh mục đơn vị
```

Nội dung đề xuất trả về giao diện:

- `Api_Code` gợi ý từ mã dự án và `RedcapProjectId`.
- Danh sách form để tick chọn (thay cho ô `FormNames` gõ tay).
- `UnitMappingMode = DAG` nếu dự án có DAG; ngược lại liệt kê các trường kiểu dropdown/radio để chọn làm đơn vị.
- `RawOrLabel = raw`, `ExportMode = RECORD`.
- Cảnh báo: token thiếu quyền, dự án longitudinal, số trường đánh dấu định danh.

**(2) Nhập hàng loạt API bằng Excel/CSV.** Tái dùng cơ chế Import của Ma trận phân quyền. Cột: `MaDuAn`, `Api_Code`, `NameSyncdata`, `HrefApi`, `ExportMode`, `FormNames`, `ReportId`, `FilterLogic`, `TimeLoop`, `IsActive`. File **không chứa token**; API tạo ra ở trạng thái "chờ token" và không đồng bộ cho tới khi admin nhập token và chạy khám phá.

**(3) Tải lên Data Dictionary CSV của REDCap.** Dùng khi chưa có token hoặc máy chủ chưa mở API. Đọc file từ điển chuẩn của REDCap, ghi vào `REDCAP_DATA_DICTIONARY` với `Source = 'UPLOAD'`. Khi sau này kéo được metadata qua API thì tạo `DictVersion` mới và chạy so sánh Schema Drift như thường.

**(4) Suy luận từ JSON hoặc CSV dữ liệu mẫu.** Dùng khi chỉ có một file dữ liệu xuất. Suy ra tên trường, kiểu (số, ngày, văn bản), nhóm checkbox theo mẫu `ten___ma`. Ghi `Source = 'INFERRED'`; giao diện hiển thị rõ đây là từ điển tạm, chưa có nhãn và danh sách lựa chọn.

### 4.5 Điểm mở rộng cho nguồn không phải REDCap

Tách `ISourceConnector` (khám phá cấu trúc, liệt kê khóa, lấy lô bản ghi) khỏi `GenericRedcapSyncHandler`. v2.1 chỉ có một hiện thực là REDCap. Đường (4) ở trên là nền cho một connector "JSON/CSV tải lên" về sau.

### 4.6 Sửa giao diện kèm theo

- Wizard kiểm tra kết quả `SaveApi`; nếu thất bại thì báo lỗi và giữ nguyên bước, không báo "thành công".
- Sửa ba lệch tên trường đã biết (`PlainTokenApi`, `AddedMonths`, `MessageRedacted`) và thêm link `#archive`.
- Khi lưu API với `ExportMode = REPORT` mà thiếu `ReportId` thì từ chối ngay ở server.

---

## 5. Gói B — Sync Engine v2 (`DAS-18`)

### 5.1 Khóa bản ghi

Khóa duy nhất mới của `REDCAP_RAW_RECORD`:

`(MaDuAn, Api_Id, RecordId, EventName, RepeatInstrument, RepeatInstance)`

- Thêm cột `EventName VARCHAR(150) NOT NULL DEFAULT ''`, lấy từ `redcap_event_name`.
- `RecordId` đọc từ trường có tên `REDCAP_PROJECT_PROFILE.RecordIdField`, không gắn cứng `record_id`.
- Thay ràng buộc `UQ_REDCAP_RAW_RECORD`. Bảng này chưa có dữ liệu trên Production nên thay ràng buộc là an toàn.

### 5.2 Dựng yêu cầu gửi REDCap

| `ExportMode` | Tham số |
|---|---|
| `RECORD` | `content=record`, `type=flat`, `forms[]` nếu admin chọn form (kèm `fields[0]=<RecordIdField>`), `events[]` nếu chọn đợt |
| `REPORT` | `content=report`, `report_id` bắt buộc |

Chung: `rawOrLabel=raw`, `exportDataAccessGroups=true` khi hồ sơ có DAG, `filterLogic` nếu có.

Lưu mã (`raw`) thay vì nhãn có ba lợi ích: đổi nhãn trên REDCap không làm toàn bộ bản ghi bị coi là thay đổi, điều kiện chỉ số ổn định, và bộ kiểm tra chất lượng so đúng mã. Nhãn được tra từ Data Dictionary lúc hiển thị.

### 5.3 Đồng bộ theo lô

1. Lấy danh sách khóa: `content=record`, `fields[0]=<RecordIdField>`.
2. Chia thành lô `BatchSize` khóa, mỗi lô gọi `records[]`.
3. Mỗi lô ghi xuống DB bằng **một** lệnh: tham số bảng (TVP) vào thủ tục `SP_REDCAP_RAW_UPSERT`. Thủ tục so `PayloadHash`, thêm hoặc cập nhật `REDCAP_RAW_RECORD`, rồi làm mới `REDCAP_RECORD_VALUE` cho các dòng thay đổi (mục 6).
4. Bộ nhớ dùng tối đa bằng một lô, không phụ thuộc kích thước dự án.

Thay thế cho cách hiện tại: tải toàn bộ vào một chuỗi, rồi mỗi bản ghi mở một kết nối và chạy hai truy vấn.

### 5.4 Đồng bộ tăng dần

- Lượt `INCR`: thêm `dateRangeBegin = IncrementalCursor − 10 phút`. Chỉ thêm và cập nhật, **không** đánh dấu xóa.
- Lượt `FULL`: chạy theo lịch thưa hơn (mặc định mỗi đêm). Chỉ khi mọi lô thành công mới đánh dấu `IsDeletedInSource` cho bản ghi không còn ở nguồn.
- API có `FilterLogic` hoặc `ExportMode = REPORT` luôn chạy `FULL` và không đánh dấu xóa, như hành vi hiện tại.

> **Cần xác nhận:** `dateRangeBegin` có trên phiên bản REDCap đang dùng hay không. Nếu không, giữ `IncrementalEnabled = 0` và chỉ chạy `FULL` theo lô.

### 5.5 Các sửa đổi khác

| Hạng mục | Hiện tại | v2.1 |
|---|---|---|
| Trạng thái form | Lấy trường `_complete` đầu tiên | Mỗi `_complete` là một giá trị trong kho phẳng; `FormCompleteStatus` giữ giá trị nhỏ nhất để tương thích |
| Lỗi REDCap | Chỉ ghi "REDCap error response" | Ghi nội dung lỗi đã che bí mật, cắt 500 ký tự |
| Timeout | `HttpClient` cố định 5 phút | Client riêng cho REDCap, timeout theo từng lô |
| Schema Drift | Admin bấm tay hằng tuần | Lượt `FULL` so `ProfileHash`; nếu đổi thì tự tạo `DictVersion` mới và gửi thông báo |
| Đơn vị | Tính lại mỗi lần đọc | Lưu cột `UnitCode` lúc đồng bộ (mục 7) |

`BVTL_API_SYNC_LOG` thêm: `SyncMode`, `BatchCount`, `RecordsSkipped`, `RecordsMarkedDeleted`, `DurationMs`.

### 5.6 Kiểm thử

Ba dự án REDCap thử nghiệm làm chuẩn: classic có khóa tên tùy ý, có form lặp, longitudinal có DAG. Phản hồi thật được ghi lại làm dữ liệu cố định cho test tự động; ngoài ra có một bộ test tích hợp chạy thẳng vào REDCap thử nghiệm, kích hoạt bằng biến môi trường.

---

## 6. Gói C — Kho giá trị phẳng `REDCAP_RECORD_VALUE` (`DAS-19`)

### 6.1 Vì sao cần

Chỉ số, tìm kiếm và kiểm tra chất lượng đều phải lọc theo giá trị trường. JSON trong `NVARCHAR(MAX)` không đánh chỉ mục được.

### 6.2 Phương án đã cân nhắc

| Phương án | Ưu | Nhược | Kết luận |
|---|---|---|---|
| `JSON_VALUE` trực tiếp trên `PayloadJson` | Không thêm bảng | Quét toàn bộ, không chỉ mục, chậm khi vượt vài chục nghìn dòng | Chỉ dùng cho xem chi tiết một bản ghi |
| Bảng rộng riêng cho từng dự án | Truy vấn nhanh, quen thuộc | Sinh DDL lúc chạy, giới hạn số cột, vỡ khi form đổi | Loại |
| **Bảng giá trị dạng dọc (chọn)** | Một bảng cho mọi dự án, có chỉ mục, tên trường là dữ liệu nên không có bề mặt SQL injection | Truy vấn nhiều điều kiện dùng `EXISTS`, số dòng lớn | Chọn |

### 6.3 Cấu trúc

| Cột | Kiểu | Ghi chú |
|---|---|---|
| `RawRecordId` | BIGINT | khóa ngoại tới `REDCAP_RAW_RECORD.Id` |
| `MaDuAn`, `Api_Id` | | lặp lại để lọc nhanh |
| `FieldName` | VARCHAR(150) | tên trường gốc; checkbox dùng tên gốc, không kèm `___ma` |
| `ChoiceCode` | VARCHAR(50) | mã lựa chọn với checkbox, rỗng với trường khác |
| `ValueText` | NVARCHAR(400) | cắt ngắn; văn bản dài vẫn nằm trong JSON |
| `ValueNum` | DECIMAL(18,4) NULL | điền khi chuyển được sang số |
| `ValueDate` | DATETIME NULL | điền khi chuyển được sang ngày |

- Khóa chính nhóm: `(RawRecordId, FieldName, ChoiceCode)`.
- Chỉ mục phụ: `(MaDuAn, Api_Id, FieldName, ValueText)` kèm `RawRecordId, ValueNum, ValueDate`.
- Chỉ lưu giá trị khác rỗng. Checkbox chỉ lưu lựa chọn được tick.
- Nén trang.

### 6.4 Nạp dữ liệu

Trong `SP_REDCAP_RAW_UPSERT`, với mỗi bản ghi mới hoặc đổi hash: xóa giá trị cũ, chèn lại từ `OPENJSON(PayloadJson)`. Bản ghi không đổi thì không động tới.

Có thêm lệnh quản trị "Dựng lại kho giá trị" theo dự án, dùng sau khi nâng cấp hoặc khi nghi lệch.

### 6.5 Ước lượng kích thước

Số dòng ≈ số bản ghi × số trường có giá trị. Ví dụ 20.000 bản ghi × 150 trường có giá trị ≈ 3 triệu dòng, nằm trong khả năng của SQL Server 2019 với chỉ mục như trên. Cần số liệu thật của dự án lớn nhất dự kiến để chốt (mục 13).

---

## 7. Gói D — Phân quyền theo đơn vị và Khai thác Dữ liệu v2 (`DAS-20`)

### 7.1 Vá tạm cho v2.0.1 (trước Go-Live)

Ở `GenericExplorerController`: nếu user không phải Admin và phạm vi hiệu lực khác `All` thì từ chối truy cập, kèm thông báo yêu cầu admin cấp phạm vi `All` hoặc chờ v2.1. Đây là cách fail-closed rẻ nhất khi chưa có ánh xạ đơn vị.

### 7.2 Danh mục đơn vị theo dự án

Bảng `BVTL_DU_AN_UNIT`:

| Cột | Ý nghĩa |
|---|---|
| `MaDuAn`, `UnitCode` (khóa) | `UnitCode` là mã DAG hoặc giá trị của `UnitMappingField` |
| `UnitName` | tên hiển thị, lấy từ DAG hoặc nhãn lựa chọn |
| `CityCode` NULL | mã tỉnh do admin gán |
| `IsActive` | |

Tự điền từ `DagsJson` của hồ sơ dự án, hoặc từ danh sách lựa chọn của `UnitMappingField`. Đơn vị mới xuất hiện trong dữ liệu được thêm tự động với `CityCode = NULL` và báo cho admin.

Giao diện: thêm mục "Đơn vị" trong tab Portfolio, cho admin gán tỉnh cho từng đơn vị.

### 7.3 Xác định phạm vi

`IProjectUnitScopeService.GetAllowedUnits(user, maDuAn)`:

| Trường hợp | Kết quả |
|---|---|
| Admin, hoặc `CityScopeMode = All` | không lọc |
| `Inherit` | đơn vị có `CityCode` thuộc danh sách tỉnh của user (áp dụng cùng ánh xạ 34/63 tỉnh như `ScopeCityCodeFilter`) |
| `Custom` | đơn vị có `CityCode` hoặc chính `UnitCode` nằm trong `CustomCityCodes` |
| Đơn vị có `CityCode = NULL` | chỉ Admin và `All` thấy |
| Dự án `UnitMappingMode = None` | mọi user được gán dự án thấy toàn bộ; ghi rõ trong hướng dẫn |
| Danh sách kết quả rỗng | từ chối, không trả dữ liệu |

### 7.4 Thực thi

- `REDCAP_RAW_RECORD` thêm cột `UnitCode`, tính lúc đồng bộ bằng `ProjectUnitResolver`. Đổi `UnitMappingMode` thì chạy lại lệnh tính đơn vị cho dự án.
- Mọi truy vấn dữ liệu dự án mới đi qua repository nhận danh sách đơn vị được phép và lọc **trong SQL**. Áp dụng cho Khai thác Dữ liệu, xuất Excel, chỉ số, báo cáo, dashboard.
- Tải gói Snapshot: gói chứa dữ liệu mọi đơn vị, nên chỉ Admin và user phạm vi `All` được tải.

### 7.5 Khai thác Dữ liệu v2

| Hạng mục | Hiện tại | v2.1 |
|---|---|---|
| Phân trang | Nạp 5.000 dòng mới nhất rồi lọc trong bộ nhớ | `OFFSET/FETCH` trong SQL, tổng số dòng đúng |
| Tìm từ khóa | Tìm chuỗi trong JSON đã nạp | Tìm theo `RecordId` hoặc theo trường chọn, qua kho giá trị |
| Cột | 40 cột đầu của từ điển | Chọn theo form, ghi nhớ lựa chọn |
| Giá trị | Nhãn lưu sẵn | Mã, hiển thị nhãn tra từ từ điển, có nút chuyển mã/nhãn |
| Xuất | Lặp truy vấn tới 26 lần, tối đa 5.000 dòng | Một truy vấn, giới hạn cấu hình được; vượt ngưỡng thì xuất CSV |

---

## 8. Gói E — Engine chỉ số (`DAS-21`)

### 8.1 Mở rộng `REDCAP_INDICATOR_DEF`

Cột hiện có: `MaDuAn`, `IndicatorCode`, `IndicatorName`, `GroupByField`, `FilterJson`, `DisplayOrder`, `IsActive`.

Thêm:

| Cột | Ý nghĩa |
|---|---|
| `Api_Id` | nguồn dữ liệu của chỉ số |
| `AggType` | `COUNT`, `COUNT_DISTINCT`, `SUM`, `AVG`, `MIN`, `MAX`, `RATIO` |
| `CountUnit` | `RECORD` (đếm theo `RecordId`) hoặc `ROW` (đếm theo dòng: lượt khám, phiếu lặp) |
| `ValueField` | trường lấy giá trị cho `SUM`/`AVG`/`MIN`/`MAX` |
| `DateField` | trường ngày để xếp bản ghi vào kỳ báo cáo |
| `NumeratorCode`, `DenominatorCode` | hai chỉ số thành phần khi `AggType = RATIO` |
| `Description`, `FormatHint` | ghi chú và định dạng hiển thị |
| `DefVersion`, `CreatedBy/Date`, `UpdatedBy/Date` | phiên bản và dấu vết |

Thêm ràng buộc duy nhất `(MaDuAn, IndicatorCode)`.

### 8.2 Ngữ pháp `FilterJson`

```json
{
  "scope": "record",
  "all": [
    { "field": "gioi_tinh", "op": "eq", "value": "2" },
    { "any": [
        { "field": "nhom_kh", "op": "in", "value": ["1", "2"] },
        { "field": "tuoi", "op": "gte", "value": 18 }
    ]},
    { "field": "dich_vu", "op": "checked", "value": "3" },
    { "form": "phieu_tu_van", "op": "complete" }
  ]
}
```

| Nhóm | Phép toán |
|---|---|
| So sánh | `eq`, `ne`, `in`, `nin` |
| Số và ngày | `gt`, `gte`, `lt`, `lte`, `between` |
| Rỗng | `empty`, `notempty` |
| Checkbox | `checked`, `unchecked` |
| Văn bản | `contains` |
| Form | `complete` (trạng thái form bằng 2) |
| Ghép | `all`, `any`, `not`, lồng tối đa 3 tầng |

`scope`:

- `record`: một điều kiện đúng nếu **bất kỳ dòng nào** của bản ghi thỏa. Dùng khi ghép trường ở form chính với trường ở form lặp.
- `row`: mọi điều kiện phải đúng trên **cùng một dòng**. Dùng khi đếm lượt.

### 8.3 Tham số lúc chạy

- **Kỳ:** từ ngày, đến ngày, áp trên `DateField`. Kiểu kỳ: tháng, quý, năm, hoặc tháng lệch ngày bắt đầu (ví dụ 26 đến 25) cấu hình theo dự án.
- **Đơn vị:** danh sách từ `ProjectUnitScopeService`, không nhận từ trình duyệt.
- **Phân tổ:** tối đa hai chiều, chọn trong: đơn vị, kỳ, một trường phân loại (radio, dropdown, checkbox).

### 8.4 Biên dịch sang SQL

1. Đọc `FilterJson` thành cây điều kiện.
2. Kiểm tra: mọi `field` phải có trong phiên bản từ điển mới nhất; phép toán hợp với kiểu trường; giá trị `eq`/`in` của trường lựa chọn phải thuộc danh sách mã.
3. Sinh SQL có hình dạng cố định: mỗi điều kiện là một `EXISTS` trên `REDCAP_RECORD_VALUE`. Tên trường và giá trị đều truyền bằng tham số.

Ví dụ: đếm khách hàng nữ có ngày tư vấn trong kỳ, phân tổ theo đơn vị.

```sql
SELECT r.UnitCode, COUNT(DISTINCT r.RecordId) AS Value
FROM dbo.REDCAP_RAW_RECORD r
JOIN dbo.REDCAP_RECORD_VALUE d                 -- dòng neo: dòng chứa DateField
  ON d.RawRecordId = r.Id AND d.FieldName = @DateField
WHERE r.MaDuAn = @MaDuAn AND r.Api_Id = @ApiId
  AND r.IsDeletedInSource = 0
  AND d.ValueDate >= @From AND d.ValueDate < @To
  AND r.UnitCode IN (SELECT UnitCode FROM @AllowedUnits)
  AND EXISTS (                                  -- scope = record
        SELECT 1
        FROM dbo.REDCAP_RAW_RECORD r2
        JOIN dbo.REDCAP_RECORD_VALUE v ON v.RawRecordId = r2.Id
        WHERE r2.MaDuAn = r.MaDuAn AND r2.Api_Id = r.Api_Id
          AND r2.RecordId = r.RecordId AND r2.IsDeletedInSource = 0
          AND v.FieldName = @f1 AND v.ValueText = @v1)
GROUP BY r.UnitCode;
```

Quy ước "dòng neo": `DateField` và `ValueField` được đọc trên cùng một dòng; điều kiện `scope = record` được xét trên mọi dòng của bản ghi đó.

### 8.5 Lưu kết quả

Bảng `REDCAP_INDICATOR_RESULT`: `MaDuAn`, `IndicatorCode`, `DefVersion`, `PeriodType`, `PeriodKey`, `UnitCode`, `Dim1Value`, `Dim2Value`, `Value`, `Numerator`, `Denominator`, `ComputedAt`, `SyncLogId`.

- Tính lại sau mỗi lượt đồng bộ thành công cho các kỳ chuẩn còn mở.
- Luôn lưu ở mức đơn vị; khi đọc thì cộng các đơn vị user được phép. `RATIO` tính lại từ tử số và mẫu số sau khi cộng.
- Kỳ tùy ý và phân tổ không chuẩn thì tính trực tiếp, không lưu.
- Báo cáo đã chốt giữ `DefVersion` lúc chốt, sửa định nghĩa sau đó không làm đổi số đã chốt.

Lưu ý: cộng theo đơn vị chỉ đúng với `COUNT_DISTINCT` khi mỗi bản ghi thuộc một đơn vị. Engine kiểm tra điều này lúc tính; nếu vi phạm thì tính trực tiếp trên tập đơn vị được phép thay vì cộng.

### 8.6 Giao diện dựng chỉ số

Ba bước, đặt trong Admin Console:

1. **Chọn nguồn và kiểu:** API, kiểu tổng hợp, đếm theo bản ghi hay theo dòng, trường ngày.
2. **Dựng điều kiện:** chọn trường theo nhãn tiếng Việt từ từ điển; trường lựa chọn hiện danh sách nhãn để tick; trường số và ngày hiện ô nhập khoảng.
3. **Xem thử và lưu:** hiển thị kết quả kỳ gần nhất, kèm danh sách 50 bản ghi thỏa điều kiện để đối chiếu với REDCap. Lưu thì tăng `DefVersion` và ghi `BVTL_AUDIT_LOG`.

Chuỗi chăm sóc (cascade) được biểu diễn bằng một dãy chỉ số có điều kiện lồng dần, không cần kiểu riêng.

### 8.7 Chưa hỗ trợ ở v2.1

- Khoảng thời gian giữa hai sự kiện (ví dụ số ngày từ sàng lọc đến điều trị).
- Khử trùng khách hàng theo tiêu chí khác `RecordId`.
- Ghép nhiều API hoặc nhiều dự án.

Các nhu cầu này đi theo đường SQL view ở mục 9.4.

---

## 9. Gói F — Mẫu báo cáo, dashboard động và báo cáo định kỳ (`DAS-22`, `DAS-23`)

### 9.1 Bảng `REDCAP_REPORT_DEF`

| Cột | Ý nghĩa |
|---|---|
| `MaDuAn`, `ReportCode` (duy nhất), `ReportName` | |
| `SourceType` | `INDICATORS` hoặc `SQL_VIEW` |
| `LayoutType` | `TABLE`, `PIVOT`, `DASHBOARD` |
| `DefinitionJson` | danh sách chỉ số, chiều hàng, chiều cột, biểu đồ |
| `PeriodType` | tháng, quý, năm, tháng lệch ngày |
| `IsScheduled` | có xuất định kỳ hay không |
| `ExcelTemplatePath` | mẫu Excel tùy chọn |
| `DefVersion`, `IsActive`, dấu vết | |

Ví dụ `DefinitionJson` cho báo cáo dạng bảng:

```json
{
  "rows":    [ { "indicator": "KH_MOI" }, { "indicator": "KH_SANG_LOC" }, { "indicator": "TY_LE_DUONG_TINH" } ],
  "columns": { "dimension": "unit" },
  "charts":  [ { "type": "bar", "indicators": ["KH_MOI", "KH_SANG_LOC"] } ]
}
```

### 9.2 Hiển thị và xuất

- Màn hình `/GenericReport`: chọn báo cáo, kỳ, đơn vị (trong phạm vi được phép), xem bảng và biểu đồ.
- Xuất Excel mặc định: một sheet theo bố cục bảng.
- Xuất theo mẫu: admin tải lên file `.xlsx` có ô đánh dấu dạng `{{IND:KH_MOI}}` hoặc vùng lặp theo đơn vị. Engine điền số vào mẫu. Cách này đáp ứng mẫu biểu nhà tài trợ mà không cần code C#.

### 9.3 Dashboard cho dự án mới

Khi dự án đang chọn là `GENERIC_REDCAP`, `/Home/Index` hiển thị:

- Thẻ có sẵn, không cần cấu hình: tổng bản ghi, phân bổ theo đơn vị, xu hướng theo tháng (theo trường ngày chính của dự án), tỷ lệ hoàn tất từng form, số cảnh báo chất lượng đang mở.
- Thẻ và biểu đồ ghim từ các chỉ số admin đã tạo.

### 9.4 Báo cáo phức tạp: SQL view và mẫu Excel

Với `SourceType = SQL_VIEW`:

- Dev hoặc DBA viết view hay thủ tục trong schema `rpt`, triển khai bằng script migration như mọi thay đổi DB khác. Tên đối tượng chọn từ danh sách có sẵn, **không gõ SQL trên giao diện**.
- Hợp đồng tham số bắt buộc: `@MaDuAn`, `@From`, `@To`, `@AllowedUnits`.
- Kết quả đổ vào bảng hoặc vào mẫu Excel giống báo cáo thường.

Như vậy báo cáo phức tạp cần một script SQL và một file mẫu, không cần build và triển khai lại ứng dụng.

### 9.5 Xuất định kỳ

Mở rộng `ReportExportService.ExecuteAllMonthlyReportsAsync` để duyệt theo dự án:

- `DREAMH`: giữ nguyên ba báo cáo hiện có.
- `GENERIC_REDCAP`: xuất mọi `REDCAP_REPORT_DEF` có `IsScheduled = 1`.

Kết quả ghi vào cùng kho báo cáo định kỳ, gắn `MaDuAn`, nên màn hình `/ScheduledReport` dùng lại được. Bỏ thông báo `REPORT_NOT_APPLICABLE_FOR_GENERIC_PROJECT` đối với dự án đã có mẫu báo cáo.

### 9.6 Cờ tính năng mới

`GENERIC_INDICATOR`, `GENERIC_REPORT`, `GENERIC_DASHBOARD`. Mặc định tắt; `MenuProjectFilterService` ẩn hiện menu theo cờ.

---

## 10. Gói G — Chất lượng dữ liệu, Snapshot và PII (`DAS-24`)

### 10.1 Lưu và hiển thị cảnh báo chất lượng

Bảng `REDCAP_DQ_ISSUE`: `MaDuAn`, `Api_Id`, `RawRecordId`, `RecordId`, `FieldName`, `RuleCode`, `Severity`, `Message`, `Status` (`Pending` / `Resolved` / `Ignored`), `FirstSeenAt`, `LastSeenAt`, `ResolvedBy`.

- Mỗi lượt đồng bộ: thêm cảnh báo mới, cập nhật `LastSeenAt`, tự đóng cảnh báo không còn xuất hiện.
- Màn hình danh sách theo dự án, lọc theo đơn vị (trong phạm vi), form, quy tắc; xuất Excel.
- Sửa bộ kiểm tra: dùng `RecordIdField` từ hồ sơ; so mã vì dữ liệu đã lưu dạng `raw`; trường có điều kiện hiển thị được đếm riêng là "chưa đánh giá" thay vì bỏ qua im lặng.
- **Quy tắc tùy biến:** admin định nghĩa quy tắc bằng chính ngữ pháp `FilterJson` ở mục 8.2 ("bản ghi thỏa điều kiện này là lỗi"). Không cần engine thứ hai.

### 10.2 Snapshot đầy đủ

| Hạng mục | Hiện tại | v2.1 |
|---|---|---|
| Số bản ghi | Tối đa 10.000, cắt im lặng | Toàn bộ, ghi theo luồng ra nhiều tệp |
| Bộ nhớ | Dựng ZIP trong `MemoryStream` | Ghi thẳng ra đĩa |
| Dự án `DREAMH` | Không có dữ liệu `CD45_*` | Xuất các bảng `CD45_*` theo danh sách cho phép |
| Nội dung thêm | | Hồ sơ dự án, danh mục đơn vị, định nghĩa chỉ số và báo cáo |
| Kiểm tra | SHA-256 từng tệp | Thêm đối chiếu số dòng trong gói với số dòng trong DB, ghi vào `manifest.json` |

### 10.3 Che PII

Tập trường cần che = trường có `IsIdentifier = 1` trong từ điển ∪ trường admin đánh dấu thêm ∪ danh sách từ khóa hiện có (giữ làm lưới an toàn). Giao diện từ điển hiển thị rõ trường nào đang được coi là định danh để admin rà trước khi bàn giao.

---

## 11. Tổng hợp thay đổi schema

Một script mới `SQL_MultiProject_v2_1_Schema.sql`, cùng quy ước với script v2.

| Loại | Đối tượng |
|---|---|
| Bảng mới | `REDCAP_PROJECT_PROFILE`, `REDCAP_RECORD_VALUE`, `BVTL_DU_AN_UNIT`, `REDCAP_INDICATOR_RESULT`, `REDCAP_REPORT_DEF`, `REDCAP_DQ_ISSUE` |
| Thêm cột | `BVTL_API` (5 cột), `REDCAP_DATA_DICTIONARY` (5 cột), `REDCAP_RAW_RECORD` (`EventName`, `UnitCode`), `REDCAP_INDICATOR_DEF` (mục 8.1), `BVTL_API_SYNC_LOG` (5 cột) |
| Đổi ràng buộc | `UQ_REDCAP_RAW_RECORD` thêm `EventName`; `REDCAP_INDICATOR_DEF` thêm duy nhất `(MaDuAn, IndicatorCode)` |
| Kiểu bảng, thủ tục | `TVP_RedcapRawRecord`, `TVP_UnitCode`, `SP_REDCAP_RAW_UPSERT`, `SP_REDCAP_VALUE_REBUILD` |
| Schema mới | `rpt` cho view báo cáo tùy biến |
| Cờ tính năng | `GENERIC_INDICATOR`, `GENERIC_REPORT`, `GENERIC_DASHBOARD` |

`BVTL_API_FIELD_MAPPING` không được dùng trong thiết kế này. Đề xuất giữ nguyên bảng, ghi chú "dự trữ", không thêm code.

---

## 12. Lộ trình và tiêu chí nghiệm thu

Ước lượng công dưới đây là ước lượng thô theo ngày-người, cần ước lượng lại sau khi chốt các câu hỏi ở mục 13.

| Wave | Hạng mục | Phụ thuộc | Ước lượng | Tiêu chí nghiệm thu |
|---|---|---|---|---|
| **v2.0.1** | Vá tạm phạm vi ở Khai thác Dữ liệu (7.1), sửa Wizard và ba lỗi giao diện (4.6) | | 2–3 | User phạm vi `Custom` bị từ chối ở dự án mới; tạo dự án kèm API qua Wizard thành công |
| **6** | `DAS-16` Hồ sơ dự án và khám phá · `DAS-18` Sync Engine v2 | | 10–14 | Ba dự án REDCap mẫu đồng bộ đúng số bản ghi; dự án 20.000 bản ghi chạy xong không vượt timeout |
| **6** | `DAS-17` Nhập Excel, tải từ điển CSV, suy luận JSON | `DAS-16` | 4–6 | Tải file từ điển REDCap chuẩn cho ra danh sách trường giống kéo qua API |
| **7** | `DAS-19` Kho giá trị phẳng · `DAS-20` Phạm vi đơn vị và Khai thác Dữ liệu v2 | Wave 6 | 10–12 | Tìm bản ghi bất kỳ trong dự án lớn dưới 2 giây; ma trận phân quyền đơn vị đạt 100% |
| **8** | `DAS-21` Engine chỉ số và giao diện dựng | Wave 7 | 12–18 | Bộ chỉ số của dự án thí điểm cho số khớp với cách tính tay trên dữ liệu xuất từ REDCap |
| **9** | `DAS-22` Mẫu báo cáo, Excel theo mẫu, định kỳ · `DAS-23` Dashboard động | Wave 8 | 10–14 | Báo cáo tháng của dự án thí điểm tự xuất đúng lịch, đúng mẫu |
| **9** | `DAS-24` Chất lượng dữ liệu, Snapshot, PII | Wave 7 | 6–8 | Gói Snapshot có số dòng khớp DB; trường `identifier` đều bị che |

Thứ tự này đặt việc sửa đồng bộ và phân quyền lên trước báo cáo, vì chỉ số tính trên dữ liệu sai hoặc lộ ra ngoài phạm vi thì không dùng được.

So với lộ trình `v2.1+` trong `PROJECT_OVERVIEW_AND_UPGRADE_REVIEW.md` mục 8: thiết kế này thay thế mục 1 (dashboard động) và mục 2 (trình dựng chỉ số), đồng thời bổ sung ba điều kiện tiên quyết mà lộ trình cũ chưa nêu là Sync Engine v2, kho giá trị phẳng và phạm vi đơn vị. Mục 3 (giao diện Telegram) và mục 4 (trang trợ giúp) giữ nguyên, không nằm trong tài liệu này.

---

## 13. Rủi ro và câu hỏi cần chốt

### 13.1 Rủi ro

| Rủi ro | Ảnh hưởng | Giảm thiểu |
|---|---|---|
| Phiên bản REDCap thiếu một số lệnh API | Khám phá hoặc đồng bộ tăng dần không chạy | Mỗi lệnh cho phép thất bại riêng; có đường tải từ điển CSV; `FULL` theo lô luôn dùng được |
| Token thiếu quyền (DAG, xuất toàn bộ) | Thiếu đơn vị hoặc thiếu dữ liệu | Khám phá báo rõ quyền thiếu ngay lúc thêm API |
| Kho giá trị phẳng lớn nhanh | Chậm, tốn đĩa | Chỉ lưu giá trị khác rỗng, nén trang, đo trên dự án lớn nhất trước khi chốt chỉ mục |
| Ngữ pháp chỉ số không đủ cho báo cáo thật | Vẫn phải code | Dùng báo cáo của dự án thí điểm để kiểm ngữ pháp trước khi làm giao diện; có đường SQL view |
| Admin gán sai tỉnh cho đơn vị | Lộ hoặc che nhầm dữ liệu | Đơn vị chưa gán mặc định ẩn; thay đổi ánh xạ ghi nhật ký |

### 13.2 Câu hỏi cần chủ dự án trả lời

1. Máy chủ REDCap đang dùng phiên bản nào, và token cấp cho DAS có những quyền gì?
2. Dự án mới đầu tiên dự kiến có bao nhiêu bản ghi, bao nhiêu trường, có form lặp hay nhiều đợt không?
3. Dự án đó cần những báo cáo nào? Cần danh sách cụ thể để kiểm ngữ pháp chỉ số.
4. Ai chịu trách nhiệm gán tỉnh cho từng đơn vị (DAG)?
5. Kỳ báo cáo lệch ngày (26 đến 25) có áp dụng cho dự án mới không?
6. Người dùng thường có được xem trường định danh trên màn hình Khai thác Dữ liệu không, hay cần một quyền riêng?
7. Có kế hoạch nhận dữ liệu từ nguồn ngoài REDCap trong 12 tháng tới không?
