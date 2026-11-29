using System.Reflection;
using HarmonyLib;

[HarmonyPatch]
public static class CatuiQuantityEscapePatch
{
    private static MethodBase TargetMethod()
    {
        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(GUIWindowManager)))
        {
            if (method.Name != "CloseAllOpenModalWindows") continue;
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length == 2 && parameters[1].ParameterType == typeof(bool)) return method;
        }
        return null;
    }

    private static bool Prefix(bool _fromEsc)
    {
        if (_fromEsc && CatuiQuantityDialog.SuppressesEscape) return false;
        return true;
    }
}
