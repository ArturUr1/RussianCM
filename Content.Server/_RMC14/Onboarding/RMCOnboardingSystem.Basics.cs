// CMU14: RuCM A.R.E.S. training.
using System.Linq;
using Content.Shared._RMC14.Fireman;
using Content.Shared._RMC14.Tackle;
using Content.Shared.CMU14.Fireman;
using Content.Shared.CombatMode;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Rejuvenate;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

[ByRefEvent]
internal readonly record struct RMCTrainingSpokeEvent;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private PullingSystem _pulling = default!;

    private sealed class Basics
    {
        public EntityCoordinates Start;
        public EntityUid Satchel;
        public EntityUid Dummy;
        public bool Switched;
        public bool Spoke;
        public bool Helped;
        public bool Shoved;
        public bool Grabbed;
        public bool Punched;
    }

    private void InitializeBasics()
    {
        SubscribeLocalEvent<RMCTrainingActorComponent, ActiveHandChangedEvent>(OnHandChanged);
        SubscribeLocalEvent<RMCTrainingActorComponent, RMCTrainingSpokeEvent>(OnPracticeChat);
        SubscribeLocalEvent<RMCTrainingActorComponent, UserInteractHandEvent>(OnEmptyHand);
        SubscribeLocalEvent<RMCTrainingAssetComponent, CMDisarmEvent>(OnShove, after: [typeof(TackleSystem)]);
        SubscribeLocalEvent<RMCTrainingActorComponent, CMUAggressiveGrabbedEvent>(OnGrab);
        SubscribeLocalEvent<RMCTrainingActorComponent, MeleeHitEvent>(OnPunch);
    }

    private void EnterBasicsStep(Lesson lesson)
    {
        var basics = lesson.Basics;
        switch (lesson.Stage)
        {
            case Stage.Move:
                basics.Start = Transform(lesson.Mob).Coordinates;
                break;
            case Stage.Satchel:
                basics.Satchel = Place(lesson, "CMSatchelMarine", RMCTrainingPoint.Practice);
                break;
            case Stage.HelpMode:
                _combat.SetInCombatMode(lesson.Mob, true);
                break;
            case Stage.Help:
                basics.Dummy = Place(lesson, "CMMobHuman", RMCTrainingPoint.Practice);
                PrepareDummy(basics.Dummy, "rmc-onboarding-dummy");
                break;
            case Stage.Grab:
                RaiseLocalEvent(basics.Dummy, new RejuvenateEvent());
                // A lobby character has no job skills. RuCM gates a firm grip on a human behind this skill.
                _skills.SetSkill(lesson.Mob, Comp<FiremanCarriableComponent>(basics.Dummy).Skill, 1);
                break;
            case Stage.Punch:
                // In RuCM the grip occupies a hand. Free it before teaching the unarmed strike.
                if (TryComp(basics.Dummy, out PullableComponent? pulled))
                    _pulling.TryStopPull(basics.Dummy, pulled, lesson.Mob);
                break;
        }
    }

    private void OnHandChanged(Entity<RMCTrainingActorComponent> trainee, ref ActiveHandChangedEvent args)
    {
        if (_sessions.TryGetValue(trainee.Comp.User, out var lesson) && lesson.Mob == trainee.Owner &&
            lesson.Stage == Stage.SwitchHands && args.PreviousHand != null && args.ActiveHand != null)
            lesson.Basics.Switched = true;
    }

    private void OnPracticeChat(Entity<RMCTrainingActorComponent> trainee, ref RMCTrainingSpokeEvent args)
    {
        if (_sessions.TryGetValue(trainee.Comp.User, out var lesson) && lesson.Mob == trainee.Owner &&
            lesson.Stage == Stage.Speak)
            lesson.Basics.Spoke = true;
    }

    private void OnEmptyHand(Entity<RMCTrainingActorComponent> trainee, ref UserInteractHandEvent args)
    {
        if (!_sessions.TryGetValue(trainee.Comp.User, out var lesson) || args.User != lesson.Mob ||
            !_hands.ActiveHandIsEmpty(lesson.Mob) || _combat.IsInCombatMode(lesson.Mob))
            return;

        if (lesson.Stage == Stage.Help && args.Target == lesson.Basics.Dummy)
        {
            lesson.Basics.Helped = true;
            args.Handled = true;
        }
        else if (lesson.Stage == Stage.Examine && args.Target == lesson.Mob)
        {
            ExamineSelf(lesson);
            args.Handled = true;
        }
    }

    private void OnShove(Entity<RMCTrainingAssetComponent> target, ref CMDisarmEvent args)
    {
        if (!_sessions.TryGetValue(target.Comp.User, out var lesson) || args.User != lesson.Mob ||
            !HasComp<KnockedDownComponent>(target.Owner))
            return;
        if (lesson.Stage == Stage.Shove && target.Owner == lesson.Basics.Dummy)
            lesson.Basics.Shoved = true;
        if (lesson.Stage == Stage.Tackle && target.Owner == lesson.Xeno.Human && args.Handled)
            lesson.Xeno.Used = true;
    }

    private void OnGrab(Entity<RMCTrainingActorComponent> trainee, ref CMUAggressiveGrabbedEvent args)
    {
        if (_sessions.TryGetValue(trainee.Comp.User, out var lesson) && lesson.Stage == Stage.Grab &&
            args.Carrier == lesson.Mob && args.Target == lesson.Basics.Dummy)
            lesson.Basics.Grabbed = true;
    }

    private void OnPunch(Entity<RMCTrainingActorComponent> trainee, ref MeleeHitEvent args)
    {
        if (args.IsHit && _sessions.TryGetValue(trainee.Comp.User, out var lesson) && lesson.Stage == Stage.Punch &&
            args.User == lesson.Mob && args.Weapon == lesson.Mob && _hands.ActiveHandIsEmpty(lesson.Mob) &&
            args.HitEntities.Contains(lesson.Basics.Dummy))
            lesson.Basics.Punched = true;
    }

    private bool CheckBasics(Lesson lesson)
    {
        var basics = lesson.Basics;
        return lesson.Stage switch
        {
            Stage.Move => !_transform.InRange(basics.Start, Transform(lesson.Mob).Coordinates, 0.1f),
            Stage.SwitchHands => basics.Switched,
            Stage.Satchel => Wearing(lesson, basics.Satchel, "back"),
            Stage.Speak => basics.Spoke,
            Stage.HelpMode => !_combat.IsInCombatMode(lesson.Mob),
            Stage.Help => basics.Helped,
            Stage.Shove => basics.Shoved,
            Stage.Grab => basics.Grabbed,
            Stage.Punch => basics.Punched,
            _ => false,
        };
    }

    private Guidance BasicsGuidance(Lesson lesson)
    {
        var basics = lesson.Basics;
        return lesson.Stage switch
        {
            Stage.Welcome => new(Focus: Focus.Objective),
            Stage.SwitchHands => new(Focus: Focus.OtherHand),
            Stage.Satchel when _hands.IsHolding(lesson.Mob, basics.Satchel)
                => new(basics.Satchel, "rmc-onboarding-satchel-on", Focus.Inventory, "back"),
            Stage.Satchel => new(basics.Satchel),
            Stage.Speak => new(Focus: Focus.Chat),
            Stage.Intents or Stage.HelpMode => new(Focus: Focus.Combat),
            Stage.Help when _combat.IsInCombatMode(lesson.Mob)
                => new(basics.Dummy, "rmc-onboarding-disable-combat", Focus.Combat),
            Stage.Shove or Stage.Punch when !_combat.IsInCombatMode(lesson.Mob)
                => new(basics.Dummy, "rmc-onboarding-enable-combat", Focus.Combat),
            Stage.Grab when _pulling.GetPulling(lesson.Mob) == basics.Dummy
                => new(basics.Dummy, "rmc-onboarding-strong-grab", Focus.Pull),
            Stage.Grab => new(basics.Dummy),
            Stage.Help or Stage.Shove or Stage.Punch => new(basics.Dummy,
                _hands.ActiveHandIsEmpty(lesson.Mob) ? null : "rmc-onboarding-free-hand", Focus.ActiveHand),
            _ => default,
        };
    }
}
