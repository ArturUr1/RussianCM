// RuCM / CMU14
using System.Linq;
using System.Text.Json;
using Content.Server._RuMC14.DistressTelemetry;
using NUnit.Framework;
using Robust.Shared.Map;

namespace Content.Tests._RuCM.DistressTelemetry;

[TestFixture]
public sealed class DistressFieldTest
{
    [Test]
    public void OneSectorCanOnlyBelongToOneCategoryAndSnapshotsDoNotChange()
    {
        var sectors = new DistressSectors();
        var level = new MapId(1);
        Assert.That(sectors.Snapshot(0, 3), Is.EqualTo(new DistressFieldSample(0, 0, 0, 0, 3)));

        sectors.Add(new MapCoordinates(0, 0, level), true);
        sectors.Add(new MapCoordinates(15.99f, 15.99f, level), true);
        var before = sectors.Snapshot(60, 2);
        sectors.Add(new MapCoordinates(8, 8, level), false);
        sectors.Add(new MapCoordinates(8, 8, level), false);
        sectors.Add(new MapCoordinates(16, 0, level), false);
        sectors.Add(new MapCoordinates(0, 16, level), true);

        Assert.That(before, Is.EqualTo(new DistressFieldSample(60, 1, 0, 0, 2)));
        Assert.That(sectors.Snapshot(120, 1), Is.EqualTo(new DistressFieldSample(120, 1, 1, 1, 1)));
    }

    [Test]
    public void NegativeCoordinatesAndSeparateLevelsDoNotCreateFalseContests()
    {
        var sectors = new DistressSectors();
        var level = new MapId(1);
        sectors.Add(new MapCoordinates(-0.1f, 0, level), true);
        sectors.Add(new MapCoordinates(-16, 0, level), true);
        sectors.Add(new MapCoordinates(-16.1f, 0, level), false);
        sectors.Add(new MapCoordinates(0, 0, level), false);
        sectors.Add(new MapCoordinates(0, 0, new MapId(2)), true);

        Assert.That(sectors.Snapshot(0, 0), Is.EqualTo(new DistressFieldSample(0, 2, 2, 0, 0)));
    }

    [Test]
    public void OnlyAggregateCountsLeaveTheFieldSample()
    {
        var sectors = new DistressSectors();
        sectors.Add(new MapCoordinates(123, 456, new MapId(7)), true);
        var json = JsonSerializer.SerializeToElement(sectors.Snapshot(60, 3),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        Assert.That(json.EnumerateObject().Select(property => property.Name), Is.EquivalentTo(
            new[] { "seconds", "govforSectors", "xenoSectors", "contestedSectors", "barricades" }));
    }
}
