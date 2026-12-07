using System;
using System.Collections.Generic;
using System.Text;
using InControl;
using UnityEngine;

public static class CatuiBindingHints
{
    private const string Prefix = "[CATUI][Bindings]";
    private const string QuantityTransferDesc = "CATUI_QuantityTransferDesc";

    private static readonly Dictionary<string, string> originals = new Dictionary<string, string>();
    private static readonly Dictionary<string, string> written = new Dictionary<string, string>();
    private static readonly Dictionary<string, string> loggedConflicts = new Dictionary<string, string>();
    private static float nextRefresh;
    private static bool failed;

    public static void Refresh(CatuiPlayerActions set)
    {
        if (set == null || failed)
            return;
        float now = Time.realtimeSinceStartup;
        if (now < nextRefresh)
            return;
        nextRefresh = now + 1f;
        try
        {
            List<PlayerActionSet> uiSets = new List<PlayerActionSet>();
            List<PlayerActionSet> allSets = new List<PlayerActionSet>();
            CollectSets(uiSets, allSets);

            bool quantityBlocked = CatuiBindings.IsSafetyBlocked(set.QuantityKey, set.QuantityMouse);
            bool lockBlocked = CatuiBindings.IsSafetyBlocked(set.LockKey, set.LockMouse);
            bool lockNotMouse = set.LockMouse.Bindings.Count > 0 && !LockMouseValid(set.LockMouse);
            string quantity = quantityBlocked ? null : Combo(set.QuantityKey, set.QuantityMouse);
            string lockSlots = lockBlocked || lockNotMouse ? null : Combo(set.LockKey, set.LockMouse);
            bool sameCombo = quantity != null && quantity == lockSlots;

            string quantityConflicts = Join(Conflicts(set.QuantityKey, uiSets, false), Conflicts(set.QuantityMouse, uiSets, false));
            string lockConflicts = Conflicts(set.LockKey, uiSets, false);
            string priorityConflicts = Conflicts(set.PriorityQueue, uiSets, false);
            string droneConflicts = Conflicts(set.DroneInventory, allSets, true);

            string quantityExtra = CurrentLine(quantity) + (quantityBlocked ? BlockedLine() : "") + ConflictLine(quantityConflicts) + (sameCombo ? SameLine("Lock slots", "Quantity Transfer takes priority.") : "");
            string lockExtra = CurrentLine(lockSlots) + (lockBlocked ? BlockedLine() : "") + (lockNotMouse ? "\n\n[FF5252]Press must be LMB or RMB for Lock slots.[-]" : "") + ConflictLine(lockConflicts) + (sameCombo ? SameLine("Quantity Transfer", "Quantity Transfer takes priority.") : "");

            Apply(CatuiBindings.QuantityKeyName + "Desc", quantityExtra);
            Apply(CatuiBindings.QuantityMouseName + "Desc", quantityExtra);
            Apply(CatuiBindings.LockKeyName + "Desc", lockExtra);
            Apply(CatuiBindings.LockMouseName + "Desc", lockExtra);
            Apply(CatuiBindings.PriorityName + "Desc", ConflictLine(priorityConflicts));
            Apply(CatuiBindings.DroneName + "Desc", ConflictLine(droneConflicts));
            Apply(QuantityTransferDesc, quantity == null ? "\n\nShortcut: disabled (Bindings tab)." : "\n\nShortcut: [43CF7C]" + quantity + "[-] (change it in the Bindings tab).");

            LogConflicts("Quantity Transfer", quantityConflicts);
            LogConflicts("Lock slots", lockConflicts);
            LogConflicts("Priority queue", priorityConflicts);
            LogConflicts("Open drone inventory", droneConflicts);
        }
        catch (Exception ex)
        {
            failed = true;
            Log.Warning(Prefix + " Binding hints disabled: " + ex.Message);
        }
    }

    private static void CollectSets(List<PlayerActionSet> uiSets, List<PlayerActionSet> allSets)
    {
        PlayerActionsGlobal global = PlayerActionsGlobal.Instance;
        LocalPlayerUI ui = LocalPlayerUI.primaryUI;
        PlayerActionsLocal local = ui == null ? null : ui.playerInput;
        AddSet(uiSets, global);
        AddSet(allSets, global);
        if (local == null)
            return;
        AddSet(uiSets, local.GUIActions);
        AddSet(uiSets, local.PermanentActions);
        AddSet(allSets, local.GUIActions);
        AddSet(allSets, local.PermanentActions);
        AddSet(allSets, local);
        AddSet(allSets, local.VehicleActions);
    }

    private static void AddSet(List<PlayerActionSet> list, PlayerActionSet set)
    {
        if (set != null && !list.Contains(set))
            list.Add(set);
    }

    private static string Combo(PlayerAction hold, PlayerAction press)
    {
        string first = BindingName(hold);
        string second = BindingName(press);
        if (second == null)
            return null;
        return first == null ? second : first + " + " + second;
    }

    private static bool LockMouseValid(PlayerAction press)
    {
        foreach (BindingSource binding in press.Bindings)
        {
            MouseBindingSource mouse = binding as MouseBindingSource;
            if (mouse != null && (mouse.Control == Mouse.LeftButton || mouse.Control == Mouse.RightButton))
                return true;
        }
        return false;
    }

    private static string BlockedLine()
    {
        return "\n\n[FF5252]Disabled: LMB or RMB alone would block normal clicking. Set a Hold key.[-]";
    }

    private static string Join(string first, string second)
    {
        if (string.IsNullOrEmpty(first))
            return second;
        if (string.IsNullOrEmpty(second))
            return first;
        return first + ", " + second;
    }

    private static string BindingName(PlayerAction action)
    {
        if (action == null || action.Bindings.Count == 0)
            return null;
        return action.Bindings[0].Name;
    }

    private static string CurrentLine(string combo)
    {
        return combo == null ? "\n\nCurrent shortcut: disabled." : "\n\nCurrent shortcut: [43CF7C]" + combo + "[-]";
    }

    private static string ConflictLine(string conflicts)
    {
        return string.IsNullOrEmpty(conflicts) ? "" : "\n\n[FF5252]Conflict with vanilla controls: " + conflicts + "[-]";
    }

    private static string SameLine(string other, string note)
    {
        return "\n\n[FFAD1F]Same shortcut as " + other + ". " + note + "[-]";
    }

    private static string Conflicts(PlayerAction action, List<PlayerActionSet> sets, bool includeMouse)
    {
        if (action == null || action.Bindings.Count == 0 || sets.Count == 0)
            return null;
        List<string> names = new List<string>();
        foreach (BindingSource binding in action.Bindings)
        {
            KeyBindingSource key = binding as KeyBindingSource;
            HashSet<Key> ours = key == null ? null : Keys(key.Control);
            if (key == null && !(includeMouse && binding is MouseBindingSource))
                continue;
            foreach (PlayerActionSet set in sets)
            {
                foreach (PlayerAction other in set.Actions)
                {
                    if (other == null || other == action)
                        continue;
                    foreach (BindingSource otherBinding in other.Bindings)
                    {
                        bool hit;
                        if (key != null)
                        {
                            KeyBindingSource otherKey = otherBinding as KeyBindingSource;
                            hit = otherKey != null && Overlaps(ours, Keys(otherKey.Control));
                        }
                        else
                        {
                            hit = otherBinding is MouseBindingSource && otherBinding == binding;
                        }
                        if (!hit)
                            continue;
                        string name = ActionName(other) + " (" + otherBinding.Name + ")";
                        if (!names.Contains(name))
                            names.Add(name);
                    }
                }
            }
        }
        if (names.Count == 0)
            return null;
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < names.Count && i < 4; i++)
        {
            if (i > 0)
                text.Append(", ");
            text.Append(names[i]);
        }
        if (names.Count > 4)
            text.Append(" and " + (names.Count - 4) + " more");
        return text.ToString();
    }

    private static string ActionName(PlayerAction action)
    {
        PlayerActionData.ActionUserData data = action.UserData as PlayerActionData.ActionUserData;
        string name = null;
        try
        {
            name = data == null ? null : data.LocalizedName;
        }
        catch
        {
            name = null;
        }
        return string.IsNullOrEmpty(name) ? action.Name : name;
    }

    private static HashSet<Key> Keys(KeyCombo combo)
    {
        HashSet<Key> keys = new HashSet<Key>();
        for (int i = 0; i < combo.IncludeCount; i++)
            keys.Add(Normalize(combo.GetInclude(i)));
        return keys;
    }

    private static Key Normalize(Key key)
    {
        switch (key)
        {
            case Key.LeftShift:
            case Key.RightShift:
                return Key.Shift;
            case Key.LeftAlt:
            case Key.RightAlt:
            case Key.AltGr:
                return Key.Alt;
            case Key.LeftControl:
            case Key.RightControl:
                return Key.Control;
            case Key.LeftCommand:
            case Key.RightCommand:
                return Key.Command;
            default:
                return key;
        }
    }

    private static bool IsModifier(Key key)
    {
        return key == Key.Shift || key == Key.Alt || key == Key.Control || key == Key.Command;
    }

    private static bool HasNonModifier(HashSet<Key> keys)
    {
        foreach (Key key in keys)
            if (!IsModifier(key))
                return true;
        return false;
    }

    private static bool Overlaps(HashSet<Key> ours, HashSet<Key> theirs)
    {
        if (ours.Count == 0 || theirs.Count == 0)
            return false;
        if (!HasNonModifier(ours) && !HasNonModifier(theirs))
            return false;
        if (ours.SetEquals(theirs))
            return true;
        if (ours.Count < theirs.Count)
            return HasNonModifier(ours) && ours.IsSubsetOf(theirs);
        if (theirs.Count < ours.Count)
            return HasNonModifier(theirs) && theirs.IsSubsetOf(ours);
        return false;
    }

    private static void Apply(string key, string extra)
    {
        string[] values;
        if (!Localization.mDictionary.TryGetValue(key, out values) || values == null)
            return;
        int index = Localization.currentLanguageIndex;
        if (index < 0 || index >= values.Length || string.IsNullOrEmpty(values[index]))
            index = Localization.defaultLanguageIndex;
        if (index < 0 || index >= values.Length)
            return;
        string current = values[index] ?? "";
        string last;
        if (!written.TryGetValue(key, out last) || current != last)
            originals[key] = current;
        string text = originals[key] + extra;
        if (current == text)
        {
            written[key] = text;
            return;
        }
        values[index] = text;
        string[] insensitive;
        if (Localization.mDictionaryCaseInsensitive != null && Localization.mDictionaryCaseInsensitive.TryGetValue(key, out insensitive) && insensitive != null && !ReferenceEquals(insensitive, values) && index < insensitive.Length)
            insensitive[index] = text;
        written[key] = text;
    }

    private static void LogConflicts(string name, string conflicts)
    {
        string value = conflicts ?? "";
        string last;
        if (loggedConflicts.TryGetValue(name, out last) && last == value)
            return;
        loggedConflicts[name] = value;
        if (value.Length > 0)
            Log.Warning(Prefix + " " + name + " conflicts with vanilla controls: " + value);
    }
}
