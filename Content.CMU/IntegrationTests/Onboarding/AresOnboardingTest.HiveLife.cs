using System.Linq;
using Content.Client._RMC14.Xenonids.Evolution;
using Content.Client._RMC14.Xenonids.UI;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared.Actions;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    private async Task OpenCastePicker()
    {
        await CheckCue<ActionButton>();
        await Ability("ActionXenoEvolve");
        await CheckCue<ScrollContainer>();
    }

    private async Task PickCaste(int choice, int count, string expected)
    {
        var larva = Student;
        var hive = Server.System<SharedXenoHiveSystem>().GetHive(larva)!.Value.Owner;
        var menu = Ui.WindowRoot.Children.OfType<XenoEvolutionWindow>().Single();
        var rows = menu.EvolutionsContainer.Children.OfType<XenoChoiceControl>().Where(c => c.VisibleInTree).ToArray();
        Assert.That(menu.OvipositorNeededLabel.Visible, Is.False, "Training points do not require a live queen");
        Assert.That(menu.OvermindNeededLabel.Visible, Is.False);
        Assert.That(rows, Has.Length.EqualTo(count));
        Assert.That(rows.All(control => !control.Button.Disabled), Is.True);
        await Click(rows[choice].Button);
        for (var i = 0; i < 10 && Student == larva; i++)
            await AdvanceTime(0.25);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Student, Is.Not.EqualTo(larva));
            Assert.That(Id(Student), Is.EqualTo("CMUOnboarding" + expected));
            Assert.That(Server.System<SharedXenoHiveSystem>().GetHive(Student)!.Value.Owner, Is.EqualTo(hive));
            Assert.That(SEntMan.EntityExists(larva), Is.False);
        });
        await CheckPrivateHive();
    }

    [TestCase(0, "PlayerDrone")]
    [TestCase(1, "Defender")]
    [TestCase(2, "Sentinel")]
    [TestCase(3, "Runner")]
    public async Task HiveLifeFromLobbyToCompletion(int choice, string expected)
    {
        var room = await StartAssessedCourse(RMCOnboardingTrack.HiveLife, true);
        await CheckPrivateHive();
        await CheckStep("hive-birth", 1, 14, true);
        await CheckStep("hive-queen", 2, 14);
        await CheckCue<AlertControl>();
        await MoveTo(-2.5f, 1.5f);
        await CheckStep("hive-status", 3, 14, true);
        await CheckStep("hive-message", 4, 14);
        await CheckCue<Control>();
        await Speak("Not the hive.");
        await CheckStep("hive-message", 4, 14);
        await Speak(";Ready.");
        await CheckStep("hive-reply", 5, 14, true);
        await CheckStep("hive-nursery", 6, 14);
        await MoveTo(2.5f, 2.5f);
        await CheckStep("hive-menu", 7, 14);
        await OpenCastePicker();
        await CheckStep("hive-choice", 8, 14);
        await PickCaste(choice, 4, expected);
        await CheckStep("hive-mature", 9, 14, true);
        await CheckStep("hive-scent", 10, 14);
        await MoveTo(4.5f, 0.5f);
        await CheckStep("hive-order", 11, 14, true);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<XenoRecoveryPheromonesComponent>(Student), Is.True));
        await CheckStep("hive-gather", 12, 14);
        await MoveTo(4.5f, -2.5f);
        await CheckStep("hive-return", 13, 14);
        await MoveTo(-2.5f, 1.5f);
        await CheckStep("hive-finish", 14, 14, true);
        await CheckComplete(RMCOnboardingTrack.HiveLife, room, 1);
    }
}
