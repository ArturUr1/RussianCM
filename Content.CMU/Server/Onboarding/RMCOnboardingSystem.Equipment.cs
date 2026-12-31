// CMU14: RuCM A.R.E.S. training.
using System.Linq;
using Content.Shared._RMC14.Vendors;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.CMU14.Vendors;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Systems;
using Content.Shared.Light;
using Content.Shared.Light.Components;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition.Prototypes;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SatiationSystem _satiation = default!;

    private static readonly ProtoId<SatiationTypePrototype> Hunger = "Hunger";
    private const string RifleId = "RMCWeaponRifleM54C";
    private const string MagazineId = "CMMagazineRifleM54C";
    private const string PouchId = "RMCPouchFlareFilled";
    private const string PodContainer = "cm-hypersleep";

    private static readonly (string Prototype, string Slot, string Hint)[] Outfit =
    [
        ("AU14CamoUSCMFatigues", "jumpsuit", "rmc-onboarding-equip-uniform"),
        ("CMBootsBlackFilled", "shoes", "rmc-onboarding-equip-boots"),
        ("CMHandsBlackMarine", "gloves", "rmc-onboarding-equip-gloves"),
        ("AU14CamoM10Helmet", "head", "rmc-onboarding-equip-helmet"),
        ("AU14CamoArmorM3Smooth", "outerClothing", "rmc-onboarding-equip-armor"),
        ("CMSatchelMarine", "back", "rmc-onboarding-equip-satchel"),
        ("CMBeltMarine", "belt", "rmc-onboarding-equip-belt"),
        (PouchId, "pocket1", "rmc-onboarding-equip-pouch"),
    ];

    private sealed class Equipment
    {
        public EntityUid Pod;
        public EntityUid FoodVendor;
        public EntityUid Food;
        public bool Eaten;
        public EntityUid GearVendor;
        public readonly Dictionary<string, EntityUid> Issued = new();
        public readonly List<EntityUid> Lights = new();
        public readonly HashSet<EntityUid> Flares = new();
        public bool Dark;
        public TimeSpan? RestoreLights;
        public EntityUid WeaponsVendor;
        public EntityUid Rifle;
        public readonly HashSet<EntityUid> Magazines = new();
        public EntityUid Target;
        public bool Shot;
        public bool Resupplied;
    }

    private void InitializeEquipment()
    {
        SubscribeLocalEvent<RMCTrainingAssetComponent, CMUVendorVendedItemEvent>(OnVend);
        SubscribeLocalEvent<RMCTrainingAssetComponent, FullyEatenEvent>(OnFullyEaten);
        SubscribeLocalEvent<RMCTrainingAssetComponent, EntRemovedFromContainerMessage>(OnItemRemoved);
        SubscribeLocalEvent<RMCTrainingAssetComponent, BeforeDamageChangedEvent>(OnBeforeTargetDamage);
        SubscribeLocalEvent<RMCTrainingAssetComponent, DamageChangedEvent>(OnTargetDamage);
    }

    private void EnterEquipmentStep(Lesson lesson)
    {
        var gear = lesson.Gear;
        switch (lesson.Stage)
        {
            case Stage.Cryo:
                gear.Pod = Place(lesson, "CMUOnboardingPod", RMCTrainingPoint.Chamber);
                if (!_containers.Insert(lesson.Mob, _containers.GetContainer(gear.Pod, PodContainer)))
                    throw new InvalidOperationException("Cannot put the trainee in the hypersleep chamber.");
                _appearance.SetData(gear.Pod, CryostorageVisuals.Full, true);
                break;
            case Stage.TakeFood:
                _appearance.SetData(gear.Pod, CryostorageVisuals.Full, false);
                if (TryComp(lesson.Mob, out SatiationComponent? needs))
                    _satiation.SetValue((lesson.Mob, needs), Hunger, 105f);
                gear.FoodVendor = Place(lesson, "CMUOnboardingFood", RMCTrainingPoint.Dispenser);
                break;
            // A completed order should not obscure the hand, pouch or weapon required next.
            case Stage.FinishFood:
                _ui.CloseUi(gear.FoodVendor, CMAutomatedVendorUI.Key, lesson.Mob);
                break;
            case Stage.Equipment:
                gear.GearVendor = Place(lesson, "CMUOnboardingGear", RMCTrainingPoint.Gear);
                break;
            case Stage.LightFlare:
                _ui.CloseUi(gear.GearVendor, CMAutomatedVendorUI.Key, lesson.Mob);
                break;
            case Stage.Weapons:
                gear.RestoreLights = _timing.CurTime + TimeSpan.FromSeconds(1.5);
                gear.WeaponsVendor = Place(lesson, "CMUOnboardingWeapons", RMCTrainingPoint.Weapons);
                break;
            case Stage.Magazine:
                _ui.CloseUi(gear.WeaponsVendor, CMAutomatedVendorUI.Key, lesson.Mob);
                break;
            case Stage.Drone:
                gear.Target = Place(lesson, "CMUOnboardingDrone", RMCTrainingPoint.Target);
                break;
        }
    }

    private void SetDeckLights(Equipment gear, bool enabled)
    {
        gear.Dark = !enabled;
        foreach (var fixture in gear.Lights)
        {
            if (TerminatingOrDeleted(fixture))
                continue;

            _lights.SetEnabled(fixture, enabled);
            _appearance.SetData(fixture, PoweredLightVisuals.BulbState, enabled ? PoweredLightState.On : PoweredLightState.Off);
        }
    }

    private void UpdateDeck(Lesson lesson)
    {
        var gear = lesson.Gear;
        var elapsed = _timing.CurTime - lesson.StepStarted;
        if (lesson.Stage == Stage.LightFlare && !gear.Dark && elapsed >= TimeSpan.FromSeconds(2.5))
            SetDeckLights(gear, false);

        if (gear.RestoreLights is { } restore && _timing.CurTime >= restore)
        {
            gear.RestoreLights = null;
            SetDeckLights(gear, true);
        }

        if (lesson.Stage is Stage.Wield or Stage.Drone && !gear.Resupplied &&
            _guns.GetAmmoCount(gear.Rifle) == 0 && TryComp(gear.WeaponsVendor, out CMAutomatedVendorComponent? vendor))
        {
            var ammunition = vendor.Sections.SelectMany(section => section.Entries).First(e => e.Id == MagazineId);
            ammunition.Amount = 99;
            Dirty(gear.WeaponsVendor, vendor);
            gear.Resupplied = true;
        }
    }

    private void OnVend(Entity<RMCTrainingAssetComponent> vendor, ref CMUVendorVendedItemEvent args)
    {
        if (!_sessions.TryGetValue(vendor.Comp.User, out var lesson) || lesson.Mob != args.User)
            return;

        var gear = lesson.Gear;
        var id = MetaData(args.Item).EntityPrototype?.ID;
        Mark(lesson, args.Item);
        if (TryComp(args.Item, out CMUTrainingParcelComponent? parcel))
            RecordParcel(lesson, args.Item, parcel.Product);
        else if (vendor.Owner == gear.FoodVendor && id == "CMMarineProteinBar")
            gear.Food = args.Item;
        else if (vendor.Owner == gear.GearVendor && id != null)
            gear.Issued[id] = args.Item;
        else if (vendor.Owner == gear.WeaponsVendor && id == RifleId)
        {
            gear.Rifle = args.Item;
            // A normal rack auto-equips rifles on armour. This exercise starts with both items in hand.
            if (!_hands.IsHolding(args.User, args.Item))
                _hands.TryPickupAnyHand(args.User, args.Item);
        }
        else if (vendor.Owner == gear.WeaponsVendor && id == MagazineId)
            gear.Magazines.Add(args.Item);
    }

    private void OnFullyEaten(Entity<RMCTrainingAssetComponent> food, ref FullyEatenEvent args)
    {
        if (_sessions.TryGetValue(food.Comp.User, out var lesson) && args.User == lesson.Mob &&
            args.Eater == lesson.Mob && lesson.Gear.Food == food.Owner)
            lesson.Gear.Eaten = true;
    }

    private void OnItemRemoved(Entity<RMCTrainingAssetComponent> pouch, ref EntRemovedFromContainerMessage args)
    {
        if (_sessions.TryGetValue(pouch.Comp.User, out var lesson) &&
            lesson.Gear.Issued.GetValueOrDefault(PouchId) == pouch.Owner && HasComp<ExpendableLightComponent>(args.Entity))
            lesson.Gear.Flares.Add(args.Entity);
    }

    private bool IsRifleShot(Lesson lesson, EntityUid? origin, EntityUid? source) =>
        origin == lesson.Mob && TryComp(source, out ProjectileComponent? projectile) &&
        projectile.Weapon == lesson.Gear.Rifle;

    private void OnBeforeTargetDamage(Entity<RMCTrainingAssetComponent> target, ref BeforeDamageChangedEvent args)
    {
        if (!_sessions.TryGetValue(target.Comp.User, out var lesson))
            return;

        if (ExerciseBlocksDamage(lesson, target.Owner, ref args))
        {
            args.Cancelled = true;
            return;
        }

        // A premature punch or the bayonet in the boots must not make a lesson impossible.
        if (target.Owner == lesson.Gear.Target && !IsRifleShot(lesson, args.Origin, args.Source) ||
            target.Owner == lesson.Basics.Dummy && lesson.Stage != Stage.Punch ||
            target.Owner == lesson.Xeno.Hunter || target.Owner == lesson.Xeno.Wall ||
            lesson.Track == Content.Shared._RMC14.Onboarding.RMCOnboardingTrack.Requisitions ||
            target.Owner == lesson.Triage.Chief || target.Owner == lesson.Triage.Gate ||
            target.Owner == lesson.Xeno.Human && lesson.Stage is not (Stage.DroneKill or Stage.Smash or Stage.Frenzy or Stage.FrenzyArea))
            args.Cancelled = true;
    }

    private void OnTargetDamage(Entity<RMCTrainingAssetComponent> target, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || !_sessions.TryGetValue(target.Comp.User, out var lesson))
            return;

        if (lesson.Track == Content.Shared._RMC14.Onboarding.RMCOnboardingTrack.Tactics &&
            lesson.Range.Targets.Contains(target.Owner) && IsRifleShot(lesson, args.Origin, args.Tool))
            lesson.Range.Hits++;

        if (target.Owner == lesson.Gear.Target && lesson.Stage is Stage.Drone or Stage.ZFire &&
            IsRifleShot(lesson, args.Origin, args.Tool))
            lesson.Gear.Shot = true;
    }

    private bool Loaded(Equipment gear) =>
        _itemSlots.GetItemOrNull(gear.Rifle, SharedGunSystem.MagazineSlot) is { } magazine &&
        gear.Magazines.Contains(magazine) && _guns.GetAmmoCount(gear.Rifle) > 0;

    private bool Wielded(Lesson lesson) =>
        _hands.IsHolding(lesson.Mob, lesson.Gear.Rifle) &&
        TryComp(lesson.Gear.Rifle, out WieldableComponent? wieldable) && wieldable.Wielded;

    private bool CheckEquipment(Lesson lesson)
    {
        var gear = lesson.Gear;
        switch (lesson.Stage)
        {
            case Stage.Cryo:
                return !_containers.GetContainer(gear.Pod, PodContainer).Contains(lesson.Mob);
            case Stage.TakeFood:
                return gear.Food.Valid;
            case Stage.FinishFood:
                return gear.Eaten;
            case Stage.Equipment:
                // As in the CM13 closet, the objective counts the eight distinct vends.
                // A uniform may be in a hand if another item already occupies its slot.
                foreach (var (id, _, _) in Outfit)
                {
                    if (!gear.Issued.ContainsKey(id))
                        return false;
                }
                return true;
            case Stage.LightFlare:
                if (!gear.Dark)
                    return false;

                foreach (var flare in gear.Flares)
                {
                    if (!TryComp(flare, out ExpendableLightComponent? light) || !light.Activated)
                        continue;
                    return true;
                }
                return false;
            case Stage.DropFlare:
                // A second flare is valid if the student pocketed or extinguished the first.
                foreach (var flare in gear.Flares)
                {
                    if (TryComp(flare, out ExpendableLightComponent? light) && light.Activated &&
                        !_containers.IsEntityInContainer(flare) && Transform(flare).MapID == lesson.Map)
                        return true;
                }
                return false;
            case Stage.Weapons:
                return gear.Rifle.Valid && gear.Magazines.Count != 0;
            case Stage.Magazine:
                return Loaded(gear);
            case Stage.Wield:
                return Loaded(gear) && Wielded(lesson);
            case Stage.Drone:
                return gear.Shot && _mobState.IsDead(gear.Target);
            default:
                return false;
        }
    }

    private Guidance MissingOutfit(Lesson lesson)
    {
        var gear = lesson.Gear;
        foreach (var (id, slot, hint) in Outfit)
        {
            if (!gear.Issued.TryGetValue(id, out var item))
                return new(gear.GearVendor, hint, Focus.Vendor, id);
            if (_hands.IsHolding(lesson.Mob, item))
                return new(item, hint, Focus.Inventory, slot);
        }

        return default;
    }

    private Guidance FlareGuidance(Lesson lesson)
    {
        var gear = lesson.Gear;
        foreach (var flare in gear.Flares)
        {
            if (!_hands.IsHolding(lesson.Mob, flare) || !TryComp(flare, out ExpendableLightComponent? light))
                continue;
            if (!light.Activated && light.CurrentState != ExpendableLightState.Dead)
                return new(flare, "rmc-onboarding-ignite", Focus.Item);
            if (light.Activated)
                return new(flare, "rmc-onboarding-lit", Focus.Item);
        }

        var pouch = gear.Issued[PouchId];
        if (!Wearing(lesson, pouch, "pocket1") && !Wearing(lesson, pouch, "pocket2"))
            return new(pouch, "rmc-onboarding-equip-pouch", _hands.IsHolding(lesson.Mob, pouch)
                ? Focus.Inventory : Focus.Item, "pocket1");

        var slot = Wearing(lesson, pouch, "pocket2") ? "pocket2" : "pocket1";
        return new(pouch, "rmc-onboarding-open-pouch", Focus.Inventory, slot);
    }

    private Guidance EquipmentGuidance(Lesson lesson)
    {
        var gear = lesson.Gear;
        switch (lesson.Stage)
        {
            case Stage.Cryo:
                return new(gear.Pod);
            case Stage.TakeFood:
                return new(gear.FoodVendor, Focus: Focus.Vendor, Element: "CMMarineProteinBar");
            case Stage.FinishFood:
                return new(gear.Food, Focus: Focus.Item);
            case Stage.Equipment:
                return MissingOutfit(lesson);
            case Stage.LightFlare:
            case Stage.DropFlare:
                return FlareGuidance(lesson);
            case Stage.Weapons:
                return !gear.Rifle.Valid
                    ? new(gear.WeaponsVendor, "rmc-onboarding-equip-rifle", Focus.Vendor, RifleId)
                    : new(gear.WeaponsVendor, "rmc-onboarding-equip-magazine", Focus.Vendor, MagazineId);
            case Stage.MilitaryFinish:
                return new(gear.Target);
            case Stage.Magazine:
            case Stage.Wield:
            case Stage.Drone:
                if (!_hands.IsHolding(lesson.Mob, gear.Rifle))
                    return new(gear.Rifle, "rmc-onboarding-take-rifle", Focus.Item);

                if (!Loaded(gear))
                {
                    foreach (var magazine in gear.Magazines)
                    {
                        if (TerminatingOrDeleted(magazine) || _guns.GetAmmoCount(magazine) == 0)
                            continue;

                        if (!_hands.IsHolding(lesson.Mob, magazine))
                            return new(magazine, "rmc-onboarding-take-magazine", Focus.Item);
                        if (_hands.GetActiveItem(lesson.Mob) != magazine)
                            return new(magazine, "rmc-onboarding-select-magazine", Focus.Item);
                        return new(gear.Rifle, "rmc-onboarding-load", Focus.Item);
                    }

                    return new(gear.WeaponsVendor, "rmc-onboarding-restock", Focus.Vendor, MagazineId);
                }

                if (!Wielded(lesson))
                    return new(gear.Rifle, "rmc-onboarding-wield", Focus.Item);
                if (lesson.Stage == Stage.Drone)
                    return _combat.IsInCombatMode(lesson.Mob)
                        ? new(gear.Target)
                        : new(gear.Target, "rmc-onboarding-enable-combat", Focus.Combat);
                return default;
            default:
                return default;
        }
    }
}
