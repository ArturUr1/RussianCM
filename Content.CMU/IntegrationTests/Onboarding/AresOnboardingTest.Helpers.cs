// CMU14: RuCM A.R.E.S. training.
using Content.Client._RMC14.Onboarding;
using Content.Client._RMC14.Vendors;
using Content.Client.CMU14.Onboarding;
using Content.Client.Lobby.UI;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Character.Windows;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Vendors;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Input;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests._RMC14;

public sealed partial class AresOnboardingTest
{
    private IUserInterfaceManager Ui => Client.ResolveDependency<IUserInterfaceManager>();
    private RMCOnboardingTaskPanel TaskPanel => PanelFor(Ui);
    private static RMCOnboardingTaskPanel PanelFor(IUserInterfaceManager ui) =>
        ((InGameScreen) ui.ActiveScreen!).ChatBox.HudRows.Children.OfType<RMCOnboardingTaskPanel>().Single();
    private SharedHandsSystem Hands => Server.System<SharedHandsSystem>();
    private SharedInteractionSystem Interact => Server.System<SharedInteractionSystem>();
    private InventorySystem Inventory => Server.System<InventorySystem>();
    private EntityUid Student => ServerSession!.AttachedEntity!.Value;
    private TransformComponent Xform(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid);
    private EntityCoordinates At(float x, float y) => new(Xform(Student).GridUid!.Value, x, y);
    private string? Id(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;

    private async Task AdvanceTime(double seconds)
    {
        await Pair.RunTicksSync((int)Math.Ceiling(seconds * SGameTiming.TickRate) + 1);
    }

    private EntityUid FindItem(string id, EntityUid? parent = null, EntityUid? exclude = null)
    {
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        var map = Xform(Student).MapID;
        while (query.MoveNext(out var uid, out var md, out var pos))
        {
            if (pos.MapID == map && md.EntityPrototype?.ID == id && uid != exclude &&
                (parent == null || pos.ParentUid == parent) && uid != Student && !SEntMan.IsQueuedForDeletion(uid))
                return uid;
        }
        throw new AssertionException($"Missing {id} under {parent} in training room");
    }

    private async Task SelectCategory(RMCOnboardingWindow menu, RMCOnboardingTrack track)
    {
        var category = track.Category();
        var tabs = menu.FindControl<BoxContainer>("Categories");
        var tab = (Button) tabs.GetChild((int) category);
        await Click(tab);
        await Client.WaitAssertion(() =>
        {
            Assert.That(tab.Pressed, Is.True);
            Assert.That(tabs.Children.OfType<Button>().Count(b => b.Pressed), Is.EqualTo(1));
            var rows = menu.FindControl<BoxContainer>("TrackList");
            Assert.That(rows.ChildCount, Is.EqualTo(RMCOnboardingTracks.Default.Length));
            for (var i = 0; i < rows.ChildCount; i++)
                Assert.That(rows.GetChild(i).VisibleInTree, Is.EqualTo(RMCOnboardingTracks.Default[i].Category() == category));
        });
    }

    private async Task<MapId> StartCourse(RMCOnboardingTrack track, bool voice = false)
    {
        await Click(((LobbyGui) Ui.ActiveScreen!).OnboardingButton);
        var menu = Ui.WindowRoot.Children.OfType<RMCOnboardingWindow>().Single();
        await SelectCategory(menu, track);
        var index = Array.IndexOf(RMCOnboardingTracks.Default, track);
        var course = menu.FindControl<BoxContainer>("TrackList").GetChild(index);
        await Client.WaitPost(() => menu.FindControl<CheckBox>("Voice").Pressed = voice);
        await Click(course.Children.OfType<Button>().Single());
        await Pair.RunTicksSync(16);
        var map = MapId.Nullspace;
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.Not.Null, "Failed to enter the lesson");
            map = Xform(Student).MapID;
            Assert.That(map, Is.Not.EqualTo(MapId.Nullspace));
            Assert.That(FindItem("CMUOnboardingInstructor").Valid, Is.True);
        });
        return map;
    }

    private bool _verifyEveryClip;

    private async Task<MapId> StartAssessedCourse(RMCOnboardingTrack track, bool offlineSpeech)
    {
        _verifyEveryClip = offlineSpeech;
        if (offlineSpeech)
            await UseOfflineSpeech();

        // Leave the voice toggle on even in a run without a provider. Neither case may stall.
        return await StartCourse(track, true);
    }

    private async Task CheckStep(string key, int index, int total, bool timed = false)
    {
        // Timed transitions use game time, including the bounded wait for a missing audio ACK.
        for (var i = 0; i < 96 && Probe.Current is { } current && current.Step < index; i++)
            await AdvanceTime(0.25);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Probe.Current?.Key, Is.EqualTo(key), $"Expected step {index}/{total}");
            Assert.That(Ui.WindowRoot.Children.OfType<CharacterWindow>().Any(), Is.False,
                "The automatic character introduction must not cover the training HUD.");
            var title = Loc.GetString($"rmc-onboarding-step-{key}-title");
            Assert.That(TaskPanel.FindControl<Label>("TitleLabel").Text, Is.EqualTo(title), key);
            Assert.That(TaskPanel.FindControl<ProgressBar>("Progress").Value, Is.EqualTo(index), key);
            Assert.That(TaskPanel.FindControl<ProgressBar>("Progress").MaxValue, Is.EqualTo(total), key);
            Assert.That(Probe.Current!.Timed, Is.EqualTo(timed), key);
            if (Probe.Current!.Target is { } target)
                Assert.That(CEntMan.TryGetEntity(target, out _), Is.True, $"Unresolved highlight for {key}");
        });
        if (_verifyEveryClip)
            await CheckNarration(key, index);
    }

    private async Task CheckCue<T>() where T : Control
    {
        await Client.WaitAssertion(() =>
        {
            var cue = Client.System<RMCOnboardingSystem>().ResolveCue();
            Assert.That(cue, Is.InstanceOf<T>(), $"HUD cue for {Probe.Current?.Key} / {Probe.Current?.Focus}");
            Assert.That(cue!.VisibleInTree, Is.True);
        });
    }

    private async Task Press(BoundKeyFunction function, EntityUid? target = null)
    {
        NetEntity entity = default;
        await Server.WaitPost(() => entity = SEntMan.GetNetEntity(target ?? Student));
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await Client.WaitPost(() =>
            {
                var user = Client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalSession!;
                var uid = CEntMan.GetEntity(entity);
                var id = Client.ResolveDependency<Robust.Client.Input.IInputManager>().NetworkBindMap.KeyFunctionID(function);
                var message = new ClientFullInputCmdMessage(CGameTiming.CurTick, CGameTiming.TickFraction, id)
                {
                    State = state,
                    Coordinates = CEntMan.GetComponent<TransformComponent>(uid).Coordinates,
                    Uid = uid,
                };
                Client.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(user, function, message);
            });
            await Pair.RunTicksSync(4);
        }
        await Pair.RunTicksSync(10);
    }

    private async Task<EntityUid> PickUp(string id)
    {
        EntityUid item = default;
        await Server.WaitAssertion(() =>
        {
            item = FindItem(id);
            Assert.That(Interact.InRangeUnobstructed(Student, item), Is.True, $"Cannot reach {id}");
            Interact.UserInteraction(Student, Xform(item).Coordinates, item);
            Assert.That(Hands.IsHolding(Student, item), Is.True, $"Pick up {id}");
        });
        await Pair.RunTicksSync(12);
        return item;
    }

    private async Task CheckComplete(RMCOnboardingTrack track, MapId room, int version = 2)
    {
        for (var i = 0; i < 80 && Probe.Current != null; i++)
            await AdvanceTime(0.25);
        await Pair.RunTicksSync(22);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.Null, "Student still attached");
            var user = ServerSession.UserId.UserId;
            var mark = new Robust.Shared.Utility.ResPath($"/ares/{user:N}/{track.Key()}-v{version}");
            var data = Server.ResolveDependency<Robust.Shared.ContentPack.IResourceManager>().UserData;
            Assert.That(data.Exists(mark), Is.True, "Completion must survive the session cache");
            Assert.That(Server.System<SharedMapSystem>().MapExists(room), Is.False, "Training map leaked");
        });
        await Client.WaitAssertion(() => Assert.That(Client.System<RMCOnboardingSystem>().ResolveCue(), Is.Null));
        Assert.That(Ui.ActiveScreen, Is.InstanceOf<LobbyGui>());
        await Click(((LobbyGui) Ui.ActiveScreen!).OnboardingButton);
        await Client.WaitAssertion(() =>
        {
            var menu = Ui.WindowRoot.Children.OfType<RMCOnboardingWindow>().Single();
            var index = Array.IndexOf(RMCOnboardingTracks.Default, track);
            var row = menu.FindControl<BoxContainer>("TrackList").GetChild(index);
            var replay = row.Children.OfType<Button>().Single();
            Assert.That(replay.VisibleInTree, Is.True);
            Assert.That(replay.Text, Is.EqualTo(Loc.GetString("rmc-onboarding-window-replay")));
            menu.Close();
        });
    }

    private async Task ClickVend(string dispenser, string item, bool expectClosed = false)
    {
        await Server.WaitAssertion(() =>
        {
            var vendor = FindItem(dispenser);
            Assert.That(Interact.InteractionActivate(Student, vendor), Is.True, dispenser);
            Assert.That(Server.System<SharedUserInterfaceSystem>().IsUiOpen(
                vendor, CMAutomatedVendorUI.Key, Student), Is.True, $"Access refused by {dispenser}");
        });
        await Pair.RunTicksSync(16);
        var window = Ui.WindowRoot.Children.OfType<CMAutomatedVendorWindow>().Single();
        CMAutomatedVendorButton? button = null;
        await Client.WaitAssertion(() =>
        {
            foreach (var section in window.Sections.Children.OfType<CMAutomatedVendorSection>())
            {
                var index = section.Section!.Entries.FindIndex(entry => entry.Id.ToString() == item);
                if (index < 0 || !section.VisibleInTree)
                    continue;

                button = ((CMAutomatedVendorEntry) section.Entries.GetChild(index)).Panel.Button;
                break;
            }
            Assert.That(button, Is.Not.Null, item);
            Assert.That(button!.VisibleInTree, Is.True, item);
            if (Probe.Current!.Element == item)
                Assert.That(Client.System<RMCOnboardingSystem>().ResolveCue(), Is.SameAs(button), $"Vendor cue {item}");
            Assert.That(button.Disabled, Is.False, item);
        });
        await Click(button!);
        await Client.WaitAssertion(() =>
        {
            if (expectClosed || Probe.Current?.Key is "finish-food" or "military-flare" or "military-magazine")
                Assert.That(window.IsOpen, Is.False, "A completed order should close its rack.");
            else if (window.IsOpen)
                window.Close();
        });
        await Pair.RunTicksSync(16);
    }

    private async Task<EntityUid> Vend(string dispenser, string item, EntityUid? previous = null)
    {
        await ClickVend(dispenser, item);
        EntityUid issued = default;
        await Server.WaitAssertion(() => issued = FindItem(item, exclude: previous));
        return issued;
    }

    private async Task ActivateHeldItem(EntityUid item)
    {
        var change = false;
        await Server.WaitPost(() => change = Hands.GetActiveItem(Student) != item);
        if (change)
            await Press(ContentKeyFunctions.SwapHands);
    }

    private void SelectHand(EntityUid item)
    {
        Assert.That(Hands.IsHolding(Student, item), Is.True, $"Expected {Id(item)} in either hand");
        if (Hands.GetActiveItem(Student) != item)
            Hands.SwapHands(Student, true);
        Assert.That(Hands.GetActiveItem(Student), Is.EqualTo(item), Id(item));
    }

    private void UseItem(EntityUid item)
    {
        SelectHand(item);
        Assert.That(Interact.UseInHandInteraction(Student, item), Is.True, "Use in hand failed");
    }

    private void UseOn(EntityUid item, EntityUid target)
    {
        SelectHand(item);
        Interact.InteractUsing(Student, item, target, Xform(target).Coordinates);
    }

    private async Task Walk(MoveButtons direction, float goal)
    {
        await Server.WaitPost(() => SEntMan.GetComponent<InputMoverComponent>(Student).HeldMoveButtons = direction);
        var reached = false;
        for (var step = 0; step < 60 && !reached; step++)
        {
            await Pair.RunTicksSync(3);
            await Server.WaitPost(() =>
            {
                var pos = Xform(Student).Coordinates.Position;
                reached = (direction & MoveButtons.AnyDirection) switch
                {
                    MoveButtons.Right => pos.X >= goal,
                    MoveButtons.Up => pos.Y >= goal,
                    MoveButtons.Left => pos.X <= goal,
                    MoveButtons.Down => pos.Y <= goal,
                    _ => false,
                };
            });
        }
        await Server.WaitAssertion(() =>
        {
            SEntMan.GetComponent<InputMoverComponent>(Student).HeldMoveButtons = MoveButtons.None;
            Assert.That(reached, Is.True, $"Walk {direction} to {goal}, stopped at {Xform(Student).Coordinates}");
        });
        await Pair.RunTicksSync(5);
    }
}
