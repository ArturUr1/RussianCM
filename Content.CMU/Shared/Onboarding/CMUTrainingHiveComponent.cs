using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Onboarding;

/// <summary>A private weed and pheromone network. Never offer it as a playable faction.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUTrainingHiveComponent : Component;
