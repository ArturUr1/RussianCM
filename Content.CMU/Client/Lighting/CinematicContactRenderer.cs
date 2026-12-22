using System.Numerics;
using System.Runtime.InteropServices;
using Content.Client.CMU14.Lighting.Configuration;
using Content.Shared._RMC14.Armor.ThermalCloak;
using Content.Shared.CMU14.Lighting;
using Content.Shared.CMU14.Yautja;
using Content.Shared.Mobs.Components;
using Content.Shared.Stealth.Components;
using Content.Shared.Tag;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Depth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client.CMU14.Lighting;

/// <summary>
/// Contact and projected live sprite coverage share blocker B. Apply them to the ground before
/// entities render. A single dominant visible light avoids stacking a black fan under each actor.
/// </summary>
internal sealed class CinematicContactRenderer : IDisposable
{
    private static readonly ProtoId<TagPrototype> Platform = "Platform";
    private readonly TagSystem _tags;
    private readonly CinematicRenderContext _frame;
    private readonly CinematicMaterialRenderer _visibility;
    private readonly CinematicOcclusionRenderer _occlusion;
    private readonly CinematicLightingQuality _quality;
    private readonly IEntityManager _entities;
    private readonly SpriteTreeSystem _tree;
    private readonly SpriteSystem _sprites;
    private readonly SharedTransformSystem _transform;
    private readonly CinematicShaderPool _shaders;
    private readonly Binding?[] _bindings;
    private readonly List<Caster> _casters;
    private readonly Action _draw;
    private int _layersLeft;
    private Vector2 _right;
    private Vector2 _up;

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
        _sprites = entities.System<SpriteSystem>();
        _transform = entities.System<SharedTransformSystem>();
        var limit = quality.Level >= 4 ? 72 : 48;
        _shaders = new CinematicShaderPool(prototypes.Index<ShaderPrototype>("CMUCinematicContact"), limit * 2);
        _bindings = new Binding?[limit * 2];
        _casters = new List<Caster>(limit + 1);
        _draw = Draw;
    }

    public void Render(IRenderTexture mask)
    {
        if (_frame.Controls.Contacts)
            _frame.Render(mask, _draw);
    }

    private void Draw()
    {
        _right = Vector2.Normalize(_frame.WorldX);
        _up = Vector2.Normalize(_frame.WorldY);
        _casters.Clear();
        _layersLeft = _quality.Level >= 4 ? 256 : 144;
        var state = this;
        _tree.QueryAabb(ref state,
            static (ref CinematicContactRenderer renderer, in ComponentTreeEntry<SpriteComponent> entry) =>
                renderer.Consider(entry), _frame.Map, _frame.Bounds.CalcBoundingBox().Enlarged(1.5f));
        for (var slot = 0; slot < _casters.Count; slot++)
            DrawCaster(_casters[slot], slot * 2);
        _frame.SetWorldTransform(Matrix3x2.Identity);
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
        if (!actor && contact == null
            && (sprite.DrawDepth is not ((int) Depth.Objects or (int) Depth.SmallObjects or (int) Depth.LargeObjects)
                || !_entities.TryGetComponent<PhysicsComponent>(uid, out var physics)
                // The transparent edge frames of raised platforms are part of the terrain.
                || !physics.CanCollide || !physics.Hard || _tags.HasTag(uid, Platform)))
            return true;
        if (!_visibility.VisibleSurface(uid, xform)
            || _entities.HasComponent<StealthComponent>(uid) || _entities.HasComponent<ThermalCloakUserComponent>(uid)
            || _entities.HasComponent<CMUYautjaOpticalCloakComponent>(uid)
            || _entities.HasComponent<YautjaCloakContextHiddenComponent>(uid)
            || _entities.HasComponent<OccluderComponent>(uid))
            return true;

        var (origin, rotation) = _transform.GetWorldPositionRotation(xform);
        var score = Vector2.DistanceSquared(origin, _frame.Viewport.Eye!.Position.Position) - (actor ? 1024f : 0f);
        var limit = _bindings.Length / 2;
        var index = _casters.Count;
        while (index > 0 && (_casters[index - 1].Score > score
            || _casters[index - 1].Score == score && _casters[index - 1].Uid.Id > uid.Id))
            index--;
        if (index < limit)
        {
            _casters.Insert(index, new Caster(uid, sprite, origin, rotation, actor, contact, score));
            if (_casters.Count > limit)
                _casters.RemoveAt(limit);
        }
        return true;
    }

    private void DrawCaster(in Caster caster, int slot)
    {
        var sprite = caster.Sprite;
        var eye = _frame.Viewport.Eye!.Rotation;
        var rendered = CinematicLightingGeometry.RenderedRotation(caster.Rotation, eye,
            sprite.NoRotation, sprite.SnapCardinals);
        var entity = Matrix3Helpers.CreateTransform(caster.Origin, rendered);
        var matrix = sprite.LocalMatrix * entity;
        var bounds = _sprites.GetLocalBounds((caster.Uid, sprite));
        var height = Math.Clamp(bounds.Height, 0.25f, 2f);
        var width = Math.Clamp(bounds.Width * (caster.Actor ? 0.49f : 0.82f), 0.18f, 2.5f);
        var axis = _right;
        var foot = matrix.Translation - _up * (height * (caster.Actor ? 0.43f : 0.36f));
        var size = new Vector2(width, caster.Actor ? 0.19f : 0.24f);
        var strength = 0.32f;
        if (caster.Contact is { } authored)
        {
            foot = Vector2.Transform(authored.Offset, entity);
            axis = Vector2.TransformNormal(Vector2.UnitX, entity);
            size = Vector2.Clamp(authored.Size, new Vector2(0.02f), new Vector2(3f, 0.6f));
            strength = Math.Clamp(authored.Strength, 0f, 0.45f);
        }

        Bind(slot, new Binding(caster.Origin, foot, axis, size, strength, false));
        _frame.SetWorldTransform(Matrix3x2.Identity);
        var extent = Vector2.Abs(axis) * size.X + Vector2.Abs(new Vector2(-axis.Y, axis.X)) * size.Y;
        _frame.Handle.DrawRect(Box2.CenteredAround(foot, extent * 1.5f), Color.White);

        if (_layersLeft <= 0 || !_frame.Controls.Direct || sprite.AllLayers is not IReadOnlyList<ISpriteLayer> layers
            || !FindLight(caster, foot, height, size.X, out var light, out var direction, out var length, out var opacity))
            return;

        var shader = Bind(slot + 1, new Binding(caster.Origin, foot, direction, new Vector2(length, height), opacity, true));
        _frame.BindSource(shader, light);
        var projection = CinematicLightingGeometry.ShadowProjection(foot, _right, _up, direction, length / height);
        var angle = (caster.Rotation + eye).Reduced().FlipPositive();
        var remaining = caster.Actor ? 20 : 3;
        for (var i = 0; i < layers.Count && remaining > 0 && _layersLeft > 0; i++)
        {
            if (layers[i] is not SpriteComponent.Layer layer || !layer.Visible || layer.Color.A < 0.5f)
                continue;
            var facing = layer.EffectiveDirection(angle);
            Texture? texture = layer.Texture;
            if (layer.ActualRsi?.TryGetState(layers[i].RsiState, out var state) == true)
            {
                facing = layer.EffectiveDirection(state, angle, sprite.EnableDirectionOverride ? sprite.DirectionOverride : null);
                texture = state.GetFrame(facing, layers[i].AnimationFrame);
            }
            if (texture == null)
                continue;
            layer.GetLayerDrawMatrix(facing, out var local);
            _frame.SetWorldTransform(local * matrix * projection);
            _frame.Handle.DrawTextureRect(texture, Box2.CenteredAround(Vector2.Zero,
                texture.Size / (float) EyeManager.PixelsPerMeter), Color.White);
            remaining--;
            _layersLeft--;
        }
    }

    private bool FindLight(in Caster caster, Vector2 foot, float height, float width,
        out CinematicLightSource light, out Vector2 direction, out float length, out float opacity)
    {
        light = default;
        direction = default;
        length = opacity = 0f;
        var best = 0f;
        foreach (ref readonly var source in CollectionsMarshal.AsSpan(_frame.Sources))
        {
            if (source.Uid == caster.Uid || source.NativeEnergy <= 0f || source.Profile.ProceduralEmission)
                continue;
            var delta = caster.Origin - source.Position;
            var distanceSq = delta.LengthSquared();
            if (distanceSq < 0.04f || distanceSq >= source.Radius * source.Radius)
                continue;
            var weight = source.Energy * source.Profile.Spill / (1f + distanceSq);
            if (weight <= 0f || weight < best || weight == best && source.Uid.Id >= light.Uid.Id)
                continue;
            var mesh = _occlusion.GetMesh(source, _quality);
            if (!mesh.Valid || mesh.MountNormal != Vector2.Zero && Vector2.Dot(delta, mesh.MountNormal) <= 0f)
                continue;
            var distance = MathF.Sqrt(distanceSq);
            var ray = delta / distance;
            var extent = MathF.Min(height * Math.Clamp(0.45f + 0.27f * distance, 0.45f, 1.45f),
                source.Radius - distance);
            if (extent < 0.1f)
                continue;
            var free = CinematicLightingGeometry.ShadowReach(source.Position, caster.Origin, foot, ray,
                extent, width * 0.5f, CollectionsMarshal.AsSpan(mesh.Edges));
            if (free < 0.1f)
                continue;
            best = weight;
            light = source;
            direction = ray;
            length = free;
            opacity = Math.Clamp(0.22f + weight * 0.35f, 0.22f, 0.43f)
                * Math.Clamp(source.Energy * 3f, 0f, 1f);
        }
        return best > 0f;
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
            shader.SetParameter("projected", binding.Projected);
        }
        _frame.Handle.UseShader(shader);
        return shader;
    }

    public void Dispose() => _shaders.Dispose();

    private readonly record struct Binding(Vector2 Origin, Vector2 Center, Vector2 Axis, Vector2 Size, float Strength, bool Projected);
    private readonly record struct Caster(EntityUid Uid, SpriteComponent Sprite, Vector2 Origin, Angle Rotation,
        bool Actor, CMUCinematicContactComponent? Contact, float Score);
}
