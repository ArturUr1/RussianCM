using System.Linq;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Actions;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    private async Task AimAbility(string id, EntityUid target)
    {
        Assert.That(Probe.Current?.Element, Is.EqualTo(id));
        await CheckCue<ActionButton>();
        NetEntity action = default;
        NetCoordinates coordinates = default;
        await Server.WaitAssertion(() =>
        {
            var entity = Server.System<SharedActionsSystem>().GetActions(Student).Single(a => Id(a.Owner) == id);
            Assert.That(entity.Comp.Enabled, Is.True, id);
            action = SEntMan.GetNetEntity(entity.Owner);
            coordinates = SEntMan.GetNetCoordinates(Xform(target).Coordinates);
        });
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(
            new RequestPerformActionEvent(action, coordinates, CGameTiming.CurTick)));
        await Pair.RunTicksSync(16);
    }

    [TestCase(0, "Runner", "hide", "leap")]
    [TestCase(1, "Defender", "crest", "sweep")]
    [TestCase(2, "Sentinel", "slow", "scatter")]
    [TestCase(3, "Warrior", "punch", "fling")]
    [TestCase(4, "Lurker", "cloak", "pounce")]
    [TestCase(5, "Spitter", "charge", "acid")]
    [TestCase(6, "Hivelord", "weeds", "wall")]
    public async Task CombatCastesFromLobbyToCompletion(int choice, string expected, string first, string second)
    {
        var room = await StartAssessedCourse(RMCOnboardingTrack.CombatCastes, true);
        await CheckStep("castes-intro", 1, 8, true);
        await CheckStep("castes-pick", 2, 8);
        await OpenCastePicker();
        await PickCaste(choice, 7, expected);
        await CheckStep("castes-scout", 3, 8);
        await MoveTo(0.5f, 2.5f);
        await CheckStep("castes-" + first, 4, 8);
        var target = await Objective();
        switch (first)
        {
            case "hide":
                await Ability("ActionXenoHide");
                break;
            case "crest":
                await Ability("ActionXenoToggleCrest");
                break;
            case "slow":
                await AimAbility("ActionXenoSlowingSpit", target);
                break;
            case "punch":
                await MoveTo(0.5f, 0.5f);
                await Ability("ActionXenoPunch", target);
                break;
            case "cloak":
                await Ability("ActionXenoTurnInvisible");
                break;
            case "charge":
                await Ability("ActionXenoChargeSpit");
                break;
            case "weeds":
                await MoveTo(0.5f, 4.5f);
                Assert.That(Probe.Current?.Detail, Is.EqualTo("rmc-onboarding-castes-foundation"));
                await Ability("ActionXenoPlantWeeds", checkCue: false);
                await AdvanceTime(1);
                await CheckStep("castes-weeds", 4, 8);
                await MoveTo(0.5f, 2.5f);
                await Ability("ActionXenoPlantWeeds");
                break;
        }
        await CheckStep("castes-" + second, 5, 8);
        await AdvanceTime(2.5);
        switch (second)
        {
            case "leap":
                await AimAbility("ActionXenoLeap", target);
                break;
            case "sweep":
                await Ability("ActionXenoToggleCrest");
                await MoveTo(0.5f, 0.5f);
                await Ability("ActionXenoTailSweep");
                break;
            case "scatter":
                await AimAbility("ActionXenoScatteredSpit", target);
                break;
            case "fling":
                var coords = Xform(target).Coordinates.Position;
                await MoveTo(coords.X, coords.Y + 0.85f);
                await Ability("ActionXenoFling", target);
                break;
            case "pounce":
                await AimAbility("ActionXenoPounce", target);
                break;
            case "acid":
                await AimAbility("ActionXenoSpit", target);
                break;
            case "wall":
                var wall = await Objective();
                var ready = false;
                // Growth and the HUD cue are replicated independently. Verify both before aiming.
                for (var i = 0; i < 40 && (!ready || Probe.Current?.Element != "ActionXenoSecreteStructure"); i++)
                {
                    await AdvanceTime(0.5);
                    await Server.WaitPost(() => ready = Server.System<SharedXenoWeedsSystem>().IsOnWeeds(wall));
                }

                Assert.That(ready, Is.True, "The resin spot must be on weeds");
                await Server.WaitAssertion(() =>
                {
                    var misplaced = new XenoSecreteStructureAttemptEvent(At(1.5f, 2.5f));
                    SEntMan.EventBus.RaiseLocalEvent(Student, ref misplaced);
                    Assert.That(misplaced.Cancelled, Is.True, "Keep the retreat open");
                });
                await AimAbility("ActionXenoSecreteStructure", wall);
                break;
        }
        await CheckStep("castes-break", 6, 8);
        await AdvanceTime(3);
        await MoveTo(0.5f, 5.5f);
        await CheckStep("castes-recover", 7, 8);
        await Ability("ActionXenoRest");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<XenoRestingComponent>(Student), Is.True, "Rest was not accepted");
            Assert.That(Server.System<SharedXenoWeedsSystem>().IsOnFriendlyWeeds(Student), Is.True);
        });
        for (var i = 0; i < 50 && Probe.Current?.Step == 7; i++)
            await AdvanceTime(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SharedXenoWeedsSystem>().IsOnFriendlyWeeds(Student), Is.True);
            var damage = Server.System<DamageableSystem>().GetTotalDamage(Student);
            Assert.That(damage.Float(), Is.Zero, "Health must be full while resting on friendly weeds");
        });
        await CheckStep("castes-finish", 8, 8, true);
        await CheckComplete(RMCOnboardingTrack.CombatCastes, room, 1);
    }
}
