using Data.InterfaceDA.MultiProject;
using Model.ModelExtend;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Data.MultiProject.RedcapSync
{
    public class LegacySyncHandler : IRedcapSyncHandler
    {
        private static readonly string[] LegacyPrefixes = { "BVTL_", "CD43_", "CH07_", "VIIV_" };
        private static readonly string[] LegacyExactNames = { "PhieuXuatNhap", "ChiTietPhieuXuatNhap" };

        private readonly ILegacyCd45SyncPipeline _pipeline;

        public LegacySyncHandler(ILegacyCd45SyncPipeline pipeline)
        {
            _pipeline = pipeline;
        }

        public bool CanHandle(RedcapSyncContext ctx)
        {
            if (ctx == null) return false;
            if (string.Equals(ctx.ProjectType, ProjectType.Legacy, StringComparison.OrdinalIgnoreCase))
                return true;
            if (ctx.TableNames == null) return false;
            return ctx.TableNames.Any(t =>
                t != null &&
                (LegacyPrefixes.Any(p => t.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                 || LegacyExactNames.Any(n => string.Equals(t, n, StringComparison.OrdinalIgnoreCase))));
        }

        public async Task<RedcapSyncExecutionResult> SyncAsync(RedcapSyncContext ctx)
        {
            var baseResult = await _pipeline.ExecuteAsync(
                ctx.UrlApi, ctx.Token, ctx.ReportId, ctx.MaDuAn,
                ctx.TableNames ?? new List<string>(), ctx.ApiCode, ctx.RawOrLabel);
            return new RedcapSyncExecutionResult
            {
                Success = baseResult?.Success ?? false,
                MessageRedacted = baseResult?.Message
            };
        }
    }
}
