using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.Common;

namespace BackpackOverhaul.Attachments;

/// <summary>
/// Sent to a player when the set of attachments in the backpack bases they wear changed.
/// </summary>
[ProtoContract]
public sealed class AttachmentLayoutPacket
{
    /// <summary>Slot ids, in the backpack inventory, of the backpack base slots that hold an attachment.</summary>
    [ProtoMember(1)] public int[]? ParentSlotIds;

    /// <summary>The serialized attachment item stacks, in the order of <see cref="ParentSlotIds"/>.</summary>
    [ProtoMember(2)] public List<byte[]>? Stacks;
}

/// <summary>
/// Owns the <see cref="AttachmentInventory"/> of every player and keeps server and client in step.
/// </summary>
public sealed class AttachmentModSystem : ModSystem
{
    private const string ChannelName = "backpackoverhaul-attachments";

    private readonly Dictionary<string, AttachmentInventory> _serverInventories = new();
    private ICoreServerAPI? _sapi;
    private IServerNetworkChannel? _serverChannel;

    private ICoreClientAPI? _capi;
    private AttachmentLayoutPacket? _pendingPacket;
    private AttachmentTab? _tab;

    /// <summary>Client side: the attachment inventory of the local player. Null until the server sent the first layout.</summary>
    public AttachmentInventory? ClientInventory { get; private set; }

    public override void Start(ICoreAPI api)
    {
        api.Network.RegisterChannel(ChannelName).RegisterMessageType<AttachmentLayoutPacket>();
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        _sapi = api;
        _serverChannel = api.Network.GetChannel(ChannelName);
        api.Event.PlayerNowPlaying += OnPlayerNowPlaying;
        api.Event.PlayerDisconnect += player => _serverInventories.Remove(player.PlayerUID);
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        _capi = api;
        api.Network.GetChannel(ChannelName).SetMessageHandler<AttachmentLayoutPacket>(OnLayoutPacket);
        _tab = new AttachmentTab(api, this);
        api.Event.LevelFinalize += OnLevelFinalize;
        _tab.TryRegister();
    }

    /// <summary>
    /// Called on the server after a slot of a player's backpack inventory changed.
    /// </summary>
    public void OnBackpackModified(IPlayer player)
    {
        if (player is not IServerPlayer serverPlayer) return;
        if (!_serverInventories.TryGetValue(player.PlayerUID, out AttachmentInventory? inventory)) return;
        if (!inventory.Refresh()) return;

        SendLayout(serverPlayer, inventory);
        // The game only tells other players about a changed bag slot. An attachment sits in a content slot,
        // so other players would keep rendering the old backpack shape without this.
        serverPlayer.BroadcastPlayerData();
    }

    private void OnPlayerNowPlaying(IServerPlayer player)
    {
        AttachmentInventory inventory = new(_sapi!, player);
        _serverInventories[player.PlayerUID] = inventory;
        // The inventory stays open as long as the player is online. The game only accepts slot changes from a player
        // for inventories that this player has opened.
        player.InventoryManager.OpenInventory(inventory.Inventory);
        inventory.Refresh();
        SendLayout(player, inventory);
    }

    private void SendLayout(IServerPlayer player, AttachmentInventory inventory)
    {
        AttachmentLayoutPacket packet = new()
        {
            ParentSlotIds = inventory.Groups.Select(group => group.ParentSlotId).ToArray(),
            Stacks = inventory.Groups.Select(group => group.Stack.ToBytes()).ToList()
        };
        _serverChannel!.SendPacket(packet, player);
    }

    private void OnLayoutPacket(AttachmentLayoutPacket packet)
    {
        if (_capi?.World?.Player?.InventoryManager == null)
        {
            // The local player does not exist yet. OnLevelFinalize applies the packet.
            _pendingPacket = packet;
            return;
        }
        ApplyLayout(packet);
    }

    private void OnLevelFinalize()
    {
        _tab?.TryRegister();
        if (_pendingPacket == null || _capi?.World?.Player?.InventoryManager == null) return;
        ApplyLayout(_pendingPacket);
        _pendingPacket = null;
    }

    private void ApplyLayout(AttachmentLayoutPacket packet)
    {
        IClientPlayer player = _capi!.World.Player;
        List<(int, ItemStack)> attachments = [];
        int count = Math.Min(packet.ParentSlotIds?.Length ?? 0, packet.Stacks?.Count ?? 0);
        for (int i = 0; i < count; i++)
        {
            ItemStack stack = new(packet.Stacks![i]);
            if (!stack.ResolveBlockOrItem(_capi.World)) continue;
            attachments.Add((packet.ParentSlotIds![i], stack));
        }

        if (ClientInventory == null)
        {
            ClientInventory = new AttachmentInventory(_capi, player);
            ClientInventory.Load(attachments);
            // Registers the inventory with the local player, so that slot updates from the server reach it.
            player.InventoryManager.OpenInventory(ClientInventory.Inventory);
        }
        else
        {
            ClientInventory.Load(attachments);
        }

        player.Entity?.MarkShapeModified();
        _tab?.OnLayoutChanged();
    }

    /// <summary>
    /// Finds this mod system from a backpack inventory. Used by the Harmony patch, which has no other way to reach it.
    /// </summary>
    public static AttachmentModSystem? Get(InventoryPlayerBackpacks inventory)
    {
        return inventory.Api?.ModLoader.GetModSystem<AttachmentModSystem>();
    }
}
