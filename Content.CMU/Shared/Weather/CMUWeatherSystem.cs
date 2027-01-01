using System.Linq;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Light;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Light.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weather;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     CMU weather, layered on the status-effect weather in <see cref="SharedWeatherSystem"/>.
///     <list type="bullet">
///         <item>Weather is set across a whole z-network at once, so every floor of a map shares it.</item>
///         <item>Map weather cycles roll warned weather events (.Cycle.cs, .Warnings.cs).</item>
///         <item>The panel and command start, end and tune cycles (.Admin.cs).</item>
///         <item>One check decides what weather reaches: roofs, areas and tents (.Exposure.cs).</item>
///         <item>Running events smother fires, dilute acid, wash decals and hurt the exposed (.Effects.cs).</item>
///     </list>
///     The weather cycle and its sirens were first ported from RMC-14 (RMC-14#9907).
/// </summary>
public sealed partial class CMUWeatherSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private SharedWeatherSystem _weather = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private RMCAmbientLightSystem _ambientLight = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private CMUSharedZLevelsSystem _zLevels = default!;

    private EntityQuery<BlockWeatherComponent> _blockQuery;

    public override void Initialize()
    {
        base.Initialize();
        _blockQuery = GetEntityQuery<BlockWeatherComponent>();

        SubscribeLocalEvent<CMUWeatherCycleComponent, MapInitEvent>(OnCycleMapInit);
        SubscribeLocalEvent<CMUWeatherSirenComponent, DamageChangedEvent>(OnSirenDamaged);
        SubscribeLocalEvent<CMUWeatherSirenComponent, ExaminedEvent>(OnSirenExamined);
        InitializeCycle();
    }

    public override void Update(float frameTime)
    {
        if (_net.IsServer)
            UpdateCycles(frameTime);
    }

    private void OnCycleMapInit(Entity<CMUWeatherCycleComponent> ent, ref MapInitEvent args)
        => InitializeMapCycle(ent);

    // Keep authored storms on Shiva. Legacy snow maps still need a cycle after their floors are linked.
    public void ConfigureWinter(Entity<CMUWeatherCycleComponent> ent)
    {
        if (ent.Comp.WeatherEvents.Count != 0)
            return;

        // A collection expression emits CollectionsMarshal.SetCount, which the client sandbox disallows.
        ent.Comp.WeatherEvents = new List<CMUWeatherEvent>(2)
        {
            new() { WeatherType = "WeatherSnowfallLight", Duration = TimeSpan.FromMinutes(3), CleansDecals = false },
            new() { WeatherType = "WeatherSnowfallMedium", Duration = TimeSpan.FromMinutes(2), CleansDecals = false },
        };
        ent.Comp.MinTimeBetweenEvents = TimeSpan.FromMinutes(6);
        InitializeMapCycle(ent);
    }

    private void InitializeMapCycle(Entity<CMUWeatherCycleComponent> ent)
    {
        if (ent.Comp.WeatherEvents.Count <= 0)
            return;

        EnsureComp<RMCAmbientLightComponent>(ent);
        EnsureComp<RMCAmbientLightEffectsComponent>(ent);

        // The first storm can come at any point in the usual gap between storms.
        if (ent.Comp.MinTimeBetweenEvents > TimeSpan.Zero)
            ent.Comp.CheckCooldown = _random.Next(ent.Comp.MinTimeBetweenEvents);
    }

    /// <summary>
    ///     Whether this is the id of a weather prototype.
    /// </summary>
    public bool IsWeather(string id)
    {
        return _proto.TryIndex<EntityPrototype>(id, out var proto) && IsWeather(proto);
    }

    private bool IsWeather(EntityPrototype proto)
    {
        return !proto.Abstract && proto.HasComp<WeatherStatusEffectComponent>(EntityManager.ComponentFactory);
    }

    /// <summary>
    ///     Every weather prototype, for admin lists.
    /// </summary>
    public IEnumerable<EntityPrototype> GetWeatherPrototypes()
    {
        return _proto.EnumeratePrototypes<EntityPrototype>().Where(IsWeather).OrderBy(proto => proto.ID);
    }

    // A rejected storm must not start warnings, damage, or a later cleanup of the current weather.
    private bool ClimateAllowsEvent(EntityUid uid, CMUWeatherEvent weatherEvent)
    {
        if (Transform(uid).MapUid is not { } map)
            return false;

        foreach (var floor in _zLevels.GetAllNetworkMaps(map))
        {
            if (!_weather.ClimateAllows(floor, weatherEvent.WeatherType.Id) ||
                weatherEvent.BuildUpWeather is { } light && !_weather.ClimateAllows(floor, light.Id))
                return false;
        }

        return true;
    }

    /// <summary>
    ///     Sets the weather on a map and every other floor of its z-network. A map without a network just sets its own.
    ///     A null weather clears it.
    /// </summary>
    public bool SetNetworkWeather(EntityUid uid, EntProtoId? weather, TimeSpan? duration)
    {
        var xform = Transform(uid);
        if (xform.MapUid is not { } mapUid)
            return _weather.TrySetWeather(xform.MapID, weather, out _, duration);

        // Check all floors before replacing any existing weather.
        var floors = _zLevels.GetAllNetworkMaps(mapUid);
        if (weather is { } next && floors.Any(floor => !_weather.ClimateAllows(floor, next)))
            return false;

        var success = false;
        foreach (var zMap in floors)
        {
            if (TryComp<MapComponent>(zMap, out var mapComp))
                success |= _weather.TrySetWeather(mapComp.MapId, weather, out _, duration);
        }

        return success;
    }

    /// <summary>
    ///     Rolls the running event's lightning: a flash on the cycle's map and thunder on every floor of the network.
    /// </summary>
    private void HandleLightning(Entity<CMUWeatherCycleComponent> ent, CMUWeatherEvent weatherEvent)
    {
        if (weatherEvent.LightningChance <= 0 || weatherEvent.LightningEffects.Count <= 0)
            return;

        if (!_random.Prob(Math.Clamp(weatherEvent.LightningChance, 0, 1)))
            return;

        EnsureComp<RMCAmbientLightComponent>(ent, out var lightComp);
        EnsureComp<MapLightComponent>(ent, out var mapLightComp);

        // The lightning animation runs from black to black, so skip it while the lighting is anything else.
        if (lightComp.IsAnimating || mapLightComp.AmbientLightColor != Color.Black)
            return;

        var lightningEffect = _ambientLight.ProcessPrototype(_random.Pick(weatherEvent.LightningEffects));
        _ambientLight.SetColor((ent, lightComp), lightningEffect, weatherEvent.LightningDuration);

        _audio.PlayGlobal(_audio.ResolveSound(weatherEvent.LightningSound), NetworkFilter(GetCycleMapIds(ent)), true);
    }
}
