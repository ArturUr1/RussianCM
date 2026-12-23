using Content.Client.CMU14.Lighting.Configuration;
using Content.Shared.CCVar;
using System.Numerics;
using System.Runtime.InteropServices;
using Content.Client.CMU14.PlanetSky;
using Content.Shared.Chemistry.Components;
using Content.Client.Chemistry.Visualizers;
using Content.Shared.CMU14.Audio;
using Robust.Shared.Map;
using Robust.Client.GameObjects;
using Content.Shared.CMU14.Lighting;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client.CMU14.Lighting;

/// <summary>Masked, occluder-clipped light scattering. Reuses the real light rotation and color.</summary>
internal sealed class CinematicAtmosphereRenderer : IDisposable
{
    private readonly IEntityManager _entities;
    private readonly CMUWindSystem _wind;
    private readonly CMUAcousticSpaceSystem _space;
    private readonly EntityLookupSystem _lookup;
    private readonly CinematicMaterialRenderer _materials;
    private readonly HashSet<Entity<SmokeComponent>> _smoke = new();
    private readonly List<CinematicMaterialRenderer.Layer> _clouds = new(64);
    private readonly ShaderInstance _smokeShader;
    private readonly Action _drawDensity;
    private Texture _density = Texture.Black;
    private float _weather;
    private float _strength;
    private int _beamCount;
    private readonly IConfigurationManager _config;
    private readonly CinematicRenderContext _frame;
    private readonly CinematicOcclusionRenderer _occlusion;
    private readonly CinematicLightingQuality _quality;
    private readonly CinematicShaderPool _shaders;
    private readonly (int Index, float Score)[] _beams;
    private readonly Action _draw;
    public int LastSources { get; private set; }

    public CinematicAtmosphereRenderer(IEntityManager entities, IConfigurationManager config,
        IPrototypeManager prototypes, CinematicRenderContext frame, CinematicMaterialRenderer materials,
        CinematicOcclusionRenderer occlusion, CinematicLightingQuality quality)
    {
        _entities = entities;
        _wind = entities.System<CMUWindSystem>();
        _space = entities.System<CMUAcousticSpaceSystem>();
        _lookup = entities.System<EntityLookupSystem>();
        _materials = materials;
        _smokeShader = prototypes.Index<ShaderPrototype>("CMUCinematicSmokeDensity").InstanceUnique();
        _drawDensity = DrawDensity;
        _config = config;
        _frame = frame;
        _occlusion = occlusion;
        _quality = quality;
        _shaders = new CinematicShaderPool(prototypes.Index<ShaderPrototype>("CMUCinematicAtmosphere"), quality.AtmosphericSources);
        _beams = new (int, float)[quality.AtmosphericSources + 1];
        _draw = Draw;
    }

    internal static bool HasActiveBeam(CinematicRenderContext frame)
    {
        if (!frame.Controls.Atmosphere)
            return false;
        foreach (ref readonly var source in CollectionsMarshal.AsSpan(frame.Sources))
        {
            if (source.Energy > 0f && source.Profile.Atmosphere > 0f)
                return true;
        }
        return false;
    }

    public void Render(IRenderTexture target, IRenderTexture density)
    {
        LastSources = 0;
        _beamCount = 0;
        _density = Texture.Black;
        _strength = Math.Clamp(_config.GetCVar(CCVars.CMUCinematicAtmosphere), 0f, 1f);
        if (_strength > 0f && HasActiveBeam(_frame))
        {
            CollectSmoke();
            _weather = _materials.HasWeatherExposure ? WeatherDensity(_wind.Sample(_frame.MapUid)) : 0f;
            var hasMedium = _weather > 0f || _clouds.Count > 0;
            _beamCount = SelectBeams(hasMedium);
            if (_beamCount > 0 && hasMedium)
            {
                _frame.Render(density, _drawDensity, CinematicRenderContext.RadianceClearColor);
                _density = density.Texture;
            }
        }
        // Clear even on empty frames, including after the last cloud disperses.
        _frame.Render(target, _draw, CinematicRenderContext.RadianceClearColor);
        // Collections keep capacity, but no old sprite or target references when the pass goes idle.
        _clouds.Clear();
        _density = Texture.Black;
    }

    internal int CollectSmoke()
    {
        _smoke.Clear();
        _clouds.Clear();
        // RMC smoke has a 96-pixel frame. Include its visible fringe at the viewport edge.
        _lookup.GetEntitiesIntersecting(_frame.Map, _frame.Bounds.CalcBoundingBox().Enlarged(1.5f), _smoke);
        foreach (var smoke in _smoke)
        {
            if (!_entities.TryGetComponent<SpriteComponent>(smoke, out var sprite)
                || !_entities.TryGetComponent<TransformComponent>(smoke, out var transform)
                || _entities.HasComponent<FoamVisualsComponent>(smoke)
                || !_materials.VisibleSurface(smoke, transform))
                continue;
            _materials.CollectLayers(sprite, transform, _clouds);
        }
        _smoke.Clear();
        return _clouds.Count;
    }

    private void DrawDensity()
    {
        if (_weather > 0f)
            _materials.DrawWeatherExposure();
        if (_clouds.Count == 0)
            return;
        _frame.BindFrame(_smokeShader);
        _frame.Handle.UseShader(_smokeShader);
        foreach (var layer in _clouds)
        {
            _frame.SetWorldTransform(layer.Matrix);
            _frame.Handle.DrawTextureRect(layer.Texture, layer.Bounds, Color.White.WithAlpha(layer.Opacity));
        }
    }

    internal static float WeatherDensity(CMUWindSystem.Sky sky) =>
        Math.Clamp(0.35f * sky.Storm + 0.5f * (sky.Ash + sky.Sand + sky.Snow), 0f, 0.85f);

    private void Draw()
    {
        var count = _beamCount;
        if (count == 0)
            return;
        var cutoff = count == _beams.Length ? _beams[--count].Score : 0f;
        var sky = _wind.Sample(_frame.MapUid);
        var reducedMotion = _config.GetCVar(CCVars.ReducedMotion);
        for (var i = 0; i < count; i++)
        {
            var (index, score) = _beams[i];
            var gain = BeamGain(score, cutoff);
            if (gain <= 0f)
                continue;
            var source = _frame.Sources[index];
            var outside = !_space.Enclosed(new MapCoordinates(source.Position, _frame.Map));
            _entities.TryGetComponent<CMUCinematicAtmosphereComponent>(source.Grid ?? _frame.MapUid, out var room);
            // Pulse effects illuminate the actual cloud or weather at the sample only.
            var density = source.Profile.PulseDuration > 0f ? 0f :
                VolumeDensity(_strength, outside, source.Profile.BeamCone, room?.Density, 0f);
            var motes = !source.Profile.ProceduralEmission && (outside || source.Profile.BeamCone)
                && room is not { Density: <= 0f };
            var flow = MoteFlow(motes, reducedMotion || !outside, sky.Outdoor, sky.Drift, _strength);
            if (density <= 0f && flow.W <= 0f && _weather <= 0f && _clouds.Count == 0)
                continue;
            var mesh = _occlusion.GetMesh(source, _quality);
            if (!mesh.Valid)
                continue;
            var shader = _shaders.Get(LastSources++);
            _frame.BindFrame(shader);
            _frame.BindSource(shader, source);
            shader.SetParameter("mote_flow", flow);
            shader.SetParameter("density_texture", _density);
            shader.SetParameter("medium_strength", new Vector2(_clouds.Count > 0 ? _strength : 0f, _weather * _strength));
            shader.SetParameter("atmosphere_density", density);
            shader.SetParameter("atmosphere_strength", Math.Clamp(source.Profile.Atmosphere, 0f, 4f) * gain);
            shader.SetParameter("beam_width", Math.Clamp(source.Profile.BeamWidth, 0.2f, 2f));
            shader.SetParameter("beam_falloff", Math.Clamp(source.Profile.BeamFalloff, 0.2f, 5f));
            shader.SetParameter("beam_cone", source.Profile.BeamCone);
            _frame.Handle.UseShader(shader);
            _occlusion.DrawMesh(mesh);
        }
    }

    // Keep one challenger so that the last visible beam fades before the slots swap.
    // Wall reveal can change energy after the main list has already been sorted.
    private int SelectBeams(bool hasMedium)
    {
        var count = 0;
        var sources = CollectionsMarshal.AsSpan(_frame.Sources);
        for (var i = 0; i < sources.Length; i++)
        {
            ref readonly var source = ref sources[i];
            if (source.Profile.Atmosphere <= 0f || source.Energy <= 0f
                || !hasMedium && source.Profile.PulseDuration > 0f)
                continue;
            var score = source.Score * Math.Min(1f, source.Energy) * Math.Min(1f, source.Profile.Atmosphere * 2f);
            var slot = count;
            while (slot > 0 && _beams[slot - 1].Score < score)
                slot--;
            if (slot >= _beams.Length)
                continue;
            count = Math.Min(count + 1, _beams.Length);
            for (var j = count - 1; j > slot; j--)
                _beams[j] = _beams[j - 1];
            _beams[slot] = (i, score);
        }
        return count;
    }

    internal static float BeamGain(float score, float cutoff) => CinematicLightingGeometry.BudgetGain(score, cutoff);

    // A climate, authored room or visible smoke can supply a participating medium.
    // Open air and standalone floodlights have no implicit luminous volume.
    internal static float VolumeDensity(float strength, bool outside, bool floodlight, float? authored, float weather)
    {
        var ambient = authored ?? (outside || floodlight ? 0f : 0.12f);
        return CombineDensity(strength, ambient + (outside ? weather : 0f));
    }

    // XY is integrated displacement. Z enables a fallback breeze on maps without
    // a climate clock. W controls the local effect independently of volume density.
    internal static Vector4 MoteFlow(bool enabled, bool reducedMotion, bool hasClimate, Vector2 drift, float strength)
    {
        if (!enabled || strength <= 0f)
            return Vector4.Zero;
        var amount = Math.Min(1f, strength);
        if (reducedMotion)
            return new Vector4(0f, 0f, 0f, amount);
        return hasClimate ? new Vector4(drift * 0.16f, 0f, amount) : new Vector4(0f, 0f, 1f, amount);
    }

    internal static float CombineDensity(float userDensity, float roomDensity) =>
        Math.Clamp(userDensity, 0f, 1f) * Math.Clamp(roomDensity, 0f, 1f);

    public void Dispose()
    {
        _smokeShader.Dispose();
        _shaders.Dispose();
    }
}
