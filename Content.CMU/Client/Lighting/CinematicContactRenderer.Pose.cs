using System.Numerics;
using Content.Shared._RMC14.Crate;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.CMU14.Climbing;
using Content.Shared.CMU14.TacticalMap.Reconstruction;
using Content.Shared.Foldable;
using Content.Shared.Item;
using Content.Shared.Placeable;
using Content.Shared.Storage.Components;
using Content.Shared.Vehicle.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Depth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client.CMU14.Lighting;

internal sealed partial class CinematicContactRenderer
{
    // Flat sprites are already drawn from above. Sweep their alpha by an amount
    // derived from their height without turning the sprite away from the player.
    internal readonly record struct GroundVolume(float Height, Vector2 Base, float Density)
    {
        public float Reach => Math.Clamp(Height * 0.62f, 0.035f, 0.76f);
    }

    private static readonly Dictionary<CMUReconMaterial, GroundVolume> FurnitureVolumes = BuildFurnitureVolumes();

    // Reuse the game's static furniture models once. Elevations include the deck,
    // so measure from the lowest support. A narrow frame lets more light through
    // than a full cabinet of equal height.
    private static Dictionary<CMUReconMaterial, GroundVolume> BuildFurnitureVolumes()
    {
        var volumes = new Dictionary<CMUReconMaterial, GroundVolume>();
        foreach (var material in Enum.GetValues<CMUReconMaterial>())
        {
            if (!CMUReconFurniture.TryGet((byte) material, out var model))
                continue;

            var bottom = model.Height;
            var filled = 0f;
            foreach (var part in model.Parts)
            {
                bottom = Math.Min(bottom, part.Min.Z);
                var size = part.Max - part.Min;
                filled += size.X * size.Y * size.Z;
            }

            var height = model.Height - bottom;
            var footprint = model.HalfSize * 2f;
            var capacity = height * footprint.X * footprint.Y;
            if (capacity > 0f)
            {
                var density = 0.16f + 0.22f * MathF.Sqrt(Math.Clamp(filled / capacity, 0f, 1f));
                volumes[material] = new GroundVolume(height, footprint, density);
            }
        }
        return volumes;
    }

    internal static GroundVolume GroundProfile(IEntityManager entities, EntityUid uid, Vector2 frame, bool rail)
    {
        if (rail)
            return entities.HasComponent<CMUVaultOnBumpRailingComponent>(uid)
                ? new GroundVolume(0.61f, new Vector2(0.89f, 0.14f), 0.18f)
                : new GroundVolume(0.86f, new Vector2(0.94f, 0.22f), 0.32f);

        // An unfolded chair can retain ItemComponent. Match the visible state.
        if (entities.TryGetComponent<FoldableComponent>(uid, out var folding)
            && entities.System<FoldableSystem>().IsFolded(uid, folding))
            return new GroundVolume(0.17f, new Vector2(0.48f, 0.16f), 0.16f);
        if (entities.TryGetComponent<CMUReconFurnitureComponent>(uid, out var furniture)
            && FurnitureVolumes.TryGetValue(furniture.Material, out var model))
            return model;

        if (entities.TryGetComponent<ItemComponent>(uid, out var item))
        {
            // Many items share a padded 32px canvas. Inventory rectangles are
            // inclusive and preserve the distinction between a pistol and a rifle.
            var shape = entities.System<SharedItemSystem>().GetItemShape(item);
            var length = 1;
            for (var i = 0; i < shape.Count; i++)
                length = Math.Max(length, Math.Max(shape[i].Width, shape[i].Height) + 1);
            var bulk = Math.Min(6, length);
            return new GroundVolume(0.055f + 0.025f * bulk,
                new Vector2(0.11f + 0.105f * bulk, 0.085f + 0.012f * bulk), 0.085f + 0.017f * bulk);
        }

        if (UsesLocalAxes(entities, uid))
            return VehicleProfile(entities, uid);
        if (entities.TryGetComponent<SpriteComponent>(uid, out var sprite) && IsPost(entities, uid, sprite))
            return new GroundVolume(1f + sprite.Offset.Y, new Vector2(0.39f, 0.34f), 0.31f);
        if (IsVendor(entities, uid))
            return new GroundVolume(1.54f, FixtureBounds(entities, uid).Size, 0.33f);

        // Reagent tanks and storage drums both use 32px sprites. The former
        // occupy 28px across. Narrow pry-open drums occupy only 18px and share
        // CrateOpenable with the broader, lower wooden crates.
        if (entities.HasComponent<ReagentTankComponent>(uid))
            return new GroundVolume(0.96f, new Vector2(0.86f, 0.66f), 0.33f);
        if (entities.HasComponent<CrateOpenableComponent>(uid))
        {
            var fixture = entities.System<EntityLookupSystem>().GetAABBNoContainer(uid, Vector2.Zero, Angle.Zero);
            if (fixture.Width < fixture.Height * 0.6f)
                return new GroundVolume(0.80f, new Vector2(0.56f, 0.43f), 0.29f);
            return new GroundVolume(0.62f, new Vector2(0.84f, 0.61f), 0.28f);
        }

        if (entities.HasComponent<EntityStorageComponent>(uid))
            return new GroundVolume(0.76f, new Vector2(0.86f, 0.64f), 0.31f);
        if (entities.HasComponent<StrapComponent>(uid))
            return new GroundVolume(0.79f, new Vector2(0.53f, 0.42f), 0.21f);
        if (IsTable(entities, uid))
            return new GroundVolume(0.78f, FixtureBounds(entities, uid).Size, 0.22f);
        if (entities.HasComponent<PlaceableSurfaceComponent>(uid))
            return new GroundVolume(0.70f, new Vector2(0.88f, 0.66f), 0.22f);
        return new GroundVolume(Math.Clamp(frame.Y * 0.78f, 0.22f, 1.1f), frame * new Vector2(0.78f, 0.52f), 0.24f);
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
        var foot = center;
        var size = new Vector2(width, 0.25f);
        var strength = 0.27f;
        var longest = Math.Max(bounds.Width, bounds.Height);
        var hull = !caster.Actor && !caster.Item && caster.Contact == null
            && (longest > 2.5f || _entities.HasComponent<VehicleComponent>(caster.Uid));
        var standing = !caster.Actor && !caster.Item && !caster.Rail && !hull
            && sprite.DrawDepth == (int) Depth.Mobs && (height > 1.2f || sprite.Offset.Y > 0.2f);
        var groundReach = 0f;
        if (hull && (UsesLocalAxes(_entities, caster.Uid) || IsTable(_entities, caster.Uid)))
        {
            var volume = GroundProfile(_entities, caster.Uid, bounds.Size, false);
            size = volume.Base;
            height = volume.Height;
            strength = volume.Density;
            groundReach = volume.Reach;
            axis = caster.Rotation.ToVec();
        }
        else if (hull)
        {
            size = bounds.Size * 0.6f;
            strength = 0.35f;
            groundReach = Math.Clamp(longest * 0.12f, 0.2f, 0.5f);
        }
        else if (caster.Actor && sprite.DrawDepth == (int) Depth.SmallMobs)
        {
            height = 0.16f;
            size = new Vector2(Math.Min(width, 0.42f), 0.14f);
            strength = 0.15f;
            groundReach = 0.10f;
        }
        else if (caster.Actor && _standing.IsDown(caster.Uid))
        {
            height = 0.23f;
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
            // A tall offset frame can be much wider than its support. Preserve
            // the world pivot and leave enough width for the signal head.
            foot = caster.Origin;
            height = Math.Clamp(Vector2.Dot(center - foot, _up) + bounds.Height * 0.5f, 0.3f, 2.5f);
            size = new Vector2(Math.Min(width, 0.39f), 0.20f);
            strength = 0.31f;
        }
        else if (caster.Contact == null)
        {
            var frame = Vector2.Clamp(bounds.Size, new Vector2(0.2f), new Vector2(2.4f));
            var volume = GroundProfile(_entities, caster.Uid, frame, caster.Rail);
            height = volume.Height;
            size = volume.Base;
            strength = volume.Density;
            groundReach = volume.Reach;
            if (!caster.Item)
                axis = caster.Rotation.ToVec();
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
        if (groundReach > 0f)
        {
            var axisX = Vector2.Normalize(Vector2.TransformNormal(Vector2.UnitX, local));
            longest *= MathF.Abs(axisX.X) + MathF.Abs(axisX.Y);
        }
        var scale = MathF.Min(EyeManager.PixelsPerMeter, (Cell - 8f) / Math.Max(0.1f, longest));
        var span = Math.Clamp(longest * 0.5f + 0.08f, 0.3f, hull ? 4f : 1.5f);
        return new Pose(foot, pivot, axis, size, strength, height, scale, local, standing, groundReach, span)
        {
            // The frame is about one tile high, while an upright marine is taller
            // than a tabletop. Keep sprite coordinates independent of elevation.
            PhysicalHeight = caster.Actor && groundReach == 0f ? 1.75f * height : height,
        };
    }
}
