using System.Linq;
using Content.Server.CMU14.Yautja;
using Content.Shared._RMC14.Stealth;
using Content.Shared.CMU14.Yautja;
using Content.Shared.Rejuvenate;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private YautjaCloakSystem _cloak = default!;

    private const string RushId = "CMUActionYautjaAbominationRush";
    private const string RoarId = "CMUActionYautjaAbominationRoar";
    private const string SmashId = "CMUActionYautjaAbominationSmash";
    private const string FrenzyId = "CMUActionYautjaAbominationFrenzy";
    private const string ToggleId = "CMUActionYautjaAbominationToggleFrenzy";

    private void InitializeHunt()
    {
        SubscribeLocalEvent<RMCTrainingActorComponent, YautjaAbominationRushActionEvent>(OnRush,
            after: [typeof(YautjaAbominationSystem)]);
        SubscribeLocalEvent<RMCTrainingActorComponent, YautjaAbominationRoarActionEvent>(OnRoar,
            after: [typeof(YautjaAbominationSystem)]);
        SubscribeLocalEvent<RMCTrainingActorComponent, YautjaAbominationSmashActionEvent>(OnSmash,
            after: [typeof(YautjaAbominationSystem)]);
        SubscribeLocalEvent<RMCTrainingActorComponent, YautjaAbominationFrenzyActionEvent>(OnFrenzy,
            after: [typeof(YautjaAbominationSystem)]);
    }

    private void EnterHuntStep(Lesson lesson)
    {
        var hunt = lesson.Xeno;
        hunt.Used = false;
        hunt.Retry = false;
        switch (lesson.Stage)
        {
            case Stage.Rush:
                GiveAbility(lesson, RushId);
                break;
            case Stage.RushInfo:
                _actions.SetEnabled(hunt.Abilities[RushId], false);
                break;
            case Stage.Roar:
                var hunter = hunt.Hunter = StudentDummy(lesson, 1, 2, "rmc-onboarding-hunter", "CMUMobYautja");
                // CMUYautjaHunterSpawnGear already equips the device that a roar can disrupt.
                if (!_inventory.TryGetSlotEntity(hunter, "gloves", out var bracer) ||
                    !TryComp<YautjaBracerComponent>(bracer, out var device) ||
                    !_cloak.TryToggleCloakForced((bracer.Value, device), hunter, 0))
                    throw new InvalidOperationException("Cannot cloak the hunter.");
                GiveAbility(lesson, RoarId);
                break;
            case Stage.Decloak:
                _actions.SetEnabled(hunt.Abilities[RoarId], false);
                break;
            case Stage.SmashInfo:
                QueueDel(hunt.Hunter);
                break;
            case Stage.Smash:
                // Leave margin for the range check when prediction settles after the move.
                _transform.SetCoordinates(lesson.Mob, Deck(lesson, -1, 0));
                hunt.Human = SpawnMarineTarget(lesson, 2, 0);
                GiveAbility(lesson, SmashId);
                break;
            case Stage.SmashHit:
                _actions.SetEnabled(hunt.Abilities[SmashId], false);
                break;
            case Stage.FrenzyInfo:
                QueueDel(hunt.Human);
                break;
            case Stage.Frenzy:
                hunt.Human = SpawnMarineTarget(lesson, 2, 0);
                GiveAbility(lesson, FrenzyId);
                break;
            case Stage.FrenzyToggle:
                _actions.SetEnabled(hunt.Abilities[FrenzyId], false);
                GiveAbility(lesson, ToggleId);
                break;
            case Stage.FrenzyArea:
                _actions.SetEnabled(hunt.Abilities[ToggleId], false);
                RaiseLocalEvent(hunt.Human, new RejuvenateEvent());
                GiveAbility(lesson, FrenzyId);
                break;
            case Stage.PredCombat:
                _actions.SetEnabled(hunt.Abilities[FrenzyId], false);
                QueueDel(hunt.Human);
                break;
            case Stage.PredKills:
                foreach (var ability in new[] { "ActionXenoTailStab", RushId, RoarId, SmashId, FrenzyId, ToggleId })
                    GiveAbility(lesson, ability);
                foreach (var x in new[] { -2, 0, 2 })
                    hunt.Marines.Add(SpawnMarineTarget(lesson, x, 2));
                break;
        }
    }

    private EntityUid SpawnMarineTarget(Lesson lesson, int x, int y)
    {
        var marine = StudentDummy(lesson, x, y, "rmc-onboarding-target-marine");
        Dress(lesson, marine, "AU14CamoUSCMFatigues", "jumpsuit");
        Dress(lesson, marine, "CMBootsBlack", "shoes");
        Dress(lesson, marine, "AU14CamoM10Helmet", "head");
        Dress(lesson, marine, "AU14CamoArmorM3Smooth", "outerClothing");
        return marine;
    }

    private void Dress(Lesson lesson, EntityUid mob, string id, string slot)
    {
        var item = SpawnAtPosition(id, Transform(mob).Coordinates);
        Mark(lesson, item);
        if (!_inventory.TryEquip(mob, item, slot, silent: true, force: true))
            throw new InvalidOperationException($"Cannot equip {id} on {ToPrettyString(mob)}.");
    }

    private void UpdateHunt(Lesson lesson)
    {
        var hunt = lesson.Xeno;
        if (lesson.Stage == Stage.Roar && !hunt.Used && !HasComp<EntityActiveInvisibleComponent>(hunt.Hunter))
        {
            // The power cell may have run dry while the student was away.
            if (_inventory.TryGetSlotEntity(hunt.Hunter, "gloves", out var bracer))
                _cloak.TryToggleCloakForced((bracer.Value, Comp<YautjaBracerComponent>(bracer.Value)), hunt.Hunter, 0);
        }

        if (lesson.Stage is Stage.Smash or Stage.Frenzy or Stage.FrenzyToggle or Stage.FrenzyArea &&
            !hunt.Used && (TerminatingOrDeleted(hunt.Human) || _mobState.IsDead(hunt.Human)))
        {
            QueueDel(hunt.Human);
            hunt.Human = SpawnMarineTarget(lesson, 2, 0);
            hunt.Retry = true;
        }
    }

    private void OnRush(Entity<RMCTrainingActorComponent> actor, ref YautjaAbominationRushActionEvent args)
    {
        if (args.Handled && _sessions.TryGetValue(actor.Comp.User, out var lesson) &&
            lesson.Stage == Stage.Rush && lesson.Mob == actor.Owner)
            lesson.Xeno.Used = HasComp<YautjaAbominationRushComponent>(actor);
    }

    private void OnRoar(Entity<RMCTrainingActorComponent> actor, ref YautjaAbominationRoarActionEvent args)
    {
        if (!args.Handled || !_sessions.TryGetValue(actor.Comp.User, out var lesson) ||
            lesson.Stage != Stage.Roar || lesson.Mob != actor.Owner)
            return;

        var hunt = lesson.Xeno;
        // ForceDecloak flips Enabled immediately, but removes the visibility component at tick end.
        hunt.Used = TryComp<EntityTurnInvisibleComponent>(hunt.Hunter, out var state) && !state.Enabled;
        hunt.Retry = !hunt.Used;
    }

    private void OnSmash(Entity<RMCTrainingActorComponent> actor, ref YautjaAbominationSmashActionEvent args)
    {
        if (!_sessions.TryGetValue(actor.Comp.User, out var lesson) ||
            lesson.Stage != Stage.Smash || lesson.Mob != actor.Owner)
            return;

        lesson.Xeno.Used = args.Handled && args.Target == lesson.Xeno.Human;
        lesson.Xeno.Retry = !lesson.Xeno.Used;
    }

    private void OnFrenzy(Entity<RMCTrainingActorComponent> actor, ref YautjaAbominationFrenzyActionEvent args)
    {
        if (!_sessions.TryGetValue(actor.Comp.User, out var lesson) ||
            lesson.Stage is not (Stage.Frenzy or Stage.FrenzyArea) || lesson.Mob != actor.Owner)
            return;

        var area = Comp<YautjaAbominationComponent>(actor).FrenzyAreaMode;
        lesson.Xeno.Used = args.Handled && args.Target == lesson.Xeno.Human && area == (lesson.Stage == Stage.FrenzyArea);
        lesson.Xeno.Retry = !lesson.Xeno.Used;
    }

    private bool CheckHunt(Lesson lesson) => lesson.Stage switch
    {
        Stage.Rush or Stage.Roar or Stage.Smash or Stage.Frenzy or Stage.FrenzyArea => lesson.Xeno.Used,
        Stage.FrenzyToggle => Comp<YautjaAbominationComponent>(lesson.Mob).FrenzyAreaMode,
        Stage.PredKills => lesson.Xeno.Marines.TrueForAll(Defeated),
        _ => false,
    };

    private bool Defeated(EntityUid target) => TerminatingOrDeleted(target) || _mobState.IsDead(target);

    private Guidance HuntGuidance(Lesson lesson)
    {
        var hunt = lesson.Xeno;
        var retry = hunt.Retry ? "rmc-onboarding-hunt-retry" : null;
        return lesson.Stage switch
        {
            Stage.Rush => new(Focus: Focus.Action, Element: RushId),
            Stage.Roar => new(Detail: retry, Focus: Focus.Action, Element: RoarId),
            Stage.Decloak => new(hunt.Hunter),
            Stage.Smash => new(hunt.Human, retry, Focus.Action, SmashId),
            Stage.Frenzy or Stage.FrenzyArea => new(hunt.Human, retry, Focus.Action, FrenzyId),
            Stage.FrenzyToggle => new(Focus: Focus.Action, Element: ToggleId),
            Stage.PredKills => new(hunt.Marines.FirstOrDefault(uid => !Defeated(uid)),
                Focus: _combat.IsInCombatMode(lesson.Mob) ? Focus.None : Focus.Combat,
                Status: Loc.GetString("rmc-onboarding-hunt-count", ("count", hunt.Marines.Count(Defeated)))),
            _ => new(Focus: Focus.Objective),
        };
    }
}
