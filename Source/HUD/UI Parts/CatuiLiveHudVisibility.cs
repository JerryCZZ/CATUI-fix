using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch(typeof(XUiFromXml), "parseViewComponents")]
public static class CatuiLiveHudViewRegistryPatch
{
    [HarmonyPostfix]
    public static void Postfix(XUiView __result)
    {
        CatuiLiveHudVisibility.Register(__result);
    }
}

[HarmonyPatch(typeof(XUiUpdater), "Update")]
public static class CatuiLiveHudApplyPatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        CatuiLiveHudVisibility.Tick();
    }
}

[HarmonyPatch]
public static class CatuiLiveHudVisibilitySetterPatch
{
    private static System.Reflection.MethodBase TargetMethod()
    {
        return AccessTools.PropertySetter(typeof(XUiView), "IsVisible");
    }

    private static bool Prepare()
    {
        bool available = TargetMethod() != null;
        if (!available) Log.Warning("[CATUI][UI Parts] IsVisible setter unavailable; visibility lock disabled.");
        return available;
    }

    [HarmonyPrefix]
    public static void Prefix(XUiView __instance, ref bool value)
    {
        CatuiLiveHudVisibility.OnVisibilityRequested(__instance, ref value);
    }
}

public static class CatuiLiveHudVisibility
{
    private static readonly Dictionary<string, string> Keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "GameStage", "CATUI_UI_GameStage" },
        { "LootStage", "CATUI_UI_LootStage" },
        { "Mobility", "CATUI_UI_PlayerSpeed" },
        { "RunSpeed", "CATUI_UI_PlayerSpeed" },
        { "AirDropTimeLeft", "CATUI_UI_AirDropTimer" },
        { "BarteringBuying", "CATUI_UI_TraderBuying" },
        { "BarteringSelling", "CATUI_UI_TraderSelling" },
        { "SkillPoints", "CATUI_UI_SkillPoints" },
        { "TempBar", "CATUI_UI_Temperature" },
        { "ZombieKills", "CATUI_UI_ZombieKills" },
        { "hud_day", "CATUI_UI_TimeDay" },
        { "hud_time", "CATUI_UI_TimeDay" },
        { "location", "CATUI_UI_LocationText" },
        { "windowQuestTracker", "CATUI_UI_ActiveChallenges" },
        { "HUD_Ammo", "CATUI_UI_ActiveItemName" }
    };

    private sealed class ViewState
    {
        public WeakReference Reference;
        public string Key;
        public bool Suppressed;
        public bool PreviousVisible;
        public bool HasRequestedVisibility;
        public bool RequestedVisible;
    }

    private static readonly List<ViewState> Views = new List<ViewState>();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<XUiView, ViewState> ViewLookup = new System.Runtime.CompilerServices.ConditionalWeakTable<XUiView, ViewState>();

    private static bool internalVisibilityChange;

    public static void OnVisibilityRequested(XUiView view, ref bool requested)
    {
        if (view == null || internalVisibilityChange) return;
        ViewState state;
        if (!ViewLookup.TryGetValue(view, out state)) return;
        if (!CatuiLiveSettings.GetBool(state.Key))
        {
            if (requested)
            {
                state.HasRequestedVisibility = true;
                state.RequestedVisible = true;
                requested = false;
            }
            return;
        }
        state.HasRequestedVisibility = true;
        state.RequestedVisible = requested;
    }

    private static void SetVisibility(XUiView view, bool visible)
    {
        internalVisibilityChange = true;
        try { view.IsVisible = visible; }
        finally { internalVisibilityChange = false; }
    }

    private static bool CanRestoreWithoutRequest(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        switch (id)
        {
            case "GameStage":
            case "LootStage":
            case "Mobility":
            case "RunSpeed":
            case "AirDropTimeLeft":
            case "BarteringBuying":
            case "BarteringSelling":
            case "SkillPoints":
            case "TempBar":
            case "ZombieKills":
            case "hud_day":
            case "hud_time":
            case "Location":
            case "location":
                return true;
            default:
                return false;
        }
    }
    private static readonly HashSet<string> Subscribed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> LoggedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static float nextTick;

    public static void Register(XUiView view)
    {
        if (view == null || string.IsNullOrEmpty(view.ID)) return;
        string key;
        if (!Keys.TryGetValue(view.ID, out key)) return;

        for (int i = 0; i < Views.Count; i++)
            if (ReferenceEquals(Views[i].Reference.Target, view)) return;

        ViewState registration = new ViewState { Reference = new WeakReference(view), Key = key };
        Views.Add(registration);
        ViewLookup.Add(view, registration);
        if (Subscribed.Add(key))
        {
            string captured = key;
            CatuiLiveSettings.Subscribe(captured, value => Invalidate(captured), false);
        }
        if (LoggedIds.Add(view.ID))
            Log.Out("[CATUI][UI Parts] Registered XUi view " + view.ID + " => " + key);
        nextTick = 0f;
    }

    public static void Invalidate(string key)
    {
        int count = 0;
        for (int i = 0; i < Views.Count; i++)
        {
            ViewState state = Views[i];
            if (!string.Equals(state.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
            XUiView view = state.Reference.Target as XUiView;
            if (view == null) continue;
            view.isDirty = true;
            count++;
        }
        nextTick = 0f;
        Log.Out("[CATUI][UI Parts] Refresh " + key + ", registered views=" + count);
    }

    public static void Tick()
    {
        if (GameManager.Instance == null || GameManager.Instance.World == null ||
            GameManager.Instance.World.GetPrimaryPlayer() == null) return;

        float now = Time.realtimeSinceStartup;
        if (now < nextTick) return;
        nextTick = now + 0.1f;

        for (int i = Views.Count - 1; i >= 0; i--)
        {
            ViewState state = Views[i];
            XUiView view = state.Reference.Target as XUiView;
            if (view == null)
            {
                Views.RemoveAt(i);
                continue;
            }

            try
            {
                bool enabled = CatuiLiveSettings.GetBool(state.Key);
                if (!enabled)
                {
                    if (!state.Suppressed)
                    {
                        state.PreviousVisible = view.IsVisible;
                        if (!state.HasRequestedVisibility && state.PreviousVisible)
                        {
                            state.HasRequestedVisibility = true;
                            state.RequestedVisible = true;
                        }
                        state.Suppressed = true;
                    }
                    if (view.IsVisible) SetVisibility(view, false);
                }
                else if (state.Suppressed)
                {
                    state.Suppressed = false;
                    view.isDirty = true;
                    bool restoreVisible = state.RequestedVisible || state.PreviousVisible || CanRestoreWithoutRequest(view.ID);
                    if (restoreVisible) SetVisibility(view, true);
                    Log.Out("[CATUI][UI Parts] Restored " + view.ID + ", visible=" + restoreVisible +
                        ", nativeRequest=" + state.HasRequestedVisibility);
                }
            }
            catch (NullReferenceException)
            {
                ViewLookup.Remove(view);
                Views.RemoveAt(i);
            }
            catch (MissingReferenceException)
            {
                ViewLookup.Remove(view);
                Views.RemoveAt(i);
            }
        }
    }
}
