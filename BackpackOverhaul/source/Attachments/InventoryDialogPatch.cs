using HarmonyLib;
using JetBrains.Annotations;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.Client.NoObf;

namespace BackpackOverhaul.Attachments;

/// <summary>
/// Replaces how the game builds the survival inventory dialog, to hide the content slots of worn backpack bases.
/// The character dialog shows them (<see cref="BackpackBaseTab"/>). The game has no interface to hide slots.
/// The layout is the same as the game's. The element keys "slotgrid", "craftinggrid", "outputslot" and "scrollbar"
/// are kept, because other methods of the dialog look the elements up by these keys.
/// </summary>
[HarmonyPatch(typeof(GuiDialogInventory), "ComposeSurvivalInvDialog")]
public static class InventoryDialogPatch
{
    private const int Columns = 6;
    private const int VisibleRows = 7;

    private static ICoreClientAPI? _capi;
    private static ElementBounds? _scrollBounds;

    /// <summary>Enables the patch. Without this call the game builds the dialog itself.</summary>
    public static void Enable(ICoreClientAPI capi) => _capi = capi;

    public static void Disable()
    {
        _capi = null;
        _scrollBounds = null;
    }

    /// <summary>
    /// Builds the survival inventory dialog again. Called when the slots to show changed.
    /// </summary>
    public static void RequestRecompose()
    {
        // Not done at once: the caller runs in the middle of a slot change.
        _capi?.Event.EnqueueMainThreadTask(Recompose, "backpackoverhaul-recompose-inventory");
    }

    private static void Recompose()
    {
        if (_capi?.World?.Player == null) return;
        if (_capi.Gui.LoadedGuis.Find(dialog => dialog is GuiDialogInventory) is not GuiDialogInventory dialog) return;
        // The dialog was not built yet. It will be built with the current state when it is first needed.
        if (AccessTools.Field(typeof(GuiDialogInventory), "survivalInvDialog").GetValue(dialog) == null) return;

        AccessTools.Method(typeof(GuiDialogInventory), "ComposeSurvivalInvDialog").Invoke(dialog, null);
        EnumGameMode mode = _capi.World.Player.WorldData.CurrentGameMode;
        if (mode is not (EnumGameMode.Survival or EnumGameMode.Guest)) return;
        dialog.Composers.Remove("maininventory");
        dialog.Composers["maininventory"] = (GuiComposer)AccessTools.Field(typeof(GuiDialogInventory), "survivalInvDialog").GetValue(dialog)!;
    }

    [UsedImplicitly]
    // ReSharper disable InconsistentNaming
    public static bool Prefix(GuiDialogInventory __instance, ref GuiComposer ___survivalInvDialog, IInventory ___backpackInv, IInventory ___craftingInv, ref int ___prevRows)
    // ReSharper restore InconsistentNaming
    {
        if (_capi is not { } capi || ___backpackInv == null || ___craftingInv == null) return true;

        double padding = GuiStyle.ElementToDialogPadding;
        double slotPadding = GuiElementItemSlotGridBase.unscaledSlotPadding;
        // The game compares this number to decide if it has to build the dialog again after a slot change.
        ___prevRows = (int)Math.Ceiling(___backpackInv.Count / (float)Columns);

        ElementBounds viewBounds = ElementStdBounds.SlotGrid(EnumDialogArea.None, slotPadding, slotPadding, Columns, VisibleRows).FixedGrow(2 * slotPadding, 2 * slotPadding);
        ElementBounds insetBounds = viewBounds.ForkBoundingParent(3, 3, 3, 3);
        ElementBounds clipBounds = viewBounds.CopyOffsetedSibling();
        clipBounds.fixedHeight -= 3;
        ElementBounds craftingBounds = ElementStdBounds.SlotGrid(EnumDialogArea.None, 0, 0, 3, 3).FixedRightOf(insetBounds, 45);
        craftingBounds.fixedY += 50;
        ElementBounds outputBounds = ElementStdBounds.SlotGrid(EnumDialogArea.None, 0, 0, 1, 1).FixedRightOf(insetBounds, 45).FixedUnder(craftingBounds, 20);
        outputBounds.fixedX += slotPadding + GuiElementPassiveItemSlot.unscaledSlotSize;
        ElementBounds dialogBounds = insetBounds.ForkBoundingParent(padding, padding + 30, padding + craftingBounds.fixedWidth + 20, padding);
        if (capi.Settings.Bool["immersiveMouseMode"])
        {
            dialogBounds.WithAlignment(EnumDialogArea.RightMiddle).WithFixedAlignmentOffset(-12, 0);
        }
        else
        {
            dialogBounds.WithAlignment(EnumDialogArea.CenterMiddle).WithFixedAlignmentOffset(20, 0);
        }
        ElementBounds scrollbarBounds = ElementStdBounds.VerticalScrollbar(insetBounds).WithParent(dialogBounds);
        scrollbarBounds.fixedOffsetX -= 2;
        scrollbarBounds.fixedWidth = 15;

        // The grid shows all content slots but those of worn backpack bases. The four bag slots are not content slots.
        HashSet<int> visibleSlotIds = Enumerable.Range(0, ___backpackInv.Count).Where(slotId => ___backpackInv[slotId] is ItemSlotBagContent).ToHashSet();
        visibleSlotIds.ExceptWith(SlotGroups.BackpackBaseGroups(___backpackInv).SelectMany(group => group.SlotIds));
        int gridRows = (visibleSlotIds.Count + Columns - 1) / Columns;
        ElementBounds gridBounds = ElementStdBounds.SlotGrid(EnumDialogArea.None, 0, 0, Columns, gridRows);

        void SendPacket(object packet) => capi.Network.SendPacketClient(packet);

        GuiComposer composer = capi.Gui.CreateCompo("inventory-backpack", dialogBounds)
            .AddShadedDialogBG(ElementBounds.Fill)
            .AddDialogTitleBar(Lang.Get("Inventory and Crafting"), () => __instance.TryClose())
            .AddVerticalScrollbar(OnScroll, scrollbarBounds, "scrollbar")
            .AddInset(insetBounds, 3)
            .BeginClip(clipBounds)
            .AddItemSlotGridExcl(___backpackInv, SendPacket, Columns, SlotGroups.AllExcept(___backpackInv, visibleSlotIds), gridBounds, "slotgrid")
            .EndClip()
            .AddItemSlotGrid(___craftingInv, SendPacket, 3, [0, 1, 2, 3, 4, 5, 6, 7, 8], craftingBounds, "craftinggrid")
            .AddItemSlotGrid(___craftingInv, SendPacket, 1, [9], outputBounds, "outputslot")
            .Compose();

        _scrollBounds = gridBounds;
        composer.GetScrollbar("scrollbar").SetHeights((float)viewBounds.fixedHeight, (float)(gridBounds.fixedHeight + slotPadding));
        ___survivalInvDialog = composer;
        return false;
    }

    private static void OnScroll(float value)
    {
        if (_scrollBounds == null) return;
        _scrollBounds.fixedY = 10 - GuiElementItemSlotGridBase.unscaledSlotPadding - value;
        _scrollBounds.CalcWorldBounds();
    }
}
