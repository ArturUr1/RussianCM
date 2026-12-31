using System.Collections.Immutable;
using System.Globalization;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.OrbitalCannon;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared.Projectiles;

namespace Content.Server._RuMC14.DistressTelemetry;

// CMU14: only aggregate prototype IDs, elapsed seconds and counts leave the round.
internal sealed record DistressCombat(
    IReadOnlyDictionary<string, long> WeaponDamageCents,
    IReadOnlyDictionary<string, long> CasteDealtCents,
    IReadOnlyDictionary<string, long> CasteTakenCents,
    IReadOnlyDictionary<string, long> ShotsByWeapon,
    IReadOnlyDictionary<string, long> ShotsByAmmo,
    IReadOnlyDictionary<string, long> GovforTimeToDeathSeconds,
    IReadOnlyDictionary<string, long> XenoTimeToDeathSeconds,
    int OrbitalStrikes,
    int AirStrikes,
    int GovforNetDeaths,
    int GovforReturns);

public sealed partial class DistressTelemetrySystem
{
    private DistressCombatLedger _combat = new();

    private void InitializeCombat()
    {
        SubscribeLocalEvent<CMUAmmunitionDischargedEvent>(OnDischarge);
        SubscribeLocalEvent<OrbitalCannonLaunchEvent>(OnOrbitalLaunch);
        SubscribeLocalEvent<CMUCasPassCommittedEvent>(OnAirStrike);
        SubscribeLocalEvent<NewXenoEvolvedEvent>(OnCombatEvolution);
    }

    private void ResetCombat() => _combat = new();

    internal DistressCombat FreezeCombat() => _combat.Freeze();

    private string CombatPrototype(EntityUid uid)
        => TryPrototype(uid, out var prototype) ? prototype.ID : "Unknown";

    internal string CombatWeapon(EntityUid? tool)
    {
        if (tool is not { } uid)
            return "Unknown";

        // Projectile damage names the projectile as the tool. A discarded or deleted gun
        // can leave just the projectile prototype, which is still preferable to guessing.
        if (TryComp<ProjectileComponent>(uid, out var projectile)
            && projectile.Weapon is { } gun && TryPrototype(gun, out var weapon))
            return weapon.ID;

        return CombatPrototype(uid);
    }

    private void OnDischarge(ref CMUAmmunitionDischargedEvent ev)
    {
        if (IsTracking && IsTelemetryGovfor(ev.Shooter))
            _combat.Shot(CombatPrototype(ev.Gun), CombatPrototype(ev.Ammunition));
    }

    private void OnOrbitalLaunch(ref OrbitalCannonLaunchEvent ev)
    {
        if (IsTracking && string.Equals(ev.CannonFaction, "govfor", StringComparison.OrdinalIgnoreCase))
            _combat.OrbitalStrikes++;
    }

    private void OnAirStrike(ref CMUCasPassCommittedEvent ev)
    {
        if (!IsTracking)
            return;

        if (ev.Operator is { } pilot && IsTelemetryGovfor(pilot)
            || _evtDropships.TryGetGridFaction(ev.Ship, out var faction)
            && string.Equals(faction, "govfor", StringComparison.OrdinalIgnoreCase))
            _combat.AirStrikes++;
    }

    private void OnCombatEvolution(ref NewXenoEvolvedEvent ev)
    {
        if (IsTracking)
            _combat.Evolve(ev.OldXeno.Owner, ev.NewXeno);
    }
}

internal sealed class DistressCombatLedger
{
    private readonly Dictionary<string, long> _weaponDamage = new();
    private readonly Dictionary<string, long> _dealt = new();
    private readonly Dictionary<string, long> _taken = new();
    private readonly Dictionary<string, long> _weapons = new();
    private readonly Dictionary<string, long> _ammo = new();
    private readonly Dictionary<string, long> _govforTimes = new();
    private readonly Dictionary<string, long> _xenoTimes = new();
    private readonly Dictionary<EntityUid, TimeSpan> _firstHit = new();
    private readonly HashSet<EntityUid> _fallenGovfor = new();
    private int _returns;
    internal int OrbitalStrikes;
    internal int AirStrikes;

    internal void Shot(string weapon, string ammo)
    {
        _weapons[weapon] = _weapons.GetValueOrDefault(weapon) + 1;
        _ammo[ammo] = _ammo.GetValueOrDefault(ammo) + 1;
    }

    internal void Hit(EntityUid victim, TimeSpan now, bool targetGovfor, string caste, long cents, string? weapon)
    {
        _firstHit.TryAdd(victim, now);
        var castes = targetGovfor ? _dealt : _taken;
        castes[caste] = castes.GetValueOrDefault(caste) + cents;
        if (weapon != null)
            _weaponDamage[weapon] = _weaponDamage.GetValueOrDefault(weapon) + cents;
    }

    // The same life may span several entities as a xeno grows or changes strain.
    internal void Evolve(EntityUid previous, EntityUid current)
    {
        if (_firstHit.Remove(previous, out var first))
            _firstHit.TryAdd(current, first);
    }

    internal void Death(EntityUid victim, TimeSpan now, bool govfor)
    {
        if (govfor)
            _fallenGovfor.Add(victim);

        // A death without observed hostile damage is a loss, but has no measured interval.
        if (!_firstHit.Remove(victim, out var first))
            return;

        var elapsed = Math.Max(0, (int) (now - first).TotalSeconds).ToString(CultureInfo.InvariantCulture);
        var times = govfor ? _govforTimes : _xenoTimes;
        times[elapsed] = times.GetValueOrDefault(elapsed) + 1;
    }

    internal void GovforRevived(EntityUid marine)
    {
        if (_fallenGovfor.Remove(marine))
            _returns++;
    }

    internal DistressCombat Freeze() => new(
        _weaponDamage.ToImmutableDictionary(), _dealt.ToImmutableDictionary(), _taken.ToImmutableDictionary(),
        _weapons.ToImmutableDictionary(), _ammo.ToImmutableDictionary(),
        _govforTimes.ToImmutableDictionary(), _xenoTimes.ToImmutableDictionary(),
        OrbitalStrikes, AirStrikes, _fallenGovfor.Count, _returns);
}
