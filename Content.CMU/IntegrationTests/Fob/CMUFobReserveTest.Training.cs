using Content.Server._RMC14.Onboarding;
using Content.Shared.CMU14.Fob;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.Fob;

public sealed partial class CMUFobReserveTest
{
    [Test]
    public async Task PrivateTrainingBankCannotUseOrReplaceTheRoundReserve()
    {
        await SetupNetwork();
        var room = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var student = SEntMan.SpawnAttachedTo(null, room.GridCoords);
            var device = SEntMan.SpawnAttachedTo("CMUFobGenerator", room.GridCoords);
            var map = SEntMan.GetComponent<TransformComponent>(student).MapUid!.Value;
            SEntMan.AddComponent<RMCTrainingRoomComponent>(map);
            SEntMan.AddComponent<RMCTrainingActorComponent>(student);
            SEntMan.AddComponent<RMCTrainingAssetComponent>(device);

            Assert.That(Reserve.TryCreateNetwork(student, "training", out _), Is.False);
            Assert.That(Reserve.TryGetNetworkFor(device, "govfor", out _), Is.False);
            Assert.That(Reserve.TryGetNetworkFor(_site, "govfor", out var live), Is.True);
            Assert.That(live.Owner, Is.EqualTo(_network.Owner));
            var stored = live.Comp.StoredReserve;

            var bank = Reserve.CreateTrainingNetwork(student, new Box2(-4, -4, -1, -1));
            Assert.That(Reserve.TryGetNetworkFor(device, "govfor", out var local), Is.True);
            Assert.That(local.Owner, Is.EqualTo(bank).And.Not.EqualTo(live.Owner));
            Assert.That(Reserve.TryGetNetworkFor(device, "opfor", out _), Is.False);
            Assert.That(Reserve.CanAccessFaction(device, student, "govfor"), Is.True);
            Assert.That(Reserve.CanAccessFaction(device, student, "opfor"), Is.False);
            Assert.That(Reserve.CanAccessFaction(device, _site, "govfor"), Is.False);
            Assert.That(Reserve.TryUseBackup(local), Is.True);
            Assert.That(Reserve.TryGetNetwork("govfor", out var current), Is.True);
            Assert.That(current.Owner, Is.EqualTo(live.Owner));
            Assert.That(current.Comp.StoredReserve, Is.EqualTo(stored));
            Assert.That(current.Comp.BackupUsed, Is.False);

            SEntMan.DeleteEntity(bank);
            Assert.That(Reserve.TryGetNetworkFor(device, "govfor", out _), Is.False);
            Assert.That(Reserve.TryUseBackup(current), Is.True);
            CleanupRound();
        });
    }
}
