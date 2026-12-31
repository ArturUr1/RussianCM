using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Vendors;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task RequisitionsCourseAndPractice(bool serveOutsideFirst)
    {
        const string attachments = "CMUOnboardingReqAttachments";
        const string gear = "CMUOnboardingReqGear";
        const string ammo = "CMUOnboardingReqAmmo";
        const string extraMag = "CMMagazineRifleM54CExt";
        const string grenade = "CMGrenadeHighExplosive";
        var track = RMCOnboardingTrack.Requisitions;
        var room = await StartAssessedCourse(track, true);
        await CheckStep("req-desk", 1, 5);
        await Walk(MoveButtons.Up, 0.27f);
        await CheckStep("req-first", 2, 5);
        await AdvanceTime(3.2);
        Assert.That(Probe.Current?.Element, Is.EqualTo("RMCAttachmentMagneticHarness"));
        await ClickVend(attachments, "RMCM5Bayonet");
        await CheckStep("req-first", 2, 5);
        await Server.WaitAssertion(() =>
        {
            var parcel = FindItem("CMUOnboardingParcel");
            Assert.That(SEntMan.GetComponent<CMUTrainingParcelComponent>(parcel).Product.ToString(), Is.EqualTo("RMCM5Bayonet"));
            Assert.That(Xform(parcel).Coordinates.Position.X, Is.InRange(-1f, 0f));
            Assert.That(Xform(parcel).Coordinates.Position.Y, Is.InRange(0f, 1f));
        });
        await ClickVend(attachments, "RMCAttachmentMagneticHarness");
        await ClickVend(attachments, "RMCAttachmentExtendedBarrel", expectClosed: true);
        await CheckStep("req-second", 3, 5);
        await ClickVend(gear, grenade);
        await ClickVend(gear, "RMCGunCaseRifleM54CE2", expectClosed: true);
        await CheckStep("req-pair", 4, 5);
        await AdvanceTime(3.2);
        Assert.That(Probe.Current?.Element, Is.EqualTo(extraMag));

        async Task FillCounter()
        {
            await ClickVend(attachments, "RMCAttachmentGyroscopicStabilizer", expectClosed: true);
            await ClickVend(gear, "RMCM54CMK1Case");
            await ClickVend(gear, grenade);
        }

        if (!serveOutsideFirst)
            await FillCounter();
        await ClickVend(ammo, extraMag, expectClosed: true);
        var magazine = await PickUp("CMUOnboardingParcel");
        await CheckStep("req-pair", 4, 5);
        var outside = await Objective();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Id(outside), Is.EqualTo("CMMobHuman"));
            SelectHand(magazine);
            Assert.That(Hands.ThrowHeldItem(Student, Xform(outside).Coordinates), Is.True);
        });
        await AdvanceTime(1.25);
        await Server.WaitAssertion(() =>
        {
            var landed = SEntMan.EntityExists(magazine) ? Xform(magazine).Coordinates.ToString() : "removed";
            Assert.That(SEntMan.EntityExists(outside), Is.False, $"Magazine stopped at {landed}");
        });
        if (serveOutsideFirst)
        {
            await CheckStep("req-pair", 4, 5);
            await FillCounter();
        }

        await CheckStep("req-success", 5, 5, true);
        if (serveOutsideFirst)
        {
            await WaitForLesson("req-practice", 21);
            await CheckNarration("req-practice", 6);
            Assert.That(Probe.Current?.Practice, Is.True);
            var customer = await Objective();
            await AdvanceTime(3.2);
            for (var count = 0; count < 4 && Probe.Current?.Element != null; count++)
            {
                var item = Probe.Current.Element;
                var vendor = await Objective();
                string? rack = null;
                await Server.WaitPost(() => rack = Id(vendor));
                await ClickVend(rack!, item);
            }
            await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(customer), Is.False));
            await AdvanceTime(3);
            Assert.That(Probe.Current?.Key, Is.EqualTo("req-practice"));
            Assert.That(await Objective(), Is.Not.EqualTo(customer));
        }
        await ExitLesson();
        await CheckComplete(track, room, 1);
    }
}
