// RuCM / CMU14
using System;
using System.Collections.Generic;
using Content.Server._RuMC14.DistressTelemetry;
using NUnit.Framework;

namespace Content.Tests._RuCM.DistressTelemetry;

[TestFixture]
public sealed class DistressSnapshotTest
{
    [Test]
    public void SeparatesUnloadedProfilesFromNewPlayersAndUnknownJobs()
    {
        var snapshot = new DistressSnapshot();
        var times = new Dictionary<string, TimeSpan>
        {
            ["Overall"] = TimeSpan.FromMinutes(758),
            ["CommandTracker"] = TimeSpan.FromMinutes(243),
            ["OtherTracker"] = TimeSpan.FromHours(500),
        };
        snapshot.AddExperience("govfor", times, "CommandTracker");
        snapshot.AddExperience("govfor", times, null);
        snapshot.AddExperience("govfor", null, "CommandTracker");
        snapshot.AddExperience("govfor", new Dictionary<string, TimeSpan>(), "CommandTracker");
        var aggregate = snapshot.Experience["govfor"];
        Assert.That(aggregate.Count, Is.EqualTo(4));
        Assert.That(aggregate.Tracked, Is.EqualTo(3));
        Assert.That(aggregate.RoleTracked, Is.EqualTo(2));
        Assert.That(aggregate.OverallMinutes, Is.EqualTo(2 * 720));
        Assert.That(aggregate.RoleMinutes, Is.EqualTo(240));
    }

    [TestCase(0, true)]
    [TestCase(600, true)]
    [TestCase(601, false)]
    public void ExperienceIsRestrictedToOpeningRoster(int seconds, bool expected)
    {
        Assert.That(new DistressSnapshot { Seconds = seconds }.CollectExperience, Is.EqualTo(expected));
    }

    [TestCase("PlatoonCommander", "command")]
    [TestCase("SquadSergeant", "command")]
    [TestCase("PlatoonCorpsman", "medical")]
    [TestCase("CMO", "medical")]
    [TestCase("SquadRifleman", null)]
    public void GroupsByRoleFamily(string role, string? group)
    {
        Assert.That(DistressSnapshot.GovforGroup(role), Is.EqualTo(group));
    }
}
