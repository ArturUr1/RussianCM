using Content.Shared.FixedPoint;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RuMC14.Chemistry;

[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(RuMCGradualRepairSystem))]
public sealed partial class RuMCGradualRepairComponent : Component
{
    /// <summary>
    /// Repair left to apply, per damage group.
    /// </summary>
    [DataField]
    public FixedPoint2 Remaining;

    /// <summary>
    /// Repairs structural damage instead of brute and burn.
    /// </summary>
    [DataField]
    public bool Structural;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextRepair;
}
