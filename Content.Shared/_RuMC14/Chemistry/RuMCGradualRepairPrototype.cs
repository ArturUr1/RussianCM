using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._RuMC14.Chemistry;

/// <summary>
/// Settings for contact repair by the Repairing property.
/// </summary>
[Prototype("rucmGradualRepair")]
public sealed partial class RuMCGradualRepairPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Repair queued by one unit of reagent, per property level.
    /// </summary>
    [DataField(required: true)]
    public float RepairPerUnit;

    /// <summary>
    /// Damage repaired every interval, per damage group.
    /// </summary>
    [DataField(required: true)]
    public FixedPoint2 RepairPerInterval;

    [DataField(required: true)]
    public TimeSpan Interval;

    /// <summary>
    /// Longest repair that can be queued on one target.
    /// </summary>
    [DataField(required: true)]
    public TimeSpan MaxDuration;

    public FixedPoint2 MaxRemaining => RepairPerInterval * (float) (MaxDuration / Interval);
}
