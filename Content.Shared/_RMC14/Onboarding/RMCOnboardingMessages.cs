// CMU14: RuCM A.R.E.S. training.
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Onboarding;

[Serializable, NetSerializable]
public enum RMCOnboardingTrack : byte
{
    FullNewbie,
    MilitaryEquipment,
    Medical = 4,
    Requisitions,
    Corpsman,
    Drone,
    Predalien,
    Deployment,
    Tactics,
    Engineering,
    HiveLife,
    CombatCastes,
    ZLevels,
}

public enum RMCOnboardingCategory : byte
{
    Basic,
    Specialists,
    Xenos,
}

public static class RMCOnboardingTracks
{
    public static readonly RMCOnboardingTrack[] Default =
    [
        RMCOnboardingTrack.FullNewbie,
        RMCOnboardingTrack.MilitaryEquipment,
        RMCOnboardingTrack.Medical,
        RMCOnboardingTrack.Deployment,
        RMCOnboardingTrack.Tactics,
        RMCOnboardingTrack.ZLevels,
        RMCOnboardingTrack.Engineering,
        RMCOnboardingTrack.Requisitions,
        RMCOnboardingTrack.Corpsman,
        RMCOnboardingTrack.HiveLife,
        RMCOnboardingTrack.Drone,
        RMCOnboardingTrack.CombatCastes,
        RMCOnboardingTrack.Predalien,
    ];

    public static RMCOnboardingCategory Category(this RMCOnboardingTrack track) => track switch
    {
        RMCOnboardingTrack.FullNewbie or RMCOnboardingTrack.MilitaryEquipment or RMCOnboardingTrack.Medical
            or RMCOnboardingTrack.Deployment or RMCOnboardingTrack.Tactics or RMCOnboardingTrack.ZLevels => RMCOnboardingCategory.Basic,
        RMCOnboardingTrack.Engineering or RMCOnboardingTrack.Requisitions or RMCOnboardingTrack.Corpsman
            => RMCOnboardingCategory.Specialists,
        RMCOnboardingTrack.HiveLife or RMCOnboardingTrack.Drone or RMCOnboardingTrack.CombatCastes
            or RMCOnboardingTrack.Predalien => RMCOnboardingCategory.Xenos,
        _ => throw new ArgumentOutOfRangeException(nameof(track)),
    };

    public static string Key(this RMCOnboardingTrack track) => track switch
    {
        RMCOnboardingTrack.FullNewbie => "full-newbie",
        RMCOnboardingTrack.MilitaryEquipment => "military-equipment",
        RMCOnboardingTrack.Medical => "medical",
        RMCOnboardingTrack.Requisitions => "requisitions",
        RMCOnboardingTrack.Corpsman => "corpsman",
        RMCOnboardingTrack.Drone => "drone",
        RMCOnboardingTrack.Predalien => "predalien",
        RMCOnboardingTrack.Deployment => "deployment",
        RMCOnboardingTrack.Tactics => "tactics",
        RMCOnboardingTrack.ZLevels => "z-levels",
        RMCOnboardingTrack.Engineering => "engineering",
        RMCOnboardingTrack.HiveLife => "hive-life",
        RMCOnboardingTrack.CombatCastes => "combat-castes",
        _ => throw new ArgumentOutOfRangeException(nameof(track)),
    };

    public static string LocName(this RMCOnboardingTrack track) => $"rmc-onboarding-track-{track.Key()}";
}

[Serializable, NetSerializable]
public readonly record struct RMCOnboardingTrackStatus(RMCOnboardingTrack Track, bool Completed, int StepCount);

[Serializable, NetSerializable]
public sealed class RMCOnboardingOfferEvent(RMCOnboardingTrackStatus[] tracks, bool ready) : EntityEventArgs
{
    public RMCOnboardingTrackStatus[] Tracks { get; } = tracks;
    public bool Ready { get; } = ready;
}

/// <summary>Sent once on login, after the server has checked overall playtime.</summary>
[Serializable, NetSerializable]
public sealed class RMCOnboardingInvitationEvent : EntityEventArgs;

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
    Ready,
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
    BodyZone,
    Health,
    Pull,
    Shrapnel,
    Action,
    Alert,
    Ready,
    Radio,
    Evolution,
    Construction,
    FireMode,
    Ammunition,
    Buckled,
}

/// <summary>One private instruction. The token invalidates controls from an old step or room.</summary>
[Serializable, NetSerializable]
public sealed class RMCOnboardingTaskEvent(
    uint token, string key, int step, int stepCount, bool voice, NetEntity? target,
    RMCOnboardingFocus focus, string? element, string? detail, bool timed,
    string? status = null, bool practice = false, bool ready = false,
    TargetBodyZone? zone = null) : EntityEventArgs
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
    public string? Status { get; } = status;
    public bool Practice { get; } = practice;
    public bool Ready { get; } = ready;
    public TargetBodyZone? Zone { get; } = zone;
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
