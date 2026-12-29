using System.Linq;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CombatMode;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    private async Task WaitForLesson(string key, double timeout = 10)
    {
        for (var i = 0; i < timeout * 4 && Probe.Current?.Key != key; i++)
            await AdvanceTime(0.25);
        await Client.WaitAssertion(() => Assert.That(Probe.Current?.Key, Is.EqualTo(key)));
    }

    private async Task MoveTo(float x, float y)
    {
        await Server.WaitPost(() => Server.System<SharedTransformSystem>().SetCoordinates(Student, At(x, y)));
        await Pair.RunTicksSync(14);
    }

    private async Task EnsureCombat(bool enabled)
    {
        var combat = false;
        await Server.WaitPost(() => combat = Server.System<SharedCombatModeSystem>().IsInCombatMode(Student));
        if (combat != enabled)
            await ToggleCombat(enabled);
    }

    private async Task<EntityUid> Objective()
    {
        EntityUid uid = default;
        var highlight = Probe.Current?.Target;
        await Server.WaitAssertion(() =>
        {
            Assert.That(highlight, Is.Not.Null, Probe.Current?.Key);
            uid = SEntMan.GetEntity(highlight!.Value);
            Assert.That(Xform(uid).MapID, Is.EqualTo(Xform(Student).MapID));
        });
        return uid;
    }

    private async Task CheckPrivateHive()
    {
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var hive = hives.GetHive(Student);
            Assert.That(hive, Is.Not.Null);
            Assert.That(SEntMan.HasComponent<CMUTrainingHiveComponent>(hive!.Value.Owner), Is.True);
            Assert.That(hives.CMUIsHiveActive(hive.Value), Is.False);
            Assert.That(hive.Value.Comp.BurrowedLarvaEnabled, Is.False);
            Assert.That(SEntMan.HasComponent<XenoEvolutionComponent>(Student), Is.False);
            Assert.That(SEntMan.HasComponent<GhostRoleComponent>(Student), Is.False);
            Assert.That(SEntMan.GetComponent<XenoComponent>(Student).ContributesToVictory, Is.False);
            Assert.That(Xform(hive.Value.Owner).MapID, Is.EqualTo(Xform(Student).MapID));
        });
    }

    private async Task Ability(string id, EntityUid? target = null, bool checkCue = true)
    {
        if (checkCue)
        {
            Assert.That(Probe.Current?.Element, Is.EqualTo(id));
            await CheckCue<ActionButton>();
        }

        NetEntity action = default;
        NetEntity? destination = null;
        await Server.WaitAssertion(() =>
        {
            var entity = Server.System<SharedActionsSystem>().GetActions(Student).Single(a => Id(a.Owner) == id);
            Assert.That(entity.Comp.Enabled, Is.True, id);
            action = SEntMan.GetNetEntity(entity.Owner);
            if (target is { } victim)
            {
                var coordinates = $"{id} from {Xform(Student).Coordinates} to {Xform(victim).Coordinates}";
                var ability = SEntMan.GetComponent<EntityTargetActionComponent>(entity.Owner);
                Assert.That(Server.System<SharedActionsSystem>().ValidateEntityTarget(Student, victim, (entity.Owner, ability)),
                    Is.True, coordinates);
                Assert.That(Server.System<SharedRMCActionsSystem>().CanUseActionPopup(Student, entity.Owner, victim),
                    Is.True, coordinates);
                destination = SEntMan.GetNetEntity(victim);
            }
        });
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(destination is { } victim
            ? new RequestPerformActionEvent(action, victim, CGameTiming.CurTick)
            : new RequestPerformActionEvent(action, CGameTiming.CurTick)));
        await Pair.RunTicksSync(16);
    }

    private async Task ClawToDeath(EntityUid target)
    {
        await EnsureCombat(true);
        var defeated = false;
        for (var i = 0; i < 45 && !defeated; i++)
        {
            await Server.WaitAssertion(() =>
            {
                if (!SEntMan.EntityExists(target) || Server.System<MobStateSystem>().IsDead(target))
                {
                    defeated = true;
                    return;
                }
                var position = Xform(target).Coordinates.Position;
                if (!Interact.InRangeUnobstructed(Student, target))
                    Server.System<SharedTransformSystem>().SetCoordinates(Student, At(position.X, position.Y - 0.75f));
                var melee = Server.System<SharedMeleeWeaponSystem>();
                Assert.That(melee.TryGetWeapon(Student, out var weapon, out var component), Is.True);
                melee.AttemptLightAttack(Student, weapon, component!, target);
            });
            if (!defeated)
                await AdvanceTime(0.9);
        }
        Assert.That(defeated, Is.True, "A training target could not be killed with normal claws.");
    }
}
