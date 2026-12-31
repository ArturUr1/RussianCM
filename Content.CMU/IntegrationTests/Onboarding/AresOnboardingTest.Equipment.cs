// CMU14: RuCM A.R.E.S. training.
using System.Linq;
using Content.Client._RMC14.Onboarding;
using Content.Client.Inventory;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Vendors;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.CombatMode;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands;
using Content.Shared.Input;
using Content.Shared.Light.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task EquipmentCourseFromLobbyToCompletion(bool throwFlare)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.CMUAutoIngestEnabled, throwFlare));
        var room = await StartAssessedCourse(RMCOnboardingTrack.MilitaryEquipment, throwFlare);
        await CheckStep("military-cryo", 1, 11);
        await Server.WaitAssertion(() =>
        {
            var pod = FindItem("CMUOnboardingPod");
            Assert.That(Server.System<SharedContainerSystem>().GetContainer(pod, "cm-hypersleep")
                .Contains(Student), Is.True);
            AssertLights(true);
        });
        var chamber = Probe.Current!.Target!.Value;
        await CheckSprite(chamber, "closed");
        await Press(EngineKeyFunctions.MoveUp);
        await CheckStep("take-food", 2, 11);
        await CheckSprite(chamber, "open");
        await Client.WaitAssertion(() =>
        {
            // A short tap can leave the student on the same tile as the open pod.
            var student = Client.ResolveDependency<IPlayerManager>().LocalEntity!.Value;
            var pod = CEntMan.GetEntity(chamber);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(pod).DrawDepth,
                Is.LessThan(CEntMan.GetComponent<SpriteComponent>(student).DrawDepth));
        });
        if (throwFlare)
        {
            await AdvanceTime(0.5);
            await CheckCue<AlertControl>();
        }
        await Walk(MoveButtons.Right, -1.63f);
        await Walk(MoveButtons.Up, -0.75f);
        var bar = await Vend("CMUOnboardingFood", "CMMarineProteinBar");
        await CheckStep("finish-food", 3, 11);
        // Two bites. With automatic ingestion the second one is already in progress.
        await Server.WaitAssertion(() => UseItem(bar));
        await AdvanceTime(2.5);
        await CheckStep("finish-food", 3, 11);
        if (!throwFlare)
            await Server.WaitAssertion(() => UseItem(bar));

        await CheckStep("military-vendors", 4, 11);
        await Walk(MoveButtons.Up, 1.29f);
        string[] outfit =
        [
            "AU14CamoUSCMFatigues", "CMBootsBlackFilled", "CMHandsBlackMarine", "AU14CamoM10Helmet",
            "AU14CamoArmorM3Smooth", "CMSatchelMarine", "CMBeltMarine", "RMCPouchFlareFilled",
        ];
        EntityUid pouch = default;
        foreach (var item in outfit)
        {
            await CheckStep("military-vendors", 4, 11);
            Assert.That(Probe.Current!.Element, Is.EqualTo(item));
            pouch = await Vend("CMUOnboardingGear", item);
        }
        await CheckStep("military-flare", 5, 11);
        await CheckCue<SlotButton>();
        await AdvanceTime(3);
        await Server.WaitAssertion(() =>
        {
            AssertLights(false);
            Assert.That(Inventory.TryGetSlotEntity(Student, Probe.Current!.Element!, out var worn), Is.True);
            Assert.That(worn, Is.EqualTo(pouch));
        });
        await Client.WaitAssertion(() =>
        {
            var button = (SlotButton) Client.System<RMCOnboardingSystem>().ResolveCue()!;
            Assert.That(button.SlotName, Is.EqualTo(Probe.Current!.Element));
            var user = Client.ResolveDependency<IPlayerManager>().LocalEntity!.Value;
            Client.System<ClientInventorySystem>().UIInventoryActivateItem(button.SlotName, user);
        });
        await Pair.RunTicksSync(16);
        EntityUid flare = default;
        await Server.WaitAssertion(() =>
        {
            flare = Hands.EnumerateHeld(Student).Single(uid => Id(uid) == "CMFlare");
            Assert.That(SEntMan.GetComponent<ExpendableLightComponent>(flare).Activated, Is.False);
        });
        await AdvanceTime(0.5);
        await CheckStep("military-flare", 5, 11);
        await Server.WaitAssertion(() => UseItem(flare));
        await CheckStep("military-throw-flare", 6, 11);
        await Server.WaitAssertion(() =>
        {
            AssertLights(false);
            Assert.That(SEntMan.GetComponent<ExpendableLightComponent>(flare).Activated, Is.True);
            if (throwFlare)
                Assert.That(Hands.ThrowHeldItem(Student, At(2.5f, 0.5f)), Is.True);
            else
                Assert.That(Hands.TryDrop(Student, flare), Is.True);
        });
        await CheckStep("military-weapons", 7, 11);
        await AdvanceTime(2);
        await Server.WaitAssertion(() => AssertLights(true));
        // Exercise both orders. A new player may click the magazine first.
        await Walk(MoveButtons.Up, 2.1f);
        const string rack = "CMUOnboardingWeapons";
        const string gunId = "RMCWeaponRifleM54C";
        const string magId = "CMMagazineRifleM54C";
        var first = await Vend(rack, throwFlare ? gunId : magId);
        await CheckStep("military-weapons", 7, 11);
        var last = await Vend(rack, throwFlare ? magId : gunId);
        var (rifle, mag) = throwFlare ? (first, last) : (last, first);
        await CheckStep("military-magazine", 8, 11);
        string? rifleHand = null;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hands.IsHolding(Student, rifle, out rifleHand), Is.True, "Rifle left on armour");
            Assert.That(Hands.IsHolding(Student, mag), Is.True, "Missing magazine in hand");
        });
        await ActivateHeldItem(mag);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestHandInteractUsingEvent(rifleHand!)));
        await CheckStep("military-wield", 9, 11);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedGunSystem>().GetAmmoCount(rifle), Is.GreaterThan(0)));
        await ActivateHeldItem(rifle);
        await Press(ContentKeyFunctions.UseItemInHand);
        await CheckStep("military-drone", 10, 11);
        await CheckCue<ActionButton>();
        await ToggleCombat(true);
        await AdvanceTime(2);

        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            target = FindItem("CMUOnboardingDrone");
            Assert.That(Server.System<MobStateSystem>().IsAlive(target), Is.True);
            Assert.That(SEntMan.GetComponent<WieldableComponent>(rifle).Wielded, Is.True);
        });
        await CheckSprite(Probe.Current!.Target!.Value, "alive");
        if (!throwFlare)
            await MissAndReload(rifle, mag);

        for (var shot = 0; shot < 36 && Probe.Current?.Step == 10; shot++)
        {
            await Server.WaitAssertion(() =>
            {
                var gun = (rifle, SEntMan.GetComponent<GunComponent>(rifle));
                Assert.That(Server.System<SharedGunSystem>().AttemptShoot(
                    Student, gun, Xform(target).Coordinates, target), Is.True, "shoot rifle");
            });
            await AdvanceTime(0.7);
            if (shot == 0)
                await CheckStep("military-drone", 10, 11);
        }
        await CheckStep("military-finish", 11, 11, true);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Probe.Current!.Target, Is.EqualTo(SEntMan.GetNetEntity(target)));
            Assert.That(Server.System<MobStateSystem>().IsDead(target), Is.True);
        });
        await Pair.RunTicksSync(8);
        await CheckSprite(Probe.Current!.Target!.Value, "dead");
        await CheckComplete(RMCOnboardingTrack.MilitaryEquipment, room);
    }

    private async Task CheckSprite(NetEntity target, string expected)
    {
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(target);
            var state = Client.System<SpriteSystem>().LayerGetRsiState((uid, null), 0);
            Assert.That(state.ToString(), Is.EqualTo(expected), "Incorrect training sprite on the base layer.");
        });
    }

    private async Task MissAndReload(EntityUid rifle, EntityUid magazine)
    {
        var guns = Server.System<SharedGunSystem>();
        var shots = 0;
        await Server.WaitAssertion(() =>
        {
            shots = guns.GetAmmoCount(rifle);
            Assert.That(shots, Is.InRange(1, 99));
        });
        for (var i = 0; i < shots; i++)
        {
            await Server.WaitAssertion(() =>
            {
                var gun = (rifle, SEntMan.GetComponent<GunComponent>(rifle));
                Assert.That(guns.AttemptShoot(Student, gun, At(3.5f, -1.5f)), Is.True, "Fire away from the drone");
            });
            await AdvanceTime(0.5);
        }
        await CheckStep("military-drone", 10, 11);
        await Server.WaitAssertion(() =>
        {
            Assert.That(guns.GetAmmoCount(rifle), Is.Zero);
            var vendor = SEntMan.GetComponent<CMAutomatedVendorComponent>(FindItem("CMUOnboardingWeapons"));
            var ammo = vendor.Sections.SelectMany(section => section.Entries).Single(e => e.Id == "CMMagazineRifleM54C");
            Assert.That(ammo.Amount, Is.EqualTo(99));
            if (SEntMan.GetComponent<WieldableComponent>(rifle).Wielded)
                UseItem(rifle);
        });
        await ToggleCombat(false);
        await AdvanceTime(1);
        await Server.WaitAssertion(() =>
        {
            var slots = Server.System<ItemSlotsSystem>();
            if (slots.GetItemOrNull(rifle, SharedGunSystem.MagazineSlot) != null)
                Assert.That(slots.TryEject(rifle, SharedGunSystem.MagazineSlot, Student, out _), Is.True);
        });
        var spare = await Vend("CMUOnboardingWeapons", "CMMagazineRifleM54C", magazine);
        await Server.WaitAssertion(() => UseOn(spare, rifle));
        await AdvanceTime(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(guns.GetAmmoCount(rifle), Is.GreaterThan(0));
            UseItem(rifle);
        });
        await ToggleCombat(true);
        await AdvanceTime(2);
    }

    private void AssertLights(bool expected)
    {
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        var count = 0;
        while (query.MoveNext(out var uid, out var md, out var xform))
        {
            if (xform.MapID != Xform(Student).MapID || md.EntityPrototype?.ID != "RMCLightFixtureDoubleAlwaysPoweredOffset")
                continue;
            Assert.That(Server.System<SharedPointLightSystem>().TryGetLight(uid, out var light), Is.True);
            Assert.That(light!.Enabled, Is.EqualTo(expected));
            count++;
        }
        Assert.That(count, Is.GreaterThan(0));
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
}
