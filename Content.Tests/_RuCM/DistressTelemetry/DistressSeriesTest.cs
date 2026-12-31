using System;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Server._RuMC14.DistressTelemetry;
using NUnit.Framework;

namespace Content.Tests._RuCM.DistressTelemetry;

// CMU14: verify the boundaries of the game-to-analytics contract.
[TestFixture]
public sealed class DistressSeriesTest
{
    [Test]
    public async Task FinalRetryUsesTheFrozenRecordWithoutRepeatingCheckpoints()
    {
        var series = new DistressSeries(17, 60, false, "build-123");
        series.Append(new DistressSnapshot { Seconds = 60 }, false);
        var prefix = series.Freeze(false, null, null, null);
        var attempts = 0;
        Task Write(string payload)
        {
            if (++attempts == 1)
                throw new TimeoutException();

            using var json = JsonDocument.Parse(payload);
            Assert.That(json.RootElement.GetProperty("complete").GetBoolean(), Is.True);
            return Task.CompletedTask;
        }

        Assert.ThrowsAsync<TimeoutException>(() => prefix.SaveAsync(Write));
        Assert.That(attempts, Is.EqualTo(1));
        attempts = 0;
        await series.Freeze(true, null, null, null).SaveAsync(Write);
        Assert.That(attempts, Is.EqualTo(2));
    }

    [TestCase("DistressSignal", 12, true, true)]
    [TestCase("DistressSignal", 12, false, false)]
    [TestCase("DistressSignal", 0, true, false)]
    [TestCase("CMDistressSignal", 12, true, false)]
    [TestCase("ColonyFall", 12, true, false)]
    [TestCase(null, 12, true, false)]
    public void OnlyCollectTheRequestedPreset(string? preset, int id, bool enabled, bool expected)
    {
        Assert.That(DistressSeries.ShouldStart(preset, id, enabled), Is.EqualTo(expected));
    }

    [Test]
    public void PrefixIsFrozenAndDelayedThreatAppearsInFinalDocument()
    {
        var series = new DistressSeries(17, 60, false, "build-123");
        series.Append(new DistressSnapshot { Seconds = 0 }, false);
        var start = series.Freeze(false, "AUPlanetLV327", "USCM", null);
        series.Events.TryAdd("first_contact", 70);
        series.Events.TryAdd("first_contact", 91);
        series.Counters["govfor_deaths"] = 1;
        series.Append(new DistressSnapshot { Seconds = 125 }, false);
        series.Counters["govfor_deaths"] = 2;
        series.Append(new DistressSnapshot { Seconds = 125 }, true);
        var final = series.Freeze(true, "AUPlanetLV327", "USCM", "XenoThreat");
        Assert.That(start.Samples, Has.Length.EqualTo(1));
        Assert.That(start.Events, Is.Empty);
        Assert.That(start.Counters, Is.Empty);
        Assert.That(start.Threat, Is.Null);
        Assert.That(series.Sequence, Is.EqualTo(3));
        using var json = JsonDocument.Parse(final.Serialize());
        var payload = json.RootElement;
        Assert.That(payload.GetProperty("schema").GetInt32(), Is.EqualTo(1));
        Assert.That(payload.GetProperty("preset").GetString(), Is.EqualTo("DistressSignal"));
        Assert.That(payload.GetProperty("complete").GetBoolean(), Is.True);
        Assert.That(payload.GetProperty("readyPlayers").GetInt32(), Is.EqualTo(60));
        Assert.That(payload.GetProperty("threat").GetString(), Is.EqualTo("XenoThreat"));
        Assert.That(payload.GetProperty("events").GetProperty("first_contact").GetInt32(), Is.EqualTo(70));
        var samples = payload.GetProperty("samples");
        Assert.That(samples.GetArrayLength(), Is.EqualTo(2));
        Assert.That(samples[0].GetProperty("counters").EnumerateObject(), Is.Empty);
        Assert.That(samples[1].GetProperty("counters").GetProperty("govfor_deaths").GetInt32(), Is.EqualTo(2));
        Assert.That(samples[1].GetProperty("burrowedLarvae").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [Test]
    public void VeryLongRoundRetainsOpeningAndFinalStateWithoutUnboundedGrowth()
    {
        var series = new DistressSeries(31, null, true, null);
        for (var i = 0; i < 500; i++)
            series.Append(new DistressSnapshot { Seconds = i * 60 }, false);
        series.Append(new DistressSnapshot { Seconds = 30000 }, true);
        var result = series.Freeze(true, null, null, null);
        Assert.That(result.Samples, Has.Length.EqualTo(362));
        Assert.That(result.Samples[0].Seconds, Is.Zero);
        Assert.That(result.Samples[^1].Seconds, Is.EqualTo(30000));
        Assert.That(result.Truncated, Is.True);
        Assert.That(result.ReadyPlayers, Is.Null);
    }
}
