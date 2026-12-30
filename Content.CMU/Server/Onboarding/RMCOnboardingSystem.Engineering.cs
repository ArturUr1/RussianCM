using Content.Server.CMU14.Fob;
using Content.Server.Construction.Components;
using Content.Shared._RMC14.Barricade.Components;
using Content.Shared._RMC14.Construction;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.CMU14.Fob;
using Content.Shared.Construction.Components;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private CMUFobReserveSystem _reserve = default!;
    [Dependency] private CMUFobMapSystem _fobMap = default!;
    [Dependency] private CMUFobInteractionSystem _controls = default!;

    private const string FenceRecipe = "AU14BarricadeMetalRecipe";
    private const string GateRecipe = "AU14BarricadeMetalDoorRecipe";

    private sealed class Fortification
    {
        public EntityUid Steel;
        public EntityUid Wire;
        public EntityUid Barrier;
        public EntityUid Right;
        public EntityUid Gate;
        public EntityUid Mark;
        public EntityUid Obstruction;
        public EntityUid Wrench;
        public EntityUid Driver;
        public EntityUid PryBar;
        public EntityUid Welder;
        public EntityUid Bank;
        public EntityUid Sensor;
        public EntityUid Generator;
        public EntityUid Console;
        public EntityUid Platform;
        public EntityUid Damaged;
        public EntityUid Attacker;
        public bool Started;
        public bool ApplyingDamage;
        public bool FirstWave;
        public TimeSpan? NextAttack;
    }

    private void InitializeEngineering()
    {
        SubscribeLocalEvent<RMCConstructionAttemptEvent>(OnTrainingBuild);
        SubscribeLocalEvent<RMCTrainingAssetComponent, UnanchorAttemptEvent>(OnSectionUnanchor);
    }

    private void OnSectionUnanchor(EntityUid section, RMCTrainingAssetComponent asset, UnanchorAttemptEvent args)
    {
        if (!_sessions.TryGetValue(asset.User, out var lesson) || lesson.Track != RMCOnboardingTrack.Engineering)
            return;

        var works = lesson.Works;
        if (section != works.Barrier && section != works.Right && section != works.Gate &&
            (section != works.Obstruction || lesson.Stage is Stage.EngineerUnbolt or Stage.EngineerRemove))
            return;

        args.Cancel();
        args.FailMessage = Loc.GetString("rmc-onboarding-engineer-keep");
    }

    private void OnTrainingBuild(ref RMCConstructionAttemptEvent args)
    {
        if (args.Cancelled || !TryComp(args.User, out RMCTrainingActorComponent? trainee) ||
            !_sessions.TryGetValue(trainee.User, out var lesson) || lesson.Mob != args.User ||
            lesson.Track != RMCOnboardingTrack.Engineering)
            return;

        var x = lesson.Stage switch
        {
            Stage.EngineerMenu or Stage.EngineerLine => -1,
            Stage.EngineerAnchor => 1,
            Stage.EngineerGate => 0,
            _ => (int?) null,
        };
        var expected = lesson.Stage == Stage.EngineerGate ? GateRecipe : FenceRecipe;
        if (x != null && args.Prototype.ID == expected && args.Facing == Direction.North &&
            args.Location.EntityId == lesson.Grid &&
            _transform.InRange(args.Location, Deck(lesson, x.Value, 0), 0.6f))
        {
            lesson.Works.Started = true;
            return;
        }

        args.Cancelled = true;
        args.ClearGhost = true;
        args.Popup = Loc.GetString("rmc-onboarding-engineer-place");
    }

    private void EnterEngineering(Lesson lesson)
    {
        var works = lesson.Works;
        switch (lesson.Stage)
        {
            case Stage.EngineerKit:
                DressMarine(lesson, lesson.Mob);
                _skills.SetSkill(lesson.Mob, "RMCSkillConstruction", 3);
                _skills.SetSkill(lesson.Mob, "RMCSkillEngineer", 2);
                works.Steel = Place(lesson, "CMSheetMetal", 0, -1);
                works.Wrench = Place(lesson, "CMWrench", -2, -2);
                works.Driver = Place(lesson, "CMScrewdriver", -3, -1);
                works.PryBar = Place(lesson, "CMCrowbar", -3, -3);
                works.Obstruction = Place(lesson, "AU14BarricadeMetal", -4, -2);
                _transform.SetLocalRotation(works.Obstruction, Angle.FromDegrees(90));
                break;
            case Stage.EngineerMenu:
                works.Mark = Spot(lesson, -1, 0);
                break;
            case Stage.EngineerAnchor:
                works.Barrier = AnchoredAt(lesson, -1, 0, "AU14BarricadeMetal");
                Mark(lesson, works.Barrier);
                works.Mark = Spot(lesson, 1, 0);
                break;
            case Stage.EngineerWire:
                works.Right = AnchoredAt(lesson, 1, 0, "AU14BarricadeMetal");
                Mark(lesson, works.Right);
                works.Wire = Place(lesson, "BarbedWire1", -1, -1);
                break;
            case Stage.EngineerGate:
                works.Mark = Spot(lesson, 0, 0);
                break;
            case Stage.EngineerOpen:
                works.Gate = AnchoredAt(lesson, 0, 0, "AU14BarricadeMetalDoor");
                Mark(lesson, works.Gate);
                break;
            case Stage.EngineerRepair:
                works.Welder = Place(lesson, "CMWelder", 1, -1);
                DamageFence(lesson, works.Right);
                break;
            case Stage.EngineerClear:
                var lower = _transform.ToMapCoordinates(Deck(lesson, -8, -4)).Position;
                var upper = _transform.ToMapCoordinates(Deck(lesson, -5, 0)).Position;
                works.Bank = _reserve.CreateTrainingNetwork(lesson.Mob,
                    new Box2(lower.X - 0.5f, lower.Y - 0.5f, upper.X + 0.5f, upper.Y + 0.5f));
                works.Sensor = Place(lesson, "CMUFobSensor", -5, -2);
                break;
            case Stage.EngineerGenerator:
                // The generator needs a power loader. The delivery crew left it on the blue pad.
                works.Generator = Place(lesson, "CMUFobGenerator", 4, -3);
                break;
            case Stage.EngineerConsole:
                works.Console = Place(lesson, "CMUFobControlModule", 6, -3);
                break;
            case Stage.EngineerPlatform:
                works.Platform = Place(lesson, "CMUFobPlatformModule", 5, -1);
                break;
            case Stage.EngineerHold:
                _ui.CloseUi(works.Console, CMUFobControlUiKey.Key, lesson.Mob);
                works.Attacker = Place(lesson, "CMUOnboardingDrone", 1, 4);
                works.NextAttack = _timing.CurTime + TimeSpan.FromSeconds(4);
                break;
            case Stage.EngineerFinish:
                QueueDel(works.Attacker);
                break;
        }
    }

    private void DamageFence(Lesson lesson, EntityUid target)
    {
        lesson.Works.Damaged = target;
        lesson.Works.ApplyingDamage = true;
        try
        {
            _damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Slash"] = 100 } }, true);
        }
        finally
        {
            lesson.Works.ApplyingDamage = false;
        }
    }

    private bool FenceSound(EntityUid fence) => !TerminatingOrDeleted(fence) && Transform(fence).Anchored &&
        _damage.GetTotalDamage(fence) <= 0;

    private bool GateClosed(Fortification works) => TryComp(works.Gate, out DoorComponent? door)
        && door.State == DoorState.Closed && Transform(works.Gate).Anchored;

    private void UpdateEngineering(Lesson lesson)
    {
        var works = lesson.Works;
        if (lesson.Stage == Stage.EngineerHold && works.NextAttack is { } time)
        {
            var until = (float) (time - _timing.CurTime).TotalSeconds;
            var x = works.FirstWave ? -1 : 1;
            MoveTarget(lesson, works.Attacker, x, 0.9f + Math.Clamp(until, 0, 3.5f));
            if (until <= 0)
            {
                DamageFence(lesson, works.FirstWave ? works.Barrier : works.Right);
                works.NextAttack = null;
            }
        }
        else if (lesson.Stage == Stage.EngineerHold && !works.FirstWave && FenceSound(works.Right))
        {
            works.FirstWave = true;
            works.NextAttack = _timing.CurTime + TimeSpan.FromSeconds(4);
            MoveTarget(lesson, works.Attacker, -1, 4);
        }
    }

    private bool CheckEngineering(Lesson lesson)
    {
        var works = lesson.Works;
        switch (lesson.Stage)
        {
            case Stage.EngineerKit:
                return _hands.IsHolding(lesson.Mob, works.Steel);
            case Stage.EngineerMenu:
                return works.Started;
            case Stage.EngineerLine:
                return AnchoredAt(lesson, -1, 0, "AU14BarricadeMetal").Valid;
            case Stage.EngineerAnchor:
                return AnchoredAt(lesson, 1, 0, "AU14BarricadeMetal").Valid;
            case Stage.EngineerWire:
                return TryComp(works.Barrier, out BarbedComponent? barbed) && barbed.IsBarbed;
            case Stage.EngineerGate:
                return AnchoredAt(lesson, 0, 0, "AU14BarricadeMetalDoor").Valid;
            case Stage.EngineerOpen:
                return Comp<DoorComponent>(works.Gate).State == DoorState.Open;
            case Stage.EngineerClose:
                return GateClosed(works);
            case Stage.EngineerRepair:
                return FenceSound(works.Right);
            case Stage.EngineerUnbolt:
                return !Transform(works.Obstruction).Anchored;
            case Stage.EngineerRemove:
                return TerminatingOrDeleted(works.Obstruction);
            case Stage.EngineerClear:
                return !_containers.IsEntityInContainer(works.Sensor) &&
                       _fobMap.CanPlaceUtility(works.Bank, _transform.GetWorldPosition(works.Sensor));
            case Stage.EngineerGenerator:
                return Comp<CMUFobEquipmentComponent>(works.Generator).Deployed;
            case Stage.EngineerCharge:
                return Comp<CMUFobEquipmentComponent>(works.Generator).Spent;
            case Stage.EngineerConsole:
                return _controls.TryBindControl((works.Console, Comp<CMUFobControlComponent>(works.Console)), out var control)
                    && control.Owner == works.Bank;
            case Stage.EngineerReserve:
                return _ui.IsUiOpen(works.Console, CMUFobControlUiKey.Key, lesson.Mob) ||
                       _reserve.IsActive((works.Bank, Comp<CMUFobNetworkComponent>(works.Bank)));
            case Stage.EngineerPlatform:
                return Transform(works.Platform).Anchored && Comp<CMUFobGunMountComponent>(works.Platform).Network == works.Bank;
            case Stage.EngineerPower:
                return _controls.HasOperationalControl(works.Bank) && Transform(works.Platform).Anchored &&
                       _reserve.IsActive((works.Bank, Comp<CMUFobNetworkComponent>(works.Bank)));
            case Stage.EngineerHold:
                return works.FirstWave && works.NextAttack == null && FenceSound(works.Barrier) && FenceSound(works.Right) &&
                       GateClosed(works);
            default:
                return false;
        }
    }

    private Guidance BuildFence(Lesson lesson, string recipe)
    {
        var works = lesson.Works;
        if (!_hands.IsHolding(lesson.Mob, works.Steel))
            return new(works.Steel, "rmc-onboarding-engineer-steel", Focus.Item);
        if (_hands.GetActiveItem(lesson.Mob) != works.Steel)
            return new(works.Steel, "rmc-onboarding-engineer-select", Focus.Item);
        return new(works.Mark, Focus: Focus.Construction, Element: recipe);
    }

    private Guidance ApplyTool(Lesson lesson, EntityUid tool, EntityUid target, string detail)
    {
        if (!_hands.IsHolding(lesson.Mob, tool))
            return new(tool, detail, Focus.Item);
        if (_hands.GetActiveItem(lesson.Mob) != tool)
            return new(tool, "rmc-onboarding-engineer-select", Focus.Item);
        return new(target);
    }

    private Guidance EngineeringGuidance(Lesson lesson)
    {
        var works = lesson.Works;
        switch (lesson.Stage)
        {
            case Stage.EngineerKit:
                return new(works.Steel, Focus: Focus.Item);
            case Stage.EngineerMenu:
            case Stage.EngineerLine:
            case Stage.EngineerAnchor:
                return BuildFence(lesson, FenceRecipe);
            case Stage.EngineerWire:
                return ApplyTool(lesson, works.Wire, works.Barrier, "rmc-onboarding-engineer-barbs");
            case Stage.EngineerGate:
                return BuildFence(lesson, GateRecipe);
            case Stage.EngineerOpen:
            case Stage.EngineerClose:
                return new(works.Gate);
            case Stage.EngineerRepair:
                return ApplyTool(lesson, works.Welder, works.Right, "rmc-onboarding-engineer-weld");
            case Stage.EngineerUnbolt:
                return ApplyTool(lesson, works.Wrench, works.Obstruction, "rmc-onboarding-engineer-wrench");
            case Stage.EngineerRemove:
                if (Transform(works.Obstruction).Anchored)
                    return ApplyTool(lesson, works.Wrench, works.Obstruction, "rmc-onboarding-engineer-wrench");
                return TryComp(works.Obstruction, out ConstructionComponent? construction) && construction.StepIndex > 0
                    ? ApplyTool(lesson, works.PryBar, works.Obstruction, "rmc-onboarding-engineer-crowbar")
                    : ApplyTool(lesson, works.Driver, works.Obstruction, "rmc-onboarding-engineer-driver");
            case Stage.EngineerClear:
                return new(works.Sensor, Focus: Focus.Item);
            case Stage.EngineerGenerator:
                return ApplyTool(lesson, works.Wrench, works.Generator, "rmc-onboarding-engineer-wrench");
            case Stage.EngineerCharge:
                return new(works.Generator);
            case Stage.EngineerConsole:
                return ApplyTool(lesson, works.Wrench, works.Console, "rmc-onboarding-engineer-wrench");
            case Stage.EngineerPlatform:
                return ApplyTool(lesson, works.Wrench, works.Platform, "rmc-onboarding-engineer-wrench");
            case Stage.EngineerReserve:
            case Stage.EngineerPower:
                if (!Transform(works.Platform).Anchored)
                    return ApplyTool(lesson, works.Wrench, works.Platform, "rmc-onboarding-engineer-wrench");
                if (!Transform(works.Console).Anchored)
                    return ApplyTool(lesson, works.Wrench, works.Console, "rmc-onboarding-engineer-wrench");
                return new(works.Console, Focus: Focus.Construction, Element: "CMUFobControl");
            case Stage.EngineerHold:
                if (!GateClosed(works))
                    return new(works.Gate, "rmc-onboarding-engineer-shut");
                if (works.NextAttack != null)
                    return new(works.Attacker, "rmc-onboarding-engineer-approach");
                return ApplyTool(lesson, works.Welder, works.Damaged, "rmc-onboarding-engineer-weld");
            default:
                return new(Focus: Focus.Objective);
        }
    }
}
