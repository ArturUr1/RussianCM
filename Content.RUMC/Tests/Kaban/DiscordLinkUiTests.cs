using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._RMC14.LinkAccount;
using Content.Client._RuCM.Discord;
using Content.Client.Lobby.UI;
using Content.Client.MainMenu.UI;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Shared.Network;
using Content.Server.Connection;
using Content.Server._RuCM.Discord;
using Robust.Shared.Enums;
using DiscordLinkPanel = Content.Client._RuCM.Discord.DiscordLinkPanel;
using Content.Client.Options.UI;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Shared._RMC14.CCVar;
using Content.Shared.Corvax.CCCVars;
using Robust.Client.Console;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests._RuCM.Kaban;

[TestFixture, NonParallelizable]
public sealed class DiscordLinkUiTests : GameTest
{
    private static int _ttsOverrideIndex;
    // This fixture changes global lobby settings and tests a real client disconnect.
    public override PoolSettings PoolSettings => new() { InLobby = true, Fresh = true, Destructive = true };

    [OneTimeSetUp]
    public static void ConfigureLobby()
    {
        // Lobby join announcements precede per-test overrides; this UI fixture has no external TTS provider.
        _ttsOverrideIndex = PoolManager.Instance.DefaultCvars.Count;
        PoolManager.Instance.DefaultCvars.Add((CCCVars.TTSEnabled.Name, "false"));
    }

    [OneTimeTearDown]
    public static void RestoreLobby() => PoolManager.Instance.DefaultCvars.RemoveAt(_ttsOverrideIndex);

    [Test]
    public async Task UnlinkedPlayerCanReadyWhenDevelopmentServerDisablesRequirement()
    {
        var player = ServerSession!;
        var users = Server.ResolveDependency<UserDbDataManager>();
        await PoolManager.WaitUntil(Server, () => users.IsLoadComplete(player));
        await Server.WaitAssertion(() =>
        {
            var links = Server.ResolveDependency<Content.Server._RMC14.LinkAccount.LinkAccountManager>();
            Assert.That(links.GetConnectedPatron(player)?.Linked, Is.Not.True);
            Assert.That(Server.CfgMan.GetCVar(Content.Server._RuCM.Discord.DiscordLinkingCVars.Required), Is.False);

            var ticker = Server.System<Content.Server.GameTicking.GameTicker>();
            ticker.ToggleReady(player, true);
            Assert.That(ticker.ReadyPlayerCount(), Is.EqualTo(1));
            ticker.ToggleReady(player, false);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            Assert.That(Descendants(ui.WindowRoot).OfType<LinkAccountWindow>(), Is.Empty);
        });
    }

    [Test]
    public async Task DiscordAdmissionUiUsesOnlyTheTwoFixedDestinations()
    {
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var menu = new MainMenuControl(Client.ResolveDependency<IResourceCache>(), Client.CfgMan);
            ui.StateRoot.AddChild(menu);
            var code = Guid.NewGuid();
            var actions = new List<string>();
            var panel = new DiscordLinkPanel(code, actions.Add, actions.Add);
            ui.StateRoot.AddChild(panel);
            try
            {
                menu.ShowConnecting(true);
                var community = menu.FindControl<DiscordCommunityPanel>("Community");
                Assert.That(community.VisibleInTree, Is.True);
                var invite = Descendants(community).OfType<Button>().Single();
                Assert.That(invite.Text, Is.EqualTo("Discord"));
                Assert.That(invite.ToolTip, Is.EqualTo("https://discord.gg/bC4xFz8p8n"));
                menu.ShowConnecting(false);
                Assert.That(community.Visible, Is.False);
                var size = new Vector2(560, 600);
                panel.Measure(size);
                panel.Arrange(new UIBox2(Vector2.Zero, size));
                var buttons = Descendants(panel).OfType<Button>().ToArray();
                Assert.That(buttons.Length, Is.EqualTo(4));
                Assert.That(buttons.All(b => b.Width > 1 && b.Height > 1), Is.True);
                Assert.That(actions, Is.Empty);
                Click(buttons[0]);
                Click(buttons[2]);
                Assert.That(actions, Is.EqualTo(new[]
                {
                    code.ToString("D"),
                    "https://discord.com/channels/1374886206579408927/1563896614769131552/1564779316913373194",
                    "https://discord.gg/bC4xFz8p8n",
                }));
            }
            finally
            {
                menu.Orphan();
                panel.Orphan();
            }
        });
    }

    [Test]
    public async Task DiscordAdmissionDisconnectsBeforeLobbyAndChecksDatabaseAgainOnRetry()
    {
        var client = Client.ResolveDependency<Robust.Client.IBaseClient>();
        var players = Server.ResolveDependency<Robust.Server.Player.IPlayerManager>();
        var network = Server.ResolveDependency<IServerNetManager>();
        var database = Server.ResolveDependency<IServerDbManager>();
        var admission = (ConnectionManager) Server.ResolveDependency<IConnectionManager>();
        const string name = "DiscordAdmissionTest";
        var user = Guid.Empty;
        var enteredGame = false;

        await Client.WaitPost(() =>
        {
            client.DisconnectFromServer("Start admission test");
            client.PlayerNameOverride = name;
        });
        await Pair.RunTicksSync(5);
        await Server.WaitPost(() => Server.CfgMan.SetCVar(DiscordLinkingCVars.Required, true));
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => client.ConnectToServer("localhost", 1212));
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() => Assert.That(players.Sessions, Is.Empty, "Guests must be denied."));
        await Client.WaitAssertion(() => Assert.That(client.RunLevel, Is.EqualTo(Robust.Client.ClientRunLevel.Initialize)));

        // The integration transport only supports GuestAssigned. Feed its server-owned
        // handshake into the post-authentication check, preserving the real channel and DB.
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(DiscordLinkingCVars.Required, false);
            network.Connecting += args =>
            {
                user = args.UserId.UserId;
                return admission.CheckDiscordAdmission(new NetConnectingArgs(args.UserData, args.IP, LoginType.LoggedIn));
            };
            players.PlayerStatusChanged += (_, e) => enteredGame |= e.NewStatus == SessionStatus.InGame;
        });
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => client.ConnectToServer("localhost", 1212));
        await Pair.RunTicksSync(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(enteredGame, Is.False);
            Assert.That(players.Sessions, Is.Empty);
        });
        Assert.That(user, Is.Not.EqualTo(Guid.Empty));
        var code = await database.GetLinkingCode(user);
        Assert.That(code, Is.Not.Null.And.Not.EqualTo(Guid.Empty));
        DiscordLinkPanel panel = default!;
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.ResolveDependency<IClientNetManager>().IsConnected, Is.False);
            Assert.That(Client.ResolveDependency<IStateManager>().CurrentState, Is.TypeOf<DiscordLinkState>());
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            panel = Descendants(ui.StateRoot).OfType<DiscordLinkPanel>().Single();
            Assert.That(panel.VisibleInTree, Is.True);
            Assert.That(Client.ResolveDependency<Content.Client._RMC14.LinkAccount.LinkAccountManager>().Admission, Is.Null);
            Assert.That(client.LastDisconnectReason, Does.Not.Contain(code!.Value.ToString("D")));
        });

        var result = await database.CompleteDiscordLink(code!.Value, 12345, DateTime.UtcNow);
        Assert.That(result.Status, Is.EqualTo(RMCDiscordLinkStatus.Success));
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Click(panel.Retry));
        await Pair.RunTicksSync(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(enteredGame, Is.True);
            Assert.That(players.Sessions.Single().UserId.UserId, Is.EqualTo(user));
        });
        await Client.WaitAssertion(() =>
            Assert.That(Client.ResolveDependency<IUserInterfaceManager>().ActiveScreen, Is.TypeOf<LobbyGui>()));
    }

    [Test]
    public async Task SettingsOpenLinkingAndPersonalizationOwnsAccountActionsWhileLobbyRemainsClear()
    {
        Guid code = default;
        Guid user = default;
        LinkAccountWindow window = default!;
        TestContext.Progress.WriteLine("Discord UI: entering connected lobby");
        await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCDiscordAccountLinkingMessageLink, ""));
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            Assert.That(ui.ActiveScreen, Is.TypeOf<LobbyGui>());
            var lobby = (LobbyGui) ui.ActiveScreen!;
            var roundActions = lobby.ObserveButton.Parent!;
            Assert.That(Descendants(roundActions).Any(c => c.Name is "RuCMKabanEntry" or "RuCMDiscordLinkEntry"
                or "RuCMQualificationLobby" or "RuCMQualificationPersonalization"), Is.False);
            Click(lobby.CharacterPreview.CharacterSetupButton);
            var personalization = Descendants(lobby).OfType<CharacterSetupGui>().Single();
            Assert.That(personalization.VisibleInTree, Is.True);
            var account = personalization.AccountActions;
            Assert.That(Descendants(account).Count(c => c.Name == "RuCMKabanEntry"), Is.EqualTo(1));
            Assert.That(Descendants(account).Count(c => c.Name == "RuCMQualificationPersonalization"), Is.EqualTo(1));
            account.Measure(new Vector2(325, 100));
            account.Arrange(new UIBox2(Vector2.Zero, new Vector2(325, 100)));
            Assert.That(account.DesiredSize.X, Is.LessThanOrEqualTo(325));
            using var options = ui.CreateWindow<OptionsMenu>();
            options.OpenCentered();
            var settingsSize = new Vector2(1000, 700);
            options.SetSize = settingsSize;
            options.Measure(settingsSize);
            options.Arrange(new UIBox2(Vector2.Zero, settingsSize));
            var entry = Descendants(options).OfType<Button>().Single(b => b.Name == "DiscordLinkButton");
            Assert.That(entry.VisibleInTree, Is.True);
            Assert.That(entry.Size.X > 2 && entry.Size.Y > 2, Is.True);
            user = Client.ResolveDependency<IPlayerManager>().LocalSession!.UserId.UserId;
            Client.ResolveDependency<Content.Client._RMC14.LinkAccount.LinkAccountManager>().CodeReceived += received => code = received;
            Click(entry);
            options.Close();
            window = Descendants(ui.WindowRoot).OfType<LinkAccountWindow>().Single();
            Assert.That(window.CopyButton.Disabled, Is.True);
            Assert.That(window.LinkButton.Visible, Is.True);
            Assert.That(window.LinkButton.Disabled, Is.True);
        });
        TestContext.Progress.WriteLine("Discord UI: waiting for code response");
        await PoolManager.WaitUntil(Server, async () =>
        {
            // Lobby sessions need raw-message ticks, not an entity-state acknowledgement.
            await Pair.RunTicksSync(5);
            var ready = false;
            await Client.WaitPost(() => ready = code != Guid.Empty);
            return ready;
        }, maxTicks: 1200, tickStep: 5);
        Task<Guid?> stored = default!;
        await Server.WaitPost(() => stored = Server.ResolveDependency<IServerDbManager>().GetLinkingCode(user));
        await PoolManager.WaitUntil(Server, () => stored.IsCompleted);
        Assert.That(await stored, Is.EqualTo(code), "The displayed code must already exist in the game database.");
        await Client.WaitAssertion(() => Assert.That(window.CopyButton.Disabled, Is.False));

        TestContext.Progress.WriteLine("Discord UI: publishing channel URL after the window opened");
        await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCDiscordAccountLinkingMessageLink,
            "https://discord.com/channels/1/2/3"));
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(window.LinkButton.Disabled, Is.False));
        await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCDiscordAccountLinkingMessageLink, ""));
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(window.LinkButton.Disabled, Is.True);
            Assert.That(window.LinkButton.Visible, Is.True);
            window.Close();
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            using var escape = ui.CreateWindow<EscapeMenu>();
            escape.OpenCentered();
            Assert.That(Descendants(escape).Any(c => c.Name is "RuCMDiscordLinkEntry" or "RuCMKabanEntry"), Is.False);
            escape.Close();
            escape.OpenCentered();
            Assert.That(Descendants(escape).Any(c => c.Name is "RuCMDiscordLinkEntry" or "RuCMKabanEntry"), Is.False);
            escape.Close();
            Client.ResolveDependency<IClientConsoleHost>().ExecuteCommand("discordlink");
            var reopened = Descendants(ui.WindowRoot).OfType<LinkAccountWindow>().Single();
            Assert.That(reopened, Is.Not.SameAs(window));
            Assert.That(reopened.CopyButton.Disabled, Is.True, "Do not offer the previous window's code while requesting a new one.");
            reopened.Close();
        });
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (var child in parent.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    private static void Click(BaseButton button)
    {
        var pointer = new ScreenCoordinates(button.GlobalPixelPosition + new Vector2(2, 2), default);
        var down = new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down, pointer, true, new(2, 2), new(2, 2));
        var up = new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, pointer, true, new(2, 2), new(2, 2));
        typeof(BaseButton).GetMethod("KeyBindDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, new object[] { down });
        typeof(BaseButton).GetMethod("KeyBindUp", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, new object[] { up });
    }
}
