using System;
using System.IO;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;

public static class CatuiUiStyle
{
    private const string TAG = "[CATUI][UiStyle]";
    private const string SettingName = "CATUI_UseDefaultUI";

    private static bool loaded;
    private static bool useDefault;

    public static bool UseDefault
    {
        get
        {
            if (!loaded)
            {
                useDefault = ReadBool(SettingName, false);
                loaded = true;
                Log.Out("{0} UI style = {1}", TAG, useDefault ? "Default" : "CATUI");
            }
            return useDefault;
        }
    }

    public static bool ThemeEnabled
    {
        get { return !UseDefault; }
    }

    private static bool ReadBool(string name, bool fallback)
    {
        string value = ReadFromGearsSave(name) ?? ReadFromModFile(name);
        if (string.IsNullOrEmpty(value))
            return fallback;
        switch (value.Trim().ToLowerInvariant())
        {
            case "true":
            case "on":
            case "1":
                return true;
            case "false":
            case "off":
            case "0":
                return false;
            default:
                return fallback;
        }
    }

    private static string ReadFromGearsSave(string name)
    {
        string path = CatuiSettings.GearsSavedSettingsFilePath;
        if (!File.Exists(path))
            return null;
        try
        {
            XElement root = XElement.Load(path);
            foreach (XElement modElement in root.Elements("Mod"))
            {
                string modName = modElement.Attribute("name")?.Value;
                if (modName == null || !modName.StartsWith("CATUI", StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (XElement setting in modElement.Descendants())
                {
                    if (setting.Attribute("name")?.Value == name)
                        return setting.Attribute("value")?.Value;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warning("{0} Failed to read Gears save: {1}", TAG, ex.Message);
        }
        return null;
    }

    private static string ReadFromModFile(string name)
    {
        string path = Path.Combine(Path.GetDirectoryName(typeof(CatuiUiStyle).Assembly.Location), "ModSettings.xml");
        if (!File.Exists(path))
            return null;
        try
        {
            foreach (XElement setting in XElement.Load(path).Descendants())
            {
                if (setting.Attribute("name")?.Value == name)
                    return setting.Attribute("value")?.Value ?? setting.Attribute("defaultValue")?.Value;
            }
        }
        catch (Exception ex)
        {
            Log.Warning("{0} Failed to read ModSettings.xml: {1}", TAG, ex.Message);
        }
        return null;
    }
}

[HarmonyPatch(typeof(XmlPatchConditionEvaluator), "NCalcEvaluateFunction")]
public static class CatuiUiStyleConditionPatch
{
    private static PropertyInfo resultProperty;

    private static bool Prefix(string _name, object _args)
    {
        if (_args == null)
            return true;
        bool theme = string.Equals(_name, "catui_theme", StringComparison.OrdinalIgnoreCase);
        bool large = string.Equals(_name, "catui_large_backpack", StringComparison.OrdinalIgnoreCase);
        bool widthwise = string.Equals(_name, "catui_widthwise", StringComparison.OrdinalIgnoreCase);
        if (!theme && !large && !widthwise)
            return true;
        if (resultProperty == null)
            resultProperty = AccessTools.Property(_args.GetType(), "Result");
        if (resultProperty == null)
            return true;
        resultProperty.SetValue(_args, theme ? CatuiUiStyle.ThemeEnabled : widthwise ? CatuiInventoryCellSizePatch.WidthwiseLayoutActive : CatuiInventoryCellSizePatch.LargeLayoutActive);
        return false;
    }
}
