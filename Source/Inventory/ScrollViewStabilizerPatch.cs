using HarmonyLib;
using UnityEngine;

[HarmonyPatch(typeof(XUiV_Panel), "updateClipping")]
public static class ScrollViewStabilizerPatch
{
	public struct ScrollState
	{
		public bool Active;

		public Vector2 ClipOffset;

		public Vector3 LocalPosition;
	}

	[HarmonyPrefix]
	public static void Prefix(XUiV_Panel __instance, out ScrollState __state)
	{
		__state = default(ScrollState);
		Transform uiTransform = __instance.uiTransform;
		if (uiTransform == null || uiTransform.GetComponent<UIScrollView>() == null)
		{
			return;
		}

		UIPanel panel = __instance.panel;
		if (panel != null)
		{
			__state = new ScrollState
			{
				Active = true,
				ClipOffset = panel.clipOffset,
				LocalPosition = uiTransform.localPosition
			};
		}
	}

	[HarmonyPostfix]
	public static void Postfix(XUiV_Panel __instance, ScrollState __state)
	{
		if (!__state.Active)
		{
			return;
		}

		Transform uiTransform = __instance.uiTransform;
		UIPanel panel = __instance.panel;
		if (uiTransform == null || panel == null)
		{
			return;
		}

		panel.clipOffset = __state.ClipOffset;
		uiTransform.localPosition = __state.LocalPosition;
	}
}
