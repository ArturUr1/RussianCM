// CMU14: RuCM A.R.E.S. training.
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Systems;
using Content.Shared.Mobs.Systems;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._RMC14.Onboarding;

[RegisterComponent]
public sealed partial class RMCTrainingRoomComponent : Component;

[RegisterComponent]
public sealed partial class RMCTrainingActorComponent : Component
{
    public NetUserId User;
}

[RegisterComponent]
public sealed partial class RMCTrainingAssetComponent : Component
{
    public NetUserId User;
}

/// <summary>
/// A lesson is a temporary mind on its own map. The player remains unready in the lobby
/// for round allocation purposes. Only the server can advance a practical step.
/// </summary>
public sealed partial class RMCOnboardingSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPlayerManager _players = default!;

    private readonly RMCOnboardingSessionStore<Lesson> _sessions = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextStart = new();
    private uint _token;
    private TimeSpan _nextUpdate;

    private readonly record struct Guidance(
        EntityUid? Target = null,
        string? Detail = null,
        RMCOnboardingFocus Focus = default,
        string? Element = null,
        string? Status = null,
        TargetBodyZone? Zone = null);

    private sealed class Lesson(ICommonSession player, RMCOnboardingTrack track, bool voice, TimeSpan start)
    {
        public readonly ICommonSession Player = player;
        public readonly RMCOnboardingTrack Track = track;
        public readonly TimeSpan StartedAt = start;
        public readonly Course Course = Courses[track];
        public Step Current => Course.Steps[Index].Kind switch
        {
            Stage.CasteFirst when Sortie.Caste is { } caste => caste.First,
            Stage.CasteSecond when Sortie.Caste is { } caste => caste.Second,
            _ => Course.Steps[Index],
        };
        public Stage Stage => Current.Kind;
        public bool ExitRequested;
        public int Index;
        public uint Token;
        public Guidance Guidance;
        public TimeSpan NextRepeat;
        public TimeSpan StepStarted;
        public bool Practice => Track == RMCOnboardingTrack.Corpsman || Stage == Stage.SupplyPractice;
        public bool CanReady => Stage is Stage.WardPrep or Stage.WardRestock;
        public bool Finished => !Practice && Index + 1 == Course.StepCount;
        public MapId Map = MapId.Nullspace;
        public EntityUid Grid;
        public TrainingTower? Tower;
        public readonly Dictionary<RMCTrainingPoint, EntityUid> Points = new();
        public EntityUid Mob;
        public EntityUid Mind;
        public readonly Speech Speech = new(voice);
        public readonly Basics Basics = new();
        public readonly Equipment Gear = new();
        public readonly Medicine Medical = new();
        public readonly Xenobiology Xeno = new();
        public readonly SupplyLine Supply = new();
        public readonly Ward Triage = new();
        public readonly Landing Landing = new();
        public readonly RangeDrill Range = new();
        public readonly Fortification Works = new();
        public readonly Sortie Sortie = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RMCOnboardingRequestMenuEvent>(OnRequestMenu);
        SubscribeNetworkEvent<RMCOnboardingSelectTrackEvent>(OnSelectTrack);
        SubscribeNetworkEvent<RMCOnboardingActionEvent>(OnAction);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<RMCTrainingActorComponent, GhostAttemptEvent>(OnGhostAttempt);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        InitializeNarration();
        InitializeBasics();
        InitializeEquipment();
        InitializeMedicine();
        InitializeXenoTraining();
        InitializeSupply();
        InitializeExercises();
        InitializeTower();
    }

    public override void Shutdown()
    {
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        base.Shutdown();
    }

    private bool CanStart(ICommonSession player)
    {
        return _config.GetCVar(RMCCVars.RMCOnboardingEnabled) &&
               player.Status == SessionStatus.InGame &&
               player.AttachedEntity == null &&
               !_sessions.Contains(player.UserId) &&
               _gameTicker.PlayerGameStatuses.TryGetValue(player.UserId, out var status) &&
               status is PlayerGameStatus.NotReadyToPlay or PlayerGameStatus.ReadyToPlay;
    }

    private void OnRequestMenu(RMCOnboardingRequestMenuEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (!CanStart(player))
            return;

        var completed = GetProgress(player.UserId);
        var tracks = Array.ConvertAll(Array.FindAll(RMCOnboardingTracks.Default, CourseEnabled),
            track => new RMCOnboardingTrackStatus(track, completed.Contains(track), Courses[track].StepCount));
        var ready = _gameTicker.PlayerGameStatuses[player.UserId] == PlayerGameStatus.ReadyToPlay;
        RaiseNetworkEvent(new RMCOnboardingOfferEvent(tracks, ready), player.Channel);
    }

    private void OnSelectTrack(RMCOnboardingSelectTrackEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (!CanStart(player) || !Courses.ContainsKey(ev.Track) || !CourseEnabled(ev.Track))
            return;

        if (_nextStart.TryGetValue(player.UserId, out var next) && _timing.RealTime < next)
        {
            _chat.DispatchServerMessage(player, Loc.GetString("rmc-onboarding-wait"));
            return;
        }

        StartLesson(player, ev.Track, ev.Voice);
    }

    private void StartLesson(ICommonSession player, RMCOnboardingTrack track, bool voice, bool restarting = false)
    {
        var lesson = new Lesson(player, track, voice, _timing.CurTime);
        var capacity = _config.GetCVar(RMCCVars.RMCOnboardingMaxSessions);
        if (_sessions.TryAdd(player.UserId, lesson, capacity) != RMCOnboardingStartResult.Added)
        {
            if (restarting)
                _gameTicker.ReturnPlayerToLobby(player);
            _chat.DispatchServerMessage(player, Loc.GetString("rmc-onboarding-capacity"));
            return;
        }

        _nextStart[player.UserId] = _timing.RealTime + TimeSpan.FromSeconds(1);
        try
        {
            SpawnRoom(lesson);
            _gameTicker.ToggleReady(player, false);
            RaiseNetworkEvent(new TickerJoinGameEvent(), player.Channel);
            EnterStep(lesson);
            Log.Info($"A.R.E.S. started user={player.UserId} course={track} active={_sessions.Count}");
        }
        catch (Exception e)
        {
            Log.Error($"A.R.E.S. failed to start {track}: {e}");
            End(lesson, "load_failed", returnToLobby: restarting || lesson.Mind.Valid);
            _chat.DispatchServerMessage(player, Loc.GetString("rmc-onboarding-spawn-failed"));
        }
    }

    private void OnAction(RMCOnboardingActionEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (!_sessions.TryGetValue(player.UserId, out var lesson) || lesson.Player != player)
            return;

        if (ev.Token != lesson.Token)
        {
            // Closing the window can race the last action in the previous exercise.
            if (ev.Action == RMCOnboardingAction.Exit)
                SendTask(lesson);
            return;
        }

        switch (ev.Action)
        {
            case RMCOnboardingAction.Exit:
                End(lesson, lesson.Finished ? "complete" : "exit");
                break;
            case RMCOnboardingAction.Restart:
                if (!_config.GetCVar(RMCCVars.RMCOnboardingEnabled) || !CourseEnabled(lesson.Track) ||
                    _timing.RealTime < _nextStart.GetValueOrDefault(player.UserId))
                {
                    _chat.DispatchServerMessage(player, Loc.GetString("rmc-onboarding-wait"));
                    break;
                }
                if (_sessions.Count > _config.GetCVar(RMCCVars.RMCOnboardingMaxSessions))
                {
                    _chat.DispatchServerMessage(player, Loc.GetString("rmc-onboarding-capacity"));
                    break;
                }
                End(lesson, "restart", returnToLobby: false);
                StartLesson(player, lesson.Track, lesson.Speech.Enabled, restarting: true);
                break;
            case RMCOnboardingAction.Ready when lesson.CanReady:
                ReadyWard(lesson);
                break;
            case RMCOnboardingAction.ToggleVoice:
                lesson.Speech.Enabled = !lesson.Speech.Enabled;
                SendTask(lesson);
                Narrate(lesson);
                break;
            case RMCOnboardingAction.Repeat when _timing.RealTime >= lesson.NextRepeat:
                lesson.NextRepeat = _timing.RealTime + TimeSpan.FromSeconds(1);
                SendTask(lesson);
                Narrate(lesson);
                break;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_sessions.Count == 0 || _timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + TimeSpan.FromMilliseconds(100);
        foreach (var (_, lesson) in _sessions.Snapshot())
        {
            if (lesson.ExitRequested || !_config.GetCVar(RMCCVars.RMCOnboardingEnabled) || !_map.MapExists(lesson.Map) ||
                TerminatingOrDeleted(lesson.Mob) || lesson.Player.AttachedEntity != lesson.Mob ||
                !IsInTrainingRoom(lesson))
            {
                End(lesson, "interrupted");
                continue;
            }

            try
            {
                UpdateLesson(lesson);
            }
            catch (Exception e)
            {
                // A malformed encounter must not retry its failed step or stall other students.
                Log.Error($"A.R.E.S. failed at {lesson.Track}/{lesson.Current.Key}: {e}");
                End(lesson, "step_failed");
                _chat.DispatchServerMessage(lesson.Player, Loc.GetString("rmc-onboarding-spawn-failed"));
            }
        }
    }

    private void UpdateLesson(Lesson lesson)
    {
        UpdateSpeech(lesson);
        if (_mobState.IsDead(lesson.Mob))
        {
            End(lesson, "death");
            return;
        }

        if (lesson.Track == RMCOnboardingTrack.MilitaryEquipment)
            UpdateDeck(lesson);
        if (lesson.Track == RMCOnboardingTrack.Medical)
            UpdateMedicine(lesson);
        if (lesson.Track == RMCOnboardingTrack.Drone)
            UpdateDrone(lesson);
        if (lesson.Track == RMCOnboardingTrack.Predalien)
            UpdateHunt(lesson);
        if (lesson.Track == RMCOnboardingTrack.Requisitions)
            UpdateSupply(lesson);
        if (lesson.Track == RMCOnboardingTrack.Corpsman)
            UpdateWard(lesson);
        if (lesson.Track == RMCOnboardingTrack.Deployment)
            UpdateDeployment(lesson);
        if (lesson.Track == RMCOnboardingTrack.Tactics)
            UpdateTactics(lesson);
        if (lesson.Track == RMCOnboardingTrack.ZLevels)
            UpdateTower(lesson);
        if (lesson.Track == RMCOnboardingTrack.Engineering)
            UpdateEngineering(lesson);

        if (Satisfied(lesson))
            Advance(lesson);
        else if (GetGuidance(lesson) != lesson.Guidance)
            SendTask(lesson);
    }

    private bool ExplanationElapsed(Lesson lesson, float seconds)
    {
        var elapsed = (_timing.CurTime - lesson.StepStarted).TotalSeconds;
        // Allow a short spoken explanation to finish, even if the playback ACK never arrives.
        return elapsed >= seconds &&
               ((!lesson.Speech.Generating && lesson.Speech.Playback == 0) || elapsed >= seconds + 6);
    }

    private bool Satisfied(Lesson lesson)
    {
        if (lesson.Current.DisplaySeconds > 0)
            return ExplanationElapsed(lesson, lesson.Current.DisplaySeconds);

        return lesson.Track switch
        {
            RMCOnboardingTrack.FullNewbie => CheckBasics(lesson),
            RMCOnboardingTrack.MilitaryEquipment => CheckEquipment(lesson),
            RMCOnboardingTrack.Medical => CheckMedicine(lesson),
            RMCOnboardingTrack.Drone => CheckDrone(lesson),
            RMCOnboardingTrack.Predalien => CheckHunt(lesson),
            RMCOnboardingTrack.Requisitions => CheckSupply(lesson),
            RMCOnboardingTrack.Deployment => CheckDeployment(lesson),
            RMCOnboardingTrack.Tactics => CheckTactics(lesson),
            RMCOnboardingTrack.ZLevels => CheckTower(lesson),
            RMCOnboardingTrack.Engineering => CheckEngineering(lesson),
            RMCOnboardingTrack.HiveLife => CheckHiveLife(lesson),
            RMCOnboardingTrack.CombatCastes => CheckCombatCastes(lesson),
            _ => false,
        };
    }

    private Guidance GetGuidance(Lesson lesson) => lesson.Track switch
    {
        RMCOnboardingTrack.FullNewbie => BasicsGuidance(lesson),
        RMCOnboardingTrack.MilitaryEquipment => EquipmentGuidance(lesson),
        RMCOnboardingTrack.Medical => MedicalGuidance(lesson),
        RMCOnboardingTrack.Drone => DroneGuidance(lesson),
        RMCOnboardingTrack.Predalien => HuntGuidance(lesson),
        RMCOnboardingTrack.Requisitions => SupplyGuidance(lesson),
        RMCOnboardingTrack.Corpsman => WardGuidance(lesson),
        RMCOnboardingTrack.Deployment => DeploymentGuidance(lesson),
        RMCOnboardingTrack.Tactics => TacticsGuidance(lesson),
        RMCOnboardingTrack.ZLevels => TowerGuidance(lesson),
        RMCOnboardingTrack.Engineering => EngineeringGuidance(lesson),
        RMCOnboardingTrack.HiveLife => HiveLifeGuidance(lesson),
        RMCOnboardingTrack.CombatCastes => CombatCastesGuidance(lesson),
        _ => default,
    };

    private void EnterStep(Lesson lesson)
    {
        if (++_token == 0)
            _token++;
        lesson.Token = _token;
        lesson.StepStarted = _timing.CurTime;
        switch (lesson.Track)
        {
            case RMCOnboardingTrack.FullNewbie:
                EnterBasicsStep(lesson);
                break;
            case RMCOnboardingTrack.MilitaryEquipment:
                EnterEquipmentStep(lesson);
                break;
            case RMCOnboardingTrack.Medical:
                EnterMedicalStep(lesson);
                break;
            case RMCOnboardingTrack.Drone:
                EnterDroneStep(lesson);
                break;
            case RMCOnboardingTrack.Predalien:
                EnterHuntStep(lesson);
                break;
            case RMCOnboardingTrack.Requisitions:
                EnterSupplyStep(lesson);
                break;
            case RMCOnboardingTrack.Corpsman:
                EnterWardStep(lesson);
                break;
            case RMCOnboardingTrack.Deployment:
                EnterDeployment(lesson);
                break;
            case RMCOnboardingTrack.Tactics:
                EnterTactics(lesson);
                break;
            case RMCOnboardingTrack.ZLevels:
                EnterTower(lesson);
                break;
            case RMCOnboardingTrack.Engineering:
                EnterEngineering(lesson);
                break;
            case RMCOnboardingTrack.HiveLife:
                EnterHiveLife(lesson);
                break;
            case RMCOnboardingTrack.CombatCastes:
                EnterCombatCastes(lesson);
                break;
        }
        // Leaving during the closing message must not discard an already earned mark.
        if (lesson.Finished)
            MarkCompleted(lesson);

        SendTask(lesson);
        _chat.DispatchServerMessage(lesson.Player, Loc.GetString("rmc-onboarding-instructor-line",
            ("line", Loc.GetString($"rmc-onboarding-step-{lesson.Current.Key}-text"))));
        Narrate(lesson);
    }

    private void SendTask(Lesson lesson)
    {
        var guidance = lesson.Guidance = GetGuidance(lesson);
        NetEntity? target = guidance.Target is { Valid: true } uid && !TerminatingOrDeleted(uid)
            ? GetNetEntity(uid)
            : null;
        RaiseNetworkEvent(new RMCOnboardingTaskEvent(lesson.Token, lesson.Current.Key,
            Math.Min(lesson.Index + 1, lesson.Course.StepCount), lesson.Course.StepCount, lesson.Speech.Enabled, target,
            guidance.Focus, guidance.Element, guidance.Detail, lesson.Current.DisplaySeconds > 0,
            guidance.Status, lesson.Practice, lesson.CanReady, guidance.Zone), lesson.Player.Channel);
    }

    private void Advance(Lesson lesson)
    {
        if (lesson.Index + 1 < lesson.Course.Steps.Length)
        {
            lesson.Index++;
            EnterStep(lesson);
            return;
        }

        End(lesson, "complete");
        _chat.DispatchServerMessage(lesson.Player, Loc.GetString("rmc-onboarding-congratulations",
            ("track", Loc.GetString(lesson.Track.LocName()))));
    }

    private void OnGhostAttempt(Entity<RMCTrainingActorComponent> trainee, ref GhostAttemptEvent args)
    {
        if (!_sessions.TryGetValue(trainee.Comp.User, out var lesson) || args.Mind != lesson.Mind)
            return;

        // Finish detaching outside the ghost command while its mind event is still on the stack.
        args.Cancelled = true;
        lesson.ExitRequested = true;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        foreach (var (_, lesson) in _sessions.Snapshot())
            End(lesson, "round_restart", returnToLobby: false);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus is not (SessionStatus.Disconnected or SessionStatus.Zombie))
            return;

        var id = args.Session.UserId;
        if (_sessions.TryGetValue(id, out var lesson))
            End(lesson, "disconnect", returnToLobby: false);

        _completed.Remove(id);
        _nextStart.Remove(id);
    }

    private void End(Lesson lesson, string reason, bool returnToLobby = true)
    {
        var player = lesson.Player;
        if (!_sessions.TryRemove(player.UserId, out _))
            return;

        lesson.Speech.Generating = false;
        if (player.Status == SessionStatus.InGame)
            RaiseNetworkEvent(new RMCOnboardingClosedEvent(), player.Channel);

        if (lesson.Mind.Valid && !TerminatingOrDeleted(lesson.Mind))
        {
            _mind.WipeMind(lesson.Mind);
            QueueDel(lesson.Mind);
        }

        if (lesson.Map != MapId.Nullspace && _map.MapExists(lesson.Map))
            _map.QueueDeleteMap(lesson.Map);
        if (lesson.Tower is { } tower)
            DeleteTower(tower);

        if (returnToLobby && player.Status == SessionStatus.InGame && player.AttachedEntity == null)
            _gameTicker.ReturnPlayerToLobby(player);

        Log.Info($"A.R.E.S. user={player.UserId} course={lesson.Track} step={lesson.Current.Key} " +
                 $"outcome={reason} seconds={(_timing.CurTime - lesson.StartedAt).TotalSeconds:F1} active={_sessions.Count}");
    }
}
