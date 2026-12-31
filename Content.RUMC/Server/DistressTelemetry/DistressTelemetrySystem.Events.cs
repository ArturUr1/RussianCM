using Content.Server.CMU14.Dropship;
using Content.Server.CMU14.Fob;
using Content.Server.CMU14.Medical.Anatomy.BodyParts;
using Content.Server.CMU14.Threats.Rules;
using Content.Server.Destructible;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Evacuation;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.CMU14.Fob;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.Weapons.Hitscan.Systems;
using Robust.Shared.Player;

namespace Content.Server._RuMC14.DistressTelemetry;

// CMU14: RuCM Distress Signal telemetry.
public sealed partial class DistressTelemetrySystem
{
    [Dependency] private HitscanBasicDamageSystem _hitscan = default!;
    [Dependency] private SharedDropshipSystem _evtDropships = default!;

    // Robust requires the same order for all of a system's subscriptions to DamageChangedEvent.
    private static readonly Type[] DamageObservationOrder =
        [typeof(BodyPartHealthSystem), typeof(MobThresholdSystem), typeof(DestructibleSystem)];

    private bool _evtLanded;
    private bool _evtHijackStarted;
    private EntityUid? _evtFallenQueen;

    private void InitializeEvents()
    {
        SubscribeLocalEvent<DropshipLandedOnPlanetEvent>(OnPlanetLanding);
        // A single lethal hit can synchronously close the round in a damage handler.
        // Observe the applied delta before either the limb or threshold path can kill the target.
        SubscribeLocalEvent<NpcFactionMemberComponent, DamageChangedEvent>(OnMobDamage, before: DamageObservationOrder);
        // BeginTrial attaches this component to the network before its first notification.
        SubscribeLocalEvent<CMUFobTrialComponent, CMUFobReserveChangedEvent>(OnFobReserve);
        SubscribeLocalEvent<XenoHiveQueenChangedEvent>(OnQueenChanged);
        SubscribeLocalEvent<DropshipHijackStartEvent>(OnHijackStarted, before: [typeof(CMUHijackExtrasSystem)]);
        SubscribeLocalEvent<DropshipHijackLandedEvent>(OnHijackLanded);
        SubscribeLocalEvent<ShipSelfDestructEvent>(OnShipSelfDestruct);

        // These rules can synchronously close the round and flush the last record.
        SubscribeLocalEvent<DropshipHijackDeclinedEvent>(OnHijackDeclined, before: [typeof(CMUHijackExtrasSystem)]);
        SubscribeLocalEvent<EvacuationLaunchedEvent>(OnEvacuationLaunched,
            before: [typeof(KillAllGovforRuleSystem), typeof(KillAllXenoRuleSystem)]);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged,
            before: [typeof(KillAllGovforRuleSystem), typeof(KillAllXenoRuleSystem)]);
    }

    private void ResetEvents()
    {
        _evtLanded = false;
        _evtHijackStarted = false;
        _evtFallenQueen = null;
    }

    private void OnPlanetLanding(ref DropshipLandedOnPlanetEvent ev)
    {
        if (_evtLanded || !IsTracking || ev.Dropship.Comp.IsHumanHijack)
            return;

        // FTL completion also fires for empty flights. Check all decks for a conscious GOVFOR player.
        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent>();
        while (players.MoveNext(out var uid, out _, out var mob))
        {
            if (mob.CurrentState != MobState.Alive || !IsTelemetryGovfor(uid)
                || !_evtDropships.TryGetGridDropship(uid, out var ship) || ship.Owner != ev.Dropship.Owner)
                continue;

            _evtLanded = true;
            Mark("first_landing");
            break;
        }
    }

    internal readonly record struct CombatHit(EntityUid Attacker, EntityUid? Tool, bool TargetGovfor, bool SourceGovfor);

    internal CombatHit? ResolveCombatHit(EntityUid victim, in DamageChangedEvent ev)
    {
        if (!ev.DamageIncreased || ev.Origin is not { } origin || ev.DamageDelta == null
            || !TryComp<MobStateComponent>(victim, out var mob)
            || mob.CurrentState is not (MobState.Alive or MobState.Critical))
            return null;

        var targetGovfor = IsTelemetryGovfor(victim);
        if (!targetGovfor && !IsTelemetryXeno(victim))
            return null;

        // For hitscan, the gun is the origin and the transient beam may be the tool.
        var shooter = _hitscan.CMUImpactShooter(victim, origin);
        var attacker = shooter ?? origin;
        if (attacker == victim)
            return null;

        var sourceGovfor = IsTelemetryGovfor(attacker);
        if (!sourceGovfor && (!targetGovfor || !IsTelemetryXeno(attacker)))
            return null;

        return new CombatHit(attacker, shooter != null ? origin : ev.Tool, targetGovfor, sourceGovfor);
    }

    private void OnMobDamage(Entity<NpcFactionMemberComponent> target, ref DamageChangedEvent ev)
    {
        var victim = target.Owner;
        if (!IsTracking || ev.DamageDelta == null || ResolveCombatHit(victim, ev) is not { } hit)
            return;

        long cents = 0;
        foreach (var change in ev.DamageDelta.DamageDict.Values)
        {
            if (change <= 0)
                continue;

            cents += change.Value;
            Count(hit.TargetGovfor
                ? (hit.SourceGovfor ? "friendly_damage_cents" : "xeno_damage_cents")
                : "govfor_damage_cents", change.Value);
        }

        if (hit.TargetGovfor == hit.SourceGovfor || cents == 0)
            return;

        Mark("first_contact");
        var caste = Comp<XenoComponent>(hit.TargetGovfor ? hit.Attacker : victim).Role.Id;
        _combat.Hit(victim, _timing.CurTime, hit.TargetGovfor, caste, cents,
            hit.SourceGovfor ? CombatWeapon(hit.Tool) : null);
    }

    private void OnFobReserve(Entity<CMUFobTrialComponent> network, ref CMUFobReserveChangedEvent ev)
    {
        if (!IsTracking || !TryComp<CMUFobNetworkComponent>(network, out var bank) || bank.Faction != "govfor")
            return;

        // Losing reserve power does not establish that the FOB has fallen.
        if (ev.State == CMUFobReserveState.Active)
            Mark("fob_power_active");
        else if (ev.State == CMUFobReserveState.Empty)
            Mark("fob_power_empty");
    }

    private void OnMobStateChanged(MobStateChangedEvent ev)
    {
        if (!IsTracking || (ev.OldMobState != MobState.Dead && ev.NewMobState != MobState.Dead))
            return;

        var govfor = IsTelemetryGovfor(ev.Target);
        if (!govfor && !IsTelemetryXeno(ev.Target))
            return;

        if (CasualtyCounter(ev.OldMobState, ev.NewMobState, govfor) is not { } counter)
            return;

        if (ev.NewMobState == MobState.Dead)
            _combat.Death(ev.Target, _timing.CurTime, govfor);
        else
            _combat.GovforRevived(ev.Target);

        Count(counter);
        if (govfor || ev.NewMobState != MobState.Dead || !HasComp<XenoEvolutionGranterComponent>(ev.Target))
            return;

        _evtFallenQueen = ev.Target;
        Mark("queen_death");
        Count("queen_deaths");
    }

    // A defibrillator can bring a marine back into critical before they regain consciousness.
    internal static string? CasualtyCounter(MobState previous, MobState current, bool govfor)
        => (previous, current) switch
        {
            (MobState.Alive or MobState.Critical, MobState.Dead) => govfor ? "govfor_deaths" : "xeno_deaths",
            (MobState.Dead, MobState.Alive or MobState.Critical) when govfor => "govfor_revives",
            _ => null,
        };

    private void OnQueenChanged(XenoHiveQueenChangedEvent ev)
    {
        if (!IsTracking || _evtFallenQueen is not { } fallen || ev.NewQueen is not { } queen
            || !IsTelemetryXeno(queen))
            return;

        // The hive also restores its leader pointer when the same body is revived.
        Mark(queen == fallen ? "queen_revived" : "queen_replaced");
        _evtFallenQueen = null;
    }

    private void OnHijackStarted(ref DropshipHijackStartEvent ev)
    {
        if (!IsTracking || ev.HijackerType is not (DropshipHijackerType.Xeno or DropshipHijackerType.Pathogen))
            return;

        _evtHijackStarted = true;
        Mark("hijack_start");
    }

    private void OnHijackLanded(ref DropshipHijackLandedEvent ev)
    {
        if (IsTracking && _evtHijackStarted && !ev.IsHumanHijack)
            Mark("hijack_landed");
    }

    private void OnHijackDeclined(ref DropshipHijackDeclinedEvent ev)
    {
        if (IsTracking && !ev.Handled)
            Mark("hijack_declined");
    }

    private void OnEvacuationLaunched(ref EvacuationLaunchedEvent ev)
    {
        if (IsTracking)
            Mark("evacuation_launched");
    }

    private void OnShipSelfDestruct(ref ShipSelfDestructEvent ev)
    {
        if (IsTracking)
            Mark("ship_self_destruct");
    }
}
