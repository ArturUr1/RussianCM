using System.Collections.Generic;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Stealth;
using Content.Shared.CMU14.Yautja;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [Test]
    public async Task PredalienCourseFromLobbyToCompletion()
    {
        var room = await StartAssessedCourse(RMCOnboardingTrack.Predalien, true);
        await CheckPrivateHive();
        await CheckStep("pred-welcome", 1, 17, true);
        await CheckStep("pred-hunt", 2, 17, true);
        await CheckStep("pred-rush", 3, 17);
        await Ability("CMUActionYautjaAbominationRush");
        await CheckStep("pred-rush-info", 4, 17, true);
        await CheckStep("pred-roar-info", 5, 17, true);
        await CheckStep("pred-roar", 6, 17);
        EntityUid hunter = default;
        await Server.WaitAssertion(() =>
        {
            hunter = FindItem("CMUMobYautja");
            Assert.That(SEntMan.HasComponent<EntityActiveInvisibleComponent>(hunter), Is.True);
            Assert.That(SEntMan.GetComponent<YautjaAbominationComponent>(Student).Announced, Is.True);
        });
        await Ability("CMUActionYautjaAbominationRoar");
        await CheckStep("pred-decloak", 7, 17, true);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<EntityActiveInvisibleComponent>(hunter), Is.False));
        await CheckStep("pred-smash-info", 8, 17, true);
        await CheckStep("pred-smash", 9, 17);
        var marine = await Objective();
        await Ability("CMUActionYautjaAbominationSmash", marine);
        await CheckStep("pred-hit", 10, 17, true);
        await CheckStep("pred-frenzy-info", 11, 17, true);
        await CheckStep("pred-frenzy", 12, 17);
        marine = await Objective();
        await MoveTo(1.5f, 0.5f);
        await Ability("CMUActionYautjaAbominationFrenzy", marine);
        await CheckStep("pred-toggle", 13, 17);
        await Ability("CMUActionYautjaAbominationToggleFrenzy");
        await CheckStep("pred-area", 14, 17);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<YautjaAbominationComponent>(Student).FrenzyAreaMode, Is.True));
        await Ability("CMUActionYautjaAbominationFrenzy", marine);
        await CheckStep("pred-combat", 15, 17, true);
        await CheckStep("pred-kills", 16, 17);
        var victims = new HashSet<EntityUid>();
        for (var i = 0; i < 3; i++)
        {
            var next = await Objective();
            Assert.That(victims.Add(next), Is.True);
            await ClawToDeath(next);
        }
        await CheckStep("pred-finish", 17, 17, true);
        await CheckComplete(RMCOnboardingTrack.Predalien, room, 1);
    }
}
