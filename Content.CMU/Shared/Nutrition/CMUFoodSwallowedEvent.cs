using Robust.Shared.GameObjects;

namespace Content.Shared.Nutrition;

/// <summary>Raised on the food or pill after a successful transfer to the recipient.</summary>
[ByRefEvent]
public readonly record struct CMUFoodSwallowedEvent(EntityUid User, EntityUid Target);
