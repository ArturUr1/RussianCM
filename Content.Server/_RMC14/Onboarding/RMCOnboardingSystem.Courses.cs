// CMU14: RuCM A.R.E.S. training.
using Content.Shared._RMC14.Onboarding;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    // Keep progress keys stable across text-only edits. Bump Course.Version for a changed assessment.
    private sealed record Course(int Version, Step[] Steps);
    private sealed record Step(Stage Kind, string Key, float DisplaySeconds = 0);

    private enum Stage : byte
    {
        Welcome, Move, SwitchHands, Satchel, Speak, Intents,
        HelpMode, Help, Shove, Grab, Punch, BasicsFinish,
        Cryo, TakeFood, FinishFood, Equipment, LightFlare, DropFlare,
        Weapons, Magazine, Wield, Drone, MilitaryFinish,
        MedicalWelcome, Brute, Examine, Bicaridine, Burn, Kelotane,
        Pain, Tramadol, Overdose, Bleed, Gauze, Shrapnel,
        MedicalFinish,
    }

    private static readonly Dictionary<RMCOnboardingTrack, Course> Courses = new()
    {
        [RMCOnboardingTrack.FullNewbie] = new(2,
        [
            new(Stage.Welcome, "welcome", 4f),
            new(Stage.Move, "move"),
            new(Stage.SwitchHands, "switch-hands"),
            new(Stage.Satchel, "satchel"),
            new(Stage.Speak, "say-nearby"),
            new(Stage.Intents, "intents", 4.5f),
            new(Stage.HelpMode, "help-mode"),
            new(Stage.Help, "help"),
            new(Stage.Shove, "shove"),
            new(Stage.Grab, "grab"),
            new(Stage.Punch, "punch"),
            new(Stage.BasicsFinish, "basic-finish", 5f),
        ]),
        [RMCOnboardingTrack.MilitaryEquipment] = new(2,
        [
            new(Stage.Cryo, "military-cryo"),
            new(Stage.TakeFood, "take-food"),
            new(Stage.FinishFood, "finish-food"),
            new(Stage.Equipment, "military-vendors"),
            new(Stage.LightFlare, "military-flare"),
            new(Stage.DropFlare, "military-throw-flare"),
            new(Stage.Weapons, "military-weapons"),
            new(Stage.Magazine, "military-magazine"),
            new(Stage.Wield, "military-wield"),
            new(Stage.Drone, "military-drone"),
            new(Stage.MilitaryFinish, "military-finish", 7.5f),
        ]),
        [RMCOnboardingTrack.Medical] = new(2,
        [
            new(Stage.MedicalWelcome, "medical-welcome", 4f),
            new(Stage.Brute, "medical-brute", 4f),
            new(Stage.Examine, "medical-examine"),
            new(Stage.Bicaridine, "medical-bicaridine"),
            new(Stage.Burn, "medical-burn", 4f),
            new(Stage.Kelotane, "medical-kelotane"),
            new(Stage.Pain, "medical-pain", 4f),
            new(Stage.Tramadol, "medical-tramadol"),
            new(Stage.Overdose, "medical-overdose", 4f),
            new(Stage.Bleed, "medical-bleed", 4f),
            new(Stage.Gauze, "medical-gauze"),
            new(Stage.Shrapnel, "medical-shrapnel"),
            new(Stage.MedicalFinish, "medical-finish", 5f),
        ]),
    };
}
