// CMU14: RuCM A.R.E.S. training.
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Onboarding;

[Serializable, NetSerializable]
public enum RMCOnboardingTrack : byte
{
    FullNewbie,
    MilitaryEquipment,
    Medical = 4,
}

public static class RMCOnboardingTracks
{
    public static readonly RMCOnboardingTrack[] Default =
    [
        RMCOnboardingTrack.FullNewbie,
        RMCOnboardingTrack.MilitaryEquipment,
        RMCOnboardingTrack.Medical,
    ];

    public static string Key(this RMCOnboardingTrack track) => track switch
    {
        RMCOnboardingTrack.FullNewbie => "full-newbie",
        RMCOnboardingTrack.MilitaryEquipment => "military-equipment",
        RMCOnboardingTrack.Medical => "medical",
        _ => throw new ArgumentOutOfRangeException(nameof(track)),
    };

    public static string LocName(this RMCOnboardingTrack track) => $"rmc-onboarding-track-{track.Key()}";
}

[Serializable, NetSerializable]
public readonly record struct RMCOnboardingTrackStatus(RMCOnboardingTrack Track, bool Completed);

[Serializable, NetSerializable]
public sealed class RMCOnboardingOfferEvent(RMCOnboardingTrackStatus[] tracks, bool ready) : EntityEventArgs
{
    public RMCOnboardingTrackStatus[] Tracks { get; } = tracks;
    public bool Ready { get; } = ready;
}

[Serializable, NetSerializable]
public sealed class RMCOnboardingRequestMenuEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class RMCOnboardingSelectTrackEvent(RMCOnboardingTrack track, bool voice) : EntityEventArgs
{
    public RMCOnboardingTrack Track { get; } = track;
    public bool Voice { get; } = voice;
}

[Serializable, NetSerializable]
public enum RMCOnboardingAction : byte
{
    Exit,
    Restart,
    Repeat,
    ToggleVoice = 4,
}

[Serializable, NetSerializable]
public sealed class RMCOnboardingActionEvent(uint token, RMCOnboardingAction action) : EntityEventArgs
{
    public uint Token { get; } = token;
    public RMCOnboardingAction Action { get; } = action;
}

/// <summary>The client resolves this cue against the student's live HUD, never screen coordinates.</summary>
[Serializable, NetSerializable]
public enum RMCOnboardingFocus : byte
{
    None,
    Objective,
    OtherHand,
    ActiveHand,
    Item,
    Inventory,
    Chat,
    Combat,
    Vendor,
    Chest,
    Health,
    Pull,
    Shrapnel,
}

/// <summary>One private instruction. The token invalidates controls from an old step or room.</summary>
[Serializable, NetSerializable]
public sealed class RMCOnboardingTaskEvent(
    uint token, string key, int step, int stepCount, bool voice, NetEntity? target,
    RMCOnboardingFocus focus, string? element, string? detail, bool timed) : EntityEventArgs
{
    public uint Token { get; } = token;
    public string Key { get; } = key;
    public int Step { get; } = step;
    public int StepCount { get; } = stepCount;
    public bool Voice { get; } = voice;
    public NetEntity? Target { get; } = target;
    public RMCOnboardingFocus Focus { get; } = focus;
    public string? Element { get; } = element;
    public bool Timed { get; } = timed;
    public string? Detail { get; } = detail;
}

[Serializable, NetSerializable]
public sealed class RMCOnboardingClosedEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class RMCOnboardingNarrationEvent(uint token, uint playbackId, byte[] data) : EntityEventArgs
{
    public uint Token { get; } = token;
    public uint PlaybackId { get; } = playbackId;
    public byte[] Data { get; } = data;
}
