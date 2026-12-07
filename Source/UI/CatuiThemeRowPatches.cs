using HarmonyLib;
using UnityEngine;

public static class CatuiTraderItemColors
{
    public static readonly Color32 Normal = new Color32(25, 25, 25, 190);
    public static readonly Color32 Hover = new Color32(45, 45, 45, 220);

    public static void Apply(XUiC_TraderItemEntry entry)
    {
        if (entry == null || entry.background == null || CatuiUiStyle.UseDefault || entry.IsSelected)
            return;
        entry.background.Color = entry.isHovered && entry.Item != null ? Hover : Normal;
    }
}

[HarmonyPatch(typeof(XUiC_TraderItemEntry), "OnHovered")]
public static class CatuiTraderItemHoverPatch
{
    private static void Postfix(XUiC_TraderItemEntry __instance)
    {
        CatuiTraderItemColors.Apply(__instance);
    }
}

[HarmonyPatch(typeof(XUiC_TraderItemEntry), "SelectedChanged")]
public static class CatuiTraderItemSelectPatch
{
    private static void Postfix(XUiC_TraderItemEntry __instance)
    {
        CatuiTraderItemColors.Apply(__instance);
    }
}

[HarmonyPatch(typeof(XUiC_TraderItemEntry), "set_Item")]
public static class CatuiTraderItemSetPatch
{
    private static void Postfix(XUiC_TraderItemEntry __instance)
    {
        CatuiTraderItemColors.Apply(__instance);
    }
}

public static class CatuiQuestRewardRowColors
{
    public static void Apply(XUiC_QuestTurnInEntry entry)
    {
        if (entry == null)
            return;
        CatuiWaypointRowColors.Apply(entry.background, entry.IsSelected, entry.isHovered && entry.reward != null);
    }
}

[HarmonyPatch(typeof(XUiC_QuestTurnInEntry), "OnHovered")]
public static class CatuiQuestRewardHoverPatch
{
    private static void Postfix(XUiC_QuestTurnInEntry __instance)
    {
        CatuiQuestRewardRowColors.Apply(__instance);
    }
}

[HarmonyPatch(typeof(XUiC_QuestTurnInEntry), "RefreshBackground")]
public static class CatuiQuestRewardRefreshPatch
{
    private static void Postfix(XUiC_QuestTurnInEntry __instance)
    {
        CatuiQuestRewardRowColors.Apply(__instance);
    }
}

[HarmonyPatch(typeof(XUiC_QuestTurnInEntry), "set_Reward")]
public static class CatuiQuestRewardSetPatch
{
    private static void Postfix(XUiC_QuestTurnInEntry __instance)
    {
        CatuiQuestRewardRowColors.Apply(__instance);
    }
}

[HarmonyPatch(typeof(XUiC_QuestTurnInEntry), "SetBaseReward")]
public static class CatuiQuestRewardBasePatch
{
    private static void Postfix(XUiC_QuestTurnInEntry __instance)
    {
        CatuiQuestRewardRowColors.Apply(__instance);
    }
}

[HarmonyPatch(typeof(XUiC_MapPopupEntry), "OnHovered")]
public static class CatuiMapPopupEntryHoverPatch
{
    private static void Postfix(XUiC_MapPopupEntry __instance, bool _isOver)
    {
        if (_isOver || __instance == null)
            return;
        XUiController child = __instance.GetChildById("background");
        CatuiWaypointRowColors.Apply(child != null ? child.ViewComponent as XUiV_Sprite : null, false, false);
    }
}

[HarmonyPatch(typeof(XUiC_MapSubPopupEntry), "select")]
public static class CatuiMapSubPopupEntrySelectPatch
{
    private static void Postfix(XUiC_MapSubPopupEntry __instance, bool _bSelect)
    {
        if (_bSelect || __instance == null)
            return;
        CatuiWaypointRowColors.Apply(__instance.ViewComponent as XUiV_Sprite, false, false);
    }
}
