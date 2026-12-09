using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace BackpackOverhaul.Attachments;

/// <summary>
/// The "Backpack" tab of the character dialog. It shows the content slots of every worn backpack base, which are the
/// slots that attachments are put into. The inventory dialog hides these slots (see <see cref="InventoryDialogPatch"/>).
/// </summary>
public sealed class BackpackBaseTab(ICoreClientAPI capi)
{
    private const string ComposerKey = "playercharacter";
    private const string ScrollbarKey = "backpackoverhaul-backpack-scrollbar";
    private const string GridKeyPrefix = "backpackoverhaul-backpack-";
    private const double TopOffset = 25;
    private const double ScrollbarWidth = 20;
    private const double FallbackWidth = 385;
    private const double FallbackHeight = 300;

    private GuiDialogCharacterBase? _dialog;
    private int _tabIndex = -1;
    private bool _active;
    private ElementBounds? _contentBounds;
    private int _groupCount;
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
        found.Tabs.Add(new GuiTab { Name = Lang.Get("backpackoverhaul:charactertab-backpack"), DataInt = _tabIndex });
        found.RenderTabHandlers.Add(Compose);
        found.TabClicked += index => _active = index == _tabIndex;
        found.ComposeExtraGuis += OnComposed;
        found.OnClosed += OnClosed;
    }

    /// <summary>
    /// Rebuilds the tab if it is visible. Called when the worn bags changed, which changes the slots to show.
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
        _groupCount = 0;

        IInventory? backpack = capi.World.Player.InventoryManager.GetOwnInventory("backpack");
        List<SlotGroup> groups = backpack == null ? [] : SlotGroups.BackpackBaseGroups(backpack);
        if (groups.Count == 0)
        {
            composer.AddStaticText(Lang.Get("backpackoverhaul:backpack-none"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, TopOffset, width, 40));
            return;
        }

        double gridWidth = width - ScrollbarWidth - 5;
        int columns = Math.Max(1, (int)(gridWidth / SlotGroups.SlotPitch));
        _clipHeight = height - TopOffset;

        ElementBounds clipBounds = ElementBounds.Fixed(0, TopOffset, gridWidth, _clipHeight);
        // All titles and slot grids are children of these bounds. Scrolling moves only these bounds.
        // The bounds are relative to the clip area, because the clip area is the parent of everything inside it.
        ElementBounds contentBounds = ElementBounds.Fixed(0, 0, gridWidth, 0);
        ElementBounds scrollbarBounds = ElementBounds.Fixed(gridWidth + 5, TopOffset, ScrollbarWidth, _clipHeight);

        composer.BeginClip(clipBounds).BeginChildElements(contentBounds);
        _contentHeight = SlotGroups.Compose(composer, groups, columns, gridWidth, SendPacket, GridKeyPrefix);
        composer.EndChildElements().EndClip();
        composer.AddVerticalScrollbar(OnScroll, scrollbarBounds, ScrollbarKey);

        contentBounds.fixedHeight = _contentHeight;
        _contentBounds = contentBounds;
        _groupCount = groups.Count;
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
        _contentBounds.fixedY = -value;
        _contentBounds.CalcWorldBounds();
    }

    private void OnClosed()
    {
        if (_active) SlotGroups.NotifyClosed(_dialog?.Composers[ComposerKey], _groupCount, GridKeyPrefix, capi);
        // The dialog returns to its first tab when it is closed.
        _active = false;
    }

    private (double Width, double Height) GetTabSize()
    {
        // The dialog gives every tab the size of its first tab, but does not expose that size.
        Size2d? size = _dialog == null ? null : Traverse.Create(_dialog).Field("mainTabInnerSize").GetValue() as Size2d;
        return size is { Width: > 100, Height: > 100 } ? (size.Width, size.Height) : (FallbackWidth, FallbackHeight);
    }

    private void SendPacket(object packet) => capi.Network.SendPacketClient(packet);
}
