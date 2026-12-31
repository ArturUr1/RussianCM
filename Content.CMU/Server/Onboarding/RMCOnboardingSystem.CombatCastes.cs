using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Crest;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.Actions.Events;
using Content.Shared.Damage;
using Content.Shared.Projectiles;
using Robust.Shared.Map.Components;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    private void EnterCombatCastes(Lesson lesson)
    {
        var sortie = lesson.Sortie;
        switch (lesson.Stage)
        {
            case Stage.CastePick:
                OfferEvolution(lesson, CasteDrills.Keys);
                break;
            case Stage.CasteLurk:
                Mature(lesson, sortie.Caste!.Form);
                sortie.Assembly = Spot(lesson, 0, 2);
                if (sortie.Caste.Open.Goal != DrillGoal.Weeds)
                    sortie.Target = SpawnMarineTarget(lesson, 0, -1);
                break;
            case Stage.CasteFirst:
            case Stage.CasteSecond:
                var exercise = sortie.Exercise(lesson.Stage)!;
                sortie.Hit = false;
                sortie.Performed = false;
                if (exercise.Goal == DrillGoal.Wall)
                    sortie.Target = Spot(lesson, -1, 2);
                if (exercise.Goal == DrillGoal.Spit && sortie.CurrentAction.Valid)
                    _actions.SetEnabled(sortie.CurrentAction, false);

                GiveAbility(lesson, exercise.Ability);
                sortie.CurrentAction = lesson.Xeno.Abilities[exercise.Ability];
                Mark(lesson, sortie.CurrentAction);
                break;
            case Stage.CasteBreak:
                sortie.Refuge = WeedBed(lesson, 0, 5);
                _damage.TryChangeDamage(lesson.Mob, new DamageSpecifier { DamageDict = { ["Blunt"] = 25 } }, true);
                break;
            case Stage.CasteRecover:
                GiveAbility(lesson, RestId);
                _weeds.UpdateQueued(lesson.Mob);
                break;
        }
    }

    private void OnFoundationAttempt(Entity<RMCTrainingAssetComponent> action, ref ActionAttemptEvent args)
    {
        if (!_sessions.TryGetValue(action.Comp.User, out var lesson) || args.User != lesson.Mob ||
            lesson.Track != RMCOnboardingTrack.CombatCastes || lesson.Sortie.Caste?.Open.Goal != DrillGoal.Weeds ||
            !lesson.Xeno.Abilities.TryGetValue(WeedsId, out var plant) || plant != action.Owner)
            return;

        if (lesson.Stage == Stage.CasteFirst && Near(lesson, lesson.Sortie.Assembly, 0.62f))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString(lesson.Stage == Stage.CasteFirst
            ? "rmc-onboarding-castes-foundation"
            : "rmc-onboarding-castes-one-node");
    }

    private void OnWallAttempt(Entity<RMCTrainingActorComponent> trainee, ref XenoSecreteStructureAttemptEvent args)
    {
        if (!_sessions.TryGetValue(trainee.Comp.User, out var lesson) || lesson.Mob != trainee.Owner ||
            lesson.Track != RMCOnboardingTrack.CombatCastes)
            return;

        var grid = Comp<MapGridComponent>(lesson.Grid);
        if (lesson.Sortie.Exercise(lesson.Stage)?.Goal == DrillGoal.Wall &&
            _map.CoordinatesToTile(lesson.Grid, grid, args.Target) ==
            _map.CoordinatesToTile(lesson.Grid, grid, Deck(lesson, -1, 2)))
            return;

        args.Cancelled = true;
        _popup.PopupEntity(Loc.GetString("rmc-onboarding-castes-wall-position"), trainee, trainee);
    }

    private void OnManeuver(Entity<RMCTrainingAssetComponent> action, ref ActionPerformedEvent args)
    {
        if (!_sessions.TryGetValue(action.Comp.User, out var lesson) || lesson.Mob != args.Performer ||
            action.Owner != lesson.Sortie.CurrentAction || lesson.Sortie.Exercise(lesson.Stage) is not { } exercise)
            return;

        if (exercise.Goal == DrillGoal.Sweep && !Near(lesson, lesson.Sortie.Target, 1.65f))
            return;

        lesson.Sortie.Performed = true;
    }

    private void OnPracticeLeap(Entity<RMCTrainingActorComponent> trainee, ref XenoLeapHitEvent args)
    {
        if (_sessions.TryGetValue(trainee.Comp.User, out var lesson) && lesson.Mob == trainee.Owner &&
            lesson.Sortie.Exercise(lesson.Stage)?.Goal == DrillGoal.Leap && lesson.Sortie.Target == args.Hit)
            lesson.Sortie.Hit = true;
    }

    private void OnPracticeProjectile(Entity<RMCTrainingAssetComponent> target, ref ProjectileHitTargetEvent args)
    {
        if (!_sessions.TryGetValue(target.Comp.User, out var lesson) || lesson.Mob != args.Shooter)
            return;

        if (lesson.Sortie.Exercise(lesson.Stage)?.Goal == DrillGoal.Spit && lesson.Sortie.Target == target.Owner)
            lesson.Sortie.Hit = true;
    }

    private bool CheckCombatCastes(Lesson lesson)
    {
        var sortie = lesson.Sortie;
        switch (lesson.Stage)
        {
            case Stage.CastePick:
                return sortie.Caste != null;
            case Stage.CasteLurk:
                return Near(lesson, sortie.Assembly, 0.62f);
            case Stage.CasteFirst:
            case Stage.CasteSecond:
                return sortie.Exercise(lesson.Stage)!.Goal switch
                {
                    DrillGoal.Leap or DrillGoal.Spit => sortie.Hit && sortie.Performed,
                    DrillGoal.Weeds => sortie.Performed && _weeds.IsOnFriendlyWeeds(lesson.Mob),
                    DrillGoal.Wall => AnchoredAt(lesson, -1, 2, "WallXenoResinThick").Valid,
                    _ => sortie.Performed,
                };
            case Stage.CasteBreak:
                return Near(lesson, sortie.Refuge, 1.25f) && _weeds.IsOnFriendlyWeeds(lesson.Mob);
            case Stage.CasteRecover:
                return HasComp<XenoRestingComponent>(lesson.Mob) && _weeds.IsOnFriendlyWeeds(lesson.Mob)
                    && _damage.GetTotalDamage(lesson.Mob) <= 0;
            default:
                return false;
        }
    }

    private Guidance CombatCastesGuidance(Lesson lesson)
    {
        var sortie = lesson.Sortie;
        switch (lesson.Stage)
        {
            case Stage.CastePick:
                return new(Focus: Focus.Evolution, Element: "ActionXenoEvolve");
            case Stage.CasteLurk:
                return new(sortie.Assembly, Focus: Focus.Alert, Element: "XenoPlasma");
            case Stage.CasteFirst:
            case Stage.CasteSecond:
                var move = sortie.Exercise(lesson.Stage)!;
                if (move.Goal == DrillGoal.Weeds && !Near(lesson, sortie.Assembly, 0.62f))
                    return new(sortie.Assembly, "rmc-onboarding-castes-foundation");
                if (move.Goal == DrillGoal.Wall && !_weeds.IsOnWeeds(sortie.Target))
                    return new(sortie.Target, "rmc-onboarding-castes-spreading");
                if (move.Goal == DrillGoal.Sweep && TryComp(lesson.Mob, out XenoCrestComponent? crest) && crest.Lowered)
                    return new(sortie.Target, "rmc-onboarding-raise-crest", Focus.Action, "ActionXenoToggleCrest");
                return new(sortie.Target.Valid ? sortie.Target : sortie.Assembly, Focus: Focus.Action, Element: move.Ability);
            case Stage.CasteBreak:
                return new(sortie.Refuge, Focus: Focus.Alert, Element: "XenoHealth");
            case Stage.CasteRecover:
                if (!_weeds.IsOnFriendlyWeeds(lesson.Mob))
                    return new(sortie.Refuge, "rmc-onboarding-castes-contact");
                return new(sortie.Refuge, Focus: Focus.Action, Element: RestId);
            default:
                return new(Focus: Focus.Objective);
        }
    }

    private EntityUid AnchoredAt(Lesson lesson, int x, int y, string prototype)
    {
        var grid = Comp<MapGridComponent>(lesson.Grid);
        var tile = _map.CoordinatesToTile(lesson.Grid, grid, Deck(lesson, x, y));
        foreach (var uid in _map.GetAnchoredEntities(lesson.Grid, grid, tile))
        {
            if (!TerminatingOrDeleted(uid) && Prototype(uid)?.ID == prototype)
                return uid;
        }
        return default;
    }
}
