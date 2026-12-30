using Content.Client.Chat.Managers;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Radio.Components;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    private async Task Speak(string line)
    {
        await Client.WaitPost(() => Client.ResolveDependency<IChatManager>().SendMessage(line, ChatSelectChannel.Local));
        await Pair.RunTicksSync(16);
    }

    [Test]
    public async Task DeploymentFromLobbyToCompletion()
    {
        var room = await StartAssessedCourse(RMCOnboardingTrack.Deployment, true);
        await CheckStep("landing-roster", 1, 17, true);
        await CheckStep("landing-headset", 2, 17);
        var headset = await PickUp("CMUOnboardingHeadset");
        await CheckCue<SlotButton>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryEquip(Student, headset, "ears"), Is.True);
            Assert.That(SEntMan.GetComponent<WearingHeadsetComponent>(Student).Headset, Is.EqualTo(headset));
        });

        await CheckStep("landing-leader", 3, 17);
        await CheckCue<AlertControl>();
        await MoveTo(-8.5f, -0.5f);
        await CheckStep("landing-team", 4, 17);
        await CheckCue<AlertControl>();
        await MoveTo(-9.5f, 3.5f);
        await CheckStep("landing-channel", 5, 17, true);
        await CheckStep("landing-ready", 6, 17);
        await CheckCue<Control>();
        await Speak("Ready.");
        await Speak(";Wrong channel.");
        await CheckStep("landing-ready", 6, 17);
        await Server.WaitAssertion(() =>
        {
            var chat = Server.System<SharedChatSystem>();
            Assert.That(chat.TryProcessRadioMessage(Student, ":а Ready.", out _, out var channel), Is.True);
            Assert.That(channel?.ID, Is.EqualTo("radioGovforAlpha"));
        });
        await Speak(":a Boarded.");
        await CheckStep("landing-brief", 7, 17);
        await MoveTo(-5.5f, 4.5f);
        await CheckStep("landing-orders", 8, 17, true);
        await CheckStep("landing-hangar", 9, 17);
        await MoveTo(-4.5f, -2.5f);
        await CheckStep("landing-board", 10, 17);
        await Server.WaitAssertion(() => Assert.That(Inventory.TryUnequip(Student, "ears"), Is.True));
        await MoveTo(-1.5f, -2.5f);
        await CheckStep("landing-board", 10, 17);
        Assert.That(await Objective(), Is.EqualTo(headset), "Never seal the headset outside the shuttle");
        await MoveTo(-4.5f, -2.5f);
        await PickUp("CMUOnboardingHeadset");
        await Server.WaitAssertion(() => Assert.That(Inventory.TryEquip(Student, headset, "ears"), Is.True));
        await MoveTo(-1.5f, -2.5f);
        await CheckStep("landing-buckle", 11, 17);
        var seat = await Objective();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Interact.InRangeUnobstructed(Student, seat), Is.True);
            Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(Student, Student, seat), Is.True);
        });
        await CheckStep("landing-flight", 12, 17);
        await CheckCue<AlertControl>();
        await AdvanceTime(1);
        await Server.WaitPost(() => Server.System<SharedBuckleSystem>().Unbuckle(Student, Student));
        await AdvanceTime(6);
        await CheckStep("landing-flight", 12, 17);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(Student, Student, seat), Is.True));

        await CheckStep("landing-unbuckle", 13, 17);
        await CheckCue<AlertControl>();
        await Server.WaitPost(() => Server.System<SharedBuckleSystem>().Unbuckle(Student, Student));
        await CheckStep("landing-surface", 14, 17);
        await MoveTo(4.5f, -2.5f);
        await CheckStep("landing-rally", 15, 17);
        await CheckCue<AlertControl>();
        Assert.That(Probe.Current!.Target, Is.Null, "The final rally must rely on the fireteam tracker");
        await MoveTo(5.5f, 1.5f);
        await CheckStep("landing-rally", 15, 17);
        await MoveTo(11.5f, 2.5f);
        await CheckStep("landing-report", 16, 17);
        await MoveTo(6.5f, 2.5f);
        await Speak(":а Далеко.");
        await CheckStep("landing-report", 16, 17);
        await CheckCue<AlertControl>();
        await MoveTo(11.5f, 2.5f);
        await CheckCue<Control>();
        await Speak(":а На месте.");
        await CheckStep("landing-finish", 17, 17, true);
        await CheckComplete(RMCOnboardingTrack.Deployment, room, 1);
    }
}
