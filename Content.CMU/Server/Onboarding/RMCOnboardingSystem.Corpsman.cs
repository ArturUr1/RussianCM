using System.Linq;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Medical.MedevacStretcher;
using Content.Shared._RMC14.Medical.Unrevivable;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private RMCUnrevivableSystem _revival = default!;

    private static readonly EntProtoId<SkillPresetComponent> CorpsmanSkills = "AU14SkillPresetPlatoonHospitalCorpsman";

    private sealed class Ward
    {
        public readonly RMCWardSchedule Schedule = new();
        public readonly List<Patient> Patients = new();
        public EntityUid Chief;
        public EntityUid Gate;
        public EntityUid Stretcher;
        public EntityUid Supplies;
        public EntityUid Equipment;
        public EntityUid Entrance;
        public EntityUid Focus;
        public string? Assessment;
        public TargetBodyZone? Zone;
        public string? Status;
        public TimeSpan? Arrival;
        public TimeSpan? WalkIn;
        public TimeSpan NextCheck;
        public TimeSpan NextWarning;
        public TimeSpan NextCall;
        public int Treated;
        public int Evacuated;
        public int Lost;
        public bool Ready;
    }

    private sealed class Patient(EntityUid mob, int x, int y, TimeSpan now)
    {
        public readonly EntityUid Mob = mob;
        public readonly int Destination = x;
        public readonly int Row = y;
        public readonly TimeSpan Start = now + TimeSpan.FromSeconds(3);
        public readonly TimeSpan Timeout = now + TimeSpan.FromSeconds(13);
        public EntityUid Orderly;
        public int Column = 4;
        public bool Delivered;
        public TimeSpan? EvacuationAt;
        public bool Arriving => !Delivered && EvacuationAt == null;
        public readonly List<EntityUid> Uniform = new();
    }

    private void PrepareWard(Lesson lesson)
    {
        if (!CorpsmanSkills.TryGet(out var preset, _prototypes, _componentFactory))
            throw new InvalidOperationException("No hospital corpsman preset.");
        _skills.SetSkills(lesson.Mob, new Dictionary<EntProtoId<SkillDefinitionComponent>, int>(preset.Skills));
        _transform.SetCoordinates(lesson.Mob, Deck(lesson, -3, 0));
        Dress(lesson, lesson.Mob, "AU14CamoUSCMFatigues", "jumpsuit");
        Dress(lesson, lesson.Mob, "CMBootsBlack", "shoes");
        Dress(lesson, lesson.Mob, "CMHandsBlackMarine", "gloves");

        var ward = lesson.Triage;
        ward.Chief = StudentDummy(lesson, 1, 3, "rmc-onboarding-chief");
        Dress(lesson, ward.Chief, "CMJumpsuitMarineMedic", "jumpsuit");
        ward.Entrance = lesson.Points[RMCTrainingPoint.Entry];
        ward.Stretcher = Place(lesson, "CMUOnboardingStretcher", 3, -3);
        for (var y = -4; y <= 4; y++)
        {
            if (y != 0)
                Place(lesson, "RMCWallSPPGreyHull", -2, y);
        }

        Place(lesson, "CMOperatingTable", 0, -3);
        Place(lesson, "CMTable", 1, -3);
        Place(lesson, "RMCSurgicalTray", 1, -3);
        Place(lesson, "CMTable", 0, 3);
        Place(lesson, "CMHealthAnalyzer", 0, 3);
        Place(lesson, "CMTable", 2, 3);
        Place(lesson, "CMDefibrillatorInfinite", 2, 3);
    }

    private bool InWard(Lesson lesson)
    {
        var coords = Transform(lesson.Mob).Coordinates;
        return coords.EntityId == lesson.Grid && coords.X >= Deck(lesson, -1, 0).X - 0.35f;
    }

    private void ReadyWard(Lesson lesson)
    {
        var ward = lesson.Triage;
        if (InWard(lesson))
        {
            ward.Ready = true;
            return;
        }

        if (_timing.CurTime < ward.NextWarning)
            return;
        ward.NextWarning = _timing.CurTime + TimeSpan.FromSeconds(2);
        _chat.DispatchServerMessage(lesson.Player, Loc.GetString("rmc-onboarding-ward-leave"));
    }

    private void EnterWardStep(Lesson lesson)
    {
        var ward = lesson.Triage;
        ward.Ready = false;
        ward.WalkIn = null;
        ward.Assessment = null;
        ward.Zone = null;
        ward.Focus = default;
        if (lesson.Stage == Stage.WardPrep)
            PrepareWard(lesson);

        if (lesson.CanReady)
        {
            if (ward.Gate.Valid)
            {
                QueueDel(ward.Gate);
                ward.Gate = default;
                QueueDel(ward.Supplies);
                QueueDel(ward.Equipment);
            }
            ward.Equipment = Place(lesson, "CMUOnboardingMedicalGear", -4, 1);
            ward.Supplies = Place(lesson, "CMUOnboardingMedicalStock", -4, -1);
            ward.Status = WardScore(ward);
            return;
        }

        if (!ward.Gate.Valid)
        {
            _ui.CloseUis(ward.Supplies);
            _ui.CloseUis(ward.Equipment);
            ward.Gate = Place(lesson, "RMCWallSPPGreyHull", -2, 0);
        }

        ward.Arrival = _timing.CurTime + TimeSpan.FromSeconds(2);
        ward.Status = WardScore(ward);
        _popup.PopupEntity(Loc.GetString("rmc-onboarding-ward-incoming", ("wave", ward.Schedule.Wave)), ward.Chief, lesson.Mob);
    }

    private void NextWave(Lesson lesson)
    {
        var phase = lesson.Triage.Schedule.Next(_random.Prob(0.2f), _random.Prob(0.2f), _random.Prob(0.5f));
        ChangeStep(lesson, phase switch
        {
            RMCWardPhase.Resupply => Stage.WardRestock,
            RMCWardPhase.MassCasualty => Stage.WardMass,
            _ => Stage.WardActive,
        });
    }

    private void UpdateWard(Lesson lesson)
    {
        var ward = lesson.Triage;
        var now = _timing.CurTime;
        if (lesson.CanReady)
        {
            if (ward.Ready && InWard(lesson))
                NextWave(lesson);
            ward.Ready = false;
            return;
        }

        if (now < ward.NextCheck)
            return;
        ward.NextCheck = now + TimeSpan.FromSeconds(0.5);

        if (ward.Arrival is { } arrival)
        {
            if (now < arrival)
                return;
            ward.Arrival = null;
            var count = lesson.Stage == Stage.WardMass ? _random.Next(4, 7) : _random.Next(1, 4);
            for (var i = 0; i < count; i++)
                Admit(lesson, i, ward.Schedule.Severity);
            if (ward.Schedule.Severity >= 6 && _random.Prob(0.75f))
                ward.WalkIn = now + TimeSpan.FromSeconds(_random.Next(15, 26));
        }

        if (ward.WalkIn is { } walkIn && now >= walkIn)
        {
            ward.WalkIn = null;
            Admit(lesson, 6, 1.5f);
        }

        if (OnStretcher(lesson.Mob, ward))
            RejectEvac(lesson, lesson.Mob, "rmc-onboarding-ward-no-self");

        ward.Focus = default;
        ward.Assessment = null;
        ward.Zone = null;
        foreach (var patient in ward.Patients.ToArray())
        {
            var mob = patient.Mob;
            if (TerminatingOrDeleted(mob) || _revival.IsUnrevivable(mob))
            {
                Discharge(lesson, patient, false);
                continue;
            }

            if (patient.Arriving)
                DeliverPatient(lesson, patient);
            if (patient.EvacuationAt is { } departure)
            {
                if (OnStretcher(mob, ward))
                {
                    if (now >= departure)
                        Discharge(lesson, patient, true);
                    continue;
                }

                patient.EvacuationAt = null;
                _appearance.SetData(ward.Stretcher, MedevacStretcherVisuals.MedevacingState, false);
            }
            else if (OnStretcher(mob, ward))
            {
                if (EvacuationRefusal(mob) is { } reason)
                    RejectEvac(lesson, mob, reason);
                else
                {
                    // Play the existing winch sequence locally. No beacon, dropship or transport request.
                    _appearance.SetData(ward.Stretcher, MedevacStretcherVisuals.MedevacingState, true);
                    patient.EvacuationAt = now + TimeSpan.FromSeconds(2.7);
                    _popup.PopupEntity(Loc.GetString("rmc-onboarding-ward-winch"), ward.Stretcher, lesson.Mob);
                    continue;
                }
            }

            var pending = OutstandingCare(mob, out var zone);
            if (pending == null && patient.Delivered)
                Discharge(lesson, patient, true);
            else if (!ward.Focus.Valid || _mobState.IsIncapacitated(mob) && !_mobState.IsIncapacitated(ward.Focus))
            {
                ward.Focus = mob;
                ward.Assessment = pending;
                ward.Zone = zone;
            }
        }

        if (ward.Patients.Count == 0)
            NextWave(lesson);
        else
            ward.Status = WardScore(ward);
    }

    private bool OnStretcher(EntityUid mob, Ward ward) =>
        CompOrNull<BuckleComponent>(mob)?.BuckledTo == ward.Stretcher;

    private void RejectEvac(Lesson lesson, EntityUid mob, string key)
    {
        _buckle.Unbuckle(mob, null);
        _popup.PopupEntity(Loc.GetString(key), lesson.Triage.Stretcher, lesson.Mob);
    }

    private void DeliverPatient(Lesson lesson, Patient patient)
    {
        var now = _timing.CurTime;
        if (now < patient.Start)
            return;

        var mob = patient.Mob;
        var held = _pulling.GetPulling(lesson.Mob) == mob || CompOrNull<BuckleComponent>(mob)?.Buckled == true;
        if (!held && patient.Column > patient.Destination && now < patient.Timeout)
        {
            if (!patient.Orderly.Valid && _mobState.IsIncapacitated(mob))
            {
                patient.Orderly = StudentDummy(lesson, patient.Column - 1, patient.Row, "rmc-onboarding-orderly");
                Dress(lesson, patient.Orderly, "CMJumpsuitMarineMedic", "jumpsuit");
                _pulling.TryStartPull(patient.Orderly, mob);
                CallForMedic(lesson, patient.Orderly, true);
            }
            patient.Column--;
            if (patient.Orderly.Valid)
                _transform.SetCoordinates(patient.Orderly, Deck(lesson, patient.Column - 1, patient.Row));
            _transform.SetCoordinates(mob, Deck(lesson, patient.Column, patient.Row));
            return;
        }

        patient.Delivered = true;
        if (!_mobState.IsIncapacitated(mob))
            CallForMedic(lesson, mob, false);
        if (patient.Orderly.Valid)
            QueueDel(patient.Orderly);
    }

    private void CallForMedic(Lesson lesson, EntityUid speaker, bool orderly)
    {
        var ward = lesson.Triage;
        if (_timing.CurTime < ward.NextCall)
            return;
        ward.NextCall = _timing.CurTime + TimeSpan.FromSeconds(1.5);
        var message = orderly ? "rmc-onboarding-ward-carried" : $"rmc-onboarding-ward-call-{_random.Next(1, 4)}";
        _popup.PopupEntity(Loc.GetString(message), speaker, lesson.Mob);
    }

    private void Discharge(Lesson lesson, Patient patient, bool successful)
    {
        var ward = lesson.Triage;
        var message = "rmc-onboarding-ward-saved";
        if (patient.EvacuationAt != null)
            _appearance.SetData(ward.Stretcher, MedevacStretcherVisuals.MedevacingState, false);
        if (!successful)
        {
            ward.Lost++;
            message = "rmc-onboarding-ward-lost";
        }
        else if (patient.EvacuationAt != null)
        {
            ward.Evacuated++;
            message = "rmc-onboarding-ward-evacuated";
        }
        else
            ward.Treated++;

        _popup.PopupEntity(Loc.GetString(message), ward.Chief, lesson.Mob);
        ward.Patients.Remove(patient);
        if (patient.Orderly.Valid && !TerminatingOrDeleted(patient.Orderly))
            QueueDel(patient.Orderly);
        foreach (var item in patient.Uniform)
        {
            if (!TerminatingOrDeleted(item))
                QueueDel(item);
        }
        if (!TerminatingOrDeleted(patient.Mob))
            QueueDel(patient.Mob);
    }

    private string WardScore(Ward ward) => Loc.GetString("rmc-onboarding-ward-score",
        ("wave", ward.Schedule.Wave), ("severity", ward.Schedule.Severity), ("patients", ward.Patients.Count),
        ("saved", ward.Treated), ("evacuated", ward.Evacuated), ("lost", ward.Lost));

    private Guidance WardGuidance(Lesson lesson)
    {
        var ward = lesson.Triage;
        if (lesson.CanReady)
            return InWard(lesson)
                ? new(ward.Chief, Focus: Focus.Ready, Status: ward.Status)
                : new(ward.Entrance, "rmc-onboarding-ward-leave", Status: ward.Status);

        return new(ward.Focus.Valid ? ward.Focus : ward.Chief, ward.Assessment,
            Focus: ward.Zone.HasValue ? Focus.BodyZone : Focus.None, Status: ward.Status, Zone: ward.Zone);
    }
}
