using Data.InterfaceDA.MultiProject;
using log4net;
using Model.Model;
using Model.ModelExtend.MultiProject;
using Newtonsoft.Json;
using System;
using System.Data.SqlClient;
using System.Linq;

namespace Data.MultiProject
{
    public class RedcapDiscoveryRepository : IRedcapDiscoveryRepository
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private static bool TableExists(BVTL_REPORTINGEntities db, string tableName)
        {
            var objectId = db.Database
                .SqlQuery<int?>("SELECT OBJECT_ID(@TableName, 'U')", new SqlParameter("TableName", "dbo." + tableName))
                .FirstOrDefault();
            return objectId != null;
        }

        public void SaveProfile(RedcapProjectProfileDto profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (profile.Api_Id <= 0) throw new ArgumentException("Api_Id phải > 0 khi lưu profile.", nameof(profile));

            try
            {
                using (var db = new BVTL_REPORTINGEntities())
                {
                    if (!TableExists(db, "REDCAP_PROJECT_PROFILE")) return;

                    const string upsertSql = @"
                        IF EXISTS (SELECT 1 FROM dbo.REDCAP_PROJECT_PROFILE WHERE Api_Id = @Api_Id)
                            UPDATE dbo.REDCAP_PROJECT_PROFILE SET
                                MaDuAn               = @MaDuAn,
                                RedcapVersion        = @RedcapVersion,
                                RedcapProjectId      = @RedcapProjectId,
                                ProjectTitle         = @ProjectTitle,
                                RecordIdField        = @RecordIdField,
                                IsLongitudinal       = @IsLongitudinal,
                                HasRepeating         = @HasRepeating,
                                InstrumentsJson      = @InstrumentsJson,
                                EventsJson           = @EventsJson,
                                FormEventMapJson     = @FormEventMapJson,
                                RepeatingJson        = @RepeatingJson,
                                DagsJson             = @DagsJson,
                                ExportFieldNamesJson = @ExportFieldNamesJson,
                                ProfileHash          = @ProfileHash,
                                DiscoveredAt         = @DiscoveredAt,
                                WarningsJson         = @WarningsJson
                            WHERE Api_Id = @Api_Id
                        ELSE
                            INSERT INTO dbo.REDCAP_PROJECT_PROFILE (
                                Api_Id, MaDuAn, RedcapVersion, RedcapProjectId, ProjectTitle,
                                RecordIdField, IsLongitudinal, HasRepeating,
                                InstrumentsJson, EventsJson, FormEventMapJson, RepeatingJson,
                                DagsJson, ExportFieldNamesJson, ProfileHash, DiscoveredAt, WarningsJson
                            ) VALUES (
                                @Api_Id, @MaDuAn, @RedcapVersion, @RedcapProjectId, @ProjectTitle,
                                @RecordIdField, @IsLongitudinal, @HasRepeating,
                                @InstrumentsJson, @EventsJson, @FormEventMapJson, @RepeatingJson,
                                @DagsJson, @ExportFieldNamesJson, @ProfileHash, @DiscoveredAt, @WarningsJson
                            )";

                    db.Database.ExecuteSqlCommand(upsertSql,
                        new SqlParameter("Api_Id", profile.Api_Id),
                        new SqlParameter("MaDuAn", (object)profile.MaDuAn ?? DBNull.Value),
                        new SqlParameter("RedcapVersion", (object)profile.RedcapVersion ?? DBNull.Value),
                        new SqlParameter("RedcapProjectId", (object)profile.RedcapProjectId ?? DBNull.Value),
                        new SqlParameter("ProjectTitle", (object)profile.ProjectTitle ?? DBNull.Value),
                        new SqlParameter("RecordIdField", (object)profile.RecordIdField ?? DBNull.Value),
                        new SqlParameter("IsLongitudinal", profile.IsLongitudinal),
                        new SqlParameter("HasRepeating", profile.HasRepeating),
                        new SqlParameter("InstrumentsJson", (object)profile.InstrumentsJson ?? DBNull.Value),
                        new SqlParameter("EventsJson", (object)profile.EventsJson ?? DBNull.Value),
                        new SqlParameter("FormEventMapJson", (object)profile.FormEventMapJson ?? DBNull.Value),
                        new SqlParameter("RepeatingJson", (object)profile.RepeatingJson ?? DBNull.Value),
                        new SqlParameter("DagsJson", (object)profile.DagsJson ?? DBNull.Value),
                        new SqlParameter("ExportFieldNamesJson", (object)profile.ExportFieldNamesJson ?? DBNull.Value),
                        new SqlParameter("ProfileHash", (object)profile.ProfileHash ?? DBNull.Value),
                        new SqlParameter("DiscoveredAt", (object)profile.DiscoveredAt ?? DBNull.Value),
                        new SqlParameter("WarningsJson", (object)profile.WarningsJson ?? DBNull.Value));
                }
            }
            catch (Exception ex)
            {
                log.Error("RedcapDiscoveryRepository.SaveProfile failed: " + ex.Message, ex);
                throw;
            }
        }

        public RedcapProjectProfileDto GetProfile(int apiId)
        {
            try
            {
                using (var db = new BVTL_REPORTINGEntities())
                {
                    if (!TableExists(db, "REDCAP_PROJECT_PROFILE")) return null;

                    const string sql = @"
                        SELECT Api_Id, MaDuAn, RedcapVersion, RedcapProjectId, ProjectTitle,
                               RecordIdField, IsLongitudinal, HasRepeating,
                               InstrumentsJson, EventsJson, FormEventMapJson, RepeatingJson,
                               DagsJson, ExportFieldNamesJson, ProfileHash, DiscoveredAt, WarningsJson
                        FROM dbo.REDCAP_PROJECT_PROFILE
                        WHERE Api_Id = @Api_Id";

                    return db.Database.SqlQuery<RedcapProjectProfileDto>(sql,
                        new SqlParameter("Api_Id", apiId)).FirstOrDefault();
                }
            }
            catch (Exception ex)
            {
                log.Error("RedcapDiscoveryRepository.GetProfile failed: " + ex.Message, ex);
                throw;
            }
        }
    }
}
