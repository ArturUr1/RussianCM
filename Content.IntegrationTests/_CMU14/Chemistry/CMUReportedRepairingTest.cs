using Content.Shared._RuMC14.Chemistry; // RuMC edit
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.CMU14.Chemistry.Effects.Positive;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects; // RuMC edit

namespace Content.IntegrationTests.CMU14.Chemistry;

[TestFixture]
public sealed class CMUReportedRepairingTest
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "RA0039", Justification = "CMU14: This test supplies isolated mutable fixture data; prototype registration and inheritance are not exercised.")]
    [TestCase("CMBarricadeMetal", true)]
    [TestCase("CMUCombatDrone", true)]
    [TestCase("CMUFlamerDrone", true)]
    [TestCase("CMMobHuman", false)]
    public async Task RepairingTouchHealsEligibleTargetsOnly(string prototype, bool repairable)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        // RuMC edit start
        EntityUid target = default;
        FixedPoint2 before = default;
        // RuMC edit end
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            target = entities.SpawnEntity(prototype, map.GridCoords); // RuMC edit
            var damage = entities.System<DamageableSystem>();
            damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = 30, ["Heat"] = 30 } }, true);
            var reagent = new ReagentPrototype
            {
                Metabolisms = new ReagentMetabolisms
                {
                    Metabolisms = new()
                    {
                        ["Medicine"] = new ReagentEffectsEntry { Effects = [new Repairing { Potency = 2 }] },
                    },
                },
            };
            var quantity = new ReagentQuantity("Water", 1);
            before = damage.GetTotalDamage(target); // RuMC edit
            var reactive = entities.System<ReactiveSystem>();
            reactive.ReactionEntity(target, ReactionMethod.Ingestion, reagent, quantity);
            Assert.That(damage.GetTotalDamage(target), Is.EqualTo(before), "Contact repair is not an ingestion effect.");
            reactive.ReactionEntity(target, ReactionMethod.Touch, reagent, quantity);
            // RuMC edit start
            Assert.That(damage.GetTotalDamage(target), Is.EqualTo(before), "Contact repair is not instant.");
            Assert.That(entities.HasComponent<RuMCGradualRepairComponent>(target), Is.EqualTo(repairable));
            // RuMC edit end
        });
        // RuMC edit start
        if (repairable)
        {
            await pair.RunSeconds(3);
            await pair.Server.WaitAssertion(() =>
            {
                Assert.That(pair.Server.System<DamageableSystem>().GetTotalDamage(target), Is.EqualTo(before - (FixedPoint2)4),
                    "One unit repairs two brute and two burn on the intended inorganic targets.");
                Assert.That(pair.Server.EntMan.HasComponent<RuMCGradualRepairComponent>(target), Is.False);
            });
        }
        // RuMC edit end
        await pair.CleanReturnAsync();
    }
}
