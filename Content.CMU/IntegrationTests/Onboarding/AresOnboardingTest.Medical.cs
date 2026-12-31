// CMU14: RuCM A.R.E.S. training.
using Content.Client.CMU14.Medical.Presentation.HUD;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts.Events;
using Content.Shared.CMU14.Medical.Core;
using Content.Shared.CMU14.Medical.Injuries.Shrapnel;
using Content.Shared.CMU14.Medical.Injuries.Wounds;
using Content.Shared.Input;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task MedicalCourseFromLobbyToCompletion(bool targeted)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CMUMedicalCCVars.TargetedHealingEnabled, targeted));
        var room = await StartAssessedCourse(RMCOnboardingTrack.Medical, !targeted);
        await CheckStep("medical-welcome", 1, 13, true);
        await CheckStep("medical-brute", 2, 13, true);
        if (targeted)
        {
            await AdvanceTime(0.5);
            await CheckCue<AlertControl>();
        }
        await CheckStep("medical-examine", 3, 13);
        await CheckCue<HandButton>();
        await Press(EngineKeyFunctions.Use);
        await CheckStep("medical-bicaridine", 4, 13);
        await Walk(MoveButtons.Up, 1.58f);
        var pen = await PickUp("CMUOnboardingBicaridine");
        await CheckStep("medical-bicaridine", 4, 13);
        await CheckCue<HandButton>();
        await ActivateHeldItem(pen);
        await Press(ContentKeyFunctions.UseItemInHand);
        await CheckStep("medical-burn", 5, 13, true);
        await CheckStep("medical-kelotane", 6, 13);
        var burn = await PickUp("CMUOnboardingKelotane");
        await ActivateHeldItem(burn);
        await Press(ContentKeyFunctions.UseItemInHand);
        await CheckStep("medical-pain", 7, 13, true);
        await CheckStep("medical-tramadol", 8, 13);
        var pain = await PickUp("CMUOnboardingTramadol");
        await ActivateHeldItem(pain);
        await Press(ContentKeyFunctions.UseItemInHand);
        await CheckStep("medical-overdose", 9, 13, true);
        await CheckCue<RichTextLabel>();
        await CheckStep("medical-bleed", 10, 13, true);
        EntityUid chest = default;
        await Server.WaitAssertion(() =>
        {
            chest = Server.System<SharedBodySystem>().GetBodyChildren(Student)
                .Single(p => p.Component.PartType == BodyPartType.Torso).Id;
            Assert.That(Server.System<SharedCMUWoundsSystem>().HasActiveSurfaceBleeding(chest), Is.True);
        });
        await CheckStep("medical-gauze", 11, 13);
        var gauze = await PickUp("AU14HemostaticGauze");
        await ActivateHeldItem(gauze);
        await CheckCue<BodyZoneTargetWidget>();
        if (targeted)
        {
            await SelectZone(TargetBodyZone.LeftArm);
            await Press(EngineKeyFunctions.Use);
            await AdvanceTime(5);
            await CheckStep("medical-gauze", 11, 13);
            await SelectZone(TargetBodyZone.Chest);
        }
        await Press(EngineKeyFunctions.Use);
        await CheckStep("medical-shrapnel", 12, 13);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SharedCMUWoundsSystem>().HasActiveSurfaceBleeding(chest), Is.False);
            Assert.That(Server.System<SharedCMUShrapnelSystem>().GetTotalShrapnel(Student).Fragments, Is.EqualTo(1));
        });
        if (targeted)
        {
            await AdvanceTime(1);
            await CheckCue<AlertControl>();
        }
        var knife = await PickUp("RMCM5Bayonet");
        await CheckStep("medical-shrapnel", 12, 13);
        await ActivateHeldItem(knife);
        await Press(ContentKeyFunctions.UseItemInHand);
        await CheckStep("medical-finish", 13, 13, true);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SharedCMUShrapnelSystem>().GetTotalShrapnel(Student).Fragments, Is.Zero);
            Assert.That(Server.System<MobStateSystem>().IsAlive(Student), Is.True);
        });
        await CheckComplete(RMCOnboardingTrack.Medical, room);
    }

    private async Task SelectZone(TargetBodyZone zone)
    {
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new BodyZoneTargetSelectedMessage(zone)));
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedBodyZoneTargetingSystem>().TryGetExplicitSelection(Student), Is.EqualTo(zone)));
    }
}
