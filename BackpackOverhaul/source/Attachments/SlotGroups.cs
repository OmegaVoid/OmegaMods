using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.Common;

namespace BackpackOverhaul.Attachments;

/// <summary>
/// A titled set of slots of one inventory, shown as one slot grid.
/// </summary>
/// <param name="Title">Text shown above the slot grid.</param>
/// <param name="Inventory">The inventory the slots belong to.</param>
/// <param name="SlotIds">Ids of the slots to show.</param>
public sealed record SlotGroup(string Title, IInventory Inventory, int[] SlotIds);

/// <summary>
/// Shared GUI code and backpack queries for the dialogs that show slot groups.
/// </summary>
public static class SlotGroups
{
    private const double TitleHeight = 24;
    private const double GroupSpacing = 10;

    /// <summary>Number of slot ids beyond the current slot count that an excluding grid also hides.</summary>
    private const int ExcludedIdReserve = 256;

    public static readonly double SlotPitch = GuiElementPassiveItemSlot.unscaledSlotSize + GuiElementItemSlotGridBase.unscaledSlotPadding;

    /// <summary>
    /// Adds a title and a slot grid for every group, one below the other, to the current parent of the composer.
    /// </summary>
    /// <returns>The total height of the added elements.</returns>
    public static double Compose(GuiComposer composer, IReadOnlyList<SlotGroup> groups, int columns, double width, Action<object> sendPacket, string keyPrefix)
    {
        double y = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            SlotGroup group = groups[i];
            int rows = (group.SlotIds.Length + columns - 1) / columns;
            // A static text is drawn once into the dialog background, so it would neither scroll nor be clipped.
            composer.AddDynamicText(group.Title, CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, width, TitleHeight));
            y += TitleHeight;
            ElementBounds gridBounds = ElementBounds.Fixed(0, y, columns * SlotPitch, rows * SlotPitch);
            // The backpack inventory replaces its slot objects when a worn bag changes. Only the excluding slot grid
            // reads the slots again after the inventory changed.
            composer.AddItemSlotGridExcl(group.Inventory, sendPacket, columns, AllExcept(group.Inventory, group.SlotIds), gridBounds, keyPrefix + i);
            y += rows * SlotPitch + GroupSpacing;
        }
        return y;
    }

    /// <summary>
    /// Tells the slot grids of the groups that their dialog was closed, which ends the hover state of their slots.
    /// </summary>
    public static void NotifyClosed(GuiComposer? composer, int groupCount, string keyPrefix, ICoreClientAPI capi)
    {
        for (int i = 0; i < groupCount; i++)
        {
            (composer?.GetElement(keyPrefix + i) as GuiElementItemSlotGridBase)?.OnGuiClosed(capi);
        }
    }

    /// <summary>
    /// The slot ids of an inventory that an excluding slot grid must hide to show only <paramref name="slotIds"/>.
    /// </summary>
    public static int[] AllExcept(IInventory inventory, IEnumerable<int> slotIds)
    {
        return Enumerable.Range(0, inventory.Count + ExcludedIdReserve).Except(slotIds).ToArray();
    }

    /// <summary>
    /// One group per worn backpack base, with the content slots of that base. Attachments are put into these slots.
    /// </summary>
    public static List<SlotGroup> BackpackBaseGroups(IInventory backpack)
    {
        if (backpack is not InventoryPlayerBackpacks { bagInv: { } bagInventory }) return [];
        List<SlotGroup> groups = [];
        Dictionary<int, List<int>> slotIdsByBag = new();
        for (int slotId = 0; slotId < backpack.Count; slotId++)
        {
            if (!AttachmentSlots.IsBackpackBaseSlot(bagInventory, backpack[slotId])) continue;
            ItemSlotBagContent slot = (ItemSlotBagContent)backpack[slotId];
            if (!slotIdsByBag.TryGetValue(slot.BagIndex, out List<int>? slotIds)) slotIdsByBag[slot.BagIndex] = slotIds = [];
            slotIds.Add(slotId);
        }
        // The bag index of a content slot is the slot id of the worn bag it belongs to.
        foreach ((int bagSlotId, List<int> slotIds) in slotIdsByBag.OrderBy(entry => entry.Key))
        {
            groups.Add(new SlotGroup(backpack[bagSlotId].Itemstack?.GetName() ?? "", backpack, slotIds.ToArray()));
        }
        return groups;
    }

    /// <summary>
    /// A text that changes when the set of slots of the backpack inventory changes.
    /// </summary>
    public static string LayoutSignature(IInventory backpack)
    {
        IEnumerable<string?> bagCodes = backpack.Where(slot => slot is not ItemSlotBagContent).Select(slot => slot.Itemstack?.Collectible.Code.ToString());
        return backpack.Count + ";" + string.Join(";", bagCodes);
    }
}
