using Content.Client._RMC14.LinkAccount;
using Content.Client.Launcher;
using Content.Client.MainMenu;
using Content.Client.Parallax;
using Content.Client.Stylesheets;
using Content.Shared._RuCM.Discord;
using Robust.Client;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client._RuCM.Discord.DiscordCommunityPanel;

namespace Content.Client._RuCM.Discord;

/// <summary>Shown offline. Only a new, server-verified connection can enter the lobby.</summary>
public sealed partial class DiscordLinkState : State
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
        _links.CheckingLink = false;
        _root = new Control();
        LayoutContainer.SetAnchorPreset(_root, LayoutContainer.LayoutPreset.Wide);
        _root.AddChild(new ParallaxControl());
        var scroll = new ScrollContainer { HScrollEnabled = false, Margin = new Thickness(10) };
        _root.AddChild(scroll);
        var panel = new DiscordLinkPanel(challenge, _clipboard.SetText, _uris.OpenUri);
        panel.Retry.OnPressed += _ =>
        {
            _links.CheckingLink = true;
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

    private readonly List<(Label Label, int Size)> _labels = new();
    private readonly List<Button> _buttons = new();

    public DiscordLinkPanel(LinkAccountManager.Challenge challenge, Action<string> copy, Action<string> open)
    {
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Center;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#1B1D25"),
            BorderThickness = new Thickness(1),
            BorderColor = Color.FromHex("#505467"),
        };
        var body = Column(12);
        body.Margin = new Thickness(20, 16);
        AddChild(body);
        var title = Heading(Loc.GetString("rucm-discord-required"), 19);
        title.Align = Label.AlignMode.Center;
        body.AddChild(title);
        if (challenge.Retry)
            body.AddChild(Hint("rucm-discord-pending", "#FFD08D"));

        var join = Step("1", "rucm-discord-join-step");
        join.AddChild(Hint("rucm-discord-membership"));
        var invite = PanelButton(Loc.GetString("rucm-discord-invite"));
        invite.ToolTip = Invite;
        invite.OnPressed += _ => open(Invite);
        join.AddChild(invite);

        var link = Step("2", "rucm-discord-link-step");
        var target = DiscordAdmissionMsg.LinkChannel + challenge.MessageId;
        var status = Hint("rucm-discord-private", "#F2C88D");
        var launch = PanelButton(Loc.GetString("rucm-discord-open"), true);
        launch.ToolTip = target;
        launch.OnPressed += _ =>
        {
            CopyCode();
            open(target);
        };
        link.AddChild(launch);
        link.AddChild(Hint("rucm-discord-steps"));
        var tools = new BoxContainer { SeparationOverride = 8 };
        var copyOnly = PanelButton(Loc.GetString("rucm-discord-copy-only"), size: 12);
        copyOnly.OnPressed += _ => CopyCode();
        var reveal = PanelButton(Loc.GetString("rucm-discord-show"), size: 12);
        copyOnly.HorizontalExpand = reveal.HorizontalExpand = true;
        tools.AddChild(copyOnly);
        tools.AddChild(reveal);
        link.AddChild(tools);
        var code = new RichTextLabel { Visible = false };
        reveal.OnPressed += _ =>
        {
            code.Visible = !code.Visible;
            code.SetMessage(code.Visible ? challenge.Code.ToString("D") : string.Empty, Color.White);
            reveal.Text = Loc.GetString(code.Visible ? "rucm-discord-hide" : "rucm-discord-show");
        };
        link.AddChild(code);
        link.AddChild(status);

        var check = Step("3", "rucm-discord-check-step");
        check.AddChild(Hint("rucm-discord-confirm"));
        Retry = PanelButton(Loc.GetString("rucm-discord-check"));
        check.AddChild(Retry);
        Exit = PanelButton(Loc.GetString("connecting-exit"), size: 12);
        Exit.HorizontalAlignment = HAlignment.Center;
        body.AddChild(Exit);

        void CopyCode()
        {
            copy(challenge.Code.ToString("D"));
            status.SetMessage(Loc.GetString("rucm-discord-copied"), Color.FromHex("#9ADEBA"));
        }

        Button PanelButton(string text, bool primary = false, int size = 14)
        {
            var button = ActionButton(text, primary, size);
            _buttons.Add(button);
            _labels.Add((button.Label, size));
            return button;
        }

        Label Heading(string text, int size)
        {
            var label = new Label
            {
                Text = text,
                FontColorOverride = Color.FromHex("#F4F5FA"),
                ClipText = true,
            };
            _labels.Add((label, size));
            return label;
        }

        BoxContainer Step(string number, string key)
        {
            var row = new BoxContainer { SeparationOverride = 12 };
            body.AddChild(row);
            var badge = new PanelContainer
            {
                MinWidth = 30,
                MinHeight = 30,
                VerticalAlignment = VAlignment.Top,
                PanelOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#373D69") },
            };
            var index = Heading(number, 15);
            index.Align = Label.AlignMode.Center;
            index.FontColorOverride = Color.FromHex("#DDE0FF");
            badge.AddChild(index);
            row.AddChild(badge);
            var content = Column(5);
            content.HorizontalExpand = true;
            content.AddChild(Heading(Loc.GetString(key), 16));
            row.AddChild(content);
            return content;
        }
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        AdjustTextScale();
    }

    protected override void UIScaleChanged()
    {
        base.UIScaleChanged();
        AdjustTextScale();
    }

    private void AdjustTextScale()
    {
        // Auto-scaling can halve the whole UI at 800x600. Keep the instructions readable
        // without changing the player's settings or the scale of other screens.
        var factor = Math.Clamp(0.9f / UIScale, 1f, 1.8f);
        var cache = IoCManager.Resolve<IResourceCache>();
        MaxWidth = 568 * factor;
        Exit.MinWidth = 144 * factor;
        foreach (var button in _buttons)
            button.MinHeight = 38 * factor;
        foreach (var (label, size) in _labels)
            label.FontOverride = CmuLobbyFonts.Strong(cache, (int) MathF.Round(size * factor));

        Stylesheet = factor == 1 ? null : new Stylesheet(new[]
        {
            new StyleRule(new SelectorElement(typeof(RichTextLabel), null, null, null),
                new[] { new StyleProperty("font", CmuLobbyFonts.Prose(cache, (int) MathF.Round(12 * factor))) }),
        });
    }

    private static BoxContainer Column(int gap) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = gap,
    };

    private static RichTextLabel Hint(string key, string color = "#D2D5E1")
    {
        var hint = new RichTextLabel();
        hint.SetMessage(Loc.GetString(key), Color.FromHex(color));
        return hint;
    }
}
