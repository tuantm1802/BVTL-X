using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Data.MultiProject
{
    public class GenericReportService : IGenericReportService
    {
        private static readonly Regex CodeRegex = new Regex(@"^[A-Za-z0-9_.\-]{2,80}$", RegexOptions.Compiled);
        private static readonly Regex ViewRegex = new Regex(@"^[A-Za-z0-9_]{1,128}$", RegexOptions.Compiled);

        private readonly IGenericReportRepository _reportRepo;
        private readonly IIndicatorEngineService _indicatorService;
        private readonly IProjectManagementRepository _projectRepo;
        private readonly IProjectUnitScopeService _unitScopeService;
        private readonly IGenericDataExplorerRepository _explorerRepo;
        private readonly IGenericDataExplorerService _explorerService;
        private readonly IApiRegistryService _apiRegistry;
        private readonly IProjectUnitRepository _unitRepo;

        public GenericReportService(
            IGenericReportRepository reportRepo = null,
            IIndicatorEngineService indicatorService = null,
            IProjectManagementRepository projectRepo = null,
            IProjectUnitScopeService unitScopeService = null,
            IGenericDataExplorerRepository explorerRepo = null,
            IGenericDataExplorerService explorerService = null,
            IApiRegistryService apiRegistry = null,
            IProjectUnitRepository unitRepo = null)
        {
            _reportRepo = reportRepo ?? new GenericReportRepository();
            _projectRepo = projectRepo ?? new ProjectManagementRepository();
            _unitScopeService = unitScopeService ?? new ProjectUnitScopeService();
            _indicatorService = indicatorService ?? new IndicatorEngineService(null, _projectRepo, _unitScopeService);
            _explorerRepo = explorerRepo ?? new GenericDataExplorerRepository();
            _explorerService = explorerService ?? new GenericDataExplorerService(_explorerRepo, _projectRepo);
            _apiRegistry = apiRegistry ?? new ApiRegistryService();
            _unitRepo = unitRepo ?? new ProjectUnitRepository();
        }

        public List<ReportDefDto> GetReports(string maDuAn, bool activeOnly = false)
            => _reportRepo.GetReports(maDuAn, activeOnly);

        public ProjectOperationResult<ReportDefDto> SaveReport(
            ReportUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.MaDuAn))
                return ProjectOperationResult<ReportDefDto>.Fail("VALIDATION_ERROR", "Thiếu mã dự án.");
            if (string.IsNullOrWhiteSpace(request.ReportCode) || !CodeRegex.IsMatch(request.ReportCode.Trim()))
                return ProjectOperationResult<ReportDefDto>.Fail("VALIDATION_ERROR", "Mã báo cáo chỉ gồm chữ, số, '_', '.', '-' (2–80 ký tự).");
            if (string.IsNullOrWhiteSpace(request.ReportName))
                return ProjectOperationResult<ReportDefDto>.Fail("VALIDATION_ERROR", "Thiếu tên báo cáo.");

            string sourceType = string.IsNullOrWhiteSpace(request.SourceType) ? "INDICATORS" : request.SourceType.Trim().ToUpperInvariant();
            if (sourceType != "INDICATORS" && sourceType != "SQL_VIEW")
                return ProjectOperationResult<ReportDefDto>.Fail("VALIDATION_ERROR", "SourceType chỉ hỗ trợ INDICATORS hoặc SQL_VIEW.");

            if (sourceType == "SQL_VIEW")
            {
                if (string.IsNullOrWhiteSpace(request.SqlViewName) || !ViewRegex.IsMatch(request.SqlViewName.Trim()))
                    return ProjectOperationResult<ReportDefDto>.Fail("INVALID_SQL_VIEW", "Tên SQL view trong schema rpt chỉ cho phép chữ, số, '_' (1–128 ký tự).");
            }

            if (IsMacroTemplate(request.TemplateFilePath))
                return ProjectOperationResult<ReportDefDto>.Fail("TEMPLATE_MACRO_BLOCKED", "Không cho phép file mẫu chứa macro (.xlsm/.xltm).");

            var dto = new ReportDefDto
            {
                MaDuAn = request.MaDuAn.Trim(),
                ReportCode = request.ReportCode.Trim(),
                ReportName = request.ReportName.Trim(),
                SourceType = sourceType,
                SqlViewName = string.IsNullOrWhiteSpace(request.SqlViewName) ? null : request.SqlViewName.Trim(),
                LayoutType = string.IsNullOrWhiteSpace(request.LayoutType) ? "TABLE" : request.LayoutType.Trim().ToUpperInvariant(),
                DefinitionJson = request.DefinitionJson,
                PeriodType = string.IsNullOrWhiteSpace(request.PeriodType) ? "MONTH" : request.PeriodType.Trim().ToUpperInvariant(),
                PeriodStartDay = request.PeriodStartDay,
                TemplateFilePath = request.TemplateFilePath,
                IsActive = request.IsActive
            };

            var saved = _reportRepo.SaveReport(dto, actorUserName);
            _reportRepo.WriteAuditLog(new AuditLogDto
            {
                UserId = actorUserId,
                UserName = actorUserName,
                MaDuAn = saved.MaDuAn,
                ActionCode = "REPORT_DEF_SAVED",
                TargetType = "REDCAP_REPORT_DEF",
                TargetId = saved.ReportCode,
                DetailRedacted = string.Format("Report={0}, SourceType={1}", saved.ReportCode, saved.SourceType),
                IpAddress = ipAddress,
                CreatedDate = DateTime.Now
            });
            return ProjectOperationResult<ReportDefDto>.Ok(saved, "Đã lưu mẫu báo cáo " + saved.ReportCode);
        }

        public ProjectOperationResult<bool> DeleteReport(
            string maDuAn, string reportCode, string actorUserName, long? actorUserId, string ipAddress)
        {
            if (string.IsNullOrWhiteSpace(maDuAn) || string.IsNullOrWhiteSpace(reportCode))
                return ProjectOperationResult<bool>.Fail("VALIDATION_ERROR", "Thiếu mã dự án hoặc mã báo cáo.");
            bool ok = _reportRepo.DeactivateReport(maDuAn.Trim(), reportCode.Trim(), actorUserName);
            return ok
                ? ProjectOperationResult<bool>.Ok(true, "Đã ngừng hoạt động báo cáo.")
                : ProjectOperationResult<bool>.Fail("NOT_FOUND", "Không tìm thấy báo cáo.");
        }

        public ProjectOperationResult<ReportExecutionResultDto> RunReport(ReportRunRequest request, UserLogin user)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.MaDuAn) || string.IsNullOrWhiteSpace(request.ReportCode))
                return ProjectOperationResult<ReportExecutionResultDto>.Fail("VALIDATION_ERROR", "Thiếu mã dự án hoặc mã báo cáo.");

            var report = _reportRepo.GetReportByCode(request.MaDuAn.Trim(), request.ReportCode.Trim());
            if (report == null || !report.IsActive)
                return ProjectOperationResult<ReportExecutionResultDto>.Fail("NOT_FOUND", "Không tìm thấy báo cáo đang hoạt động.");

            var scope = _unitScopeService.GetAllowedUnits(user, report.MaDuAn);
            if (scope == null || scope.IsDenied)
                return ProjectOperationResult<ReportExecutionResultDto>.Fail(scope?.DenyReason ?? "UNIT_SCOPE_EMPTY", "Không có quyền truy cập đơn vị của dự án này.");

            var project = _projectRepo.GetProjectByCode(report.MaDuAn);
            byte? effectiveStartDay = report.PeriodStartDay ?? project?.PeriodStartDay;
            string effectivePeriodType = !string.IsNullOrWhiteSpace(request.PeriodType) ? request.PeriodType : report.PeriodType;
            var period = PeriodRangeCalculator.Resolve(effectivePeriodType, request.PeriodKey, effectiveStartDay, request.FromDate, request.ToDate);

            var exec = new ReportExecutionResultDto
            {
                MaDuAn = report.MaDuAn,
                ReportCode = report.ReportCode,
                ReportName = report.ReportName,
                SourceType = report.SourceType,
                PeriodType = period.PeriodType,
                PeriodKey = period.PeriodKey,
                PeriodLabel = period.Label,
                TemplateFilePath = report.TemplateFilePath
            };

            if (string.Equals(report.SourceType, "SQL_VIEW", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var viewData = _reportRepo.ExecuteRptView(report.SqlViewName, report.MaDuAn, 5000);
                    exec.Columns = viewData?.Columns ?? new List<string>();
                    exec.TableRows = viewData?.Rows ?? new List<Dictionary<string, object>>();
                    return ProjectOperationResult<ReportExecutionResultDto>.Ok(exec);
                }
                catch (Exception ex)
                {
                    return ProjectOperationResult<ReportExecutionResultDto>.Fail("SQL_VIEW_ERROR", ex.Message);
                }
            }

            // INDICATORS mode
            var codes = ParseIndicatorCodes(report.DefinitionJson);
            if (codes.Count == 0)
            {
                codes = (_indicatorService.GetIndicators(report.MaDuAn, activeOnly: true) ?? new List<IndicatorDefDto>())
                    .Select(i => i.IndicatorCode)
                    .ToList();
            }

            foreach (var code in codes)
            {
                var indRes = _indicatorService.ComputeIndicator(new IndicatorQueryRequest
                {
                    MaDuAn = report.MaDuAn,
                    IndicatorCode = code,
                    PeriodType = period.PeriodType,
                    PeriodKey = period.PeriodKey,
                    FromDate = request.FromDate,
                    ToDate = request.ToDate,
                    UseCache = true
                }, user);

                if (indRes.Success && indRes.Data != null)
                {
                    exec.IndicatorRows.Add(new ReportRowDto
                    {
                        IndicatorCode = indRes.Data.IndicatorCode,
                        IndicatorName = indRes.Data.IndicatorName,
                        AggType = indRes.Data.AggType,
                        Value = indRes.Data.TotalValue,
                        Numerator = indRes.Data.TotalNumerator,
                        Denominator = indRes.Data.TotalDenominator
                    });
                }
            }

            return ProjectOperationResult<ReportExecutionResultDto>.Ok(exec);
        }

        public GenericDashboardDto BuildGenericDashboard(string maDuAn, UserLogin user, DateTime? now = null)
        {
            var project = _projectRepo.GetProjectByCode(maDuAn);
            var dto = new GenericDashboardDto
            {
                MaDuAn = maDuAn,
                TenDuAn = project?.TenDuAn ?? maDuAn,
                ProjectType = project?.ProjectType ?? ProjectType.GenericRedcap,
                LifecycleStatus = project?.LifecycleStatus ?? "Active",
                PeriodStartDay = project?.PeriodStartDay
            };

            try { dto.TotalRecords = _explorerRepo.CountRawRecords(maDuAn); } catch { }
            try { dto.ActiveApiCount = (_apiRegistry.GetApisByProject(maDuAn) ?? new List<ApiRegistryItemDto>()).Count(a => a.IsActive); } catch { }
            try { dto.UnitCount = (_unitRepo.GetUnits(maDuAn, activeOnly: true) ?? new List<ProjectUnitDto>()).Count; } catch { }
            try { dto.Freshness = _explorerService.GetProjectFreshness(maDuAn, now); } catch { }
            try { dto.RecentSyncLogs = _explorerRepo.GetRecentSyncLogs(maDuAn, 8) ?? new List<SyncLogEntry>(); } catch { }
            try { dto.AvailableReports = _reportRepo.GetReports(maDuAn, activeOnly: true) ?? new List<ReportDefDto>(); } catch { }

            // Pin cards from active DASHBOARD report or fallback to first 6 active indicators
            var dashReport = dto.AvailableReports.FirstOrDefault(r => string.Equals(r.LayoutType, "DASHBOARD", StringComparison.OrdinalIgnoreCase));
            var codes = dashReport != null ? ParseIndicatorCodes(dashReport.DefinitionJson) : new List<string>();
            if (codes.Count == 0)
            {
                try
                {
                    codes = (_indicatorService.GetIndicators(maDuAn, activeOnly: true) ?? new List<IndicatorDefDto>())
                        .Take(6)
                        .Select(i => i.IndicatorCode)
                        .ToList();
                }
                catch { }
            }

            foreach (var code in codes.Take(8))
            {
                try
                {
                    var res = _indicatorService.ComputeIndicator(new IndicatorQueryRequest
                    {
                        MaDuAn = maDuAn,
                        IndicatorCode = code,
                        PeriodType = "MONTH",
                        UseCache = true
                    }, user);
                    if (res.Success && res.Data != null)
                    {
                        dto.IndicatorCards.Add(new DashboardIndicatorCardDto
                        {
                            IndicatorCode = res.Data.IndicatorCode,
                            IndicatorName = res.Data.IndicatorName,
                            AggType = res.Data.AggType,
                            Value = res.Data.TotalValue,
                            PeriodLabel = res.Data.PeriodLabel
                        });
                    }
                }
                catch { }
            }

            return dto;
        }

        public static bool IsMacroTemplate(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return false;
            var ext = Path.GetExtension(filePath).ToLowerInvariant();
            return ext == ".xlsm" || ext == ".xltm";
        }

        private static List<string> ParseIndicatorCodes(string definitionJson)
        {
            if (string.IsNullOrWhiteSpace(definitionJson)) return new List<string>();
            try
            {
                var spec = JsonConvert.DeserializeObject<ReportDefinitionSpec>(definitionJson);
                return spec?.IndicatorCodes?.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    ?? new List<string>();
            }
            catch { return new List<string>(); }
        }
    }
}
