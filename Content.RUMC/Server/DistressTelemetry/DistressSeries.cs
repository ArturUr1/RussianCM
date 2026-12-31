using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Content.Server._RuMC14.DistressTelemetry;

// CMU14: the collector reads the latest complete prefix, including rounds interrupted before scoring.
internal sealed class DistressSeries(int roundId, int? readyPlayers, bool forced, string? build)
{
    internal const int MaxSamples = 361;
    private readonly List<DistressSnapshot> _samples = new();
    internal int RoundId => roundId;
    internal int Sequence { get; private set; }
    internal bool Truncated { get; private set; }
    internal Dictionary<string, int> Events { get; } = new();
    internal Dictionary<string, int> Counters { get; } = new();

    internal static bool ShouldStart(string? preset, int id, bool enabled) =>
        enabled && id > 0 && preset == "DistressSignal";

    internal void Append(DistressSnapshot sample, bool final)
    {
        Sequence++;
        if (_samples.Count > 0 && sample.Seconds == _samples[^1].Seconds)
            _samples.RemoveAt(_samples.Count - 1);

        if (_samples.Count >= MaxSamples)
        {
            Truncated = true;
            if (!final)
                return;
        }

        sample.Counters = new(Counters);
        _samples.Add(sample);
    }

    // Samples never change after append. Copy the mutable collections before background serialization.
    internal DistressRecord Freeze(bool complete, string? planet, string? platoon, string? threat,
        DistressDetail? detail = null) =>
        new(detail == null ? 1 : 2, "DistressSignal", readyPlayers, forced, build, planet, platoon, threat,
            complete, Truncated, new(Events), new(Counters), _samples.ToArray(), detail);
}

internal sealed record DistressRecord(
    int Schema, string Preset, int? ReadyPlayers, bool Forced, string? Build, string? Planet,
    string? Platoon, string? Threat, bool Complete, bool Truncated, Dictionary<string, int> Events,
    Dictionary<string, int> Counters, DistressSnapshot[] Samples,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DistressDetail? Detail)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string Serialize() => JsonSerializer.Serialize(this, Options);

    // A later checkpoint replaces a failed one. Only the final write has no
    // successor. Retrying the same sequence is safe even if the commit succeeded.
    internal async Task SaveAsync(Func<string, Task> upsert)
    {
        var payload = await Task.Run(Serialize);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await upsert(payload);
                return;
            }
            catch (Exception e) when (Complete && attempt < 2 && e is not OperationCanceledException)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt == 0 ? 1 : 3));
            }
        }
    }
}
