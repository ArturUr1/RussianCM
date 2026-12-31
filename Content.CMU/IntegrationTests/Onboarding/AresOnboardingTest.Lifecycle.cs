// CMU14: RuCM A.R.E.S. training.
using Content.Client._RMC14.Onboarding;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Atmos;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Content.Shared.Radio.Components;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [TestCase(RMCOnboardingTrack.FullNewbie)]
    [TestCase(RMCOnboardingTrack.MilitaryEquipment)]
    [TestCase(RMCOnboardingTrack.Medical)]
    [TestCase(RMCOnboardingTrack.Requisitions)]
    [TestCase(RMCOnboardingTrack.Corpsman)]
    [TestCase(RMCOnboardingTrack.ZLevels)]
    public async Task PrivateDeckRemainsBreathableAndOutOfRound(RMCOnboardingTrack track)
    {
        var player = ServerSession!;
        var ticker = Server.System<GameTicker>();
        var time = Server.ResolveDependency<PlayTimeTrackingManager>();
        var atStart = TimeSpan.Zero;
        await Server.WaitPost(() => ticker.ToggleReady(player, true));
        var room = await StartCourse(track);
        await Server.WaitAssertion(() =>
        {
            var student = Student;
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
            ticker.ToggleReady(player, true);
            ticker.ToggleReadyAll(true);
            ticker.MakeJoinGame(player, EntityUid.Invalid);
            ticker.JoinAsObserver(player);
            Assert.That(player.AttachedEntity, Is.EqualTo(student));
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
            Assert.That(ticker.UserHasJoinedGame(player), Is.False);
            atStart = time.GetOverallPlaytime(player);
            CheckAir(student);
            var contents = SEntMan.EntityQueryEnumerator<TransformComponent>();
            while (contents.MoveNext(out var uid, out var transform))
            {
                if (transform.MapID != room)
                    continue;
                Assert.That(SEntMan.HasComponent<GhostRoleComponent>(uid), Is.False, $"ghost role {uid}");
                Assert.That(SEntMan.HasComponent<GhostTakeoverAvailableComponent>(uid), Is.False, $"takeover {uid}");
                Assert.That(SEntMan.HasComponent<HeadsetComponent>(uid), Is.False, $"headset {uid}");
            }
        });
        await AdvanceTime(120);
        await Server.WaitAssertion(() =>
        {
            CheckAir(Student);
            Assert.That(Xform(Student).MapID, Is.EqualTo(room));
            Assert.That(time.GetOverallPlaytime(player), Is.EqualTo(atStart), "training earned round time");
        });
        await ExitLesson();
        await Pair.RunTicksSync(18);
        await Server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.Null);
            Assert.That(Server.System<SharedMapSystem>().MapExists(room), Is.False);
        });
    }

    private void CheckAir(EntityUid mob)
    {
        var air = Server.System<AtmosphereSystem>().GetTileMixture(mob);
        Assert.That(air, Is.Not.Null, "No authored air on the training deck");
        Assert.That(air!.Pressure, Is.InRange(90f, 115f));
        Assert.That(air.GetMoles(Gas.Oxygen), Is.GreaterThan(15f));
        Assert.That(Server.System<MobStateSystem>().IsAlive(mob), Is.True, "Trainee died waiting");
    }

    [Test]
    public async Task RoundStartKeepsTheStudentInTrainingAndExitAllowsLateJoin()
    {
        var player = ServerSession!;
        var ticker = Server.System<GameTicker>();
        var room = await StartCourse(RMCOnboardingTrack.FullNewbie);
        var student = Student;
        await Server.WaitPost(() =>
        {
            // CMU ignores Sandbox. Clear the random lobby preset so only the pool's Empty map loads.
            ticker.SetGamePreset((GamePresetPrototype?) null);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.CurrentPreset, Is.Null);
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
            Assert.That(player.AttachedEntity, Is.EqualTo(student));
            Assert.That(Xform(student).MapID, Is.EqualTo(room));
            Assert.That(ticker.UserHasJoinedGame(player), Is.False);
        });
        await CheckStep("welcome", 1, 12, true);
        await ExitLesson();
        await Pair.RunTicksSync(24);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Ui.ActiveScreen, Is.InstanceOf<LobbyGui>());
            Assert.That(((LobbyGui) Ui.ActiveScreen!).OnboardingButton.VisibleInTree, Is.True);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.Null);
            Assert.That(Server.System<SharedMapSystem>().MapExists(room), Is.False);
            ticker.JoinAsObserver(player);
        });
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.Not.Null);
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.JoinedGame));
            Assert.That(Xform(player.AttachedEntity!.Value).MapID, Is.Not.EqualTo(room));
        });
    }

    [Test]
    public async Task RestartReplacesOnlyTheCurrentRoomAndDisableReleasesIt()
    {
        var first = await StartCourse(RMCOnboardingTrack.FullNewbie);
        await CheckStep("move", 2, 12);
        await Walk(Content.Shared.Movement.Systems.MoveButtons.Down, -0.5f);
        // Starting another map is rate-limited in real time. Simulating game ticks does not advance it.
        await Task.Delay(TimeSpan.FromSeconds(1));
        await CheckStep("switch-hands", 3, 12);
        var token = Probe.Current!.Token;
        await Click(TaskPanel.FindControl<Button>("RestartButton"));
        await Pair.RunTicksSync(24);
        await CheckStep("welcome", 1, 12, true);
        var next = MapId.Nullspace;
        await Server.WaitAssertion(() =>
        {
            next = Xform(Student).MapID;
            Assert.That(next, Is.Not.EqualTo(first));
            Assert.That(Server.System<SharedMapSystem>().MapExists(first), Is.False);
        });
        Assert.That(Probe.Current!.Token, Is.Not.EqualTo(token));
        var panel = TaskPanel;
        await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingEnabled, false));
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.Null);
            Assert.That(Server.System<SharedMapSystem>().MapExists(next), Is.False);
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(Ui.ActiveScreen, Is.InstanceOf<LobbyGui>());
            Assert.That(((LobbyGui) Ui.ActiveScreen!).OnboardingButton.VisibleInTree, Is.False);
            Assert.That(panel.Parent, Is.Null);
        });
    }
}
