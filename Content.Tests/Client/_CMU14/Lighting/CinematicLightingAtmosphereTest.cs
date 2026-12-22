using System.Numerics;
using NUnit.Framework;
using static Content.Client.CMU14.Lighting.CinematicAtmosphereRenderer;

namespace Content.Tests.Client.CMU14.Lighting;

[TestFixture]
public sealed class CinematicLightingAtmosphereTest
{
    [Test]
    public void CrossingTheBeamLimitDoesNotSwitchOnAFullStrengthLight()
    {
        var entering = BeamGain(1.001f, 1f);
        var passing = BeamGain(1.1f, 1f);
        var clear = BeamGain(2f, 1f);
        Assert.Multiple(() =>
        {
            Assert.That(BeamGain(1f, 1f), Is.Zero);
            Assert.That(entering, Is.InRange(0f, 0.001f));
            Assert.That(passing, Is.GreaterThan(entering).And.LessThan(clear));
            Assert.That(clear, Is.EqualTo(BeamGain(2f, 0f)).And.Positive);
        });
    }

    [Test]
    public void ClearAirDoesNotTurnTheLightRadiusIntoFog()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VolumeDensity(1f, true, false, null, 0f), Is.Zero);
            Assert.That(VolumeDensity(1f, true, true, null, 0f), Is.Zero);
            Assert.That(VolumeDensity(1f, false, true, null, 0f), Is.Zero);
            Assert.That(VolumeDensity(1f, true, true, null, 0.5f), Is.Positive);
            Assert.That(VolumeDensity(1f, false, true, null, 0.5f), Is.Zero);
            Assert.That(VolumeDensity(1f, false, true, 0.4f, 0f), Is.Positive);
        });
    }

    [Test]
    public void DisablingAtmosphereSuppressesWeatherAndMotes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VolumeDensity(0f, true, true, 1f, 1f), Is.Zero);
            Assert.That(MoteFlow(true, false, true, Vector2.One, 0f), Is.EqualTo(Vector4.Zero));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ReducedMotionFreezesBothAmbientWindAndFallbackBreeze(bool hasClimate)
    {
        var before = MoteFlow(true, true, hasClimate, new Vector2(12f, 3f), 0.3f);
        var after = MoteFlow(true, true, hasClimate, new Vector2(14f, 6f), 0.3f);
        Assert.Multiple(() =>
        {
            Assert.That(after, Is.EqualTo(before));
            Assert.That(after.Z, Is.Zero);
            Assert.That(after.W, Is.Positive);
            Assert.That(MoteFlow(true, false, hasClimate, new Vector2(12f, 3f), 0.3f), Is.Not.EqualTo(before));
            Assert.That(MoteFlow(false, false, hasClimate, new Vector2(12f, 3f), 0.3f), Is.EqualTo(Vector4.Zero));
        });
    }
}
