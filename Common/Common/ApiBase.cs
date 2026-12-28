using Common.ICommon;
using log4net;
using Model.ModelExtend.API;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Common.Common
{
    public class ApiBase : IApiBase
    {
        private readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly HttpClient _httpClient;
        private readonly HttpClient _instanceClient;

        static ApiBase()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                MaxConnectionsPerServer = 100
            };
            _httpClient = new HttpClient(handler);
            _httpClient.Timeout = TimeSpan.FromMinutes(5);
        }

        public ApiBase()
        {
            _instanceClient = _httpClient;
        }

        public ApiBase(HttpMessageHandler customHandler)
        {
            _instanceClient = customHandler != null ? new HttpClient(customHandler) : _httpClient;
        }

        public async Task<HttpResponseMessage> UPPostJsonAsync(string uri, string json)
        {
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Post, uri)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                return await _httpClient.SendAsync(request);
            }
            catch (Exception ex)
            {
                log.Error($"[UPPostJsonAsync] Lỗi: {ex.Message}\n {ex.StackTrace}");
                return new HttpResponseMessage()
                {
                    StatusCode = HttpStatusCode.NotImplemented,
                    Content = new StringContent(JsonConvert.SerializeObject(new ApiResult { message = ex.Message }))
                };
            }
        }

        public async Task<HttpResponseMessage> PostJsonAsync(string uri, string json)
        {
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Post, uri)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                return await _httpClient.SendAsync(request);
            }
            catch (Exception ex)
            {
                log.Error($"[PostJsonAsync] Lỗi: {ex.Message}\n {ex.StackTrace}");
                return new HttpResponseMessage()
                {
                    StatusCode = HttpStatusCode.NotImplemented,
                    Content = new StringContent(JsonConvert.SerializeObject(new ApiResult { message = ex.Message }))
                };
            }
        }

        public async Task<HttpResponseMessage> ReCallPostJsonAsync(string uri, string json)
        {
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Post, uri)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                return await _httpClient.SendAsync(request);
            }
            catch (Exception ex)
            {
                log.Error($"[ReCallPostJsonAsync] Lỗi: {ex.Message}\n {ex.StackTrace}");
                return new HttpResponseMessage()
                {
                    StatusCode = HttpStatusCode.NotImplemented,
                    Content = new StringContent(JsonConvert.SerializeObject(new ApiResult { message = ex.Message }))
                };
            }
        }

        public async Task<string> GetJsonAsync(string url)
        {
            try
            {
                var response = await _httpClient.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadAsStringAsync();
                }
            }
            catch (Exception ex)
            {
                log.Error($"[GetJsonAsync] Lỗi: {ex.Message}\n {ex.StackTrace}");
                return ex.Message;
            }
            return null;
        }

        public async Task<HttpResponseMessage> GetJsonAsyncResponse(string url)
        {
            try
            {
                var response = await _httpClient.GetAsync(url);
                log.Debug("[GetJsonAsyncResponse] Trạng thái API " + url + ": " + response.StatusCode);
                return response;
            }
            catch (Exception ex)
            {
                log.Error($"[GetJsonAsyncResponse] Lỗi: {ex.Message}\n {ex.StackTrace}");
                return new HttpResponseMessage()
                {
                    StatusCode = HttpStatusCode.NotImplemented,
                    Content = new StringContent(JsonConvert.SerializeObject(new ApiResult { message = ex.Message }))
                };
            }
        }

        public async Task<HttpResponseMessage> GetJsonAsyncResponseReport(string url)
        {
            try
            {
                var response = await _httpClient.GetAsync(url);
                log.Debug("[GetJsonAsyncResponseReport] Trạng thái API " + url + ": " + response.StatusCode);
                return response;
            }
            catch (Exception ex)
            {
                log.Error($"[GetJsonAsyncResponseReport] Lỗi: {ex.Message}\n {ex.StackTrace}");
                return new HttpResponseMessage()
                {
                    StatusCode = HttpStatusCode.NotImplemented,
                    Content = new StringContent(JsonConvert.SerializeObject(new ApiResult { message = ex.Message }))
                };
            }
        }

        public async Task<string> GetBase64Async(string url)
        {
            try
            {
                var bytes = await _httpClient.GetByteArrayAsync(url);
                return Convert.ToBase64String(bytes);
            }
            catch (Exception ex)
            {
                log.Error($"[GetBase64Async] Lỗi: {ex.Message}\n {ex.StackTrace}");
                return ex.Message;
            }
        }

        public async Task<string> PutJsonAsync(string url, string json)
        {
            try
            {
                var content = new StringContent(json, Encoding.UTF8, "application/json");
                var response = await _httpClient.PutAsync(url, content);
                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadAsStringAsync();
                }
            }
            catch (Exception ex)
            {
                log.Error($"[PutJsonAsync] Lỗi: {ex.Message}\n {ex.StackTrace}");
                return ex.Message;
            }
            return null;
        }

        public async Task<HttpResponseMessage> PutJsonAsyncResponse(string url, string json)
        {
            try
            {
                var content = new StringContent(json, Encoding.UTF8, "application/json");
                return await _httpClient.PutAsync(url, content);
            }
            catch (Exception ex)
            {
                log.Error($"[PutJsonAsyncResponse] Lỗi: {ex.Message}\n {ex.StackTrace}");
                return new HttpResponseMessage()
                {
                    StatusCode = HttpStatusCode.NotImplemented,
                    Content = new StringContent(JsonConvert.SerializeObject(new ApiResult { message = ex.Message }))
                };
            }
        }

        public static List<KeyValuePair<string, string>> BuildRedcapFormParameters(RedcapApiRequestOptions options)
        {
            var data = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("token", options.Token ?? string.Empty),
                new KeyValuePair<string, string>("format", "json"),
                new KeyValuePair<string, string>("csvDelimiter", ""),
                new KeyValuePair<string, string>("rawOrLabel", string.IsNullOrWhiteSpace(options.RawOrLabel) ? "label" : options.RawOrLabel),
                new KeyValuePair<string, string>("rawOrLabelHeaders", "raw"),
                new KeyValuePair<string, string>("exportCheckboxLabel", "false"),
                new KeyValuePair<string, string>("returnFormat", "json")
            };

            var forms = (options.FormNames ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(f => f.Trim())
                .Where(f => !string.IsNullOrEmpty(f))
                .ToList();

            bool isLegacyF8Fallback = forms.Count == 0 && (options.ReportId == "2507" || options.ReportId == "f8_phiu_t_vn_t_ln_2");
            if (isLegacyF8Fallback)
            {
                forms.Add("f8_phiu_t_vn_t_ln_2");
            }

            string recordIdField = string.IsNullOrWhiteSpace(options.RecordIdField) ? "record_id" : options.RecordIdField.Trim();

            // DAS-18: KeysOnly — stripped-down record pull returning only the ID field
            if (options.KeysOnly)
            {
                data.Add(new KeyValuePair<string, string>("content", "record"));
                data.Add(new KeyValuePair<string, string>("type", "flat"));
                data.Add(new KeyValuePair<string, string>("fields[0]", recordIdField));
                if (options.ExportDataAccessGroups)
                    data.Add(new KeyValuePair<string, string>("exportDataAccessGroups", "true"));
                if (!string.IsNullOrWhiteSpace(options.DateRangeBegin))
                    data.Add(new KeyValuePair<string, string>("dateRangeBegin", options.DateRangeBegin));
                if (options.Events != null)
                    for (int i = 0; i < options.Events.Count; i++)
                        data.Add(new KeyValuePair<string, string>("events[" + i + "]", options.Events[i]));
                if (!string.IsNullOrWhiteSpace(options.FilterLogic))
                    data.Add(new KeyValuePair<string, string>("filterLogic", options.FilterLogic.Trim()));
                return data;
            }

            if (forms.Count > 0)
            {
                data.Add(new KeyValuePair<string, string>("content", "record"));
                data.Add(new KeyValuePair<string, string>("type", "flat"));
                for (int i = 0; i < forms.Count; i++)
                {
                    data.Add(new KeyValuePair<string, string>("forms[" + i + "]", forms[i]));
                }
                data.Add(new KeyValuePair<string, string>("fields[0]", recordIdField));
                if (options.ExportDataAccessGroups || isLegacyF8Fallback)
                    data.Add(new KeyValuePair<string, string>("exportDataAccessGroups", "true"));
                // DAS-18: batch record filter
                if (options.Records != null && options.Records.Count > 0)
                    for (int i = 0; i < options.Records.Count; i++)
                        data.Add(new KeyValuePair<string, string>("records[" + i + "]", options.Records[i]));
                // DAS-18: event filter
                if (options.Events != null && options.Events.Count > 0)
                    for (int i = 0; i < options.Events.Count; i++)
                        data.Add(new KeyValuePair<string, string>("events[" + i + "]", options.Events[i]));
                // DAS-18: incremental date range
                if (!string.IsNullOrWhiteSpace(options.DateRangeBegin))
                    data.Add(new KeyValuePair<string, string>("dateRangeBegin", options.DateRangeBegin));
            }
            else
            {
                bool hasRecords = options.Records != null && options.Records.Count > 0;
                bool hasDateRange = !string.IsNullOrWhiteSpace(options.DateRangeBegin);
                bool hasFields = options.Fields != null && options.Fields.Count > 0;
                bool isReportMode = string.Equals(options.ExportMode, "REPORT", StringComparison.OrdinalIgnoreCase);
                bool isExplicitRecordMode = string.Equals(options.ExportMode, "RECORD", StringComparison.OrdinalIgnoreCase);

                if (!isReportMode && (hasRecords || hasDateRange || hasFields || isExplicitRecordMode))
                {
                    // DAS-18: Pure RECORD mode (do NOT send fields[0] unless explicitly requested,
                    // otherwise REDCap exports ONLY record_id and drops all other columns!)
                    data.Add(new KeyValuePair<string, string>("content", "record"));
                    data.Add(new KeyValuePair<string, string>("type", "flat"));
                    if (hasFields)
                    {
                        for (int i = 0; i < options.Fields.Count; i++)
                            data.Add(new KeyValuePair<string, string>("fields[" + i + "]", options.Fields[i]));
                    }
                    if (hasRecords)
                    {
                        for (int i = 0; i < options.Records.Count; i++)
                            data.Add(new KeyValuePair<string, string>("records[" + i + "]", options.Records[i]));
                    }
                    if (options.Events != null && options.Events.Count > 0)
                        for (int i = 0; i < options.Events.Count; i++)
                            data.Add(new KeyValuePair<string, string>("events[" + i + "]", options.Events[i]));
                    if (hasDateRange)
                        data.Add(new KeyValuePair<string, string>("dateRangeBegin", options.DateRangeBegin));
                    if (options.ExportDataAccessGroups)
                        data.Add(new KeyValuePair<string, string>("exportDataAccessGroups", "true"));
                }
                else
                {
                    // REPORT mode (existing behavior)
                    data.Add(new KeyValuePair<string, string>("content", "report"));
                    data.Add(new KeyValuePair<string, string>("report_id", options.ReportId ?? string.Empty));
                    if (options.ExportDataAccessGroups)
                        data.Add(new KeyValuePair<string, string>("exportDataAccessGroups", "true"));
                }
            }

            if (!string.IsNullOrWhiteSpace(options.FilterLogic))
            {
                data.Add(new KeyValuePair<string, string>("filterLogic", options.FilterLogic.Trim()));
            }

            return data;
        }

        public async Task<HttpResponseMessage> PostRedcapAsync(RedcapApiRequestOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var timeoutSec = options.TimeoutSeconds > 0 ? options.TimeoutSeconds : 120;
            var maxRetries = options.MaxRetries >= 0 ? options.MaxRetries : 3;

            return await HttpRetryHelper.ExecuteWithRetryAsync(async () =>
            {
                var data = BuildRedcapFormParameters(options);
                using (var content = new FormUrlEncodedContent(data))
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec)))
                {
                    content.Headers.Clear();
                    content.Headers.Add("Content-Type", "application/x-www-form-urlencoded");
                    return await _instanceClient.PostAsync(options.Url, content, cts.Token);
                }
            }, maxRetries: maxRetries);
        }

        public async Task<HttpResponseMessage> FetchRedcapMetadataAsync(string url, string token, int timeoutSeconds = 60)
        {
            var data = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("token", token ?? string.Empty),
                new KeyValuePair<string, string>("content", "metadata"),
                new KeyValuePair<string, string>("format", "json"),
                new KeyValuePair<string, string>("returnFormat", "json")
            };

            var timeout = timeoutSeconds > 0 ? timeoutSeconds : 60;
            using (var content = new FormUrlEncodedContent(data))
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout)))
            {
                content.Headers.Clear();
                content.Headers.Add("Content-Type", "application/x-www-form-urlencoded");
                return await _instanceClient.PostAsync(url, content, cts.Token);
            }
        }

        public async Task<HttpResponseMessage> FetchRedcapContentAsync(
            string url,
            string token,
            string content,
            IEnumerable<KeyValuePair<string, string>> extraParams = null,
            int timeoutSeconds = 60)
        {
            var data = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("token", token ?? string.Empty),
                new KeyValuePair<string, string>("content", content ?? string.Empty),
                new KeyValuePair<string, string>("format", "json"),
                new KeyValuePair<string, string>("returnFormat", "json")
            };

            if (extraParams != null)
                foreach (var kv in extraParams)
                    data.Add(kv);

            var timeout = timeoutSeconds > 0 ? timeoutSeconds : 60;
            using (var formContent = new FormUrlEncodedContent(data))
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout)))
            {
                formContent.Headers.Clear();
                formContent.Headers.Add("Content-Type", "application/x-www-form-urlencoded");
                return await _instanceClient.PostAsync(url, formContent, cts.Token);
            }
        }

        public async Task<HttpResponseMessage> TestRedcapConnectionAsync(string url, string token, int timeoutSeconds = 30)
        {
            var data = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("token", token ?? string.Empty),
                new KeyValuePair<string, string>("content", "project"),
                new KeyValuePair<string, string>("format", "json"),
                new KeyValuePair<string, string>("returnFormat", "json")
            };

            var timeout = timeoutSeconds > 0 ? timeoutSeconds : 30;
            using (var content = new FormUrlEncodedContent(data))
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout)))
            {
                content.Headers.Clear();
                content.Headers.Add("Content-Type", "application/x-www-form-urlencoded");
                return await _instanceClient.PostAsync(url, content, cts.Token);
            }
        }

        public async Task<HttpResponseMessage> PostJsonAsyncRaw(string url, string token, string reportId, string rawOrLabel = "label")
        {
            return await PostRedcapAsync(new RedcapApiRequestOptions
            {
                Url = url,
                Token = token,
                ReportId = reportId,
                RawOrLabel = rawOrLabel,
                TimeoutSeconds = 300,
                MaxRetries = 3
            });
        }
    }
}
