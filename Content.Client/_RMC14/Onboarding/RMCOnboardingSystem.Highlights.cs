// CMU14: RuCM A.R.E.S. training.
using System.Linq;
using System.Numerics;
using Content.Client.CMU14.Construction;
using Content.Client.CMU14.Fob;
using Content.Client.Construction.UI;
using Content.Shared.Construction.Prototypes;
using Content.Client._RMC14.Vendors;
using Content.Client._RMC14.Xenonids.Evolution;
using Content.Client.Weapons.Ranged.Components;
using Content.Client.CMU14.Medical.Presentation.HUD;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.Client.Verbs.UI;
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
    private Control? _placedWindow;
    private bool _revealTarget;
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
        _placedWindow = null;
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

        // An open picker must not cover the instructor in the overlay HUD.
        if (_ui.WindowRoot.Children.LastOrDefault(c =>
                c is CMAutomatedVendorWindow or XenoEvolutionWindow or GmodConstructionMenu or ConstructionMenu or CMUFobControlWindow) is { } picker)
            FitPicker(picker);
        else
            _placedWindow = null;

        var next = ResolveCue();
        if (next != _highlighted)
        {
            _highlighted = next;
            _revealTarget = next is CMAutomatedVendorButton or AlertControl or ContainerButton;
        }

        // A new row or status icon may still be waiting for its first layout pass.
        if (_revealTarget && next is { PixelHeight: > 0 })
        {
            RevealRow(next);
            _revealTarget = false;
        }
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
                if (cue.Element is { } verb)
                {
                    var text = Loc.GetString(verb);
                    if (Find<VerbMenuElement>(_ui.RootControl, row => row.Verb?.Text == text) is { } option)
                        return option;
                }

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
            case Focus.Ammunition:
            case Focus.FireMode:
                if (cue.Target is { } gun && TryGetEntity(gun, out var rifle))
                {
                    if (TryComp(rifle, out AmmoCounterComponent? ammo) && ammo.Control is { VisibleInTree: true } counter)
                        return counter;
                    return Find<SlotControl>(hud, slot => slot.Entity == rifle);
                }
                return null;
            case Focus.Construction:
                if (cue.Element == "CMUFobControl")
                    return Find<CMUFobControlWindow>(_ui.WindowRoot)?.Activate;

                if (_ui.WindowRoot.Children.LastOrDefault(c => c is GmodConstructionMenu or ConstructionMenu) is { } menu)
                {
                    if (cue.Element != null && ProtoMan.TryIndex<ConstructionPrototype>(cue.Element, out var recipe) &&
                        Find<ContainerButton>(menu, row => row.Name == recipe.Name) is { } card)
                    {
                        if (card.Pressed && Find<Button>(menu, control => control.Name == "BuildButton") is { } build)
                            return build;
                        return card;
                    }

                    return Find<LineEdit>(menu, search => search.Name == "SearchBar");
                }

                return Find<Control>(hud, control => control.Name == "CraftingButton") ?? _task.Objective;
            case Focus.Evolution:
                if (Find<XenoEvolutionWindow>(_ui.WindowRoot) is { } picker)
                    return Find<ScrollContainer>(picker);
                return Find<ActionButton>(hud, button => button.Action is { } action &&
                    MetaData(action.Owner).EntityPrototype?.ID == "ActionXenoEvolve");
            case Focus.Buckled:
                return Alert("Buckled");
            case Focus.Radio:
            case Focus.Chat:
                var chat = _ui.GetUIController<ChatUIController>().Chats.FirstOrDefault(c => c.Main && c.VisibleInTree);
                if (chat == null)
                    return null;
                if (cue.Element == "radioGovforAlpha")
                    return chat.ChatInput.Input;
                var channel = cue.Focus == Focus.Radio ? ChatSelectChannel.Radio : ChatSelectChannel.Local;
                return chat.SelectedChannel == channel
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
                    return entry.VisibleInTree ? entry.Panel.Button : window.Search;
            }
        }

        return null;
    }

    // Normal racks open centered with a 700-unit minimum height. Adjust a training rack only
    // on first layout so that the close button and instruction stay visible. Respect later drags.
    private void FitPicker(Control window)
    {
        if (window == _placedWindow || window.Width <= 0 || window.Height <= 0 ||
            _task is not { Width: > 0 } task || _ui.WindowRoot.Height <= 0)
            return;

        var maxHeight = MathF.Max(280, _ui.WindowRoot.Height - 16);
        // Show all training choices together when space permits. Frame only the visible scroll area.
        if (window is XenoEvolutionWindow evolution && evolution.EvolutionsContainer.Height > 0)
        {
            var preferred = MathF.Min(maxHeight, evolution.EvolutionsContainer.Height + 108);
            if (preferred > window.Height && window.SetHeight != preferred)
            {
                window.SetHeight = preferred;
                return;
            }
        }

        if (window.Height > maxHeight && window.SetHeight != maxHeight)
        {
            window.MinHeight = MathF.Min(window.MinHeight, maxHeight);
            window.SetHeight = maxHeight;
            // Layout may recenter the window after a resize. Position the final rectangle.
            return;
        }

        _placedWindow = window;
        var pos = window.Position;
        pos.Y = Math.Clamp(pos.Y, 8, MathF.Max(8, _ui.WindowRoot.Height - window.Height - 8));
        var left = task.GlobalPosition.X - _ui.WindowRoot.GlobalPosition.X;
        if (left >= window.Width && pos.X + window.Width > left)
            pos.X = MathF.Max(0, left - window.Width - 8);
        else if (left + task.Width + window.Width <= _ui.WindowRoot.Width && pos.X < left + task.Width)
            pos.X = MathF.Min(_ui.WindowRoot.Width - window.Width, left + task.Width + 8);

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

        var inBriefing = target == _task?.Objective || target == _task?.ReadyControl;
        if (!inBriefing && _task?.GlobalPixelRect.Intersects(target.GlobalPixelRect) == true)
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
        DrawFrame(args.DrawingHandle, rect, target.UIScale, pulse, showArrow: !inBriefing);
    }

    private static void DrawFrame(DrawingHandleScreen handle, UIBox2 bounds, float scale, float pulse, bool showArrow)
    {
        var gap = MathF.Ceiling(2 * scale);
        var rect = new UIBox2(bounds.TopLeft - new Vector2(gap), bounds.BottomRight + new Vector2(gap));
        var amber = new Color(1f, 0.77f + 0.13f * pulse, 0.24f);
        handle.DrawRect(rect, amber.WithAlpha(0.04f + 0.06f * pulse));
        var shade = Color.Black.WithAlpha(0.9f);
        handle.DrawRect(new UIBox2(rect.TopLeft - Vector2.One, rect.BottomRight + Vector2.One), shade, false);
        handle.DrawRect(rect, amber, false);
        handle.DrawRect(new UIBox2(rect.TopLeft + Vector2.One, rect.BottomRight - Vector2.One), amber, false);

        // Inside the briefing a chevron would obscure the preceding line of text.
        if (!showArrow)
            return;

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
