using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Onboarding;

/// <summary>Use the ordinary evolution picker without reserving a live caste or entering the round hive.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUTrainingLarvaComponent : Component;

[ByRefEvent]
public readonly record struct CMUTrainingEvolutionEvent(EntProtoId Choice);
