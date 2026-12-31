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

    private static readonly EntProtoId<SkillPresetComponent> RiflemanSkillPreset = "AU14SkillPresetPlatoonRifleman";

    private void SpawnRoom(Lesson lesson)
    {
        var path = new ResPath(lesson.Track switch
        {
            RMCOnboardingTrack.FullNewbie => "/Maps/CMU14/Onboarding/Basics.yml",
            RMCOnboardingTrack.MilitaryEquipment => "/Maps/CMU14/Onboarding/Rifleman.yml",
            RMCOnboardingTrack.Medical => "/Maps/CMU14/Onboarding/FirstAid.yml",
            RMCOnboardingTrack.Requisitions => "/Maps/CMU14/Onboarding/Requisitions.yml",
            RMCOnboardingTrack.Corpsman => "/Maps/CMU14/Onboarding/Corpsman.yml",
            RMCOnboardingTrack.Drone => "/Maps/CMU14/Onboarding/Drone.yml",
            RMCOnboardingTrack.Predalien => "/Maps/CMU14/Onboarding/Predalien.yml",
            RMCOnboardingTrack.Deployment => "/Maps/CMU14/Onboarding/Deployment.yml",
            RMCOnboardingTrack.Tactics => "/Maps/CMU14/Onboarding/Tactics.yml",
            RMCOnboardingTrack.ZLevels => "/Maps/CMU14/Onboarding/ZLevels.yml",
            RMCOnboardingTrack.Engineering => "/Maps/CMU14/Onboarding/Engineering.yml",
            RMCOnboardingTrack.HiveLife => "/Maps/CMU14/Onboarding/HiveLife.yml",
            RMCOnboardingTrack.CombatCastes => "/Maps/CMU14/Onboarding/CombatCastes.yml",
            _ => throw new ArgumentOutOfRangeException(nameof(lesson.Track)),
        });
        var name = Loc.GetString("rmc-onboarding-map-name", ("track", Loc.GetString(lesson.Track.LocName())));
        lesson.Grid = LoadDeck(path, name, out lesson.Map);
        if (lesson.Track == RMCOnboardingTrack.ZLevels)
            LinkUpperDeck(lesson, name);

        CollectPoints(lesson);
        var coords = Transform(lesson.Points[RMCTrainingPoint.Entry]).Coordinates;
        var profile = _gameTicker.GetPlayerProfile(lesson.Player);
        var mob = lesson.Mob = lesson.Track.Category() == RMCOnboardingCategory.Xenos
            ? SpawnTrainingXeno(lesson, coords)
            : _stationSpawning.SpawnPlayerMob(coords, null, profile, null);
        EnsureComp<RMCTrainingActorComponent>(mob).User = lesson.Player.UserId;
        if (lesson.Track is RMCOnboardingTrack.MilitaryEquipment or RMCOnboardingTrack.Deployment or
            RMCOnboardingTrack.Tactics or RMCOnboardingTrack.Engineering or RMCOnboardingTrack.ZLevels)
            ApplyRiflemanSkills(mob);
        else if (lesson.Track == RMCOnboardingTrack.Medical)
            PrepareMedicine(lesson);

        RemoveRadio(mob);
        lesson.Mind = _mind.CreateMind(lesson.Player.UserId, profile.Name);
        _mind.TransferTo(lesson.Mind, mob);
    }

    private EntityUid LoadDeck(ResPath path, string name, out MapId mapId)
    {
        var options = DeserializationOptions.Default with { InitializeMaps = true };
        if (!_mapLoader.TryLoadMap(path, out var loadedMap, out var grids, options))
            throw new InvalidOperationException($"Could not load {path}.");

        mapId = loadedMap.Value.Comp.MapId;
        EnsureComp<RMCTrainingRoomComponent>(loadedMap.Value.Owner);
        var grid = grids.Single().Owner;
        _meta.SetEntityName(loadedMap.Value.Owner, name);
        if (grid != loadedMap.Value.Owner)
            _meta.SetEntityName(grid, name);

        return grid;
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
            if (lesson.Track is RMCOnboardingTrack.MilitaryEquipment or RMCOnboardingTrack.Tactics &&
                _lights.TryGetLight(child, out var light) && light.Enabled)
                lesson.Gear.Lights.Add(child);

            if (TryComp(child, out RMCTrainingPointComponent? point) && !lesson.Points.TryAdd(point.Kind, child))
                throw new InvalidOperationException($"Duplicate A.R.E.S. marker: {point.Kind}.");
        }

        if (lesson.Track is RMCOnboardingTrack.MilitaryEquipment or RMCOnboardingTrack.Tactics && lesson.Gear.Lights.Count == 0)
            throw new InvalidOperationException("The marine deck needs working light fixtures.");

        // Reject an incomplete deck before taking control of the player's mind.
        foreach (var point in Enum.GetValues<RMCTrainingPoint>())
        {
            var needed = lesson.Track switch
            {
                RMCOnboardingTrack.FullNewbie => point is RMCTrainingPoint.Entry or RMCTrainingPoint.Practice or RMCTrainingPoint.Target,
                RMCOnboardingTrack.MilitaryEquipment => point is not (RMCTrainingPoint.Supplies or RMCTrainingPoint.Practice),
                RMCOnboardingTrack.Medical => point is RMCTrainingPoint.Entry or RMCTrainingPoint.Supplies,
                RMCOnboardingTrack.Corpsman => point is RMCTrainingPoint.Entry or RMCTrainingPoint.Practice or
                    RMCTrainingPoint.Gear or RMCTrainingPoint.Supplies or RMCTrainingPoint.Target,
                RMCOnboardingTrack.Drone => point is RMCTrainingPoint.Entry or RMCTrainingPoint.Practice or
                    RMCTrainingPoint.Supplies or RMCTrainingPoint.Target,
                _ => point is RMCTrainingPoint.Entry or RMCTrainingPoint.Practice,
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

    private bool Wearing(Lesson lesson, EntityUid item, string slot) =>
        item.Valid && _inventory.TryGetSlotEntity(lesson.Mob, slot, out var worn) && item == worn;

    private void ApplyRiflemanSkills(EntityUid mob)
    {
        if (!RiflemanSkillPreset.TryGet(out var preset, _prototypes, _componentFactory))
            throw new InvalidOperationException($"Could not resolve rifleman skill preset {RiflemanSkillPreset}.");

        _skills.SetSkills(mob, new Dictionary<EntProtoId<SkillDefinitionComponent>, int>(preset.Skills));
    }
}
