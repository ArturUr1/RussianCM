using System.Linq;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.Actions.Events;
using Content.Shared.Damage;
using Content.Shared.Projectiles;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private XenoEvolutionSystem _evolution = default!;
    [Dependency] private SharedXenoPheromonesSystem _pheromones = default!;

    private enum DrillGoal : byte
    {
        Perform,
        Leap,
        Spit,
        Sweep,
        Weeds,
        Wall,
    }

    private sealed record Maneuver(string Key, string Ability, DrillGoal Goal = DrillGoal.Perform);
    private sealed record CasteDrill(string Form, Maneuver Open, Maneuver Follow)
    {
        public readonly Step First = new(Stage.CasteFirst, Open.Key);
        public readonly Step Second = new(Stage.CasteSecond, Follow.Key);
    }

    // The evolution menu shows familiar round prototypes. Only their isolated training counterparts can spawn.
    private static readonly Dictionary<EntProtoId, string> NurseryForms = new()
    {
        ["CMXenoDrone"] = "CMUOnboardingPlayerDrone",
        ["CMXenoDefender"] = "CMUOnboardingDefender",
        ["CMXenoSentinel"] = "CMUOnboardingSentinel",
        ["CMXenoRunner"] = "CMUOnboardingRunner",
    };

    private static readonly Dictionary<EntProtoId, CasteDrill> CasteDrills = new()
    {
        ["CMXenoRunner"] = new("CMUOnboardingRunner",
            new("castes-hide", "ActionXenoHide"),
            new("castes-leap", "ActionXenoLeap", DrillGoal.Leap)),
        ["CMXenoDefender"] = new("CMUOnboardingDefender",
            new("castes-crest", "ActionXenoToggleCrest"),
            new("castes-sweep", "ActionXenoTailSweep", DrillGoal.Sweep)),
        ["CMXenoSentinel"] = new("CMUOnboardingSentinel",
            new("castes-slow", "ActionXenoSlowingSpit", DrillGoal.Spit),
            new("castes-scatter", "ActionXenoScatteredSpit", DrillGoal.Spit)),
        ["CMXenoWarrior"] = new("CMUOnboardingWarrior",
            new("castes-punch", "ActionXenoPunch"),
            new("castes-fling", "ActionXenoFling")),
        ["CMXenoLurker"] = new("CMUOnboardingLurker",
            new("castes-cloak", "ActionXenoTurnInvisible"),
            new("castes-pounce", "ActionXenoPounce", DrillGoal.Leap)),
        ["CMXenoSpitter"] = new("CMUOnboardingSpitter",
            new("castes-charge", "ActionXenoChargeSpit"),
            new("castes-acid", "ActionXenoSpit", DrillGoal.Spit)),
        ["CMXenoHivelord"] = new("CMUOnboardingHivelord",
            new("castes-weeds", WeedsId, DrillGoal.Weeds),
            new("castes-wall", "ActionXenoSecreteStructure", DrillGoal.Wall)),
    };

    private sealed class Sortie
    {
        public EntityUid Queen;
        public EntityUid Nursery;
        public EntityUid Scent;
        public EntityUid Assembly;
        public EntityUid Refuge;
        public EntityUid Target;
        public EntityUid CurrentAction;
        public EntProtoId? Selected;
        public CasteDrill? Caste;
        public bool Heard;
        public bool Performed;
        public bool Hit;
        public Maneuver? Exercise(Stage stage) => stage switch
        {
            Stage.CasteFirst => Caste?.Open,
            Stage.CasteSecond => Caste?.Follow,
            _ => null,
        };
    }

    private void InitializeCastes()
    {
        SubscribeLocalEvent<RMCTrainingAssetComponent, ActionAttemptEvent>(OnFoundationAttempt);
        SubscribeLocalEvent<RMCTrainingActorComponent, Content.Shared._RMC14.Xenonids.Construction.Events.XenoSecreteStructureAttemptEvent>(OnWallAttempt);
        SubscribeLocalEvent<RMCTrainingAssetComponent, ActionPerformedEvent>(OnManeuver);
        SubscribeLocalEvent<RMCTrainingActorComponent, XenoLeapHitEvent>(OnPracticeLeap);
        SubscribeLocalEvent<RMCTrainingAssetComponent, ProjectileHitTargetEvent>(OnPracticeProjectile);
    }

    private void OnExerciseEvolve(Entity<RMCTrainingActorComponent> larva, ref CMUTrainingEvolutionEvent args)
    {
        if (!_sessions.TryGetValue(larva.Comp.User, out var lesson) || lesson.Mob != larva.Owner ||
            lesson.Sortie.Selected != null || lesson.Player.AttachedEntity != larva.Owner)
            return;

        if (lesson.Stage is Stage.HiveMenu or Stage.HiveChoice && NurseryForms.ContainsKey(args.Choice) &&
            Near(lesson, lesson.Sortie.Nursery, 1.65f) && _weeds.IsOnFriendlyWeeds(larva.Owner))
        {
            lesson.Sortie.Selected = args.Choice;
        }
        else if (lesson.Stage == Stage.CastePick && CasteDrills.TryGetValue(args.Choice, out var drill))
        {
            lesson.Sortie.Selected = args.Choice;
            lesson.Sortie.Caste = drill;
        }
    }

    private void OfferEvolution(Lesson lesson, IEnumerable<EntProtoId> choices)
    {
        _evolution.CMUPrepareTrainingEvolution((lesson.Mob, Comp<CMUTrainingLarvaComponent>(lesson.Mob)), choices.ToList());
    }

    // Delay the transfer until the UI message has been processed and the menu has closed.
    private void Mature(Lesson lesson, string prototype)
    {
        var old = lesson.Mob;
        var body = SpawnIsolatedXeno(lesson, prototype, _transform.GetMoverCoordinates(old), true);
        _hive.SetHive(body, lesson.Xeno.Hive);
        EnsureComp<XenoEvolutionTransferComponent>(old);
        EnsureComp<XenoEvolutionTransferComponent>(body);
        lesson.Mob = body;
        _mind.TransferTo(lesson.Mind, body);
        RemCompDeferred<XenoEvolutionTransferComponent>(body);
        QueueDel(old);
        _plasma.RegenPlasma(body, 500);
        _weeds.UpdateQueued(body);
    }

    private EntityUid WeedBed(Lesson lesson, int x, int y)
    {
        var node = Place(lesson, "XenoHiveWeedsSource", x, y);
        _hive.SetHive(node, lesson.Xeno.Hive);
        return node;
    }

    private void EnterHiveLife(Lesson lesson)
    {
        var hive = lesson.Sortie;
        switch (lesson.Stage)
        {
            case Stage.HiveBirth:
                hive.Queen = Place(lesson, "CMUOnboardingQueen", -3, 2);
                hive.Nursery = WeedBed(lesson, 2, 2);
                WeedBed(lesson, -3, 1);
                hive.Assembly = Spot(lesson, 4, -3);
                break;
            case Stage.HiveMenu:
                OfferEvolution(lesson, NurseryForms.Keys);
                break;
            case Stage.HiveMature:
                Mature(lesson, NurseryForms[hive.Selected!.Value]);
                break;
            case Stage.HiveScent:
                hive.Scent = Place(lesson, "CMUOnboardingScent", 4, 0);
                _hive.SetHive(hive.Scent, lesson.Xeno.Hive);
                _pheromones.TryActivatePheromonesObject(hive.Scent);
                break;
        }
    }

    private bool InNursery(Lesson lesson) =>
        Near(lesson, lesson.Sortie.Nursery, 1.25f) && _weeds.IsOnFriendlyWeeds(lesson.Mob);

    private bool CheckHiveLife(Lesson lesson)
    {
        var hive = lesson.Sortie;
        return lesson.Stage switch
        {
            Stage.HiveQueen or Stage.HiveReturn => Near(lesson, hive.Queen, 1.7f),
            Stage.HiveMessage => hive.Heard,
            Stage.HiveNursery => InNursery(lesson),
            Stage.HiveMenu => hive.Selected != null || InNursery(lesson) &&
                _ui.IsUiOpen(lesson.Mob, XenoEvolutionUIKey.Key, lesson.Mob),
            Stage.HiveChoice => hive.Selected != null,
            Stage.HiveScent => Near(lesson, hive.Scent, 1.5f) && HasComp<XenoRecoveryPheromonesComponent>(lesson.Mob),
            Stage.HiveGather => Near(lesson, hive.Assembly, 1.1f),
            _ => false,
        };
    }

    private Guidance HiveLifeGuidance(Lesson lesson)
    {
        var hive = lesson.Sortie;
        return lesson.Stage switch
        {
            Stage.HiveQueen => new(hive.Queen, Focus: Focus.Alert, Element: "XenoNightVision"),
            Stage.HiveReturn => new(hive.Queen),
            Stage.HiveStatus => new(Focus: Focus.Alert, Element: "XenoHealth"),
            Stage.HiveMessage => new(Focus: Focus.Radio),
            Stage.HiveReply or Stage.HiveOrder => new(hive.Queen, Focus: Focus.Objective),
            Stage.HiveNursery => new(hive.Nursery),
            Stage.HiveMenu or Stage.HiveChoice when !InNursery(lesson) =>
                new(hive.Nursery, "rmc-onboarding-hive-return-nursery"),
            Stage.HiveMenu or Stage.HiveChoice => new(Focus: Focus.Evolution, Element: "ActionXenoEvolve"),
            Stage.HiveMature => new(Focus: Focus.Alert, Element: "XenoPlasma"),
            Stage.HiveScent => new(hive.Scent),
            Stage.HiveGather => new(hive.Assembly),
            _ => new(Focus: Focus.Objective),
        };
    }
}
