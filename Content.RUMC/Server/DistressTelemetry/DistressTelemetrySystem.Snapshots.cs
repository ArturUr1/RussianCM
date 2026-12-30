// RuCM / CMU14: aggregate combat rosters for the CMU Distress Signal preset.
using Content.Server._RMC14.Rules;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.CMU14.Xenomorphs.Pathogen.Walker;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Zombies;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._RuMC14.DistressTelemetry;

public sealed partial class DistressTelemetrySystem
{
    [Dependency] private CMDistressSignalRuleSystem _snapDistress = default!;
    [Dependency] private SharedXenoHiveSystem _snapHive = default!;
    [Dependency] private SharedJobSystem _snapJobs = default!;
    [Dependency] private SharedMindSystem _snapMind = default!;
    [Dependency] private RMCPlanetSystem _snapPlanet = default!;
    [Dependency] private PlayTimeTrackingManager _snapPlayTime = default!;

    private static readonly ProtoId<JobPrototype> _snapQueenRole = "CMXenoQueen";
    private static readonly ProtoId<JobPrototype> _snapLarvaRole = "CMXenoLarva";

    // No life-state checks here: a death/revival event and a roster must use the same side.
    private bool IsTelemetryGovfor(EntityUid uid)
        => TryComp<MarineComponent>(uid, out var marine)
            && string.Equals(marine.Faction, "govfor", StringComparison.OrdinalIgnoreCase)
            && !HasComp<SynthComponent>(uid)
            && !HasComp<ZombieComponent>(uid)
            && !HasComp<CMUPathogenWalkerComponent>(uid);

    private bool IsTelemetryXeno(EntityUid uid)
        => TryComp<XenoComponent>(uid, out var xeno)
            && xeno.CountedInSlots
            && _snapHive.GetHive(uid)?.Owner == _snapDistress.TheHive;

    internal DistressSnapshot CaptureSnapshot(int seconds, DistressRoster? roster = null)
    {
        var snapshot = new DistressSnapshot { Seconds = seconds };
        // GameTicker creates both the primary hive and the pathogen hive even on CMU presets.
        var hiveId = _snapDistress.TheHive;
        if (TryComp<HiveComponent>(hiveId, out var hive))
        {
            snapshot.BurrowedLarvae = hive.BurrowedLarva;
            snapshot.SurgeLarvae = TryComp<HijackBurrowedSurgeComponent>(hiveId, out var surge)
                ? surge.PooledLarva
                : 0;
        }

        var marines = EntityQueryEnumerator<MarineComponent, MobStateComponent>();
        while (marines.MoveNext(out var uid, out _, out var mob))
        {
            if (mob.CurrentState is not (MobState.Alive or MobState.Critical) || !IsTelemetryGovfor(uid))
                continue;

            snapshot.Govfor++;
            if (HasComp<VictimInfectedComponent>(uid))
                snapshot.GovforInfected++;
            if (HasComp<XenoNestedComponent>(uid))
                snapshot.GovforNested++;
            if (mob.CurrentState == MobState.Critical)
                snapshot.GovforCritical++;
            else if (TryComp<ActorComponent>(uid, out var actor))
            {
                snapshot.GovforActive++;
                if (_snapPlanet.IsOnPlanetLevel(Transform(uid)))
                    snapshot.GovforGround++;

                JobPrototype? job = null;
                if (_snapMind.TryGetMind(uid, out var mind, out _))
                    _snapJobs.MindTryGetJob(mind, out job);

                var role = job?.RoundRole ?? job?.ID ?? "Unknown";
                roster?.Observe(seconds, actor.PlayerSession.UserId.UserId, actor.PlayerSession.AuthType, "govfor", role);
                snapshot.GovforRoles[role] = snapshot.GovforRoles.GetValueOrDefault(role) + 1;
                CaptureExperience(snapshot, actor, job, "govfor", DistressSnapshot.GovforGroup(role));
            }
        }

        var xenos = EntityQueryEnumerator<XenoComponent, MobStateComponent>();
        while (xenos.MoveNext(out var uid, out var xeno, out var mob))
        {
            if (mob.CurrentState is not (MobState.Alive or MobState.Critical) || !IsTelemetryXeno(uid))
                continue;

            snapshot.Xenos++;
            var caste = xeno.Role.Id;
            var queen = xeno.Role == _snapQueenRole;
            snapshot.QueenAlive |= queen;
            if (xeno.Role == _snapLarvaRole)
                snapshot.Larvae++;
            if (mob.CurrentState == MobState.Critical)
                snapshot.XenosCritical++;
            else if (TryComp<ActorComponent>(uid, out var actor))
            {
                snapshot.XenosActive++;
                snapshot.QueenActive |= queen;
                if (_snapPlanet.IsOnPlanetLevel(Transform(uid)))
                    snapshot.XenosGround++;

                snapshot.XenoCastes[caste] = snapshot.XenoCastes.GetValueOrDefault(caste) + 1;
                roster?.Observe(seconds, actor.PlayerSession.UserId.UserId, actor.PlayerSession.AuthType, "xenos", caste);
                if (snapshot.CollectExperience)
                {
                    ProtoMan.TryIndex(xeno.Role, out var job);
                    CaptureExperience(snapshot, actor, job, "xenos", queen ? "queen" : null);
                }
            }
        }

        return snapshot;
    }

    private void CaptureExperience(DistressSnapshot snapshot, ActorComponent actor, JobPrototype? job,
        string side, string? group)
    {
        if (!snapshot.CollectExperience)
            return;

        // Read the in-memory cache once. Never flush trackers, query the database or retain a session.
        _snapPlayTime.TryGetTrackerTimes(actor.PlayerSession, out var times);
        var tracker = job?.PlayTimeTracker.Id;
        snapshot.AddExperience(side, times, tracker);
        if (group != null)
            snapshot.AddExperience(group, times, tracker);
    }
}

/// <summary>
/// Faction totals include critical and unclaimed bodies. Active, ground and role counts require
/// an attached player in MobState.Alive. Ground includes the planet's connected Z-levels.
/// </summary>
internal sealed class DistressSnapshot
{
    public int Seconds { get; set; }
    public int Govfor { get; set; }
    public int GovforActive { get; set; }
    public int GovforGround { get; set; }
    public int GovforCritical { get; set; }
    public int GovforInfected { get; set; }
    public int GovforNested { get; set; }
    public int Xenos { get; set; }
    public int XenosActive { get; set; }
    public int XenosGround { get; set; }
    public int XenosCritical { get; set; }
    public bool QueenAlive { get; set; }
    public bool QueenActive { get; set; }
    public int Larvae { get; set; }
    public int? BurrowedLarvae { get; set; }
    public int? SurgeLarvae { get; set; }
    public Dictionary<string, int> Counters { get; set; } = new();
    public Dictionary<string, int> GovforRoles { get; } = new();
    public Dictionary<string, int> XenoCastes { get; } = new();
    public Dictionary<string, DistressExperience> Experience { get; } = new();

    // The threat is assigned after the round starts. A first-tick-only reading misses the hive.
    internal bool CollectExperience => Seconds is >= 0 and <= 600;

    internal static string? GovforGroup(string role) => role switch
    {
        "PlatoonCommander" or "ExecutiveOfficer" or "SectionSergeant" or "SquadSergeant" => "command",
        "CMO" or "PlatoonCorpsman" or "MilitaryDoctor" or "Nurse" => "medical",
        _ => null,
    };

    internal void AddExperience(string group, IReadOnlyDictionary<string, TimeSpan>? times, string? tracker)
    {
        if (!Experience.TryGetValue(group, out var aggregate))
            Experience[group] = aggregate = new DistressExperience();

        aggregate.Count++;
        if (times == null)
            return;

        // Missing keys on a loaded profile mean zero minutes. An unloaded profile is missing data.
        aggregate.Tracked++;
        aggregate.OverallMinutes += WholeHourMinutes(times.GetValueOrDefault(PlayTimeTrackingShared.TrackerOverall.Id));
        if (string.IsNullOrEmpty(tracker))
            return;

        aggregate.RoleTracked++;
        aggregate.RoleMinutes += WholeHourMinutes(times.GetValueOrDefault(tracker));
    }

    // Keep fine-grained account timers out of the report even for a single occupied command role.
    private static long WholeHourMinutes(TimeSpan time) => Math.Max(0, time.Ticks / TimeSpan.TicksPerHour) * 60;
}

/// <summary>Totals across the current group, with separate denominators for known jobs and loaded profiles.</summary>
internal sealed class DistressExperience
{
    public int Count { get; set; }
    public int Tracked { get; set; }
    public int RoleTracked { get; set; }
    public long OverallMinutes { get; set; }
    public long RoleMinutes { get; set; }
}
