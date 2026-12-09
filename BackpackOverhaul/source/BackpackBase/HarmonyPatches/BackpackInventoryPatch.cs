using BackpackOverhaul.Attachments;
using HarmonyLib;
using JetBrains.Annotations;
using Vintagestory.API.Common;
using Vintagestory.Common;

namespace BackpackOverhaul.BackpackBase.HarmonyPatches;

    
    [HarmonyPatch(typeof(InventoryPlayerBackpacks), nameof(InventoryPlayerBackpacks.OnItemSlotModified))]
    public static class BackpackInventoryPatch
    {
        [UsedImplicitly]
        // ReSharper disable once InconsistentNaming
        public static void Postfix(InventoryPlayerBackpacks __instance, ItemSlot slot)
        {
            __instance.Player?.Entity?.MarkShapeModified();
        }
    }
