// CMU14: RuCM A.R.E.S. training.
using Content.Client.Corvax.TTS;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.GameTicking;
using Robust.Client;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem : EntitySystem
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private RMCOnboardingWindow? _menu;
    private RMCOnboardingTaskWindow? _task;
    private RMCOnboardingOverlay? _highlight;
    private uint _token;
    private bool _voice;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RMCOnboardingOfferEvent>(OnOffer);
        SubscribeNetworkEvent<RMCOnboardingTaskEvent>(OnTask);
        SubscribeNetworkEvent<RMCOnboardingNarrationEvent>(OnNarration);
        SubscribeNetworkEvent<RMCOnboardingClosedEvent>(_ => CloseLocalWindows());
        SubscribeNetworkEvent<TickerJoinGameEvent>(_ => _menu?.Close());
        _client.RunLevelChanged += OnRunLevelChanged;
        _cfg.OnValueChanged(RMCCVars.RMCOnboardingEnabled, OnEnabledChanged);
    }

    public override void Shutdown()
    {
        _cfg.UnsubValueChanged(RMCCVars.RMCOnboardingEnabled, OnEnabledChanged);
        _client.RunLevelChanged -= OnRunLevelChanged;
        CloseLocalWindows();
        base.Shutdown();
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel == ClientRunLevel.Initialize)
            CloseLocalWindows();
    }

    private void OnEnabledChanged(bool enabled)
    {
        if (!enabled)
            _menu?.Close();
    }

    private void CloseLocalWindows()
    {
        _token = 0;
        _task?.Close();
        _menu?.Close();
        RemoveHighlight();
        StopVoice();
    }

    private void OnNarration(RMCOnboardingNarrationEvent ev)
    {
        if (_task?.IsOpen == true && _voice && ev.Token == _token)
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

    public void RequestMenu()
    {
        if (_cfg.GetCVar(RMCCVars.RMCOnboardingEnabled) && _token == 0)
            RaiseNetworkEvent(new RMCOnboardingRequestMenuEvent());
    }

    private void OnOffer(RMCOnboardingOfferEvent ev)
    {
        if (!_cfg.GetCVar(RMCCVars.RMCOnboardingEnabled) || _token != 0)
            return;

        _menu?.Close();
        _menu = new RMCOnboardingWindow(ev, _cfg.GetCVar(RMCCVars.RMCOnboardingVoice));
        _menu.TrackSelected += OnTrackSelected;
        _menu.OnClose += OnMenuClosed;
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
        _cfg.SetCVar(RMCCVars.RMCOnboardingVoice, voice);
        RaiseNetworkEvent(new RMCOnboardingSelectTrackEvent(track, voice));
        _menu?.Close();
    }

    private void OnTask(RMCOnboardingTaskEvent ev)
    {
        if (ev.Token != _token || !ev.Voice)
            StopVoice();

        _token = ev.Token;
        _voice = ev.Voice;
        _menu?.Close();
        if (_task == null)
        {
            _task = new RMCOnboardingTaskWindow();
            _task.Requested += OnAction;
            _task.OnClose += OnTaskClosed;
        }

        _task.SetTask(ev);
        if (!_task.IsOpen)
            _task.OpenCenteredRight();

        if (ev.Target is { } target)
        {
            if (_highlight == null)
            {
                _highlight = new RMCOnboardingOverlay(EntityManager);
                _overlays.AddOverlay(_highlight);
            }

            _highlight.Target = target;
        }
        else
            RemoveHighlight();
    }

    private void OnAction(RMCOnboardingAction action)
    {
        if (_token == 0)
            return;

        if (action == RMCOnboardingAction.ToggleVoice)
            _cfg.SetCVar(RMCCVars.RMCOnboardingVoice, !_voice);

        RaiseNetworkEvent(new RMCOnboardingActionEvent(_token, action));
    }

    private void OnTaskClosed()
    {
        if (_task == null)
            return;

        _task.Requested -= OnAction;
        _task.OnClose -= OnTaskClosed;
        _task = null;
        RemoveHighlight();
        StopVoice();
        OnAction(RMCOnboardingAction.Exit);
        _token = 0;
    }
}
