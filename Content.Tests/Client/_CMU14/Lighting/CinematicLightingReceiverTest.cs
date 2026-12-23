using System.Numerics;
using Content.Client.CMU14.Lighting;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests.Client.CMU14.Lighting;

[TestFixture]
public sealed class CinematicLightingReceiverTest
{
    [TestCase(0)]
    [TestCase(37)]
    [TestCase(90)]
    public void ReceiverGridSnapsToNearestPixelWithRotationAndUnequalScale(int degrees)
    {
        var grid = new Vector2(5.23f, -2.77f);
        var view = new Vector2(3.17f, -1.61f);
        var rotation = Angle.FromDegrees(degrees);
        var size = new Vector2(641f, 483f);
        var offset = CinematicContactRenderer.ReceiverGridOffset(grid, view, rotation, new Vector2(0.5f, 1.25f), size);

        Vector2 Project(Vector2 world) =>
            rotation.RotateVec(world - view) * new Vector2(16f, -40f) + size * 0.5f;

        Assert.That(Vector2.Distance(Project(grid + offset), Project(grid).Rounded()), Is.LessThan(0.0001f));
    }

    [Test]
    public void ReceiverGridHalfPixelsMatchClydeRounding()
    {
        // Both axes are exactly halfway between pixels. The closest even
        // screen coordinates are (320, 242), with Y pointing down.
        var offset = CinematicContactRenderer.ReceiverGridOffset(Vector2.Zero, Vector2.Zero, Angle.Zero,
            Vector2.One, new Vector2(641f, 483f));
        Assert.That(offset, Is.EqualTo(new Vector2(-1f / 64f, -1f / 64f)));
    }
}
