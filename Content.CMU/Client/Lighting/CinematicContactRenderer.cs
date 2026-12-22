using System.Numerics;
using System.Runtime.InteropServices;
using Content.Client.CMU14.Lighting.Configuration;
using Content.Shared._RMC14.Armor.ThermalCloak;
using Content.Shared.CMU14.Lighting;
using Content.Shared.CMU14.Yautja;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Standing;
using Content.Shared.Stealth.Components;
using Content.Shared.Tag;
using Content.Shared.Vehicle.Components;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Depth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client.CMU14.Lighting;

/// <summary>
/// Build one binary silhouette per caster, then project it into blocker B for each nearby lamp.
/// The atlas stays private to this viewport. Only the FOV-tested result is applied to the floor.
/// </summary>
internal sealed class CinematicContactRenderer : IDisposable
{
    private const int Columns = 8;
    private const int Cell = 80;
    private static readonly ProtoId<TagPrototype> Platform = "Platform";
    private readonly TagSystem _tags;
    private readonly StandingStateSystem _standing;
    private readonly CinematicRenderContext _frame;
    private readonly CinematicMaterialRenderer _visibility;
    private readonly CinematicOcclusionRenderer _occlusion;
    private readonly CinematicLightingQuality _quality;
    private readonly IEntityManager _entities;
    private readonly SpriteTreeSystem _tree;
    private readonly SpriteSystem _sprites;
    private readonly SharedTransformSystem _transform;
    private readonly CinematicShaderPool _shaders;
    private readonly CinematicShaderPool _masks;
    private readonly Binding?[] _bindings;
    private readonly Vector4?[] _corners;
    private readonly List<Caster> _casters;
    private readonly List<Projection> _projections;
    private readonly Prepared[] _prepared;
    private readonly Projection[] _lights;
    private readonly int _limit;
    private readonly Action _draw;
    private readonly Action _drawAtlas;
    private Vector2 _right;
    private Vector2 _up;
    private Texture _atlas = default!;
    public Vector2i AtlasSize { get; }

    public CinematicContactRenderer(IEntityManager entities, IPrototypeManager prototypes,
        CinematicRenderContext frame, CinematicMaterialRenderer visibility,
        CinematicOcclusionRenderer occlusion, CinematicLightingQuality quality)
    {
        _frame = frame;
        _visibility = visibility;
        _entities = entities;
        _occlusion = occlusion;
        _quality = quality;
        _tree = entities.System<SpriteTreeSystem>();
        _tags = entities.System<TagSystem>();
        _standing = entities.System<StandingStateSystem>();
        _sprites = entities.System<SpriteSystem>();
        _transform = entities.System<SharedTransformSystem>();
        var ultra = quality.Level >= 4;
        _limit = ultra ? 72 : 48;
        var lights = ultra ? 4 : 3;
        var layers = ultra ? 256 : 144;
        AtlasSize = new Vector2i(Columns * Cell, _limit / Columns * Cell);
        _lights = new Projection[lights + 1];
        _casters = new List<Caster>(_limit + 1);
        _prepared = new Prepared[_limit];
        _projections = new List<Projection>(_limit * lights);
        _bindings = new Binding?[_limit * (lights + 1)];
        _shaders = new CinematicShaderPool(prototypes.Index<ShaderPrototype>("CMUCinematicContact"), _bindings.Length);
        _masks = new CinematicShaderPool(prototypes.Index<ShaderPrototype>("CMUCinematicSilhouette"), layers);
        _corners = new Vector4?[layers];
        _draw = Draw;
        _drawAtlas = DrawAtlas;
    }

    public void Render(IRenderTexture mask, IRenderTexture atlas)
    {
        if (!_frame.Controls.Contacts)
            return;
        _atlas = atlas.Texture;
        _frame.Render(atlas, _drawAtlas, CinematicRenderContext.ClearColor);
        _frame.Render(mask, _draw);
    }

    private void DrawAtlas()
    {
        _right = Vector2.Normalize(_frame.WorldX);
        _up = Vector2.Normalize(_frame.WorldY);
        _casters.Clear();
        _projections.Clear();
        var state = this;
        _tree.QueryAabb(ref state,
            static (ref CinematicContactRenderer renderer, in ComponentTreeEntry<SpriteComponent> entry) =>
                renderer.Consider(entry), _frame.Map, _frame.Bounds.CalcBoundingBox().Enlarged(1.5f));

        var used = 0;
        for (var i = 0; i < _casters.Count; i++)
        {
            var caster = _casters[i];
            var pose = GetPose(caster);
            var start = _projections.Count;
            if (_frame.Controls.Direct && used < _corners.Length)
                FindLights(caster, pose);
            if (start != _projections.Count && !DrawSilhouette(i, caster, pose, ref used))
                _projections.RemoveRange(start, _projections.Count - start);
            _prepared[i] = new Prepared(pose, start, _projections.Count);
        }
    }

    private bool Consider(in ComponentTreeEntry<SpriteComponent> entry)
    {
        var sprite = entry.Component;
        var xform = entry.Transform;
        var uid = entry.Uid;
        if (!sprite.Visible || sprite.ContainerOccluded || sprite.Color.A < 0.98f
            || xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid)
            return true;
        var actor = _entities.HasComponent<MobStateComponent>(uid);
        _entities.TryGetComponent<CMUCinematicContactComponent>(uid, out var contact);
        var item = !actor && sprite.DrawDepth == (int) Depth.Items && _entities.HasComponent<ItemComponent>(uid);
        // CollisionWake disables physics for a sleeping item on a grid. Its visible
        // footprint must survive that transition until the item is actually picked up.
        if (!actor && !item && contact == null)
        {
            // Freestanding poles use Mobs to sort their tall sprites above the player.
            if (sprite.DrawDepth is not ((int) Depth.Objects or (int) Depth.SmallObjects
                    or (int) Depth.LargeObjects or (int) Depth.Mobs)
                || !_entities.TryGetComponent<PhysicsComponent>(uid, out var physics)
                || !physics.CanCollide || !physics.Hard || _tags.HasTag(uid, Platform))
                return true;
        }
        if (!_visibility.VisibleSurface(uid, xform)
            || _entities.HasComponent<StealthComponent>(uid) || _entities.HasComponent<ThermalCloakUserComponent>(uid)
            || _entities.HasComponent<CMUYautjaOpticalCloakComponent>(uid)
            || _entities.HasComponent<YautjaCloakContextHiddenComponent>(uid)
            || _entities.HasComponent<OccluderComponent>(uid))
            return true;

        var (origin, rotation) = _transform.GetWorldPositionRotation(xform);
        // Reserve the front of the list for actors. Give props a small distance advantage
        // without letting a distant chair displace a weapon at the viewer's feet.
        var score = Vector2.DistanceSquared(origin, _frame.Viewport.Eye!.Position.Position)
            + (actor ? -1024f : item ? 6.25f : 0f);
        var index = _casters.Count;
        while (index > 0 && (_casters[index - 1].Score > score
            || _casters[index - 1].Score == score && _casters[index - 1].Uid.Id > uid.Id))
            index--;
        if (index < _limit)
        {
            _casters.Insert(index, new Caster(uid, sprite, origin, rotation, actor, item, contact, score));
            if (_casters.Count > _limit)
                _casters.RemoveAt(_limit);
        }
        return true;
    }

    private Pose GetPose(in Caster caster)
    {
        var sprite = caster.Sprite;
        var eye = _frame.Viewport.Eye!.Rotation;
        var rendered = CinematicLightingGeometry.RenderedRotation(caster.Rotation, eye,
            sprite.NoRotation, sprite.SnapCardinals);
        var entity = Matrix3Helpers.CreateTransform(caster.Origin, rendered);
        var center = Vector2.Transform(sprite.LocalMatrix.Translation, entity);
        var bounds = _sprites.GetLocalBounds((caster.Uid, sprite));
        var height = Math.Clamp(bounds.Height, 0.25f, 2.4f);
        var width = Math.Clamp(bounds.Width * 0.78f, 0.18f, 2.4f);
        var axis = _right;
        var foot = center - _up * (height * 0.36f);
        var size = new Vector2(width, 0.25f);
        var strength = 0.27f;
        // Mobs also sorts tall props and multi-tile vehicles above players. Only the
        // former stand on a narrow pivot. A tank casts its whole, already top-down hull.
        var longest = Math.Max(bounds.Width, bounds.Height);
        var hull = !caster.Actor && !caster.Item && caster.Contact == null
            && (longest > 2.5f || _entities.HasComponent<VehicleComponent>(caster.Uid));
        var small = caster.Actor && sprite.DrawDepth == (int) Depth.SmallMobs;
        var standing = !caster.Actor && !hull && sprite.DrawDepth == (int) Depth.Mobs;
        var groundReach = 0f;
        if (hull)
        {
            foot = center;
            size = bounds.Size * 0.6f;
            groundReach = Math.Clamp(longest * 0.12f, 0.2f, 0.5f);
        }
        else if (small || caster.Item)
        {
            // SmallMobs occupy only part of a padded frame. Preserve the sprite's
            // orientation and use a short sweep from the actual silhouette.
            foot = center;
            size = new Vector2(Math.Min(width, 0.42f), 0.12f);
            strength = 0.13f;
            groundReach = small ? 0.1f : 0.075f;
        }
        else if (caster.Actor && _standing.IsDown(caster.Uid))
        {
            foot = center;
            size = new Vector2(0.85f, 0.33f);
            strength = 0.26f;
            groundReach = 0.14f;
        }
        else if (caster.Actor)
        {
            // An oversized held weapon or effect should not move the boots.
            height = Math.Min(height, Math.Clamp(MathF.Abs(sprite.Scale.Y), 0.5f, 2f));
            width = Math.Min(width, height * 0.55f);
            foot = center - _up * (0.435f * height);
            size = new Vector2(width, 0.18f * height);
            strength = 0.38f;
        }
        else if (standing)
        {
            // The base is the entity pivot. The actual art can be off-centre on both axes.
            foot = caster.Origin;
            height = Math.Clamp(Vector2.Dot(center - foot, _up) + bounds.Height * 0.5f, 0.3f, 2.5f);
            size = new Vector2(Math.Min(width, 0.54f), 0.21f);
        }
        if (caster.Contact is { } authored)
        {
            foot = Vector2.Transform(authored.Offset, entity);
            axis = Vector2.TransformNormal(Vector2.UnitX, entity);
            size = Vector2.Clamp(authored.Size, new Vector2(0.02f), new Vector2(3f, 0.6f));
            strength = Math.Clamp(authored.Strength, 0f, 0.45f);
        }

        var offset = foot - center;
        var pivot = new Vector2(Vector2.Dot(offset, _right), Vector2.Dot(offset, _up));
        var local = sprite.LocalMatrix * Matrix3Helpers.CreateTransform(Vector2.Zero, rendered + eye);
        // Leave a transparent border even while a multi-tile hull turns between cardinals.
        if (hull)
        {
            var axisX = Vector2.Normalize(Vector2.TransformNormal(Vector2.UnitX, local));
            longest *= MathF.Abs(axisX.X) + MathF.Abs(axisX.Y);
        }
        var scale = MathF.Min(EyeManager.PixelsPerMeter, (Cell - 8f) / Math.Max(0.1f, longest));
        var span = Math.Clamp(longest * 0.5f + 0.08f, 0.3f, hull ? 4f : 1.5f);
        return new Pose(foot, pivot, axis, size, strength, height, scale, local, standing, groundReach, span);
    }

    private bool DrawSilhouette(int slot, in Caster caster, in Pose pose, ref int used)
    {
        var sprite = caster.Sprite;
        if (sprite.AllLayers is not IReadOnlyList<ISpriteLayer> layers)
            return false;
        var eye = _frame.Viewport.Eye!.Rotation;
        var angle = (caster.Rotation + eye).Reduced().FlipPositive();
        var start = used;
        var limit = Math.Min(_corners.Length, start + (caster.Actor ? 24 : 4));
        var origin = CellCenter(slot);
        var target = Matrix3x2.CreateScale(pose.Scale, -pose.Scale) * Matrix3x2.CreateTranslation(origin);
        for (var i = 0; i < layers.Count && used < limit; i++)
        {
            if (layers[i] is not SpriteComponent.Layer layer || layer.Blank || !layer.Visible
                || layer.CopyToShaderParameters != null || layer.Color.A < 0.5f)
                continue;
            var facing = RsiDirection.South;
            var texture = layer.Texture;
            if (layer.ActualRsi?.TryGetState(layers[i].RsiState, out var state) == true)
            {
                facing = SpriteComponent.Layer.GetDirection(state.RsiDirections, angle);
                // Apply the same directional bias and override order as SpriteSystem.RenderLayer.
                var dir = sprite.EnableDirectionOverride ? sprite.DirectionOverride.Convert(state.RsiDirections) : facing;
                dir = dir.OffsetRsiDir(layer.DirOffset);
                texture = state.GetFrame(dir, layers[i].AnimationFrame);
            }
            if (texture == null || texture == Texture.White)
                continue;
            layer.GetLayerDrawMatrix(facing, out var local);
            // Vehicles set NoRotation on the sprite, then opt individual layers back
            // into world rotation. Their manually counter-rotated RSI frames need both.
            var parent = pose.Local;
            if (sprite.GranularLayersRendering && layer.RenderingStrategy != LayerRenderingStrategy.UseSpriteStrategy)
            {
                var rotation = layer.RenderingStrategy switch
                {
                    LayerRenderingStrategy.NoRotation => Angle.Zero,
                    LayerRenderingStrategy.SnapToCardinals => angle - angle.RoundToCardinalAngle(),
                    _ => angle,
                };
                parent = sprite.LocalMatrix * Matrix3Helpers.CreateTransform(Vector2.Zero, rotation);
            }
            parent.Translation -= pose.Local.Translation;
            var transform = local * parent * target;
            var rect = Box2.CenteredAround(Vector2.Zero, texture.Size / (float) EyeManager.PixelsPerMeter);
            // Oversized or rotated overlays must never write into a neighbouring cell.
            var region = transform.TransformBox(rect);
            var radius = Vector2.Abs(region.Center - origin) + region.Size * 0.5f;
            if (Math.Max(radius.X, radius.Y) > Cell * 0.5f - 1f)
                continue;

            var shader = _masks.Get(used);
            var corners = caster.Actor || pose.Standing || pose.Flat ? FrameCorners(texture) : Vector4.Zero;
            if (_corners[used] != corners)
            {
                _corners[used] = corners;
                shader.SetParameter("frame_corners", corners);
            }
            _frame.Handle.UseShader(shader);
            _frame.Handle.SetTransform(transform);
            _frame.Handle.DrawTextureRect(texture, rect, Color.White);
            used++;
        }
        return used > start;
    }

    internal static Vector4 FrameCorners(Texture texture)
    {
        var size = (Vector2) texture.Size;
        var topLeft = Vector2.Zero;
        var full = size;
        if (texture is AtlasTexture atlas)
        {
            topLeft = atlas.SubRegion.TopLeft;
            full = atlas.SourceTexture.Size;
        }
        var lo = (topLeft + new Vector2(0.5f)) / full;
        var hi = (topLeft + size - new Vector2(0.5f)) / full;
        return new Vector4(lo.X, 1f - hi.Y, hi.X, 1f - lo.Y);
    }

    private void FindLights(in Caster caster, in Pose pose)
    {
        var count = 0;
        var total = 0f;
        var sources = CollectionsMarshal.AsSpan(_frame.Sources);
        for (var i = 0; i < sources.Length; i++)
        {
            ref readonly var source = ref sources[i];
            if (source.Uid == caster.Uid || source.NativeEnergy <= 0f || source.Profile.ProceduralEmission)
                continue;
            var delta = caster.Origin - source.Position;
            var distanceSq = delta.LengthSquared();
            if (distanceSq < 0.01f || distanceSq >= source.Radius * source.Radius)
                continue;
            var weight = CinematicLightingGeometry.ShadowWeight(distanceSq, source.Radius,
                source.Energy * source.Profile.Spill);
            if (weight < 0.002f)
                continue;
            var mesh = _occlusion.GetMesh(source, _quality);
            if (!mesh.Valid || mesh.MountNormal != Vector2.Zero && Vector2.Dot(delta, mesh.MountNormal) <= 0f)
                continue;
            var distance = MathF.Sqrt(distanceSq);
            // A tall lamp's gameplay light can have an animated or rotated offset.
            // Project away from the base, but still test occlusion from the real emitter.
            var from = source.Sprite?.DrawDepth == (int) Depth.Mobs ? source.EntityPosition : source.Position;
            var away = caster.Origin - from;
            var ray = away.LengthSquared() > 0.0001f ? Vector2.Normalize(away) : delta / distance;
            var scale = caster.Actor || pose.Standing ? 1f : 0.62f;
            var extent = MathF.Min(pose.Height * scale * Math.Clamp(0.28f + 0.29f * distance, 0.34f, 1.52f),
                source.Radius - distance);
            if (pose.Flat)
                extent = Math.Min(extent, pose.GroundReach);
            var free = CinematicLightingGeometry.ShadowReach(source.Position, caster.Origin, pose.Foot, ray,
                extent, pose.Size.X * 0.5f, CollectionsMarshal.AsSpan(mesh.Edges));
            if (free < 0.06f)
                continue;

            total += weight;
            var index = count;
            while (index > 0 && _lights[index - 1].Strength < weight)
                index--;
            if (index >= _lights.Length)
                continue;
            count = Math.Min(count + 1, _lights.Length);
            for (var j = count - 1; j > index; j--)
                _lights[j] = _lights[j - 1];
            _lights[index] = new Projection(i, ray, extent, free, weight);
        }

        var cutoff = 0f;
        if (count == _lights.Length)
        {
            count--;
            cutoff = _lights[count].Strength;
        }
        for (var i = 0; i < count; i++)
        {
            var light = _lights[i];
            var gain = CinematicLightingGeometry.ShadowStrength(light.Strength, total, cutoff);
            if (gain >= 0.012f)
                _projections.Add(light with { Strength = caster.Item ? gain * 0.6f : gain });
        }
    }

    private static Vector2 CellCenter(int slot) =>
        new((slot % Columns + 0.5f) * Cell, (slot / Columns + 0.5f) * Cell);

    private void Draw()
    {
        var casters = CollectionsMarshal.AsSpan(_casters);
        var sources = CollectionsMarshal.AsSpan(_frame.Sources);
        var atlasSize = (Vector2) AtlasSize;
        for (var slot = 0; slot < casters.Length; slot++)
        {
            ref readonly var caster = ref casters[slot];
            ref readonly var prepared = ref _prepared[slot];
            var pose = prepared.Pose;
            // Ground projections already cover their point of contact. Drawing another
            // ellipse at the frame centre can produce a detached spot beside the sprite.
            if (!pose.Flat || prepared.Start == prepared.End)
            {
                var binding = new Binding(caster.Origin, pose.Foot, pose.Axis, pose.Size, pose.Strength, 0f, false, default, default);
                Bind(slot, binding);
                _frame.SetWorldTransform(Matrix3x2.Identity);
                var extent = Vector2.Abs(pose.Axis) * pose.Size.X + Vector2.Abs(new Vector2(-pose.Axis.Y, pose.Axis.X)) * pose.Size.Y;
                _frame.Handle.DrawRect(Box2.CenteredAround(pose.Foot, extent * 1.6f), Color.White);
            }
            if (prepared.Start == prepared.End)
                continue;

            var center = CellCenter(slot);
            center.Y = atlasSize.Y - center.Y;
            var texel = new Vector2(pose.Scale) / atlasSize;
            var uv = center / atlasSize;
            var pivot = uv + pose.Pivot * texel;
            var mapping = new Vector4(pivot.X, pivot.Y, texel.X, texel.Y);
            var half = new Vector2(Cell * 0.5f - 0.5f) / atlasSize;
            var cell = new Vector4(uv.X - half.X, uv.Y - half.Y, uv.X + half.X, uv.Y + half.Y);
            for (var i = prepared.Start; i < prepared.End; i++)
            {
                var cast = _projections[i];
                var shader = Bind(_limit + i, new Binding(caster.Origin, pose.Foot, cast.Direction,
                    new Vector2(cast.Length, pose.Height), cast.Strength, cast.Reach, pose.Flat, mapping, cell));
                _frame.BindSource(shader, sources[cast.Source]);
                if (pose.Flat)
                {
                    _frame.SetWorldTransform(Matrix3x2.Identity);
                    var sweep = cast.Direction * cast.Reach;
                    var area = new Vector2(pose.Span * 2f) + Vector2.Abs(sweep);
                    _frame.Handle.DrawRect(Box2.CenteredAround(pose.Foot + sweep * 0.5f, area), Color.White);
                    continue;
                }
                var projection = CinematicLightingGeometry.ShadowProjection(Vector2.Zero,
                    Vector2.UnitX, Vector2.UnitY, cast.Direction, cast.Length / pose.Height);
                projection.Translation = pose.Foot;
                _frame.SetWorldTransform(projection);
                var span = pose.Standing ? pose.Size.X * 0.65f + 0.2f : pose.Span;
                _frame.Handle.DrawRect(new Box2(-span, -0.08f, span, pose.Height + 0.1f), Color.White);
            }
        }
        _frame.SetWorldTransform(Matrix3x2.Identity);
    }

    private ShaderInstance Bind(int slot, in Binding binding)
    {
        var shader = _shaders.Get(slot);
        _frame.BindFrame(shader);
        if (_bindings[slot] != binding)
        {
            _bindings[slot] = binding;
            shader.SetParameter("contact_origin", binding.Origin);
            shader.SetParameter("contact_center", binding.Center);
            shader.SetParameter("contact_axis", binding.Axis);
            shader.SetParameter("contact_size", binding.Size);
            shader.SetParameter("contact_strength", binding.Strength);
            shader.SetParameter("shadow_reach", binding.Reach);
            shader.SetParameter("grounded", binding.Flat);
            shader.SetParameter("silhouette_mapping", binding.Mapping);
            shader.SetParameter("silhouette_cell", binding.Cell);
        }
        shader.SetParameter("silhouette_texture", _atlas);
        _frame.Handle.UseShader(shader);
        return shader;
    }

    public void Dispose()
    {
        _masks.Dispose();
        _shaders.Dispose();
    }

    private readonly record struct Binding(Vector2 Origin, Vector2 Center, Vector2 Axis, Vector2 Size,
        float Strength, float Reach, bool Flat, Vector4 Mapping, Vector4 Cell);
    private readonly record struct Prepared(Pose Pose, int Start, int End);
    private readonly record struct Projection(int Source, Vector2 Direction, float Length, float Reach, float Strength);
    private readonly record struct Pose(Vector2 Foot, Vector2 Pivot, Vector2 Axis, Vector2 Size, float Strength,
        float Height, float Scale, Matrix3x2 Local, bool Standing, float GroundReach, float Span)
    {
        public bool Flat => GroundReach > 0f;
    }
    private readonly record struct Caster(EntityUid Uid, SpriteComponent Sprite, Vector2 Origin, Angle Rotation,
        bool Actor, bool Item, CMUCinematicContactComponent? Contact, float Score);
}
