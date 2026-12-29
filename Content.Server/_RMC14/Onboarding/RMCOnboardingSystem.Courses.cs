// CMU14: RuCM A.R.E.S. training.
using Content.Shared._RMC14.Onboarding;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    // Keep progress keys stable across text-only edits. Bump Course.Version for a changed assessment.
    private sealed record Course(int Version, Step[] Steps);
    private sealed record Step(Stage Kind, string Key, bool Briefing = false);

    private enum Stage : byte
    {
        ApproachFood, TakeFood, SwitchHands, FirstBite, FinishFood, Speak, Looc,
        Uniform, Equipment, Magazine, Drone, Sling, DropSling, PickUpGrenade, ThrowGrenade, MilitaryFinish,
        MovePatient, ExaminePatient, FirstBleed, SecondBleed, Tramadol, Tricordrazine,
        Recovery, Aftercare, Cpr, MedicalFinish,
    }

    private static readonly Dictionary<RMCOnboardingTrack, Course> Courses = new()
    {
        [RMCOnboardingTrack.FullNewbie] = new(1,
        [
            new(Stage.ApproachFood, "approach-food"),
            new(Stage.TakeFood, "take-food"),
            new(Stage.SwitchHands, "switch-hands"),
            new(Stage.FirstBite, "first-bite"),
            new(Stage.FinishFood, "finish-food"),
            new(Stage.Speak, "say-nearby"),
            new(Stage.Looc, "say-looc"),
        ]),
        [RMCOnboardingTrack.MilitaryEquipment] = new(1,
        [
            new(Stage.Uniform, "military-uniform"),
            new(Stage.Equipment, "military-vendors"),
            new(Stage.Magazine, "military-magazine"),
            new(Stage.Drone, "military-drone"),
            new(Stage.Sling, "military-sling"),
            new(Stage.DropSling, "military-drop-sling"),
            new(Stage.PickUpGrenade, "military-grenade-pickup"),
            new(Stage.ThrowGrenade, "military-grenade-throw"),
            new(Stage.MilitaryFinish, "military-finish", true),
        ]),
        [RMCOnboardingTrack.Medical] = new(1,
        [
            new(Stage.MovePatient, "medical-move-patient"),
            new(Stage.ExaminePatient, "medical-examine"),
            new(Stage.FirstBleed, "medical-first-bleed"),
            new(Stage.SecondBleed, "medical-second-bleed"),
            new(Stage.Tramadol, "medical-tramadol"),
            new(Stage.Tricordrazine, "medical-tricordrazine"),
            new(Stage.Recovery, "medical-recovery", true),
            new(Stage.Aftercare, "medical-aftercare", true),
            new(Stage.Cpr, "medical-cpr"),
            new(Stage.MedicalFinish, "medical-first-aid-finish", true),
        ]),
    };
}
