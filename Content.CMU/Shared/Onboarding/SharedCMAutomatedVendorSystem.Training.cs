using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Vendors;

/// <summary>Training racks use the same catalogue, search, chair and placement as a live rack.</summary>
[RegisterComponent]
public sealed partial class CMUTrainingVendorComponent : Component;

[RegisterComponent]
public sealed partial class CMUTrainingParcelComponent : Component
{
    public EntProtoId Product;
}

public abstract partial class SharedCMAutomatedVendorSystem
{
    private EntityUid CMUVendProduct(EntityUid vendor, EntProtoId product, EntityCoordinates location)
    {
        if (!HasComp<CMUTrainingVendorComponent>(vendor))
            return SpawnAtPosition(product, location);

        // Substitute before spawning. A real explosive or loaded case must never initialize here.
        var parcel = SpawnAtPosition("CMUOnboardingParcel", location);
        Comp<CMUTrainingParcelComponent>(parcel).Product = product;
        return parcel;
    }
}
