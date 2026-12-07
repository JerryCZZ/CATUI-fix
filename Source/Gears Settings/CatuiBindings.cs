using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using InControl;
using UnityEngine;

public class CatuiPlayerActions : PlayerActionSet
{
    public PlayerAction QuantityKey;
    public PlayerAction QuantityMouse;
    public PlayerAction PriorityQueue;
    public PlayerAction LockKey;
    public PlayerAction LockMouse;
    public PlayerAction DroneInventory;

    public CatuiPlayerActions()
    {
        PlayerActionData.ActionGroup group = new PlayerActionData.ActionGroup("CATUI_BindingsTab", "CATUI_BindingsTab", 1000, PlayerActionData.TabUi);
        QuantityKey = Create(CatuiBindings.QuantityKeyName, group);
        QuantityMouse = Create(CatuiBindings.QuantityMouseName, group);
        PriorityQueue = Create(CatuiBindings.PriorityName, group);
        LockKey = Create(CatuiBindings.LockKeyName, group);
        LockMouse = Create(CatuiBindings.LockMouseName, group);
        DroneInventory = Create(CatuiBindings.DroneName, group);

        QuantityKey.AddDefaultBinding(new Key[] { Key.Alt });
        QuantityMouse.AddDefaultBinding(Mouse.RightButton);
        PriorityQueue.AddDefaultBinding(new Key[] { Key.Shift });
        LockKey.AddDefaultBinding(new Key[] { Key.Alt });
        LockMouse.AddDefaultBinding(Mouse.LeftButton);
        DroneInventory.AddDefaultBinding(new Key[] { Key.Alt, Key.B });

        BindingListenOptions options = new BindingListenOptions();
        options.IncludeKeys = true;
        options.IncludeMouseButtons = true;
        options.IncludeMouseScrollWheel = false;
        options.IncludeControllers = false;
        options.IncludeUnknownControllers = false;
        options.IncludeModifiersAsFirstClassKeys = false;
        options.MaxAllowedBindings = 1;
        options.MaxAllowedBindingsPerType = 1;
        options.AllowDuplicateBindingsPerSet = true;
        options.UnsetDuplicateBindingsOnSet = false;
        ListenOptions = options;
        UserData = new PlayerActionData.ActionSetUserData(new PlayerActionsBase[0]);
    }

    private PlayerAction Create(string name, PlayerActionData.ActionGroup group)
    {
        PlayerAction action = CreatePlayerAction(name);
        action.UserData = new PlayerActionData.ActionUserData(name, name + "Desc", group, PlayerActionData.EAppliesToInputType.KbdMouseOnly, true, true, false, true);
        return action;
    }
}

[HarmonyPatch(typeof(XUiC_OptionsControlsNewBinding), "GetNewBinding")]
public static class CatuiBindingsListenPatch
{
    [HarmonyPrefix]
    public static void Prefix(PlayerAction _action)
    {
        CatuiPlayerActions set = _action == null ? null : _action.Owner as CatuiPlayerActions;
        if (set == null || set.ListenOptions == null)
            return;
        set.ListenOptions.IncludeModifiersAsFirstClassKeys = _action != set.DroneInventory;
    }
}

[HarmonyPatch(typeof(XUiUpdater), "Update")]
public static class CatuiBindingsUpdatePatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        CatuiBindings.Tick();
    }
}

public static class CatuiBindings
{
    public const string QuantityKeyName = "CATUI_BindQuantityKey";
    public const string QuantityMouseName = "CATUI_BindQuantityMouse";
    public const string PriorityName = "CATUI_BindPriorityQueue";
    public const string LockKeyName = "CATUI_BindLockKey";
    public const string LockMouseName = "CATUI_BindLockMouse";
    public const string DroneName = "CATUI_BindDroneInventory";

    private const string Prefix = "[CATUI][Bindings]";
    private const string Tab = "Bindings";
    private const string QuantityCategory = "QuantityTransfer";
    private const string SmartCategory = "SmartShortcuts";

    private static CatuiPlayerActions actions;
    private static bool failed;
    private static bool connected;
    private static float nextConnection;
    private static int connectionAttempts;
    private static readonly List<AppliedHandler> handlers = new List<AppliedHandler>();

    public static CatuiPlayerActions Actions
    {
        get
        {
            Initialize();
            return actions;
        }
    }

    private static string FilePath
    {
        get { return GameIO.GetNormalizedPath(Path.Combine(GameIO.GetDeviceLocalUserGameDataDir(), "CATUI_Bindings.txt")); }
    }

    public static void Initialize()
    {
        if (actions != null || failed) return;
        try
        {
            actions = new CatuiPlayerActions();
            Load();
        }
        catch (Exception ex)
        {
            failed = true;
            actions = null;
            Log.Warning(Prefix + " Bindings unavailable: " + ex.Message);
        }
    }

    public static void Tick()
    {
        Initialize();
        if (actions == null) return;
        CatuiBindingHints.Refresh(actions);
        if (connected) return;
        float now = Time.realtimeSinceStartup;
        if (now < nextConnection) return;
        nextConnection = now + 2f;
        if (++connectionAttempts > 30)
        {
            connected = true;
            Log.Warning(Prefix + " Gears binding settings not found, default or saved bindings stay active.");
            return;
        }
        TryConnectGears();
    }

    private static void Load()
    {
        try
        {
            string path = FilePath;
            if (!File.Exists(path)) return;
            string data = File.ReadAllText(path).Trim();
            if (data.Length > 0)
                actions.Load(data);
        }
        catch (Exception ex)
        {
            Log.Warning(Prefix + " Saved bindings could not be loaded, using defaults: " + ex.Message);
            try { actions.Reset(); } catch { }
        }
    }

    public static void Save()
    {
        if (actions == null) return;
        try
        {
            File.WriteAllText(FilePath, actions.Save());
        }
        catch (Exception ex)
        {
            Log.Warning(Prefix + " Bindings could not be saved: " + ex.Message);
        }
    }

    private static void TryConnectGears()
    {
        try
        {
            Type manager = Type.GetType("GearsAPI.Settings.GearsSettingsManager, GearsAPI", false);
            if (manager == null)
            {
                connected = true;
                return;
            }
            MethodInfo getter = manager.GetMethod("GetGearsMod", BindingFlags.Public | BindingFlags.Static);
            object mod = getter == null ? null : getter.Invoke(null, new object[] { "CATUI" });
            object global = GetProperty(mod, "GlobalSettings");
            object tab = CallByName(global, "GetTab", Tab);
            if (tab == null) return;
            bool all = true;
            all &= Connect(tab, QuantityCategory, QuantityKeyName, actions.QuantityKey);
            all &= Connect(tab, QuantityCategory, QuantityMouseName, actions.QuantityMouse);
            all &= Connect(tab, SmartCategory, PriorityName, actions.PriorityQueue);
            all &= Connect(tab, SmartCategory, LockKeyName, actions.LockKey);
            all &= Connect(tab, SmartCategory, LockMouseName, actions.LockMouse);
            all &= Connect(tab, SmartCategory, DroneName, actions.DroneInventory);
            if (all)
            {
                connected = true;
                Log.Out(Prefix + " Connected to Gears.");
            }
        }
        catch (Exception ex)
        {
            connected = true;
            Log.Warning(Prefix + " Gears connection failed, default or saved bindings stay active: " + ex.Message);
        }
    }

    private static bool Connect(object tab, string categoryName, string settingName, PlayerAction action)
    {
        object category = CallByName(tab, "GetCategory", categoryName);
        if (category == null) return false;
        object setting = null;
        foreach (MethodInfo method in category.GetType().GetMethods())
        {
            if (method.Name != "GetSetting" || method.IsGenericMethodDefinition) continue;
            ParameterInfo[] pars = method.GetParameters();
            if (pars.Length == 1 && pars[0].ParameterType == typeof(string))
            {
                setting = method.Invoke(category, new object[] { settingName });
                break;
            }
        }
        if (setting == null) return false;
        PropertyInfo property = setting.GetType().GetProperty("PlayerAction", BindingFlags.Public | BindingFlags.Instance);
        if (property == null || !property.CanWrite) return false;
        if (!ReferenceEquals(property.GetValue(setting, null), action))
            property.SetValue(setting, action, null);
        foreach (AppliedHandler existing in handlers)
            if (ReferenceEquals(existing.Setting, setting)) return true;
        EventInfo applied = FindEvent(setting.GetType(), "OnSettingApplied");
        if (applied != null)
        {
            AppliedHandler handler = new AppliedHandler(setting);
            Delegate callback = Delegate.CreateDelegate(applied.EventHandlerType, handler, typeof(AppliedHandler).GetMethod("Applied"));
            applied.AddEventHandler(setting, callback);
            handlers.Add(handler);
        }
        return true;
    }

    private static EventInfo FindEvent(Type type, string name)
    {
        EventInfo found = type.GetEvent(name);
        if (found != null) return found;
        foreach (Type iface in type.GetInterfaces())
        {
            found = iface.GetEvent(name);
            if (found != null) return found;
        }
        return null;
    }

    private sealed class AppliedHandler
    {
        public readonly object Setting;
        public AppliedHandler(object setting) { Setting = setting; }
        public void Applied(object setting) { Save(); }
    }

    private static object GetProperty(object obj, string name)
    {
        return obj == null ? null : obj.GetType().GetProperty(name)?.GetValue(obj, null);
    }

    private static object CallByName(object obj, string method, string name)
    {
        return obj == null ? null : obj.GetType().GetMethod(method, new[] { typeof(string) })?.Invoke(obj, new object[] { name });
    }

    private static bool IsBound(PlayerAction action)
    {
        return action != null && action.Bindings.Count > 0;
    }

    private static int MouseIndex(Mouse control)
    {
        switch (control)
        {
            case Mouse.LeftButton: return 0;
            case Mouse.RightButton: return 1;
            case Mouse.MiddleButton: return 2;
            case Mouse.Button4: return 3;
            case Mouse.Button5: return 4;
            case Mouse.Button6: return 5;
            case Mouse.Button7: return 6;
            default: return -1;
        }
    }

    private static int BoundMouseIndex(PlayerAction action)
    {
        if (action == null) return -1;
        foreach (BindingSource binding in action.Bindings)
        {
            MouseBindingSource mouse = binding as MouseBindingSource;
            if (mouse != null) return MouseIndex(mouse.Control);
        }
        return -1;
    }

    private static bool Held(PlayerAction action)
    {
        return IsBound(action) && action.IsPressed;
    }

    private static bool Triggered(PlayerAction action)
    {
        if (!IsBound(action)) return false;
        int mouse = BoundMouseIndex(action);
        return mouse >= 0 ? Input.GetMouseButtonDown(mouse) : action.WasPressed;
    }

    private static bool TriggerHeld(PlayerAction action)
    {
        if (!IsBound(action)) return false;
        int mouse = BoundMouseIndex(action);
        return mouse >= 0 ? Input.GetMouseButton(mouse) : action.IsPressed;
    }

    public static bool IsSafetyBlocked(PlayerAction hold, PlayerAction press)
    {
        if (IsBound(hold)) return false;
        int mouse = BoundMouseIndex(press);
        return mouse == 0 || mouse == 1;
    }

    public static bool IsMousePress(PlayerAction press)
    {
        return BoundMouseIndex(press) >= 0;
    }

    private static PropertyInfo inputFocusProperty;
    private static FieldInfo inputFocusField;
    private static bool inputFocusLookupDone;

    private static bool TextInputFocused()
    {
        try
        {
            if (!inputFocusLookupDone)
            {
                inputFocusLookupDone = true;
                Type camera = AccessTools.TypeByName("UICamera");
                if (camera != null)
                {
                    inputFocusProperty = camera.GetProperty("inputHasFocus", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (inputFocusProperty == null)
                        inputFocusField = camera.GetField("inputHasFocus", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                }
            }
            object value = inputFocusProperty != null ? inputFocusProperty.GetValue(null, null) : inputFocusField != null ? inputFocusField.GetValue(null) : null;
            return value is bool && (bool)value;
        }
        catch
        {
            return false;
        }
    }

    public static bool QuantityShortcutDown()
    {
        CatuiPlayerActions set = Actions;
        if (set == null || !IsBound(set.QuantityMouse)) return false;
        if (IsSafetyBlocked(set.QuantityKey, set.QuantityMouse)) return false;
        if (IsBound(set.QuantityKey) && !set.QuantityKey.IsPressed) return false;
        if (!IsMousePress(set.QuantityMouse) && TextInputFocused()) return false;
        return Triggered(set.QuantityMouse);
    }

    public static bool QuantityTriggerHeld()
    {
        CatuiPlayerActions set = Actions;
        return set != null && TriggerHeld(set.QuantityMouse);
    }

    public static bool PriorityQueueHeld()
    {
        CatuiPlayerActions set = Actions;
        return set != null && Held(set.PriorityQueue);
    }

    public static bool LockSlotPressed(int button)
    {
        CatuiPlayerActions set = Actions;
        if (set == null || !IsBound(set.LockMouse)) return false;
        int mouse = BoundMouseIndex(set.LockMouse);
        if (mouse != button) return false;
        if (IsSafetyBlocked(set.LockKey, set.LockMouse)) return false;
        return Held(set.LockKey);
    }

    public static bool DroneShortcutDown()
    {
        CatuiPlayerActions set = Actions;
        return set != null && Triggered(set.DroneInventory);
    }
}
