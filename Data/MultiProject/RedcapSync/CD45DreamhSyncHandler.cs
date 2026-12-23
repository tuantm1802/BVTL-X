using Data.InterfaceDA.MultiProject;
using Model.ModelExtend;
using Model.ModelExtend.MultiProject;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Data.MultiProject.RedcapSync
{
    public class CD45DreamhSyncHandler : IRedcapSyncHandler
    {
        private readonly ILegacyCd45SyncPipeline _pipeline;

        public CD45DreamhSyncHandler(ILegacyCd45SyncPipeline pipeline)
        {
            _pipeline = pipeline;
        }

        public bool CanHandle(RedcapSyncContext ctx)
        {
            if (ctx == null) return false;
            if (string.Equals(ctx.ProjectType, ProjectType.DreamH, StringComparison.OrdinalIgnoreCase))
                return true;
            return ctx.TableNames != null && ctx.TableNames.Any(t =>
                t != null && t.StartsWith("CD45_", StringComparison.OrdinalIgnoreCase));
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
