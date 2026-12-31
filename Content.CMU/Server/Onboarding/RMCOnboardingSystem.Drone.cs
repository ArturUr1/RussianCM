using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared._RMC14.Xenonids.Devour;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Rejuvenate;
using Robust.Shared.Map.Components;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private SharedXenoWeedsSystem _weeds = default!;

    private const string WeedsId = "ActionXenoPlantWeeds";
    private const string RestId = "ActionXenoRest";
    private const string PheromonesId = "ActionXenoPheromones";
    private const string ReleaseId = "ActionXenoRegurgitate";
    private const int DroneInjury = 265;
    private const int DroneHealthGoal = 300;
    private const int DroneHealth = 500;

    private void EnterDroneStep(Lesson lesson)
    {
        var drone = lesson.Xeno;
        drone.Used = false;
        switch (lesson.Stage)
        {
            case Stage.DroneWelcome:
                _plasma.SetPlasma((lesson.Mob, Comp<XenoPlasmaComponent>(lesson.Mob)), 0);
                break;
            case Stage.DronePlasma:
                _plasma.SetPlasma((lesson.Mob, Comp<XenoPlasmaComponent>(lesson.Mob)), 500);
                break;
            case Stage.DroneDamage:
                _damage.TryChangeDamage(lesson.Mob, new DamageSpecifier { DamageDict = { ["Blunt"] = DroneInjury } }, true);
                break;
            case Stage.PlantWeeds:
                GiveAbility(lesson, WeedsId);
                break;
            case Stage.DroneHeal:
                GiveAbility(lesson, RestId);
                _weeds.UpdateQueued(lesson.Mob);
                break;
            case Stage.Recovery:
                GiveAbility(lesson, PheromonesId);
                break;
            case Stage.DroneKill:
                drone.Human = SpawnHost(lesson);
                break;
            case Stage.Tackle:
                ReviveHost(lesson);
                _stun.TryClearStunAndKnockdown(drone.Human);
                break;
            case Stage.Capture:
                _combat.SetInCombatMode(lesson.Mob, false);
                break;
            case Stage.Parasite:
                if (!drone.Morpher.Valid || TerminatingOrDeleted(drone.Morpher))
                    drone.Morpher = Place(lesson, "CMUOnboardingMorpher", RMCTrainingPoint.Supplies);
                break;
            case Stage.Host:
                QueueDel(drone.Morpher);
                break;
            case Stage.NestSite:
                drone.Wall = NestSurface(lesson, 3, -3);
                NestSurface(lesson, 4, -3);
                NestSurface(lesson, 3, -4);
                break;
            case Stage.ReleaseHost:
                GiveAbility(lesson, ReleaseId);
                break;
            case Stage.Nest:
                // The nest needs hive weeds under the wall. Ordinary weeds from the first lesson
                // must not win the anchored-entity lookup, nor enable nesting before the haul.
                foreach (var (x, y) in new[] { (3, -3), (4, -3), (3, -4) })
                {
                    var grid = (lesson.Grid, Comp<MapGridComponent>(lesson.Grid));
                    if (_weeds.GetWeedsOnFloor(grid, Deck(lesson, x, y)) is { } old)
                        QueueDel(old.Owner);
                    var source = Place(lesson, "XenoHiveWeedsSource", x, y);
                    _hive.SetHive(source, drone.Hive);
                }
                break;
        }
    }

    private EntityUid NestSurface(Lesson lesson, int x, int y)
    {
        var tile = Deck(lesson, x, y);
        if (_transform.InRange(Transform(lesson.Mob).Coordinates, tile, 0.85f))
            _transform.SetCoordinates(lesson.Mob, Deck(lesson, 2, -2));
        if (_transform.InRange(Transform(lesson.Xeno.Human).Coordinates, tile, 0.85f))
            _transform.SetCoordinates(lesson.Xeno.Human, Deck(lesson, 2, -3));

        var wall = Place(lesson, "WallXenoResin", x, y);
        _hive.SetHive(wall, lesson.Xeno.Hive);
        return wall;
    }

    private EntityUid SpawnHost(Lesson lesson)
    {
        var host = Place(lesson, "CMMobHuman", RMCTrainingPoint.Target);
        PrepareDummy(host, "rmc-onboarding-host");
        return host;
    }

    private void ReviveHost(Lesson lesson)
    {
        var drone = lesson.Xeno;
        if (drone.Revived && !Defeated(drone.Human))
            return;

        if (!TerminatingOrDeleted(drone.Human))
            RaiseLocalEvent(drone.Human, new RejuvenateEvent());
        if (Defeated(drone.Human))
        {
            QueueDel(drone.Human);
            drone.Human = SpawnHost(lesson);
        }

        drone.Revived = true;
    }

    private void UpdateDrone(Lesson lesson)
    {
        var drone = lesson.Xeno;
        var now = _timing.CurTime;
        if (lesson.Stage == Stage.DroneRevive && !drone.Revived && now - lesson.StepStarted >= TimeSpan.FromSeconds(8))
            ReviveHost(lesson);

        if (lesson.Stage is Stage.PlantWeeds or Stage.DroneHeal or Stage.Recovery or Stage.RecoverHealth &&
            Comp<XenoPlasmaComponent>(lesson.Mob).Plasma < 100)
            _plasma.RegenPlasma(lesson.Mob, 300);

        if (lesson.Stage == Stage.Infect && !HasComp<VictimInfectedComponent>(drone.Human) &&
            !Comp<InfectableComponent>(drone.Human).BeingInfected && Defeated(drone.Parasite))
        {
            drone.Retry = true;
            ChangeStep(lesson, Stage.Parasite);
            return;
        }

        // Keep the volunteer down, including after release. Refresh sparingly to avoid interrupting do-afters.
        if (lesson.Stage is >= Stage.Capture and <= Stage.Nest && now >= drone.NextPin &&
            !HasComp<DevouredComponent>(drone.Human) && !HasComp<XenoNestedComponent>(drone.Human))
        {
            _stun.TryParalyze(drone.Human, TimeSpan.FromSeconds(60), true);
            drone.NextPin = now + TimeSpan.FromSeconds(30);
        }
    }

    private void OnPlanted(Entity<RMCTrainingActorComponent> actor, ref XenoPlantWeedsActionEvent args)
    {
        if (args.Handled && _sessions.TryGetValue(actor.Comp.User, out var lesson) &&
            lesson.Mob == actor.Owner && lesson.Stage == Stage.PlantWeeds)
            lesson.Xeno.Used = true;
    }

    private void OnMorpher(Entity<RMCTrainingAssetComponent> target, ref InteractHandEvent args)
    {
        if (args.Handled || !_sessions.TryGetValue(target.Comp.User, out var lesson) ||
            lesson.Stage != Stage.Parasite || target.Owner != lesson.Xeno.Morpher || lesson.Mob != args.User)
            return;

        args.Handled = true;
        var drone = lesson.Xeno;
        if (drone.Parasite.Valid && !Defeated(drone.Parasite))
            return;

        // Like the normal dispenser, release the parasite onto the ground for the player to pick up.
        drone.Parasite = SpawnIsolatedXeno(lesson, "CMUOnboardingParasite", Transform(target).Coordinates, false);
        _hive.SetHive(drone.Parasite, drone.Hive);
        drone.Retry = false;
    }

    private void OnTrainingDevour(Entity<RMCTrainingAssetComponent> target, ref XenoTargetDevouredAttemptEvent args)
    {
        if (_sessions.TryGetValue(target.Comp.User, out var lesson) &&
            (target.Owner != lesson.Xeno.Human || lesson.Stage is not (Stage.Haul or Stage.ReleaseHost or Stage.NestWall or Stage.Nest)))
            args.Cancelled = true;
    }

    private void OnNesting(Entity<RMCTrainingAssetComponent> surface, ref DoAfterAttemptEvent<XenoNestDoAfterEvent> args)
    {
        if (_sessions.TryGetValue(surface.Comp.User, out var lesson) && lesson.Stage == Stage.Nest &&
            args.DoAfter.Args.User == lesson.Mob && args.DoAfter.Args.Target == lesson.Xeno.Human)
            lesson.Xeno.Nesting = args.DoAfter.Id;
    }

    private bool CheckDrone(Lesson lesson)
    {
        var drone = lesson.Xeno;
        return lesson.Stage switch
        {
            Stage.PlantWeeds or Stage.Tackle => drone.Used,
            // A regeneration tick may happen just as the weeds spawn. Leave time to find Rest.
            Stage.DroneHeal => _damage.GetTotalDamage(lesson.Mob) < DroneInjury && ExplanationElapsed(lesson, 3),
            Stage.Recovery => CompOrNull<XenoActivePheromonesComponent>(lesson.Mob)?.Pheromones == XenoPheromones.Recovery,
            Stage.RecoverHealth => DroneHealth - _damage.GetTotalDamage(lesson.Mob) >= DroneHealthGoal &&
                                   ExplanationElapsed(lesson, 2),
            Stage.DroneKill => Defeated(drone.Human),
            Stage.Parasite => drone.Parasite.Valid && !Defeated(drone.Parasite),
            Stage.Infect => HasComp<VictimInfectedComponent>(drone.Human),
            Stage.PullHost => _pulling.GetPulling(lesson.Mob) == drone.Human,
            Stage.Haul => HasComp<DevouredComponent>(drone.Human),
            Stage.Nest => HasComp<VictimInfectedComponent>(drone.Human) && HasComp<XenoNestedComponent>(drone.Human),
            _ => false,
        };
    }

    private Guidance DroneGuidance(Lesson lesson)
    {
        var drone = lesson.Xeno;
        var user = lesson.Mob;
        if (lesson.Stage is >= Stage.DroneKill and <= Stage.Nest && HasComp<XenoRestingComponent>(user))
            return new(Detail: "rmc-onboarding-drone-stand", Focus: Focus.Action, Element: RestId);

        // Another click cancels the eight-second action. Remove the wall marker until it ends.
        if (lesson.Stage == Stage.Nest && _doAfter.IsRunning(drone.Nesting))
            return new(Detail: "rmc-onboarding-drone-nesting");

        var combat = _combat.IsInCombatMode(user);
        var pulling = _pulling.GetPulling(user) == drone.Human;
        return lesson.Stage switch
        {
            Stage.DroneHealth or Stage.DroneDamage => new(Focus: Focus.Alert, Element: "XenoHealth"),
            Stage.DronePlasma => new(Focus: Focus.Alert, Element: "XenoPlasma"),
            Stage.PlantWeeds => new(Focus: Focus.Action, Element: WeedsId),
            Stage.DroneHeal or Stage.RecoverHealth => new(
                Detail: _weeds.IsOnFriendlyWeeds(user) ? null : "rmc-onboarding-drone-on-weeds",
                Focus: Focus.Action, Element: RestId,
                Status: Loc.GetString("rmc-onboarding-drone-remaining",
                    ("health", (DroneHealth - _damage.GetTotalDamage(user)).Int()))),
            Stage.Recovery => new(Detail: HasComp<XenoActivePheromonesComponent>(user) ? "rmc-onboarding-drone-wrong-pheromone" : null,
                Focus: Focus.Action, Element: PheromonesId),
            Stage.DroneKill or Stage.Tackle when !combat => new(drone.Human, "rmc-onboarding-enable-combat", Focus.Combat),
            Stage.DroneKill or Stage.DroneRevive or Stage.Tackle or Stage.Capture or Stage.Host => new(drone.Human),
            Stage.Parasite or Stage.Infect or Stage.Nest when combat => new(Detail: "rmc-onboarding-disable-combat", Focus: Focus.Combat),
            Stage.Parasite => new(drone.Morpher, drone.Retry ? "rmc-onboarding-drone-replace" : null, Focus.ActiveHand),
            Stage.Infect when Comp<InfectableComponent>(drone.Human).BeingInfected =>
                new(drone.Human, "rmc-onboarding-drone-attached"),
            Stage.Infect when _hands.IsHolding(user, drone.Parasite) => new(drone.Human, Focus: Focus.ActiveHand),
            Stage.Infect => new(drone.Parasite, "rmc-onboarding-drone-pickup"),
            Stage.NestSite or Stage.NestWall => new(drone.Wall),
            Stage.PullHost => new(drone.Human),
            Stage.Haul when !pulling => new(drone.Human, "rmc-onboarding-drone-pull-again"),
            Stage.Haul => new(user, Focus: Focus.Pull),
            Stage.ReleaseHost or Stage.Nest when HasComp<DevouredComponent>(drone.Human) =>
                new(drone.Wall, "rmc-onboarding-drone-release", Focus.Action, ReleaseId),
            Stage.Nest when !pulling => new(drone.Human, "rmc-onboarding-drone-pull-again"),
            Stage.Nest => new(drone.Wall, Focus: Focus.Pull),
            _ => new(Focus: Focus.Objective),
        };
    }
}
