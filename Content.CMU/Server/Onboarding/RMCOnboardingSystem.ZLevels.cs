using System.Numerics;
using Content.Server.CMU14.ZLevels.Core;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.CMU14.ZLevels;
using Content.Shared.CMU14.ZLevels.Core;
using Content.Shared.CMU14.ZLevels.Core.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Utility;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private CMUZLevelsSystem _zLevels = default!;

    // Both maps and the network belong to one student, including during partial loading.
    private sealed class TrainingTower
    {
        public MapId Upper = MapId.Nullspace;
        public EntityUid Network;
        public EntityUid Stairs;
        public EntityUid Landing;
        public EntityUid Ladder;
        public EntityUid Line;
        public bool ClimbedStairs;
        public bool Descended;
    }

    private void InitializeTower()
    {
        SubscribeLocalEvent<RMCTrainingActorComponent, MapUidChangedEvent>(OnTowerCrossing);
        SubscribeLocalEvent<RMCTrainingActorComponent, BeforeDamageChangedEvent>(OnTowerDamage);
        SubscribeLocalEvent<RMCTrainingAssetComponent, CMUZLevelLadderDoAfterEvent>(OnTowerDescent,
            after: [typeof(CMUZLevelLadderSystem)]);
    }

    private bool CourseEnabled(RMCOnboardingTrack track) =>
        track != RMCOnboardingTrack.ZLevels || _config.GetCVar(CMUZLevelsCVars.Enabled);

    private bool IsInTrainingRoom(Lesson lesson)
    {
        var current = Transform(lesson.Mob).MapID;
        if (lesson.Tower is not { } tower)
            return current == lesson.Map;

        return (current == lesson.Map || current == tower.Upper) &&
               CourseEnabled(lesson.Track) && _map.MapExists(tower.Upper) && !TerminatingOrDeleted(tower.Network) &&
               TryComp(Transform(lesson.Mob).MapUid, out CMUZLevelMapComponent? level) && level.NetworkUid == tower.Network;
    }

    private void LinkUpperDeck(Lesson lesson, string name)
    {
        var tower = lesson.Tower = new TrainingTower();
        var upper = LoadDeck(new ResPath("/Maps/CMU14/Onboarding/ZLevelsUpper.yml"),
            Loc.GetString("rmc-onboarding-z-upper", ("name", name)), out tower.Upper);
        var network = _zLevels.CreateZNetwork();
        tower.Network = network.Owner;
        if (Transform(lesson.Grid).MapUid is not { } ground || Transform(upper).MapUid is not { } gallery ||
            !_zLevels.TryAddMapsIntoZNetwork(network, new() { [ground] = 0, [gallery] = 1 }))
            throw new InvalidOperationException("Failed to link the A.R.E.S. observation gallery.");

        var lowerDeck = Transform(lesson.Grid).ChildEnumerator;
        while (lowerDeck.MoveNext(out var child))
        {
            if (Prototype(child)?.ID == "CMUMultiZStairsRamptop")
            {
                tower.Stairs = child;
                break;
            }
        }

        var upperDeck = Transform(upper).ChildEnumerator;
        while (upperDeck.MoveNext(out var child))
        {
            if (TryComp(child, out CMUZLevelLadderComponent? ladder) && ladder.CanMoveDown)
                tower.Ladder = child;
            if (!TryComp(child, out RMCTrainingPointComponent? point))
                continue;

            if (point.Kind == RMCTrainingPoint.Practice)
                tower.Landing = child;
            if (point.Kind == RMCTrainingPoint.Weapons)
                tower.Line = child;
        }

        if (!tower.Stairs.Valid || !tower.Landing.Valid || !tower.Ladder.Valid || !tower.Line.Valid)
            throw new InvalidOperationException("Missing stairs, landing, ladder or firing line on the A.R.E.S. decks.");

        Mark(lesson, tower.Ladder);
    }

    private void DeleteTower(TrainingTower tower)
    {
        if (tower.Upper != MapId.Nullspace && _map.MapExists(tower.Upper))
            _map.QueueDeleteMap(tower.Upper);
        if (tower.Network.Valid && !TerminatingOrDeleted(tower.Network))
            QueueDel(tower.Network);
    }

    private void OnTowerDamage(Entity<RMCTrainingActorComponent> trainee, ref BeforeDamageChangedEvent args)
    {
        // Falling must leave the student able to retry the route.
        if (_sessions.TryGetValue(trainee.Comp.User, out var lesson) && lesson.Tower != null &&
            args.Damage.AnyPositive())
            args.Cancelled = true;
    }

    private void OnTowerCrossing(Entity<RMCTrainingActorComponent> trainee, ref MapUidChangedEvent args)
    {
        if (!_sessions.TryGetValue(trainee.Comp.User, out var lesson) || lesson.Tower is not { } tower ||
            lesson.Stage != Stage.ZStairs || lesson.Mob != trainee.Owner)
            return;

        // A ladder also reaches this map. Check where the crossing occurred, not where the student ends up.
        tower.ClimbedStairs = args.OldMapId == lesson.Map && args.NewMapId == tower.Upper &&
            Vector2.DistanceSquared(_transform.GetWorldPosition(trainee.Owner),
                _transform.GetWorldPosition(tower.Stairs)) <= 2.25f * 2.25f;
    }

    private void OnTowerDescent(Entity<RMCTrainingAssetComponent> ladder, ref CMUZLevelLadderDoAfterEvent args)
    {
        // A cancelled climb, a fall or walking back down the stairs is not a ladder descent.
        if (!args.Cancelled && args.Handled && args.Offset == -1 &&
            _sessions.TryGetValue(ladder.Comp.User, out var lesson) && lesson.Tower is { } tower &&
            lesson.Stage == Stage.ZDescend && tower.Ladder == ladder.Owner && args.User == lesson.Mob &&
            Transform(args.User).MapID == lesson.Map)
            tower.Descended = true;
    }

    private void EnterTower(Lesson lesson)
    {
        var gear = lesson.Gear;
        switch (lesson.Stage)
        {
            case Stage.ZBrief:
                DressMarine(lesson, lesson.Mob);
                break;
            case Stage.ZWield:
                IssueTowerRifle(lesson);
                break;
            case Stage.ZFire:
                gear.Target = Place(lesson, "CMUOnboardingDrone", RMCTrainingPoint.Practice);
                break;
            case Stage.ZSafe:
                QueueDel(gear.Target);
                break;
            case Stage.ZPeek:
                QueueDel(gear.Rifle);
                break;
        }
    }

    private void IssueTowerRifle(Lesson lesson)
    {
        var gear = lesson.Gear;
        if (gear.Rifle.Valid && !TerminatingOrDeleted(gear.Rifle))
            QueueDel(gear.Rifle);

        foreach (var old in gear.Magazines)
        {
            if (!TerminatingOrDeleted(old))
                QueueDel(old);
        }

        gear.Magazines.Clear();
        var spot = Transform(lesson.Tower!.Line).Coordinates;
        gear.Rifle = SpawnAtPosition(RifleId, spot);
        Mark(lesson, gear.Rifle);
        var magazine = SpawnAtPosition(MagazineId, spot);
        gear.Magazines.Add(magazine);
        if (!_itemSlots.TryInsert(gear.Rifle, SharedGunSystem.MagazineSlot, magazine, null))
            throw new InvalidOperationException("Could not load the training rifle.");

        _hands.TryPickupAnyHand(lesson.Mob, gear.Rifle);
    }

    private void UpdateTower(Lesson lesson)
    {
        // The student may miss the entire magazine or drop the rifle into the shaft.
        if (lesson.Stage is not (Stage.ZWield or Stage.ZFire) || lesson.Gear.Shot ||
            Transform(lesson.Mob).MapID != lesson.Tower!.Upper)
            return;

        var rifle = lesson.Gear.Rifle;
        if (TerminatingOrDeleted(rifle) || Transform(rifle).MapID != lesson.Tower.Upper || !Loaded(lesson.Gear))
            IssueTowerRifle(lesson);
    }

    private bool LookingThroughLadder(Lesson lesson) =>
        TryComp(lesson.Mob, out CMUZLevelLadderWatchingComponent? watch) &&
        watch.Ladder == lesson.Tower!.Ladder && watch.LookOffset == -1 && watch.PeekTarget != null;

    private bool OnTowerLine(Lesson lesson) => Near(lesson, lesson.Tower!.Line, 0.8f);

    private bool CheckTower(Lesson lesson)
    {
        var tower = lesson.Tower!;
        var mob = lesson.Mob;
        var upstairs = Transform(mob).MapID == tower.Upper;
        if (lesson.Stage is Stage.ZOpening or Stage.ZGlance or Stage.ZFocus or Stage.ZLower)
        {
            if (upstairs || !Near(lesson, lesson.Points[RMCTrainingPoint.Practice], 0.9f) ||
                !TryComp(mob, out CMUZLevelViewerComponent? viewer))
                return false;

            return lesson.Stage switch
            {
                Stage.ZOpening => true,
                Stage.ZGlance => viewer.FaintUp && !viewer.LookUp,
                Stage.ZFocus => viewer.LookUp,
                Stage.ZLower => !viewer.LookUp && !viewer.FaintUp,
                _ => false,
            };
        }

        return lesson.Stage switch
        {
            // The map changes while the student is still on the ramp. Wait for solid
            // floor before directing them sideways across the gallery.
            Stage.ZStairs => upstairs && tower.ClimbedStairs &&
                             _transform.GetWorldPosition(mob).Y >= _transform.GetWorldPosition(tower.Landing).Y - 0.4f,
            Stage.ZEdge => OnTowerLine(lesson) && TryComp(mob, out InputMoverComponent? mover) &&
                           !mover.Sprinting && mover.HasDirectionalMovement,
            Stage.ZWield => OnTowerLine(lesson) && Wielded(lesson) && _combat.IsInCombatMode(mob),
            Stage.ZFire => lesson.Gear.Shot,
            Stage.ZSafe => !_combat.IsInCombatMode(mob),
            Stage.ZPeek => upstairs && LookingThroughLadder(lesson),
            Stage.ZReturn => upstairs && !LookingThroughLadder(lesson),
            Stage.ZDescend => !upstairs && tower.Descended,
            _ => false,
        };
    }

    private Guidance TowerGuidance(Lesson lesson)
    {
        var tower = lesson.Tower!;
        var mob = lesson.Mob;
        var upstairs = Transform(mob).MapID == tower.Upper;
        var opening = lesson.Points[RMCTrainingPoint.Practice];
        if (lesson.Stage is Stage.ZBrief or Stage.ZFinish)
            return new(Focus: Focus.Objective);

        if (lesson.Stage is Stage.ZOpening or Stage.ZGlance or Stage.ZFocus or Stage.ZLower or Stage.ZStairs)
        {
            if (upstairs)
                return tower.ClimbedStairs
                    ? new(tower.Landing, "rmc-onboarding-z-landing")
                    : new(tower.Ladder, "rmc-onboarding-z-go-down");
            if (lesson.Stage == Stage.ZStairs)
                return new(tower.Stairs);
            if (lesson.Stage == Stage.ZOpening || !Near(lesson, opening, 0.9f))
                return new(opening, lesson.Stage == Stage.ZOpening ? null : "rmc-onboarding-z-center");

            var viewer = Comp<CMUZLevelViewerComponent>(mob);
            if (lesson.Stage == Stage.ZGlance || lesson.Stage == Stage.ZLower && !viewer.LookUp)
                return new(Focus: Focus.Action, Element: "CMUActionToggleLookUp");

            return new(Focus: Focus.Objective);
        }

        if (lesson.Stage == Stage.ZSafe)
            return new(Focus: Focus.Combat);
        if (!upstairs)
            return new(tower.Stairs, "rmc-onboarding-z-go-up");

        switch (lesson.Stage)
        {
            case Stage.ZEdge:
                return new(tower.Line, OnTowerLine(lesson) ? "rmc-onboarding-z-walk" : null);
            case Stage.ZWield:
            case Stage.ZFire:
                if (!OnTowerLine(lesson))
                    return new(tower.Line, "rmc-onboarding-z-line", Focus.Objective);
                var rifle = lesson.Gear.Rifle;
                if (!_hands.IsHolding(mob, rifle))
                    return new(rifle, "rmc-onboarding-take-rifle", Focus.Item);
                if (_hands.GetActiveItem(mob) != rifle)
                    return new(rifle, "rmc-onboarding-tactics-select", Focus.Item);
                if (!Wielded(lesson))
                    return new(rifle, "rmc-onboarding-z-two-hands", Focus.Item);
                if (!_combat.IsInCombatMode(mob))
                    return new(rifle, "rmc-onboarding-enable-combat", Focus.Combat);
                return new(lesson.Gear.Target);
            case Stage.ZPeek:
                if (_combat.IsInCombatMode(mob))
                    return new(tower.Ladder, "rmc-onboarding-z-pacify", Focus.Combat);
                return new(tower.Ladder, Focus: Focus.Objective, Element: "cmu-zlevel-ladder-look-down");
            case Stage.ZReturn:
                return new(Focus: Focus.Objective);
            case Stage.ZDescend:
                return new(tower.Ladder, Focus: Focus.Objective, Element: "cmu-zlevel-ladder-climb-down");
            default:
                return default;
        }
    }
}
