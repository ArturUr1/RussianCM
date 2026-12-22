using System.Numerics;
using Content.Client.CMU14.Lighting;
using Content.Client.Weapons.Ranged.Systems;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CCVar;
using Content.Shared.CMU14.Lighting;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using ClientEye = Robust.Shared.Graphics.Eye;

namespace Content.IntegrationTests.CMU14.Lighting;

[TestFixture]
public sealed class CinematicLightingMuzzleTest : GameTest
{
    [Test]
    public async Task LauncherAndRifleUseLiveBarrelRotationAndRespectFlashSuppression()
    {
        var map = await Pair.CreateTestMap();
        var weapons = new List<NetEntity>();
        await Server.WaitPost(() =>
        {
            Server.PlayerMan.SetAttachedEntity(ServerSession!, map.Grid.Owner);
            foreach (var id in new[] { "RuMCWeaponLauncherRPG32", "RuMCWeaponLauncherDisposable", "RMCWeaponRifleM54C" })
                weapons.Add(SEntMan.GetNetEntity(SEntMan.SpawnEntity(id, map.GridCoords)));
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var config = Client.ResolveDependency<IConfigurationManager>();
            var preset = config.GetCVar(CCVars.CMUCinematicLighting);
            var suppress = config.GetCVar(CCVars.DisableFlashEffect);
            var reducedMotion = config.GetCVar(CCVars.ReducedMotion);
            var transform = CEntMan.System<SharedTransformSystem>();
            var lights = CEntMan.System<SharedPointLightSystem>();
            var reactive = CEntMan.System<CinematicReactiveLightSystem>();
            var system = CEntMan.System<CinematicLightingSystem>();
            var coords = transform.GetMapCoordinates(CEntMan.GetEntity(weapons[0]));
            var eye = new ClientEye { Position = coords };
            var sources = new List<CinematicLightSource>();
            var effect = CEntMan.SpawnEntity("MuzzleFlashEffect", coords);
            try
            {
                config.SetCVar(CCVars.CMUCinematicLighting, 3);
                config.SetCVar(CCVars.DisableFlashEffect, false);
                config.SetCVar(CCVars.ReducedMotion, false);
                var light = lights.EnsureLight(effect);
                GunSystem.ConfigureMuzzleFlashLight(effect, light, lights);
                var radius = light.Radius;
                var power = light.Energy;
                Check(weapons[0], 37, true);
                Check(weapons[1], -121, true);
                Check(weapons[2], 90, false);
                config.SetCVar(CCVars.DisableFlashEffect, true);
                Collect();
                Assert.That(sources.Exists(s => s.Uid == effect), Is.False);
                config.SetCVar(CCVars.DisableFlashEffect, false);
                config.SetCVar(CCVars.ReducedMotion, true);
                Collect();
                Assert.That(sources.Exists(s => s.Uid == effect), Is.False);
                Assert.That(light.Radius, Is.EqualTo(radius));
                Assert.That(light.Energy, Is.EqualTo(power));
            }
            finally
            {
                CEntMan.DeleteEntity(effect);
                config.SetCVar(CCVars.DisableFlashEffect, suppress);
                config.SetCVar(CCVars.ReducedMotion, reducedMotion);
                config.SetCVar(CCVars.CMUCinematicLighting, preset);
            }

            void Check(NetEntity weapon, int degrees, bool launcher)
            {
                var angle = Angle.FromDegrees(degrees);
                transform.SetWorldRotationNoLerp(effect, angle);
                reactive.MuzzleFlash(effect, CEntMan.GetEntity(weapon));
                Collect();
                Assert.That(sources.Exists(s => s.Uid == effect), Is.True);
                var shot = sources.Find(s => s.Uid == effect);
                var axis = CinematicReactiveLightSystem.MuzzleAxis(shot);
                Assert.That(Vector2.Distance(new Vector2(axis.X, axis.Y), angle.ToVec()), Is.LessThan(0.001f));
                Assert.That(axis.Z > 0.5f, Is.EqualTo(launcher), "Only a launcher should emit a rear jet.");
                Assert.That(shot.Profile.EmissionSize.X, Is.GreaterThan(shot.Profile.EmissionSize.Y));
                Assert.That(shot.Energy, Is.Positive);
            }

            void Collect() => system.CollectSources(coords.MapId,
                Box2.CenteredAround(coords.Position, new Vector2(12)), eye, sources);
        });
        await Server.WaitPost(() =>
        {
            foreach (var weapon in weapons)
                SEntMan.DeleteEntity(SEntMan.GetEntity(weapon));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, null);
        });
    }
}
