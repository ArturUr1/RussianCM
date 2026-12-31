using Content.Server._RMC14.Onboarding;

namespace Content.IntegrationTests._RMC14;

[TestFixture]
public sealed class AresOnboardingWardScheduleTest
{
    [Test]
    public void DifficultyGracePeriodAndCeiling()
    {
        var schedule = new RMCWardSchedule();
        var expected = new[] { 1.5f, 1.5f, 3, 4, 5, 6, 9, 12, 12 };
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.That(schedule.Next(false, false, true), Is.EqualTo(RMCWardPhase.Normal));
            Assert.That(schedule.Severity, Is.EqualTo(expected[i]));
            Assert.That(schedule.Wave, Is.EqualTo(i + 1));
        }
    }

    [TestCase(true, 4)]
    [TestCase(false, 3)]
    public void MassCasualtyAlwaysGivesRestock(bool harder, int expected)
    {
        var schedule = new RMCWardSchedule();
        for (var wave = 1; wave < 6; wave++)
            Assert.That(schedule.Next(true, true, true), Is.EqualTo(RMCWardPhase.Normal));
        Assert.That(schedule.Next(true, true, true), Is.EqualTo(RMCWardPhase.MassCasualty));
        Assert.That(schedule.Severity, Is.EqualTo(9));
        Assert.That(schedule.Next(false, false, harder), Is.EqualTo(RMCWardPhase.Resupply));
        Assert.That(schedule.Severity, Is.EqualTo(expected));
        Assert.That(schedule.Wave, Is.EqualTo(6));
        Assert.That(schedule.Next(true, true, false), Is.EqualTo(RMCWardPhase.Normal));
        Assert.That(schedule.Wave, Is.EqualTo(7));
    }

    [Test]
    public void RestockCanPrecedeMassCasualtyWithoutLosingTheWave()
    {
        var schedule = new RMCWardSchedule();
        for (var i = 0; i < 6; i++)
            schedule.Next(false, false, false);
        Assert.That(schedule.Next(true, true, true), Is.EqualTo(RMCWardPhase.Resupply));
        Assert.That(schedule.Wave, Is.EqualTo(6));
        Assert.That(schedule.Next(true, true, false), Is.EqualTo(RMCWardPhase.MassCasualty));
        Assert.That(schedule.Wave, Is.EqualTo(7));
        Assert.That(schedule.Severity, Is.EqualTo(4));
    }
}
