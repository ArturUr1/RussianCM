using System.Numerics;
using System.Runtime.InteropServices;
using Content.Client.CMU14.Lighting.Configuration;
using Depth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client.CMU14.Lighting;

internal sealed partial class CinematicContactRenderer
{
    // The frame source list is already bounded. Share RGB decoding across all casters
    // and refresh a slot if a light changes colour or the frame gets reordered.
    private readonly (Color Color, float Luminance)[] _lightColors =
        new (Color, float)[CinematicLightingQuality.For(4).Sources];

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
            if (distanceSq >= source.Radius * source.Radius)
                continue;

            ref var color = ref _lightColors[i];
            if (color.Color != source.Color)
                color = (source.Color, CinematicLightingGeometry.ShadowLuminance(source.Color));
            var power = source.Energy * source.Profile.Spill * color.Luminance;
            var weight = CinematicLightingGeometry.ShadowWeight(distanceSq, source.Radius, power);
            if (weight < 0.002f)
                continue;

            var mesh = _occlusion.GetMesh(source, _quality);
            if (!mesh.Valid || mesh.MountNormal != Vector2.Zero && Vector2.Dot(delta, mesh.MountNormal) <= 0f)
                continue;

            // Test incoming light at its real offset, but project away from the base of
            // a tall lamp. Directly under the light it still fills other lamps' shadows.
            var from = source.Sprite?.DrawDepth == (int) Depth.Mobs ? source.EntityPosition : source.Position;
            var away = caster.Origin - from;
            var distance = away.Length();
            if (distanceSq <= 0.000001f || distance <= 0.001f)
            {
                total += weight;
                continue;
            }

            var ray = away / distance;
            var extent = CinematicLightingGeometry.ShadowLength(distance, pose.Height, pose.GroundReach);
            var free = CinematicLightingGeometry.ShadowReach(source.Position, caster.Origin, pose.Foot, ray,
                extent, pose.Size.X * 0.5f, CollectionsMarshal.AsSpan(mesh.Edges));
            if (free <= 0f)
                continue;

            total += weight;
            weight *= distance * distance / (distance * distance + 0.16f);
            if (free < 0.012f || weight < 0.002f)
                continue;

            // Stable tie-break independent of camera-dependent source ranking.
            var index = count;
            while (index > 0)
            {
                ref readonly var previous = ref _lights[index - 1];
                if (previous.Strength > weight || previous.Strength == weight &&
                    sources[previous.Source].Uid.Id < source.Uid.Id)
                    break;
                index--;
            }
            if (index >= _lights.Length)
                continue;
            count = Math.Min(count + 1, _lights.Length);
            for (var j = count - 1; j > index; j--)
                _lights[j] = _lights[j - 1];
            var penumbra = CinematicLightingGeometry.ShadowPenumbra(ray, source.LuminousAxis,
                source.LuminousSpan, source.Profile.EmissionSize, distance, pose.Flat ? free : extent);
            _lights[index] = new Projection(i, ray, extent, free, weight, penumbra);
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
            if (gain >= 0.002f)
                _projections.Add(light with { Strength = gain * Math.Clamp(pose.Strength / 0.32f, 0f, 1f) });
        }
    }
}
