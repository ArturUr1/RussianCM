// CMU14: RuCM A.R.E.S. training.
using Content.Shared._RMC14.Onboarding;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    // Keep progress keys stable across text-only edits. Bump Course.Version for a changed assessment.
    private sealed record Course(int Version, Step[] Steps)
    {
        // Optional orders after graduation have no extra segment on the progress bar.
        public int StepCount => Steps[^1].Kind == Stage.SupplyPractice ? Steps.Length - 1 : Steps.Length;
    }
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
        SupplyDesk, SupplyFirst, SupplySecond, SupplyPair, SupplySuccess, SupplyPractice,
        WardPrep, WardActive, WardRestock, WardMass,
        DroneWelcome, DroneMove, DroneHealth, DronePlasma, DroneDamage, PlantWeeds, DroneHeal, Recovery,
        RecoverHealth, DroneKill, DroneRevive, Tackle, Capture, Parasite, Infect, Host, NestSite, PullHost, Haul,
        ReleaseHost, NestWall, Nest, DroneFinish,
        PredWelcome, PredHunt, Rush, RushInfo, RoarInfo, Roar, Decloak, SmashInfo, Smash, SmashHit,
        FrenzyInfo, Frenzy, FrenzyToggle, FrenzyArea, PredCombat, PredKills, PredFinish,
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
        [RMCOnboardingTrack.Requisitions] = new(1,
        [
            new(Stage.SupplyDesk, "req-desk"),
            new(Stage.SupplyFirst, "req-first"),
            new(Stage.SupplySecond, "req-second"),
            new(Stage.SupplyPair, "req-pair"),
            new(Stage.SupplySuccess, "req-success", 12f),
            new(Stage.SupplyPractice, "req-practice"),
        ]),
        [RMCOnboardingTrack.Corpsman] = new(1,
        [
            new(Stage.WardPrep, "ward-prep"),
            new(Stage.WardActive, "ward-active"),
            new(Stage.WardRestock, "ward-restock"),
            new(Stage.WardMass, "ward-mass"),
        ]),
        [RMCOnboardingTrack.Drone] = new(1,
        [
            new(Stage.DroneWelcome, "drone-welcome", 10f),
            new(Stage.DroneMove, "drone-move", 5f),
            new(Stage.DroneHealth, "drone-health", 10f),
            new(Stage.DronePlasma, "drone-plasma", 15f),
            new(Stage.DroneDamage, "drone-damage", 10f),
            new(Stage.PlantWeeds, "drone-weeds"),
            new(Stage.DroneHeal, "drone-heal"),
            new(Stage.Recovery, "drone-recovery"),
            new(Stage.RecoverHealth, "drone-recover"),
            new(Stage.DroneKill, "drone-kill"),
            new(Stage.DroneRevive, "drone-revive", 10f),
            new(Stage.Tackle, "drone-tackle"),
            new(Stage.Capture, "drone-capture", 10f),
            new(Stage.Parasite, "drone-parasite"),
            new(Stage.Infect, "drone-infect"),
            new(Stage.Host, "drone-host", 10f),
            new(Stage.NestSite, "drone-site", 5f),
            new(Stage.PullHost, "drone-pull"),
            new(Stage.Haul, "drone-haul"),
            new(Stage.ReleaseHost, "drone-release", 15f),
            new(Stage.NestWall, "drone-wall", 10f),
            new(Stage.Nest, "drone-nest"),
            new(Stage.DroneFinish, "drone-finish", 10f),
        ]),
        [RMCOnboardingTrack.Predalien] = new(1,
        [
            new(Stage.PredWelcome, "pred-welcome", 12f),
            new(Stage.PredHunt, "pred-hunt", 10.5f),
            new(Stage.Rush, "pred-rush"),
            new(Stage.RushInfo, "pred-rush-info", 5f),
            new(Stage.RoarInfo, "pred-roar-info", 8f),
            new(Stage.Roar, "pred-roar"),
            new(Stage.Decloak, "pred-decloak", 2.5f),
            new(Stage.SmashInfo, "pred-smash-info", 5f),
            new(Stage.Smash, "pred-smash"),
            new(Stage.SmashHit, "pred-hit", 2f),
            new(Stage.FrenzyInfo, "pred-frenzy-info", 6f),
            new(Stage.Frenzy, "pred-frenzy"),
            new(Stage.FrenzyToggle, "pred-toggle"),
            new(Stage.FrenzyArea, "pred-area"),
            new(Stage.PredCombat, "pred-combat", 6f),
            new(Stage.PredKills, "pred-kills"),
            new(Stage.PredFinish, "pred-finish", 7f),
        ]),
    };
}
