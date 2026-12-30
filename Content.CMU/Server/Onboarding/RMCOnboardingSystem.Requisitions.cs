using System.Linq;
using Content.Shared._RMC14.Vendors;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Focus = Content.Shared._RMC14.Onboarding.RMCOnboardingFocus;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private const string ExtraMag = "CMMagazineRifleM54CExt";
    private const string HighExplosive = "CMGrenadeHighExplosive";

    private sealed class SupplyLine
    {
        public EntityUid Spot;
        public EntityUid Counter;
        public EntityUid Outside;
        public EntityUid Thrown;
        public TimeSpan CatchUntil;
        public readonly Dictionary<string, EntityUid> Sources = new();
        public readonly List<EntityUid> Queue = new();
        public readonly List<string> Needed = new();
        public readonly Dictionary<EntityUid, string> Issued = new();
        public readonly Dictionary<EntityUid, TimeSpan> Rejected = new();
        public readonly HashSet<string> Mistakes = new();
        public readonly Dictionary<string, string> Labels = new();
        public string Request = string.Empty;
        public int Wave;
        public TimeSpan HintAt;
        public TimeSpan RepeatAt;
        public TimeSpan NextCorrection;
        public TimeSpan NextCustomer;
        public bool Waiting;
    }

    private void InitializeSupply()
    {
        SubscribeLocalEvent<CMUTrainingParcelComponent, ThrownEvent>(OnParcelThrown);
        SubscribeLocalEvent<CMUTrainingParcelComponent, ThrowDoHitEvent>(OnParcelHit);
    }

    private void EnterSupplyStep(Lesson lesson)
    {
        var line = lesson.Supply;
        switch (lesson.Stage)
        {
            case Stage.SupplyDesk:
                line.Spot = Place(lesson, "CMUOnboardingCounter", 0, 0);
                line.Counter = Place(lesson, "CMTableAlmayer", -1, 0);
                AddRack(lesson, "CMUOnboardingReqAttachments", -1);
                AddRack(lesson, "CMUOnboardingReqGear", 0);
                AddRack(lesson, "CMUOnboardingReqAmmo", 1);
                break;
            case Stage.SupplyFirst:
                AddCustomers(lesson, 1);
                TakeOrder(lesson, ["RMCAttachmentMagneticHarness", "RMCAttachmentExtendedBarrel"]);
                break;
            case Stage.SupplySecond:
                AddCustomers(lesson, 1);
                TakeOrder(lesson, ["RMCGunCaseRifleM54CE2", HighExplosive]);
                break;
            case Stage.SupplyPair:
                AddCustomers(lesson, 1);
                line.Outside = Customer(lesson, -3, 1, "rmc-onboarding-req-outside");
                TakeOrder(lesson, ["RMCAttachmentGyroscopicStabilizer", "RMCM54CMK1Case", HighExplosive]);
                break;
            case Stage.SupplyPractice:
                NextOrder(lesson);
                break;
        }
    }

    private void AddRack(Lesson lesson, string prototype, int x)
    {
        var rack = Place(lesson, prototype, x, 1);
        foreach (var section in Comp<CMAutomatedVendorComponent>(rack).Sections)
        {
            foreach (var entry in section.Entries)
                lesson.Supply.Sources.Add(entry.Id.ToString(), rack);
        }
    }

    private EntityUid Customer(Lesson lesson, int x, int y, string name)
    {
        var customer = StudentDummy(lesson, x, y, name);
        _transform.SetLocalRotation(customer, (y < 0 ? Direction.North : Direction.East).ToAngle());
        Dress(lesson, customer, "AU14CamoUSCMFatigues", "jumpsuit");
        Dress(lesson, customer, "AU14CamoM10Helmet", "head");
        return customer;
    }

    private void AddCustomers(Lesson lesson, int count)
    {
        for (var i = 0; i < count; i++)
            lesson.Supply.Queue.Add(Customer(lesson, -2, -i, "rmc-onboarding-req-customer"));
    }

    private void NextOrder(Lesson lesson)
    {
        var line = lesson.Supply;
        if (line.Queue.Count == 0)
        {
            line.Wave++;
            AddCustomers(lesson, Math.Min(5, 1 + line.Wave / 3));
        }

        for (var i = 0; i < line.Queue.Count; i++)
            _transform.SetCoordinates(line.Queue[i], Deck(lesson, -2, -i));
        _transform.SetLocalRotation(line.Queue[0], Direction.East.ToAngle());

        // Weight early picks more heavily so the trainee has to read quantities as well as names.
        var pool = line.Sources.Keys.ToList();
        var order = new List<string>();
        var count = (int) MathF.Round((1 + line.Wave * 0.5f) * (1 + 0.5f * _random.NextFloat()));
        for (var i = 0; i < Math.Min(count, 30); i++)
        {
            order.Add(pool[_random.Next(pool.Count)]);
            if (i < 5)
                pool.AddRange(order);
        }
        TakeOrder(lesson, order);
    }

    private void TakeOrder(Lesson lesson, List<string> order)
    {
        var line = lesson.Supply;
        line.Waiting = false;
        line.Mistakes.Clear();
        line.Labels.Clear();
        line.Needed.AddRange(order);
        line.HintAt = _timing.CurTime + TimeSpan.FromSeconds(3);
        ReadOrder(lesson);
    }

    private void ReadOrder(Lesson lesson, bool announce = true)
    {
        var line = lesson.Supply;
        var names = new List<string>();
        foreach (var group in line.Needed.GroupBy(item => item))
        {
            if (!line.Labels.TryGetValue(group.Key, out var name))
            {
                var aliases = Loc.GetString($"rmc-onboarding-req-alias-{group.Key}").Split('|');
                name = line.Labels[group.Key] = aliases[_random.Next(aliases.Length)];
            }
            names.Add(group.Count() > 1 ? $"{group.Count()} × {name}" : name);
        }

        var parts = new List<string>();
        if (line.Wave > 0)
            parts.Add(Loc.GetString("rmc-onboarding-req-wave", ("wave", line.Wave), ("count", line.Queue.Count)));

        if (names.Count > 0)
            parts.Add(Loc.GetString("rmc-onboarding-req-order", ("order", string.Join(", ", names))));
        if (line.Outside.Valid)
            parts.Add(Loc.GetString("rmc-onboarding-req-extra"));

        line.Request = string.Join("\n", parts);
        // Quantities on the task refresh immediately. Only speak on arrival and after a pause.
        if (!announce)
            return;
        if (names.Count > 0)
            _popup.PopupEntity(Loc.GetString("rmc-onboarding-req-order", ("order", string.Join(", ", names))),
                line.Queue[0], lesson.Mob);
        if (line.Outside.Valid)
            _popup.PopupEntity(Loc.GetString("rmc-onboarding-req-extra"), line.Outside, lesson.Mob);
        if (line.Request.Length > 0)
            _chat.DispatchServerMessage(lesson.Player, line.Request);
        line.RepeatAt = _timing.CurTime + TimeSpan.FromSeconds(15);
    }

    private void RecordParcel(Lesson lesson, EntityUid item, EntProtoId product)
    {
        var line = lesson.Supply;
        if (line.Queue.Count == 0 || line.Waiting)
        {
            QueueDel(item);
            return;
        }

        // No pile can permanently disable a practice rack, even if the operator vends off the spot.
        if (line.Issued.Count >= 40)
        {
            var excess = line.Issued.Keys.First();
            line.Issued.Remove(excess);
            line.Rejected.Remove(excess);
            if (!TerminatingOrDeleted(excess))
                QueueDel(excess);
        }
        var id = product.ToString();
        line.Issued[item] = id;
        // Uncover the parcel and the second customer as soon as the magazine leaves the rack.
        if (line.Outside.Valid && id == ExtraMag)
            _ui.CloseUi(line.Sources[id], CMAutomatedVendorUI.Key, lesson.Mob);
        _meta.SetEntityName(item, Loc.GetString("rmc-onboarding-req-parcel", ("product", _prototypes.Index(product).Name)));
    }

    private void OnParcelThrown(Entity<CMUTrainingParcelComponent> item, ref ThrownEvent args)
    {
        if (TryComp(item, out RMCTrainingAssetComponent? asset) &&
            _sessions.TryGetValue(asset.User, out var lesson) && args.User == lesson.Mob &&
            lesson.Supply.Outside.Valid && item.Comp.Product.ToString() == ExtraMag)
        {
            // LandEvent fires before the parcel slides to its intended tile.
            lesson.Supply.Thrown = item.Owner;
            lesson.Supply.CatchUntil = _timing.CurTime + TimeSpan.FromSeconds(2);
        }
    }

    private void OnParcelHit(Entity<CMUTrainingParcelComponent> item, ref ThrowDoHitEvent args)
    {
        if (TryComp(item, out RMCTrainingAssetComponent? asset) &&
            _sessions.TryGetValue(asset.User, out var lesson) && args.Target == lesson.Supply.Outside)
            DeliverOutside(lesson, item);
    }

    private void DeliverOutside(Lesson lesson, EntityUid parcel)
    {
        var line = lesson.Supply;
        if (lesson.Stage != Stage.SupplyPair || !line.Outside.Valid ||
            line.Issued.GetValueOrDefault(parcel) != ExtraMag)
            return;

        line.Issued.Remove(parcel);
        QueueDel(parcel);
        QueueDel(line.Outside);
        line.Outside = default;
        line.Thrown = default;
        if (line.Needed.Count > 0)
            ReadOrder(lesson, false);
    }

    private bool AtSpot(EntityUid uid, EntityUid spot)
    {
        var pos = Transform(uid).Coordinates;
        var destination = Transform(spot).Coordinates;
        return pos.EntityId == destination.EntityId &&
               MathF.Floor(pos.X) == MathF.Floor(destination.X) && MathF.Floor(pos.Y) == MathF.Floor(destination.Y);
    }

    private void UpdateSupply(Lesson lesson)
    {
        var line = lesson.Supply;
        var now = _timing.CurTime;
        if (line.Waiting && now >= line.NextCustomer)
            NextOrder(lesson);
        if (line.Waiting || line.Queue.Count == 0)
            return;

        var changed = false;
        // Vending from the operator's tile places the item directly on the counter. It has no movement event.
        foreach (var (item, id) in line.Issued.ToArray())
        {
            if (TerminatingOrDeleted(item) ||
                line.Rejected.TryGetValue(item, out var expires) && now >= expires)
            {
                QueueDel(item);
                line.Issued.Remove(item);
                line.Rejected.Remove(item);
                continue;
            }

            if (line.Outside.Valid && item == line.Thrown && now < line.CatchUntil && AtSpot(item, line.Outside))
            {
                DeliverOutside(lesson, item);
                continue;
            }
            if (HasComp<ThrownItemComponent>(item) || !AtSpot(item, line.Counter))
                continue;
            if (line.Needed.Remove(id))
            {
                // Keep a partially filled rack open. Once done, reveal the next rack or customer.
                var vendor = line.Sources[id];
                if (!lesson.Practice && !line.Needed.Any(next => line.Sources[next] == vendor))
                    _ui.CloseUi(vendor, CMAutomatedVendorUI.Key, lesson.Mob);
                changed = true;
                line.Issued.Remove(item);
                QueueDel(item);
                continue;
            }

            if (line.Outside.Valid && id == ExtraMag)
                continue;

            line.Rejected.TryAdd(item, now + TimeSpan.FromSeconds(30));
            if (line.Mistakes.Add(id) && now >= line.NextCorrection)
            {
                _popup.PopupEntity(Loc.GetString("rmc-onboarding-req-wrong"), line.Queue[0], lesson.Mob);
                line.NextCorrection = now + TimeSpan.FromSeconds(5);
            }
        }

        if (line.Needed.Count > 0 || line.Outside.Valid)
        {
            if (changed || now >= line.RepeatAt)
                ReadOrder(lesson, now >= line.RepeatAt);
            return;
        }

        foreach (var item in line.Issued.Keys)
            QueueDel(item);
        line.Issued.Clear();
        line.Rejected.Clear();
        QueueDel(line.Queue[0]);
        line.Queue.RemoveAt(0);
        if (lesson.Stage == Stage.SupplyPractice)
        {
            line.Waiting = true;
            line.NextCustomer = now + TimeSpan.FromSeconds(2);
        }
    }

    private bool CheckSupply(Lesson lesson) => lesson.Stage switch
    {
        Stage.SupplyDesk => AtSpot(lesson.Mob, lesson.Supply.Spot),
        Stage.SupplyFirst or Stage.SupplySecond or Stage.SupplyPair => lesson.Supply.Queue.Count == 0,
        _ => false,
    };

    private Guidance SupplyGuidance(Lesson lesson)
    {
        var line = lesson.Supply;
        if (lesson.Stage == Stage.SupplyDesk)
            return new(line.Spot);
        if (lesson.Stage == Stage.SupplySuccess || line.Waiting || line.Queue.Count == 0 ||
            line.Needed.Count == 0 && !line.Outside.Valid)
            return new(Focus: Focus.Objective);
        if (_timing.CurTime < line.HintAt)
            return new(line.Queue[0], Status: line.Request);

        var next = line.Outside.Valid ? ExtraMag : line.Needed[0];
        foreach (var (item, id) in line.Issued)
        {
            if (id != next || TerminatingOrDeleted(item))
                continue;
            if (_hands.IsHolding(lesson.Mob, item))
                return new(line.Outside.Valid ? line.Outside : line.Counter,
                    line.Outside.Valid ? "rmc-onboarding-req-throw" : "rmc-onboarding-req-place",
                    Focus.ActiveHand, Status: line.Request);
            return new(item, "rmc-onboarding-req-take", Status: line.Request);
        }

        var product = _prototypes.Index<EntityPrototype>(next).Name;
        return new(line.Sources[next], Focus: Focus.Vendor, Element: next,
            Status: line.Request + "\n" + Loc.GetString("rmc-onboarding-req-search", ("item", product)));
    }
}
