using HarmonyLib;
using UnityEngine;

public static class CatuiWaypointRowColors
{
    public static readonly Color32 Row = new Color32(30, 30, 30, 255);
    public static readonly Color32 Hover = new Color32(55, 55, 55, 255);

    public static void Apply(XUiV_Sprite background, bool selected, bool hover)
    {
        if (background == null || selected || CatuiUiStyle.UseDefault)
            return;
        background.Color = hover ? Hover : Row;
    }
}

[HarmonyPatch(typeof(XUiC_MapWaypointListEntry), "updateSelected")]
public static class CatuiWaypointRowPatch
{
    private static readonly AccessTools.FieldRef<XUiC_MapWaypointListEntry, XUiV_Sprite> BackgroundRef =
        AccessTools.FieldRefAccess<XUiC_MapWaypointListEntry, XUiV_Sprite>("Background");
    private static readonly AccessTools.FieldRef<XUiC_MapWaypointListEntry, bool> SelectedRef =
        AccessTools.FieldRefAccess<XUiC_MapWaypointListEntry, bool>("m_bSelected");

    private static void Postfix(XUiC_MapWaypointListEntry __instance, bool _bHover)
    {
        CatuiWaypointRowColors.Apply(BackgroundRef(__instance), SelectedRef(__instance), _bHover);
    }
}

[HarmonyPatch(typeof(XUiC_MapInvitesListEntry), "updateSelected")]
public static class CatuiInviteRowPatch
{
    private static readonly AccessTools.FieldRef<XUiC_MapInvitesListEntry, XUiV_Sprite> BackgroundRef =
        AccessTools.FieldRefAccess<XUiC_MapInvitesListEntry, XUiV_Sprite>("Background");
    private static readonly AccessTools.FieldRef<XUiC_MapInvitesListEntry, bool> SelectedRef =
        AccessTools.FieldRefAccess<XUiC_MapInvitesListEntry, bool>("m_bSelected");

    private static void Postfix(XUiC_MapInvitesListEntry __instance, bool _bHover)
    {
        CatuiWaypointRowColors.Apply(BackgroundRef(__instance), SelectedRef(__instance), _bHover);
    }
}

[HarmonyPatch(typeof(XUiC_ActiveBuffEntry), "OnHovered")]
public static class CatuiActiveBuffRowHoverPatch
{
    private static void Postfix(XUiC_ActiveBuffEntry __instance, bool _isOver)
    {
        if (__instance == null)
            return;
        CatuiWaypointRowColors.Apply(__instance.background, __instance.IsSelected, _isOver);
    }
}

[HarmonyPatch(typeof(XUiC_ActiveBuffEntry), "SelectedChanged")]
public static class CatuiActiveBuffRowSelectPatch
{
    private static void Postfix(XUiC_ActiveBuffEntry __instance, bool isSelected)
    {
        if (__instance == null)
            return;
        CatuiWaypointRowColors.Apply(__instance.background, isSelected, false);
    }
}
