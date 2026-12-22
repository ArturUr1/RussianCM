using System.Numerics;
using System.Runtime.InteropServices;
using Content.Shared.CMU14.Lighting;
using Content.Client.CMU14.PlanetSky;
using Content.Shared.Weather;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.CMU14.Lighting;

/// <summary>Content material mask, including inherited tile definitions and actual wet-floor puddles.</summary>
internal sealed class CinematicMaterialRenderer
{
    public CinematicWaterSurfaceRenderer? Water;
    private readonly IEntityManager _entities;
    private readonly SharedMapSystem _map;
    private readonly SharedTransformSystem _transform;
    private readonly EntityLookupSystem _lookup;
    private readonly ITileDefinitionManager _tiles;
    private readonly IPrototypeManager _prototypes;
    private readonly CinematicRenderContext _frame;
    private readonly ShaderInstance _unshaded;
    private readonly Action _draw;
    private readonly Dictionary<int, (Color Dry, bool RainSensitive)> _tileColors = new();
    private readonly CMUWindSystem _wind;
    private readonly SharedWeatherSystem _weather;
    private List<Entity<MapGridComponent>> _grids = new();
    private readonly List<WorldRect> _rects = new(2048);
    private readonly HashSet<Entity<CMUCinematicMaterialComponent>> _surfaces = new();
    private static readonly Color Ordinary = Encode(0f, 1f, 0f);

    public CinematicMaterialRenderer(IEntityManager entities, IPrototypeManager prototypes,
        ITileDefinitionManager tiles, CinematicRenderContext frame)
    {
        _entities = entities;
        _prototypes = prototypes;
        _tiles = tiles;
        _frame = frame;
        _map = entities.System<SharedMapSystem>();
        _wind = entities.System<CMUWindSystem>();
        _weather = entities.System<SharedWeatherSystem>();
        _transform = entities.System<SharedTransformSystem>();
        _lookup = entities.System<EntityLookupSystem>();
        _unshaded = prototypes.Index<ShaderPrototype>("unshaded").Instance();
        _draw = Draw;
    }

    public void Render(IRenderTexture target) => _frame.Render(target, _draw, CinematicRenderContext.ClearColor);

    private void Draw()
    {
        _frame.Handle.UseShader(_unshaded);
        _grids.Clear();
        _map.FindGridsIntersecting(_frame.Map, _frame.Bounds, ref _grids);
        var rain = Math.Clamp(_wind.Sample(_frame.MapUid).Rain, 0f, 1f);
        var asphalt = Encode(0.04f + 1.15f * rain, 0.94f - 0.69f * rain, rain);
        foreach (var grid in _grids)
        {
            _entities.TryGetComponent<RoofComponent>(grid.Owner, out var roof);
            _frame.SetWorldTransform(_transform.GetWorldMatrix(grid.Owner));
            _rects.Clear();
            var tiles = _map.GetTilesIntersecting(grid.Owner, grid, _frame.Bounds);
            while (tiles.MoveNext(out var tile))
            {
                var definition = (ContentTileDefinition) _tiles[tile.Tile.TypeId];
                if (tile.Tile.IsEmpty || definition.CMUFallThrough)
                    continue;
                if (!_tileColors.TryGetValue(tile.Tile.TypeId, out var color))
                {
                    color = FindMaterial(definition);
                    _tileColors.Add(tile.Tile.TypeId, color);
                }
                var wet = color.RainSensitive && rain > 0f && _weather.CanWeatherAffect((grid.Owner, grid.Comp, roof), tile);
                _rects.Add(new WorldRect(_lookup.GetLocalBounds(tile, grid.Comp.TileSize), wet ? asphalt : color.Dry));
            }
            _frame.Handle.DrawRectsUnmodulated(CollectionsMarshal.AsSpan(_rects));
        }

        _surfaces.Clear();
        _lookup.GetEntitiesIntersecting(_frame.Map, _frame.Bounds.CalcBoundingBox(), _surfaces);
        foreach (var entity in _surfaces)
        {
            if (!_prototypes.TryIndex(entity.Comp.Material, out var material))
                continue;
            DrawSurface(entity, entity.Comp.Size, entity.Comp.Offset,
                Encode(material.Reflectivity * material.SpecularStrength, material.Roughness, material.Stretch));
        }

        Water?.DrawMask();
    }

    internal bool VisibleSurface(EntityUid uid, TransformComponent xform)
    {
        if (xform.MapID != _frame.Map)
            return false;
        var current = uid;
        for (var depth = 0; depth < 16; depth++)
        {
            if (_entities.TryGetComponent<MetaDataComponent>(current, out var metadata) && metadata.VisibilityMask != 1
                || _entities.TryGetComponent<SpriteComponent>(current, out var sprite)
                && (!sprite.Visible || sprite.ContainerOccluded || sprite.Color.A <= 0.01f))
                return false;
            if (!_entities.TryGetComponent<TransformComponent>(current, out var parent)
                || parent.ParentUid == EntityUid.Invalid || parent.ParentUid == xform.GridUid
                || parent.ParentUid == xform.MapUid)
                return true;
            current = parent.ParentUid;
        }
        return false;
    }

    private void DrawSurface(EntityUid uid, Vector2 size, Vector2 offset, Color color)
    {
        if (!_entities.TryGetComponent<TransformComponent>(uid, out var xform) || !VisibleSurface(uid, xform))
            return;
        _frame.SetWorldTransform(_transform.GetWorldMatrix(xform));
        _frame.Handle.DrawRect(Box2.CenteredAround(offset, size), color);
    }

    private (Color, bool) FindMaterial(ContentTileDefinition tile)
    {
        CMUCinematicMaterialPrototype? best = null;
        foreach (var material in _prototypes.EnumeratePrototypes<CMUCinematicMaterialPrototype>())
        {
            if ((best == null || material.Priority > best.Priority) && Matches(tile, material, 0))
                best = material;
        }
        return best == null ? (Ordinary, false)
            : (Encode(best.Reflectivity * best.SpecularStrength, best.Roughness, best.Stretch), best.RainSensitive);
    }

    private bool Matches(ContentTileDefinition tile, CMUCinematicMaterialPrototype material, int depth)
    {
        if (material.Tiles.Contains(tile.ID))
            return true;
        if (depth >= 16 || tile.Parents == null)
            return false;
        foreach (var parent in tile.Parents)
        {
            if (material.Tiles.Contains(parent)
                || _prototypes.TryIndex<ContentTileDefinition>(parent, out var parentTile)
                && Matches(parentTile, material, depth + 1))
                return true;
        }
        return false;
    }

    private static Color Encode(float reflectivity, float roughness, float stretch)
    {
        // Draw primitives convert colors from sRGB; undo that conversion for this linear data texture.
        return Color.ToSrgb(new Color(Math.Clamp(reflectivity / 4f, 0f, 1f),
            Math.Clamp(roughness, 0f, 1f), Math.Clamp(stretch, 0f, 1f), 1f));
    }
}
