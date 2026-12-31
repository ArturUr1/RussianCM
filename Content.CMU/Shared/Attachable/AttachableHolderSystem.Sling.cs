using Content.Shared._RMC14.Attachable.Components;
using Content.Shared.CMU14.Attachable;
using Content.Shared.Whitelist;

namespace Content.Shared._RMC14.Attachable.Systems;

public sealed partial class AttachableHolderSystem
{
    public const string CMUSlingRailSlot = "rmc-aslot-rail";
    public const string CMUSlingUnderbarrelSlot = "rmc-aslot-underbarrel";
    public const string CMUSlingSlot = "cmu-aslot-sling";

    public bool HasCMUSling(EntityUid item)
    {
        if (!TryComp<AttachableHolderComponent>(item, out var holder))
            return false;

        foreach (var slot in holder.Slots.Keys)
        {
            if (TryGetAttachable((item, holder), slot, out var attachment) &&
                HasComp<CMUSlingComponent>(attachment))
                return true;
        }

        return false;
    }

    public bool HasCMUSlingCarryMode(EntityUid item, CMUSlingCarryMode mode)
    {
        if (!TryComp<AttachableHolderComponent>(item, out var holder))
            return false;

        foreach (var slot in holder.Slots.Keys)
        {
            if (TryGetAttachable((item, holder), slot, out var attachment) &&
                TryComp(attachment.Owner, out CMUSlingComponent? sling) &&
                sling.CarryMode == mode)
            {
                return true;
            }
        }

        return false;
    }

    private void EnsureCMUSlingSlot(Entity<AttachableHolderComponent> holder)
    {
        if (!holder.Comp.AllowSling || !HasCMUSlingRail(holder.Comp.Slots)) // RuCM changes — CFB-15: share synthetic-slot rules with examine.
            return;

        holder.Comp.Slots.TryAdd(CMUSlingUnderbarrelSlot, new AttachableSlot());
        holder.Comp.Slots.TryAdd(CMUSlingSlot, new AttachableSlot
        {
            Whitelist = new EntityWhitelist { Components = ["CMUSling"] },
        });
        Dirty(holder);
    }

    private bool IsCMUSlotCompatible(Entity<AttachableHolderComponent> holder, string slotId, EntityUid attachable)
    {
        if (!holder.Comp.Slots.TryGetValue(slotId, out var slot))
            return false;

        // Replacing an attachment would detach it, even when field stripping is locked.
        if (slot.Locked && TryGetAttachable(holder, slotId, out _))
            return false;

        TryComp<CMUSlingComponent>(attachable, out var sling); // RuCM changes — CFB-15
        if (sling != null && (!holder.Comp.AllowSling || HasCMUSling(holder.Owner)))
            return false;

        return IsAttachmentMountCompatible(holder.Comp.Slots, slotId, slot, sling?.Mount, // RuCM changes — CFB-15
            whitelist => _whitelist.IsWhitelistPass(whitelist, attachable)); // RuCM changes — CFB-15
    }
}
