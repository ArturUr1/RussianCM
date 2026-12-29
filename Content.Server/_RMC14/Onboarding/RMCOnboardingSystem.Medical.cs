// CMU14: RuCM A.R.E.S. training.
using System.Linq;
using Content.Server.CMU14.Medical.Anatomy.BodyParts;
using Content.Server.CMU14.Medical.Anatomy.Bones;
using Content.Server.CMU14.Medical.Injuries.Wounds;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Medical.CPR;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.CMU14.Medical.Anatomy.Bones;
using Content.Shared.CMU14.Medical.Injuries.Trauma;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Standing;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private BodyPartHealthSystem _bodyPartHealth = default!;
    [Dependency] private FractureSystem _fracture = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    [Dependency] private PullingSystem _pulling = default!;

    private sealed class Medicine
    {
        public EntityUid Patient;
        public EntityUid Arm;
        public EntityUid Dummy;
        public bool Examined;
        public bool Rechecked;
        public readonly HashSet<EntityUid> Injuries = new();
        public readonly HashSet<EntityUid> Treated = new();
        public bool Tramadol;
        public bool Tricordrazine;
        public int Compressions;
        public bool Retry;
        public TimeSpan NextBloodUpdate;
    }

    private void InitializeMedicine()
    {
        SubscribeLocalEvent<RMCTrainingAssetComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<RMCTrainingActorComponent, CMUFieldTreatmentEvent>(OnTreatment);
        SubscribeLocalEvent<RMCTrainingAssetComponent, CPRDummyAttemptFinishedEvent>(OnCpr);
    }

    private void EquipMedicalItem(EntityUid mob, string prototype, string slot)
    {
        if (_inventory.TryGetSlotEntity(mob, slot, out var occupied))
            Del(occupied.Value);

        var item = SpawnAtPosition(prototype, Transform(mob).Coordinates);
        if (!_inventory.TryEquip(mob, item, slot, silent: true, force: true))
            throw new InvalidOperationException($"Could not equip {prototype} in {slot}.");
    }

    private void PreparePatient(Lesson lesson)
    {
        // Use ordinary human bodies without the old mercenary ghost roles, random
        // weapons or faction assignments. Only the trainee needs the marine CPR action.
        EnsureComp<MarineComponent>(lesson.Mob);
        _skills.SetSkills(lesson.Mob, new Dictionary<EntProtoId<SkillDefinitionComponent>, int>
        {
            ["RMCSkillMedical"] = 1,
        });
        EquipMedicalItem(lesson.Mob, "AU14CamoUSCMFatigues", "jumpsuit");
        EquipMedicalItem(lesson.Mob, "AU14PouchIFAKFill", "pocket1");

        var patient = lesson.Medical.Patient = Place(lesson, "CMMobHuman", RMCTrainingPoint.Patient);
        _meta.SetEntityName(patient, Loc.GetString("rmc-onboarding-patient"));
        EquipMedicalItem(patient, "AU14CamoUSCMFatigues", "jumpsuit");
        var parts = _body.GetBodyChildren(patient).ToArray();
        var arm = parts.FirstOrDefault(part => part.Component.PartType == BodyPartType.Arm &&
                                               part.Component.Symmetry == BodyPartSymmetry.Left);
        var leg = parts.FirstOrDefault(part => part.Component.PartType == BodyPartType.Leg &&
                                               part.Component.Symmetry == BodyPartSymmetry.Right);
        if (!arm.Id.Valid || !leg.Id.Valid)
            throw new InvalidOperationException("Training patient is missing an arm or leg body part.");

        var bulletDamage = new DamageSpecifier();
        bulletDamage.DamageDict["Piercing"] = FixedPoint2.New(12);
        var bulletImpact = new DamageImpact(
            DamageImpactDelivery.Projectile,
            DamageImpactContact.Stab,
            DamageImpactPenetration.Low,
            DamageImpactEnergy.Low);
        if (!_bodyPartHealth.TryApplyPartDamage(
                patient,
                arm.Id,
                bulletDamage,
                mechanism: CMUTraumaMechanism.Generic,
                impact: bulletImpact) ||
            !_bodyPartHealth.TryApplyPartDamage(
                patient,
                leg.Id,
                bulletDamage,
                mechanism: CMUTraumaMechanism.Generic,
                impact: bulletImpact))
        {
            throw new InvalidOperationException("Could not apply the two onboarding bullet wounds.");
        }

        var fracture = EnsureComp<FractureComponent>(leg.Id);
        _fracture.SetSeverity((leg.Id, fracture), FractureSeverity.Simple);
        lesson.Medical.Arm = arm.Id;
        lesson.Medical.Injuries.Add(arm.Id);
        lesson.Medical.Injuries.Add(leg.Id);
        _standing.Down(patient, playSound: false, dropHeldItems: false, force: true);
    }

    private void EnterMedicalStep(Lesson lesson)
    {
        var medical = lesson.Medical;
        switch (lesson.Stage)
        {
            case Stage.Recovery:
                _standing.Stand(medical.Patient, force: true);
                break;
            case Stage.Cpr:
                QueueDel(medical.Patient);
                medical.Dummy = Place(lesson, "RMCCPRDummy", RMCTrainingPoint.Entry);
                _transform.AnchorEntity(medical.Dummy);
                _appearance.SetData(medical.Dummy, CPRDummyVisuals.Deployed, true);
                break;
        }
    }

    private void OnExamined(Entity<RMCTrainingAssetComponent> target, ref ExaminedEvent args)
    {
        if (!_sessions.TryGetValue(target.Comp.User, out var lesson) || args.Examiner != lesson.Mob ||
            target.Owner != lesson.Medical.Patient)
            return;

        if (lesson.Stage == Stage.ExaminePatient)
            lesson.Medical.Examined = true;
        // A single uninterrupted gauze application can treat both sites automatically.
        if (lesson.Stage == Stage.SecondBleed && lesson.Medical.Treated.Count == 2)
            lesson.Medical.Rechecked = true;
    }

    private void OnTreatment(Entity<RMCTrainingActorComponent> trainee, ref CMUFieldTreatmentEvent args)
    {
        if (_sessions.TryGetValue(trainee.Comp.User, out var lesson) && trainee.Owner == lesson.Mob &&
            lesson.Medical.Patient == args.Patient && lesson.Medical.Injuries.Contains(args.Part) &&
            MetaData(args.Treater).EntityPrototype?.ID == "AU14HemostaticGauze")
            lesson.Medical.Treated.Add(args.Part);
    }

    private void RegisterMedicine(Lesson lesson, EntityUid item)
    {
        switch (MetaData(item).EntityPrototype?.ID)
        {
            case "AU14PillCMUTramadol":
                lesson.Medical.Tramadol = true;
                break;
            case "CMPillTricordrazine":
                lesson.Medical.Tricordrazine = true;
                break;
        }
    }

    private void OnCpr(Entity<RMCTrainingAssetComponent> dummy, ref CPRDummyAttemptFinishedEvent args)
    {
        if (!_sessions.TryGetValue(dummy.Comp.User, out var lesson) || lesson.Stage != Stage.Cpr ||
            dummy.Owner != lesson.Medical.Dummy || args.Performer != lesson.Mob)
            return;

        var medical = lesson.Medical;
        medical.Compressions = args.Success ? medical.Compressions + 1 : 0;
        medical.Retry = !args.Success;
    }

    private bool CheckMedicine(Lesson lesson)
    {
        var medical = lesson.Medical;
        if (lesson.Stage == Stage.Cpr)
            return medical.Compressions >= 3;
        if (TerminatingOrDeleted(medical.Patient))
            return false;

        // Leave the wounds themselves intact while beginners read and navigate the UI.
        if (medical.Treated.Count < 2 && _timing.CurTime >= medical.NextBloodUpdate)
        {
            _blood.TryRegulateBloodLevel(medical.Patient, FixedPoint2.New(20));
            medical.NextBloodUpdate = _timing.CurTime + TimeSpan.FromSeconds(1);
        }

        return lesson.Stage switch
        {
            Stage.MovePatient => _transform.InRange(medical.Patient, lesson.Points[RMCTrainingPoint.Entry], 1.2f),
            Stage.ExaminePatient => medical.Examined,
            Stage.FirstBleed => medical.Treated.Count >= 1,
            Stage.SecondBleed => medical.Rechecked,
            Stage.Tramadol => medical.Tramadol,
            Stage.Tricordrazine => medical.Tricordrazine,
            _ => false,
        };
    }

    private Guidance MedicalGuidance(Lesson lesson)
    {
        var medical = lesson.Medical;
        return lesson.Stage switch
        {
            Stage.MovePatient when _pulling.GetPulling(lesson.Mob) == medical.Patient
                => new(lesson.Points[RMCTrainingPoint.Entry], "rmc-onboarding-bring-back"),
            Stage.Cpr => new(medical.Dummy, medical.Retry
                ? "rmc-onboarding-cpr-retry"
                : $"rmc-onboarding-cpr-{medical.Compressions}"),
            Stage.SecondBleed when medical.Treated.Count == 2 => new(medical.Patient, "rmc-onboarding-recheck"),
            Stage.FirstBleed => new(medical.Patient, "rmc-onboarding-injured-limbs"),
            Stage.SecondBleed => new(medical.Patient, medical.Treated.Contains(medical.Arm)
                ? "rmc-onboarding-treat-leg"
                : "rmc-onboarding-treat-arm"),
            Stage.MedicalFinish => default,
            _ => new(medical.Patient),
        };
    }
}
