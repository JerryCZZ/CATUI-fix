using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

public static class CatuiVanillaQualityColors
{
    private const string SettingName = "CATUI_VanillaQualityColors";
    private static bool enabled;
    private static bool initialized;

    public static bool Enabled { get { return enabled; } }

    public static void Initialize()
    {
        if (initialized) return;
        initialized = true;

        CatuiLiveSettings.RegisterSetting(SettingName, "false", "General", "General");
        enabled = CatuiLiveSettings.GetBool(SettingName, false);
        CatuiLiveSettings.Subscribe(SettingName, OnSettingChanged, false);
        Log.Out("[CATUI][Quality] Vanilla Quality Colors=" + enabled);
    }

    public static bool TryGetColor(int quality, out Color32 color)
    {
        if (enabled)
        {
            switch (quality)
            {
                case 1: color = new Color32(128, 128, 128, 255); return true;
                case 2: color = new Color32(207, 127, 41, 255); return true;
                case 3: color = new Color32(162, 164, 27, 255); return true;
                case 4: color = new Color32(66, 194, 52, 255); return true;
                case 5: color = new Color32(49, 93, 206, 255); return true;
                case 6: color = new Color32(164, 42, 204, 255); return true;
            }
        }
        else
        {
            switch (quality)
            {
                case 1: color = new Color32(255, 255, 255, 255); return true;
                case 2: color = new Color32(0, 255, 0, 255); return true;
                case 3: color = new Color32(0, 102, 255, 255); return true;
                case 4: color = new Color32(221, 0, 255, 255); return true;
                case 5: color = new Color32(255, 187, 0, 255); return true;
                case 6: color = new Color32(255, 0, 0, 255); return true;
            }
        }
        color = default(Color32);
        return false;
    }

    public static string GetDisplayColor(object quality, object originalColor)
    {
        int level;
        string raw = quality == null ? "" : quality.ToString().Trim();
        if (!int.TryParse(raw, out level))
        {
            int digits = 0;
            while (digits < raw.Length && char.IsDigit(raw[digits])) digits++;
            if (digits == 0 || !int.TryParse(raw.Substring(0, digits), out level))
                return originalColor == null ? "255,255,255,255" : originalColor.ToString();
        }

        Color32 color;
        if (!TryGetColor(level, out color))
            return originalColor == null ? "255,255,255,255" : originalColor.ToString();

        return color.r + "," + color.g + "," + color.b + "," + color.a;
    }

    private static void OnSettingChanged(string value)
    {
        bool next = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(value, "on", StringComparison.OrdinalIgnoreCase) || value == "1";
        if (enabled == next) return;

        enabled = next;
        XUiC_ItemStackPatch.RefreshQualityBindings();
        Log.Out("[CATUI][Quality] Vanilla Quality Colors=" + enabled);
    }
}

[HarmonyPatch]
public static class CatuiVanillaQualityColor32Patch
{
    private static MethodInfo GetMethod()
    {
        return AccessTools.Method(typeof(QualityInfo), "GetQualityColor", new[] { typeof(int) });
    }

    private static bool Prepare()
    {
        MethodInfo method = GetMethod();
        return method != null && method.ReturnType == typeof(Color32);
    }

    private static MethodBase TargetMethod()
    {
        return GetMethod();
    }

    [HarmonyPostfix]
    private static void Postfix(int __0, ref Color32 __result)
    {
        if (!CatuiVanillaQualityColors.Enabled) return;
        Color32 vanilla;
        if (CatuiVanillaQualityColors.TryGetColor(__0, out vanilla)) __result = vanilla;
    }
}

[HarmonyPatch]
public static class CatuiVanillaQualityColorPatch
{
    private static MethodInfo GetMethod()
    {
        return AccessTools.Method(typeof(QualityInfo), "GetQualityColor", new[] { typeof(int) });
    }

    private static bool Prepare()
    {
        MethodInfo method = GetMethod();
        return method != null && method.ReturnType == typeof(Color);
    }

    private static MethodBase TargetMethod()
    {
        return GetMethod();
    }

    [HarmonyPostfix]
    private static void Postfix(int __0, ref Color __result)
    {
        if (!CatuiVanillaQualityColors.Enabled) return;
        Color32 vanilla;
        if (CatuiVanillaQualityColors.TryGetColor(__0, out vanilla)) __result = vanilla;
    }
}
