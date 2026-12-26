using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Data.MultiProject
{
    public class ProjectArchiveService : IProjectArchiveService
    {
        private static readonly HashSet<string> PiiKeyTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "phone", "sdt", "so_dt", "dien_thoai", "tel", "mobile",
            "email", "mail", "cmnd", "cccd", "id_card", "passport",
            "ho_ten", "hoten", "fullname", "full_name", "ten_kh", "patient_name",
            "dia_chi", "diachi", "address", "ngay_sinh", "ngaysinh", "dob"
        };

        private static readonly Regex SafeCodeRegex = new Regex("[^A-Za-z0-9_-]", RegexOptions.Compiled);

        private readonly IProjectArchiveRepository _archiveRepo;
        private readonly IProjectManagementRepository _projectRepo;
        private readonly IApiRegistryService _apiRegistry;
        private readonly IUserProjectAssignmentDA _assignmentDA;
        private readonly IGenericDataExplorerRepository _explorerRepo;
        private readonly ISecretProtector _secretProtector;

        public ProjectArchiveService(
            IProjectArchiveRepository archiveRepo = null,
            IProjectManagementRepository projectRepo = null,
            IApiRegistryService apiRegistry = null,
            IUserProjectAssignmentDA assignmentDA = null,
            IGenericDataExplorerRepository explorerRepo = null,
            ISecretProtector secretProtector = null)
        {
            _archiveRepo = archiveRepo ?? new ProjectArchiveRepository();
            _projectRepo = projectRepo ?? new ProjectManagementRepository();
            _apiRegistry = apiRegistry ?? new ApiRegistryService();
            _assignmentDA = assignmentDA ?? new UserProjectAssignmentDA();
            _explorerRepo = explorerRepo ?? new GenericDataExplorerRepository();
            _secretProtector = secretProtector ?? new SecretProtector();
        }

        public List<DuAnSnapshotDto> GetSnapshots(string maDuAn = null)
        {
            return _archiveRepo.GetSnapshots(maDuAn) ?? new List<DuAnSnapshotDto>();
        }

        public ProjectOperationResult<DuAnSnapshotDto> CreateFrozenSnapshot(
            SnapshotCreateRequest request,
            string archiveRootDir,
            string actorUserName,
            long? actorUserId = null,
            string ipAddress = null,
            DateTime? now = null)
        {
            return CreateSnapshotInternal(
                request,
                existingPendingId: null,
                archiveRootDir: archiveRootDir,
                actorUserName: actorUserName,
                actorUserId: actorUserId,
                ipAddress: ipAddress,
                now: now);
        }

        public SnapshotProcessPendingResult ProcessPendingSnapshots(
            string archiveRootDir,
            string actorUserName,
            long? actorUserId = null,
            string ipAddress = null,
            DateTime? now = null)
        {
            var pending = _archiveRepo.GetPendingSnapshots() ?? new List<DuAnSnapshotDto>();
            var summary = new SnapshotProcessPendingResult { PendingFound = pending.Count };

            foreach (var item in pending)
            {
                var res = CreateSnapshotInternal(
                    new SnapshotCreateRequest
                    {
                        MaDuAn = item.MaDuAn,
                        SnapshotType = SnapshotTypes.ExpiredFrozen,
                        PeriodLabel = item.PeriodLabel
                    },
                    existingPendingId: item.Id,
                    archiveRootDir: archiveRootDir,
                    actorUserName: actorUserName,
                    actorUserId: actorUserId,
                    ipAddress: ipAddress,
                    now: now);

                if (res.Success)
                {
                    summary.Processed++;
                    summary.Messages.Add($"[{item.MaDuAn}] Hoàn tất Frozen Snapshot #{item.Id}.");
                }
                else
                {
                    summary.Failed++;
                    summary.Messages.Add($"[{item.MaDuAn}] Lỗi Snapshot #{item.Id}: {res.Message}");
                }
            }

            return summary;
        }

        private ProjectOperationResult<DuAnSnapshotDto> CreateSnapshotInternal(
            SnapshotCreateRequest request,
            long? existingPendingId,
            string archiveRootDir,
            string actorUserName,
            long? actorUserId,
            string ipAddress,
            DateTime? now)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.MaDuAn))
                return ProjectOperationResult<DuAnSnapshotDto>.Fail("INVALID_PROJECT_CODE", "Vui lòng chọn mã dự án.");

            if (string.IsNullOrWhiteSpace(archiveRootDir))
                return ProjectOperationResult<DuAnSnapshotDto>.Fail("INVALID_ARCHIVE_ROOT", "Thư mục lưu trữ snapshot chưa được cấu hình.");

            string maDuAn = request.MaDuAn.Trim();
            var project = _projectRepo.GetProjectByCode(maDuAn);
            if (project == null)
                return ProjectOperationResult<DuAnSnapshotDto>.Fail("PROJECT_NOT_FOUND", $"Không tìm thấy dự án '{maDuAn}'.");

            var evalTime = now ?? DateTime.Now;
            string actor = string.IsNullOrWhiteSpace(actorUserName) ? "ADMIN" : actorUserName.Trim();
            string snapshotType = NormalizeSnapshotType(request.SnapshotType);
            string periodLabel = string.IsNullOrWhiteSpace(request.PeriodLabel)
                ? evalTime.ToString("yyyy-MM")
                : request.PeriodLabel.Trim();

            bool applyPiiMask = request.ForceMaskPii || project.MaskPiiAfterExpiry;

            var flags = _projectRepo.GetFeatureFlags(maDuAn) ?? new List<DuAnFeatureFlagDto>();
            var renewals = _projectRepo.GetRenewalHistory(maDuAn) ?? new List<DuAnGiaHanLogDto>();
            var apis = _apiRegistry.GetApisByProject(maDuAn) ?? new List<ApiRegistryItemDto>();
            var assignments = _assignmentDA.GetByProject(maDuAn) ?? new List<NguoiDungDuAnDto>();
            var dictionary = _explorerRepo.GetLatestDataDictionary(maDuAn, null) ?? new List<RedcapDataDictionaryDto>();
            var identifierFields = new HashSet<string>(
                dictionary.Where(d => d.IsIdentifier == true && !string.IsNullOrWhiteSpace(d.FieldName))
                          .Select(d => d.FieldName.Trim()),
                StringComparer.OrdinalIgnoreCase);

            var syncLogs = _explorerRepo.GetRecentSyncLogs(maDuAn, 200) ?? new List<SyncLogEntry>();
            var auditLogs = _archiveRepo.GetProjectAuditLogsForArchive(maDuAn, 5000) ?? new List<AuditLogDto>();

            // Redact text defensively before packaging
            foreach (var s in syncLogs)
                s.Message = _secretProtector.RedactText(s.Message);
            foreach (var a in auditLogs)
                a.DetailRedacted = _secretProtector.RedactText(a.DetailRedacted);

            string safeProjectFolder = SanitizeSegment(maDuAn);
            string safePeriod = SanitizeSegment(periodLabel);
            string fileName = $"{safeProjectFolder}_{snapshotType}_{safePeriod}_{evalTime:yyyyMMddHHmmss}.zip";

            string rootFull = Path.GetFullPath(archiveRootDir);
            string projectDir = Path.GetFullPath(Path.Combine(rootFull, safeProjectFolder));
            if (!IsSubPathOf(projectDir, rootFull))
                return ProjectOperationResult<DuAnSnapshotDto>.Fail("INVALID_ARCHIVE_PATH", "Đường dẫn lưu trữ không hợp lệ.");

            Directory.CreateDirectory(projectDir);
            string fullZipPath = Path.GetFullPath(Path.Combine(projectDir, fileName));
            if (!IsSubPathOf(fullZipPath, rootFull))
                return ProjectOperationResult<DuAnSnapshotDto>.Fail("INVALID_ARCHIVE_PATH", "Tên file snapshot không hợp lệ.");

            var manifest = new SnapshotManifest
            {
                MaDuAn = maDuAn,
                TenDuAn = project.TenDuAn,
                ProjectType = project.ProjectType,
                LifecycleStatus = project.LifecycleStatus,
                SnapshotType = snapshotType,
                PeriodLabel = periodLabel,
                MaskPiiApplied = applyPiiMask,
                GeneratedBy = actor,
                GeneratedAtUtc = evalTime.ToUniversalTime(),
                ApiCount = apis.Count,
                UserAssignmentCount = assignments.Count,
                DataDictionaryFieldCount = dictionary.Count,
                RawRecordCount = 0,
                SyncLogCount = syncLogs.Count,
                AuditLogCount = auditLogs.Count
            };

            // DAS-24: Stream ZIP directly to disk FileStream (no MemoryStream, no 10k row cap)
            string zipSha256;
            long fileSize;
            using (var fs = new FileStream(fullZipPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: true))
                {
                    AddUtf8JsonEntry(zip, "project-metadata.json", new
                    {
                        project,
                        featureFlags = flags,
                        renewalHistory = renewals,
                        apis
                    }, manifest);

                    AddUtf8JsonEntry(zip, "user-assignments.json", assignments, manifest);
                    AddUtf8JsonEntry(zip, "data-dictionary.json", dictionary, manifest);

                    manifest.RawRecordCount = StreamRawRecordsJsonEntry(zip, maDuAn, applyPiiMask, identifierFields, manifest);

                    AddUtf8JsonEntry(zip, "sync-logs.json", syncLogs, manifest);
                    AddUtf8JsonEntry(zip, "audit-logs.json", auditLogs, manifest);

                    string readme = BuildHandoverReadme(manifest, project);
                    AddUtf8TextEntry(zip, "README_HANDOVER.txt", readme, manifest);

                    // Manifest last (contains SHA-256 of every other file in ZIP)
                    string manifestJson = JsonConvert.SerializeObject(manifest, Formatting.Indented);
                    var entry = zip.CreateEntry("manifest.json", CompressionLevel.Optimal);
                    using (var es = entry.Open())
                    {
                        var bytes = new UTF8Encoding(true).GetBytes(manifestJson);
                        es.Write(bytes, 0, bytes.Length);
                    }
                }

                fs.Flush();
                fileSize = fs.Length;
                fs.Position = 0;
                using (var sha = SHA256.Create())
                {
                    var hash = sha.ComputeHash(fs);
                    var sbHash = new StringBuilder(hash.Length * 2);
                    foreach (var b in hash) sbHash.Append(b.ToString("x2"));
                    zipSha256 = sbHash.ToString();
                }
            }

            DuAnSnapshotDto resultDto;
            if (existingPendingId.HasValue && existingPendingId.Value > 0)
            {
                _archiveRepo.UpdateSnapshotCompleted(
                    existingPendingId.Value,
                    snapshotType,
                    fullZipPath,
                    zipSha256,
                    fileSize,
                    actor);

                resultDto = _archiveRepo.GetSnapshotById(existingPendingId.Value) ?? new DuAnSnapshotDto
                {
                    Id = existingPendingId.Value,
                    MaDuAn = maDuAn,
                    SnapshotType = snapshotType,
                    PeriodLabel = periodLabel,
                    FilePath = fullZipPath,
                    Sha256Hash = zipSha256,
                    FileSizeBytes = fileSize,
                    CreatedBy = actor,
                    CreatedAt = evalTime
                };
            }
            else
            {
                resultDto = new DuAnSnapshotDto
                {
                    MaDuAn = maDuAn,
                    SnapshotType = snapshotType,
                    PeriodLabel = periodLabel,
                    FilePath = fullZipPath,
                    Sha256Hash = zipSha256,
                    FileSizeBytes = fileSize,
                    CreatedBy = actor,
                    CreatedAt = evalTime
                };
                resultDto.Id = _archiveRepo.InsertSnapshot(resultDto);
            }

            _archiveRepo.WriteAuditLog(new AuditLogDto
            {
                UserId = actorUserId,
                UserName = actor,
                MaDuAn = maDuAn,
                ActionCode = existingPendingId.HasValue ? "SNAPSHOT_PROCESSED_PENDING" : "SNAPSHOT_CREATED",
                TargetType = "BVTL_DU_AN_SNAPSHOT",
                TargetId = resultDto.Id.ToString(),
                DetailRedacted = $"Type={snapshotType}; Period={periodLabel}; Records={manifest.RawRecordCount}; MaskPii={applyPiiMask}; Size={fileSize}; Sha256={zipSha256.Substring(0, 16)}...",
                IpAddress = ipAddress,
                CreatedDate = evalTime
            });

            return ProjectOperationResult<DuAnSnapshotDto>.Ok(resultDto, $"Đã tạo gói Snapshot & Bàn giao ({fileName}).");
        }

        public ProjectOperationResult<SnapshotDownloadResult> LoadSnapshotForDownload(
            long snapshotId,
            string archiveRootDir,
            string actorUserName,
            long? actorUserId = null,
            string ipAddress = null)
        {
            var snap = _archiveRepo.GetSnapshotById(snapshotId);
            if (snap == null)
                return ProjectOperationResult<SnapshotDownloadResult>.Fail("SNAPSHOT_NOT_FOUND", "Không tìm thấy bản ghi snapshot.");

            if (string.IsNullOrWhiteSpace(snap.FilePath))
                return ProjectOperationResult<SnapshotDownloadResult>.Fail("SNAPSHOT_PENDING", "Snapshot đang ở hàng đợi pending, chưa có file ZIP.");

            if (string.IsNullOrWhiteSpace(archiveRootDir))
                return ProjectOperationResult<SnapshotDownloadResult>.Fail("INVALID_ARCHIVE_ROOT", "Thư mục lưu trữ snapshot chưa được cấu hình.");

            string rootFull = Path.GetFullPath(archiveRootDir);
            string resolved = Path.GetFullPath(snap.FilePath);
            if (!IsSubPathOf(resolved, rootFull))
                return ProjectOperationResult<SnapshotDownloadResult>.Fail("PATH_TRAVERSAL_BLOCKED", "Đường dẫn snapshot không hợp lệ.");

            if (!File.Exists(resolved))
                return ProjectOperationResult<SnapshotDownloadResult>.Fail("FILE_NOT_FOUND", "Tệp ZIP snapshot không còn tồn tại trên máy chủ.");

            byte[] bytes = File.ReadAllBytes(resolved);
            string fileName = Path.GetFileName(resolved);

            _archiveRepo.WriteAuditLog(new AuditLogDto
            {
                UserId = actorUserId,
                UserName = string.IsNullOrWhiteSpace(actorUserName) ? "unknown" : actorUserName.Trim(),
                MaDuAn = snap.MaDuAn,
                ActionCode = "ARCHIVE_DOWNLOADED",
                TargetType = "BVTL_DU_AN_SNAPSHOT",
                TargetId = snap.Id.ToString(),
                DetailRedacted = $"File={fileName}; Size={bytes.LongLength}",
                IpAddress = ipAddress,
                CreatedDate = DateTime.Now
            });

            return ProjectOperationResult<SnapshotDownloadResult>.Ok(new SnapshotDownloadResult
            {
                SnapshotId = snap.Id,
                MaDuAn = snap.MaDuAn,
                FileName = fileName,
                ContentType = "application/zip",
                ContentBytes = bytes,
                Sha256Hash = snap.Sha256Hash
            });
        }

        public AuditLogPagedResult QueryAuditLogs(AuditLogFilterRequest filter)
        {
            var res = _archiveRepo.QueryAuditLogs(filter) ?? new AuditLogPagedResult();
            foreach (var item in res.Items)
            {
                item.DetailRedacted = _secretProtector.RedactText(item.DetailRedacted);
            }
            return res;
        }

        public List<AuditLogDto> GetAuditLogsForExport(AuditLogFilterRequest filter)
        {
            var exportReq = new AuditLogFilterRequest
            {
                MaDuAn = filter?.MaDuAn,
                ActionCode = filter?.ActionCode,
                UserName = filter?.UserName,
                Keyword = filter?.Keyword,
                FromDate = filter?.FromDate,
                ToDate = filter?.ToDate,
                PageIndex = 1,
                PageSize = 200
            };

            var allRows = new List<AuditLogDto>();
            var first = _archiveRepo.QueryAuditLogs(exportReq);
            if (first != null && first.Items != null)
            {
                allRows.AddRange(first.Items);
                int totalPages = Math.Min(first.TotalPages, 25); // up to 5000 rows
                for (int p = 2; p <= totalPages; p++)
                {
                    exportReq.PageIndex = p;
                    var next = _archiveRepo.QueryAuditLogs(exportReq);
                    if (next?.Items != null && next.Items.Count > 0)
                        allRows.AddRange(next.Items);
                    else
                        break;
                }
            }

            foreach (var item in allRows)
            {
                item.DetailRedacted = _secretProtector.RedactText(item.DetailRedacted ?? "");
            }
            return allRows;
        }

        public static string MaskPiiInJson(string payloadJson, ISet<string> extraIdentifierFields = null)
        {
            if (string.IsNullOrWhiteSpace(payloadJson)) return payloadJson;
            try
            {
                var token = JToken.Parse(payloadJson);
                MaskTokenRecursive(token, extraIdentifierFields);
                return token.ToString(Formatting.None);
            }
            catch
            {
                return payloadJson;
            }
        }

        private static void MaskTokenRecursive(JToken token, ISet<string> extraIdentifierFields)
        {
            if (token is JObject obj)
            {
                foreach (var prop in obj.Properties().ToList())
                {
                    if (IsPiiField(prop.Name, extraIdentifierFields))
                    {
                        var val = prop.Value?.ToString();
                        if (!string.IsNullOrEmpty(val))
                            prop.Value = "***MASKED***";
                    }
                    else
                    {
                        MaskTokenRecursive(prop.Value, extraIdentifierFields);
                    }
                }
            }
            else if (token is JArray arr)
            {
                foreach (var item in arr)
                    MaskTokenRecursive(item, extraIdentifierFields);
            }
        }

        private static bool IsPiiField(string key, ISet<string> extraIdentifierFields)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            var normalized = key.Trim().ToLowerInvariant();
            if (extraIdentifierFields != null && extraIdentifierFields.Contains(key.Trim())) return true;
            if (PiiKeyTokens.Contains(normalized)) return true;
            foreach (var token in PiiKeyTokens)
            {
                if (normalized.EndsWith("_" + token) || normalized.StartsWith(token + "_"))
                    return true;
            }
            return false;
        }

        private int StreamRawRecordsJsonEntry(
            ZipArchive zip, string maDuAn, bool applyPiiMask, ISet<string> identifierFields, SnapshotManifest manifest)
        {
            var entry = zip.CreateEntry("raw-records.json", CompressionLevel.Optimal);
            int totalWritten = 0;

            using (var es = entry.Open())
            using (var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var utf8 = new UTF8Encoding(false);
                Action<byte[]> writeChunk = bytes =>
                {
                    if (bytes == null || bytes.Length == 0) return;
                    hasher.AppendData(bytes);
                    es.Write(bytes, 0, bytes.Length);
                };

                writeChunk(Encoding.UTF8.GetPreamble());
                writeChunk(utf8.GetBytes("["));

                const int pageSize = 1000;
                int pageIndex = 1;
                bool useLegacyFallback = false;

                while (true)
                {
                    List<RedcapRawRecordDto> batch;
                    if (!useLegacyFallback)
                    {
                        var paged = _explorerRepo.QueryRawRecordsPaged(new GenericExplorerQuery
                        {
                            MaDuAn = maDuAn,
                            PageIndex = pageIndex,
                            PageSize = pageSize
                        }, maxRowsOverride: null);

                        if (paged == null)
                        {
                            useLegacyFallback = true;
                            batch = _explorerRepo.GetRawRecords(maDuAn, null, 50000) ?? new List<RedcapRawRecordDto>();
                        }
                        else
                        {
                            batch = paged.Rows ?? new List<RedcapRawRecordDto>();
                        }
                    }
                    else
                    {
                        break;
                    }

                    if (batch.Count == 0) break;

                    foreach (var r in batch)
                    {
                        var exportItem = applyPiiMask
                            ? new RedcapRawRecordDto
                            {
                                Id = r.Id, MaDuAn = r.MaDuAn, Api_Id = r.Api_Id, RecordId = r.RecordId,
                                EventName = r.EventName, RepeatInstrument = r.RepeatInstrument,
                                RepeatInstance = r.RepeatInstance, Dag = r.Dag, UnitCode = r.UnitCode,
                                FormCompleteStatus = r.FormCompleteStatus,
                                PayloadJson = MaskPiiInJson(r.PayloadJson, identifierFields),
                                PayloadHash = r.PayloadHash, IsDeletedInSource = r.IsDeletedInSource,
                                SyncedAt = r.SyncedAt
                            }
                            : r;

                        if (totalWritten > 0) writeChunk(utf8.GetBytes(","));
                        writeChunk(utf8.GetBytes(JsonConvert.SerializeObject(exportItem)));
                        totalWritten++;
                    }

                    if (useLegacyFallback || batch.Count < pageSize) break;
                    pageIndex++;
                }

                writeChunk(utf8.GetBytes("]"));
                var hashBytes = hasher.GetHashAndReset();
                var sb = new StringBuilder(hashBytes.Length * 2);
                foreach (var b in hashBytes) sb.Append(b.ToString("x2"));
                manifest.FileChecksumsSha256["raw-records.json"] = sb.ToString();
            }

            return totalWritten;
        }

        private static string NormalizeSnapshotType(string type)
        {
            if (string.IsNullOrWhiteSpace(type)) return SnapshotTypes.ManualSnapshot;
            var upper = type.Trim().ToUpperInvariant();
            if (upper == SnapshotTypes.ExpiredFrozen || upper == SnapshotTypes.FinalArchive || upper == SnapshotTypes.ManualSnapshot)
                return upper;
            return SnapshotTypes.ManualSnapshot;
        }

        private static string SanitizeSegment(string value)
        {
            var clean = SafeCodeRegex.Replace((value ?? "NA").Trim(), "_");
            return string.IsNullOrWhiteSpace(clean) ? "NA" : clean;
        }

        private static bool IsSubPathOf(string candidateFullPath, string rootFullPath)
        {
            var root = rootFullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var candidate = candidateFullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        private static void AddUtf8JsonEntry(ZipArchive zip, string entryName, object payload, SnapshotManifest manifest)
        {
            string json = JsonConvert.SerializeObject(payload, Formatting.Indented);
            AddUtf8TextEntry(zip, entryName, json, manifest);
        }

        private static void AddUtf8TextEntry(ZipArchive zip, string entryName, string content, SnapshotManifest manifest)
        {
            var bytes = new UTF8Encoding(true).GetBytes(content ?? string.Empty);
            manifest.FileChecksumsSha256[entryName] = ComputeSha256Hex(bytes);
            var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using (var es = entry.Open())
            {
                es.Write(bytes, 0, bytes.Length);
            }
        }

        private static string ComputeSha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(bytes ?? new byte[0]);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (var b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static string BuildHandoverReadme(SnapshotManifest m, DuAnV2Dto project)
        {
            var sb = new StringBuilder();
            sb.AppendLine("==========================================================");
            sb.AppendLine("  GÓI BÀN GIAO & KHÓA SỔ DỰ ÁN (DAS MULTI-PROJECT v2)");
            sb.AppendLine("==========================================================");
            sb.AppendLine($"Dự án         : {m.MaDuAn} — {m.TenDuAn}");
            sb.AppendLine($"Loại dự án    : {m.ProjectType}");
            sb.AppendLine($"Trạng thái    : {m.LifecycleStatus}");
            sb.AppendLine($"Loại Snapshot : {m.SnapshotType}");
            sb.AppendLine($"Kỳ báo cáo    : {m.PeriodLabel}");
            sb.AppendLine($"Thời gian tạo : {m.GeneratedAtUtc:yyyy-MM-dd HH:mm:ss} UTC");
            sb.AppendLine($"Người tạo     : {m.GeneratedBy}");
            sb.AppendLine($"Che mờ PII    : {(m.MaskPiiApplied ? "CÓ (đã che mờ các trường định danh phổ biến)" : "KHÔNG")}");
            sb.AppendLine($"Hạn truy cập  : {(project.ArchiveAccessUntil.HasValue ? project.ArchiveAccessUntil.Value.ToString("yyyy-MM-dd") : "Theo chính sách hệ thống")}");
            sb.AppendLine();
            sb.AppendLine("Chính sách Mode A:");
            sb.AppendLine("- Dự án hết hạn chỉ cho phép xem/tải báo cáo khóa sổ; không ghi mới hoặc đồng bộ.");
            sb.AppendLine("- Toàn bộ API token đã được ẩn (masked); không chứa khóa bí mật.");
            sb.AppendLine();
            sb.AppendLine("Thống kê tệp đính kèm:");
            sb.AppendLine($"- Số API REDCap         : {m.ApiCount}");
            sb.AppendLine($"- Số phân quyền User    : {m.UserAssignmentCount}");
            sb.AppendLine($"- Số trường Dictionary  : {m.DataDictionaryFieldCount}");
            sb.AppendLine($"- Số bản ghi Raw Record : {m.RawRecordCount}");
            sb.AppendLine($"- Số log Sync gần nhất  : {m.SyncLogCount}");
            sb.AppendLine($"- Số log Audit          : {m.AuditLogCount}");
            sb.AppendLine();
            sb.AppendLine("Kiểm tra toàn vẹn:");
            sb.AppendLine("- Đối chiếu SHA-256 từng file trong manifest.json.");
            return sb.ToString();
        }
    }
}
