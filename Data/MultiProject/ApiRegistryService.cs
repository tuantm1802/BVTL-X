using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Data.MultiProject
{
    public class ApiRegistryService : IApiRegistryService
    {
        private static readonly Regex ApiCodeRegex = new Regex("^[A-Za-z0-9_.-]{2,50}$", RegexOptions.Compiled);

        private readonly IApiRegistryRepository _repo;
        private readonly ISecretProtector _secretProtector;
        private readonly IApiBase _apiBase;

        public ApiRegistryService(
            IApiRegistryRepository repo = null,
            ISecretProtector secretProtector = null,
            IApiBase apiBase = null)
        {
            _repo = repo ?? new ApiRegistryRepository();
            _secretProtector = secretProtector ?? new SecretProtector();
            _apiBase = apiBase ?? new ApiBase();
        }

        public List<ApiRegistryItemDto> GetApisByProject(string maDuAn = null)
        {
            var rows = _repo.GetApis(maDuAn) ?? new List<ApiStoredRecordDto>();
            return rows.Select(ToSafeItemDto).ToList();
        }

        public ApiRegistryItemDto GetApiById(int apiId)
        {
            var row = _repo.GetApiById(apiId);
            return row == null ? null : ToSafeItemDto(row);
        }

        public ProjectOperationResult<ApiRegistryItemDto> SaveApi(
            ApiUpsertRequest request,
            string actorUserName,
            long? actorUserId,
            string ipAddress,
            DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            if (request == null)
                return ProjectOperationResult<ApiRegistryItemDto>.Fail("INVALID_REQUEST", "Dữ liệu API không được để trống.");

            var apiCode = (request.Api_Code ?? string.Empty).Trim();
            if (!ApiCodeRegex.IsMatch(apiCode))
                return ProjectOperationResult<ApiRegistryItemDto>.Fail("INVALID_API_CODE", "Mã API chỉ gồm chữ, số, _, ., - (độ dài 2-50).");

            if (string.IsNullOrWhiteSpace(request.MaDuAn))
                return ProjectOperationResult<ApiRegistryItemDto>.Fail("INVALID_PROJECT_CODE", "Bắt buộc chọn dự án cho API.");

            var hrefApi = (request.HrefApi ?? string.Empty).Trim();
            if (!IsValidHttpUrl(hrefApi))
                return ProjectOperationResult<ApiRegistryItemDto>.Fail("INVALID_URL", "URL API phải dùng giao thức http:// hoặc https:// hợp lệ.");

            if (!string.IsNullOrWhiteSpace(request.BaseServerUrl) && !IsValidHttpUrl(request.BaseServerUrl.Trim()))
                return ProjectOperationResult<ApiRegistryItemDto>.Fail("INVALID_BASE_URL", "BaseServerUrl phải dùng giao thức http:// hoặc https:// hợp lệ.");

            if (request.TimeoutSeconds < 5 || request.TimeoutSeconds > 600)
                return ProjectOperationResult<ApiRegistryItemDto>.Fail("INVALID_TIMEOUT", "TimeoutSeconds phải trong khoảng 5-600 giây.");

            if (request.MaxRetries < 0 || request.MaxRetries > 10)
                return ProjectOperationResult<ApiRegistryItemDto>.Fail("INVALID_RETRIES", "MaxRetries phải trong khoảng 0-10.");

            var isUpdate = request.Api_Id > 0;
            ApiStoredRecordDto existing = null;
            if (isUpdate)
            {
                existing = _repo.GetApiById(request.Api_Id);
                if (existing == null)
                    return ProjectOperationResult<ApiRegistryItemDto>.Fail("API_NOT_FOUND", "Không tìm thấy API.");
            }
            else
            {
                if (_repo.GetApiByCode(apiCode) != null)
                    return ProjectOperationResult<ApiRegistryItemDto>.Fail("DUPLICATE_API_CODE", "Mã API đã tồn tại: " + apiCode);
                if (string.IsNullOrWhiteSpace(request.PlainTokenApi))
                    return ProjectOperationResult<ApiRegistryItemDto>.Fail("TOKEN_REQUIRED", "Bắt buộc nhập TokenApi khi tạo mới.");
            }

            string resolvedExportMode;
            if (!string.IsNullOrWhiteSpace(request.ExportMode))
            {
                resolvedExportMode = string.Equals(request.ExportMode.Trim(), "REPORT", StringComparison.OrdinalIgnoreCase)
                    ? "REPORT"
                    : "RECORD";
            }
            else if (isUpdate && !string.IsNullOrWhiteSpace(existing.ExportMode))
            {
                resolvedExportMode = existing.ExportMode.Trim().ToUpperInvariant();
            }
            else
            {
                resolvedExportMode = "RECORD";
            }

            if (string.Equals(resolvedExportMode, "REPORT", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(request.ReportId))
                return ProjectOperationResult<ApiRegistryItemDto>.Fail(
                    "EXPORT_MODE_REPORT_REQUIRES_REPORTID",
                    "ExportMode=REPORT yêu cầu phải có ReportId.");

            string storedToken;
            bool isEncrypted;
            string keyVersion;
            DateTime? tokenUpdatedAt;
            string maskedPreview;

            if (!string.IsNullOrWhiteSpace(request.PlainTokenApi))
            {
                var plainToken = request.PlainTokenApi.Trim();
                try
                {
                    storedToken = _secretProtector.Protect(plainToken, out keyVersion);
                }
                catch (InvalidOperationException)
                {
                    return ProjectOperationResult<ApiRegistryItemDto>.Fail(
                        "SECRET_KEY_NOT_CONFIGURED",
                        "Chưa cấu hình SecretMasterKeyBase64 hợp lệ để mã hóa TokenApi.");
                }
                isEncrypted = true;
                tokenUpdatedAt = evalTime;
                maskedPreview = _secretProtector.Mask(plainToken);
            }
            else
            {
                storedToken = existing.TokenApi;
                isEncrypted = existing.IsTokenEncrypted;
                keyVersion = existing.TokenKeyVersion;
                tokenUpdatedAt = existing.TokenLastUpdatedAt;
                maskedPreview = string.IsNullOrEmpty(existing.TokenMaskedPreview)
                    ? _secretProtector.Mask(existing.TokenApi)
                    : existing.TokenMaskedPreview;
            }

            string resolvedRawOrLabel;
            if (!string.IsNullOrWhiteSpace(request.RawOrLabel))
            {
                resolvedRawOrLabel = string.Equals(request.RawOrLabel.Trim(), "raw", StringComparison.OrdinalIgnoreCase)
                    ? "raw"
                    : "label";
            }
            else if (isUpdate && !string.IsNullOrWhiteSpace(existing.RawOrLabel))
            {
                resolvedRawOrLabel = existing.RawOrLabel;
            }
            else
            {
                resolvedRawOrLabel = string.IsNullOrWhiteSpace(request.TableNameSaveData) ? "raw" : "label";
            }

            var record = new ApiStoredRecordDto
            {
                Api_Id = isUpdate ? existing.Api_Id : 0,
                Api_Code = apiCode,
                MaDuAn = request.MaDuAn.Trim(),
                NameSyncdata = string.IsNullOrWhiteSpace(request.NameSyncdata) ? null : request.NameSyncdata.Trim(),
                HrefApi = hrefApi,
                BaseServerUrl = string.IsNullOrWhiteSpace(request.BaseServerUrl) ? null : request.BaseServerUrl.Trim(),
                TypeApi = request.TypeApi,
                TokenApi = storedToken,
                TableNameSaveData = string.IsNullOrWhiteSpace(request.TableNameSaveData) ? null : request.TableNameSaveData.Trim(),
                IsActive = request.IsActive,
                ReportId = string.IsNullOrWhiteSpace(request.ReportId) ? null : request.ReportId.Trim(),
                TimeReCall = request.TimeReCall,
                FormNames = string.IsNullOrWhiteSpace(request.FormNames) ? null : request.FormNames.Trim(),
                FilterLogic = string.IsNullOrWhiteSpace(request.FilterLogic) ? null : request.FilterLogic.Trim(),
                ExportDataAccessGroups = request.ExportDataAccessGroups,
                TimeoutSeconds = request.TimeoutSeconds,
                MaxRetries = request.MaxRetries,
                IsTokenEncrypted = isEncrypted,
                TokenKeyVersion = keyVersion,
                TokenLastUpdatedAt = tokenUpdatedAt,
                TokenMaskedPreview = maskedPreview,
                LastSyncStatus = isUpdate ? existing.LastSyncStatus : null,
                LastRecordCount = isUpdate ? existing.LastRecordCount : null,
                RawOrLabel = resolvedRawOrLabel,
                ExportMode = resolvedExportMode
            };

            if (isUpdate)
            {
                _repo.UpdateApi(record);
            }
            else
            {
                record.Api_Id = _repo.InsertApi(record);
            }

            var detail = _secretProtector.RedactText(string.Format(
                "ApiCode={0};Url={1};TokenRotated={2};Preview={3};ExportDAG={4}",
                record.Api_Code,
                record.HrefApi,
                !string.IsNullOrWhiteSpace(request.PlainTokenApi),
                record.TokenMaskedPreview,
                record.ExportDataAccessGroups));

            _repo.WriteAuditLog(new AuditLogDto
            {
                UserId = actorUserId,
                UserName = actorUserName,
                MaDuAn = record.MaDuAn,
                ActionCode = isUpdate ? "API_UPDATE" : "API_CREATE",
                TargetType = "API",
                TargetId = record.Api_Id.ToString(),
                DetailRedacted = detail,
                IpAddress = ipAddress,
                CreatedDate = evalTime
            });

            return ProjectOperationResult<ApiRegistryItemDto>.Ok(
                ToSafeItemDto(record),
                isUpdate ? "Cập nhật cấu hình API thành công." : "Tạo cấu hình API thành công.");
        }

        public ProjectOperationResult<bool> DeactivateApi(
            int apiId,
            string actorUserName,
            long? actorUserId,
            string ipAddress,
            DateTime? now = null)
        {
            var existing = _repo.GetApiById(apiId);
            if (existing == null)
                return ProjectOperationResult<bool>.Fail("API_NOT_FOUND", "Không tìm thấy API.");

            _repo.SetApiActive(apiId, false);
            _repo.WriteAuditLog(new AuditLogDto
            {
                UserId = actorUserId,
                UserName = actorUserName,
                MaDuAn = existing.MaDuAn,
                ActionCode = "API_DEACTIVATE",
                TargetType = "API",
                TargetId = apiId.ToString(),
                DetailRedacted = "ApiCode=" + existing.Api_Code,
                IpAddress = ipAddress,
                CreatedDate = now ?? DateTime.Now
            });

            return ProjectOperationResult<bool>.Ok(true, "Đã vô hiệu hóa API.");
        }

        public string ResolveDecryptedToken(string storedToken, string keyVersion = null)
        {
            if (string.IsNullOrEmpty(storedToken)) return string.Empty;
            if (_secretProtector.IsProtected(storedToken))
                return _secretProtector.Unprotect(storedToken, keyVersion);
            return storedToken;
        }

        public async Task<ApiConnectionTestResult> TestConnectionAsync(
            int apiId,
            string actorUserName = null,
            long? actorUserId = null,
            string ipAddress = null)
        {
            var api = _repo.GetApiById(apiId);
            if (api == null)
            {
                return new ApiConnectionTestResult
                {
                    Success = false,
                    HttpStatus = 404,
                    MessageRedacted = "Không tìm thấy API."
                };
            }

            string token;
            try
            {
                token = ResolveDecryptedToken(api.TokenApi, api.TokenKeyVersion);
            }
            catch (Exception ex)
            {
                return new ApiConnectionTestResult
                {
                    Success = false,
                    HttpStatus = 500,
                    MessageRedacted = _secretProtector.RedactText("Không thể giải mã TokenApi: " + ex.Message)
                };
            }

            var res = await TestConnectionRawAsync(api.HrefApi, token, Math.Min(api.TimeoutSeconds > 0 ? api.TimeoutSeconds : 30, 60));

            _repo.WriteAuditLog(new AuditLogDto
            {
                UserId = actorUserId,
                UserName = actorUserName,
                MaDuAn = api.MaDuAn,
                ActionCode = "API_TEST_CONNECTION",
                TargetType = "API",
                TargetId = api.Api_Id.ToString(),
                DetailRedacted = _secretProtector.RedactText(string.Format("Success={0};Http={1};LatencyMs={2}", res.Success, res.HttpStatus, res.LatencyMs)),
                IpAddress = ipAddress,
                CreatedDate = DateTime.Now
            });

            return res;
        }

        public async Task<ApiConnectionTestResult> TestConnectionRawAsync(string hrefApi, string plainToken, int timeoutSeconds = 30)
        {
            if (!IsValidHttpUrl(hrefApi))
            {
                return new ApiConnectionTestResult
                {
                    Success = false,
                    HttpStatus = 400,
                    MessageRedacted = "URL API phải dùng http:// hoặc https:// hợp lệ."
                };
            }
            if (string.IsNullOrWhiteSpace(plainToken))
            {
                return new ApiConnectionTestResult
                {
                    Success = false,
                    HttpStatus = 400,
                    MessageRedacted = "TokenApi không được để trống."
                };
            }

            var sw = Stopwatch.StartNew();
            try
            {
                var response = await _apiBase.TestRedcapConnectionAsync(hrefApi.Trim(), plainToken.Trim(), timeoutSeconds);
                sw.Stop();
                var body = response.Content != null ? await response.Content.ReadAsStringAsync() : string.Empty;
                var redactedBody = _secretProtector.RedactText(body ?? string.Empty).Replace(plainToken.Trim(), "[REDACTED]");

                if (!response.IsSuccessStatusCode)
                {
                    return new ApiConnectionTestResult
                    {
                        Success = false,
                        HttpStatus = (int)response.StatusCode,
                        LatencyMs = sw.ElapsedMilliseconds,
                        MessageRedacted = redactedBody.Length > 300 ? redactedBody.Substring(0, 300) : redactedBody
                    };
                }

                string version = null;
                string title = null;
                int? fieldCount = null;
                if (!string.IsNullOrWhiteSpace(body))
                {
                    var trimmed = body.Trim();
                    if (trimmed.StartsWith("{"))
                    {
                        var obj = JObject.Parse(trimmed);
                        title = (string)obj["project_title"];
                    }
                    else if (trimmed.StartsWith("["))
                    {
                        var arr = JArray.Parse(trimmed);
                        fieldCount = arr.Count;
                    }
                    else
                    {
                        version = trimmed.Length > 32 ? trimmed.Substring(0, 32) : trimmed;
                    }
                }

                return new ApiConnectionTestResult
                {
                    Success = true,
                    HttpStatus = (int)response.StatusCode,
                    LatencyMs = sw.ElapsedMilliseconds,
                    RedcapVersion = version,
                    ProjectTitle = title,
                    FieldCount = fieldCount,
                    MessageRedacted = "Kết nối REDCap thành công."
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                var msg = _secretProtector.RedactText(ex.Message ?? string.Empty).Replace(plainToken.Trim(), "[REDACTED]");
                return new ApiConnectionTestResult
                {
                    Success = false,
                    HttpStatus = 0,
                    LatencyMs = sw.ElapsedMilliseconds,
                    MessageRedacted = msg
                };
            }
        }

        public async Task<ProjectOperationResult<MetadataSyncResultDto>> SyncDataDictionaryAndDetectDriftAsync(
            int apiId,
            string actorUserName,
            long? actorUserId,
            string ipAddress,
            DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            var api = _repo.GetApiById(apiId);
            if (api == null)
                return ProjectOperationResult<MetadataSyncResultDto>.Fail("API_NOT_FOUND", "Không tìm thấy API.");

            if (!IsValidHttpUrl(api.HrefApi))
                return ProjectOperationResult<MetadataSyncResultDto>.Fail("INVALID_URL", "URL API không hợp lệ.");

            string token;
            try
            {
                token = ResolveDecryptedToken(api.TokenApi, api.TokenKeyVersion);
            }
            catch (Exception ex)
            {
                return ProjectOperationResult<MetadataSyncResultDto>.Fail(
                    "TOKEN_DECRYPT_FAILED",
                    _secretProtector.RedactText("Không thể giải mã TokenApi: " + ex.Message));
            }

            var response = await _apiBase.FetchRedcapMetadataAsync(api.HrefApi, token, api.TimeoutSeconds > 0 ? api.TimeoutSeconds : 60);
            var body = response.Content != null ? await response.Content.ReadAsStringAsync() : string.Empty;
            if (!response.IsSuccessStatusCode)
            {
                var safeBody = _secretProtector.RedactText(body ?? string.Empty).Replace(token, "[REDACTED]");
                return ProjectOperationResult<MetadataSyncResultDto>.Fail(
                    "REDCAP_METADATA_ERROR",
                    "REDCap trả lỗi HTTP " + (int)response.StatusCode + ": " + (safeBody.Length > 250 ? safeBody.Substring(0, 250) : safeBody));
            }

            var currentFields = ParseRedcapMetadataJson(body, api.MaDuAn, api.Api_Id, evalTime);
            var latestVersion = _repo.GetLatestDictVersion(api.MaDuAn, api.Api_Id);
            var previousFields = latestVersion > 0
                ? (_repo.GetDataDictionary(api.MaDuAn, api.Api_Id, latestVersion) ?? new List<RedcapDataDictionaryDto>())
                : new List<RedcapDataDictionaryDto>();

            var driftItems = latestVersion > 0
                ? ComputeSchemaDrift(previousFields, currentFields)
                : new List<SchemaDriftItemDto>();

            var nextVersion = latestVersion + 1;
            _repo.SaveDataDictionaryVersion(api.MaDuAn, api.Api_Id, nextVersion, currentFields);

            var syncResult = new MetadataSyncResultDto
            {
                Api_Id = api.Api_Id,
                MaDuAn = api.MaDuAn,
                DictVersion = nextVersion,
                TotalFields = currentFields.Count,
                AddedCount = driftItems.Count(d => d.ChangeType == "ADDED"),
                RemovedCount = driftItems.Count(d => d.ChangeType == "REMOVED"),
                ModifiedCount = driftItems.Count(d => d.ChangeType == "MODIFIED"),
                HasDrift = driftItems.Count > 0,
                DriftItems = driftItems
            };

            _repo.WriteAuditLog(new AuditLogDto
            {
                UserId = actorUserId,
                UserName = actorUserName,
                MaDuAn = api.MaDuAn,
                ActionCode = "API_METADATA_SYNC",
                TargetType = "API",
                TargetId = api.Api_Id.ToString(),
                DetailRedacted = string.Format("Version={0};Fields={1};Added={2};Removed={3};Modified={4}",
                    syncResult.DictVersion, syncResult.TotalFields, syncResult.AddedCount, syncResult.RemovedCount, syncResult.ModifiedCount),
                IpAddress = ipAddress,
                CreatedDate = evalTime
            });

            return ProjectOperationResult<MetadataSyncResultDto>.Ok(syncResult, "Đồng bộ Data Dictionary thành công.");
        }

        public List<RedcapDataDictionaryDto> GetDataDictionary(string maDuAn, int apiId)
        {
            if (string.IsNullOrWhiteSpace(maDuAn)) return new List<RedcapDataDictionaryDto>();
            return _repo.GetDataDictionary(maDuAn.Trim(), apiId) ?? new List<RedcapDataDictionaryDto>();
        }

        public static List<SchemaDriftItemDto> ComputeSchemaDrift(
            List<RedcapDataDictionaryDto> previous,
            List<RedcapDataDictionaryDto> current)
        {
            var prevMap = (previous ?? new List<RedcapDataDictionaryDto>())
                .Where(f => !string.IsNullOrWhiteSpace(f.FieldName))
                .GroupBy(f => f.FieldName.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var currMap = (current ?? new List<RedcapDataDictionaryDto>())
                .Where(f => !string.IsNullOrWhiteSpace(f.FieldName))
                .GroupBy(f => f.FieldName.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var drifts = new List<SchemaDriftItemDto>();

            foreach (var kv in currMap.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                RedcapDataDictionaryDto oldField;
                if (!prevMap.TryGetValue(kv.Key, out oldField))
                {
                    drifts.Add(new SchemaDriftItemDto
                    {
                        FieldName = kv.Value.FieldName,
                        FormName = kv.Value.FormName,
                        ChangeType = "ADDED",
                        OldSummary = null,
                        NewSummary = SummarizeField(kv.Value)
                    });
                }
                else
                {
                    var oldSum = SummarizeField(oldField);
                    var newSum = SummarizeField(kv.Value);
                    if (!string.Equals(oldSum, newSum, StringComparison.Ordinal))
                    {
                        drifts.Add(new SchemaDriftItemDto
                        {
                            FieldName = kv.Value.FieldName,
                            FormName = kv.Value.FormName,
                            ChangeType = "MODIFIED",
                            OldSummary = oldSum,
                            NewSummary = newSum
                        });
                    }
                }
            }

            foreach (var kv in prevMap.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!currMap.ContainsKey(kv.Key))
                {
                    drifts.Add(new SchemaDriftItemDto
                    {
                        FieldName = kv.Value.FieldName,
                        FormName = kv.Value.FormName,
                        ChangeType = "REMOVED",
                        OldSummary = SummarizeField(kv.Value),
                        NewSummary = null
                    });
                }
            }

            return drifts;
        }

        public static List<RedcapDataDictionaryDto> ParseRedcapMetadataJson(string json, string maDuAn, int apiId, DateTime syncedAt)
        {
            var list = new List<RedcapDataDictionaryDto>();
            if (string.IsNullOrWhiteSpace(json)) return list;

            var arr = JArray.Parse(json);
            foreach (var item in arr.OfType<JObject>())
            {
                var fieldName = (string)item["field_name"];
                if (string.IsNullOrWhiteSpace(fieldName)) continue;

                var reqStr = (string)item["required_field"];
                bool? isReq = string.IsNullOrWhiteSpace(reqStr)
                    ? (bool?)null
                    : string.Equals(reqStr.Trim(), "y", StringComparison.OrdinalIgnoreCase);

                list.Add(new RedcapDataDictionaryDto
                {
                    MaDuAn = maDuAn,
                    Api_Id = apiId,
                    FieldName = fieldName.Trim(),
                    FormName = (string)item["form_name"],
                    FieldType = (string)item["field_type"],
                    FieldLabel = (string)item["field_label"],
                    ChoicesJson = (string)item["select_choices_or_calculations"],
                    ValidationType = (string)item["text_validation_type_or_show_slider_number"],
                    TextMin = (string)item["text_validation_min"],
                    TextMax = (string)item["text_validation_max"],
                    IsRequired = isReq,
                    BranchingLogic = (string)item["branching_logic"],
                    SyncedAt = syncedAt
                });
            }
            return list;
        }

        private static string SummarizeField(RedcapDataDictionaryDto f)
        {
            return string.Format("form={0}|type={1}|val={2}|req={3}|choices={4}",
                f.FormName ?? "",
                f.FieldType ?? "",
                f.ValidationType ?? "",
                f.IsRequired.HasValue ? (f.IsRequired.Value ? "y" : "n") : "",
                f.ChoicesJson ?? "");
        }

        private static bool IsValidHttpUrl(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri)
                   && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        private ApiRegistryItemDto ToSafeItemDto(ApiStoredRecordDto row)
        {
            var preview = !string.IsNullOrEmpty(row.TokenMaskedPreview)
                ? row.TokenMaskedPreview
                : _secretProtector.Mask(row.TokenApi);

            return new ApiRegistryItemDto
            {
                Api_Id = row.Api_Id,
                Api_Code = row.Api_Code,
                MaDuAn = row.MaDuAn,
                NameSyncdata = row.NameSyncdata,
                HrefApi = row.HrefApi,
                BaseServerUrl = row.BaseServerUrl,
                TypeApi = row.TypeApi,
                TableNameSaveData = row.TableNameSaveData,
                IsActive = row.IsActive,
                ReportId = row.ReportId,
                TimeReCall = row.TimeReCall,
                FormNames = row.FormNames,
                FilterLogic = row.FilterLogic,
                ExportDataAccessGroups = row.ExportDataAccessGroups,
                TimeoutSeconds = row.TimeoutSeconds > 0 ? row.TimeoutSeconds : 120,
                MaxRetries = row.MaxRetries >= 0 ? row.MaxRetries : 3,
                IsTokenEncrypted = row.IsTokenEncrypted || _secretProtector.IsProtected(row.TokenApi),
                TokenKeyVersion = row.TokenKeyVersion,
                TokenLastUpdatedAt = row.TokenLastUpdatedAt,
                TokenMaskedPreview = preview,
                LastSyncStatus = row.LastSyncStatus,
                LastRecordCount = row.LastRecordCount,
                RawOrLabel = row.RawOrLabel,
                ExportMode = string.IsNullOrWhiteSpace(row.ExportMode) ? "RECORD" : row.ExportMode
            };
        }
    }
}
