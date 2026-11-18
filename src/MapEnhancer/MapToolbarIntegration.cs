using HarmonyLib;
using UI.Map;
using UnityEngine;

namespace MapEnhancer;

internal static class MapToolbarIntegration
{
	[HarmonyPatch(typeof(MapWindow), "BuildDisplayOptionsButton")]
	private static class DisplayOptionsButtonPatch
	{
		[HarmonyPrefix]
		private static bool Prefix()
		{
			return !_enabled;
		}
	}

	private static bool _enabled;

	internal static void Acquire()
	{
		_enabled = true;
		MapWindow[] array = Object.FindObjectsByType<MapWindow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		foreach (MapWindow mapWindow in array)
		{
			if (!(mapWindow == null))
			{
				mapWindow._displayMenu?.Dismiss();
				mapWindow._toolbarPanel?.SetNeedsRebuild();
			}
		}
	}

	internal static void Release()
	{
		_enabled = false;
		MapWindow[] array = Object.FindObjectsByType<MapWindow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		foreach (MapWindow mapWindow in array)
		{
			if (!(mapWindow == null))
			{
				mapWindow._toolbarPanel?.SetNeedsRebuild();
			}
		}
	}
}
