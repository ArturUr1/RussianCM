// RuCM / CMU14: Distress Signal field observations. Never persist positions or entity IDs.
using Content.Server._RMC14.Xenonids.JoinXeno;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Entrenching;
using Content.Shared._RMC14.Vehicle;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._RuMC14.DistressTelemetry;

public sealed partial class DistressTelemetrySystem
{
    [Dependency] private SharedTransformSystem _fieldTransform = default!;

    private static readonly EntProtoId FieldWarrior = "CMXenoWarrior";
    private readonly List<DistressFieldSample> _fieldSamples = new();
    private DistressFieldParameters? _fieldParameters;
    private int _fieldInfections;
    private int _fieldBursts;
    private int _fieldBarricadesDestroyed;
    private long _fieldBarricadeDamageCents;

    private void InitializeField()
    {
        SubscribeLocalEvent<VictimInfectedComponent, ComponentInit>(OnFieldInfection);
        SubscribeLocalEvent<BursterComponent, CMULarvaBurstEvent>(OnFieldBurst, after: [typeof(LarvaQueueSystem)]);
        SubscribeLocalEvent<BarricadeComponent, DamageChangedEvent>(OnFieldDamage, before: DamageObservationOrder);
        SubscribeLocalEvent<BarricadeComponent, DestructionEventArgs>(OnFieldDestruction);
    }

    private void ResetField()
    {
        _fieldSamples.Clear();
        _fieldParameters = null;
        _fieldInfections = 0;
        _fieldBursts = 0;
        _fieldBarricadesDestroyed = 0;
        _fieldBarricadeDamageCents = 0;
    }

    private void OnFieldInfection(Entity<VictimInfectedComponent> ent, ref ComponentInit args)
    {
        // XenoParasiteInfectEvent fires on attachment. A completed hold adds VictimInfected
        // before clearing BeingInfected. Spore infections add the same component without a hold.
        if (IsTracking && TryComp<InfectableComponent>(ent.Owner, out var host)
            && host.BeingInfected && IsTelemetryGovfor(ent.Owner))
            _fieldInfections++;
    }

    private void OnFieldBurst(Entity<BursterComponent> ent, ref CMULarvaBurstEvent args)
    {
        // Raised for each larva actually released, after the do-after succeeds.
        if (IsTracking && !args.Burrowed && IsTelemetryGovfor(ent.Comp.BurstFrom)
            && TryComp<XenoComponent>(ent.Owner, out var xeno) && xeno.Role == _snapLarvaRole
            && IsTelemetryXeno(ent.Owner))
            _fieldBursts++;
    }

    private void OnFieldDamage(Entity<BarricadeComponent> ent, ref DamageChangedEvent args)
    {
        if (!IsTracking || !args.DamageIncreased || args.DamageDelta is not { } delta
            || !_snapPlanet.IsOnPlanetLevel(Transform(ent.Owner)))
            return;

        // Applied positive damage from any source, including overkill. Repairs do not erase it.
        foreach (var amount in delta.DamageDict.Values)
        {
            if (amount > 0)
                _fieldBarricadeDamageCents += amount.Value;
        }
    }

    private void OnFieldDestruction(Entity<BarricadeComponent> ent, ref DestructionEventArgs args)
    {
        // Dismantling, upgrading and round cleanup may delete a barricade without destroying it.
        if (IsTracking && !EntityManager.IsQueuedForDeletion(ent.Owner)
            && _snapPlanet.IsOnPlanetLevel(Transform(ent.Owner)))
            _fieldBarricadesDestroyed++;
    }

    internal void SampleField(int seconds)
    {
        _fieldParameters ??= CaptureFieldParameters();
        if (_fieldSamples.Count >= DistressSeries.MaxSamples)
            return;

        var sectors = new DistressSectors();
        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var mob, out var xform))
        {
            if (mob.CurrentState != MobState.Alive || HasComp<BursterComponent>(uid))
                continue;

            var govfor = IsTelemetryGovfor(uid);
            if (!govfor && !IsTelemetryXeno(uid))
                continue;

            // Count a vehicle's occupants at the vehicle, not on its private interior map.
            if (TryComp<VehicleInteriorLinkComponent>(xform.MapUid, out var link) && Exists(link.Vehicle))
                xform = Transform(link.Vehicle);

            if (_snapPlanet.IsOnPlanetLevel(xform))
                sectors.Add(_fieldTransform.GetMapCoordinates(xform), govfor);
        }

        var barricades = 0;
        var structures = EntityQueryEnumerator<BarricadeComponent, TransformComponent>();
        while (structures.MoveNext(out var uid, out _, out var xform))
        {
            if (!EntityManager.IsQueuedForDeletion(uid) && _snapPlanet.IsOnPlanetLevel(xform))
                barricades++;
        }

        _fieldSamples.Add(sectors.Snapshot(seconds, barricades));
    }

    private DistressFieldParameters CaptureFieldParameters()
    {
        double? critical = null;
        double? dead = null;
        if (ProtoMan.TryIndex(FieldWarrior, out var warrior)
            && warrior.TryComp(out MobThresholdsComponent? thresholds, EntityManager.ComponentFactory))
        {
            foreach (var (amount, state) in thresholds.Thresholds)
            {
                if (state == MobState.Critical)
                    critical ??= amount.Double();
                if (state == MobState.Dead)
                    dead ??= amount.Double();
            }
        }

        return new DistressFieldParameters(DistressSectors.Size, critical, dead,
            _config.GetCVar(RMCCVars.RMCLateJoinsPerBurrowedLarvaEarly),
            _config.GetCVar(RMCCVars.RMCLateJoinsPerBurrowedLarva),
            _config.GetCVar(RMCCVars.RMCLateJoinsPerBurrowedLarvaEarlyThresholdMinutes),
            _config.GetCVar(RMCCVars.RMCHijackShipWeight),
            _config.GetCVar(RMCCVars.RMCMinimumHijackBurrowed),
            _config.GetCVar(RMCCVars.CMXenoDamageDealtMultiplier),
            _config.GetCVar(RMCCVars.CMXenoDamageReceivedMultiplier),
            _config.GetCVar(RMCCVars.CMXenoSpeedMultiplier));
    }

    internal DistressField FreezeField() =>
        new(_fieldInfections, _fieldBursts, _fieldBarricadesDestroyed, _fieldBarricadeDamageCents / 100d,
            _fieldSamples.ToArray(), _fieldParameters ??= CaptureFieldParameters());
}

// Each occupied 16x16 cell belongs to exactly one category. Keep disconnected Z-levels separate.
internal sealed class DistressSectors
{
    internal const int Size = 16;
    private const byte Govfor = 1;
    private const byte Xenos = 2;
    private readonly Dictionary<(MapId Map, int X, int Y), byte> _presence = new();

    internal void Add(MapCoordinates position, bool govfor)
    {
        var key = (position.MapId, (int) MathF.Floor(position.X / Size), (int) MathF.Floor(position.Y / Size));
        _presence[key] = (byte) (_presence.GetValueOrDefault(key) | (govfor ? Govfor : Xenos));
    }

    internal DistressFieldSample Snapshot(int seconds, int barricades)
    {
        var govfor = 0;
        var xenos = 0;
        foreach (var sides in _presence.Values)
        {
            if (sides == Govfor)
                govfor++;
            else if (sides == Xenos)
                xenos++;
        }

        return new DistressFieldSample(seconds, govfor, xenos, _presence.Count - govfor - xenos, barricades);
    }
}

internal sealed record DistressField(int Infections, int Bursts, int BarricadesDestroyed, double BarricadeDamage,
    DistressFieldSample[] Samples, DistressFieldParameters Parameters);

internal sealed record DistressFieldSample(int Seconds, int GovforSectors, int XenoSectors, int ContestedSectors,
    int Barricades);

internal sealed record DistressFieldParameters(int SectorSize, double? WarriorCritical, double? WarriorDead,
    float LateJoinsEarly, float LateJoins, float EarlyMinutes, float HijackWeight, int HijackMinimum,
    float XenoDamageDealt, float XenoDamageReceived, float XenoSpeed);
