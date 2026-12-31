using Content.Shared.Construction.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Maths; // CMU14

namespace Content.Shared._RMC14.Construction;

[ByRefEvent]
public record struct RMCConstructionAttemptEvent(
    EntityCoordinates Location,
    ConstructionPrototype Prototype,
    string? Popup = null,
    EntityUid? User = null,
    bool Cancelled = false,
    // CMU14: placement exercises can reject a misplaced, client-side plan and let its author retry.
    Direction? Facing = null,
    bool ClearGhost = false
);
