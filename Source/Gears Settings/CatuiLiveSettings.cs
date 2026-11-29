using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Xml.Linq;
using UnityEngine;
using HarmonyLib;

[HarmonyPatch(typeof(XUiUpdater), "Update")]
public static class CatuiLiveSettingsUpdatePatch
{
    [HarmonyPostfix]
    public static void Postfix() { CatuiLiveSettings.Tick(); }
}

public static class CatuiLiveSettings
{
    private const string Prefix = "[CATUI][LiveSettings]";
    private static readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, List<Action<string>>> Listeners = new Dictionary<string, List<Action<string>>>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string[]> SettingLocations = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, object> GearsHandlers = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    private static readonly string[] UiKeys =
    {
        "CATUI_UI_LocationText", "CATUI_UI_ActiveChallenges", "CATUI_UI_ActiveItemName",
        "CATUI_UI_GameStage", "CATUI_UI_LootStage", "CATUI_UI_Temperature",
        "CATUI_UI_PlayerSpeed", "CATUI_UI_SkillPoints", "CATUI_UI_ZombieKills", "CATUI_UI_TimeDay",
        "CATUI_UI_AirDropTimer", "CATUI_UI_TraderBuying", "CATUI_UI_TraderSelling"
    };
    private static float nextPoll;
    private static float nextConnection;
    private static bool initialized;
    private static DateTime lastWriteUtc;
    private static long lastLength = -1;
    private static bool seenFile;

    public static void Initialize()
    {
        if (initialized) return;
        initialized = true;
        foreach (string key in UiKeys)
        {
            Values[key] = "true";
            SettingLocations[key] = new[] { "UIParts", "UIParts" };
        }
        ReloadDefaults();
        ReloadSaved();
        Log.Out(Prefix + " Initialized; reusable live setting callbacks available.");
    }

    public static void RegisterSetting(string name, string defaultValue, string tab = null, string category = null)
    {
        if (string.IsNullOrEmpty(name)) return;
        Initialize();
        if (!Values.ContainsKey(name)) Values[name] = defaultValue ?? string.Empty;
        if (!string.IsNullOrEmpty(tab) && !string.IsNullOrEmpty(category))
            SettingLocations[name] = new[] { tab, category };
        ReloadSaved();
        nextConnection = 0f;
    }

    public static bool GetBool(string name, bool fallback = true)
    {
        string value;
        if (!Values.TryGetValue(name, out value)) return fallback;
        return !(value.Equals("off", StringComparison.OrdinalIgnoreCase) ||
                 value.Equals("false", StringComparison.OrdinalIgnoreCase) || value == "0");
    }

    public static string GetString(string name, string fallback = null)
    {
        string value;
        return Values.TryGetValue(name, out value) ? value : fallback;
    }

    public static void Subscribe(string name, Action<string> callback, bool invokeImmediately = true)
    {
        if (string.IsNullOrEmpty(name) || callback == null) return;
        Initialize();
        List<Action<string>> list;
        if (!Listeners.TryGetValue(name, out list))
        {
            list = new List<Action<string>>();
            Listeners.Add(name, list);
        }
        if (!list.Contains(callback)) list.Add(callback);
        if (invokeImmediately)
        {
            try { callback(GetString(name)); }
            catch (Exception ex) { Log.Warning(Prefix + " Initial callback " + name + " failed: " + ex.Message); }
        }
    }

    public static void Tick()
    {
        Initialize();
        float now = Time.realtimeSinceStartup;
        if (now >= nextConnection)
        {
            nextConnection = now + 2f;
            TryConnectGears();
        }
        if (now < nextPoll) return;
        nextPoll = now + 0.75f;
        string path = CatuiSettings.GearsSavedSettingsFilePath;
        try
        {
            bool exists = !string.IsNullOrEmpty(path) && File.Exists(path);
            if (!exists)
            {
                if (seenFile)
                {
                    seenFile = false;
                    lastLength = -1;
                    ReloadDefaults();
                }
                return;
            }
            FileInfo file = new FileInfo(path);
            if (!seenFile || file.LastWriteTimeUtc != lastWriteUtc || file.Length != lastLength)
            {
                seenFile = true;
                lastWriteUtc = file.LastWriteTimeUtc;
                lastLength = file.Length;
                ReloadSaved();
            }
        }
        catch (Exception ex)
        {
            Log.Warning(Prefix + " Settings poll failed: " + ex.Message);
        }
    }

    public static void SetRuntime(string name, string value)
    {
        if (string.IsNullOrEmpty(name) || value == null) return;
        string old;
        if (Values.TryGetValue(name, out old) && string.Equals(old, value, StringComparison.OrdinalIgnoreCase)) return;
        Values[name] = value;
        List<Action<string>> callbacks;
        if (Listeners.TryGetValue(name, out callbacks))
            foreach (Action<string> callback in callbacks.ToArray())
            {
                try { callback(value); }
                catch (Exception ex) { Log.Warning(Prefix + " Callback " + name + " failed: " + ex.Message); }
            }
        Log.Out(Prefix + " " + name + "=" + value);
    }

    private static void ReloadDefaults()
    {
        try
        {
            string path = CatuiSettings.SettingsFilePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            XElement global = XDocument.Load(path).Root.Element("Global");
            ReadValues(global, true);
        }
        catch (Exception ex) { Log.Warning(Prefix + " Defaults failed: " + ex.Message); }
    }

    private static void ReloadSaved()
    {
        try
        {
            string path = CatuiSettings.GearsSavedSettingsFilePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            XElement root = XDocument.Load(path).Root;
            if (root == null) return;
            foreach (XElement mod in root.Elements("Mod"))
            {
                string name = (string)mod.Attribute("name");
                if (name != null && name.StartsWith("CATUI", StringComparison.OrdinalIgnoreCase))
                {
                    ReadValues(mod, false);
                    break;
                }
            }
        }
        catch (Exception ex) { Log.Warning(Prefix + " Saved settings failed: " + ex.Message); }
    }

    private static void ReadValues(XElement node, bool defaults)
    {
        if (node == null) return;
        foreach (XElement setting in node.Descendants())
                {
                    string name = (string)setting.Attribute("name");
                    if (string.IsNullOrEmpty(name) || !Values.ContainsKey(name)) continue;
                    string value = defaults ? (string)setting.Attribute("defaultValue") : (string)setting.Attribute("value");
                    if (value != null) SetRuntime(name, value);
                }
    }

    private static void TryConnectGears()
    {
        try
        {
            Type manager = Type.GetType("GearsAPI.Settings.GearsSettingsManager, GearsAPI", false);
            if (manager == null) return;
            MethodInfo getter = manager.GetMethod("GetGearsMod", BindingFlags.Public | BindingFlags.Static);
            if (getter == null) return;
            object mod = getter.Invoke(null, new object[] { "CATUI" });
            object global = GetProperty(mod, "GlobalSettings");
            if (global == null) return;
            Type switchOpen = manager.Assembly.GetType("GearsAPI.Settings.Global.ISwitchGlobalSetting`1");
            if (switchOpen == null) return;
            foreach (KeyValuePair<string, string[]> pair in SettingLocations)
            {
                string key = pair.Key;
                if (GearsHandlers.ContainsKey(key)) continue;
                object tab = CallByName(global, "GetTab", pair.Value[0]);
                object category = CallByName(tab, "GetCategory", pair.Value[1]);
                if (category == null) continue;
                object setting = GetSetting(category, switchOpen.MakeGenericType(typeof(bool)), key);
                if (setting == null) continue;
                EventInfo ev = setting.GetType().GetEvent("OnSelectedChanged");
                if (ev == null)
                    foreach (Type iface in setting.GetType().GetInterfaces())
                        if (iface.IsGenericType && iface.GetGenericTypeDefinition() == manager.Assembly.GetType("GearsAPI.Settings.IValueModSetting`1"))
                        { ev = iface.GetEvent("OnSelectedChanged"); break; }
                if (ev == null) continue;
                LiveBoolHandler handler = new LiveBoolHandler(key);
                Delegate callback = Delegate.CreateDelegate(ev.EventHandlerType, handler, typeof(LiveBoolHandler).GetMethod("Changed"));
                ev.AddEventHandler(setting, callback);
                handler.Callback = callback;
                GearsHandlers[key] = handler;
                object selected = GetProperty(setting, "SelectedValue");
                if (selected is bool) SetRuntime(key, (bool)selected ? "true" : "false");
            }
        }
        catch (Exception ex)
        {
            if (GearsHandlers.Count == 0)
                Log.Warning(Prefix + " Gears events unavailable, saved-setting polling remains active: " + ex.Message);
        }
    }

    private sealed class LiveBoolHandler
    {
        private readonly string key;
        public Delegate Callback;
        public LiveBoolHandler(string name) { key = name; }
        public void Changed(object setting, bool value) { SetRuntime(key, value ? "true" : "false"); }
    }

    private static object GetProperty(object obj, string name)
    {
        return obj == null ? null : obj.GetType().GetProperty(name)?.GetValue(obj, null);
    }
    private static object CallByName(object obj, string method, string name)
    {
        return obj == null ? null : obj.GetType().GetMethod(method, new[] { typeof(string) })?.Invoke(obj, new object[] { name });
    }
    private static object GetSetting(object category, Type type, string key)
    {
        foreach (MethodInfo method in category.GetType().GetMethods())
            if (method.Name == "GetSetting" && method.IsGenericMethodDefinition)
            {
                ParameterInfo[] pars = method.GetParameters();
                if (pars.Length == 1 && pars[0].ParameterType == typeof(string))
                    return method.MakeGenericMethod(type).Invoke(category, new object[] { key });
            }
        return null;
    }
}
