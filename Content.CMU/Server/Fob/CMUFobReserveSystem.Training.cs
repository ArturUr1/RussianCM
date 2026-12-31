using Content.Server._RMC14.Onboarding;
using Content.Shared._RMC14.Marines;
using Content.Shared.CMU14.Fob;
using Robust.Shared.Maths;

namespace Content.Server.CMU14.Fob;

/// <summary>A private training map owns one bank. It never occupies a round faction slot.</summary>
[RegisterComponent]
internal sealed partial class CMUTrainingFobComponent : Component
{
    public EntityUid Network;
    public EntityUid Operator;
    public Box2 LandingPad;
}

public sealed partial class CMUFobReserveSystem
{
    internal EntityUid CreateTrainingNetwork(EntityUid student, Box2 pad)
    {
        if (Transform(student).MapUid is not { } map || !HasComp<RMCTrainingRoomComponent>(map) ||
            !HasComp<RMCTrainingActorComponent>(student) || HasComp<CMUTrainingFobComponent>(map))
            throw new InvalidOperationException("The private FOB must belong to a new engineering room.");

        var site = AddComp<CMUTrainingFobComponent>(map);
        site.Operator = student;
        site.LandingPad = pad;
        site.Network = SpawnAttachedTo("CMUFobNetwork", _transform.GetMoverCoordinates(student));
        var bank = Comp<CMUFobNetworkComponent>(site.Network);
        bank.Faction = "govfor";
        bank.Map = map;
        bank.StoredReserve = bank.StartingReserve;
        bank.State = CMUFobReserveState.Standby;
        // No trial, relay job, global warning or flight event for a private simulation.
        AddComp<CMUFobTrialComponent>(site.Network).Finalized = true;
        return site.Network;
    }

    internal bool EnabledFor(EntityUid device) =>
        _enabled || TryComp(device, out TransformComponent? xform) && HasComp<CMUTrainingFobComponent>(xform.MapUid);

    internal bool CanAccessFaction(EntityUid device, EntityUid user, string faction)
    {
        if (TryComp(Transform(device).MapUid, out CMUTrainingFobComponent? site))
        {
            return site.Operator == user && TryGetNetworkFor(device, faction, out _) &&
                TryComp(user, out RMCTrainingActorComponent? trainee) &&
                TryComp(device, out RMCTrainingAssetComponent? asset) && trainee.User == asset.User;
        }

        return TryComp(user, out MarineComponent? marine) &&
            string.Equals(marine.Faction, faction, StringComparison.OrdinalIgnoreCase);
    }

    internal bool TryGetNetworkFor(EntityUid device, string faction, out Entity<CMUFobNetworkComponent> network)
    {
        network = default;
        if (!TryComp(device, out TransformComponent? xform))
            return false;

        // A room without an active exercise must never fall back to the round's bank.
        if (!TryComp(xform.MapUid, out CMUTrainingFobComponent? site))
            return !HasComp<RMCTrainingRoomComponent>(xform.MapUid) && TryGetNetwork(faction, out network);

        if (!TryComp(site.Network, out CMUFobNetworkComponent? bank) || TerminatingOrDeleted(site.Network) ||
            !string.Equals(bank.Faction, faction, StringComparison.OrdinalIgnoreCase) || bank.Map != xform.MapUid)
            return false;

        network = (site.Network, bank);
        return true;
    }

    private bool IsPrivateBank(Entity<CMUFobNetworkComponent> network) =>
        TryComp(network.Comp.Map, out CMUTrainingFobComponent? site) && site.Network == network.Owner;
}
