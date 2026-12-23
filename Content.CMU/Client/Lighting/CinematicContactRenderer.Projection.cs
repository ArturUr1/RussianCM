using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client.CMU14.Lighting;

internal sealed partial class CinematicContactRenderer
{
    private CinematicShaderPool _solidShaders = default!;
    private SolidBinding?[] _solidBindings = default!;
    private SolidPart[] _boundParts = default!;
    private static readonly string[] PartMin =
        ["part_min0", "part_min1", "part_min2", "part_min3", "part_min4", "part_min5", "part_min6", "part_min7"];
    private static readonly string[] PartMax =
        ["part_max0", "part_max1", "part_max2", "part_max3", "part_max4", "part_max5", "part_max6", "part_max7"];

    private readonly record struct SolidBinding(Vector2 Origin, Vector2 Direction, float Strength, float Height,
        float Slope, float Reach, float Penumbra, int Count, bool Round, float Owner, float Lamp, Vector2 Axis,
        bool Batch = false, TurretShape Turret = default);

    private void InitializeSolids(IPrototypeManager prototypes)
    {
        _solidShaders = new CinematicShaderPool(prototypes.Index<ShaderPrototype>("CMUCinematicSolid"), _bindings.Length, initializeLightMask: true);
        _solidBindings = new SolidBinding?[_bindings.Length];
        _boundParts = new SolidPart[_bindings.Length * PartMin.Length];
    }

    private Pose PrepareSolid(AtlasCell cell, in Caster caster, in Pose pose)
    {
        if (UsesLocalAxes(_entities, caster.Uid))
            return PrepareVehicle(cell, caster, pose);

        cell.Vehicle = null;
        cell.PartCount = GetSolids(_entities, caster.Uid, caster.Rotation, caster.Rail, pose.Height, pose.Size, cell.Parts, localVehicle: true);
        if (cell.PartCount == 0)
            return pose;

        var min = cell.Parts[0].Min;
        var max = cell.Parts[0].Max;
        for (var i = 1; i < cell.PartCount; i++)
        {
            min = Vector3.Min(min, cell.Parts[i].Min);
            max = Vector3.Max(max, cell.Parts[i].Max);
        }

        return pose with
        {
            SolidAxis = Vector2.UnitX,
            SolidBounds = new Box2(min.X, min.Y, max.X, max.Y),
            PhysicalHeight = max.Z,
        };
    }

    // One union of the projected parts per source. The GPU intersects the shape
    // at the height of the actual receiver pixel, independently for each lamp.
    private void DrawSolid(in Caster caster, in Prepared prepared)
    {
        var pose = prepared.Pose;
        var cell = _cells[prepared.Slot];
        var baseShape = pose.SolidBounds.Translated(caster.Origin);
        var contact = new SolidBinding(caster.Origin, Vector2.UnitX, pose.Strength,
            pose.PhysicalHeight, 0f, 0f, 0f, cell.PartCount, cell.Parts[0].Round,
            ReceiverId(prepared.Slot), 0f, pose.SolidAxis, Turret: cell.Vehicle?.Turret ?? default);

        _frame.SetWorldTransform(Matrix3x2.Identity);
        var index = prepared.Slot * _lights.Length;
        var footprint = cell.Vehicle?.Contact.Translated(caster.Origin) ?? baseShape;
        SubmitSolid(index, cell, contact, -1, footprint.Enlarged(0.08f));
        for (var i = prepared.Start; i < prepared.End; i++)
        {
            var cast = _projections[i];
            var source = _frame.Sources[cast.Source];
            var binding = contact with
            {
                Direction = cast.Direction,
                Slope = cast.Length / pose.PhysicalHeight,
                Reach = cast.Reach,
                Penumbra = cast.Penumbra,
                Strength = cast.Strength,
                Lamp = OwnerId(source.Uid),
            };
            var delta = cast.Direction * cast.Length;
            var area = Box2.CenteredAround(baseShape.Center + delta * 0.5f, baseShape.Size + Vector2.Abs(delta));
            SubmitSolid(index + 1 + i - prepared.Start, cell, binding, cast.Source,
                area.Enlarged(cast.Penumbra + 0.035f));
        }
    }

    private ShaderInstance BindSolid(int index, AtlasCell cell, in SolidBinding binding)
    {
        var shader = _solidShaders.Get(index);
        _frame.BindFrame(shader);
        var old = _solidBindings[index];
        if (old != binding)
        {
            _solidBindings[index] = binding;
            shader.SetParameter("body_texture", _bodies);
            shader.SetParameter("contact_origin", binding.Origin);
            shader.SetParameter("batched_solid", binding.Batch);
            var side = new Vector2(-binding.Axis.Y, binding.Axis.X);
            shader.SetParameter("solid_axis", binding.Axis);
            shader.SetParameter("uniform_axis", new Vector2(Vector2.Dot(binding.Direction, binding.Axis),
                Vector2.Dot(binding.Direction, side)));
            shader.SetParameter("uniform_slope", binding.Slope);
            shader.SetParameter("shadow_reach", binding.Reach);
            shader.SetParameter("uniform_penumbra", binding.Penumbra);
            shader.SetParameter("solid_height", binding.Height);
            shader.SetParameter("contact_strength", binding.Strength);
            shader.SetParameter("owner_id", binding.Owner);
            shader.SetParameter("lamp_id", binding.Lamp);
            shader.SetParameter("part_count", binding.Count);
            shader.SetParameter("round_body", binding.Round);
            if (old?.Turret != binding.Turret)
            {
                shader.SetParameter("turret_pose", binding.Turret.Pose);
                shader.SetParameter("turret_shape", binding.Turret.Shape);
                shader.SetParameter("barrel_size", binding.Turret.Barrel);
            }
        }
        for (var i = 0; i < binding.Count; i++)
        {
            ref var part = ref _boundParts[index * PartMin.Length + i];
            if (old != null && part == cell.Parts[i])
                continue;
            part = cell.Parts[i];
            shader.SetParameter(PartMin[i], part.Min);
            shader.SetParameter(PartMax[i], part.Max);
        }
        _frame.Handle.UseShader(shader);
        return shader;
    }
}
