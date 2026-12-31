using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.HTN;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared._RMC14.Xenonids.Devour;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.JoinXeno;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Actions;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Stunnable;
using Robust.Shared.Map;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedStunSystem _stun = default!;

    private sealed class Xenobiology
    {
        public EntityUid Hive;
        public EntityUid Human;
        public EntityUid Morpher;
        public EntityUid Parasite;
        public EntityUid Wall;
        public EntityUid Hunter;
        public readonly Dictionary<string, EntityUid> Abilities = new();
        public readonly List<EntityUid> Marines = new();
        public bool Used;
        public bool Revived;
        public bool Retry;
        public TimeSpan NextPin;
        public DoAfterId? Nesting;
    }

    private void InitializeXenoTraining()
    {
        InitializeHunt();
        SubscribeLocalEvent<RMCTrainingActorComponent, XenoPlantWeedsActionEvent>(OnPlanted,
            after: [typeof(SharedXenoConstructionSystem)]);
        SubscribeLocalEvent<RMCTrainingAssetComponent, InteractHandEvent>(OnMorpher);
        SubscribeLocalEvent<RMCTrainingAssetComponent, DoAfterAttemptEvent<XenoNestDoAfterEvent>>(OnNesting);
        SubscribeLocalEvent<RMCTrainingAssetComponent, XenoTargetDevouredAttemptEvent>(OnTrainingDevour);
        SubscribeLocalEvent<RMCTrainingAssetComponent, GetInfectedIncubationMultiplierEvent>(OnTrainingHost);
    }

    private EntityUid SpawnTrainingXeno(Lesson lesson, EntityCoordinates coords)
    {
        var hive = lesson.Xeno.Hive = Place(lesson, "CMUOnboardingHive", 0, 0);
        var id = lesson.Track switch
        {
            RMCOnboardingTrack.Drone => "CMUOnboardingPlayerDrone",
            RMCOnboardingTrack.Predalien => "CMUOnboardingPredalien",
            RMCOnboardingTrack.HiveLife or RMCOnboardingTrack.CombatCastes => "CMUOnboardingLarva",
            _ => throw new ArgumentOutOfRangeException(nameof(lesson.Track)),
        };
        var mob = SpawnIsolatedXeno(lesson, id, coords, true);
        _hive.SetHive(mob, hive);
        return mob;
    }

    private EntityUid SpawnIsolatedXeno(Lesson lesson, string id, EntityCoordinates coords, bool actor)
    {
        // Do this before initialization. Removing a ghost role after MapInit would still announce it.
        var mob = EntityManager.CreateEntityUninitialized(id, coords);
        if (actor)
            EnsureComp<RMCTrainingActorComponent>(mob).User = lesson.Player.UserId;
        else
            Mark(lesson, mob);

        RemComp<GhostRoleComponent>(mob);
        RemComp<GhostTakeoverAvailableComponent>(mob);
        RemComp<LarvaQueueableComponent>(mob);
        RemComp<TacticalMapUserComponent>(mob);
        RemComp<TacticalMapTrackedComponent>(mob);
        RemComp<XenoEvolutionComponent>(mob);
        RemComp<XenoDevolveComponent>(mob);
        RemComp<HTNComponent>(mob);
        RemComp<DamageOffWeedsComponent>(mob);
        EntityManager.InitializeAndStartEntity(mob, lesson.Map);
        return mob;
    }

    private void GiveAbility(Lesson lesson, string id)
    {
        if (lesson.Xeno.Abilities.TryGetValue(id, out var ability))
        {
            _actions.SetEnabled(ability, true);
            _actions.ClearCooldown(ability);
            return;
        }

        if (_actions.AddAction(lesson.Mob, id) is not { } added)
            throw new InvalidOperationException($"Failed to grant {id}.");
        lesson.Xeno.Abilities.Add(id, added);
    }

    private static void OnTrainingHost(Entity<RMCTrainingAssetComponent> target,
        ref GetInfectedIncubationMultiplierEvent args)
    {
        // Even an unattended exercise must never progress into a playable larva.
        args.Multiply(0);
    }
}
