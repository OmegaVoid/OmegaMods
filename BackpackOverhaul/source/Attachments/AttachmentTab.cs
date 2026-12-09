using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace BackpackOverhaul.Attachments;

/// <summary>
/// The "Attachments" tab of the character dialog. It shows the content slots of every attachment in the worn
/// backpack bases, one titled slot grid per attachment.
/// <para>
/// The tab is in the character dialog because that is the only player dialog with a tab interface for mods.
/// The survival inventory dialog has no tabs.
/// </para>
/// </summary>
public sealed class AttachmentTab(ICoreClientAPI capi, AttachmentModSystem system)
{
    private const string ComposerKey = "playercharacter";
    private const string ScrollbarKey = "backpackoverhaul-attachments-scrollbar";
    private const double TopOffset = 25;
    private const double TitleHeight = 24;
    private const double GroupSpacing = 10;
    private const double ScrollbarWidth = 20;
    private const double FallbackWidth = 385;
    private const double FallbackHeight = 300;

    private static readonly double SlotPitch = GuiElementPassiveItemSlot.unscaledSlotSize + GuiElementItemSlotGridBase.unscaledSlotPadding;

    private GuiDialogCharacterBase? _dialog;
    private int _tabIndex = -1;
    private bool _active;
    private ElementBounds? _contentBounds;
    private double _clipHeight;
    private double _contentHeight;

    /// <summary>
    /// Adds the tab to the character dialog. Does nothing if the tab is already added or the dialog does not exist yet.
    /// </summary>
    public void TryRegister()
    {
        if (_dialog != null) return;
        if (capi.Gui.LoadedGuis.Find(dialog => dialog is GuiDialogCharacterBase) is not GuiDialogCharacterBase found) return;

        _dialog = found;
        _tabIndex = found.Tabs.Count;
        found.Tabs.Add(new GuiTab { Name = Lang.Get("backpackoverhaul:charactertab-attachments"), DataInt = _tabIndex });
        found.RenderTabHandlers.Add(Compose);
        found.TabClicked += index => _active = index == _tabIndex;
        found.ComposeExtraGuis += OnComposed;
        // The dialog returns to its first tab when it is closed.
        found.OnClosed += () => _active = false;
    }

    /// <summary>
    /// Rebuilds the tab if it is visible. Called when the set of attachments changed, which replaces all slots.
    /// </summary>
    public void OnLayoutChanged()
    {
        if (!_active || _dialog == null || !_dialog.IsOpened()) return;
        // The dialog has no public way to rebuild itself.
        AccessTools.Method(_dialog.GetType(), "ComposeGuis")?.Invoke(_dialog, null);
    }

    private void Compose(GuiComposer composer)
    {
        (double width, double height) = GetTabSize();
        _contentBounds = null;

        AttachmentInventory? inventory = system.ClientInventory;
        if (inventory == null || inventory.Groups.Count == 0)
        {
            composer.AddStaticText(Lang.Get("backpackoverhaul:attachments-none"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, TopOffset, width, 40));
            return;
        }

        double gridWidth = width - ScrollbarWidth - 5;
        int columns = Math.Max(1, (int)(gridWidth / SlotPitch));
        _clipHeight = height - TopOffset;

        ElementBounds clipBounds = ElementBounds.Fixed(0, TopOffset, gridWidth, _clipHeight);
        // All titles and slot grids are children of these bounds. Scrolling moves only these bounds.
        ElementBounds contentBounds = ElementBounds.Fixed(0, TopOffset, gridWidth, 0);
        ElementBounds scrollbarBounds = ElementBounds.Fixed(gridWidth + 5, TopOffset, ScrollbarWidth, _clipHeight);

        composer.BeginClip(clipBounds).BeginChildElements(contentBounds);
        double y = 0;
        for (int i = 0; i < inventory.Groups.Count; i++)
        {
            AttachmentGroup group = inventory.Groups[i];
            int rows = (group.SlotCount + columns - 1) / columns;
            // A static text is drawn once into the dialog background, so it would neither scroll nor be clipped.
            composer.AddDynamicText(group.Stack.GetName(), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, gridWidth, TitleHeight));
            y += TitleHeight;
            int[] slotIds = Enumerable.Range(group.FirstSlotId, group.SlotCount).ToArray();
            composer.AddItemSlotGrid(inventory.Inventory, SendPacket, columns, slotIds, ElementBounds.Fixed(0, y, columns * SlotPitch, rows * SlotPitch), "backpackoverhaul-attachment-" + i);
            y += rows * SlotPitch + GroupSpacing;
        }
        composer.EndChildElements().EndClip();
        composer.AddVerticalScrollbar(OnScroll, scrollbarBounds, ScrollbarKey);

        _contentHeight = y;
        contentBounds.fixedHeight = y;
        _contentBounds = contentBounds;
    }

    private void OnComposed()
    {
        if (_contentBounds == null || _dialog == null) return;
        // The scrollbar only exists while this tab is the visible one.
        _dialog.Composers[ComposerKey]?.GetScrollbar(ScrollbarKey)?.SetHeights((float)_clipHeight, (float)_contentHeight);
    }

    private void OnScroll(float value)
    {
        if (_contentBounds == null) return;
        _contentBounds.fixedY = TopOffset - value;
        _contentBounds.CalcWorldBounds();
    }

    private (double Width, double Height) GetTabSize()
    {
        // The dialog gives every tab the size of its first tab, but does not expose that size.
        Size2d? size = _dialog == null ? null : Traverse.Create(_dialog).Field("mainTabInnerSize").GetValue() as Size2d;
        return size is { Width: > 100, Height: > 100 } ? (size.Width, size.Height) : (FallbackWidth, FallbackHeight);
    }

    private void SendPacket(object packet) => capi.Network.SendPacketClient(packet);
}
