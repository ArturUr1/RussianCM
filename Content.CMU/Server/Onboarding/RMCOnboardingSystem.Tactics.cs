using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Attachable.Components;
using Content.Shared._RMC14.Attachable.Systems;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Maths;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private AttachableHolderSystem _attachments = default!;

    private sealed class RangeDrill
    {
        public EntityUid UsedMagazine;
        public EntityUid Lamp;
        public EntityUid Cover;
        public EntityUid Ally;
        public EntityUid Fallback;
        public EntityUid Leader;
        public readonly List<EntityUid> Targets = new();
        public bool Inspected;
        public TimeSpan Cross;
        public int Shots;
        public int Hits;
        public int CeaseFireErrors;
    }

    private void InitializeRange()
    {
        SubscribeLocalEvent<RMCTrainingAssetComponent, ExaminedEvent>(OnCheckRifle);
        SubscribeLocalEvent<RMCTrainingAssetComponent, GunShotEvent>(OnTrainingShot);
    }

    private void OnCheckRifle(Entity<RMCTrainingAssetComponent> rifle, ref ExaminedEvent args)
    {
        if (_sessions.TryGetValue(rifle.Comp.User, out var lesson) && lesson.Gear.Rifle == rifle.Owner &&
            args.Examiner == lesson.Mob && lesson.Track == RMCOnboardingTrack.Tactics &&
            _hands.IsHolding(lesson.Mob, rifle.Owner))
            lesson.Range.Inspected = true;
    }

    private void OnTrainingShot(Entity<RMCTrainingAssetComponent> gun, ref GunShotEvent args)
    {
        if (!_sessions.TryGetValue(gun.Comp.User, out var lesson) || lesson.Mob != args.User ||
            lesson.Track != RMCOnboardingTrack.Tactics || lesson.Gear.Rifle != gun.Owner)
            return;

        var range = lesson.Range;
        if (lesson.Stage is Stage.TacticMoving or Stage.TacticDefend)
            range.Shots += args.Ammo.Count;
        if (lesson.Stage == Stage.TacticHold)
        {
            range.Cross = _timing.CurTime;
            range.CeaseFireErrors++;
        }
    }

    private bool ExerciseBlocksDamage(Lesson lesson, EntityUid target, ref BeforeDamageChangedEvent args)
    {
        return lesson.Track switch
        {
            RMCOnboardingTrack.Deployment => true,
            RMCOnboardingTrack.ZLevels => lesson.Stage != Stage.ZFire || target != lesson.Gear.Target ||
                !OnTowerLine(lesson) || !Wielded(lesson) || !IsRifleShot(lesson, args.Origin, args.Source),
            RMCOnboardingTrack.Engineering => !lesson.Works.ApplyingDamage && args.Damage.AnyPositive(),
            RMCOnboardingTrack.CombatCastes => lesson.Sortie.Target == target,
            RMCOnboardingTrack.Tactics => !lesson.Range.Targets.Contains(target) ||
                !IsRifleShot(lesson, args.Origin, args.Source) || !Wielded(lesson) || !AtFiringPoint(lesson),
            _ => false,
        };
    }

    private void EnterTactics(Lesson lesson)
    {
        var gear = lesson.Gear;
        var range = lesson.Range;
        switch (lesson.Stage)
        {
            case Stage.TacticKit:
                DressMarine(lesson, lesson.Mob);
                gear.Rifle = Place(lesson, RifleId, -3, -4);
                range.UsedMagazine = Place(lesson, MagazineId, -3, -4);
                // Keep the normal capacity and cartridge type so the counter and examination agree.
                var remove = new TakeAmmoEvent(_guns.GetAmmoCount(range.UsedMagazine) - 5, [], Deck(lesson, -3, -4), null);
                RaiseLocalEvent(range.UsedMagazine, remove);
                foreach (var (round, _) in remove.Ammo)
                {
                    if (round != null)
                        QueueDel(round);
                }

                _itemSlots.TryInsert(gear.Rifle, SharedGunSystem.MagazineSlot, range.UsedMagazine, null);
                range.Lamp = Place(lesson, "RMCAttachmentRailFlashlight", -3, -4);
                _attachments.Attach((gear.Rifle, Comp<AttachableHolderComponent>(gear.Rifle)), range.Lamp, lesson.Mob);
                _hands.TryPickupAnyHand(lesson.Mob, gear.Rifle);
                range.Cover = Spot(lesson, 0, -2);
                for (var x = -1; x <= 1; x++)
                {
                    var barricade = Place(lesson, "CMBarricadeMetal", x, -1);
                    _transform.SetLocalRotation(barricade, Angle.FromDegrees(180));
                }
                break;
            case Stage.TacticEject:
                gear.Magazines.Add(Place(lesson, MagazineId, -3, -3));
                break;
            case Stage.TacticLight:
                SetDeckLights(gear, false);
                break;
            case Stage.TacticSpot:
                range.Targets.Add(Place(lesson, "CMUOnboardingDrone", 0, 3));
                break;
            case Stage.TacticCover:
                SetDeckLights(gear, true);
                break;
            case Stage.TacticHold:
                range.Cross = _timing.CurTime;
                range.Ally = SpawnMarineTarget(lesson, -2, 1);
                _meta.SetEntityName(range.Ally, Loc.GetString("rmc-onboarding-tactics-ally"));
                break;
            case Stage.TacticFallBack:
                range.Fallback = Spot(lesson, 0, -5);
                break;
            case Stage.TacticGroup:
                range.Leader = SpawnMarineTarget(lesson, 2, -6);
                _meta.SetEntityName(range.Leader, Loc.GetString("rmc-onboarding-team-lead"));
                break;
            case Stage.TacticDefend:
                range.Targets.Clear();
                range.Targets.Add(Place(lesson, "CMUOnboardingDrone", -1, 2));
                range.Targets.Add(Place(lesson, "CMUOnboardingDrone", 1, 3));
                break;
        }
    }

    private bool AtFiringPoint(Lesson lesson) => lesson.Stage switch
    {
        Stage.TacticMoving => Near(lesson, lesson.Range.Cover, 1.15f),
        Stage.TacticDefend => Near(lesson, lesson.Range.Leader, 2.45f),
        _ => false,
    };

    private bool Illuminated(Lesson lesson) =>
        TryComp(lesson.Range.Lamp, out AttachableToggleableComponent? light) && light.Active &&
        _attachments.TryGetHolder(lesson.Range.Lamp, out var holder) && holder == lesson.Gear.Rifle &&
        _hands.GetActiveItem(lesson.Mob) == holder;

    private void UpdateTactics(Lesson lesson)
    {
        var range = lesson.Range;
        var gear = lesson.Gear;
        if (lesson.Stage is not (Stage.TacticKit or Stage.TacticInspect or Stage.TacticEject or Stage.TacticFinish) &&
            !gear.Magazines.Any(m => !TerminatingOrDeleted(m) && _guns.GetAmmoCount(m) > 0) && !Loaded(gear))
        {
            // Missing every shot never strands a student. Replenish at their current position.
            var replacement = SpawnAtPosition(MagazineId, _transform.GetMoverCoordinates(lesson.Mob));
            Mark(lesson, replacement);
            gear.Magazines.Add(replacement);
        }

        var elapsed = (float) (_timing.CurTime - lesson.StepStarted).TotalSeconds;
        switch (lesson.Stage)
        {
            case Stage.TacticMoving:
                MoveTarget(lesson, range.Targets[0], 1.8f * MathF.Sin(elapsed * 1.2f), 3);
                break;
            case Stage.TacticHold:
                var crossing = (float) (_timing.CurTime - range.Cross).TotalSeconds;
                MoveTarget(lesson, range.Ally, -2.35f + Math.Min(1, crossing / 5) * 4.7f, 1);
                break;
            case Stage.TacticDefend:
                for (var i = 0; i < range.Targets.Count; i++)
                {
                    var target = range.Targets[i];
                    if (!_mobState.IsDead(target))
                    {
                        var x = (i == 0 ? -1 : 1) + MathF.Sin(elapsed * 0.9f + i) * 0.6f;
                        MoveTarget(lesson, target, x, Math.Max(0, 2 + i - elapsed * 0.32f));
                    }
                }
                break;
        }
    }

    private void MoveTarget(Lesson lesson, EntityUid target, float x, float y)
    {
        _transform.SetCoordinates(target, Deck(lesson, 0, 0).Offset(new Vector2(x, y)));
    }

    private bool CheckTactics(Lesson lesson)
    {
        var range = lesson.Range;
        var gear = lesson.Gear;
        return lesson.Stage switch
        {
            Stage.TacticInspect => range.Inspected,
            Stage.TacticEject => _itemSlots.GetItemOrNull(gear.Rifle, SharedGunSystem.MagazineSlot) != range.UsedMagazine,
            Stage.TacticLoad => Loaded(gear),
            Stage.TacticMode => Comp<GunComponent>(gear.Rifle).SelectedMode == SelectiveFire.SemiAuto,
            Stage.TacticLight => Illuminated(lesson),
            Stage.TacticSpot => Illuminated(lesson) && Near(lesson, range.Targets[0], 6.7f) &&
                                At(lesson, 0, -3, 1.55f),
            Stage.TacticCover => Wielded(lesson) && Loaded(gear) && _combat.IsInCombatMode(lesson.Mob) &&
                                 Near(lesson, range.Cover, 1.15f),
            Stage.TacticMoving or Stage.TacticDefend => range.Targets.All(t => _mobState.IsDead(t)),
            Stage.TacticHold => _timing.CurTime - range.Cross >= TimeSpan.FromSeconds(5.5) &&
                                ExplanationElapsed(lesson, 5),
            Stage.TacticFallBack => Near(lesson, range.Fallback, 0.9f),
            Stage.TacticGroup => Near(lesson, range.Leader, 1.55f),
            _ => false,
        };
    }

    private Guidance TacticsGuidance(Lesson lesson)
    {
        var gear = lesson.Gear;
        var range = lesson.Range;
        var rifle = gear.Rifle;
        if (lesson.Stage == Stage.TacticFinish)
        {
            return new(Focus: Focus.Objective, Status: Loc.GetString("rmc-onboarding-tactics-score",
                ("shots", range.Shots), ("hits", range.Hits), ("errors", range.CeaseFireErrors)));
        }

        if (lesson.Stage == Stage.TacticHold)
            return new(range.Ally, range.CeaseFireErrors == 0 ? null : "rmc-onboarding-tactics-retry", Focus.Combat);
        if (lesson.Stage == Stage.TacticFallBack)
            return new(range.Fallback);
        if (lesson.Stage == Stage.TacticGroup)
            return new(range.Leader);
        if (!_hands.IsHolding(lesson.Mob, rifle))
            return new(rifle, "rmc-onboarding-take-rifle", Focus.Item);

        if (lesson.Stage == Stage.TacticKit)
            return new(rifle, Focus: Focus.Ammunition);
        if (lesson.Stage == Stage.TacticInspect)
            return new(rifle, Focus: Focus.Item);
        if (lesson.Stage == Stage.TacticEject || !Loaded(gear) &&
            _itemSlots.GetItemOrNull(rifle, SharedGunSystem.MagazineSlot) != null)
            return new(rifle, "rmc-onboarding-tactics-eject", Focus.Item);
        if (!Loaded(gear))
        {
            if (_hands.IsHolding(lesson.Mob, range.UsedMagazine))
                return new(range.UsedMagazine, "rmc-onboarding-tactics-drop", Focus.Item);

            var magazine = gear.Magazines.FirstOrDefault(m => !TerminatingOrDeleted(m) && _guns.GetAmmoCount(m) > 0);
            if (magazine.Valid && !_hands.IsHolding(lesson.Mob, magazine))
                return new(magazine, "rmc-onboarding-take-magazine", Focus.Item);
            return new(rifle, "rmc-onboarding-load", Focus.Item);
        }

        if (_hands.GetActiveItem(lesson.Mob) != rifle)
            return new(rifle, "rmc-onboarding-tactics-select", Focus.Item);
        if (lesson.Stage == Stage.TacticMode)
            return new(rifle, Focus: Focus.FireMode);
        if (lesson.Stage is Stage.TacticLight or Stage.TacticSpot && !Illuminated(lesson))
        {
            if (!_attachments.TryGetHolder(range.Lamp, out var holder) || holder != rifle)
                return new(range.Lamp, "rmc-onboarding-tactics-lost", Focus.Item);

            var action = Comp<AttachableToggleableComponent>(range.Lamp).ActionId;
            return new(rifle, "rmc-onboarding-tactics-light", Focus.Action, action);
        }

        if (lesson.Stage == Stage.TacticSpot)
            return new(range.Targets[0]);
        if (lesson.Stage == Stage.TacticCover && !Near(lesson, range.Cover, 1.15f))
            return new(range.Cover);
        if (!Wielded(lesson))
            return new(rifle, "rmc-onboarding-wield", Focus.Item);
        if (!_combat.IsInCombatMode(lesson.Mob))
            return new(rifle, "rmc-onboarding-enable-combat", Focus.Combat);

        if (lesson.Stage is Stage.TacticMoving or Stage.TacticDefend)
        {
            if (!AtFiringPoint(lesson))
                return lesson.Stage == Stage.TacticMoving
                    ? new(range.Cover, "rmc-onboarding-tactics-back")
                    : new(range.Leader, "rmc-onboarding-tactics-rejoin");

            var next = range.Targets.FirstOrDefault(t => !_mobState.IsDead(t));
            if (next.Valid)
                return new(next, Status: Loc.GetString("rmc-onboarding-tactics-count",
                    ("down", range.Targets.Count(t => _mobState.IsDead(t))), ("total", range.Targets.Count)));
        }

        return new(Focus: Focus.Objective);
    }
}
