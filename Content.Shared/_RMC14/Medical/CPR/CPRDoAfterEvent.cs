using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Medical.CPR;

[Serializable, NetSerializable]
public sealed partial class CPRDoAfterEvent : SimpleDoAfterEvent;

// CMU14: the dummy decides whether the interval was correct, including too-fast attempts.
[ByRefEvent]
public readonly record struct CPRDummyAttemptFinishedEvent(EntityUid Performer, bool Success);
