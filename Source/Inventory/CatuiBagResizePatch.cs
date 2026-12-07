using System;
using HarmonyLib;

[HarmonyPatch(typeof(EntityPlayer), "UpdateBagpackSize")]
public static class CatuiBagResizePatch
{
    private static Bag suppressedBag;
    private static bool pending;

    private static void Prefix(EntityPlayer __instance, out Bag __state)
    {
        __state = null;
        if (suppressedBag != null || __instance == null || __instance.bag == null)
            return;
        suppressedBag = __instance.bag;
        pending = false;
        __state = suppressedBag;
    }

    private static Exception Finalizer(Exception __exception, Bag __state)
    {
        if (__state == null || !ReferenceEquals(__state, suppressedBag))
            return __exception;
        suppressedBag = null;
        bool fire = pending;
        pending = false;
        if (fire)
        {
            try
            {
                __state.onBackpackChanged();
            }
            catch (Exception ex)
            {
                Log.Warning("[CATUI][Inventory] Backpack change notify failed: " + ex.Message);
            }
        }
        return __exception;
    }

    public static bool Suppress(Bag bag)
    {
        if (bag == null || !ReferenceEquals(bag, suppressedBag))
            return false;
        pending = true;
        return true;
    }
}

[HarmonyPatch(typeof(Bag), "onSlotChanged")]
public static class CatuiBagSlotChangedPatch
{
    private static bool Prefix(Bag __instance)
    {
        return !CatuiBagResizePatch.Suppress(__instance);
    }
}
