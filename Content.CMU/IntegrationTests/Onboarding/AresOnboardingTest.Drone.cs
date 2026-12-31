using Content.Client.Actions;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Client._RMC14.Onboarding;
using Content.Shared.Damage.Systems;
using Content.Shared.Input;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Standing;
using Content.Shared.Weapons.Melee;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared._RMC14.Xenonids.Devour;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared._RMC14.Xenonids.Weeds;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task DroneCourseFromLobbyToCompletion(bool takeTime)
    {
        var room = await StartAssessedCourse(RMCOnboardingTrack.Drone, true);
        await CheckPrivateHive();
        await CheckStep("drone-welcome", 1, 23, true);
        await CheckStep("drone-move", 2, 23, true);
        await CheckStep("drone-health", 3, 23, true);
        await CheckCue<AlertControl>();
        await CheckStep("drone-plasma", 4, 23, true);
        await CheckCue<AlertControl>();
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<XenoPlasmaSystem>().HasPlasma(
                (Student, SEntMan.GetComponent<XenoPlasmaComponent>(Student)), 500), Is.True));
        await CheckStep("drone-damage", 5, 23, true);
        await CheckCue<AlertControl>();
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(Student).Int(), Is.GreaterThan(200)));
        await CheckStep("drone-weeds", 6, 23);
        await Ability("ActionXenoPlantWeeds");
        await CheckStep("drone-heal", 7, 23);
        await Ability("ActionXenoRest");
        await CheckStep("drone-recovery", 8, 23);
        await Ability("ActionXenoPheromones");
        await CheckCue<RadialMenuButton>();
        await Click(Client.System<RMCOnboardingSystem>().ResolveCue()!);
        await CheckStep("drone-recover", 9, 23);
        await WaitForLesson("drone-kill", 50);
        await CheckStep("drone-kill", 10, 23);
        var resting = false;
        await Server.WaitPost(() => resting = SEntMan.HasComponent<XenoRestingComponent>(Student));
        if (resting)
            await Ability("ActionXenoRest");
        var host = await Objective();
        await ClawToDeath(host);
        await CheckStep("drone-revive", 11, 23, true);
        await CheckStep("drone-tackle", 12, 23);
        host = await Objective();
        await Server.WaitAssertion(() => Assert.That(Server.System<MobStateSystem>().IsAlive(host), Is.True));
        await MoveTo(2.5f, 2.5f);
        await EnsureCombat(true);
        for (var retry = 0; retry < 32 && Probe.Current?.Key == "drone-tackle"; retry++)
        {
            await Server.WaitAssertion(() =>
            {
                var melee = Server.System<SharedMeleeWeaponSystem>();
                Assert.That(melee.TryGetWeapon(Student, out var weapon, out var component), Is.True);
                melee.AttemptDisarmAttack(Student, weapon, component!, host);
            });
            await AdvanceTime(1.3);
        }
        await CheckStep("drone-capture", 13, 23, true);
        await CheckStep("drone-parasite", 14, 23);
        await MoveTo(-2.5f, -1.5f);
        await Press(EngineKeyFunctions.Use, await Objective());
        await CheckStep("drone-infect", 15, 23);
        var parasite = await PickUp("CMUOnboardingParasite");
        await MoveTo(2.5f, 2.5f);
        await Server.WaitAssertion(() => UseOn(parasite, host));
        await CheckStep("drone-host", 16, 23, true);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<VictimInfectedComponent>(host), Is.True));
        await CheckStep("drone-site", 17, 23, true);
        var wall = await Objective();
        await CheckStep("drone-pull", 18, 23);
        await Press(ContentKeyFunctions.TryPullObject, host);
        await CheckStep("drone-haul", 19, 23);
        await CheckCue<AlertControl>();
        await Press(ContentKeyFunctions.ActivateItemInWorld);
        await CheckStep("drone-release", 20, 23, true);
        NetEntity netHost = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<DevouredComponent>(host), Is.True);
            netHost = SEntMan.GetNetEntity(host);
        });
        if (takeTime)
            await MoveTo(2.28f, -2.36f);
        else
            await MoveTo(2.5f, -2.5f);
        Assert.That(Probe.Current?.Element, Is.EqualTo("ActionXenoRegurgitate"));
        await CheckCue<ActionButton>();
        await Client.WaitAssertion(() =>
        {
            // The real button predicts feedback, but must not detach the infected host before the server replies.
            var button = (ActionButton) Client.System<RMCOnboardingSystem>().ResolveCue()!;
            var student = Client.ResolveDependency<IPlayerManager>().LocalEntity!.Value;
            var carried = CEntMan.GetComponent<TransformComponent>(CEntMan.GetEntity(netHost));
            Assert.That(carried.ParentUid, Is.EqualTo(student));
            Client.System<ActionsSystem>().TriggerAction(button.Action!.Value);
            Assert.That(carried.ParentUid, Is.EqualTo(student), "Predicted a host release during training");
        });
        await Pair.RunTicksSync(16);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<DevouredComponent>(host), Is.False));
        await Client.WaitAssertion(() =>
        {
            var student = Client.ResolveDependency<IPlayerManager>().LocalEntity!.Value;
            Assert.That(CEntMan.GetComponent<TransformComponent>(CEntMan.GetEntity(netHost)).ParentUid, Is.Not.EqualTo(student));
        });
        await CheckStep("drone-wall", 21, 23, true);
        await CheckStep("drone-nest", 22, 23);
        if (takeTime)
            await AdvanceTime(18); // Allow normal weeds to spread after the special hive weeds have spawned.
        await Press(ContentKeyFunctions.TryPullObject, host);
        await Server.WaitAssertion(() =>
        {
            var grid = Xform(wall).GridUid!.Value;
            var surface = SEntMan.GetComponent<XenoNestSurfaceComponent>(wall);
            Assert.That(Server.System<PullingSystem>().GetPulling(Student), Is.EqualTo(host), "Pull after regurgitation");
            Assert.That(Server.System<MobStateSystem>().IsDead(host), Is.False, "Dead host");
            Assert.That(Server.System<StandingStateSystem>().IsDown(host), Is.True, "Host stood up");
            var floor = (grid, SEntMan.GetComponent<MapGridComponent>(grid));
            var weeds = Server.System<SharedXenoWeedsSystem>();
            var tile = weeds.GetWeedsOnFloor(floor, Xform(wall).Coordinates);
            Assert.That(tile, Is.Not.Null, $"No floor weeds under {Id(wall)} at {Xform(wall).Coordinates}");
            Assert.That(weeds.IsOnHiveWeeds(floor, Xform(wall).Coordinates), Is.True, Id(tile!.Value.Owner));
            Assert.That(Server.System<XenoNestSystem>().CanNestPopup(Student, host, (wall, surface),
                out _, silent: true), Is.True, $"Surface at {Xform(wall).Coordinates}, drone at {Xform(Student).Coordinates}");
            Assert.That(Interact.InRangeUnobstructed(Student, wall), Is.True, "Wall out of reach");
        });
        await Press(EngineKeyFunctions.Use, wall);
        await AdvanceTime(0.5);
        Assert.That(Probe.Current?.Detail, Is.EqualTo("rmc-onboarding-drone-nesting"));
        Assert.That(Probe.Current?.Target, Is.Null, "Do not invite another click during nesting.");
        if (takeTime)
        {
            await AdvanceTime(3);
            await Press(EngineKeyFunctions.Use, wall);
            await AdvanceTime(1);
            await CheckStep("drone-nest", 22, 23);
            Assert.That(await Objective(), Is.EqualTo(wall), "Cancellation should restore the wall cue.");
            await Press(EngineKeyFunctions.Use, wall);
        }
        await CheckStep("drone-finish", 23, 23, true);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<XenoNestedComponent>(host), Is.True);
            Assert.That(SEntMan.HasComponent<VictimInfectedComponent>(host), Is.True);
        });
        await CheckComplete(RMCOnboardingTrack.Drone, room, 1);
    }
}
