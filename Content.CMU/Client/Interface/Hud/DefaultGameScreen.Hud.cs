using System.Numerics;
using Content.Shared.CMU14.CCVar;
using Robust.Shared.Configuration;
using Content.Client.CMU14.Interface.Hud;
using Robust.Shared.Maths;

namespace Content.Client.UserInterface.Screens;

public sealed partial class DefaultGameScreen
{
    private CmuHudScreenCoordinator _cmuHud = default!;
    private Vector2? _cmuPendingChatSize;
    private bool _cmuChatSized;
    private bool _cmuApplyingLayout;
    private bool _trainingLayout;
    private Vector2? _preTrainingSize;

    // Apply this only to the overlay. The separated layout has its own viewport.
    internal void SetTrainingLayout(bool active)
    {
        if (_trainingLayout == active)
            return;

        _trainingLayout = active;
        // Rich text must wrap to the reserved margins instead of requesting the entire viewport.
        SetGrowHorizontal(Chat, active ? GrowDirection.Constrain : GrowDirection.Begin);
        if (!active && _preTrainingSize is { } size)
        {
            _cmuPendingChatSize = size;
            _preTrainingSize = null;
        }

        CMUUpdateHudLayout();
    }

    private void CMUInitializeHud()
    {
        _cmuHud = new CmuHudScreenCoordinator(this, Actions, Inventory, Hotbar, Alerts, Ghost, TopBar)
        {
            StatusOnLeft = string.Equals(IoCManager.Resolve<IConfigurationManager>().GetCVar(AU14CCVars.SeparatedHudStatusSide), "left", StringComparison.OrdinalIgnoreCase),
        };
        IoCManager.Resolve<IConfigurationManager>().OnValueChanged(AU14CCVars.SeparatedHudStatusSide, side =>
        {
            _cmuHud.StatusOnLeft = string.Equals(side, "left", StringComparison.OrdinalIgnoreCase);
            _cmuHud.Apply();
        });
        Chat.EnableHudWorkspace();
        // RuMC edit start
        var layout = UserInterfaceManager.GetUIController<CmuHudLayoutController>();
        Chat.PlacedResize = (rect, commit) => layout.TryResizeByDrag(Chat, rect.TopLeft, rect.Size, commit);
        // RuMC edit end
        SetGrowHorizontal(Chat, GrowDirection.Begin);
        SetGrowVertical(Chat, GrowDirection.End);
        OnResized += CMUUpdateHudLayout;
    }

    private void CMUSetChatSize(Vector2 size)
    {
        _cmuPendingChatSize = size;
        CMUUpdateHudLayout();
    }

    private void CMUUpdateHudLayout()
    {
        if (_cmuApplyingLayout || _cmuHud == null || Width <= 0 || Height <= 0)
            return;
        _cmuApplyingLayout = true;
        try
        {
            var requested = _cmuPendingChatSize ?? (_cmuChatSized
                ? new Vector2(Chat.GetValue<float>(MarginBottomProperty), Chat.GetValue<float>(MarginLeftProperty))
                : new Vector2(Height * 0.52f, -Math.Clamp(Width * 0.29f, 320, 420) - 10));
            _cmuPendingChatSize = null;
            var maxWidth = MathF.Max(1, Width - 100);
            var minWidth = MathF.Min(320, maxWidth);
            maxWidth = MathF.Max(minWidth, MathF.Min(maxWidth, Width * 0.55f));
            var width = float.IsFinite(requested.Y) && requested.Y < -10 ? -requested.Y - 10 : 360;
            width = Math.Clamp(width, minWidth, maxWidth);
            // Keep the lower part of the game view open beneath the floating chat.
            var maxBottom = MathF.Max(11, Height - 288);
            var minHeight = MathF.Min(220, maxBottom - 10);
            Chat.MinSize = new Vector2(minWidth, minHeight);
            var bottom = float.IsFinite(requested.X) && requested.X > 0 ? requested.X : Height * 0.52f;
            bottom = Math.Clamp(bottom, 10 + minHeight, maxBottom);
            if (_trainingLayout)
            {
                // Leave the player in view and enough height for messages below the briefing.
                _preTrainingSize ??= new Vector2(bottom, -width - 10);
                width = MathF.Min(width, MathF.Max(minWidth, MathF.Min(420, Width * 0.36f)));
                bottom = MathF.Max(bottom, MathF.Min(510, maxBottom));
            }

            SetMarginTop(Chat, 10);
            SetMarginLeft(Chat, -width - 10);
            SetMarginRight(Chat, -10);
            SetMarginBottom(Chat, bottom);
            _cmuChatSized = true;
            _cmuHud.OverlayChatBounds = new UIBox2(Width - width - 10, 10, Width - 10, bottom);
            _cmuHud.Apply();
        }
        finally
        {
            _cmuApplyingLayout = false;
        }
    }
}
