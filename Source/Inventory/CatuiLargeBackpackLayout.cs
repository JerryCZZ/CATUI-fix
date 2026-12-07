using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch(typeof(XUi), "calculateWindowGroupLayout")]
public static class CatuiLargeBackpackCenterPatch
{
    private static bool warned;

    public static void Postfix(XUi __instance)
    {
        if (!CatuiInventoryCellSizePatch.LargeLayoutActive || __instance == null)
            return;
        CatuiLargeBackpackInfoPlacement.Apply(__instance);
        try
        {
            if (!IsBackpackOpen(__instance))
                return;
            Transform root = __instance.stackPanelRoot;
            List<XUi.StackPanel> panels = __instance.StackPanels == null ? null : __instance.StackPanels.list;
            if (root == null || panels == null || panels.Count < 2)
                return;
            XUi.StackPanel center = panels[1];
            Transform centerTransform = center == null ? null : center.Transform;
            float width = center == null ? 0f : center.Size.x;
            if (centerTransform == null || width <= 0f)
                return;
            Vector3 position = root.localPosition;
            float scale = root.localScale.x;
            float x = -(centerTransform.localPosition.x + width * 0.5f) * scale;
            root.localPosition = new Vector3(ClampToScreen(__instance, panels, x, scale), position.y, position.z);
        }
        catch (Exception ex)
        {
            if (!warned)
            {
                warned = true;
                Log.Warning("[CATUI][Inventory] Centering skipped: " + ex.Message);
            }
        }
    }

    private static float ClampToScreen(XUi _xui, List<XUi.StackPanel> _panels, float _x, float _scale)
    {
        float min = float.MaxValue;
        float max = float.MinValue;
        foreach (XUi.StackPanel panel in _panels)
        {
            if (panel == null || panel.Transform == null || panel.Size.x <= 0)
                continue;
            float left = panel.Transform.localPosition.x;
            min = Mathf.Min(min, left);
            max = Mathf.Max(max, left + panel.Size.x);
        }
        if (min > max)
            return _x;
        float half = _xui.GetXUiScreenSize().x * 0.5f;
        if (half <= 0f)
            return _x;
        if ((max - min) * _scale > half * 2f)
            return -(min + max) * 0.5f * _scale;
        float leftEdge = _x + min * _scale;
        float rightEdge = _x + max * _scale;
        if (leftEdge < -half)
            return _x - half - leftEdge;
        if (rightEdge > half)
            return _x - (rightEdge - half);
        return _x;
    }

    private static bool IsBackpackOpen(XUi _xui)
    {
        GUIWindowManager windowManager = _xui.playerUI == null ? null : _xui.playerUI.windowManager;
        return windowManager != null && windowManager.IsWindowOpen("backpack");
    }
}

public static class CatuiLargeBackpackRelayout
{
    private static bool warned;

    public static void Request(XUiController _controller)
    {
        if (!CatuiInventoryCellSizePatch.LargeLayoutActive || _controller == null)
            return;
        try
        {
            XUi xui = _controller.xui;
            XUiWindowGroup group = _controller.WindowGroup;
            if (xui == null || group == null)
                return;
            xui.RecenterWindowGroup(group, false);
        }
        catch (Exception ex)
        {
            if (!warned)
            {
                warned = true;
                Log.Warning("[CATUI][Inventory] Relayout skipped: " + ex.Message);
            }
        }
    }
}

[HarmonyPatch]
public static class CatuiLargeBackpackCraftingInfoOpenPatch
{
    public static bool Prepare()
    {
        return AccessTools.Method("XUiC_CraftingInfoWindow:OnOpen") != null;
    }

    public static MethodBase TargetMethod()
    {
        return AccessTools.Method("XUiC_CraftingInfoWindow:OnOpen");
    }

    public static void Postfix(XUiController __instance)
    {
        CatuiLargeBackpackRelayout.Request(__instance);
    }
}

[HarmonyPatch]
public static class CatuiLargeBackpackCraftingInfoClosePatch
{
    public static bool Prepare()
    {
        return AccessTools.Method("XUiC_CraftingInfoWindow:OnClose") != null;
    }

    public static MethodBase TargetMethod()
    {
        return AccessTools.Method("XUiC_CraftingInfoWindow:OnClose");
    }

    public static void Postfix(XUiController __instance)
    {
        CatuiLargeBackpackRelayout.Request(__instance);
    }
}

[HarmonyPatch(typeof(XUiController), "OnOpen")]
public static class CatuiLargeBackpackInfoOpenPatch
{
    public static void Postfix(XUiController __instance)
    {
        if (!CatuiInventoryCellSizePatch.LargeLayoutActive)
            return;
        if (CatuiLargeBackpackInfoWindows.IsInfoWindow(__instance))
            CatuiLargeBackpackRelayout.Request(__instance);
    }
}

[HarmonyPatch(typeof(XUiController), "OnClose")]
public static class CatuiLargeBackpackInfoClosePatch
{
    public static void Postfix(XUiController __instance)
    {
        if (!CatuiInventoryCellSizePatch.LargeLayoutActive)
            return;
        if (CatuiLargeBackpackInfoWindows.IsInfoWindow(__instance))
            CatuiLargeBackpackRelayout.Request(__instance);
    }
}

public static class CatuiLargeBackpackInfoWindows
{
    public static bool IsInfoWindow(XUiController _controller)
    {
        if (_controller == null)
            return false;
        return _controller is XUiC_ItemInfoWindow || _controller is XUiC_BuffInfoWindow || _controller is XUiC_EmptyInfoWindow;
    }
}

public static class CatuiLargeBackpackInfoPlacement
{
    private static readonly HashSet<string> InfoWindows = new HashSet<string>
    {
        "craftingInfoPanel", "itemInfoPanel", "emptyInfoPanel", "buffInfoPanel"
    };
    private static bool warned;

    public static void Apply(XUi _xui)
    {
        try
        {
            List<XUi.StackPanel> panels = _xui.StackPanels == null ? null : _xui.StackPanels.list;
            if (panels == null || panels.Count < 3)
                return;
            Transform right = panels[2] == null ? null : panels[2].Transform;
            List<XUiWindowGroup> groups = _xui.WindowGroups;
            if (right == null || groups == null)
                return;

            var info = new List<XUiView>();
            bool found = false;
            float bottom = 0f;
            int padding = 0;
            foreach (XUiWindowGroup group in groups)
            {
                XUiController controller = group == null ? null : group.Controller;
                if (controller == null || controller.Children == null)
                    continue;
                foreach (XUiController child in controller.Children)
                {
                    XUiView view = child == null ? null : child.ViewComponent;
                    Transform transform = view == null ? null : view.UiTransform;
                    if (transform == null || transform.parent != right)
                        continue;
                    if (InfoWindows.Contains(view.ID))
                    {
                        info.Add(view);
                        continue;
                    }
                    if (!view.IsActiveInHierarchy)
                        continue;
                    float windowBottom = transform.localPosition.y - view.Size.y;
                    if (!found || windowBottom < bottom)
                    {
                        bottom = windowBottom;
                        padding = group.StackPanelPadding;
                    }
                    found = true;
                }
            }
            if (info.Count == 0)
                return;

            int y = found ? Mathf.RoundToInt(bottom) - padding : 0;
            foreach (XUiView view in info)
            {
                Vector3 position = view.UiTransform.localPosition;
                view.UiTransform.localPosition = new Vector3(position.x, y, position.z);
                view.Position = new Vector2i(view.Position.x, y);
            }
        }
        catch (Exception ex)
        {
            if (!warned)
            {
                warned = true;
                Log.Warning("[CATUI][Inventory] Info panel placement skipped: " + ex.Message);
            }
        }
    }
}