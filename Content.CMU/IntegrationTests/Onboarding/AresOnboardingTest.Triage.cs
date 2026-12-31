using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CMU14.Medical.Presentation.HUD;
using Content.Server._RMC14.Onboarding;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Content.Shared.CMU14.Medical.Core;
using Content.Shared.CMU14.Medical.Injuries.Trauma;
using Content.Shared.CMU14.Medical.Injuries.Wounds;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Rejuvenate;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [Test]
    public async Task CorpsmanTriageBandageAndNextWave()
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CMUMedicalCCVars.TargetedHealingEnabled, true));
        var track = RMCOnboardingTrack.Corpsman;
        var room = await StartCourse(track);
        await CheckStep("ward-prep", 1, 4);
        var entrance = await Objective();
        var gauze = await Vend("CMUOnboardingMedicalStock", "AU14HemostaticGauze");
        await Walk(MoveButtons.Right, 0.15f);
        await Click(TaskPanel.FindControl<Button>("ReadyButton"));
        await CheckStep("ward-active", 2, 4);
        var firstWave = Probe.Current!.Token;
        await AdvanceTime(9);
        var patient = await Objective();
        var casualties = new List<EntityUid>();
        EntityUid arm = default;
        await Server.WaitAssertion(() =>
        {
            var names = SEntMan.GetComponent<MetaDataComponent>(patient).EntityName;
            var query = SEntMan.EntityQueryEnumerator<RMCTrainingAssetComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                if (meta.EntityName == names && Xform(uid).MapID == room && Id(uid) == "CMMobHuman")
                    casualties.Add(uid);
            }
            Assert.That(casualties, Has.Count.InRange(1, 3));
            Assert.That(casualties, Does.Contain(patient));
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(patient).Int(), Is.Positive);

            // The first delivery must be reachable from the ready marker without covering the medic.
            var spot = Xform(entrance).LocalPosition;
            Assert.That(casualties.All(c => (Xform(c).LocalPosition - spot).Length() > 0.6f), Is.True);
            var firstArrival = spot + Vector2.UnitX;
            patient = casualties.Single(c => (Xform(c).LocalPosition - firstArrival).Length() < 0.5f);

            // Replace the random first wave with one reproducible wound before the next ward tick.
            // The actual discharge and wave transition must still follow an ordinary player action.
            foreach (var casualty in casualties)
                SEntMan.EventBus.RaiseLocalEvent(casualty, new RejuvenateEvent());
            arm = Server.System<SharedBodySystem>().GetBodyChildren(patient).Single(p =>
                p.Component.PartType == BodyPartType.Arm && p.Component.Symmetry == BodyPartSymmetry.Left).Id;
            var injury = new DamageSpecifier { DamageDict = { ["Slash"] = 15 } };
            Assert.That(Server.System<SharedBodyPartHealthSystem>().TryApplyPartDamage(patient, arm, injury,
                mechanism: CMUTraumaMechanism.Generic, impact: DamageImpact.MeleeSlash, ignoreResistance: true), Is.True);
            Assert.That(Server.System<SharedCMUWoundsSystem>().HasActiveSurfaceBleeding(arm), Is.True);
        });
        await AdvanceTime(1);
        Assert.That(await Objective(), Is.EqualTo(patient));
        Assert.That(Probe.Current?.Detail, Is.EqualTo("rmc-onboarding-ward-blood"));
        Assert.That(Probe.Current?.Zone, Is.EqualTo(TargetBodyZone.LeftArm));
        await CheckCue<BodyZoneTargetWidget>();
        await ActivateHeldItem(gauze);
        await SelectZone(TargetBodyZone.LeftArm);
        await Press(EngineKeyFunctions.Use, patient);
        await AdvanceTime(7);
        await Server.WaitAssertion(() =>
        {
            foreach (var casualty in casualties)
                Assert.That(SEntMan.EntityExists(casualty), Is.False, $"Undischarged casualty {casualty}");
        });
        Assert.That(Probe.Current?.Key, Is.EqualTo("ward-active"));
        Assert.That(Probe.Current?.Token, Is.Not.EqualTo(firstWave));
        Assert.That(casualties, Does.Not.Contain(await Objective()));
        await ExitPractice(track, room);
    }
}
