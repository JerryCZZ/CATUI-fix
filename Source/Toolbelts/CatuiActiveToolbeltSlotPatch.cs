using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch]
public static class CatuiActiveToolbeltSlotPatch
{
    private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string[] SelectedIndexMembers =
    {
        "holdingItemIdx", "HoldingItemIdx", "holdingItemIndex", "HoldingItemIndex",
        "selectedSlot", "SelectedSlot"
    };

    private static readonly HashSet<XUiC_ItemStack> RegisteredSlots = new HashSet<XUiC_ItemStack>();
    private static readonly List<XUiC_ItemStack> WorkList = new List<XUiC_ItemStack>();
    private static CatuiActiveToolbeltSlotWatcher watcher;
    private static object trackedInventory;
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
                object inventory = GetInventory(__instance);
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
    [HarmonyPatch(typeof(XUiController), "OnOpen")]
    public static void RegisterOpenedSlot(XUiController __instance)
    {
        XUiC_ItemStack slot = __instance as XUiC_ItemStack;
        if (slot != null && IsToolbeltSlot(slot)) RegisteredSlots.Add(slot);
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

        object inventory = null;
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

    private static object GetInventory(XUiC_ItemStack slot)
    {
        object player = slot.xui.playerUI.entityPlayer;
        return GetMember(player, "inventory") ?? GetMember(player, "Inventory");
    }

    private static bool TryGetSelectedIndex(object inventory, out int index)
    {
        foreach (string name in SelectedIndexMembers)
        {
            object value = GetMember(inventory, name);
            if (value == null) continue;
            try
            {
                index = Convert.ToInt32(value);
                return true;
            }
            catch (Exception) { }
        }
        foreach (string name in new[] { "GetHoldingItemIdx", "GetHoldingItemIndex" })
        {
            MethodInfo method = inventory.GetType().GetMethod(name, Flags, null, Type.EmptyTypes, null);
            if (method == null) continue;
            try
            {
                index = Convert.ToInt32(method.Invoke(inventory, null));
                return true;
            }
            catch (Exception) { }
        }
        index = -1;
        return false;
    }

    private static object GetMember(object target, string name)
    {
        if (target == null) return null;
        Type type = target.GetType();
        FieldInfo field = type.GetField(name, Flags);
        if (field != null) return field.GetValue(target);
        PropertyInfo property = type.GetProperty(name, Flags);
        if (property != null && property.GetIndexParameters().Length == 0) return property.GetValue(target, null);
        return null;
    }
}

public sealed class CatuiActiveToolbeltSlotWatcher : MonoBehaviour
{
    private void Update()
    {
        CatuiActiveToolbeltSlotPatch.CheckForSelectionChange();
    }
}
