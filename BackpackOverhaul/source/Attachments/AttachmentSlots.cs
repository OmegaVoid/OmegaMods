using BackpackOverhaul.BackpackBase;
using HarmonyLib;
using JetBrains.Annotations;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.Common;

namespace BackpackOverhaul.Attachments;

/// <summary>
/// A content slot of a backpack attachment that sits in a worn backpack base.
/// </summary>
public sealed class AttachmentContentSlot : ItemSlotBagContent
{
    /// <summary>The content slot of the backpack base that holds the attachment.</summary>
    public ItemSlotBagContent ParentSlot { get; }

    public AttachmentContentSlot(ItemSlotBagContent source, ItemSlotBagContent parentSlot)
        : base(source.Inventory, parentSlot.BagIndex, source.SlotIndex, source.StorageType)
    {
        ParentSlot = parentSlot;
        itemstack = source.Itemstack;
        HexBackgroundColor = source.HexBackgroundColor;
        CanStoreTags = source.CanStoreTags;
    }

    // A backpack base or an attachment inside an attachment would need a third level of slots, which does not exist.
    public override bool CanHold(ItemSlot sourceSlot) => !AttachmentSlots.IsBackpackPart(sourceSlot.Itemstack) && base.CanHold(sourceSlot);

    public override bool CanTakeFrom(ItemSlot sourceSlot, EnumMergePriority priority = EnumMergePriority.AutoMerge)
    {
        return !AttachmentSlots.IsBackpackPart(sourceSlot.Itemstack) && base.CanTakeFrom(sourceSlot, priority);
    }
}

/// <summary>
/// Adds the content slots of backpack attachments to the player's backpack inventory.
/// <para>
/// The game creates one slot per content slot of each worn bag. An attachment is a bag inside a worn backpack base, so
/// the game creates no slots for its contents. This class appends them to the same slot list, behind the game's own
/// slots. To the rest of the game they are normal backpack content slots: they show up in the inventory dialog, take
/// picked up items and are synced by the game.
/// </para>
/// </summary>
public static class AttachmentSlots
{
    /// <summary>True for a backpack base and for a backpack attachment.</summary>
    public static bool IsBackpackPart(ItemStack? stack)
    {
        return stack?.Collectible is ItemBackpackBase || IsAttachment(stack);
    }

    private static bool IsAttachment(ItemStack? stack)
    {
        return stack?.Collectible.GetBehavior<CollectibleBehaviorHeldBackpackAttachment>() != null
               && stack.Collectible.GetCollectibleInterface<IHeldBag>() != null;
    }

    /// <summary>
    /// True if the slot is a content slot of a worn backpack base, which is a slot an attachment is put into.
    /// </summary>
    public static bool IsBackpackBaseSlot(BagInventory bagInventory, ItemSlot? slot)
    {
        return slot is ItemSlotBagContent content and not AttachmentContentSlot
               && content.BagIndex < bagInventory.BagSlots.Length
               && bagInventory.BagSlots[content.BagIndex].Itemstack?.Collectible is ItemBackpackBase;
    }

    /// <summary>
    /// Replaces the attachment content slots at the end of the slot list with new ones for the current attachments.
    /// The game's own slots are not touched, so their slot ids stay the same.
    /// </summary>
    public static void Rebuild(BagInventory bagInventory, List<ItemSlot> bagContents, InventoryBase parentInventory, IWorldAccessor world)
    {
        bagContents.RemoveAll(slot => slot is AttachmentContentSlot);
        // Copied, because the loop adds to the list.
        foreach (ItemSlot? slot in bagContents.ToArray())
        {
            if (!IsBackpackBaseSlot(bagInventory, slot) || !IsAttachment(slot.Itemstack)) continue;
            ItemSlotBagContent parentSlot = (ItemSlotBagContent)slot;
            ItemStack attachment = parentSlot.Itemstack!;
            attachment.ResolveBlockOrItem(world);
            IHeldBag bag = attachment.Collectible.GetCollectibleInterface<IHeldBag>();
            foreach (ItemSlotBagContent? source in bag.GetOrCreateSlots(attachment, parentInventory, parentSlot.BagIndex, world))
            {
                // The game's slot list has null entries where the stored slot numbers have gaps.
                if (source != null) bagContents.Add(new AttachmentContentSlot(source, parentSlot));
            }
        }
        // A slot id marked dirty before the rebuild can be out of range now, which would break the game's slot sync.
        parentInventory.dirtySlots.RemoveWhere(slotId => slotId >= parentInventory.Count);
    }

    private static List<ItemSlot> ContentsOf(BagInventory bagInventory)
    {
        return (List<ItemSlot>)AccessTools.Field(typeof(BagInventory), "bagContents").GetValue(bagInventory)!;
    }

    /// <summary>
    /// The game rebuilds all content slots when a worn bag changes. This adds the attachment content slots again.
    /// </summary>
    [HarmonyPatch(typeof(BagInventory), nameof(BagInventory.ReloadBagInventory))]
    public static class ReloadPatch
    {
        [UsedImplicitly]
        // ReSharper disable InconsistentNaming
        public static void Postfix(BagInventory __instance, InventoryBase parentinv, List<ItemSlot> ___bagContents, ICoreAPI ___Api)
        // ReSharper restore InconsistentNaming
        {
            // Bags on the ground and on animals use the same class. Their attachments get no slots.
            if (parentinv is InventoryPlayerBackpacks) Rebuild(__instance, ___bagContents, parentinv, ___Api.World);
        }
    }

    /// <summary>
    /// The game saves a changed content slot into the worn bag it belongs to. A changed attachment content slot is
    /// saved into the attachment instead, and then the attachment is saved into the backpack base that holds it.
    /// </summary>
    [HarmonyPatch(typeof(BagInventory), nameof(BagInventory.SaveSlotIntoBag))]
    public static class SavePatch
    {
        [UsedImplicitly]
        // ReSharper disable once InconsistentNaming
        public static bool Prefix(BagInventory __instance, ItemSlotBagContent slot)
        {
            if (slot is not AttachmentContentSlot attachmentSlot) return true;
            ItemStack? attachment = attachmentSlot.ParentSlot.Itemstack;
            if (IsAttachment(attachment))
            {
                attachment!.Collectible.GetCollectibleInterface<IHeldBag>().Store(attachment, attachmentSlot);
                __instance.SaveSlotIntoBag(attachmentSlot.ParentSlot);
            }
            return false;
        }
    }

    /// <summary>
    /// Reacts to an attachment that is added to or removed from a worn backpack base.
    /// </summary>
    [HarmonyPatch(typeof(InventoryPlayerBackpacks), nameof(InventoryPlayerBackpacks.OnItemSlotModified))]
    public static class SlotModifiedPatch
    {
        [UsedImplicitly]
        // ReSharper disable once InconsistentNaming
        public static void Postfix(InventoryPlayerBackpacks __instance, ItemSlot slot)
        {
            if (IsBackpackBaseSlot(__instance.bagInv, slot))
            {
                Rebuild(__instance.bagInv, ContentsOf(__instance.bagInv), __instance, __instance.Api.World);
                // The game only tells other players about a changed bag slot. An attachment sits in a content slot,
                // so other players would keep rendering the old backpack shape without this.
                (__instance.Player as IServerPlayer)?.BroadcastPlayerData();
            }
            // The game only refreshes the player shape when a bag slot changes.
            __instance.Player?.Entity?.MarkShapeModified();
            if (__instance.Player is { } player) __instance.Api.ModLoader.GetModSystem<BackpackGuiSystem>()?.OnBackpackModified(player, __instance);
        }
    }
}
