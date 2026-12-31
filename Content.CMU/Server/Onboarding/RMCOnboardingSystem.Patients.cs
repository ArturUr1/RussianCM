using System.Linq;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared._RMC14.Medical.Surgery.Steps.Parts;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Content.Shared.CMU14.Medical.Anatomy.Bones;
using Content.Shared.CMU14.Medical.Anatomy.Organs;
using Content.Shared.CMU14.Medical.Anatomy.Organs.Events;
using Content.Shared.CMU14.Medical.Injuries.Wounds;
using Content.Shared.Damage;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private SharedHitLocationSystem _hitLocation = default!;
    [Dependency] private SharedFractureSystem _fractures = default!;
    [Dependency] private RMCReagentSystem _reagents = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;

    private static readonly int[] WardRows = [0, 1, -1, 2, -2, 3, 0];
    private static readonly ProtoId<ReagentPrototype>[] Premedication =
        ["CMBicaridine", "CMKelotane", "CMUTramadol", "CMUOxycodone"];

    private void Admit(Lesson lesson, int index, float severity)
    {
        var row = WardRows[index];
        var entry = Transform(lesson.Points[RMCTrainingPoint.Target]).Coordinates;
        var start = (int) MathF.Round(entry.X - Deck(lesson, 0, 0).X);
        var mob = StudentDummy(lesson, start, row, "rmc-onboarding-patient");
        // Keep the ready marker free. Stop the upper lane before the chief's office.
        var destination = index switch
        {
            0 => 1,
            5 => 4,
            6 => 3,
            _ => _random.Next(0, 3),
        };
        var patient = new Patient(mob, start, destination, row, _timing.CurTime);
        lesson.Triage.Patients.Add(patient);
        Dress(lesson, mob, "AU14CamoUSCMFatigues", "jumpsuit");
        Dress(lesson, mob, "AU14CamoM10Helmet", "head");
        Dress(lesson, mob, "AU14CamoArmorM3Smooth", "outerClothing");
        patient.Uniform.AddRange(_inventory.GetHandOrInventoryEntities((mob, null, null)));

        // Whole-body damage and local wounds must agree. Route each hit through the real hit-location pipeline.
        var limbs = _body.GetBodyChildren(mob).Where(p => HasComp<BodyPartHealthComponent>(p.Id)).ToArray();
        var hits = _random.Next(1, 7);
        var brute = _random.Next(1, 101) * 0.01f;
        for (var i = 0; i < hits; i++)
        {
            var (part, bodyPart) = limbs[_random.Next(limbs.Length)];
            var amount = _random.Next((int)(40 * severity), (int)(50 * severity) + 1);
            var perHit = amount / (float) hits;
            var injury = new DamageSpecifier();
            injury.DamageDict["Slash"] = (int) MathF.Round(perHit * brute);
            injury.DamageDict["Heat"] = (int) MathF.Round(perHit * (1 - brute));
            _hitLocation.SetForcedHit(mob, bodyPart.PartType);
            _damage.TryChangeDamage(mob, injury, ignoreResistances: true, impact: DamageImpact.MeleeSlash);
            if (bodyPart.PartType is BodyPartType.Arm or BodyPartType.Leg && amount > 60 && _random.Prob(severity * 0.07f))
                _fractures.SetSeverity((part, EnsureComp<FractureComponent>(part)), FractureSeverity.Simple);
            if (amount > 90 && _random.Prob(severity * 0.03f))
                EnsureComp<CMUEscharComponent>(part);
        }

        var type = _random.Next(100);
        if (type >= 90)
        {
            var toxins = new DamageSpecifier();
            toxins.DamageDict["Poison"] = _random.Next(1, (int)(10 * severity) + 1);
            _damage.TryChangeDamage(mob, toxins, true);
        }
        else if (type >= 75)
        {
            var organs = _body.GetBodyOrgans(mob).Where(p => HasComp<OrganHealthComponent>(p.Id)).ToArray();
            if (organs.Length > 0)
            {
                var organ = organs[_random.Next(organs.Length)].Id;
                var injury = new DamageSpecifier();
                injury.DamageDict["Blunt"] = _random.Next(1, (int)(3.75f * severity) + 1);
                var ev = new OrganDamagedEvent(mob, organ, injury, OrganDamageSource.Direct);
                RaiseLocalEvent(organ, ref ev, broadcast: true);
            }
        }

        if (_random.Prob(0.4f) &&
            _solution.TryGetSolution(mob, BloodstreamComponent.DefaultBloodSolutionName, out var blood, out _))
        {
            var drug = _reagents.Index(Premedication[_random.Next(Premedication.Length)]);
            var limit = drug.Overdose?.Int() ?? 10;
            if (limit > 5)
                _solution.TryAddReagent(blood.Value, drug.ID, _random.Next(5, limit));
        }
    }

    private string? OutstandingCare(EntityUid mob, out TargetBodyZone? zone)
    {
        zone = null;
        if (_mobState.IsDead(mob))
            return "rmc-onboarding-ward-revive";

        foreach (var (part, bodyPart) in _body.GetBodyChildren(mob))
        {
            zone = SharedHitLocationSystem.ToTargetBodyZone(bodyPart.PartType, bodyPart.Symmetry);
            if (_wounds.HasActiveSurfaceBleeding(part))
                return "rmc-onboarding-ward-blood";
            if (HasComp<InternalBleedingComponent>(part) || HasComp<CMUSurgicalInternalBleedingComponent>(part))
                return "rmc-onboarding-ward-internal";
            if (HasComp<CMUEscharComponent>(part))
                return "rmc-onboarding-ward-burn";
            if (_fractures.GetEffectiveSeverity(part) != FractureSeverity.None)
                return "rmc-onboarding-ward-bone";
            if (HasComp<CMIncisionOpenComponent>(part))
                return "rmc-onboarding-ward-close";
        }

        zone = null;
        if (HasMajorOrganDamage(mob) || InBlood(mob, out var blood) && CriticalOverdose(blood))
            return "rmc-onboarding-ward-evac";

        // Completion uses the original exercise's 70 health on its 100-point scale.
        return _mobState.IsAlive(mob) && _damage.GetTotalDamage(mob) <= 30 ? null : "rmc-onboarding-ward-treat";
    }

    private bool HasMajorOrganDamage(EntityUid patient)
    {
        foreach (var (organ, _) in _body.GetBodyOrgans(patient))
        {
            if (TryComp(organ, out OrganHealthComponent? health) && health.Stage >= OrganDamageStage.Failing)
                return true;
        }
        return false;
    }

    private bool InBlood(EntityUid mob, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Solution? blood) =>
        _solution.TryGetSolution(mob, BloodstreamComponent.DefaultBloodSolutionName, out _, out blood);

    private bool CriticalOverdose(Solution blood)
    {
        foreach (var reagent in blood.Contents)
        {
            if (_reagents.Index(reagent.Reagent.Prototype).CriticalOverdose is { } limit &&
                blood.GetTotalPrototypeQuantity(reagent.Reagent.Prototype) >= limit)
                return true;
        }
        return false;
    }

    private string? EvacuationRefusal(EntityUid mob)
    {
        var major = HasMajorOrganDamage(mob);
        var hasBlood = InBlood(mob, out var blood);
        // RuCM has no peridaxon. Use the field kit's stabilizer as a training transport requirement.
        if (major && !_mobState.IsDead(mob) && (!hasBlood || blood!.GetTotalPrototypeQuantity("CMInaprovaline") <= 0))
            return "rmc-onboarding-ward-stabilize";
        return major || hasBlood && CriticalOverdose(blood!) ? null : "rmc-onboarding-ward-refuse";
    }
}
