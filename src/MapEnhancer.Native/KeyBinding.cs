using System;
using UnityEngine;

namespace MapEnhancer.Native;

[Serializable]
public sealed class KeyBinding
{
	public KeyCode keyCode;

	public int modifiers;

	internal static int CurrentModifiers => ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) ? 1 : 0) | ((Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? 2 : 0) | ((Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) ? 4 : 0);

	public bool Down()
	{
		if (Input.GetKeyDown(keyCode))
		{
			return CurrentModifiers == modifiers;
		}
		return false;
	}

	public override string ToString()
	{
		return (((modifiers & 1) != 0) ? "Ctrl+" : "") + (((modifiers & 2) != 0) ? "Shift+" : "") + (((modifiers & 4) != 0) ? "Alt+" : "") + keyCode;
	}
}
