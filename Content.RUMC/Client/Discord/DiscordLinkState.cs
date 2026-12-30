using Content.Client._RMC14.LinkAccount;
using Content.Client.Launcher;
using Content.Client.MainMenu;
using Content.Client.Parallax;
using Content.Client.Stylesheets;
using Robust.Client;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client._RuCM.Discord.DiscordCommunityPanel;

namespace Content.Client._RuCM.Discord;

/// <summary>Shown offline. Only a new, server-verified connection can enter the lobby.</summary>
public sealed class DiscordLinkState : State
{
    [Dependency] private LinkAccountManager _links = default!;
    [Dependency] private IStateManager _states = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IGameController _game = default!;
    [Dependency] private IClipboardManager _clipboard = default!;
    [Dependency] private IUriOpener _uris = default!;

    private Control _root = default!;

    protected override void Startup()
    {
        var challenge = _links.Admission!;
        _links.Admission = null;
        _root = new Control();
        LayoutContainer.SetAnchorPreset(_root, LayoutContainer.LayoutPreset.Wide);
        _root.AddChild(new ParallaxControl());
        var scroll = new ScrollContainer { HScrollEnabled = false, Margin = new Thickness(10) };
        _root.AddChild(scroll);
        var panel = new DiscordLinkPanel(challenge.Code, _clipboard.SetText, _uris.OpenUri);
        panel.Retry.OnPressed += _ =>
        {
            if (_game.LaunchState.FromLauncher)
                _states.RequestStateChange<LauncherConnecting>();
            else
                _states.RequestStateChange<MainScreen>();

            if (_game.LaunchState.ConnectEndpoint is { } target && _game.LaunchState.FromLauncher)
                _client.ConnectToServer(target);
            else
                _client.ConnectToServer(challenge.Address, challenge.Port);
        };
        panel.Exit.OnPressed += _ =>
        {
            if (_game.LaunchState.FromLauncher)
                _game.Shutdown();
            else
                _states.RequestStateChange<MainScreen>();
        };
        scroll.AddChild(panel);
        _ui.StateRoot.AddChild(_root);
    }

    protected override void Shutdown() => _root.Orphan();
}

internal sealed partial class DiscordLinkPanel : PanelContainer
{
    internal readonly Button Retry;
    internal readonly Button Exit;

    public DiscordLinkPanel(Guid code, Action<string> copy, Action<string> open)
    {
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Center;
        MaxWidth = 540;
        PanelOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#25262C") };
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(18, 15),
            SeparationOverride = 10,
        };
        AddChild(body);
        var cache = IoCManager.Resolve<IResourceCache>();
        body.AddChild(new Label
        {
            Text = Loc.GetString("rucm-discord-required"),
            FontOverride = CmuLobbyFonts.Strong(cache, 19),
            FontColorOverride = Color.FromHex("#D2AD72"),
            ClipText = true,
            Align = Label.AlignMode.Center,
        });
        var instructions = new RichTextLabel();
        instructions.SetMessage(Loc.GetString("rucm-discord-steps"), Color.FromHex("#DDDEE3"));
        body.AddChild(instructions);
        var status = new RichTextLabel();
        status.SetMessage(Loc.GetString("rucm-discord-private"), Color.FromHex("#BCBEC8"));
        body.AddChild(status);
        var link = ActionButton(Loc.GetString("rucm-discord-open"), true);
        link.ToolTip = LinkMessage;
        link.OnPressed += _ =>
        {
            copy(code.ToString("D"));
            status.SetMessage(Loc.GetString("rucm-discord-copied"), Color.FromHex("#9ADEBA"));
            open(LinkMessage);
        };
        body.AddChild(link);
        Retry = ActionButton(Loc.GetString("rucm-discord-check"));
        body.AddChild(Retry);
        var row = new BoxContainer { SeparationOverride = 8 };
        var invite = ActionButton(Loc.GetString("rucm-discord-invite"), size: 12);
        invite.ToolTip = Invite;
        invite.OnPressed += _ => open(Invite);
        Exit = ActionButton(Loc.GetString("connecting-exit"), size: 12);
        invite.HorizontalExpand = Exit.HorizontalExpand = true;
        row.AddChild(invite);
        row.AddChild(Exit);
        body.AddChild(row);
    }
}
