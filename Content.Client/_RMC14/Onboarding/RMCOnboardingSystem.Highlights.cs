// CMU14: RuCM A.R.E.S. training.
using System.Linq;
using System.Numerics;
using Content.Client._RMC14.Vendors;
using Content.Client.CMU14.Medical.Presentation.HUD;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.Client.Voting.UI;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Chat;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Client._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IGameTiming _time = default!;

    private RMCOnboardingTaskEvent? _cue;
    private Control? _highlighted;
    private Control? _voteMenu;
    private CMAutomatedVendorWindow? _placedVendor;
    private bool _revealTarget;
    private UIBox2i? _avoidedBounds;
    private TimeSpan _nextLookup;

    private void SetCue(RMCOnboardingTaskEvent task)
    {
        _cue = task;
        _nextLookup = TimeSpan.Zero;
    }

    private void ClearCue()
    {
        _cue = null;
        _highlighted = null;
        _placedVendor = null;
        BindVoteMenu(null);
    }

    // Fold each vote once on the game screen. The student can still expand it and vote.
    private void BindVoteMenu(Control? menu)
    {
        if (menu == _voteMenu)
            return;

        if (_voteMenu != null)
            _voteMenu.OnChildAdded -= OnVoteAdded;

        _voteMenu = menu;
        if (menu == null)
            return;

        foreach (var child in menu.Children)
            OnVoteAdded(child);

        menu.OnChildAdded += OnVoteAdded;
    }

    private static void OnVoteAdded(Control child)
    {
        if (child is VotePopup vote)
            vote.MinimizeForTraining();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_cue == null || _time.RealTime < _nextLookup)
            return;

        // Re-resolve on HUD rebuild, hand change, inventory expansion or opening a vendor.
        // Position and clipping are sampled separately on every draw, including during drags.
        _nextLookup = _time.RealTime + TimeSpan.FromMilliseconds(125);
        BindVoteMenu(_ui.ActiveScreen switch
        {
            DefaultGameScreen game => game.VoteMenu,
            SeparatedChatGameScreen separated => separated.VoteMenu,
            _ => null,
        });

        var next = ResolveCue();
        if (next != _highlighted)
        {
            _highlighted = next;
            _avoidedBounds = null;
            _revealTarget = next is CMAutomatedVendorButton or AlertControl;
        }

        // A new row or status icon may still be waiting for its first layout pass.
        if (_revealTarget && next is { PixelHeight: > 0 })
        {
            RevealRow(next);
            _revealTarget = false;
        }

        // The status rail can scroll for several frames. Keep the target visible while
        // it settles without fighting manual drags when its bounds have not changed.
        if (next is (AlertControl or BodyZoneTargetWidget or SlotControl or ActionButton) &&
            next.PixelHeight > 0 && _task is { PixelHeight: > 0 } task &&
            next.GlobalPixelRect != _avoidedBounds && task.GlobalPixelRect.Intersects(next.GlobalPixelRect))
        {
            _avoidedBounds = next.GlobalPixelRect;
            MoveTaskAside(task, next);
        }
    }

    private void MoveTaskAside(RMCOnboardingTaskWindow task, Control target)
    {
        const float gap = 10;
        var area = _ui.WindowRoot.Size;
        var topLeft = target.GlobalPosition - _ui.WindowRoot.GlobalPosition;
        var bottom = topLeft.Y + target.Height;
        var pos = task.Position;
        if (topLeft.Y >= task.Height + gap)
            pos.Y = 0;
        else if (bottom + gap + task.Height <= area.Y)
            pos.Y = area.Y - task.Height;
        else
            pos.X = topLeft.X > area.X / 2 ? 0 : MathF.Max(0, area.X - task.Width);

        LayoutContainer.SetPosition(task, pos);
    }

    private static T? Find<T>(Control? root, Func<T, bool>? match = null) where T : Control
    {
        if (root == null || !root.Visible || root.Disposed)
            return null;
        if (root is T hit && (match == null || match(hit)))
            return hit;

        foreach (var child in root.Children)
        {
            if (Find(child, match) is { } found)
                return found;
        }
        return null;
    }

    internal Control? ResolveCue()
    {
        if (_cue is not { } cue || _task == null || _players.LocalEntity is not { } user)
            return null;

        var hud = _ui.ActiveScreen;
        switch (cue.Focus)
        {
            case Focus.Objective:
                return _task.Objective;
            case Focus.ActiveHand:
            case Focus.OtherHand:
                var active = _hands.GetActiveHand(user);
                return Find<HandButton>(hud, hand => (hand.SlotName == active) == (cue.Focus == Focus.ActiveHand));
            case Focus.Item:
                if (cue.Target is { } item && TryGetEntity(item, out var uid))
                    return Find<SlotControl>(hud, slot => slot.Entity == uid);
                return null;
            case Focus.Inventory:
                return Find<SlotButton>(hud, slot => slot.SlotName == cue.Element)
                       ?? Find<SlotButton>(hud, slot => slot.Name == "InventoryButton");
            case Focus.Chat:
                var chat = _ui.GetUIController<ChatUIController>().Chats.FirstOrDefault(c => c.Main && c.VisibleInTree);
                if (chat == null)
                    return null;
                return chat.SelectedChannel == ChatSelectChannel.Local
                    ? chat.ChatInput.Input
                    : chat.ChatInput.ChannelSelector;
            case Focus.Ready:
                return _task.ReadyControl;
            case Focus.Alert:
                return cue.Element == null ? null : Alert(cue.Element);
            case Focus.Action:
                if (cue.Element == "ActionXenoPheromones" &&
                    Find<RadialMenuButton>(_ui.RootControl, button => button.ToolTip == "recovery") is { } recovery)
                    return recovery;
                return Find<ActionButton>(hud, button => button.Action is { } action &&
                    MetaData(action.Owner).EntityPrototype?.ID == cue.Element);
            case Focus.Combat:
                if (TryComp(user, out CombatModeComponent? combat) && combat.CombatToggleActionEntity is { } toggle)
                    return Find<ActionButton>(hud, button => button.Action?.Owner == toggle);
                return null;
            case Focus.Vendor:
                return FindProduct(cue.Element) ?? (cue.Element == "CMMarineProteinBar" ? Alert("Peckish") : null);
            case Focus.BodyZone:
                return Find<BodyZoneTargetWidget>(hud);
            case Focus.Health:
                return Alert("HumanHealth");
            case Focus.Pull:
                return Alert("Pulling");
            case Focus.Shrapnel:
                return Alert("CMUEmbeddedShrapnel");
            default:
                return null;
        }
    }

    private AlertControl? Alert(string id) =>
        Find<AlertControl>(_ui.ActiveScreen, alert => alert.Alert.ID == id);

    private Control? FindProduct(string? id)
    {
        foreach (var window in _ui.WindowRoot.Children.OfType<CMAutomatedVendorWindow>())
        {
            foreach (var section in window.Sections.Children.OfType<CMAutomatedVendorSection>())
            {
                if (section.Section == null)
                    continue;

                var index = section.Section.Entries.FindIndex(e => e.Id.ToString() == id);
                if (index < 0 || index >= section.Entries.ChildCount)
                    continue;

                if (section.Entries.GetChild(index) is CMAutomatedVendorEntry entry)
                {
                    FitVendor(window);
                    return entry.VisibleInTree ? entry.Panel.Button : window.Search;
                }
            }
        }

        return null;
    }

    // Normal racks open centered with a 700-unit minimum height. Adjust a training rack only
    // on first layout so that the close button and instruction stay visible. Respect later drags.
    private void FitVendor(CMAutomatedVendorWindow window)
    {
        if (window == _placedVendor || window.Width <= 0 || window.Height <= 0 ||
            _task is not { Width: > 0 } task || _ui.WindowRoot.Height <= 0)
            return;

        var maxHeight = MathF.Max(280, _ui.WindowRoot.Height - 16);
        if (window.Height > maxHeight && window.SetHeight != maxHeight)
        {
            window.MinHeight = MathF.Min(window.MinHeight, maxHeight);
            window.SetHeight = maxHeight;
            // Layout may recenter the window after a resize. Position the final rectangle.
            return;
        }

        _placedVendor = window;
        var pos = window.Position;
        pos.Y = Math.Clamp(pos.Y, 8, MathF.Max(8, _ui.WindowRoot.Height - window.Height - 8));
        if (task.Position.X >= window.Width && pos.X + window.Width > task.Position.X)
            pos.X = MathF.Max(0, task.Position.X - window.Width - 8);
        else if (task.Position.X + task.Width + window.Width <= _ui.WindowRoot.Width && pos.X < task.Position.X + task.Width)
            pos.X = MathF.Min(_ui.WindowRoot.Width - window.Width, task.Position.X + task.Width + 8);

        if (pos != window.Position)
            LayoutContainer.SetPosition(window, pos);
    }

    private static void RevealRow(Control target)
    {
        for (var parent = target.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is not ScrollContainer scroll || !scroll.VScrollEnabled)
                continue;

            var offset = target.GlobalPosition.Y - scroll.GlobalPosition.Y;
            var bottom = offset + target.Height - scroll.Height;
            if (offset < 0 || bottom > 0)
                scroll.VScrollTarget = scroll.VScroll + (offset < 0 ? offset : bottom);
            break;
        }
    }

    // A post-draw decoration is entirely click-through. It owns no input, focus or modulate state.
    private void DrawHint(PostDrawUIRootEventArgs args)
    {
        if (_highlighted is not { VisibleInTree: true, Disposed: false } target || target.Root != args.Root ||
            target.PixelWidth <= 0 || target.PixelHeight <= 0)
            return;

        if (_task is { } task && target != task.Objective && target != task.ReadyControl &&
            task.GlobalPixelRect.Intersects(target.GlobalPixelRect))
            return;

        var rect = target is BodyZoneTargetWidget doll
            ? doll.ZonePixelBounds(_cue?.Zone ?? TargetBodyZone.Chest).Translated(target.GlobalPixelPosition)
            : UIBox2.FromDimensions(target.GlobalPixelPosition, target.PixelSize);
        for (var parent = target.Parent; parent != null; parent = parent.Parent)
        {
            if (parent.RectClipContent && !parent.GlobalPixelRect.Contains((Vector2i) rect.Center))
                return;
        }

        var phase = (float) _time.RealTime.TotalSeconds * 4f;
        var pulse = (MathF.Sin(phase) + 1) * 0.5f;
        DrawFrame(args.DrawingHandle, rect, target.UIScale, pulse);
    }

    private static void DrawFrame(DrawingHandleScreen handle, UIBox2 bounds, float scale, float pulse)
    {
        var gap = MathF.Ceiling(2 * scale);
        var rect = new UIBox2(bounds.TopLeft - new Vector2(gap), bounds.BottomRight + new Vector2(gap));
        var amber = new Color(1f, 0.77f + 0.13f * pulse, 0.24f);
        handle.DrawRect(rect, amber.WithAlpha(0.04f + 0.06f * pulse));
        var shade = Color.Black.WithAlpha(0.9f);
        handle.DrawRect(new UIBox2(rect.TopLeft - Vector2.One, rect.BottomRight + Vector2.One), shade, false);
        handle.DrawRect(rect, amber, false);
        handle.DrawRect(new UIBox2(rect.TopLeft + Vector2.One, rect.BottomRight - Vector2.One), amber, false);

        // Put the chevron inside the screen even for slots along the top or bottom edge.
        var sign = rect.Top > 26 * scale ? -1 : 1;
        var y = sign < 0 ? rect.Top : rect.Bottom;
        var tip = new Vector2(rect.Center.X, y + sign * (4 + 3 * pulse) * scale);
        for (var i = 0; i < 5; i++)
        {
            var point = tip + new Vector2(0, sign * i);
            var color = i is 0 or 4 ? shade : amber;
            handle.DrawLine(point, point + new Vector2(-7, sign * 6) * scale, color);
            handle.DrawLine(point, point + new Vector2(7, sign * 6) * scale, color);
        }
    }
}
