using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using Data.MultiProject.RedcapSync;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Data.MultiProject
{
    public class RedcapDiscoveryService : IRedcapDiscoveryService
    {
        private readonly IApiRegistryRepository _apiRepo;
        private readonly IRedcapDiscoveryRepository _profileRepo;
        private readonly IApiBase _apiBase;
        private readonly ISecretProtector _secretProtector;

        public RedcapDiscoveryService(
            IApiRegistryRepository apiRepo = null,
            IRedcapDiscoveryRepository profileRepo = null,
            IApiBase apiBase = null,
            ISecretProtector secretProtector = null)
        {
            _apiRepo = apiRepo ?? new ApiRegistryRepository();
            _profileRepo = profileRepo ?? new RedcapDiscoveryRepository();
            _apiBase = apiBase ?? new ApiBase();
            _secretProtector = secretProtector ?? new SecretProtector();
        }

        public async Task<ProjectOperationResult<RedcapDiscoveryResultDto>> DiscoverAsync(
            RedcapDiscoveryRequest req,
            string actorUserName,
            long? actorUserId,
            string ip,
            DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;

            if (req == null)
                return ProjectOperationResult<RedcapDiscoveryResultDto>.Fail("INVALID_REQUEST", "Yêu cầu không được để trống.");

            // Resolve URL and token
            string url;
            string plainToken;

            if (req.ApiId.HasValue && req.ApiId.Value > 0 && string.IsNullOrWhiteSpace(req.PlainTokenApi))
            {
                var api = _apiRepo.GetApiById(req.ApiId.Value);
                if (api == null)
                    return ProjectOperationResult<RedcapDiscoveryResultDto>.Fail("API_NOT_FOUND", "Không tìm thấy API.");

                url = api.HrefApi;
                try
                {
                    plainToken = ResolveDecryptedToken(api.TokenApi, api.TokenKeyVersion);
                }
                catch (Exception ex)
                {
                    return ProjectOperationResult<RedcapDiscoveryResultDto>.Fail(
                        "TOKEN_DECRYPT_FAILED",
                        _secretProtector.RedactText("Không thể giải mã TokenApi: " + ex.Message));
                }
            }
            else
            {
                url = (req.HrefApi ?? string.Empty).Trim();
                plainToken = (req.PlainTokenApi ?? string.Empty).Trim();
            }

            if (string.IsNullOrWhiteSpace(url) || !IsValidHttpUrl(url))
                return ProjectOperationResult<RedcapDiscoveryResultDto>.Fail("INVALID_URL", "URL API phải dùng giao thức http:// hoặc https:// hợp lệ.");
            if (string.IsNullOrWhiteSpace(plainToken))
                return ProjectOperationResult<RedcapDiscoveryResultDto>.Fail("TOKEN_REQUIRED", "Token không được để trống.");

            var timeout = req.TimeoutSeconds > 0 ? req.TimeoutSeconds : 60;
            var warnings = new List<string>();

            // §1 Mandatory: metadata
            string metadataJson;
            try
            {
                var metaResp = await _apiBase.FetchRedcapContentAsync(url, plainToken, "metadata", null, timeout);
                if (!metaResp.IsSuccessStatusCode)
                {
                    var body = metaResp.Content != null ? await metaResp.Content.ReadAsStringAsync() : string.Empty;
                    var safe = _secretProtector.RedactText(body).Replace(plainToken, "[REDACTED]");
                    return ProjectOperationResult<RedcapDiscoveryResultDto>.Fail(
                        "REDCAP_METADATA_ERROR",
                        "REDCap trả lỗi HTTP " + (int)metaResp.StatusCode + " khi lấy metadata: " + (safe.Length > 200 ? safe.Substring(0, 200) : safe));
                }
                metadataJson = await metaResp.Content.ReadAsStringAsync();
                if (IsRedcapJsonErrorOrInvalidArray(metadataJson, out string metaErr))
                {
                    var safe = _secretProtector.RedactText(metaErr).Replace(plainToken, "[REDACTED]");
                    return ProjectOperationResult<RedcapDiscoveryResultDto>.Fail(
                        "REDCAP_METADATA_ERROR",
                        "REDCap trả lỗi khi lấy metadata: " + (safe.Length > 200 ? safe.Substring(0, 200) : safe));
                }
            }
            catch (Exception ex)
            {
                return ProjectOperationResult<RedcapDiscoveryResultDto>.Fail(
                    "METADATA_FETCH_FAILED",
                    _secretProtector.RedactText("Lỗi kết nối khi lấy metadata: " + ex.Message).Replace(plainToken, "[REDACTED]"));
            }

            // §2 Optional calls — soft-degrade on failure
            string versionRaw = null;
            string projectJson = null;
            string instrumentJson = null;
            string dagJson = null;
            string exportFieldNamesJson = null;
            string repeatingJson = null;
            string eventsJson = null;
            string formEventMapJson = null;

            versionRaw = await FetchOptionalStringAsync(url, plainToken, "version", null, timeout, warnings, "version");
            projectJson = await FetchOptionalJsonAsync(url, plainToken, "project", null, timeout, warnings, "project");

            bool isLongitudinal = false;
            int? redcapProjectId = null;
            string projectTitle = null;
            if (!string.IsNullOrWhiteSpace(projectJson))
            {
                try
                {
                    var projObj = JObject.Parse(projectJson);
                    isLongitudinal = string.Equals((string)projObj["is_longitudinal"], "1") || (bool?)projObj["is_longitudinal"] == true;
                    redcapProjectId = (int?)projObj["project_id"];
                    projectTitle = (string)projObj["project_title"];
                }
                catch { warnings.Add("Không parse được project JSON."); }
            }

            instrumentJson = await FetchOptionalJsonAsync(url, plainToken, "instrument", null, timeout, warnings, "instrument");
            dagJson = await FetchOptionalJsonAsync(url, plainToken, "dag", null, timeout, warnings, "dag");
            exportFieldNamesJson = await FetchOptionalJsonAsync(url, plainToken, "exportFieldNames", null, timeout, warnings, "exportFieldNames");
            repeatingJson = await FetchOptionalJsonAsync(url, plainToken, "repeatingFormsEvents", null, timeout, warnings, "repeatingFormsEvents");

            if (isLongitudinal)
            {
                eventsJson = await FetchOptionalJsonAsync(url, plainToken, "event", null, timeout, warnings, "event");
                formEventMapJson = await FetchOptionalJsonAsync(url, plainToken, "formEventMapping", null, timeout, warnings, "formEventMapping");
            }

            // §3 Parse metadata
            var metaFields = ParseMetadata(metadataJson);
            string recordIdField = metaFields.Count > 0 ? metaFields[0].FieldName : "record_id";
            int identifierCount = metaFields.Count(f => string.Equals(f.Identifier, "y", StringComparison.OrdinalIgnoreCase));

            if (identifierCount > 0)
                warnings.Add(string.Format("{0} trường được đánh dấu định danh (identifier) — kiểm tra quyền riêng tư.", identifierCount));

            // §4 Parse instruments → forms
            var forms = ParseForms(instrumentJson, metaFields, warnings);

            // §5 Parse DAGs
            var dags = ParseDags(dagJson, warnings);
            bool hasDags = dags.Count > 0;

            // §6 UnitMappingMode
            string unitMappingMode;
            string unitMappingField = null;
            var unitFieldCandidates = new List<string>();
            if (hasDags)
            {
                unitMappingMode = "DAG";
            }
            else
            {
                unitMappingMode = "FieldName";
                unitFieldCandidates = metaFields
                    .Where(f => string.Equals(f.FieldType, "dropdown", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(f.FieldType, "radio", StringComparison.OrdinalIgnoreCase))
                    .Select(f => f.FieldName)
                    .ToList();
                unitMappingField = unitFieldCandidates.FirstOrDefault();
            }

            // §7 Longitudinal warning
            if (isLongitudinal)
                warnings.Add("Dự án là Longitudinal — cần cấu hình event mapping khi đồng bộ.");

            // §8 HasRepeating
            bool hasRepeating = !string.IsNullOrWhiteSpace(repeatingJson) && repeatingJson.Trim() != "[]" && repeatingJson.Trim() != "null";

            // §9 Suggested Api_Code
            string suggestedApiCode = BuildSuggestedApiCode(req.MaDuAn, projectTitle);

            // §10 ProfileHash — hash toàn bộ nội dung gộp
            string profileHash = null;
            try
            {
                var hashInput = new System.Collections.Generic.SortedDictionary<string, string>
                {
                    ["metadata"] = metadataJson ?? "",
                    ["project"]  = projectJson ?? "",
                    ["instrument"] = instrumentJson ?? "",
                    ["dag"] = dagJson ?? "",
                    ["repeating"] = repeatingJson ?? ""
                };
                profileHash = RedcapPayloadHasher.ComputeHash(JsonConvert.SerializeObject(hashInput));
            }
            catch { }

            var trimmedVersion = (versionRaw ?? string.Empty).Trim();
            var result = new RedcapDiscoveryResultDto
            {
                RedcapVersion       = trimmedVersion.Length > 30 ? trimmedVersion.Substring(0, 30) : (trimmedVersion.Length > 0 ? trimmedVersion : null),
                RedcapProjectId     = redcapProjectId,
                ProjectTitle        = projectTitle,
                RecordIdField       = recordIdField,
                IsLongitudinal      = isLongitudinal,
                HasRepeating        = hasRepeating,
                Forms               = forms,
                SuggestedApiCode    = suggestedApiCode,
                SuggestedUnitMappingMode  = unitMappingMode,
                SuggestedUnitMappingField = unitMappingField,
                UnitFieldCandidates = unitFieldCandidates,
                SuggestedExportMode = "RECORD",
                SuggestedRawOrLabel = "raw",
                IdentifierFieldCount = identifierCount,
                Warnings            = warnings,
                ProfileHash         = profileHash,
                DiscoveredAt        = evalTime
            };

            // §11 Save profile if Api_Id known
            if (req.ApiId.HasValue && req.ApiId.Value > 0)
            {
                try
                {
                    var profile = new RedcapProjectProfileDto
                    {
                        Api_Id               = req.ApiId.Value,
                        MaDuAn               = req.MaDuAn,
                        RedcapVersion        = result.RedcapVersion,
                        RedcapProjectId      = result.RedcapProjectId,
                        ProjectTitle         = result.ProjectTitle,
                        RecordIdField        = result.RecordIdField,
                        IsLongitudinal       = result.IsLongitudinal,
                        HasRepeating         = result.HasRepeating,
                        InstrumentsJson      = instrumentJson,
                        EventsJson           = eventsJson,
                        FormEventMapJson     = formEventMapJson,
                        RepeatingJson        = repeatingJson,
                        DagsJson             = dagJson,
                        ExportFieldNamesJson = exportFieldNamesJson,
                        ProfileHash          = profileHash,
                        DiscoveredAt         = evalTime,
                        WarningsJson         = warnings.Count > 0 ? JsonConvert.SerializeObject(warnings) : null
                    };
                    _profileRepo.SaveProfile(profile);
                }
                catch (Exception ex)
                {
                    warnings.Add("Lưu profile thất bại (best-effort): " + _secretProtector.RedactText(ex.Message).Replace(plainToken, "[REDACTED]"));
                }
            }

            // §12 Audit log
            try
            {
                var detail = _secretProtector.RedactText(string.Format(
                    "Url={0};MaDuAn={1};Version={2};Forms={3};DAGs={4};Longitudinal={5};Warnings={6}",
                    url, req.MaDuAn, result.RedcapVersion, forms.Count, dags.Count, isLongitudinal, warnings.Count))
                    .Replace(plainToken, "[REDACTED]");

                _apiRepo.WriteAuditLog(new AuditLogDto
                {
                    UserId        = actorUserId,
                    UserName      = actorUserName,
                    MaDuAn        = req.MaDuAn,
                    ActionCode    = "API_DISCOVER",
                    TargetType    = "API",
                    TargetId      = req.ApiId.HasValue ? req.ApiId.Value.ToString() : "0",
                    DetailRedacted = detail,
                    IpAddress     = ip,
                    CreatedDate   = evalTime
                });
            }
            catch { }

            return ProjectOperationResult<RedcapDiscoveryResultDto>.Ok(result, "Khám phá cấu hình REDCap thành công.");
        }

        // ── Helpers ──────────────────────────────────────────────────────────────

        private async Task<string> FetchOptionalJsonAsync(
            string url, string token, string content,
            IEnumerable<KeyValuePair<string, string>> extra,
            int timeout, List<string> warnings, string label)
        {
            try
            {
                var resp = await _apiBase.FetchRedcapContentAsync(url, token, content, extra, timeout);
                if (!resp.IsSuccessStatusCode)
                {
                    warnings.Add(string.Format("Không lấy được '{0}' (HTTP {1}) — token có thể thiếu quyền.", label, (int)resp.StatusCode));
                    return null;
                }
                return await resp.Content.ReadAsStringAsync();
            }
            catch (Exception ex)
            {
                warnings.Add(string.Format("Lỗi khi gọi '{0}': {1}", label,
                    _secretProtector.RedactText(ex.Message).Replace(token, "[REDACTED]")));
                return null;
            }
        }

        private async Task<string> FetchOptionalStringAsync(
            string url, string token, string content,
            IEnumerable<KeyValuePair<string, string>> extra,
            int timeout, List<string> warnings, string label)
        {
            try
            {
                var resp = await _apiBase.FetchRedcapContentAsync(url, token, content, extra, timeout);
                if (!resp.IsSuccessStatusCode)
                {
                    warnings.Add(string.Format("Không lấy được '{0}' (HTTP {1}).", label, (int)resp.StatusCode));
                    return null;
                }
                return await resp.Content.ReadAsStringAsync();
            }
            catch (Exception ex)
            {
                warnings.Add(string.Format("Lỗi khi gọi '{0}': {1}", label,
                    _secretProtector.RedactText(ex.Message).Replace(token, "[REDACTED]")));
                return null;
            }
        }

        private static List<MetaField> ParseMetadata(string json)
        {
            var list = new List<MetaField>();
            if (string.IsNullOrWhiteSpace(json)) return list;
            try
            {
                var arr = JArray.Parse(json);
                foreach (var item in arr.OfType<JObject>())
                {
                    var fn = (string)item["field_name"];
                    if (!string.IsNullOrWhiteSpace(fn))
                        list.Add(new MetaField
                        {
                            FieldName  = fn.Trim(),
                            FormName   = (string)item["form_name"],
                            FieldType  = (string)item["field_type"],
                            Identifier = (string)item["identifier"]
                        });
                }
            }
            catch { }
            return list;
        }

        private static List<RedcapFormOptionDto> ParseForms(string instrumentJson, List<MetaField> metaFields, List<string> warnings)
        {
            if (!string.IsNullOrWhiteSpace(instrumentJson))
            {
                try
                {
                    var arr = JArray.Parse(instrumentJson);
                    return arr.OfType<JObject>().Select(o => new RedcapFormOptionDto
                    {
                        FormName = (string)o["instrument_name"],
                        Label    = (string)o["instrument_label"],
                        Checked  = true
                    }).Where(f => !string.IsNullOrWhiteSpace(f.FormName)).ToList();
                }
                catch { warnings.Add("Không parse được instrument JSON — fallback sang form_name từ metadata."); }
            }

            // Fallback: distinct form_name from metadata
            return metaFields
                .Where(f => !string.IsNullOrWhiteSpace(f.FormName))
                .GroupBy(f => f.FormName, StringComparer.OrdinalIgnoreCase)
                .Select(g => new RedcapFormOptionDto { FormName = g.Key, Label = g.Key, Checked = true })
                .ToList();
        }

        private static List<string> ParseDags(string dagJson, List<string> warnings)
        {
            if (string.IsNullOrWhiteSpace(dagJson)) return new List<string>();
            try
            {
                var arr = JArray.Parse(dagJson);
                return arr.OfType<JObject>()
                    .Select(o => (string)o["unique_group_name"] ?? (string)o["data_access_group_name"])
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .ToList();
            }
            catch
            {
                warnings.Add("Không parse được DAG JSON.");
                return new List<string>();
            }
        }

        private static string BuildSuggestedApiCode(string maDuAn, string projectTitle)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(maDuAn))
                parts.Add(Regex.Replace(maDuAn.Trim().ToUpperInvariant(), "[^A-Z0-9]", "_"));

            if (!string.IsNullOrWhiteSpace(projectTitle))
            {
                var titlePart = Regex.Replace(projectTitle.Trim().ToUpperInvariant(), "[^A-Z0-9]", "_");
                titlePart = Regex.Replace(titlePart, "_+", "_").Trim('_');
                if (titlePart.Length > 20) titlePart = titlePart.Substring(0, 20).TrimEnd('_');
                if (!string.IsNullOrEmpty(titlePart)) parts.Add(titlePart);
            }

            var code = string.Join("_", parts.Where(p => !string.IsNullOrEmpty(p)));
            if (string.IsNullOrEmpty(code)) code = "REDCAP_API";

            if (code.Length > 48) code = code.Substring(0, 48).TrimEnd('_');
            return code;
        }

        private static bool IsValidHttpUrl(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri)
                   && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        private static bool IsRedcapJsonErrorOrInvalidArray(string json, out string errorText)
        {
            errorText = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                errorText = "Phản hồi metadata rỗng.";
                return true;
            }
            var trimmed = json.Trim();
            if (trimmed.StartsWith("{"))
            {
                try
                {
                    var obj = JObject.Parse(trimmed);
                    var err = (string)obj["error"];
                    errorText = !string.IsNullOrWhiteSpace(err) ? err : "Metadata không phải mảng JSON hợp lệ.";
                    return true;
                }
                catch
                {
                    errorText = "Metadata JSON không hợp lệ.";
                    return true;
                }
            }
            try
            {
                JArray.Parse(trimmed);
                return false;
            }
            catch
            {
                errorText = "Metadata JSON không hợp lệ.";
                return true;
            }
        }

        private string ResolveDecryptedToken(string storedToken, string keyVersion)
        {
            if (string.IsNullOrEmpty(storedToken)) return string.Empty;
            if (_secretProtector.IsProtected(storedToken))
                return _secretProtector.Unprotect(storedToken, keyVersion);
            return storedToken;
        }

        private class MetaField
        {
            public string FieldName  { get; set; }
            public string FormName   { get; set; }
            public string FieldType  { get; set; }
            public string Identifier { get; set; }
        }
    }
}
