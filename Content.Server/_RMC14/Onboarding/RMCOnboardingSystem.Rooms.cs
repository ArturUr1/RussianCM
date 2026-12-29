// CMU14: RuCM A.R.E.S. training.
using System.Linq;
using Content.Server.Station.Systems;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Inventory;
using Content.Shared.Radio.Components;
using Robust.Server.GameObjects;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private StationSpawningSystem _stationSpawning = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private TransformSystem _transform = default!;

    private static readonly ResPath FirstLevelMap = new("/Maps/_RUCM/Guides/FirstLevel.yml");
    private static readonly ResPath MedicalLevelMap = new("/Maps/_RUCM/Guides/MedicalLevel.yml");
    private static readonly EntProtoId<SkillPresetComponent> RiflemanSkillPreset = "AU14SkillPresetPlatoonRifleman";

    private void SpawnRoom(Lesson lesson)
    {
        var medical = lesson.Track == RMCOnboardingTrack.Medical;
        var path = medical ? MedicalLevelMap : FirstLevelMap;
        var options = DeserializationOptions.Default with { InitializeMaps = true };
        if (!_mapLoader.TryLoadMap(path, out var loadedMap, out var grids, options))
            throw new InvalidOperationException($"Could not load {path}.");

        lesson.Map = loadedMap.Value.Comp.MapId;
        EnsureComp<RMCTrainingRoomComponent>(loadedMap.Value.Owner);
        lesson.Grid = grids.Single().Owner;
        var name = Loc.GetString("rmc-onboarding-map-name", ("track", Loc.GetString(lesson.Track.LocName())));
        _meta.SetEntityName(loadedMap.Value.Owner, name);
        _meta.SetEntityName(lesson.Grid, name);

        CollectPoints(lesson);
        var coords = Transform(lesson.Points[RMCTrainingPoint.Entry]).Coordinates;
        var profile = _gameTicker.GetPlayerProfile(lesson.Player);
        var mob = lesson.Mob = _stationSpawning.SpawnPlayerMob(coords, null, profile, null);
        EnsureComp<RMCTrainingActorComponent>(mob).User = lesson.Player.UserId;
        switch (lesson.Track)
        {
            case RMCOnboardingTrack.FullNewbie:
                lesson.Basics.Vendor = Place(lesson, "CMUOnboardingFood", RMCTrainingPoint.Dispenser);
                break;
            case RMCOnboardingTrack.MilitaryEquipment:
                ApplyRiflemanSkills(mob);
                lesson.Gear.UniformVendor = Place(lesson, "CMUOnboardingUniform", RMCTrainingPoint.Dispenser);
                break;
            case RMCOnboardingTrack.Medical:
                PreparePatient(lesson);
                break;
        }

        RemoveRadio(mob);
        lesson.Mind = _mind.CreateMind(lesson.Player.UserId, profile.Name);
        _mind.TransferTo(lesson.Mind, mob);
    }

    private void RemoveRadio(EntityUid mob)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities((mob, null, null)).ToArray())
        {
            if (HasComp<HeadsetComponent>(item))
                Del(item);
        }
    }

    private void CollectPoints(Lesson lesson)
    {
        var children = Transform(lesson.Grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (TryComp(child, out RMCTrainingPointComponent? point) && !lesson.Points.TryAdd(point.Kind, child))
                throw new InvalidOperationException($"Duplicate A.R.E.S. marker: {point.Kind}.");
        }

        // Reject an incomplete deck before taking control of the player's mind.
        foreach (var point in Enum.GetValues<RMCTrainingPoint>())
        {
            var needed = lesson.Track switch
            {
                RMCOnboardingTrack.FullNewbie => point is RMCTrainingPoint.Entry or RMCTrainingPoint.Dispenser,
                RMCOnboardingTrack.MilitaryEquipment => point != RMCTrainingPoint.Patient,
                RMCOnboardingTrack.Medical => point is RMCTrainingPoint.Entry or RMCTrainingPoint.Patient,
                _ => false,
            };
            if (needed && !lesson.Points.ContainsKey(point))
                throw new InvalidOperationException($"Missing A.R.E.S. marker: {point}.");
        }
    }

    private EntityUid Place(Lesson lesson, string prototype, RMCTrainingPoint point)
    {
        var item = SpawnAtPosition(prototype, Transform(lesson.Points[point]).Coordinates);
        Mark(lesson, item);
        return item;
    }

    private void Mark(Lesson lesson, EntityUid item)
    {
        EnsureComp<RMCTrainingAssetComponent>(item).User = lesson.Player.UserId;
    }

    private bool Near(Lesson lesson, EntityUid target, float range)
    {
        return !TerminatingOrDeleted(target) &&
               _transform.InRange(lesson.Mob, target, range);
    }

    private void ApplyRiflemanSkills(EntityUid mob)
    {
        if (!RiflemanSkillPreset.TryGet(out var preset, _prototypes, _componentFactory))
            throw new InvalidOperationException($"Could not resolve rifleman skill preset {RiflemanSkillPreset}.");

        _skills.SetSkills(mob, new Dictionary<EntProtoId<SkillDefinitionComponent>, int>(preset.Skills));
    }
}
