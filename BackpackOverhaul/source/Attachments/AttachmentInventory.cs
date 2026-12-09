using BackpackOverhaul.BackpackBase;
using Vintagestory.API.Common;
using Vintagestory.Common;

namespace BackpackOverhaul.Attachments;

/// <summary>
/// One backpack attachment that sits in a worn backpack base.
/// </summary>
/// <param name="ParentSlotId">Slot id, in the player's backpack inventory, of the backpack base slot that holds the attachment.</param>
/// <param name="Stack">The attachment item stack.</param>
/// <param name="FirstSlotId">Slot id of the attachment's first content slot in <see cref="AttachmentInventory.Inventory"/>.</param>
/// <param name="SlotCount">Number of content slots of the attachment.</param>
public sealed record AttachmentGroup(int ParentSlotId, ItemStack Stack, int FirstSlotId, int SlotCount);

/// <summary>
/// Exposes the content slots of all backpack attachments in the backpack bases a player wears.
/// <para>
/// The game only creates slots for the direct contents of a worn bag. An attachment is itself a bag inside a bag, so its
/// contents have no slots. This class builds them in a separate inventory, the same way the game does for a bag on the
/// ground (<c>BlockEntityContainedBagWorkspace</c>). One instance exists per player and per side.
/// </para>
/// </summary>
public sealed class AttachmentInventory
{
    public const string ClassName = "backpackoverhaulattachments";

    private readonly ICoreAPI _api;
    private readonly IPlayer _player;
    private List<AttachmentGroup> _groups = [];
    private List<ItemSlot> _slots = [];

    public InventoryGeneric Inventory { get; }

    public IReadOnlyList<AttachmentGroup> Groups => _groups;

    public AttachmentInventory(ICoreAPI api, IPlayer player)
    {
        _api = api;
        _player = player;
        Inventory = new InventoryGeneric(api);
        Inventory.Init(0, ClassName, player.PlayerUID, NewSlot);
        // The server is authoritative. Only it writes slot contents back into the attachment item stack.
        if (api.Side == EnumAppSide.Server) Inventory.SlotModified += OnSlotModified;
    }

    private InventoryPlayerBackpacks? Backpack => _player.InventoryManager.GetOwnInventory("backpack") as InventoryPlayerBackpacks;

    /// <summary>
    /// Server side. Rebuilds the slots if the set of attachments in the worn backpack bases changed.
    /// </summary>
    /// <returns>True if the slots were rebuilt. All slot objects are new then.</returns>
    public bool Refresh()
    {
        List<(int ParentSlotId, ItemStack Stack)> attachments = FindAttachments();
        if (SameLayout(attachments)) return false;
        Rebuild(attachments);
        return true;
    }

    /// <summary>
    /// Client side. Rebuilds the slots from the attachments the server sent.
    /// The client does not search its own backpack inventory, because that can be behind the server's.
    /// </summary>
    public void Load(IReadOnlyList<(int ParentSlotId, ItemStack Stack)> attachments) => Rebuild(attachments);

    private void Rebuild(IReadOnlyList<(int ParentSlotId, ItemStack Stack)> attachments)
    {
        List<AttachmentGroup> groups = [];
        List<ItemSlot> slots = [];
        foreach ((int parentSlotId, ItemStack stack) in attachments)
        {
            IHeldBag? bag = stack.Collectible.GetCollectibleInterface<IHeldBag>();
            if (bag == null) continue;
            int firstSlotId = slots.Count;
            foreach (ItemSlotBagContent? source in bag.GetOrCreateSlots(stack, Inventory, groups.Count, _api.World))
            {
                // The game's slot list has null entries where the stored slot numbers have gaps.
                if (source == null) continue;
                slots.Add(new AttachmentSlot(this, source));
            }
            groups.Add(new AttachmentGroup(parentSlotId, stack, firstSlotId, slots.Count - firstSlotId));
        }

        _groups = groups;
        _slots = slots;
        // Slot ids marked dirty before the rebuild can be out of range now, which would break the game's slot sync.
        Inventory.dirtySlots.Clear();
        Inventory.Init(slots.Count, ClassName, _player.PlayerUID, NewSlot);
    }

    /// <summary>
    /// True if the attachment of the given group is still in the backpack base slot the group was built from.
    /// A slot of a group that is not live must not be changed, because its content would not be saved.
    /// </summary>
    internal bool IsLive(int groupIndex)
    {
        // The client only predicts changes. The server decides, and it is the only side that knows the real stacks.
        if (_api.Side != EnumAppSide.Server) return true;
        if (groupIndex < 0 || groupIndex >= _groups.Count) return false;
        AttachmentGroup group = _groups[groupIndex];
        return ReferenceEquals(Backpack?[group.ParentSlotId]?.Itemstack, group.Stack);
    }

    private ItemSlot NewSlot(int slotId, InventoryGeneric self) => _slots[slotId];

    private List<(int ParentSlotId, ItemStack Stack)> FindAttachments()
    {
        List<(int, ItemStack)> attachments = [];
        if (Backpack is not { } backpack) return attachments;
        for (int slotId = 0; slotId < backpack.Count; slotId++)
        {
            if (backpack[slotId] is not ItemSlotBagContent { Itemstack: { } stack } slot) continue;
            // The bag index of a content slot is the slot id of the worn bag it belongs to.
            if (backpack[slot.BagIndex]?.Itemstack?.Collectible is not ItemBackpackBase) continue;
            CollectibleObject collectible = stack.Collectible;
            if (collectible.GetBehavior<CollectibleBehaviorHeldBackpackAttachment>() == null) continue;
            if (collectible.GetCollectibleInterface<IHeldBag>() == null) continue;
            attachments.Add((slotId, stack));
        }
        return attachments;
    }

    private bool SameLayout(List<(int ParentSlotId, ItemStack Stack)> attachments)
    {
        if (attachments.Count != _groups.Count) return false;
        for (int i = 0; i < attachments.Count; i++)
        {
            // Comparing the stack objects also notices two attachments of the same type swapping places.
            if (_groups[i].ParentSlotId != attachments[i].ParentSlotId) return false;
            if (!ReferenceEquals(_groups[i].Stack, attachments[i].Stack)) return false;
        }
        return true;
    }

    private void OnSlotModified(int slotId)
    {
        if (Inventory[slotId] is not ItemSlotBagContent slot || !IsLive(slot.BagIndex)) return;
        AttachmentGroup group = _groups[slot.BagIndex];
        if (Backpack is not { } backpack || backpack[group.ParentSlotId] is not ItemSlotBagContent parentSlot) return;

        // Save the slot into the attachment, then the attachment into the backpack base that holds it.
        // Calling the bag inventory directly skips the slot modified event of the backpack inventory: the set of
        // attachments did not change, so neither a rebuild nor a shape refresh is needed.
        group.Stack.Collectible.GetCollectibleInterface<IHeldBag>()?.Store(group.Stack, slot);
        backpack.bagInv.SaveSlotIntoBag(parentSlot);
    }

    /// <summary>
    /// A content slot of an attachment. It refuses all changes once its attachment was removed from the backpack base.
    /// </summary>
    private sealed class AttachmentSlot : ItemSlotBagContent
    {
        private readonly AttachmentInventory _owner;

        public AttachmentSlot(AttachmentInventory owner, ItemSlotBagContent source)
            : base(source.Inventory, source.BagIndex, source.SlotIndex, source.StorageType)
        {
            _owner = owner;
            itemstack = source.Itemstack;
            HexBackgroundColor = source.HexBackgroundColor;
            CanStoreTags = source.CanStoreTags;
        }

        public override bool CanTake() => _owner.IsLive(BagIndex) && base.CanTake();

        public override bool CanHold(ItemSlot sourceSlot) => _owner.IsLive(BagIndex) && base.CanHold(sourceSlot);

        public override bool CanTakeFrom(ItemSlot sourceSlot, EnumMergePriority priority = EnumMergePriority.AutoMerge)
        {
            return _owner.IsLive(BagIndex) && base.CanTakeFrom(sourceSlot, priority);
        }
    }
}
