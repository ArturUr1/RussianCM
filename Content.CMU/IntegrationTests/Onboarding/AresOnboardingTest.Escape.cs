using Content.Client.Options.UI;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.CCVar;
using Content.Shared.Movement.Systems;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    [Test]
    public async Task EscapeKeepsLessonAndClosesOrdinaryWindows()
    {
        var room = await StartCourse(RMCOnboardingTrack.MilitaryEquipment);
        await CheckStep("military-cryo", 1, 11);
        await Press(EngineKeyFunctions.MoveUp);
        await CheckStep("take-food", 2, 11);
        await Walk(MoveButtons.Right, -1.63f);
        await Walk(MoveButtons.Up, -0.75f);
        var bar = await Vend("CMUOnboardingFood", "CMMarineProteinBar");
        await CheckStep("finish-food", 3, 11);
        var task = TaskPanel;
        var token = Probe.Current!.Token;
        var student = Student;

        async Task Escape(bool shift = false)
        {
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                static KeyEventArgs Key(Keyboard.Key key, bool shifted) =>
                    new(key, false, false, false, shifted, false, 0);

                if (shift)
                    input.KeyDown(Key(Keyboard.Key.Shift, true));
                input.KeyDown(Key(Keyboard.Key.Escape, shift));
                input.KeyUp(Key(Keyboard.Key.Escape, shift));
                if (shift)
                    input.KeyUp(Key(Keyboard.Key.Shift, false));
            });
            await Pair.RunTicksSync(16);
            await Client.WaitAssertion(() =>
            {
                Assert.That(task.VisibleInTree, Is.True, "Closing windows must not exit the lesson");
                Assert.That(TaskPanel, Is.SameAs(task));
                Assert.That(Probe.Current?.Token, Is.EqualTo(token));
            });
        }

        await Escape();
        await Client.WaitAssertion(() => Assert.That(Ui.WindowRoot.Children.OfType<EscapeMenu>(), Is.Not.Empty));
        await Escape();
        await Client.WaitAssertion(() => Assert.That(Ui.WindowRoot.Children.OfType<EscapeMenu>(), Is.Empty));

        foreach (var shift in new[] { false, true })
        {
            FancyWindow other = default!;
            await Client.WaitPost(() =>
            {
                other = new FancyWindow();
                other.OpenCentered();
            });
            await Click(task.FindControl<ContainerButton>("FoldButton"));
            await Client.WaitAssertion(() =>
            {
                Assert.That(task.FindControl<ScrollContainer>("Instructions").VisibleInTree, Is.EqualTo(shift));
                Assert.That(task.FindControl<Label>("TitleLabel").VisibleInTree, Is.True);
            });
            await Escape(shift);
            await Client.WaitAssertion(() => Assert.That(other.IsOpen, Is.False));
        }

        // Both in-game HUDs persist across rounds. The panel must move, not duplicate.
        var layout = Client.CfgMan.GetCVar(CCVars.UILayout);
        foreach (var mode in new[] { "Default", "Separated", layout })
        {
            var previous = task.Parent;
            await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.UILayout, mode));
            await Pair.RunTicksSync(12);
            await Client.WaitAssertion(() =>
            {
                Assert.That(TaskPanel, Is.SameAs(task));
                if (previous != task.Parent)
                    Assert.That(previous!.Children, Does.Not.Contain(task));
                var game = (InGameScreen) Ui.ActiveScreen!;
                Assert.That(game.ChatBox.ChatInput.VisibleInTree, Is.True);
                if (game is DefaultGameScreen && game.Width >= 800)
                {
                    Assert.That(game.ChatBox.Position.X, Is.GreaterThan(game.Width / 2), "The lesson covered the player");
                    if (game.Height >= 760 && game.ChatBox.ChatPanes.VisibleInTree)
                        Assert.That(game.ChatBox.ChatPanes.Height, Is.GreaterThan(48), "No readable chat history");
                }
                Assert.That(task.VisibleInTree, Is.True);
                Assert.That(Probe.Current?.Token, Is.EqualTo(token));
            });
        }

        await CheckStep("finish-food", 3, 11);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Student, Is.EqualTo(student));
            Assert.That(Xform(Student).MapID, Is.EqualTo(room));
            Assert.That(Hands.IsHolding(Student, bar), Is.True);
        });

        await Click(task.FindControl<Button>("ExitButton"));
        await Pair.RunTicksSync(20);
        await Server.WaitAssertion(() => Assert.That(ServerSession!.AttachedEntity, Is.Null));
        await Client.WaitAssertion(() => Assert.That(task.Parent, Is.Null));
    }
}
