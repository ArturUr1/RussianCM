// CMU14: RuCM A.R.E.S. training.
using Content.Client.CMU14.Onboarding;
using Content.Client.Corvax.TTS;
using Content.Client.Lobby.UI;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Character;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.GameTicking;
using Robust.Client;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Animations;
using Robust.Shared.Configuration;

namespace Content.Client._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem : EntitySystem
{
    [Dependency] private AnimationPlayerSystem _animations = default!;
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private RMCOnboardingWindow? _menu;
    private RMCOnboardingInvitationWindow? _invitation;
    private bool _lobbyReady;
    private bool _invitationHandled;
    private RMCOnboardingTaskPanel? _task;
    private RMCOnboardingOverlay? _highlight;
    private uint _token;
    private bool _voice;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RMCOnboardingInvitationEvent>(OnInvitation);
        SubscribeNetworkEvent<RMCOnboardingOfferEvent>(OnOffer);
        SubscribeNetworkEvent<RMCOnboardingTaskEvent>(OnTask);
        SubscribeNetworkEvent<RMCOnboardingNarrationEvent>(OnNarration);
        SubscribeNetworkEvent<RMCOnboardingClosedEvent>(_ => CloseLocalWindows());
        SubscribeNetworkEvent<TickerJoinGameEvent>(_ => CloseLobbyWindows());
        _client.RunLevelChanged += OnRunLevelChanged;
        _ui.OnPostDrawUIRoot += DrawHint;
        _ui.OnScreenChanged += OnScreenChanged;
        _cfg.OnValueChanged(RMCCVars.RMCOnboardingEnabled, OnEnabledChanged);
    }

    public override void Shutdown()
    {
        _cfg.UnsubValueChanged(RMCCVars.RMCOnboardingEnabled, OnEnabledChanged);
        _client.RunLevelChanged -= OnRunLevelChanged;
        _ui.OnPostDrawUIRoot -= DrawHint;
        _ui.OnScreenChanged -= OnScreenChanged;
        CloseLocalWindows();
        base.Shutdown();
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel != ClientRunLevel.Initialize)
            return;

        CloseLocalWindows();
        _lobbyReady = false;
        _invitationHandled = false;
    }

    private void OnEnabledChanged(bool enabled)
    {
        if (!enabled)
            CloseLobbyWindows();
    }

    private void CloseLocalWindows()
    {
        _token = 0;
        ClearCue();
        if (_task != null)
        {
            _task.Requested -= OnAction;
            _task.Dock(null);
            _task = null;
        }
        CloseLobbyWindows();
        RemoveHighlight();
        StopVoice();
    }

    private void OnNarration(RMCOnboardingNarrationEvent ev)
    {
        if (_task != null && _voice && ev.Token == _token)
            EntityManager.System<TTSSystem>().PlayInstructor(ev.PlaybackId, ev.Data);
    }

    private void StopVoice()
    {
        if (EntityManager.EntitySysManager.TryGetEntitySystem<TTSSystem>(out var tts))
            tts.StopInstructor();
    }

    private void RemoveHighlight()
    {
        if (_highlight == null)
            return;

        _overlays.RemoveOverlay(_highlight);
        _highlight = null;
    }

    // The server's playtime lookup can finish before or after the lobby and first-run UI.
    private void OnInvitation(RMCOnboardingInvitationEvent ev)
    {
        if (_invitationHandled || !_cfg.GetCVar(RMCCVars.RMCOnboardingEnabled))
            return;

        _invitationHandled = true;
        _invitation = new RMCOnboardingInvitationWindow(RequestMenu);
        _invitation.OnClose += () => _invitation = null;
        if (_lobbyReady)
            _invitation.OpenCentered();
    }

    internal void LobbyReady()
    {
        _lobbyReady = true;
        _invitation?.OpenCentered();
    }

    private void DismissInvitation()
    {
        _invitationHandled = true;
        _invitation?.Close();
        _invitation = null;
    }

    private void CloseLobbyWindows()
    {
        DismissInvitation();
        _menu?.Close();
    }

    public void RequestMenu()
    {
        DismissInvitation();
        if (_cfg.GetCVar(RMCCVars.RMCOnboardingEnabled) && _token == 0)
            RaiseNetworkEvent(new RMCOnboardingRequestMenuEvent());
    }

    private RMCOnboardingCategory _category;

    private void OnOffer(RMCOnboardingOfferEvent ev)
    {
        if (!_cfg.GetCVar(RMCCVars.RMCOnboardingEnabled) || _token != 0)
            return;

        CloseLobbyWindows();
        _menu = new RMCOnboardingWindow(ev, _cfg.GetCVar(RMCCVars.RMCOnboardingVoice), _category);
        _menu.TrackSelected += OnTrackSelected;
        _menu.OnClose += OnMenuClosed;
        var area = _ui.WindowRoot.Size;
        if (area.X > 0 && area.Y > 0)
        {
            _menu.SetWidth = Math.Clamp(area.X - 16, 400, _menu.SetWidth);
            _menu.SetHeight = Math.Clamp(area.Y - 16, 320, _menu.SetHeight);
        }
        _menu.OpenCentered();
    }

    private void OnMenuClosed()
    {
        if (_menu == null)
            return;

        _menu.TrackSelected -= OnTrackSelected;
        _menu.OnClose -= OnMenuClosed;
        _menu = null;
    }

    private void OnTrackSelected(RMCOnboardingTrack track, bool voice)
    {
        _category = track.Category();
        _cfg.SetCVar(RMCCVars.RMCOnboardingVoice, voice);
        RaiseNetworkEvent(new RMCOnboardingSelectTrackEvent(track, voice));
        _menu?.Close();
    }

    private void OnTask(RMCOnboardingTaskEvent ev)
    {
        var changed = ev.Token != _token;
        if (changed || !ev.Voice)
            StopVoice();

        if (_token == 0)
            _ui.GetUIController<CharacterUIController>().SuppressIntroForTraining();

        _token = ev.Token;
        _voice = ev.Voice;
        CloseLobbyWindows();
        if (_task == null)
        {
            _task = new RMCOnboardingTaskPanel();
            _task.Requested += OnAction;
            _task.Dock((_ui.ActiveScreen as InGameScreen)?.ChatBox);
        }

        _task.SetTask(ev);
        SetCue(ev);
        if (ev.Key == "military-finish")
        {
            RemoveHighlight();
            if (changed && ev.Target is { } drone && TryGetEntity(drone, out var uid))
                FadeDrone(uid.Value);
            return;
        }

        if (ev.Target is { } target)
        {
            if (_highlight == null)
            {
                _highlight = new RMCOnboardingOverlay(EntityManager);
                _overlays.AddOverlay(_highlight);
            }

            _highlight.Target = target;
            _highlight.Hostile = ev.Key == "military-drone" && ev.Focus is not (RMCOnboardingFocus.Item or RMCOnboardingFocus.Vendor)
                                 || ev.Key == "z-fire" && ev.Focus == RMCOnboardingFocus.None;
        }
        else
            RemoveHighlight();
    }

    // CM13 leaves the corpse visible for 2.5 seconds, then fades it during the closing line.
    // The room owns the entity and deletes it when the student returns to the lobby.
    private void FadeDrone(EntityUid uid)
    {
        if (!HasComp<SpriteComponent>(uid))
            return;

        // The final hit may still be tinting the sprite red. Start from its normal colour.
        var color = Color.White;
        _animations.Play(uid, new Animation
        {
            Length = TimeSpan.FromSeconds(7.5),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Color),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(color, 0f),
                        new AnimationTrackProperty.KeyFrame(color, 2.5f),
                        new AnimationTrackProperty.KeyFrame(color.WithAlpha(0f), 5f),
                    },
                },
            },
        }, "ares-drone-fade");
    }

    private void OnAction(RMCOnboardingAction action)
    {
        if (_token == 0)
            return;

        if (action == RMCOnboardingAction.ToggleVoice)
            _cfg.SetCVar(RMCCVars.RMCOnboardingVoice, !_voice);

        RaiseNetworkEvent(new RMCOnboardingActionEvent(_token, action));
    }

    private void OnScreenChanged((UIScreen? Old, UIScreen? New) ev)
    {
        if (ev.Old is LobbyGui)
        {
            _lobbyReady = false;
            CloseLobbyWindows();
        }

        _task?.Dock((ev.New as InGameScreen)?.ChatBox);
        _placedWindow = null;
    }
}
