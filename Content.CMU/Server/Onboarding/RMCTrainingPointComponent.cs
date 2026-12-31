// CMU14: RuCM A.R.E.S. training.
namespace Content.Server._RMC14.Onboarding;

/// <summary>Map-local anchors.</summary>
public enum RMCTrainingPoint : byte
{
    Entry,
    Dispenser,
    Gear,
    Weapons,
    Target,
    Chamber,
    Practice,
    Supplies,
}

[RegisterComponent]
public sealed partial class RMCTrainingPointComponent : Component
{
    [DataField(required: true)]
    public RMCTrainingPoint Kind;
}
