using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.Base;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Data.MultiProject
{
    public class IndicatorEngineService : IIndicatorEngineService
    {
        private static readonly Regex CodeRegex = new Regex(@"^[A-Za-z0-9_.\-]{2,80}$", RegexOptions.Compiled);
        private static readonly HashSet<string> AllowedAggTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "COUNT", "COUNT_DISTINCT", "SUM", "AVG", "MIN", "MAX", "RATIO"
        };

        private readonly IIndicatorEngineRepository _repo;
        private readonly IProjectManagementRepository _projectRepo;
        private readonly IProjectUnitScopeService _unitScopeService;

        public IndicatorEngineService(
            IIndicatorEngineRepository repo = null,
            IProjectManagementRepository projectRepo = null,
            IProjectUnitScopeService unitScopeService = null)
        {
            _repo = repo ?? new IndicatorEngineRepository();
            _projectRepo = projectRepo ?? new ProjectManagementRepository();
            _unitScopeService = unitScopeService ?? new ProjectUnitScopeService();
        }

        public List<IndicatorDefDto> GetIndicators(string maDuAn, bool activeOnly = false)
            => _repo.GetIndicators(maDuAn, activeOnly);

        public ProjectOperationResult<IndicatorDefDto> SaveIndicator(
            IndicatorUpsertRequest request, string actorUserName, long? actorUserId, string ipAddress)
        {
            var err = ValidateDefinition(request, out var aggType, out var countUnit);
            if (err != null) return ProjectOperationResult<IndicatorDefDto>.Fail("VALIDATION_ERROR", err);

            var dict = _repo.GetLatestDictionary(request.MaDuAn.Trim(), request.Api_Id);
            var compiled = IndicatorFilterCompiler.Compile(request.FilterJson, dict);
            if (!compiled.IsValid)
                return ProjectOperationResult<IndicatorDefDto>.Fail("INVALID_FILTER", compiled.ErrorMessage);

            var dto = new IndicatorDefDto
            {
                MaDuAn = request.MaDuAn.Trim(),
                Api_Id = request.Api_Id,
                IndicatorCode = request.IndicatorCode.Trim(),
                IndicatorName = request.IndicatorName.Trim(),
                AggType = aggType,
                CountUnit = countUnit,
                ValueField = string.IsNullOrWhiteSpace(request.ValueField) ? null : request.ValueField.Trim(),
                DateField = string.IsNullOrWhiteSpace(request.DateField) ? null : request.DateField.Trim(),
                GroupByField = string.IsNullOrWhiteSpace(request.GroupByField) ? null : request.GroupByField.Trim(),
                FilterJson = string.IsNullOrWhiteSpace(request.FilterJson) ? null : request.FilterJson.Trim(),
                NumeratorCode = string.IsNullOrWhiteSpace(request.NumeratorCode) ? null : request.NumeratorCode.Trim(),
                DenominatorCode = string.IsNullOrWhiteSpace(request.DenominatorCode) ? null : request.DenominatorCode.Trim(),
                Description = request.Description,
                FormatHint = request.FormatHint,
                DisplayOrder = request.DisplayOrder,
                IsActive = request.IsActive
            };

            var saved = _repo.SaveIndicator(dto, actorUserName);
            _repo.WriteAuditLog(new AuditLogDto
            {
                UserId = actorUserId,
                UserName = actorUserName,
                MaDuAn = saved.MaDuAn,
                ActionCode = "INDICATOR_SAVED",
                TargetType = "REDCAP_INDICATOR_DEF",
                TargetId = saved.IndicatorCode,
                DetailRedacted = string.Format("Code={0}, Agg={1}, DefVersion={2}", saved.IndicatorCode, saved.AggType, saved.DefVersion),
                IpAddress = ipAddress,
                CreatedDate = DateTime.Now
            });

            return ProjectOperationResult<IndicatorDefDto>.Ok(saved, string.Format("Đã lưu chỉ số {0} (v{1}).", saved.IndicatorCode, saved.DefVersion));
        }

        public ProjectOperationResult<bool> DeleteIndicator(
            string maDuAn, string indicatorCode, string actorUserName, long? actorUserId, string ipAddress)
        {
            if (string.IsNullOrWhiteSpace(maDuAn) || string.IsNullOrWhiteSpace(indicatorCode))
                return ProjectOperationResult<bool>.Fail("VALIDATION_ERROR", "Thiếu mã dự án hoặc mã chỉ số.");

            bool ok = _repo.DeactivateIndicator(maDuAn.Trim(), indicatorCode.Trim(), actorUserName);
            if (ok)
            {
                _repo.WriteAuditLog(new AuditLogDto
                {
                    UserId = actorUserId,
                    UserName = actorUserName,
                    MaDuAn = maDuAn.Trim(),
                    ActionCode = "INDICATOR_DEACTIVATED",
                    TargetType = "REDCAP_INDICATOR_DEF",
                    TargetId = indicatorCode.Trim(),
                    DetailRedacted = "Deactivated indicator " + indicatorCode.Trim(),
                    IpAddress = ipAddress,
                    CreatedDate = DateTime.Now
                });
            }
            return ok
                ? ProjectOperationResult<bool>.Ok(true, "Đã ngừng hoạt động chỉ số " + indicatorCode.Trim())
                : ProjectOperationResult<bool>.Fail("NOT_FOUND", "Không tìm thấy chỉ số.");
        }

        public ProjectOperationResult<IndicatorExecutionResultDto> ComputeIndicator(IndicatorQueryRequest request, UserLogin user)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.MaDuAn) || string.IsNullOrWhiteSpace(request.IndicatorCode))
                return ProjectOperationResult<IndicatorExecutionResultDto>.Fail("VALIDATION_ERROR", "Thiếu mã dự án hoặc mã chỉ số.");

            var def = _repo.GetIndicatorByCode(request.MaDuAn.Trim(), request.IndicatorCode.Trim());
            if (def == null || !def.IsActive)
                return ProjectOperationResult<IndicatorExecutionResultDto>.Fail("NOT_FOUND", "Không tìm thấy chỉ số đang hoạt động.");

            return ExecuteInternal(def, request, user, includePreview: false, allowCache: request.UseCache, depth: 0);
        }

        public ProjectOperationResult<IndicatorExecutionResultDto> PreviewIndicator(
            IndicatorUpsertRequest draft, IndicatorQueryRequest query, UserLogin user)
        {
            var err = ValidateDefinition(draft, out var aggType, out var countUnit);
            if (err != null) return ProjectOperationResult<IndicatorExecutionResultDto>.Fail("VALIDATION_ERROR", err);

            var def = new IndicatorDefDto
            {
                MaDuAn = draft.MaDuAn.Trim(),
                Api_Id = draft.Api_Id,
                IndicatorCode = draft.IndicatorCode.Trim(),
                IndicatorName = draft.IndicatorName.Trim(),
                AggType = aggType,
                CountUnit = countUnit,
                ValueField = string.IsNullOrWhiteSpace(draft.ValueField) ? null : draft.ValueField.Trim(),
                DateField = string.IsNullOrWhiteSpace(draft.DateField) ? null : draft.DateField.Trim(),
                FilterJson = draft.FilterJson,
                NumeratorCode = draft.NumeratorCode,
                DenominatorCode = draft.DenominatorCode,
                DefVersion = 0,
                IsActive = true
            };

            return ExecuteInternal(def, query ?? new IndicatorQueryRequest { MaDuAn = def.MaDuAn }, user, includePreview: true, allowCache: false, depth: 0);
        }

        private ProjectOperationResult<IndicatorExecutionResultDto> ExecuteInternal(
            IndicatorDefDto def, IndicatorQueryRequest request, UserLogin user, bool includePreview, bool allowCache, int depth)
        {
            if (depth > 2)
                return ProjectOperationResult<IndicatorExecutionResultDto>.Fail("RATIO_CYCLE", "Phát hiện tham chiếu RATIO vòng lặp.");

            var scope = _unitScopeService.GetAllowedUnits(user, def.MaDuAn);
            if (scope == null || scope.IsDenied)
                return ProjectOperationResult<IndicatorExecutionResultDto>.Fail(scope?.DenyReason ?? "UNIT_SCOPE_EMPTY", "Không có quyền truy cập đơn vị của dự án này.");

            List<string> allowedUnits = scope.IsUnrestricted ? null : scope.AllowedUnits;
            var project = _projectRepo.GetProjectByCode(def.MaDuAn);
            var period = PeriodRangeCalculator.Resolve(
                request.PeriodType,
                request.PeriodKey,
                project?.PeriodStartDay,
                request.FromDate,
                request.ToDate);

            var exec = new IndicatorExecutionResultDto
            {
                MaDuAn = def.MaDuAn,
                IndicatorCode = def.IndicatorCode,
                IndicatorName = def.IndicatorName,
                AggType = def.AggType,
                DefVersion = def.DefVersion,
                PeriodType = period.PeriodType,
                PeriodKey = period.PeriodKey,
                PeriodLabel = period.Label,
                FromInclusive = period.FromInclusive,
                ToExclusive = period.ToExclusive
            };

            // RATIO: always recompute from numerator & denominator totals (never average ratios!)
            if (string.Equals(def.AggType, "RATIO", StringComparison.OrdinalIgnoreCase))
            {
                var numDef = _repo.GetIndicatorByCode(def.MaDuAn, def.NumeratorCode);
                var denDef = _repo.GetIndicatorByCode(def.MaDuAn, def.DenominatorCode);
                if (numDef == null || denDef == null)
                    return ProjectOperationResult<IndicatorExecutionResultDto>.Fail("RATIO_REF_MISSING", "Không tìm thấy chỉ số tử số hoặc mẫu số.");

                var numRes = ExecuteInternal(numDef, request, user, includePreview: false, allowCache: allowCache, depth: depth + 1);
                if (!numRes.Success) return numRes;
                var denRes = ExecuteInternal(denDef, request, user, includePreview: false, allowCache: allowCache, depth: depth + 1);
                if (!denRes.Success) return denRes;

                exec.TotalNumerator = numRes.Data.TotalValue ?? 0m;
                exec.TotalDenominator = denRes.Data.TotalValue ?? 0m;
                exec.TotalValue = exec.TotalDenominator > 0m
                    ? Math.Round(exec.TotalNumerator.Value / exec.TotalDenominator.Value, 4)
                    : (decimal?)null;

                var byKey = new Dictionary<string, IndicatorResultRowDto>(StringComparer.OrdinalIgnoreCase);
                foreach (var nr in numRes.Data.Rows)
                {
                    string k = (nr.UnitCode ?? "") + "\0" + (nr.Dim1Value ?? "") + "\0" + (nr.Dim2Value ?? "");
                    byKey[k] = new IndicatorResultRowDto { UnitCode = nr.UnitCode, Dim1Value = nr.Dim1Value, Dim2Value = nr.Dim2Value, Numerator = nr.Value ?? 0m, Denominator = 0m };
                }
                foreach (var dr in denRes.Data.Rows)
                {
                    string k = (dr.UnitCode ?? "") + "\0" + (dr.Dim1Value ?? "") + "\0" + (dr.Dim2Value ?? "");
                    if (!byKey.TryGetValue(k, out var row))
                    {
                        row = new IndicatorResultRowDto { UnitCode = dr.UnitCode, Dim1Value = dr.Dim1Value, Dim2Value = dr.Dim2Value, Numerator = 0m, Denominator = 0m };
                        byKey[k] = row;
                    }
                    row.Denominator = dr.Value ?? 0m;
                }
                foreach (var row in byKey.Values)
                {
                    row.Value = row.Denominator > 0m ? Math.Round(row.Numerator.Value / row.Denominator.Value, 4) : (decimal?)null;
                    exec.Rows.Add(row);
                }
                return ProjectOperationResult<IndicatorExecutionResultDto>.Ok(exec);
            }

            bool canUseCache = allowCache
                && period.IsStandardPeriod
                && string.IsNullOrWhiteSpace(request.Dim1Field)
                && string.IsNullOrWhiteSpace(request.Dim2Field)
                && def.DefVersion > 0;

            if (canUseCache)
            {
                var cached = _repo.GetCachedResults(def.MaDuAn, def.IndicatorCode, def.DefVersion, period.PeriodType, period.PeriodKey, allowedUnits);
                if (cached != null && cached.Count > 0)
                {
                    exec.FromCache = true;
                    exec.Rows = cached;
                    exec.TotalValue = AggregateTotal(def.AggType, cached);
                    return ProjectOperationResult<IndicatorExecutionResultDto>.Ok(exec);
                }
            }

            var dict = _repo.GetLatestDictionary(def.MaDuAn, def.Api_Id);
            var compiled = IndicatorFilterCompiler.Compile(def.FilterJson, dict);
            if (!compiled.IsValid)
                return ProjectOperationResult<IndicatorExecutionResultDto>.Fail("INVALID_FILTER", compiled.ErrorMessage);

            var rows = _repo.ExecuteIndicatorSql(
                def, compiled, period.FromInclusive, period.ToExclusive, allowedUnits, request.Dim1Field, request.Dim2Field)
                ?? new List<IndicatorResultRowDto>();

            exec.Rows = rows;
            exec.TotalValue = AggregateTotal(def.AggType, rows);

            if (canUseCache && rows.Count > 0)
            {
                try { _repo.SaveCachedResults(def.MaDuAn, def.IndicatorCode, def.DefVersion, period.PeriodType, period.PeriodKey, rows); }
                catch { }
            }

            if (includePreview)
            {
                exec.PreviewRecords = _repo.QueryPreviewRecords(def, compiled, period.FromInclusive, period.ToExclusive, allowedUnits, 50)
                    ?? new List<IndicatorPreviewRecordDto>();
            }

            return ProjectOperationResult<IndicatorExecutionResultDto>.Ok(exec);
        }

        private static decimal? AggregateTotal(string aggType, List<IndicatorResultRowDto> rows)
        {
            if (rows == null || rows.Count == 0) return 0m;
            var vals = rows.Where(r => r.Value.HasValue).Select(r => r.Value.Value).ToList();
            if (vals.Count == 0) return null;

            switch ((aggType ?? "COUNT").ToUpperInvariant())
            {
                case "MIN": return vals.Min();
                case "MAX": return vals.Max();
                case "AVG": return Math.Round(vals.Average(), 4);
                default: return vals.Sum();
            }
        }

        private static string ValidateDefinition(IndicatorUpsertRequest req, out string aggType, out string countUnit)
        {
            aggType = "COUNT";
            countUnit = "RECORD";
            if (req == null) return "Dữ liệu không hợp lệ.";
            if (string.IsNullOrWhiteSpace(req.MaDuAn)) return "Thiếu mã dự án.";
            if (string.IsNullOrWhiteSpace(req.IndicatorCode) || !CodeRegex.IsMatch(req.IndicatorCode.Trim()))
                return "Mã chỉ số chỉ gồm chữ, số, '_', '.', '-' (2–80 ký tự).";
            if (string.IsNullOrWhiteSpace(req.IndicatorName)) return "Thiếu tên chỉ số.";

            aggType = string.IsNullOrWhiteSpace(req.AggType) ? "COUNT" : req.AggType.Trim().ToUpperInvariant();
            if (!AllowedAggTypes.Contains(aggType))
                return "Kiểu tổng hợp không hợp lệ (chỉ hỗ trợ COUNT, COUNT_DISTINCT, SUM, AVG, MIN, MAX, RATIO).";

            countUnit = string.Equals(req.CountUnit, "ROW", StringComparison.OrdinalIgnoreCase) ? "ROW" : "RECORD";

            if ((aggType == "SUM" || aggType == "AVG" || aggType == "MIN" || aggType == "MAX")
                && string.IsNullOrWhiteSpace(req.ValueField))
                return "Kiểu " + aggType + " yêu cầu chọn trường giá trị (ValueField).";

            if (aggType == "RATIO"
                && (string.IsNullOrWhiteSpace(req.NumeratorCode) || string.IsNullOrWhiteSpace(req.DenominatorCode)))
                return "Kiểu RATIO yêu cầu nhập mã chỉ số tử số và mẫu số.";

            return null;
        }
    }
}
