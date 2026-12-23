using Common.ICommon;
using Data.InterfaceDA.MultiProject;
using log4net;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Data.MultiProject
{
    public class SyncGovernanceService : ISyncGovernanceService
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(SyncGovernanceService));

        private readonly ISyncGovernanceRepository _repo;
        private readonly IProjectValidityService _validity;
        private readonly ISecretProtector _secret;

        public SyncGovernanceService(
            ISyncGovernanceRepository repo = null,
            IProjectValidityService validity = null,
            ISecretProtector secret = null)
        {
            _repo = repo ?? new SyncGovernanceRepository();
            _validity = validity ?? new ProjectValidityService();
            _secret = secret ?? new Common.Common.SecretProtector();
        }

        public bool IsGlobalAutoSyncEnabled()
        {
            try
            {
                var raw = _repo.GetSetting("GlobalAutoSyncEnabled");
                if (string.IsNullOrWhiteSpace(raw)) return false;
                var v = raw.Trim();
                return string.Equals(v, "true", StringComparison.OrdinalIgnoreCase)
                    || v == "1";
            }
            catch (Exception ex)
            {
                log.Warn($"[SyncGovernanceService.IsGlobalAutoSyncEnabled] Exception -> fail-closed: {ex.Message}");
                return false;
            }
        }

        public void SetGlobalAutoSyncEnabled(bool enabled, string actorUserName)
        {
            _repo.UpsertSetting("GlobalAutoSyncEnabled", enabled ? "true" : "false", actorUserName);
        }

        public SyncRunTicket BeginSyncRun(string apiCode, string maDuAn, bool isAdmin, bool isManual, DateTime? now = null)
        {
            // Gate 1: global flag (only applies to scheduled runs)
            if (!isManual && !IsGlobalAutoSyncEnabled())
            {
                log.Info($"[BeginSyncRun] ApiCode={apiCode} -> SKIPPED_GLOBAL_OFF");
                return new SyncRunTicket(false, "SKIPPED_GLOBAL_OFF", "GlobalAutoSyncEnabled=false");
            }

            // Gate 2: project validity
            ProjectValidityResult validity;
            try
            {
                validity = _validity.GetValidity(maDuAn, isAdmin, now);
            }
            catch (Exception ex)
            {
                log.Warn($"[BeginSyncRun] GetValidity exception for {maDuAn}: {ex.Message} -> SKIPPED_PROJECT_INVALID");
                return new SyncRunTicket(false, "SKIPPED_PROJECT_INVALID", "ValidityCheckError: " + ex.Message);
            }

            if (!validity.CanSync)
            {
                log.Info($"[BeginSyncRun] ApiCode={apiCode} MaDuAn={maDuAn} -> SKIPPED_PROJECT_INVALID ({validity.Reason})");
                return new SyncRunTicket(false, "SKIPPED_PROJECT_INVALID", validity.Reason);
            }

            // Gate 3: distributed lock
            string lockResource = "DAS_SYNC_" + apiCode;
            IAppLockHandle handle;
            try
            {
                handle = _repo.TryAcquireAppLock(lockResource, 0);
            }
            catch (Exception ex)
            {
                log.Warn($"[BeginSyncRun] TryAcquireAppLock exception for {lockResource}: {ex.Message} -> SKIPPED_LOCKED");
                return new SyncRunTicket(false, "SKIPPED_LOCKED", "LockAcquireError: " + ex.Message);
            }

            if (!handle.Acquired)
            {
                handle.Dispose();
                log.Info($"[BeginSyncRun] ApiCode={apiCode} -> SKIPPED_LOCKED");
                return new SyncRunTicket(false, "SKIPPED_LOCKED", "Another instance holds the lock");
            }

            return new SyncRunTicket(true, lockHandle: handle);
        }

        public void WriteSyncLog(SyncLogEntry entry)
        {
            try
            {
                // Always redact before persisting
                if (entry.Message != null)
                    entry.Message = _secret.RedactText(entry.Message);
                _repo.InsertSyncLog(entry);
            }
            catch (Exception ex)
            {
                log.Warn($"[SyncGovernanceService.WriteSyncLog] {ex.Message}");
            }
        }

        public NotifyRoutingResult ResolveTelegramTargets(string maDuAn, DateTime? now = null)
        {
            var evalTime = now ?? DateTime.Now;
            var result = new NotifyRoutingResult();

            try
            {
                var configs = _repo.GetNotifyConfigs(maDuAn, "Telegram");
                if (configs == null || configs.Count == 0)
                {
                    result.FromProjectConfig = false;
                    return result;
                }

                var active = configs.Where(c => c.IsEnabled).ToList();
                if (active.Count == 0)
                {
                    result.FromProjectConfig = false;
                    return result;
                }

                // Check cooldown: suppress if ALL active configs are still within cooldown
                var eligible = active.Where(c =>
                    c.CooldownMinutes <= 0 ||
                    c.LastSentAt == null ||
                    (evalTime - c.LastSentAt.Value).TotalMinutes >= c.CooldownMinutes
                ).ToList();

                if (eligible.Count == 0)
                {
                    result.FromProjectConfig = true;
                    result.Suppressed = true;
                    return result;
                }

                result.FromProjectConfig = true;
                result.Suppressed = false;
                result.ConfigIds = eligible.Select(c => c.Id).ToList();

                foreach (var cfg in eligible)
                {
                    if (string.IsNullOrWhiteSpace(cfg.TargetRef)) continue;
                    var ids = cfg.TargetRef.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var id in ids)
                    {
                        var trimmed = id.Trim();
                        if (!string.IsNullOrEmpty(trimmed) && !result.ChatIds.Contains(trimmed))
                            result.ChatIds.Add(trimmed);
                    }
                }
            }
            catch (Exception ex)
            {
                log.Warn($"[SyncGovernanceService.ResolveTelegramTargets] {ex.Message}");
            }

            return result;
        }

        public void MarkNotified(IEnumerable<int> configIds, DateTime now)
        {
            try
            {
                _repo.UpdateNotifyLastSent(configIds, now);
            }
            catch (Exception ex)
            {
                log.Warn($"[SyncGovernanceService.MarkNotified] {ex.Message}");
            }
        }
    }
}
