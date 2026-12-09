using HarmonyLib;
using JetBrains.Annotations;
using PlayerInventoryLib;
using Vintagestory.API.Common;

namespace BackpackOverhaul.BackpackBase.HarmonyPatches;

    
    [HarmonyPatch(typeof(BackpackInventory), "OnItemSlotModified")]
    public static class BackpackInventoryPatch
    {
        [UsedImplicitly]
        // ReSharper disable once InconsistentNaming
        public static void Postfix(BackpackInventory __instance, ItemSlot slot)
        {
            __instance.Player?.Entity?.MarkShapeModified();
        }
    }
