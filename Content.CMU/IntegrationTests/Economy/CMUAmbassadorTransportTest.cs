using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Ambassador;
using Content.Server.CMU14.WorldMarket;
using Content.Shared.CMU14.Ambassador;
using Content.Shared.CMU14.WorldMarket;
using Content.Shared._RuMC14.Reinforcements;

namespace Content.IntegrationTests.CMU14.Economy;

[TestFixture]
public sealed class CMUAmbassadorTransportTest : GameTest
{
    [Test]
    public async Task MedicalTransportConsumesTheFactionCooldownButSuppliesDoNot()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var system = Server.System<AmbassadorConsoleSystem>();
            var world = Server.System<WorldMarketSystem>();
            var market = world.EnsureMarket();
            var first = SEntMan.SpawnEntity("AU14AmbassadorConsoleUPP", map.GridCoords);
            var second = SEntMan.SpawnEntity("AU14AmbassadorConsoleUPP", map.GridCoords);
            var a = SComp<AmbassadorConsoleComponent>(first);
            var b = SComp<AmbassadorConsoleComponent>(second);
            var faction = a.FactionName;
            var call = new RuMCReinforcementCall(faction, "Medical assistance");
            var destination = second.Id.ToString();
            var medics = new MotherOrderMessage("RUMCMotherTransportMedical", destination) { Actor = first };
            var relief = new MotherOrderMessage("RUMCMotherSupportRedCross") { Actor = second };
            var supplies = new MotherOrderMessage("RUMCMotherTransportSupplies", destination) { Actor = second };
            try
            {
                market.Comp.MotherPoints[faction] = 100;
                var previous = a.NextCallInAt;
                system.MotherOrder(first, a, medics, call);
                var remaining = world.PointsOf(faction);
                var cooldown = a.NextCallInAt;
                Assert.That(remaining, Is.LessThan(100));
                Assert.That(cooldown, Is.GreaterThan(previous));
                Assert.That(b.NextCallInAt, Is.EqualTo(cooldown));

                // A prompt submitted from a second console must recheck the first order.
                system.MotherOrder(second, b, relief, call);
                system.MotherOrder(first, a, medics, call);
                Assert.That(world.PointsOf(faction), Is.EqualTo(remaining));
                system.MotherOrder(second, b, supplies, null);
                Assert.That(world.PointsOf(faction), Is.LessThan(remaining));
                Assert.That(a.NextCallInAt, Is.EqualTo(cooldown));
            }
            finally
            {
                SEntMan.DeleteEntity(first);
                SEntMan.DeleteEntity(second);
                SEntMan.DeleteEntity(market.Owner);
            }
        });
    }
}
