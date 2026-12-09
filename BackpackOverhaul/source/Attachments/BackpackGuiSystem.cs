using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace BackpackOverhaul.Attachments;

/// <summary>
/// Client side. Sets up the dialog changes of this mod and builds the dialogs again when the worn bags change.
/// </summary>
public sealed class BackpackGuiSystem : ModSystem
{
    private ICoreClientAPI? _capi;
    private BackpackBaseTab? _tab;
    private string? _layoutSignature;

    public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

    public override void StartClientSide(ICoreClientAPI api)
    {
        _capi = api;
        _tab = new BackpackBaseTab(api);
        _tab.TryRegister();
        // The character dialog may not exist yet at this point.
        api.Event.LevelFinalize += _tab.TryRegister;
        InventoryDialogPatch.Enable(api);
    }

    public override void Dispose()
    {
        if (_capi != null) InventoryDialogPatch.Disable();
    }

    /// <summary>
    /// Called after a slot of a player's backpack inventory changed.
    /// </summary>
    public void OnBackpackModified(IPlayer player, IInventory backpack)
    {
        if (_capi == null || player.PlayerUID != _capi.World?.Player?.PlayerUID) return;
        // The dialogs are only built again when the set of slots changed, not on every item that is moved.
        string signature = SlotGroups.LayoutSignature(backpack);
        if (signature == _layoutSignature) return;
        _layoutSignature = signature;
        _tab?.OnLayoutChanged();
        InventoryDialogPatch.RequestRecompose();
    }
}
