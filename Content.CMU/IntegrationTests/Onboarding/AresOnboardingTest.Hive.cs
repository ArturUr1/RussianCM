using Content.Server.CMU14.Threats;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Xenonids.Hive;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [Test]
    public async Task TrainingHiveCannotGainReinforcements()
    {
        var room = await StartCourse(RMCOnboardingTrack.Drone);
        await CheckPrivateHive();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var training = hives.GetHive(Student)!.Value;
            var regular = SEntMan.Spawn("CMXenoHive");
            var threat = new ThreatSelectedEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref threat);
            hives.ChangeBurrowedLarva(training, 10);
            Assert.That(training.Comp.BurrowedLarva, Is.Zero);
            var hijack = new DropshipHijackStartEvent(null);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref hijack);
            Assert.That(SEntMan.HasComponent<HijackBurrowedSurgeComponent>(regular), Is.True);
            Assert.That(SEntMan.HasComponent<HijackBurrowedSurgeComponent>(training.Owner), Is.False);
            SEntMan.DeleteEntity(regular);
        });
        await Pair.RunTicksSync(10);
        await CheckPrivateHive();
        await ExitPractice(RMCOnboardingTrack.Drone, room);
    }
}
