// CMU14: RuCM A.R.E.S. training.
using Content.Shared._RMC14.Armor.Magnetic;
using Content.Shared._RMC14.Attachable.Events;
using Content.Shared._RMC14.Explosion;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction.Events;
using Content.Shared.Projectiles;
using Content.Shared.Rejuvenate;
using Content.Shared.Throwing;
using Content.Shared.Trigger;
using Content.Shared.Trigger.Systems;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    private sealed class Equipment
    {
        public EntityUid UniformVendor;
        public EntityUid GearVendor;
        public EntityUid ArmorVendor;
        public EntityUid WeaponsVendor;
        public EntityUid Uniform;
        public EntityUid Pouch;
        public EntityUid Helmet;
        public EntityUid Armor;
        public EntityUid Rifle;
        public readonly HashSet<EntityUid> Magazines = new();
        public EntityUid Sling;
        public EntityUid Target;
        public bool Loaded;
        public bool Hit;
        public bool Attached;
        public bool Dropped;
        public EntityUid Grenade;
        public readonly HashSet<EntityUid> Targets = new();
        public bool PickedUp;
        public bool Primed;
        public bool Thrown;
        public bool BlastHit;
        public bool SelfHit;
        public bool Retrying;
        public TimeSpan? ResolveAt;
    }

    private void InitializeEquipment()
    {
        SubscribeLocalEvent<RMCTrainingAssetComponent, EntInsertedIntoContainerMessage>(OnMagazineInserted);
        SubscribeLocalEvent<RMCTrainingAssetComponent, DamageChangedEvent>(OnTargetDamage);
        SubscribeLocalEvent<RMCTrainingAssetComponent, AttachableHolderAttachablesAlteredEvent>(OnAttachment);
        SubscribeLocalEvent<RMCTrainingAssetComponent, DroppedEvent>(OnDropped);
        SubscribeLocalEvent<RMCTrainingAssetComponent, ActiveTimerTriggerEvent>(OnPrimed);
        SubscribeLocalEvent<RMCTrainingAssetComponent, ThrownEvent>(OnThrown);
        SubscribeLocalEvent<RMCTrainingAssetComponent, TriggerEvent>(OnGrenadeTriggered);
        SubscribeLocalEvent<RMCTrainingAssetComponent, ExplosionReceivedEvent>(OnBlastHit);
        SubscribeLocalEvent<RMCTrainingActorComponent, ExplosionReceivedEvent>(OnSelfHit);
    }

    private void EnterEquipmentStep(Lesson lesson)
    {
        var gear = lesson.Gear;
        switch (lesson.Stage)
        {
            case Stage.Equipment:
                QueueDel(gear.UniformVendor);
                gear.GearVendor = Place(lesson, "CMUOnboardingGear", RMCTrainingPoint.Gear);
                gear.ArmorVendor = Place(lesson, "CMUOnboardingArmor", RMCTrainingPoint.Dispenser);
                gear.WeaponsVendor = Place(lesson, "CMUOnboardingWeapons", RMCTrainingPoint.Weapons);
                break;
            case Stage.Drone:
                gear.Target = Place(lesson, "RMCTargetXeno", RMCTrainingPoint.Target);
                break;
            case Stage.Sling:
                QueueDel(gear.Target);
                break;
            case Stage.PickUpGrenade:
                PrepareGrenade(lesson);
                break;
            case Stage.MilitaryFinish:
                ClearTargets(gear);
                break;
        }
    }

    private void RegisterEquipment(Lesson lesson, EntityUid vendor, EntityUid item)
    {
        var gear = lesson.Gear;
        switch (MetaData(item).EntityPrototype?.ID)
        {
            case "AU14CamoUSCMFatigues" when vendor == gear.UniformVendor:
                gear.Uniform = item;
                break;
            case "AU14PouchIFAKFill" when vendor == gear.GearVendor:
                gear.Pouch = item;
                break;
            case "AU14CamoM10Helmet" when vendor == gear.ArmorVendor:
                gear.Helmet = item;
                break;
            case "AU14CamoArmorM3Smooth" when vendor == gear.ArmorVendor:
                gear.Armor = item;
                break;
            case "RMCWeaponRifleM54CMK1Unloaded" when vendor == gear.WeaponsVendor:
                gear.Rifle = item;
                break;
            case "CMMagazineRifleM54CMK1" when vendor == gear.WeaponsVendor:
                gear.Magazines.Add(item);
                break;
            case "AU14AttachmentTwoPointSling" when vendor == gear.WeaponsVendor:
                gear.Sling = item;
                break;
        }
    }

    private bool Wearing(Lesson lesson, EntityUid item, string slot) =>
        item.Valid && _inventory.TryGetSlotEntity(lesson.Mob, slot, out var worn) && item == worn;

    private Guidance MissingEquipment(Lesson lesson)
    {
        var gear = lesson.Gear;
        if (!Wearing(lesson, gear.Uniform, "jumpsuit"))
            return new(gear.Uniform.Valid ? gear.Uniform : gear.UniformVendor, "rmc-onboarding-equip-uniform");
        if (!Wearing(lesson, gear.Pouch, "pocket1") && !Wearing(lesson, gear.Pouch, "pocket2"))
            return new(gear.Pouch.Valid ? gear.Pouch : gear.GearVendor, "rmc-onboarding-equip-pouch");
        if (!Wearing(lesson, gear.Helmet, "head"))
            return new(gear.Helmet.Valid ? gear.Helmet : gear.ArmorVendor, "rmc-onboarding-equip-helmet");
        if (!Wearing(lesson, gear.Armor, "outerClothing"))
            return new(gear.Armor.Valid ? gear.Armor : gear.ArmorVendor, "rmc-onboarding-equip-armor");
        if (!gear.Rifle.Valid || !_hands.IsHolding(lesson.Mob, gear.Rifle))
            return new(gear.Rifle.Valid ? gear.Rifle : gear.WeaponsVendor, "rmc-onboarding-equip-rifle");

        foreach (var mag in gear.Magazines)
        {
            if (_hands.IsHolding(lesson.Mob, mag) || gear.Loaded)
                return default;
        }

        return new(gear.WeaponsVendor, "rmc-onboarding-equip-magazine");
    }

    private Guidance EquipmentGuidance(Lesson lesson)
    {
        var gear = lesson.Gear;
        return lesson.Stage switch
        {
            Stage.Uniform or Stage.Equipment => MissingEquipment(lesson),
            Stage.Magazine => new(gear.Rifle),
            Stage.Drone => new(gear.Target),
            Stage.Sling => new(gear.Sling.Valid ? gear.Sling : gear.WeaponsVendor),
            Stage.DropSling => new(gear.Rifle),
            Stage.PickUpGrenade => new(gear.Grenade, gear.Retrying ? "rmc-onboarding-grenade-retry" : null),
            Stage.ThrowGrenade when !gear.PickedUp => new(gear.Grenade, "rmc-onboarding-grenade-retry"),
            Stage.ThrowGrenade => new(gear.Target, gear.Primed ? "rmc-onboarding-grenade-primed" : null),
            _ => default,
        };
    }

    private bool CheckEquipment(Lesson lesson)
    {
        var gear = lesson.Gear;
        return lesson.Stage switch
        {
            Stage.Uniform => Wearing(lesson, gear.Uniform, "jumpsuit"),
            Stage.Equipment => MissingEquipment(lesson) == default,
            Stage.Magazine => gear.Loaded,
            Stage.Drone => gear.Hit,
            Stage.Sling => gear.Attached && HasComp<RMCMagneticItemComponent>(gear.Rifle),
            Stage.DropSling => gear.Dropped && Wearing(lesson, gear.Rifle, "suitstorage"),
            Stage.PickUpGrenade => gear.PickedUp,
            Stage.ThrowGrenade => ResolveGrenade(lesson),
            _ => false,
        };
    }

    private void OnMagazineInserted(Entity<RMCTrainingAssetComponent> gun, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == SharedGunSystem.MagazineSlot &&
            _sessions.TryGetValue(gun.Comp.User, out var lesson) &&
            gun.Owner == lesson.Gear.Rifle && lesson.Gear.Magazines.Contains(args.Entity))
            lesson.Gear.Loaded = true;
    }

    private void OnTargetDamage(Entity<RMCTrainingAssetComponent> target, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && _sessions.TryGetValue(target.Comp.User, out var lesson) &&
            target.Owner == lesson.Gear.Target && lesson.Stage == Stage.Drone && args.Origin == lesson.Mob &&
            TryComp(args.Tool, out ProjectileComponent? projectile) && projectile.Weapon == lesson.Gear.Rifle)
            lesson.Gear.Hit = true;
    }

    private void OnAttachment(Entity<RMCTrainingAssetComponent> gun, ref AttachableHolderAttachablesAlteredEvent args)
    {
        if (!_sessions.TryGetValue(gun.Comp.User, out var lesson) ||
            gun.Owner != lesson.Gear.Rifle || args.Attachable != lesson.Gear.Sling)
            return;

        if (args.Alteration == AttachableAlteredType.Attached)
            lesson.Gear.Attached = true;
        if (args.Alteration == AttachableAlteredType.Detached)
            lesson.Gear.Attached = false;
    }

    private void OnDropped(Entity<RMCTrainingAssetComponent> item, ref DroppedEvent args)
    {
        if (_sessions.TryGetValue(item.Comp.User, out var lesson) && args.User == lesson.Mob &&
            item.Owner == lesson.Gear.Rifle && lesson.Gear.Attached && HasComp<RMCMagneticItemComponent>(item))
            lesson.Gear.Dropped = true;
    }

    private static bool IsGrenadeTrial(Lesson lesson) =>
        lesson.Stage is Stage.PickUpGrenade or Stage.ThrowGrenade;

    private void ClearTargets(Equipment gear)
    {
        foreach (var target in gear.Targets)
            QueueDel(target);

        gear.Targets.Clear();
    }

    private void PrepareGrenade(Lesson lesson)
    {
        var gear = lesson.Gear;
        ClearTargets(gear);
        gear.PickedUp = gear.Primed = gear.Thrown = gear.BlastHit = gear.SelfHit = false;
        gear.ResolveAt = null;
        gear.Grenade = SpawnAtPosition("CMUOnboardingGrenade", Transform(lesson.Mob).Coordinates);
        Mark(lesson, gear.Grenade);
        gear.Target = Place(lesson, "RMCTargetHuman", RMCTrainingPoint.Target);
        gear.Targets.Add(gear.Target);
        gear.Targets.Add(Place(lesson, "RMCTargetHuman", RMCTrainingPoint.LeftTarget));
        gear.Targets.Add(Place(lesson, "RMCTargetHuman", RMCTrainingPoint.RightTarget));
    }

    private void OnPrimed(Entity<RMCTrainingAssetComponent> grenade, ref ActiveTimerTriggerEvent args)
    {
        if (_sessions.TryGetValue(grenade.Comp.User, out var lesson) && args.User == lesson.Mob &&
            grenade.Owner == lesson.Gear.Grenade)
            lesson.Gear.Primed = true;
    }

    private void OnThrown(Entity<RMCTrainingAssetComponent> grenade, ref ThrownEvent args)
    {
        if (_sessions.TryGetValue(grenade.Comp.User, out var lesson) && args.User == lesson.Mob &&
            grenade.Owner == lesson.Gear.Grenade && lesson.Gear.Primed)
            lesson.Gear.Thrown = true;
    }

    private void OnGrenadeTriggered(Entity<RMCTrainingAssetComponent> grenade, ref TriggerEvent args)
    {
        // The same entity also raises a "startTimer" trigger when the fuse is lit.
        if (args.Key == TriggerSystem.DefaultTriggerKey &&
            _sessions.TryGetValue(grenade.Comp.User, out var lesson) && grenade.Owner == lesson.Gear.Grenade)
            lesson.Gear.ResolveAt = _timing.CurTime + TimeSpan.FromSeconds(1);
    }

    private void OnBlastHit(Entity<RMCTrainingAssetComponent> target, ref ExplosionReceivedEvent args)
    {
        if (_sessions.TryGetValue(target.Comp.User, out var lesson) && lesson.Gear.Primed &&
            lesson.Gear.Targets.Contains(target.Owner) && args.Damage.GetTotal() > 0)
            lesson.Gear.BlastHit = true;
    }

    private void OnSelfHit(Entity<RMCTrainingActorComponent> trainee, ref ExplosionReceivedEvent args)
    {
        if (_sessions.TryGetValue(trainee.Comp.User, out var lesson) && IsGrenadeTrial(lesson) &&
            args.Damage.GetTotal() > 0)
            lesson.Gear.SelfHit = true;
    }

    private bool ResolveGrenade(Lesson lesson)
    {
        var gear = lesson.Gear;
        if (gear.ResolveAt is { } time)
        {
            if (_timing.CurTime < time)
                return false;
            if (gear.Thrown && gear.BlastHit && !gear.SelfHit)
                return true;
        }
        else if (!TerminatingOrDeleted(gear.Grenade))
            return false;

        // A miss or self-hit only repeats the throw, never the entire loadout.
        if (gear.SelfHit)
            RaiseLocalEvent(lesson.Mob, new RejuvenateEvent());
        gear.Retrying = true;
        PrepareGrenade(lesson);
        return false;
    }
}
