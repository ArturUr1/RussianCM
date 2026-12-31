namespace Content.Shared.CMU14.Chemistry;

/// <summary>Raised on the recipient after the hypospray successfully transfers its solution.</summary>
[ByRefEvent]
public readonly record struct CMUHyposprayInjectedEvent(EntityUid User, EntityUid Hypospray);
