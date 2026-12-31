using Content.Shared._RMC14.Input;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Input;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    private async Task ShootAt(EntityUid rifle, EntityUid target)
    {
        await Server.WaitAssertion(() =>
        {
            var gun = (rifle, SEntMan.GetComponent<GunComponent>(rifle));
            Assert.That(Server.System<SharedGunSystem>().AttemptShoot(
                Student, gun, Xform(target).Coordinates, target), Is.True, "shoot rifle");
        });
        await AdvanceTime(0.7);
    }

    private async Task ClearSector(EntityUid rifle, int step)
    {
        for (var i = 0; i < 32 && Probe.Current?.Step == step; i++)
            await ShootAt(rifle, await Objective());
    }

    [Test]
    public async Task TacticsFromLobbyToCompletion()
    {
        var room = await StartAssessedCourse(RMCOnboardingTrack.Tactics, true);
        await CheckStep("tactics-kit", 1, 14, true);
        await CheckCue<Control>();
        var rifle = await Objective();
        await CheckStep("tactics-inspect", 2, 14);
        var original = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Id(rifle), Is.EqualTo("RMCWeaponRifleM54C"));
            Assert.That(Hands.GetActiveItem(Student), Is.EqualTo(rifle));
            Assert.That(Server.System<SharedGunSystem>().GetAmmoCount(rifle), Is.InRange(4, 6));
            original = Server.System<ItemSlotsSystem>().GetItemOrNull(rifle, SharedGunSystem.MagazineSlot)!.Value;
        });
        var item = Probe.Current!.Target!.Value;
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new ExamineSystemMessages.RequestExamineInfoMessage(item, 1)));
        await CheckStep("tactics-eject", 3, 14);
        await CheckCue<Control>();
        await Press(ContentKeyFunctions.AltUseItemInHand);
        await CheckStep("tactics-load", 4, 14);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<ItemSlotsSystem>().GetItemOrNull(rifle, SharedGunSystem.MagazineSlot), Is.Null);
            if (Hands.IsHolding(Student, original))
                Assert.That(Hands.TryDrop(Student, original), Is.True);
        });
        await Pair.RunTicksSync(16);
        var full = await Objective();
        Assert.That(full, Is.Not.EqualTo(original));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Interact.InRangeUnobstructed(Student, full), Is.True);
            Assert.That(Hands.TryPickupAnyHand(Student, full), Is.True);
        });
        await ActivateHeldItem(full);
        await Server.WaitAssertion(() => UseOn(full, rifle));
        await CheckStep("tactics-mode", 5, 14);
        await ActivateHeldItem(rifle);
        await CheckCue<Control>();
        for (var i = 0; i < 3 && Probe.Current!.Step == 5; i++)
            await Press(CMKeyFunctions.RMCCycleFireMode);
        await CheckStep("tactics-light", 6, 14);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<GunComponent>(rifle).SelectedMode, Is.EqualTo(SelectiveFire.SemiAuto));
            AssertLights(false);
        });
        await CheckCue<Control>();
        await Press(CMKeyFunctions.RMCActivateAttachableRail);
        await CheckStep("tactics-spot", 7, 14);
        await MoveTo(0.5f, -2.5f);
        await CheckStep("tactics-cover", 8, 14);
        await Server.WaitAssertion(() => AssertLights(true));
        await Press(ContentKeyFunctions.UseItemInHand);
        await EnsureCombat(true);
        await MoveTo(0.5f, -1.5f);
        await CheckStep("tactics-moving", 9, 14);
        var first = await Objective();
        var before = Xform(first).Coordinates;
        await AdvanceTime(1);
        await Server.WaitAssertion(() => Assert.That(Xform(first).Coordinates, Is.Not.EqualTo(before)));
        await ClearSector(rifle, 9);
        await CheckStep("tactics-hold", 10, 14);
        var ally = await Objective();
        await AdvanceTime(3.2);
        await ShootAt(rifle, ally);
        await AdvanceTime(2.5);
        // Firing during a crossing resets its timer, and never kills the ally.
        await CheckStep("tactics-hold", 10, 14);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<MobStateSystem>().IsAlive(ally), Is.True);
            Assert.That(Server.System<MobStateSystem>().IsDead(first), Is.True);
        });
        await CheckStep("tactics-retreat", 11, 14);
        await MoveTo(0.5f, -4.5f);
        await CheckStep("tactics-group", 12, 14);
        await MoveTo(1.5f, -4.5f);
        await CheckStep("tactics-defense", 13, 14);
        await ClearSector(rifle, 13);
        await CheckStep("tactics-finish", 14, 14, true);
        Assert.That(Probe.Current!.Status, Is.Not.Empty);
        await CheckComplete(RMCOnboardingTrack.Tactics, room, 1);
    }
}
