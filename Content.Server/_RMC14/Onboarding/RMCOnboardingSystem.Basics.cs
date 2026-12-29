// CMU14: RuCM A.R.E.S. training.
using Content.Server.Chat.Systems;
using Content.Server.CMU14.Administration;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.CMU14.Vendors;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.Components;

namespace Content.Server._RMC14.Onboarding;

[ByRefEvent]
internal readonly record struct RMCTrainingSpokeEvent(bool Looc);

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ChatSystem _chatSystem = default!;
    [Dependency] private CMULocalLoocMuteSystem _loocMutes = default!;

    private sealed class Basics
    {
        public EntityUid Vendor;
        public EntityUid Food;
        public int Switches;
        public bool Held;
        public bool Bitten;
        public bool Finished;
        public bool Spoke;
        public bool Looc;
    }

    private void InitializeBasics()
    {
        SubscribeLocalEvent<RMCTrainingAssetComponent, CMUVendorVendedItemEvent>(OnVend);
        SubscribeLocalEvent<RMCTrainingActorComponent, DidEquipHandEvent>(OnEquipped);
        SubscribeLocalEvent<RMCTrainingActorComponent, ActiveHandChangedEvent>(OnHandChanged);
        SubscribeLocalEvent<RMCTrainingAssetComponent, CMUFoodSwallowedEvent>(OnSwallowed);
        SubscribeLocalEvent<RMCTrainingAssetComponent, FullyEatenEvent>(OnFullyEaten);
        SubscribeLocalEvent<RMCTrainingActorComponent, RMCTrainingSpokeEvent>(OnPracticeChat);
    }

    private void OnVend(Entity<RMCTrainingAssetComponent> vendor, ref CMUVendorVendedItemEvent args)
    {
        if (!_sessions.TryGetValue(vendor.Comp.User, out var lesson) || lesson.Mob != args.User)
            return;

        Mark(lesson, args.Item);
        if (lesson.Track == RMCOnboardingTrack.MilitaryEquipment)
            RegisterEquipment(lesson, vendor.Owner, args.Item);
        else if (vendor.Owner == lesson.Basics.Vendor && !lesson.Basics.Finished)
        {
            // Vending may place an item in the hand before it publishes the vend event.
            lesson.Basics.Food = args.Item;
            lesson.Basics.Held = _hands.IsHolding(lesson.Mob, args.Item);
        }
    }

    private void OnEquipped(Entity<RMCTrainingActorComponent> trainee, ref DidEquipHandEvent args)
    {
        if (!_sessions.TryGetValue(trainee.Comp.User, out var lesson) || lesson.Mob != trainee.Owner)
            return;

        if (lesson.Track == RMCOnboardingTrack.Medical)
            Mark(lesson, args.Equipped);
        if (args.Equipped == lesson.Basics.Food)
            lesson.Basics.Held = true;
        if (args.Equipped == lesson.Gear.Grenade)
            lesson.Gear.PickedUp = true;
    }

    private void OnHandChanged(Entity<RMCTrainingActorComponent> trainee, ref ActiveHandChangedEvent args)
    {
        if (_sessions.TryGetValue(trainee.Comp.User, out var lesson) &&
            lesson.Stage == Stage.SwitchHands && args.PreviousHand != null && args.ActiveHand != null)
            lesson.Basics.Switches++;
    }

    private void OnSwallowed(Entity<RMCTrainingAssetComponent> food, ref CMUFoodSwallowedEvent args)
    {
        if (!_sessions.TryGetValue(food.Comp.User, out var lesson) || args.User != lesson.Mob)
            return;

        if (args.Target == lesson.Mob && food.Owner == lesson.Basics.Food)
            lesson.Basics.Bitten = true;
        else if (args.Target == lesson.Medical.Patient)
            RegisterMedicine(lesson, food.Owner);
    }

    private void OnFullyEaten(Entity<RMCTrainingAssetComponent> food, ref FullyEatenEvent args)
    {
        if (_sessions.TryGetValue(food.Comp.User, out var lesson) && args.User == lesson.Mob &&
            args.Eater == lesson.Mob && lesson.Basics.Food == food.Owner)
            lesson.Basics.Finished = true;
    }

    private void OnPracticeChat(Entity<RMCTrainingActorComponent> trainee, ref RMCTrainingSpokeEvent args)
    {
        if (!_sessions.TryGetValue(trainee.Comp.User, out var lesson))
            return;

        if (lesson.Stage == Stage.Speak && !args.Looc)
            lesson.Basics.Spoke = true;
        if (lesson.Stage == Stage.Looc && args.Looc)
            lesson.Basics.Looc = true;
    }

    private bool CanSkipChat(Lesson lesson) =>
        lesson.Stage == Stage.Looc && (!_chatSystem.CanUseTrainingLooc(lesson.Player) ||
            _loocMutes.Remaining(lesson.Player.UserId, _timing.RealTime) > TimeSpan.Zero);

    private bool CheckBasics(Lesson lesson)
    {
        var food = lesson.Basics;
        return lesson.Stage switch
        {
            Stage.ApproachFood => Near(lesson, food.Vendor, 1.6f),
            Stage.TakeFood => food.Held,
            Stage.SwitchHands => food.Switches >= 2,
            Stage.FirstBite => food.Bitten,
            Stage.FinishFood => food.Finished,
            Stage.Speak => food.Spoke,
            Stage.Looc => food.Looc,
            _ => false,
        };
    }

    private Guidance BasicsGuidance(Lesson lesson)
    {
        var food = lesson.Basics;
        return lesson.Stage switch
        {
            Stage.ApproachFood => new(food.Vendor),
            Stage.TakeFood => new(food.Food.Valid ? food.Food : food.Vendor),
            Stage.SwitchHands when food.Switches == 1 => new(Detail: "rmc-onboarding-one-switch"),
            Stage.FirstBite or Stage.FinishFood when !food.Finished && !_hands.IsHolding(lesson.Mob, food.Food)
                => new(food.Food, "rmc-onboarding-find-food"),
            Stage.Looc when CanSkipChat(lesson) => new(Detail: "rmc-onboarding-no-looc", CanSkip: true),
            _ => default,
        };
    }
}
