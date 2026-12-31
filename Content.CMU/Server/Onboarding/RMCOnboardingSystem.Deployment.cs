using System.Numerics;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Tracker;
using Content.Shared.Alert;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

[ByRefEvent]
internal record struct CMUTrainingSignalEvent(string Channel)
{
    public string? MessageKey;
}

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private TrackerSystem _tracker = default!;

    private const string SquadArrow = "CMUSquadLeaderTrackerAlpha";
    private const string TeamArrow = "SquadTrackerAlpha";
    private const string AlphaRadio = "radioGovforAlpha";

    private sealed class Landing
    {
        public EntityUid Headset;
        public EntityUid Leader;
        public EntityUid Team;
        public EntityUid Briefing;
        public EntityUid Hangar;
        public EntityUid Seat;
        public EntityUid Ramp;
        public EntityUid Pad;
        public bool Called;
        public bool Tracking;
        public TimeSpan? Takeoff;
    }

    private void InitializeExercises()
    {
        SubscribeLocalEvent<RMCTrainingActorComponent, CMUTrainingSignalEvent>(OnExerciseRadio);
        SubscribeLocalEvent<RMCTrainingAssetComponent, RadioReceiveAttemptEvent>(OnExerciseReceive);
        SubscribeLocalEvent<RMCTrainingActorComponent, CMUTrainingEvolutionEvent>(OnExerciseEvolve);
        InitializeEngineering();
        InitializeRange();
        InitializeCastes();
    }

    // Only the headset shell and the standard channel picker belong to this drill.
    // Live transmissions must not reach it, even on an already running round.
    private static void OnExerciseReceive(Entity<RMCTrainingAssetComponent> receiver, ref RadioReceiveAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnExerciseRadio(Entity<RMCTrainingActorComponent> trainee, ref CMUTrainingSignalEvent args)
    {
        if (!_sessions.TryGetValue(trainee.Comp.User, out var lesson) || lesson.Mob != trainee.Owner)
            return;

        if (lesson.Track is RMCOnboardingTrack.HiveLife or RMCOnboardingTrack.CombatCastes &&
            args.Channel == SharedChatSystem.HivemindChannel.Id)
        {
            if (lesson.Stage == Stage.HiveMessage)
                lesson.Sortie.Heard = true;
            args.MessageKey = "rmc-onboarding-chat-hive";
        }

        if (lesson.Track != RMCOnboardingTrack.Deployment || !OnFrequency(lesson))
            return;

        if (args.Channel != AlphaRadio)
        {
            _chat.DispatchServerMessage(lesson.Player, Loc.GetString("rmc-onboarding-wrong-channel"));
            return;
        }

        args.MessageKey = "rmc-onboarding-chat-alpha";
        if (lesson.Stage == Stage.DeployReady ||
            lesson.Stage == Stage.DeployReport && Near(lesson, lesson.Landing.Team, 2.2f))
            lesson.Landing.Called = true;
    }

    private bool OnFrequency(Lesson lesson) =>
        Wearing(lesson, lesson.Landing.Headset, "ears") &&
        TryComp(lesson.Landing.Headset, out HeadsetComponent? headset) && headset.Enabled &&
        TryComp(lesson.Landing.Headset, out EncryptionKeyHolderComponent? keys) &&
        keys.Channels.Contains(AlphaRadio);

    private bool Near(Lesson lesson, EntityUid target, float radius = 1.4f) =>
        target.Valid && !TerminatingOrDeleted(target) && Transform(target).MapID == Transform(lesson.Mob).MapID &&
        Vector2.DistanceSquared(_transform.GetWorldPosition(lesson.Mob), _transform.GetWorldPosition(target)) <= radius * radius;

    private bool At(Lesson lesson, int x, int y, float radius = 0.85f) =>
        Vector2.DistanceSquared(_transform.GetWorldPosition(lesson.Mob),
            _transform.ToMapCoordinates(Deck(lesson, x, y)).Position) <= radius * radius;

    // A transform is enough for the student's private world-space arrow. No physical obstruction.
    private EntityUid Spot(Lesson lesson, int x, int y) => SpawnAtPosition(null, Deck(lesson, x, y));

    private void DressMarine(Lesson lesson, EntityUid mob)
    {
        Dress(lesson, mob, "AU14CamoUSCMFatigues", "jumpsuit");
        Dress(lesson, mob, "CMBootsBlack", "shoes");
        Dress(lesson, mob, "CMHandsBlackMarine", "gloves");
        Dress(lesson, mob, "AU14CamoM10Helmet", "head");
        Dress(lesson, mob, "AU14CamoArmorM3Smooth", "outerClothing");
    }

    private void EnterDeployment(Lesson lesson)
    {
        var trip = lesson.Landing;
        switch (lesson.Stage)
        {
            case Stage.DeployRoster:
                DressMarine(lesson, lesson.Mob);
                trip.Leader = SpawnMarineTarget(lesson, -8, -1);
                trip.Team = SpawnMarineTarget(lesson, -10, 4);
                _meta.SetEntityName(trip.Leader, Loc.GetString("rmc-onboarding-squad-lead"));
                _meta.SetEntityName(trip.Team, Loc.GetString("rmc-onboarding-team-lead"));
                trip.Headset = Place(lesson, "CMUOnboardingHeadset", -11, -2);
                trip.Briefing = Spot(lesson, -6, 4);
                trip.Hangar = Spot(lesson, -5, -3);
                trip.Seat = Place(lesson, "CMSeatPassenger", -2, -2);
                trip.Ramp = Place(lesson, "CMWallMetalAlmayer", 1, -3);
                trip.Pad = Spot(lesson, 4, -3);
                break;
            case Stage.DeployLeader:
                UpdateArrows(lesson);
                break;
            case Stage.DeployOrders:
                _transform.SetCoordinates(trip.Leader, Deck(lesson, -7, 5));
                break;
            case Stage.DeployFlight:
                // Stationary simulator. Seal the carrier side before opening the colony ramp.
                Place(lesson, "CMWallMetalAlmayer", -4, -3);
                trip.Takeoff = _timing.CurTime;
                break;
            case Stage.DeployExit:
                QueueDel(trip.Ramp);
                _transform.SetCoordinates(trip.Leader, Deck(lesson, 5, 1));
                _transform.SetCoordinates(trip.Team, Deck(lesson, 12, 2));
                UpdateArrows(lesson);
                break;
            case Stage.DeployReport:
                trip.Called = false;
                break;
        }
    }

    private void UpdateArrows(Lesson lesson)
    {
        var trip = lesson.Landing;
        var user = lesson.Mob;
        if (!OnFrequency(lesson))
        {
            if (trip.Tracking)
            {
                _alerts.ClearAlert((user, null), SquadArrow);
                _alerts.ClearAlert((user, null), TeamArrow);
                trip.Tracking = false;
            }
            return;
        }

        trip.Tracking = true;
        _alerts.ShowAlert(user, SquadArrow, _tracker.GetAlertSeverity(user, _transform.GetMapCoordinates(trip.Leader)));
        _alerts.ShowAlert(user, TeamArrow, _tracker.GetAlertSeverity(user, _transform.GetMapCoordinates(trip.Team)));
    }

    private bool Seated(Lesson lesson) => CompOrNull<BuckleComponent>(lesson.Mob)?.BuckledTo == lesson.Landing.Seat;

    private void UpdateDeployment(Lesson lesson)
    {
        UpdateArrows(lesson);
        if (lesson.Stage != Stage.DeployFlight)
            return;

        if (!Seated(lesson))
            lesson.Landing.Takeoff = null;
        else
            lesson.Landing.Takeoff ??= _timing.CurTime;
    }

    private bool CheckDeployment(Lesson lesson)
    {
        var trip = lesson.Landing;
        return lesson.Stage switch
        {
            Stage.DeployHeadset => OnFrequency(lesson),
            Stage.DeployLeader => trip.Tracking && Near(lesson, trip.Leader),
            Stage.DeployTeam => trip.Tracking && Near(lesson, trip.Team),
            Stage.DeployReady or Stage.DeployReport => trip.Called,
            Stage.DeployBriefing => Near(lesson, trip.Briefing, 1.15f),
            Stage.DeployHangar => Near(lesson, trip.Hangar, 1f),
            Stage.DeployBoard => trip.Tracking && At(lesson, -2, -3, 1.42f),
            Stage.DeployBuckle => trip.Tracking && Seated(lesson),
            Stage.DeployFlight => trip.Takeoff is { } time && (_timing.CurTime - time).TotalSeconds >= 5 &&
                                  ExplanationElapsed(lesson, 5),
            Stage.DeployExit => CompOrNull<BuckleComponent>(lesson.Mob)?.Buckled == false,
            Stage.DeploySurface => Near(lesson, trip.Pad, 1.5f),
            Stage.DeployRally => trip.Tracking && Near(lesson, trip.Team, 1.5f),
            _ => false,
        };
    }

    private Guidance DeploymentGuidance(Lesson lesson)
    {
        var trip = lesson.Landing;
        if (lesson.Stage is Stage.DeployHeadset or Stage.DeployLeader or Stage.DeployTeam or Stage.DeployReady or
                Stage.DeployBoard or Stage.DeployBuckle or Stage.DeployRally or Stage.DeployReport && !OnFrequency(lesson))
        {
            if (Wearing(lesson, trip.Headset, "ears"))
                return new(trip.Headset, "rmc-onboarding-headset-off", Focus.Inventory, "ears");

            return new(trip.Headset, "rmc-onboarding-fit-headset",
                _hands.IsHolding(lesson.Mob, trip.Headset) ? Focus.Inventory : Focus.None, "ears");
        }

        return lesson.Stage switch
        {
            Stage.DeployLeader => new(trip.Leader, Focus: Focus.Alert, Element: SquadArrow),
            Stage.DeployTeam => new(trip.Team, Focus: Focus.Alert, Element: TeamArrow),
            Stage.DeployReport when !Near(lesson, trip.Team, 2.2f) =>
                new(Detail: "rmc-onboarding-report-nearby", Focus: Focus.Alert, Element: TeamArrow),
            Stage.DeployReady or Stage.DeployReport => new(Focus: Focus.Radio, Element: AlphaRadio),
            Stage.DeployBriefing => new(trip.Briefing),
            Stage.DeployOrders => new(trip.Leader, Focus: Focus.Objective),
            Stage.DeployHangar => new(trip.Hangar),
            Stage.DeployBoard => new(trip.Seat),
            Stage.DeployBuckle or Stage.DeployFlight when !Seated(lesson) =>
                new(trip.Seat, "rmc-onboarding-fasten"),
            Stage.DeployFlight or Stage.DeployExit => new(Focus: Focus.Buckled),
            Stage.DeploySurface => new(trip.Pad),
            Stage.DeployRally => new(Focus: Focus.Alert, Element: TeamArrow),
            _ => new(Focus: Focus.Objective),
        };
    }
}
