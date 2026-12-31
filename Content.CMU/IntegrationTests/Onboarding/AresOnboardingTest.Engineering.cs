using System.Linq;
using Content.Client.CMU14.Construction;
using Content.Client.CMU14.Fob;
using Content.Server.CMU14.Fob;
using Content.Shared._RMC14.Barricade.Components;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.CMU14.Fob;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ClientConstruction = Content.Client.Construction.ConstructionSystem;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    private async Task LayPlan(string recipe, int x, Direction facing = Direction.North)
    {
        await Press(ContentKeyFunctions.OpenCraftingMenu);
        await CheckCue<Control>();
        var pane = Ui.WindowRoot.Children.OfType<GmodConstructionMenu>().Single();
        await Client.WaitAssertion(() =>
        {
            var proto = Client.ResolveDependency<IPrototypeManager>().Index<ConstructionPrototype>(recipe);
            var card = Client.System<Content.Client._RMC14.Onboarding.RMCOnboardingSystem>().ResolveCue();
            Assert.That(card, Is.InstanceOf<ContainerButton>());
            Assert.That(card!.Name, Is.EqualTo(proto.Name), "Highlighted the wrong recipe");
            pane.Close();
        });
        NetCoordinates tile = default;
        await Server.WaitPost(() => tile = SEntMan.GetNetCoordinates(At(x + 0.5f, 0.5f)));
        await Client.WaitAssertion(() =>
        {
            var build = Client.System<ClientConstruction>();
            var plan = Client.ResolveDependency<IPrototypeManager>().Index<ConstructionPrototype>(recipe);
            Assert.That(build.TrySpawnGhost(plan, CEntMan.GetCoordinates(tile), facing, out var ghost), Is.True);
            build.TryStartConstruction(ghost!.Value);
        });
        await Pair.RunTicksSync(16);
    }

    private async Task LeaveOnFloor(EntityUid item)
    {
        await Server.WaitAssertion(() => Assert.That(Hands.TryDrop(Student, item), Is.True, Id(item)));
        await Pair.RunTicksSync(10);
    }

    private async Task ApplyHeld(EntityUid item, EntityUid target)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Interact.InRangeUnobstructed(Student, target), Is.True, $"Reach {Id(target)} with {Id(item)}");
            UseOn(item, target);
        });
        await Pair.RunTicksSync(10);
    }

    private async Task WeldSection(EntityUid welder, EntityUid section)
    {
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(section).Float(), Is.Positive));
        await ApplyHeld(welder, section);
        for (var i = 0; i < 28; i++)
        {
            await AdvanceTime(0.5);
            var done = false;
            await Server.WaitPost(() => done = Server.System<DamageableSystem>().GetTotalDamage(section) <= 0);
            if (done)
                return;
        }
        Assert.Fail("Welder did not repair the barricade");
    }

    [Test]
    public async Task EngineeringFromLobbyToCompletion()
    {
        const string metal = "AU14BarricadeMetalRecipe";
        var room = await StartAssessedCourse(RMCOnboardingTrack.Engineering, true);
        await CheckStep("engineer-kit", 1, 20);
        var sheets = await PickUp("CMSheetMetal");
        await CheckStep("engineer-menu", 2, 20);
        await MoveTo(-0.5f, -0.5f);
        await LayPlan(metal, -1, Direction.South);
        await AdvanceTime(4);
        await CheckStep("engineer-menu", 2, 20);
        await LayPlan(metal, -1);
        await CheckStep("engineer-line", 3, 20);
        await CheckStep("engineer-anchor", 4, 20);
        await MoveTo(1.5f, -0.5f);
        await LayPlan(metal, 1);
        await CheckStep("engineer-wire", 5, 20);
        await MoveTo(-0.5f, -0.5f);
        await Press(ContentKeyFunctions.SwapHands);
        var wire = await PickUp("BarbedWire1");
        var left = await Objective();
        await ApplyHeld(wire, left);
        await CheckStep("engineer-gate", 6, 20);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<BarbedComponent>(left).IsBarbed, Is.True));
        await MoveTo(0.5f, -0.5f);
        await ActivateHeldItem(sheets);
        await LayPlan("AU14BarricadeMetalDoorRecipe", 0);
        await CheckStep("engineer-open", 7, 20);
        await LeaveOnFloor(sheets);
        var gate = await Objective();
        await Server.WaitAssertion(() => Interact.UserInteraction(Student, Xform(gate).Coordinates, gate));
        await CheckStep("engineer-close", 8, 20);
        await AdvanceTime(0.8);
        await Server.WaitAssertion(() => Interact.UserInteraction(Student, Xform(gate).Coordinates, gate));
        await CheckStep("engineer-repair", 9, 20);
        await MoveTo(1.5f, -0.5f);
        var welder = await PickUp("CMWelder");
        await Server.WaitAssertion(() => UseItem(welder));
        await AdvanceTime(1);
        var right = await Objective();
        await WeldSection(welder, right);
        await CheckStep("engineer-unbolt", 10, 20);
        await Server.WaitAssertion(() => UseItem(welder));
        await LeaveOnFloor(welder);
        await MoveTo(-1.5f, -1.5f);
        var wrench = await PickUp("CMWrench");
        await MoveTo(-0.5f, -0.5f);
        await ApplyHeld(wrench, left);
        await AdvanceTime(5);
        await Server.WaitAssertion(() => Assert.That(Xform(left).Anchored, Is.True));
        await MoveTo(-2.5f, -1.5f);
        var obstacle = await Objective();
        await ApplyHeld(wrench, obstacle);
        await CheckStep("engineer-remove", 11, 20);
        await LeaveOnFloor(wrench);
        var driver = await PickUp("CMScrewdriver");
        await ApplyHeld(driver, obstacle);
        await AdvanceTime(2.5);
        await LeaveOnFloor(driver);
        var crowbar = await PickUp("CMCrowbar");
        await ApplyHeld(crowbar, obstacle);
        await CheckStep("engineer-clear", 12, 20);
        await LeaveOnFloor(crowbar);
        await PickUp("CMWrench");
        await MoveTo(-4.5f, -1.5f);
        var sensor = await Objective();
        var bank = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(obstacle), Is.False);
            bank = FindItem("CMUFobNetwork");
            var reserve = Server.System<CMUFobReserveSystem>();
            Assert.That(reserve.TryGetNetwork("govfor", out _), Is.False, "Training registered a round bank");
            Assert.That(Server.System<CMUFobMapSystem>().CanPlaceUtility(bank,
                Server.System<SharedTransformSystem>().GetWorldPosition(sensor)), Is.False);
        });
        await ApplyHeld(wrench, sensor);
        await AdvanceTime(6);
        await CheckStep("engineer-clear", 12, 20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Xform(sensor).Anchored, Is.False);
            Assert.That(Hands.TryPickupAnyHand(Student, sensor), Is.True);
        });
        await MoveTo(-0.5f, -2.5f);
        await LeaveOnFloor(sensor);
        await CheckStep("engineer-generator", 13, 20);
        var generator = await Objective();
        await ActivateHeldItem(wrench);
        await MoveTo(4.5f, -1.5f);
        await ApplyHeld(wrench, generator);
        await CheckStep("engineer-charge", 14, 20);
        await Server.WaitAssertion(() => Assert.That(Interact.InteractionActivate(Student, generator), Is.True));
        await CheckStep("engineer-platform", 15, 20);
        await Server.WaitAssertion(() =>
        {
            var reserve = SEntMan.GetComponent<CMUFobNetworkComponent>(bank);
            Assert.That(reserve.BackupUsed, Is.True);
            Assert.That(reserve.StoredReserve, Is.EqualTo(TimeSpan.FromMinutes(10)));
            Assert.That(Server.System<CMUFobReserveSystem>().TryUseBackup((bank, reserve)), Is.False);
        });
        await ApplyHeld(wrench, await Objective());
        await CheckStep("engineer-console", 16, 20);
        await MoveTo(5.5f, -2.5f);
        var console = await Objective();
        await ApplyHeld(wrench, console);
        await CheckStep("engineer-reserve", 17, 20);
        await Server.WaitAssertion(() => Assert.That(Interact.InteractionActivate(Student, console), Is.True));
        await CheckStep("engineer-power", 18, 20);
        await CheckCue<Button>();
        var panel = Ui.WindowRoot.Children.OfType<CMUFobControlWindow>().Single();
        await Click(panel.Activate);
        await AdvanceTime(2);
        await CheckStep("engineer-power", 18, 20);
        await CheckStep("engineer-hold", 19, 20);
        await Server.WaitAssertion(() =>
        {
            var reserve = SEntMan.GetComponent<CMUFobNetworkComponent>(bank);
            Assert.That(reserve.State, Is.EqualTo(CMUFobReserveState.Active));
            Assert.That(Server.System<CMUFobReserveSystem>().TryGetNetwork("govfor", out _), Is.False);
        });
        await LeaveOnFloor(wrench);
        await MoveTo(1.5f, -0.5f);
        await PickUp("CMWelder");
        await Server.WaitAssertion(() => UseItem(welder));
        await AdvanceTime(5);
        await WeldSection(welder, right);
        await CheckStep("engineer-hold", 19, 20);
        await MoveTo(-0.5f, -0.5f);
        await AdvanceTime(5);
        await WeldSection(welder, left);
        await CheckStep("engineer-finish", 20, 20, true);
        await CheckComplete(RMCOnboardingTrack.Engineering, room, 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(bank), Is.False, "Leaked the private reserve");
            Assert.That(Server.System<CMUFobReserveSystem>().TryGetNetwork("govfor", out _), Is.False);
        });
    }
}
