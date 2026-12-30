using System.Linq;
using Content.Client._RMC14.Onboarding;
using Content.Client.Lobby.UI;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Server.CMU14.ZLevels.Core;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RuMC14.ZLevels.LookDepth;
using Content.Shared.CMU14.Input;
using Content.Shared.CMU14.ZLevels;
using Content.Shared.CMU14.ZLevels.Core.Components;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Movement.Systems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    private MapId[] LessonMaps(EntityUid actor, RMCOnboardingTrack track)
    {
        var origin = Xform(actor).MapID;
        if (track != RMCOnboardingTrack.ZLevels)
            return [origin];

        var levels = Server.System<CMUZLevelsSystem>();
        var lower = Xform(actor).MapUid!.Value;
        Assert.That(levels.TryMapUp(lower, out var upper), Is.True);
        Assert.That(levels.TryMapDown(upper!.Value.Owner, out var below), Is.True);
        Assert.That(below!.Value.Owner, Is.EqualTo(lower));
        Assert.That(upper.Value.Comp.NetworkUid, Is.EqualTo(below.Value.Comp.NetworkUid));
        return [origin, SEntMan.GetComponent<MapComponent>(upper.Value.Owner).MapId];
    }

    private async Task LookThroughOpening(bool up)
    {
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RuMCZLevelLookDepthEvent(up)));
        await Pair.RunTicksSync(16);
    }

    [Test]
    public async Task ZLevelsFallAndShortcutPreserveTheExercise()
    {
        var room = await StartCourse(RMCOnboardingTrack.ZLevels);
        EntityUid network = default;
        MapId upper = default;
        await Server.WaitAssertion(() =>
        {
            upper = LessonMaps(Student, RMCOnboardingTrack.ZLevels)[1];
            network = SEntMan.GetComponent<CMUZLevelMapComponent>(Xform(Student).MapUid!.Value).NetworkUid;
        });
        await CheckStep("z-opening", 2, 14);
        await Walk(MoveButtons.Up, 0.32f);
        await Ability("CMUActionToggleLookUp");
        await LookThroughOpening(true);
        await LookThroughOpening(false);
        await Ability("CMUActionToggleLookUp");
        await CheckStep("z-stairs", 6, 14);

        await Walk(MoveButtons.Right, 4.35f);
        await Walk(MoveButtons.Up, 3.35f);
        EntityUid ladder = default;
        await Server.WaitPost(() => ladder = FindItem("CMUZLevelLadderThrough"));
        await Press(ContentKeyFunctions.ActivateItemInWorld, ladder);
        await AdvanceTime(2.5);
        await Server.WaitAssertion(() => Assert.That(Xform(Student).MapID, Is.EqualTo(upper)));
        await CheckStep("z-stairs", 6, 14);
        Assert.That(Probe.Current!.Detail, Is.EqualTo("rmc-onboarding-z-go-down"));

        // Walk off the gallery. The floor is open and the trainee must be able to retry.
        await Walk(MoveButtons.Left, 0.65f);
        await Walk(MoveButtons.Down, 0.65f);
        await AdvanceTime(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Xform(Student).MapID, Is.EqualTo(room));
            CheckAir(Student);
        });
        await CheckStep("z-stairs", 6, 14);
        await Walk(MoveButtons.Left, -3.4f);
        await Walk(MoveButtons.Up, 3.35f);
        await CheckStep("z-edge", 7, 14);
        await Walk(MoveButtons.Right, 0.35f);
        await CheckStep("z-edge", 7, 14);
        await Walk(MoveButtons.Down, 0.65f);
        await AdvanceTime(2);
        await CheckStep("z-edge", 7, 14);
        Assert.That(Probe.Current!.Detail, Is.EqualTo("rmc-onboarding-z-go-up"));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Xform(Student).MapID, Is.EqualTo(room));
            CheckAir(Student);
            Server.System<SharedMapSystem>().QueueDeleteMap(upper);
        });
        await Pair.RunTicksSync(36);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.Null);
            Assert.That(Server.System<SharedMapSystem>().MapExists(room), Is.False);
            Assert.That(SEntMan.EntityExists(network), Is.False);
        });
    }

    [Test]
    public async Task ZLevelsDisabledOnServerCannotBeRequested()
    {
        var original = Server.CfgMan.GetCVar(CMUZLevelsCVars.Enabled);
        try
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CMUZLevelsCVars.Enabled, false));
            await Click(((LobbyGui) Ui.ActiveScreen!).OnboardingButton);
            await Client.WaitAssertion(() =>
            {
                var menu = Ui.WindowRoot.Children.OfType<RMCOnboardingWindow>().Single();
                var list = menu.FindControl<BoxContainer>("TrackList");
                Assert.That(list.ChildCount, Is.EqualTo(RMCOnboardingTracks.Default.Length - 1));
                menu.Close();
            });
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                new RMCOnboardingSelectTrackEvent(RMCOnboardingTrack.ZLevels, false)));
            await Pair.RunTicksSync(24);
            await Server.WaitAssertion(() => Assert.That(ServerSession!.AttachedEntity, Is.Null));
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CMUZLevelsCVars.Enabled, original));
        }
    }

    [Test]
    public async Task ZLevelsFromLobbyToCompletion()
    {
        var room = await StartAssessedCourse(RMCOnboardingTrack.ZLevels, true);
        MapId upper = default;
        EntityUid network = default;
        await Server.WaitAssertion(() =>
        {
            upper = LessonMaps(Student, RMCOnboardingTrack.ZLevels)[1];
            network = SEntMan.GetComponent<CMUZLevelMapComponent>(Xform(Student).MapUid!.Value).NetworkUid;
            CheckAir(Student);
        });

        await CheckStep("z-brief", 1, 14, true);
        await CheckStep("z-opening", 2, 14);
        await LookThroughOpening(true);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<CMUZLevelViewerComponent>(Student).LookUp, Is.False, "Solid ceiling"));
        await Walk(MoveButtons.Up, 0.32f);
        await CheckStep("z-glance", 3, 14);
        await Ability("CMUActionToggleLookUp");
        await CheckStep("z-focus", 4, 14);
        await LookThroughOpening(true);
        await CheckStep("z-lower", 5, 14);
        await Server.WaitAssertion(() => Assert.That(Xform(Student).MapID, Is.EqualTo(room)));
        await LookThroughOpening(false);
        await Ability("CMUActionToggleLookUp");
        await CheckStep("z-stairs", 6, 14);
        await Walk(MoveButtons.Left, -3.4f);
        await Walk(MoveButtons.Up, 3.35f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Xform(Student).MapID, Is.EqualTo(upper), $"Stair landing at {Xform(Student).Coordinates}");
            CheckAir(Student);
        });

        await CheckStep("z-edge", 7, 14);
        await Walk(MoveButtons.Right, -0.95f);
        await Walk(MoveButtons.Right | MoveButtons.Walk, 0.37f);
        await CheckStep("z-wield", 8, 14);
        await CheckCue<Control>();
        var lost = await Objective();
        await Server.WaitAssertion(() => Assert.That(Hands.TryDrop(Student, lost, At(0.5f, 2.4f)), Is.True));
        await AdvanceTime(2);
        await CheckStep("z-wield", 8, 14);
        var rifle = await Objective();
        await Server.WaitAssertion(() =>
        {
            Assert.That(rifle, Is.Not.EqualTo(lost), "The rifle fell through the opening.");
            Assert.That(SEntMan.EntityExists(lost), Is.False);
            Assert.That(Hands.GetActiveItem(Student), Is.EqualTo(rifle));
            Assert.That(Server.System<SharedGunSystem>().GetAmmoCount(rifle), Is.Positive);
        });

        await Press(ContentKeyFunctions.UseItemInHand);
        await CheckCue<ActionButton>();
        await EnsureCombat(true);
        await CheckStep("z-fire", 9, 14);

        await Server.WaitAssertion(() =>
        {
            var gun = (rifle, SEntMan.GetComponent<GunComponent>(rifle));
            Assert.That(Server.System<SharedGunSystem>().AttemptShoot(Student, gun, At(2.5f, 3.5f)), Is.True);
        });
        await AdvanceTime(0.7);
        await CheckStep("z-fire", 9, 14);

        await Press(CMUKeyFunctions.CMUToggleShootDownZLevel);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<CMUZLevelShootingSystem>().IsShootDownEnabled(Student), Is.True);
            Assert.That(Xform(SEntMan.GetEntity(Probe.Current!.Target!.Value)).MapID, Is.EqualTo(room));
        });
        for (var attempt = 0; attempt < 8 && Probe.Current?.Step == 9; attempt++)
        {
            await Server.WaitAssertion(() =>
            {
                var gun = (rifle, SEntMan.GetComponent<GunComponent>(rifle));
                // A normal click is expressed on the shooter's deck. The gun and the
                // opening must carry the projectile onto the lower map themselves.
                Assert.That(Server.System<SharedGunSystem>().AttemptShoot(Student, gun, At(0.5f, 0.5f)), Is.True);
            });
            await AdvanceTime(0.7);
        }

        await CheckStep("z-safe", 10, 14);
        await EnsureCombat(false);
        await CheckStep("z-peek", 11, 14);
        await Walk(MoveButtons.Right, 3.35f);
        var ladder = await Objective();
        await Server.WaitAssertion(() =>
        {
            var verbs = Server.System<SharedVerbSystem>();
            var peek = verbs.GetLocalVerbs(ladder, Student, typeof(AlternativeVerb))
                .Single(v => v.Text == Loc.GetString("cmu-zlevel-ladder-look-down"));
            verbs.ExecuteVerb(peek, Student, ladder);
        });
        await CheckStep("z-return", 12, 14);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Xform(Student).MapID, Is.EqualTo(upper));
            var watch = SEntMan.GetComponent<CMUZLevelLadderWatchingComponent>(Student);
            Assert.That(Xform(watch.PeekTarget!.Value).MapID, Is.EqualTo(room));
        });
        await Press(EngineKeyFunctions.MoveLeft);
        await CheckStep("z-descend", 13, 14);
        await Press(ContentKeyFunctions.ActivateItemInWorld, ladder);
        await Walk(MoveButtons.Left, 1.15f);
        await AdvanceTime(2.5);
        await CheckStep("z-descend", 13, 14);
        await Server.WaitAssertion(() => Assert.That(Xform(Student).MapID, Is.EqualTo(upper)));

        await Walk(MoveButtons.Right, 3.4f);
        await Press(ContentKeyFunctions.ActivateItemInWorld, ladder);
        await CheckStep("z-finish", 14, 14, true);
        await Server.WaitAssertion(() => Assert.That(Xform(Student).MapID, Is.EqualTo(room)));
        await CheckComplete(RMCOnboardingTrack.ZLevels, room, 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SharedMapSystem>().MapExists(upper), Is.False);
            Assert.That(SEntMan.EntityExists(network), Is.False);
        });
    }
}
