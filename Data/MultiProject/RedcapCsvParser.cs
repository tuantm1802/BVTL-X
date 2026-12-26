using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Data.MultiProject
{
    public static class RedcapCsvParser
    {
        private static readonly HashSet<string> ForbiddenTokenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "token", "tokenapi", "plaintoken", "plaintokenapi", "api_token", "apitoken", "redcaptoken"
        };

        /// <summary>
        /// Bộ đọc CSV chuẩn RFC 4180 (hỗ trợ UTF-8 BOM, dấu ngoặc kép có dấu phẩy / xuống dòng, escape "").
        /// </summary>
        public static List<List<string>> ParseCsv(string csvText)
        {
            var rows = new List<List<string>>();
            if (string.IsNullOrEmpty(csvText)) return rows;

            // Strip UTF-8 BOM if present
            if (csvText[0] == '\uFEFF')
                csvText = csvText.Substring(1);

            var currentRow = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < csvText.Length; i++)
            {
                char c = csvText[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < csvText.Length && csvText[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        field.Append(c);
                    }
                }
                else
                {
                    if (c == '"')
                    {
                        inQuotes = true;
                    }
                    else if (c == ',')
                    {
                        currentRow.Add(field.ToString());
                        field.Clear();
                    }
                    else if (c == '\r')
                    {
                        if (i + 1 < csvText.Length && csvText[i + 1] == '\n')
                            i++;
                        currentRow.Add(field.ToString());
                        field.Clear();
                        if (currentRow.Any(cell => !string.IsNullOrEmpty(cell)))
                            rows.Add(currentRow);
                        currentRow = new List<string>();
                    }
                    else if (c == '\n')
                    {
                        currentRow.Add(field.ToString());
                        field.Clear();
                        if (currentRow.Any(cell => !string.IsNullOrEmpty(cell)))
                            rows.Add(currentRow);
                        currentRow = new List<string>();
                    }
                    else
                    {
                        field.Append(c);
                    }
                }
            }

            if (field.Length > 0 || currentRow.Count > 0)
            {
                currentRow.Add(field.ToString());
                if (currentRow.Any(cell => !string.IsNullOrEmpty(cell)))
                    rows.Add(currentRow);
            }

            return rows;
        }

        /// <summary>
        /// Đọc file Data Dictionary CSV chuẩn REDCap (hoặc header API JSON) và ánh xạ sang RedcapDataDictionaryDto (Source='UPLOAD').
        /// </summary>
        public static List<RedcapDataDictionaryDto> ParseRedcapDataDictionaryCsv(string csvText, string maDuAn, int apiId, DateTime syncedAt)
        {
            var rows = ParseCsv(csvText);
            if (rows.Count < 2)
                throw new InvalidOperationException("File Data Dictionary CSV phải có dòng tiêu đề và ít nhất 1 dòng dữ liệu.");

            var headerMap = BuildHeaderMap(rows[0]);

            int colFieldName = FindCol(headerMap, "variable / field name", "field_name");
            if (colFieldName < 0)
                throw new InvalidOperationException("Thiếu cột bắt buộc 'Variable / Field Name' (hoặc 'field_name') trong file CSV.");

            int colFormName = FindCol(headerMap, "form name", "form_name");
            int colSection = FindCol(headerMap, "section header", "section_header");
            int colFieldType = FindCol(headerMap, "field type", "field_type");
            int colFieldLabel = FindCol(headerMap, "field label", "field_label");
            int colChoices = FindCol(headerMap, "choices, calculations, or slider labels", "select_choices_or_calculations");
            int colValType = FindCol(headerMap, "text validation type or show slider number", "text_validation_type_or_show_slider_number");
            int colMin = FindCol(headerMap, "text validation min", "text_validation_min");
            int colMax = FindCol(headerMap, "text validation max", "text_validation_max");
            int colIdentifier = FindCol(headerMap, "identifier?", "identifier");
            int colBranching = FindCol(headerMap, "branching logic (show field only if...)", "branching_logic");
            int colRequired = FindCol(headerMap, "required field?", "required_field");
            int colAnnotation = FindCol(headerMap, "field annotation", "field_annotation");

            var list = new List<RedcapDataDictionaryDto>();
            int order = 0;

            for (int r = 1; r < rows.Count; r++)
            {
                var row = rows[r];
                var fieldName = GetCell(row, colFieldName);
                if (string.IsNullOrWhiteSpace(fieldName)) continue;

                order++;
                var reqStr = GetCell(row, colRequired);
                bool? isReq = string.IsNullOrWhiteSpace(reqStr)
                    ? (bool?)null
                    : string.Equals(reqStr.Trim(), "y", StringComparison.OrdinalIgnoreCase);

                var idStr = GetCell(row, colIdentifier);
                bool? isIdentifier = string.IsNullOrWhiteSpace(idStr)
                    ? (bool?)null
                    : string.Equals(idStr.Trim(), "y", StringComparison.OrdinalIgnoreCase);

                list.Add(new RedcapDataDictionaryDto
                {
                    MaDuAn = maDuAn,
                    Api_Id = apiId,
                    FieldName = fieldName.Trim(),
                    FormName = NullIfWhiteSpace(GetCell(row, colFormName)),
                    SectionHeader = NullIfWhiteSpace(GetCell(row, colSection)),
                    FieldType = NullIfWhiteSpace(GetCell(row, colFieldType)),
                    FieldLabel = NullIfWhiteSpace(GetCell(row, colFieldLabel)),
                    ChoicesJson = NullIfWhiteSpace(GetCell(row, colChoices)),
                    ValidationType = NullIfWhiteSpace(GetCell(row, colValType)),
                    TextMin = NullIfWhiteSpace(GetCell(row, colMin)),
                    TextMax = NullIfWhiteSpace(GetCell(row, colMax)),
                    IsRequired = isReq,
                    IsIdentifier = isIdentifier,
                    BranchingLogic = NullIfWhiteSpace(GetCell(row, colBranching)),
                    FieldAnnotation = NullIfWhiteSpace(GetCell(row, colAnnotation)),
                    FieldOrder = order,
                    Source = "UPLOAD",
                    SyncedAt = syncedAt
                });
            }

            if (list.Count == 0)
                throw new InvalidOperationException("Không tìm thấy trường hợp lệ nào trong file Data Dictionary CSV.");

            return list;
        }

        /// <summary>
        /// Đọc file CSV import hàng loạt API — TỪ CHỐI nếu có cột token chứa giá trị không rỗng.
        /// </summary>
        public static ProjectOperationResult<List<ApiBulkImportRowDto>> ParseApiImportCsv(string csvText)
        {
            var rows = ParseCsv(csvText);
            if (rows.Count < 2)
                return ProjectOperationResult<List<ApiBulkImportRowDto>>.Fail("INVALID_IMPORT_FILE", "File CSV phải có dòng tiêu đề và ít nhất 1 dòng dữ liệu.");

            var headerMap = BuildHeaderMap(rows[0]);

            // Security rule: never accept API tokens in bulk import files
            var tokenCols = headerMap
                .Where(kv => ForbiddenTokenHeaders.Contains(kv.Key))
                .Select(kv => kv.Value)
                .ToList();

            if (tokenCols.Count > 0)
            {
                for (int r = 1; r < rows.Count; r++)
                {
                    foreach (var tc in tokenCols)
                    {
                        if (!string.IsNullOrWhiteSpace(GetCell(rows[r], tc)))
                        {
                            return ProjectOperationResult<List<ApiBulkImportRowDto>>.Fail(
                                "TOKEN_NOT_ALLOWED_IN_IMPORT_FILE",
                                "Tệp import hàng loạt KHÔNG được phép chứa giá trị Token API. Vui lòng xóa cột token và nhập token trực tiếp trên giao diện sau khi import.");
                        }
                    }
                }
            }

            int colMaDuAn = FindCol(headerMap, "maduan", "ma_du_an");
            int colApiCode = FindCol(headerMap, "api_code", "apicode");
            int colName = FindCol(headerMap, "namesyncdata", "name", "ten_api");
            int colHref = FindCol(headerMap, "hrefapi", "url", "href_api");
            int colExportMode = FindCol(headerMap, "exportmode", "export_mode");
            int colForms = FindCol(headerMap, "formnames", "form_names", "forms");
            int colReportId = FindCol(headerMap, "reportid", "report_id");
            int colFilter = FindCol(headerMap, "filterlogic", "filter_logic");
            int colTime = FindCol(headerMap, "timerecall", "timeloop", "time_recall");
            int colActive = FindCol(headerMap, "isactive", "is_active");

            if (colMaDuAn < 0 || colApiCode < 0 || colHref < 0)
                return ProjectOperationResult<List<ApiBulkImportRowDto>>.Fail(
                    "MISSING_REQUIRED_COLUMNS",
                    "Thiếu cột bắt buộc (MaDuAn, Api_Code, HrefApi) trong tệp import API.");

            var result = new List<ApiBulkImportRowDto>();
            for (int r = 1; r < rows.Count; r++)
            {
                var row = rows[r];
                var code = GetCell(row, colApiCode);
                var maDuAn = GetCell(row, colMaDuAn);
                var href = GetCell(row, colHref);
                if (string.IsNullOrWhiteSpace(code) && string.IsNullOrWhiteSpace(maDuAn) && string.IsNullOrWhiteSpace(href))
                    continue;

                int? timeVal = null;
                var rawTime = GetCell(row, colTime);
                if (!string.IsNullOrWhiteSpace(rawTime) && int.TryParse(rawTime.Trim(), out int parsedTime))
                    timeVal = parsedTime;

                bool? activeVal = null;
                var rawActive = GetCell(row, colActive);
                if (!string.IsNullOrWhiteSpace(rawActive))
                {
                    var norm = rawActive.Trim().ToLowerInvariant();
                    activeVal = norm == "1" || norm == "true" || norm == "yes" || norm == "y";
                }

                result.Add(new ApiBulkImportRowDto
                {
                    RowNumber = r + 1,
                    MaDuAn = NullIfWhiteSpace(maDuAn),
                    Api_Code = NullIfWhiteSpace(code),
                    NameSyncdata = NullIfWhiteSpace(GetCell(row, colName)),
                    HrefApi = NullIfWhiteSpace(href),
                    ExportMode = NullIfWhiteSpace(GetCell(row, colExportMode)),
                    FormNames = NullIfWhiteSpace(GetCell(row, colForms)),
                    ReportId = NullIfWhiteSpace(GetCell(row, colReportId)),
                    FilterLogic = NullIfWhiteSpace(GetCell(row, colFilter)),
                    TimeReCall = timeVal,
                    IsActive = activeVal
                });
            }

            return ProjectOperationResult<List<ApiBulkImportRowDto>>.Ok(result);
        }

        private static Dictionary<string, int> BuildHeaderMap(List<string> headerRow)
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int c = 0; c < headerRow.Count; c++)
            {
                var key = (headerRow[c] ?? string.Empty).Trim().ToLowerInvariant();
                if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key))
                    map[key] = c;
            }
            return map;
        }

        private static int FindCol(Dictionary<string, int> map, params string[] names)
        {
            foreach (var name in names)
            {
                int idx;
                if (map.TryGetValue(name, out idx)) return idx;
            }
            return -1;
        }

        private static string GetCell(List<string> row, int col)
        {
            if (col < 0 || col >= row.Count) return null;
            return row[col];
        }

        private static string NullIfWhiteSpace(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
    }
}
