// CMU14: RuCM A.R.E.S. training.
using System.Linq;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.CMU14.Chemistry;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Content.Shared.CMU14.Medical.Injuries.Pain;
using Content.Shared.CMU14.Medical.Injuries.Shrapnel;
using Content.Shared.CMU14.Medical.Injuries.Trauma;
using Content.Shared.CMU14.Medical.Injuries.Wounds;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private SharedBodyPartHealthSystem _partHealth = default!;
    [Dependency] private SharedCMUWoundsSystem _wounds = default!;
    [Dependency] private SharedCMUShrapnelSystem _shrapnel = default!;
    [Dependency] private SharedPainShockSystem _pain = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    private sealed class Medicine
    {
        public EntityUid Chest;
        public EntityUid Item;
        public bool Examined;
        public bool Injected;
        public bool Bleeding;
        public bool Extracted;
        public TimeSpan NextBloodUpdate;
    }

    private void InitializeMedicine()
    {
        SubscribeLocalEvent<RMCTrainingActorComponent, CMUHyposprayInjectedEvent>(OnInjected);
        SubscribeLocalEvent<RMCTrainingAssetComponent, CMUShrapnelChangedEvent>(OnShrapnel);
    }

    private void PrepareMedicine(Lesson lesson)
    {
        var chest = _body.GetBodyChildren(lesson.Mob).FirstOrDefault(p => p.Component.PartType == BodyPartType.Torso);
        if (!chest.Id.Valid || !_shrapnel.IsLayerEnabled())
            throw new InvalidOperationException("Self-treatment requires a human torso and CMU wound simulation.");

        lesson.Medical.Chest = chest.Id;
        Mark(lesson, chest.Id);
        Place(lesson, "CMTable", RMCTrainingPoint.Supplies);
    }

    private void ExamineSelf(Lesson lesson)
    {
        var text = _examine.GetExamineText(lesson.Mob, lesson.Mob);
        _examine.SendExamineTooltip(lesson.Mob, lesson.Mob, text, getVerbs: false, centerAtCursor: false);
        lesson.Medical.Examined = true;
    }

    private void Injury(Lesson lesson, string type, int amount, DamageImpact impact)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict[type] = FixedPoint2.New(amount);
        var chest = lesson.Medical.Chest;
        if (!_partHealth.TryApplyPartDamage(lesson.Mob, chest, damage,
                mechanism: CMUTraumaMechanism.Generic, impact: impact, ignoreResistance: true))
            throw new InvalidOperationException($"Could not apply training injury: {type}.");

        // The earlier demonstrations should not start the haemorrhage exercise.
        if (lesson.Stage != Stage.Bleed)
            _wounds.StopSurfaceBleedingOnPart(chest);
    }

    private void EnterMedicalStep(Lesson lesson)
    {
        var medical = lesson.Medical;
        if (medical.Item.Valid && !TerminatingOrDeleted(medical.Item))
            QueueDel(medical.Item);
        medical.Item = default;
        medical.Injected = false;

        switch (lesson.Stage)
        {
            case Stage.Brute:
                Injury(lesson, "Blunt", 10, new DamageImpact(DamageImpactDelivery.Contact,
                    DamageImpactContact.Crush, DamageImpactPenetration.None, DamageImpactEnergy.Low));
                break;
            case Stage.Bicaridine:
                medical.Item = Place(lesson, "CMUOnboardingBicaridine", RMCTrainingPoint.Supplies);
                break;
            case Stage.Burn:
                Injury(lesson, "Heat", 10, new DamageImpact(DamageImpactDelivery.Contact,
                    DamageImpactContact.Burn, DamageImpactPenetration.None, DamageImpactEnergy.Low));
                break;
            case Stage.Kelotane:
                medical.Item = Place(lesson, "CMUOnboardingKelotane", RMCTrainingPoint.Supplies);
                break;
            case Stage.Pain:
                _pain.AddPainPulse(lesson.Mob, FixedPoint2.New(30));
                break;
            case Stage.Tramadol:
                medical.Item = Place(lesson, "CMUOnboardingTramadol", RMCTrainingPoint.Supplies);
                break;
            case Stage.Bleed:
                // Isolate the cut so automatic and targeted gauze both address the same site.
                _wounds.ClearAllWounds(medical.Chest);
                Injury(lesson, "Slash", 15, DamageImpact.MeleeSlash);
                medical.Bleeding = _wounds.HasActiveSurfaceBleeding(medical.Chest);
                break;
            case Stage.Gauze:
                medical.Item = Place(lesson, "AU14HemostaticGauze", RMCTrainingPoint.Supplies);
                break;
            case Stage.Shrapnel:
                _shrapnel.AddShrapnel(medical.Chest, 1, 10);
                medical.Item = Place(lesson, "RMCM5Bayonet", RMCTrainingPoint.Supplies);
                break;
        }
    }

    private void OnInjected(Entity<RMCTrainingActorComponent> trainee, ref CMUHyposprayInjectedEvent args)
    {
        if (_sessions.TryGetValue(trainee.Comp.User, out var lesson) &&
            lesson.Stage is Stage.Bicaridine or Stage.Kelotane or Stage.Tramadol &&
            trainee.Owner == lesson.Mob && args.User == lesson.Mob && args.Hypospray == lesson.Medical.Item)
            lesson.Medical.Injected = true;
    }

    private void OnShrapnel(Entity<RMCTrainingAssetComponent> part, ref CMUShrapnelChangedEvent args)
    {
        if (args.Removed && _sessions.TryGetValue(part.Comp.User, out var lesson) &&
            lesson.Stage == Stage.Shrapnel && args.Body == lesson.Mob && part.Owner == lesson.Medical.Chest &&
            _hands.IsHolding(lesson.Mob, lesson.Medical.Item))
            lesson.Medical.Extracted = true;
    }

    private void UpdateMedicine(Lesson lesson)
    {
        // Allow time to read. Preserve the wound itself and its normal clotting rules.
        if (lesson.Stage is Stage.Bleed or Stage.Gauze && _timing.CurTime >= lesson.Medical.NextBloodUpdate)
        {
            _blood.TryRegulateBloodLevel(lesson.Mob, FixedPoint2.New(20));
            lesson.Medical.NextBloodUpdate = _timing.CurTime + TimeSpan.FromSeconds(1);
        }
    }

    private bool CheckMedicine(Lesson lesson)
    {
        var medical = lesson.Medical;
        return lesson.Stage switch
        {
            Stage.Examine => medical.Examined,
            Stage.Bicaridine or Stage.Kelotane or Stage.Tramadol => medical.Injected,
            Stage.Gauze => medical.Bleeding && !_wounds.HasActiveSurfaceBleeding(medical.Chest),
            Stage.Shrapnel => medical.Extracted && _shrapnel.GetTotalShrapnel(lesson.Mob).Fragments == 0,
            _ => false,
        };
    }

    private Guidance MedicalGuidance(Lesson lesson)
    {
        var medical = lesson.Medical;
        if (_combat.IsInCombatMode(lesson.Mob) && !lesson.Finished)
            return new(Detail: "rmc-onboarding-disable-combat", Focus: Focus.Combat);

        return lesson.Stage switch
        {
            Stage.MedicalWelcome or Stage.Overdose => new(Focus: Focus.Objective),
            Stage.Brute or Stage.Burn or Stage.Pain => new(Focus: Focus.Health),
            Stage.Examine => new(lesson.Mob, Focus: Focus.ActiveHand),
            Stage.Bleed => new(Focus: Focus.BodyZone, Zone: TargetBodyZone.Chest),
            Stage.Gauze when _hands.GetActiveItem(lesson.Mob) == medical.Item
                => new(lesson.Mob, "rmc-onboarding-treat-chest", Focus.BodyZone, Zone: TargetBodyZone.Chest),
            Stage.Shrapnel when !_hands.IsHolding(lesson.Mob, medical.Item)
                => new(medical.Item, Focus: Focus.Shrapnel),
            Stage.Bicaridine or Stage.Kelotane or Stage.Tramadol or Stage.Gauze or Stage.Shrapnel
                => new(medical.Item, Focus: Focus.Item),
            _ => default,
        };
    }
}
