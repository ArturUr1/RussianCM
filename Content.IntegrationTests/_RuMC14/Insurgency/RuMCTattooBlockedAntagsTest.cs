using Content.IntegrationTests.Fixtures;
using Content.Shared.CMU14.Threats.Mobs.CLF;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Storage.EntitySystems;

namespace Content.IntegrationTests._RuMC14.Insurgency;

[TestFixture]
public sealed class RuMCTattooBlockedAntagsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestCase("MindRoleCannibal", true)]
    [TestCase("MindRoleSerialKiller", true)]
    [TestCase("MindRoleArsonist", false)]
    public async Task BlockedAntagsCannotBeOfferedTattoo(string antagRole, bool blocked)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var artist = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            SEntMan.EnsureComponent<CLFMemberComponent>(artist);
            var recruit = SSpawnAtPosition("CMMobHuman", map.GridCoords);

            var minds = Server.System<SharedMindSystem>();
            var mind = minds.GetOrCreateMind(ServerSession!.UserId);
            minds.TransferTo(mind, recruit);
            Server.System<SharedRoleSystem>().MindAddRole(mind, antagRole, silent: true);

            var gun = SSpawnAtPosition("AU14TattooGun", map.GridCoords);
            var ink = SSpawnAtPosition("AU14TattooInkCartridge", map.GridCoords);
            Assert.That(Server.System<SharedStorageSystem>().Insert(gun, ink, out _), Is.True);

            SEntMan.EventBus.RaiseLocalEvent(gun,
                new AfterInteractEvent(artist, gun, recruit, map.GridCoords, true));

            Assert.That(SEntMan.HasComponent<TattooPendingComponent>(recruit), Is.EqualTo(!blocked));
        });
    }
}
