// CMU14: RuCM A.R.E.S. training.
namespace Content.Server._RMC14.Onboarding;

/// <summary>Map-local anchors. Medical lessons reuse Entry for the evacuation zone and CPR dummy.</summary>
public enum RMCTrainingPoint : byte
{
    Entry,
    Dispenser,
    Gear,
    Weapons,
    Target,
    LeftTarget,
    RightTarget,
    Patient,
}

[RegisterComponent]
public sealed partial class RMCTrainingPointComponent : Component
{
    [DataField(required: true)]
    public RMCTrainingPoint Kind;
}
