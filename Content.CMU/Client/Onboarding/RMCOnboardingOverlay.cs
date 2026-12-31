// CMU14: RuCM A.R.E.S. training.
using System.Numerics;
using Content.Client.CMU14.ZLevels.Core;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Enums;

namespace Content.Client._RMC14.Onboarding;

/// <summary>Shown only to the trainee, only while the current target is in their PVS.</summary>
public sealed class RMCOnboardingOverlay(IEntityManager entities) : Overlay
{
    public NetEntity Target;
    public bool Hostile;
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!entities.TryGetEntity(Target, out var uid)
            || !entities.TryGetComponent<TransformComponent>(uid, out var transform)
            || entities.System<SharedContainerSystem>().IsEntityInContainer(uid.Value))
            return;

        var position = entities.System<SharedTransformSystem>().GetWorldPosition(transform);
        if (transform.MapID != args.MapId)
        {
            // Use the same camera rotation and depth as other world labels. Only the
            // assigned target in the firing lane may be marked through the opening.
            if (!Hostile || !entities.System<CMUClientZLevelsSystem>()
                    .TryGetSpeechBubbleZOffset(uid.Value, out var offset, transform))
                return;

            position -= offset;
        }

        var handle = args.WorldHandle;
        var amber = Hostile ? new Color(1f, 0.27f, 0.22f) : new Color(1f, 0.79f, 0.23f);
        handle.DrawCircle(position, 0.68f, Color.Black.WithAlpha(0.65f), false);
        handle.DrawCircle(position, 0.65f, amber, false);
        handle.DrawCircle(position, 0.62f, amber.WithAlpha(0.6f), false);
        var tip = position + new Vector2(0, 0.79f);
        for (var i = 0; i < 4; i++)
        {
            var line = tip + new Vector2(0, i * 0.035f);
            handle.DrawLine(line, line + new Vector2(-0.2f, 0.2f), amber);
            handle.DrawLine(line, line + new Vector2(0.2f, 0.2f), amber);
        }
    }
}
