// CMU14: RuCM A.R.E.S. training.
using Content.Shared._RMC14.Armor.Magnetic;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [Test]
    public async Task EquipmentCourseFromLobbyToCompletion()
    {
        var room = await StartAssessedCourse(RMCOnboardingTrack.MilitaryEquipment, true);
        await CheckStep("military-uniform", 1, 9);
        // Chat must never stand in for actually wearing the uniform.
        await Server.WaitPost(() => Server.System<Content.Server.Chat.Systems.ChatSystem>().TrySendInGameICMessage(
            Student, "Training", Content.Shared.Chat.InGameICChatType.Speak, false, player: ServerSession!));
        await Walk(Content.Shared.Movement.Systems.MoveButtons.Down, -1.35f);
        await CheckStep("military-uniform", 1, 9);
        await Vend("CMUOnboardingUniform", "AU14CamoUSCMFatigues");
        await CheckStep("military-vendors", 2, 9);
        await Vend("CMUOnboardingGear", "AU14PouchIFAKFill");
        await Vend("CMUOnboardingArmor", "AU14CamoM10Helmet");
        await Vend("CMUOnboardingArmor", "AU14CamoArmorM3Smooth");
        var rifle = await Vend("CMUOnboardingWeapons", "RMCWeaponRifleM54CMK1Unloaded");
        await Server.WaitAssertion(() =>
        {
            if (!Hands.IsHolding(Student, rifle))
                Assert.That(Hands.TryPickupAnyHand(Student, rifle), Is.True, "Take rifle off back");
        });

        await CheckStep("military-vendors", 2, 9);
        var mag = await Vend("CMUOnboardingWeapons", "CMMagazineRifleM54CMK1");
        await CheckStep("military-magazine", 3, 9);
        await Server.WaitAssertion(() => UseOn(mag, rifle));
        await AdvanceTime(2);
        await CheckStep("military-drone", 4, 9);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SharedGunSystem>().GetAmmoCount(rifle), Is.GreaterThan(0));
            UseItem(rifle);
        });
        await ToggleCombat(true);
        await AdvanceTime(2);
        // Fire actual rounds. A single shot can miss due to simulated weapon spread.
        for (var shot = 0; shot < 8; shot++)
        {
            await Server.WaitAssertion(() =>
            {
                var target = FindItem("RMCTargetXeno");
                Assert.That(SEntMan.GetComponent<WieldableComponent>(rifle).Wielded, Is.True, "wield rifle");
                var gun = (rifle, SEntMan.GetComponent<GunComponent>(rifle));
                Assert.That(Server.System<SharedGunSystem>().AttemptShoot(
                    Student, gun, Xform(target).Coordinates, target), Is.True, "shoot rifle");
            });
            await AdvanceTime(0.8);
            if (TaskWindow.FindControl<Robust.Client.UserInterface.Controls.ProgressBar>("Progress").Value == 5)
                break;
        }
        await CheckStep("military-sling", 5, 9);
        await ToggleCombat(false);
        await Server.WaitAssertion(() => UseItem(rifle));
        await AdvanceTime(1);
        var sling = await Vend("CMUOnboardingWeapons", "AU14AttachmentTwoPointSling");
        await Server.WaitAssertion(() => UseOn(sling, rifle));
        await AdvanceTime(6);
        await CheckStep("military-drop-sling", 6, 9);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<RMCMagneticItemComponent>(rifle), Is.True);
            SelectHand(rifle);
            Assert.That(Hands.TryDrop(Student, rifle), Is.True);
        });
        await AdvanceTime(2);
        await CheckStep("military-grenade-pickup", 7, 9);
        EntityUid grenade = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryGetSlotEntity(Student, "suitstorage", out var returned), Is.True);
            Assert.That(returned, Is.EqualTo(rifle), "sling failed to return the weapon");
            grenade = FindItem("CMUOnboardingGrenade");
            Assert.That(Hands.TryPickup(Student, grenade), Is.True);
        });
        await AdvanceTime(1);
        await CheckStep("military-grenade-throw", 8, 9);

        // A real miss must supply a new grenade without repeating the uniform exercise.
        await ThrowGrenade(grenade, 3.5f, -0.5f);
        await CheckStep("military-grenade-throw", 8, 9);
        await Server.WaitAssertion(() =>
        {
            var next = FindItem("CMUOnboardingGrenade");
            Assert.That(next, Is.Not.EqualTo(grenade));
            grenade = next;
            Assert.That(Hands.TryPickup(Student, next), Is.True);
        });
        await AdvanceTime(1);
        await ThrowGrenade(grenade, 0.5f, 3.5f);
        await CheckStep("military-finish", 9, 9, true);
        await ConfirmBriefing();
        await CheckComplete(RMCOnboardingTrack.MilitaryEquipment, room);
    }

    private async Task ToggleCombat(bool enabled)
    {
        NetEntity toggle = default;
        await Server.WaitAssertion(() =>
        {
            var action = SEntMan.GetComponent<CombatModeComponent>(Student).CombatToggleActionEntity;
            Assert.That(action, Is.Not.Null, "The trainee must have a combat action");
            toggle = SEntMan.GetNetEntity(action!.Value);
        });
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(
            new RequestPerformActionEvent(toggle, CGameTiming.CurTick)));
        await Pair.RunTicksSync(16);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedCombatModeSystem>().IsInCombatMode(Student), Is.EqualTo(enabled)));
    }

    private async Task ThrowGrenade(EntityUid grenade, float x, float y)
    {
        await Server.WaitAssertion(() => UseItem(grenade));
        await AdvanceTime(0.5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hands.ThrowHeldItem(Student, At(x, y)), Is.True, "throw armed grenade");
        });
        await AdvanceTime(8);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(grenade), Is.False, "detonation"));
    }
}
