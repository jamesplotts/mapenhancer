using System;
using UnityEngine;

namespace MapEnhancer.Native;

internal static class SettingsUi
{
	private static KeyBinding? _capturing;

	public static float Scale(float value)
	{
		return value;
	}

	internal static void Reset()
	{
		_capturing = null;
	}

	public static void DrawKeybindingSmart(KeyBinding binding, string label, object? unused, params GUILayoutOption[] options)
	{
		using (new GUILayout.HorizontalScope())
		{
			GUILayout.Label(label);
			if (GUILayout.Button((_capturing == binding) ? "Press a key (Esc cancels)" : binding.ToString(), options))
			{
				_capturing = ((_capturing == binding) ? null : binding);
			}
		}
		Event current = Event.current;
		if (_capturing == binding && current.type == EventType.KeyDown)
		{
			if (current.keyCode == KeyCode.Escape)
			{
				_capturing = null;
				current.Use();
			}
			else if (current.keyCode != KeyCode.None && current.keyCode != KeyCode.LeftControl && current.keyCode != KeyCode.RightControl && current.keyCode != KeyCode.LeftShift && current.keyCode != KeyCode.RightShift && current.keyCode != KeyCode.LeftAlt && current.keyCode != KeyCode.RightAlt)
			{
				binding.keyCode = current.keyCode;
				binding.modifiers = (int)((current.control ? 1u : 0u) | (uint)(current.shift ? 2 : 0)) | (current.alt ? 4 : 0);
				_capturing = null;
				current.Use();
				Loader.SaveSettings();
			}
		}
	}

	public static bool PopupToggleGroup(ref int selected, string[] choices, object? unused, params GUILayoutOption[] options)
	{
		int num = GUILayout.SelectionGrid(selected, choices, Math.Max(1, choices.Length), options);
		if (num == selected)
		{
			return false;
		}
		selected = num;
		return true;
	}
}
