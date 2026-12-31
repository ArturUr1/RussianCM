using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Medical.MedevacStretcher;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CMU14.Medical.Anatomy.Organs;
using Content.Shared.CMU14.Medical.Anatomy.Organs.Events;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Systems;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [Test]
    public async Task CorpsmanPracticeReadyTriageAndEvacuation()
    {
        const string drug = "CMInaprovalineAutoInjector";
        var track = RMCOnboardingTrack.Corpsman;
        var room = await StartAssessedCourse(track, true);
        await CheckStep("ward-prep", 1, 4);
        var ready = TaskPanel.FindControl<Button>("ReadyButton");
        Assert.That(ready.VisibleInTree, Is.True);
        await Click(ready);
        await AdvanceTime(2.5);
        await CheckStep("ward-prep", 1, 4);
        var satchel = await Vend("CMUOnboardingMedicalGear", "CMSatchelMedical");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryGetSlotEntity(Student, "back", out var bag), Is.True);
            Assert.That(bag, Is.EqualTo(satchel));
        });
        var injector = await Vend("CMUOnboardingMedicalStock", drug);
        var held = false;
        await Server.WaitPost(() => held = Hands.IsHolding(Student, injector));
        if (!held)
            await PickUp(drug);
        await Walk(MoveButtons.Right, 0.15f);
        await CheckCue<Button>();
        var fold = TaskPanel.FindControl<ContainerButton>("FoldButton");
        await Click(fold);
        Assert.That(ready.VisibleInTree, Is.True, "Folding the briefing must not hide the ready button");
        await Click(ready);
        await Click(fold);
        await CheckStep("ward-active", 2, 4);
        Assert.That(Probe.Current?.Practice, Is.True);
        Assert.That(ready.VisibleInTree, Is.False);
        Assert.That(TaskPanel.FindControl<ProgressBar>("Progress").VisibleInTree, Is.False);
        await AdvanceTime(8);
        var patient = await Objective();
        EntityUid stretcher = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Id(patient), Is.EqualTo("CMMobHuman"));
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(patient).Int(), Is.GreaterThan(30));
            stretcher = FindItem("CMUOnboardingStretcher");
            var transform = Server.System<SharedTransformSystem>();
            transform.SetCoordinates(Student, At(2.5f, -2.5f));
            transform.SetCoordinates(patient, At(3.5f, -1.5f));
        });
        await Pair.RunTicksSync(12);
        var buckle = Server.System<SharedBuckleSystem>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hands.IsHolding(Student, injector), Is.True);
            // Add the same indication on every random seed. This merely creates the injury.
            // The regular stretcher and a real vendor-issued dose must decide the two outcomes.
            var organ = Server.System<SharedBodySystem>().GetBodyOrgans(patient)
                .First(p => SEntMan.HasComponent<OrganHealthComponent>(p.Id) &&
                            Id(p.Id)!.Contains("Liver")).Id;
            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 200 } };
            var injury = new OrganDamagedEvent(patient, organ, damage, OrganDamageSource.Direct);
            SEntMan.EventBus.RaiseLocalEvent(organ, ref injury, broadcast: true);
            Assert.That(SEntMan.GetComponent<OrganHealthComponent>(organ).Stage,
                Is.GreaterThanOrEqualTo(OrganDamageStage.Failing));
            Assert.That(buckle.TryBuckle(patient, Student, stretcher), Is.True);
        });
        await AdvanceTime(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<BuckleComponent>(patient).Buckled, Is.False,
                "An unstabilized living casualty should be turned back.");
            UseOn(injector, patient);
        });
        await AdvanceTime(3);
        await Server.WaitAssertion(() =>
        {
            var solution = Server.System<SharedSolutionContainerSystem>();
            Assert.That(solution.TryGetSolution(patient, BloodstreamComponent.DefaultBloodSolutionName,
                out _, out var blood), Is.True);
            Assert.That(blood!.GetTotalPrototypeQuantity("CMInaprovaline").Int(), Is.Positive, "Injection failed");
            Assert.That(buckle.TryBuckle(patient, Student, stretcher), Is.True);
        });
        await AdvanceTime(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(patient), Is.True);
            Assert.That(Server.System<SharedAppearanceSystem>().TryGetData<bool>(stretcher,
                MedevacStretcherVisuals.MedevacingState, out var moving) && moving, Is.True);
        });
        await AdvanceTime(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(patient), Is.False, "Evacuation failed"));
        // Buckling oneself can drop held items. Check that safety interlock after treating the patient.
        await CheckStudentReleased(stretcher);
        await ExitPractice(track, room);
    }

    [Test]
    public async Task CorpsmanStretcherReleasesStudentBeforePatientsArrive()
    {
        const RMCOnboardingTrack track = RMCOnboardingTrack.Corpsman;
        var room = await StartCourse(track);
        await CheckStep("ward-prep", 1, 4);
        EntityUid stretcher = default;
        await Server.WaitPost(() =>
        {
            stretcher = FindItem("CMUOnboardingStretcher");
            var beside = Xform(stretcher).Coordinates.Offset(-Vector2.UnitX);
            Server.System<SharedTransformSystem>().SetCoordinates(Student, beside);
        });
        await Pair.RunTicksSync(12);
        await CheckStudentReleased(stretcher);

        // Reproduce the gap before an incoming wave without relying on a random patient count.
        await Click(TaskPanel.FindControl<Button>("ReadyButton"));
        await CheckStep("ward-active", 2, 4);
        await CheckStudentReleased(stretcher);
        await ExitPractice(track, room);
    }

    private async Task CheckStudentReleased(EntityUid stretcher)
    {
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(Student, Student, stretcher), Is.True));
        await AdvanceTime(1);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<BuckleComponent>(Student).Buckled, Is.False));
    }

    private async Task ExitPractice(RMCOnboardingTrack track, MapId room)
    {
        await ExitLesson();
        await Pair.RunTicksSync(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.Null);
            var user = ServerSession.UserId.UserId;
            var data = Server.ResolveDependency<Robust.Shared.ContentPack.IResourceManager>().UserData;
            Assert.That(data.Exists(new ResPath($"/ares/{user:N}/{track.Key()}-v1")), Is.False,
                "Open-ended sandbox sessions have no completion mark.");
            Assert.That(Server.System<SharedMapSystem>().MapExists(room), Is.False);
        });
    }
}
