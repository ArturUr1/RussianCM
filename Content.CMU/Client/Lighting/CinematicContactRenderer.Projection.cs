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
        float Slope, float Reach, float Penumbra, int Count, bool Round, float Owner, float Lamp);

    private void InitializeSolids(IPrototypeManager prototypes)
    {
        _solidShaders = new CinematicShaderPool(prototypes.Index<ShaderPrototype>("CMUCinematicSolid"), _bindings.Length);
        _solidBindings = new SolidBinding?[_bindings.Length];
        _boundParts = new SolidPart[_bindings.Length * PartMin.Length];
    }

    private Pose PrepareSolid(AtlasCell cell, in Caster caster, in Pose pose)
    {
        cell.PartCount = GetSolids(_entities, caster.Uid, caster.Rotation, caster.Rail, pose.Height, pose.Size, cell.Parts);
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
        var contact = new SolidBinding(caster.Origin, Vector2.UnitX, pose.Strength * prepared.Detail,
            pose.PhysicalHeight, 0f, 0f, 0f, cell.PartCount, cell.Parts[0].Round,
            (prepared.Slot + 1) / 255f, 0f);

        _frame.SetWorldTransform(Matrix3x2.Identity);
        BindSolid(prepared.Slot, cell, contact);
        _frame.Handle.DrawRect(baseShape.Enlarged(0.08f), Color.White);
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
                Strength = cast.Strength * prepared.Detail,
                Lamp = OwnerId(source.Uid),
            };
            var shader = BindSolid(_limit + i, cell, binding);
            _frame.BindSource(shader, source);
            var delta = cast.Direction * cast.Length;
            var area = Box2.CenteredAround(baseShape.Center + delta * 0.5f, baseShape.Size + Vector2.Abs(delta));
            _frame.Handle.DrawRect(area.Enlarged(cast.Penumbra + 0.035f), Color.White);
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
            shader.SetParameter("contact_center", binding.Origin);
            shader.SetParameter("shadow_axis", binding.Direction);
            shader.SetParameter("shadow_slope", binding.Slope);
            shader.SetParameter("shadow_reach", binding.Reach);
            shader.SetParameter("shadow_penumbra", binding.Penumbra);
            shader.SetParameter("solid_height", binding.Height);
            shader.SetParameter("contact_strength", binding.Strength);
            shader.SetParameter("owner_id", binding.Owner);
            shader.SetParameter("lamp_id", binding.Lamp);
            shader.SetParameter("part_count", binding.Count);
            shader.SetParameter("round_body", binding.Round);
            if (binding.Slope == 0f)
                shader.SetParameter("light_mask", Texture.White);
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
