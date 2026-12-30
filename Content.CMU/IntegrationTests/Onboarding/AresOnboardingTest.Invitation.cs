using Content.Client._RMC14.Onboarding;
using Content.Client.CMU14.Onboarding;
using Content.Client.CMU14.UserInterface.Options;
using Content.Client.Info;
using Content.Client.Lobby.UI;
using Content.Client.UserInterface.Screens;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Mind;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    private IEnumerable<RMCOnboardingInvitationWindow> Invitations =>
        Ui.WindowRoot.Children.OfType<RMCOnboardingInvitationWindow>();

    private async Task ReconnectToLobby(TimeSpan overall, bool configured = true, bool enabled = true)
    {
        var user = ServerSession!;
        var net = Client.ResolveDependency<IClientNetManager>();
        await Client.WaitPost(() => net.ClientDisconnect("Seed the test player's overall time"));
        await Pair.RunTicksSync(16);
        await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingEnabled, enabled));
        await Server.ResolveDependency<IServerDbManager>().UpdatePlayTimes(
            [new PlayTimeUpdate(user.UserId, PlayTimeTrackingShared.TrackerOverall, overall)]);
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.CMUUiConfigured, configured));
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => net.ClientConnect(null!, 0, user.Name));
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.UserId, Is.EqualTo(user.UserId));
            Assert.That(Server.ResolveDependency<PlayTimeTrackingManager>().GetOverallPlaytime(ServerSession), Is.EqualTo(overall));
        });
        await Client.WaitAssertion(() => Assert.That(Ui.ActiveScreen, Is.InstanceOf<LobbyGui>()));
    }

    [Test]
    public async Task LoginInvitationDoesNotInterruptAReconnectedCharacter()
    {
        var user = ServerSession!;
        var ticker = Server.System<GameTicker>();
        var minds = Server.System<MindSystem>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset((GamePresetPrototype?) null);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(30);
        var map = await Pair.CreateTestMap();
        EntityUid actor = default;
        await Server.WaitPost(() =>
        {
            actor = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var mind = minds.CreateMind(user.UserId, "Returning marine");
            minds.TransferTo(mind, actor);
            minds.SetUserId(mind, user.UserId);
            ticker.PlayerJoinGame(user);
        });
        await Pair.RunTicksSync(20);
        Assert.That(user.AttachedEntity, Is.EqualTo(actor));

        var net = Client.ResolveDependency<IClientNetManager>();
        await Client.WaitPost(() => net.ClientDisconnect("Reconnect to existing character"));
        await Pair.RunTicksSync(16);
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => net.ClientConnect(null!, 0, user.Name));
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(actor));
            Assert.That(Server.ResolveDependency<PlayTimeTrackingManager>().GetOverallPlaytime(ServerSession),
                Is.LessThan(TimeSpan.FromHours(5)));
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(Ui.ActiveScreen, Is.InstanceOf<InGameScreen>());
            Assert.That(Invitations, Is.Empty);
            Assert.That(Ui.WindowRoot.Children.OfType<RMCOnboardingWindow>(), Is.Empty);
        });
    }

    [Test]
    public async Task LoginInvitationWaitsForTerminalAndCanBeClosed()
    {
        var terminal = Client.CfgMan.GetCVar(CCVars.CMULobbyTerminal);
        var configured = Client.CfgMan.GetCVar(CCVars.CMUUiConfigured);
        try
        {
            await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.CMULobbyTerminal, true));
            await ReconnectToLobby(TimeSpan.Zero);
            await Client.WaitAssertion(() =>
            {
                var boot = ((LobbyGui) Ui.ActiveScreen!).DesktopBoot;
                Assert.That(boot.Active, Is.True);
                Assert.That(Invitations, Is.Empty);
                boot.Skip();
                Invitations.Single().Close();
                Assert.That(Invitations, Is.Empty);
                Assert.That(Ui.WindowRoot.Children.OfType<RMCOnboardingWindow>(), Is.Empty);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(CCVars.CMULobbyTerminal, terminal);
                Client.CfgMan.SetCVar(CCVars.CMUUiConfigured, configured);
            });
        }
    }

    [Test]
    public async Task LoginInvitationWaitsForRequiredRulesBeforeSetup()
    {
        var db = Server.ResolveDependency<IServerDbManager>();
        var user = ServerSession!.UserId;
        var lastRead = await db.GetLastReadRules(user);
        var exempt = Server.CfgMan.GetCVar(CCVars.RulesExemptLocal);
        var wait = Server.CfgMan.GetCVar(CCVars.RulesWaitTime);
        try
        {
            await db.SetLastReadRules(user, null);
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.RulesExemptLocal, false);
                Server.CfgMan.SetCVar(CCVars.RulesWaitTime, 0f);
            });
            await ReconnectToLobby(TimeSpan.Zero, configured: false);
            var rules = Ui.WindowRoot.Children.OfType<RulesPopup>().Single();
            Assert.That(Invitations, Is.Empty);
            Assert.That(Ui.WindowRoot.Children.OfType<CmuUiSetupWindow>(), Is.Empty);
            await Click(rules.FindControl<Button>("AcceptButton"));
            Assert.That(Ui.WindowRoot.Children.OfType<RulesPopup>(), Is.Empty);
            Assert.That(Invitations, Is.Empty);
            var setup = Ui.WindowRoot.Children.OfType<CmuUiSetupWindow>().Single();
            await Click(setup.FindControl<Button>("LaterButton"));
            await Click(Invitations.Single().FindControl<Button>("LaterButton"));
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.RulesExemptLocal, exempt);
                Server.CfgMan.SetCVar(CCVars.RulesWaitTime, wait);
            });
            await db.SetLastReadRules(user, lastRead);
        }
    }

    [TestCase("SaveButton")]
    [TestCase("LaterButton")]
    public async Task LoginInvitationWaitsForSetupAndDoesNotRepeatInTheLobby(string setupButton)
    {
        var configured = Client.CfgMan.GetCVar(CCVars.CMUUiConfigured);
        await ReconnectToLobby(TimeSpan.Zero, configured: false);
        var setup = Ui.WindowRoot.Children.OfType<CmuUiSetupWindow>().Single();
        Assert.That(Invitations, Is.Empty);
        await Click(setup.FindControl<Button>(setupButton));
        var invitation = Invitations.Single();
        Assert.That(invitation.VisibleInTree, Is.True);
        Assert.That(Ui.WindowRoot.Children.OfType<RMCOnboardingWindow>(), Is.Empty);

        var ticker = Server.System<GameTicker>();
        var user = ServerSession!;
        await Server.WaitPost(() => ticker.ToggleReady(user, true));
        await Click(invitation.FindControl<Button>("LaterButton"));
        await Server.WaitAssertion(() =>
        {
            Assert.That(user.AttachedEntity, Is.Null);
            Assert.That(ticker.PlayerGameStatuses[user.UserId], Is.EqualTo(PlayerGameStatus.ReadyToPlay));
        });
        Assert.That(Invitations, Is.Empty);

        // A delayed or duplicated notification must not reopen an invitation the player dismissed.
        await Server.WaitPost(() => SEntMan.EntityNetManager.SendSystemNetworkMessage(
            new RMCOnboardingInvitationEvent(), user.Channel));
        await Pair.RunTicksSync(12);
        Assert.That(Invitations, Is.Empty);
        await StartCourse(RMCOnboardingTrack.FullNewbie);
        await ExitLesson();
        await Pair.RunTicksSync(18);
        await Client.WaitPost(() => Ui.WindowRoot.Children.OfType<CmuUiSetupWindow>().SingleOrDefault()?.Close());
        Assert.That(Ui.ActiveScreen, Is.InstanceOf<LobbyGui>());
        Assert.That(Invitations, Is.Empty);
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.CMUUiConfigured, configured));
    }

    [Test]
    public async Task LoginInvitationUsesOverallPlaytimeAndRespectsServerSetting()
    {
        var configured = Client.CfgMan.GetCVar(CCVars.CMUUiConfigured);
        var original = Server.ResolveDependency<PlayTimeTrackingManager>().GetOverallPlaytime(ServerSession!);
        var fiveHours = TimeSpan.FromHours(5);
        try
        {
            await ReconnectToLobby(fiveHours - TimeSpan.FromSeconds(1));
            var invitation = Invitations.Single();
            await Click(invitation.FindControl<Button>("CoursesButton"));
            Assert.That(Invitations, Is.Empty);
            var menu = Ui.WindowRoot.Children.OfType<RMCOnboardingWindow>().Single();
            Assert.That(menu.FindControl<BoxContainer>("TrackList").ChildCount, Is.EqualTo(RMCOnboardingTracks.Default.Length));
            Assert.That(ServerSession!.AttachedEntity, Is.Null);
            await Click(menu.FindControl<Button>("SkipButton"));

            foreach (var time in new[] { fiveHours, TimeSpan.FromHours(20) })
            {
                await ReconnectToLobby(time);
                Assert.That(Invitations, Is.Empty, $"Unexpected invitation at {time}");
                await Click(((LobbyGui) Ui.ActiveScreen!).OnboardingButton);
                await Click(Ui.WindowRoot.Children.OfType<RMCOnboardingWindow>().Single().FindControl<Button>("SkipButton"));
            }

            await ReconnectToLobby(TimeSpan.Zero, enabled: false);
            Assert.That(Invitations, Is.Empty);
            Assert.That(((LobbyGui) Ui.ActiveScreen!).OnboardingButton.Visible, Is.False);
            await ReconnectToLobby(TimeSpan.Zero);
            Assert.That(Invitations.Count(), Is.EqualTo(1));
            await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingEnabled, false));
            await Pair.RunTicksSync(12);
            Assert.That(Invitations, Is.Empty);
        }
        finally
        {
            await ReconnectToLobby(original, configured);
        }
    }
}
