// CMU14: RuCM A.R.E.S. training.
using Content.Shared._RMC14.Medical.CPR;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts.Events;
using Content.Shared.CMU14.Medical.Core;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task MedicalCourseFromLobbyToCompletion(bool targeted)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CMUMedicalCCVars.TargetedHealingEnabled, targeted));
        var room = await StartAssessedCourse(RMCOnboardingTrack.Medical, !targeted);
        await CheckStep("medical-move-patient", 1, 10);
        EntityUid patient = default;
        EntityUid pouch = default;
        await Server.WaitAssertion(() =>
        {
            patient = FindItem("CMMobHuman");
            pouch = FindItem("AU14PouchIFAKFill", Student);
            Assert.That(Inventory.TryGetSlotEntity(Student, "pocket1", out var equipped), Is.True);
            Assert.That(equipped, Is.EqualTo(pouch));
        });
        // Use the physical pulling joint through the opening, without moving the patient by hand.
        await Walk(MoveButtons.Right, 2.3f);
        await Walk(MoveButtons.Down, 0.6f);
        await Walk(MoveButtons.Left, 1.4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<PullingSystem>().TryStartPull(Student, patient), Is.True, "grab the casualty");
        });
        await AdvanceTime(0.5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Probe.Current!.Detail, Is.EqualTo("rmc-onboarding-bring-back"));
            Assert.That(Probe.Current.Target, Is.Not.Null);
            Assert.That(CEntMan.TryGetEntity(Probe.Current.Target!.Value, out _), Is.True, "Evacuation marker missing on client");
        });
        await Walk(MoveButtons.Right, 2.3f);
        await Walk(MoveButtons.Up, 3.6f);
        await Walk(MoveButtons.Left, 0.2f);
        await Server.WaitAssertion(() =>
        {
            var pull = SEntMan.GetComponent<PullableComponent>(patient);
            Assert.That(Server.System<PullingSystem>().TryStopPull(patient, pull, Student), Is.True);
        });
        await AdvanceTime(1);
        await CheckStep("medical-examine", 2, 10);
        await Examine(Student);
        await AdvanceTime(0.5);
        await CheckStep("medical-examine", 2, 10);
        await Examine(patient);
        await AdvanceTime(0.5);
        await CheckStep("medical-first-bleed", 3, 10);
        var pack = await TakeFromStorage(pouch, "AU14HemostaticGauzePacket");
        await Server.WaitAssertion(() => UseItem(pack));
        await AdvanceTime(2);
        if (targeted)
            await SelectZone(TargetBodyZone.LeftArm);
        EntityUid gauze = default;
        await Server.WaitAssertion(() =>
        {
            gauze = FindItem("AU14HemostaticGauze");
            if (!Hands.IsHolding(Student, gauze))
                Assert.That(Hands.TryPickupAnyHand(Student, gauze), Is.True, "pick up unwrapped gauze");
            UseOn(gauze, patient);
        });
        await AdvanceTime(6);
        await CheckStep("medical-second-bleed", 4, 10);
        if (targeted)
        {
            // A premature re-examination cannot substitute for treating the other injury.
            await Examine(patient);
            await AdvanceTime(0.5);
            await CheckStep("medical-second-bleed", 4, 10);
            await SelectZone(TargetBodyZone.RightLeg);
            await Server.WaitAssertion(() => UseOn(gauze, patient));
            await AdvanceTime(5);
        }
        await Examine(patient);
        await AdvanceTime(0.5);
        await CheckStep("medical-tramadol", 5, 10);
        await GivePill(pouch, patient, "AU14PacketPillsTramadol", "AU14PillCMUTramadol");
        await CheckStep("medical-tricordrazine", 6, 10);
        await GivePill(pouch, patient, "CMPacketPillsTricordrazine", "CMPillTricordrazine");
        await CheckStep("medical-recovery", 7, 10, true);
        await Server.WaitAssertion(() => Assert.That(Server.System<MobStateSystem>().IsAlive(patient), Is.True));
        await ConfirmBriefing();
        await CheckStep("medical-aftercare", 8, 10, true);
        await ConfirmBriefing();
        await CheckStep("medical-cpr", 9, 10);
        EntityUid dummy = default;
        await Server.WaitAssertion(() =>
        {
            EmptyHands();
            dummy = FindItem("RMCCPRDummy");
            Assert.That(Xform(dummy).Anchored, Is.True);
        });
        await Walk(MoveButtons.Up, 4.2f);
        if (targeted)
        {
            // The dummy records the first attempt but rejects a second one inside seven seconds.
            await Server.WaitAssertion(() => Interact.InteractHand(Student, dummy));
            await AdvanceTime(5);
            await Server.WaitAssertion(() => Interact.InteractHand(Student, dummy));
            await AdvanceTime(9);
            await CheckStep("medical-cpr", 9, 10);
            Assert.That(Probe.Current!.Detail, Is.EqualTo("rmc-onboarding-cpr-retry"));
        }
        for (var i = 1; i <= 3; i++)
        {
            await Server.WaitAssertion(() => Interact.InteractHand(Student, dummy));
            await AdvanceTime(8);
            await Server.WaitAssertion(() =>
            {
                var results = SEntMan.GetComponent<CPRDummyComponent>(dummy);
                Assert.That(results.CPRFailed, Is.EqualTo(targeted ? 1 : 0));
                Assert.That(results.CPRSuccess, Is.EqualTo(targeted ? i + 1 : i));
            });
            if (i < 3)
                await CheckStep("medical-cpr", 9, 10);
        }

        await CheckStep("medical-first-aid-finish", 10, 10, true);
        await ConfirmBriefing();
        await CheckComplete(RMCOnboardingTrack.Medical, room);
    }

    private async Task Examine(EntityUid entity)
    {
        NetEntity target = default;
        await Server.WaitPost(() => target = SEntMan.GetNetEntity(entity));
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(target, out var local), Is.True, "Examine target missing from client");
            Client.System<Content.Client.Examine.ExamineSystem>().DoExamine(local!.Value);
        });
    }

    private async Task SelectZone(TargetBodyZone zone)
    {
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new BodyZoneTargetSelectedMessage(zone)));
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedBodyZoneTargetingSystem>().TryGetExplicitSelection(Student), Is.EqualTo(zone)));
    }

    private void EmptyHands()
    {
        foreach (var held in Hands.EnumerateHeld(Student).ToArray())
            Assert.That(Hands.TryDrop(Student, held), Is.True, Id(held));
    }

    private async Task<EntityUid> TakeFromStorage(EntityUid storage, string id)
    {
        EntityUid item = default;
        NetEntity netStorage = default;
        NetEntity netItem = default;
        await Server.WaitAssertion(() =>
        {
            item = FindItem(id, storage);
            netItem = SEntMan.GetNetEntity(item);
            netStorage = SEntMan.GetNetEntity(storage);
            if (!Server.System<SharedUserInterfaceSystem>().IsUiOpen(storage, StorageComponent.StorageUiKey.Key, Student))
                Server.System<SharedStorageSystem>().OpenStorageUI(storage, Student);
            if (Hands.GetActiveItem(Student) != null)
                Hands.SwapHands(Student, true);
            Assert.That(Hands.GetActiveItem(Student), Is.Null, "need a free hand");
        });
        await AdvanceTime(1.5);
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new StorageInteractWithItemEvent(netItem, netStorage)));
        await AdvanceTime(1);
        await Server.WaitAssertion(() => Assert.That(Hands.IsHolding(Student, item), Is.True, $"take {id}"));
        return item;
    }

    private async Task GivePill(EntityUid pouch, EntityUid patient, string packetId, string pillId)
    {
        await Server.WaitAssertion(EmptyHands);
        var packet = await TakeFromStorage(pouch, packetId);
        var pill = await TakeFromStorage(packet, pillId);
        await Server.WaitAssertion(() => UseOn(pill, patient));
        await AdvanceTime(6);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(pill), Is.False, $"administer {pillId}"));
    }
}
