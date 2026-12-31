namespace Content.Server.Weapons.Ranged.Systems;

// CMU14: one server notification per round, including caseless rounds before deletion.
[ByRefEvent]
internal readonly record struct CMUAmmunitionDischargedEvent(EntityUid Shooter, EntityUid Gun, EntityUid Ammunition);
