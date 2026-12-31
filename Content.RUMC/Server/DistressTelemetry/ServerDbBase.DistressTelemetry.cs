using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// CMU14: RuCM Distress Signal telemetry.
public abstract partial class ServerDbBase
{
    internal async Task UpsertDistressTelemetry(int roundId, int sequence, string payload)
    {
        await using var db = await GetDb();
        await UpsertDistressTelemetry(db.DbContext, roundId, sequence, payload);
    }

    // The final write can complete before an earlier checkpoint. Compare versions in the same statement.
    internal static Task UpsertDistressTelemetry(ServerDbContext db, int roundId, int sequence, string payload)
    {
        return db.Database.ExecuteSqlAsync($"""
            INSERT INTO rucm_distress_telemetry (round_id, sequence, payload, recorded_at)
            VALUES ({roundId}, {sequence}, {payload}, {DateTime.UtcNow})
            ON CONFLICT (round_id) DO UPDATE
            SET sequence = excluded.sequence, payload = excluded.payload, recorded_at = excluded.recorded_at
            WHERE excluded.sequence > rucm_distress_telemetry.sequence
            """);
    }
}
