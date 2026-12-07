using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch]
public static class CatuiActiveToolbeltSlotPatch
{
    private static readonly HashSet<XUiC_ItemStack> RegisteredSlots = new HashSet<XUiC_ItemStack>();
    private static readonly List<XUiC_ItemStack> WorkList = new List<XUiC_ItemStack>();
    private static CatuiActiveToolbeltSlotWatcher watcher;
    private static Inventory trackedInventory;
    private static int lastSelectedIndex = -1;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(XUiC_ItemStack), "GetBindingValueInternal")]
    public static bool Prefix(XUiC_ItemStack __instance, string _bindingName, ref string _value, ref bool __result)
    {
        if (_bindingName != "CATUI_activeToolbeltSlot") return true;

        bool active = false;
        try
        {
            if (IsToolbeltSlot(__instance))
            {
                Inventory inventory = GetInventory(__instance);
                int selectedIndex;
                if (inventory != null && TryGetSelectedIndex(inventory, out selectedIndex))
                    active = __instance.SlotNumber == selectedIndex;
            }
        }
        catch (Exception)
        {
            active = false;
        }

        _value = active ? "true" : "false";
        __result = true;
        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(XUiC_ItemStack), "Init")]
    public static void RegisterSlot(XUiC_ItemStack __instance)
    {
        if (!IsToolbeltSlot(__instance)) return;
        RegisteredSlots.Add(__instance);
        if (watcher != null) return;

        GameObject gameObject = new GameObject("CATUI.ActiveToolbeltSlotWatcher");
        UnityEngine.Object.DontDestroyOnLoad(gameObject);
        watcher = gameObject.AddComponent<CatuiActiveToolbeltSlotWatcher>();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(XUiC_ItemStack), "OnOpen")]
    public static void RegisterOpenedSlot(XUiC_ItemStack __instance)
    {
        if (IsToolbeltSlot(__instance)) RegisteredSlots.Add(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(XUiController), "OnClose")]
    public static void UnregisterClosedSlot(XUiController __instance)
    {
        XUiC_ItemStack slot = __instance as XUiC_ItemStack;
        if (slot != null) RegisteredSlots.Remove(slot);
    }

    public static void CheckForSelectionChange()
    {
        if (RegisteredSlots.Count == 0)
        {
            trackedInventory = null;
            lastSelectedIndex = -1;
            return;
        }

        WorkList.Clear();
        WorkList.AddRange(RegisteredSlots);

        Inventory inventory = null;
        foreach (XUiC_ItemStack slot in WorkList)
        {
            if (slot == null || !IsToolbeltSlot(slot)) continue;
            try
            {
                inventory = GetInventory(slot);
                if (inventory != null) break;
            }
            catch (Exception) { }
        }

        int selectedIndex;
        if (inventory == null || !TryGetSelectedIndex(inventory, out selectedIndex)) return;
        if (ReferenceEquals(inventory, trackedInventory) && selectedIndex == lastSelectedIndex) return;

        trackedInventory = inventory;
        lastSelectedIndex = selectedIndex;

        foreach (XUiC_ItemStack slot in WorkList)
        {
            if (slot == null || !IsToolbeltSlot(slot)) continue;
            try
            {
                slot.RefreshBindings();
            }
            catch (Exception)
            {
                RegisteredSlots.Remove(slot);
            }
        }
    }

    private static bool IsToolbeltSlot(XUiC_ItemStack slot)
    {
        if (slot == null || slot.CustomAttributes == null) return false;
        object value;
        return slot.CustomAttributes.TryGetValue("show_slotnum", out value)
            && string.Equals(Convert.ToString(value), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static Inventory GetInventory(XUiC_ItemStack slot)
    {
        if (slot == null || slot.xui == null || slot.xui.playerUI == null)
            return null;
        EntityPlayerLocal player = slot.xui.playerUI.entityPlayer;
        return player == null ? null : player.inventory;
    }

    private static bool TryGetSelectedIndex(Inventory inventory, out int index)
    {
        if (inventory == null)
        {
            index = -1;
            return false;
        }
        index = inventory.holdingItemIdx;
        return true;
    }
}

public sealed class CatuiActiveToolbeltSlotWatcher : MonoBehaviour
{
    private void Update()
    {
        CatuiActiveToolbeltSlotPatch.CheckForSelectionChange();
    }
}
