using System;
using System.IO;
using System.Text.Json;
using Content.Server._RuMC14.DistressTelemetry;
using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;

namespace Content.Tests._RuCM.DistressTelemetry;

// CMU14: stable within an installation, unlinkable across independently keyed servers.
[TestFixture]
public sealed class DistressRosterTest
{
    [Test]
    public void KeySurvivesRestartButNeverEntersPayload()
    {
        var storage = new VirtualWritableDirProvider();
        var account = Guid.NewGuid();
        var first = DistressRoster.LoadKey(storage);
        string Observe(IWritableDirProvider dir)
        {
            var roster = new DistressRoster(DistressRoster.LoadKey(dir));
            roster.Observe(300, account, LoginType.LoggedIn, "govfor", "PlatoonCommander");
            var json = JsonSerializer.Serialize(roster.Freeze());
            Assert.That(json, Does.Not.Contain(account.ToString("N")).IgnoreCase);
            Assert.That(json, Does.Not.Contain(account.ToString()).IgnoreCase);
            Assert.That(json, Does.Not.Contain(Convert.ToHexString(first)));
            return roster.Freeze()![0].Key;
        }

        var key = Observe(storage);
        Assert.That(key, Has.Length.EqualTo(32));
        Assert.That(Observe(storage), Is.EqualTo(key));
        Assert.That(Observe(new VirtualWritableDirProvider()), Is.Not.EqualTo(key));
    }

    [Test]
    public void TornKeyIsNotSilentlyRotated()
    {
        var storage = new VirtualWritableDirProvider();
        using (var stream = storage.Open(DistressRoster.KeyPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            stream.WriteByte(123);
        Assert.Throws<EndOfStreamException>(() => DistressRoster.LoadKey(storage));
        Assert.Throws<EndOfStreamException>(() => DistressRoster.LoadKey(storage));
    }

    [Test]
    public void ParticipationIsPerMinuteAndPerRoleWithAnIndependentOpeningFlag()
    {
        var roster = new DistressRoster(DistressRoster.LoadKey(new VirtualWritableDirProvider()));
        var player = Guid.NewGuid();
        roster.Observe(0, Guid.NewGuid(), LoginType.Guest, "govfor", "SquadRifleman");
        roster.Observe(0, player, LoginType.LoggedIn, "govfor", "SquadRifleman");
        roster.Observe(301, player, LoginType.LoggedIn, "govfor", "PlatoonCommander");
        roster.Observe(341, player, LoginType.LoggedIn, "govfor", "PlatoonCommander");
        var prefix = roster.Freeze()!;
        roster.Observe(360, player, LoginType.LoggedIn, "govfor", "PlatoonCommander");
        roster.Observe(480, player, LoginType.LoggedIn, "xenos", "CMXenoLarva");
        var result = roster.Freeze()!;
        Assert.That(prefix, Has.Length.EqualTo(2));
        Assert.That(prefix[1].Ticks, Is.EqualTo(1));
        Assert.That(result, Has.Length.EqualTo(3));
        Assert.That(result[0].Opening, Is.False);
        Assert.That(result[1].Opening, Is.True);
        Assert.That(result[1].Ticks, Is.EqualTo(2));
        Assert.That(result[2].Key, Is.EqualTo(result[1].Key));
        Assert.That(result[2].Opening, Is.False);
    }

    [TestCase("warrior_1", "control", true)]
    [TestCase("balance-2026", "trial", true)]
    [TestCase("", "trial", false)]
    [TestCase("bad label", "control", false)]
    [TestCase("warrior_1", "freeform", false)]
    public void ExperimentNeedsBothValidTags(string name, string arm, bool valid)
        => Assert.That(DistressExperiment.Parse(name, arm) != null, Is.EqualTo(valid));
}
