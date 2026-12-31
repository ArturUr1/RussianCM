using Content.Shared.Projectiles;

namespace Content.Shared._RMC14.Projectiles;

public sealed partial class RMCProjectileSystem
{
    public void RuMCApplyShieldFalloff(EntityUid uid, ref ProjectileHitEvent hit)
    {
        if (TryComp<RMCProjectileDamageFalloffComponent>(uid, out var falloff))
            OnFalloffProjectileHit((uid, falloff), ref hit);
    }
}
