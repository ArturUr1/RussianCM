using System.Threading.Tasks;
using Content.Server.CMU14.Round;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._RuMC14.DistressTelemetry;

// CMU14: sampled when a round starts, never toggled halfway through a series.
[CVarDefs]
public static class DistressTelemetryCVars
{
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("rucm.distress_telemetry", true, CVar.SERVERONLY | CVar.SERVER);
}

public sealed partial class DistressTelemetrySystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private AuRoundSystem _round = default!;
    [Dependency] private PlatoonSpawnRuleSystem _platoons = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IServerDbManager _db = default!;

    private static readonly EntProtoId GovforRule = "AddGovfor";
    private (int RoundId, int Players, bool Forced)? _assignment;
    private DistressSeries? _series;
    private TimeSpan _start;
    private TimeSpan _next;
    private Task _checkpoint = Task.CompletedTask;
    private bool IsTracking => _series != null && _ticker.RunLevel == GameRunLevel.InRound;
    private int Seconds => Math.Max(0, (int) (_timing.CurTime - _start).TotalSeconds);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RulePlayerJobsAssignedEvent>(OnAssigned);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<RoundEndMessageEvent>(OnEnd);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ResetSeries());
        InitializeEvents();
    }

    private void OnAssigned(RulePlayerJobsAssignedEvent ev)
    {
        // After rule-owned jobs leave the pool. Includes voters whose bodies spawn after InRound.
        _assignment = (_ticker.RoundId, ev.Profiles.Count, ev.Forced);
    }

    private void OnRunLevel(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.InRound || ev.Old == GameRunLevel.InRound)
            return;

        var assignment = _assignment;
        ResetSeries();
        var preset = _ticker.CurrentPreset?.ID ?? _ticker.Preset?.ID ?? _round.SelectedPreset?.ID;
        if (!DistressSeries.ShouldStart(preset, _ticker.RoundId, _config.GetCVar(DistressTelemetryCVars.Enabled)))
            return;

        var build = _config.GetCVar(CVars.BuildVersion);
        var matched = assignment?.RoundId == _ticker.RoundId;
        _series = new DistressSeries(_ticker.RoundId, matched ? assignment?.Players : null,
            matched && assignment?.Forced == true, string.IsNullOrWhiteSpace(build) ? null : build);
        _start = _timing.CurTime;
        _next = _start + TimeSpan.FromMinutes(1);
        Sample(false);
    }

    private void ResetSeries()
    {
        _checkpoint = Task.CompletedTask;
        _series = null;
        _assignment = null;
        ResetEvents();
    }

    private void Mark(string kind) => _series?.Events.TryAdd(kind, Seconds);

    private void Count(string kind, int amount = 1)
    {
        if (_series is { } series)
            series.Counters[kind] = (int) Math.Min(int.MaxValue, (long) series.Counters.GetValueOrDefault(kind) + amount);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_series == null || _series.Truncated || _timing.CurTime < _next || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        // A delayed frame gets one real observation, never backfilled copies.
        _next = _start + TimeSpan.FromMinutes(Seconds / 60 + 1);
        Sample(false);
    }

    private void OnEnd(RoundEndMessageEvent ev)
    {
        if (_series == null || _series.RoundId != ev.RoundId || _ticker.RunLevel != GameRunLevel.PostRound)
            return;

        Sample(true);
        ResetSeries();
    }

    private void Sample(bool complete)
    {
        if (_series is not { } series)
            return;

        try
        {
            var snapshot = CaptureSnapshot(Seconds);
            series.Append(snapshot, complete);
            if (!complete && !_checkpoint.IsCompleted)
                return;

            var record = series.Freeze(complete, _round.GetSelectedPlanetId(),
                _ticker.IsGameRuleActive(GovforRule.Id) ? _platoons.SelectedGovforPlatoon?.ID : null,
                _round.SelectedThreat?.ID);
            _checkpoint = Persist(series.RoundId, series.Sequence, record);
        }
        catch (Exception e)
        {
            // Collection must not block starting, playing or ending the round.
            Log.Error($"Distress telemetry sample failed for round {series.RoundId}: {e}");
        }
    }

    private async Task Persist(int roundId, int sequence, DistressRecord record)
    {
        try
        {
            var payload = await Task.Run(record.Serialize);
            await _db.UpsertDistressTelemetry(roundId, sequence, payload);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to persist Distress telemetry for round {roundId}, sequence {sequence}: {e}");
        }
    }
}
