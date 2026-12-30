using System.Threading.Tasks;

namespace Content.Server.Database;

// CMU14: RuCM Distress Signal telemetry.
public partial interface IServerDbManager
{
    /// <summary>
    /// Save a full JSON snapshot for an existing round. Older and duplicate sequences are ignored.
    /// </summary>
    Task UpsertDistressTelemetry(int roundId, int sequence, string payload);
}

public sealed partial class ServerDbManager
{
    public Task UpsertDistressTelemetry(int roundId, int sequence, string payload)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.UpsertDistressTelemetry(roundId, sequence, payload));
    }
}
