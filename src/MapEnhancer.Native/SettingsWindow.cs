using UnityEngine;

namespace MapEnhancer.Native;

public sealed class SettingsWindow : MonoBehaviour
{
	private bool _visible;

	private Rect _bounds = new Rect(80f, 80f, 650f, 700f);

	private Vector2 _scroll;

	public static bool IsOpen { get; private set; }

	private void OnDestroy()
	{
		IsOpen = false;
	}

	private void Update()
	{
		if (Input.GetKeyDown(KeyCode.F8) && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
		{
			_visible = !_visible;
			IsOpen = _visible;
			if (!_visible)
			{
				Loader.SaveSettings();
			}
		}
	}

	private void OnGUI()
	{
		if (_visible)
		{
			_bounds.x = Mathf.Clamp(_bounds.x, 0f, Mathf.Max(0f, (float)Screen.width - _bounds.width));
			_bounds.y = Mathf.Clamp(_bounds.y, 0f, Mathf.Max(0f, (float)Screen.height - _bounds.height));
			_bounds.width = Mathf.Min(650f, Screen.width);
			_bounds.height = Mathf.Min(700f, Screen.height);
			_bounds = GUILayout.Window(GetInstanceID(), _bounds, Draw, "Map Enhancer");
		}
	}

	private void Draw(int id)
	{
		if (GUILayout.Button("Save and close"))
		{
			Loader.SaveSettings();
			_visible = false;
			IsOpen = false;
		}
		_scroll = GUILayout.BeginScrollView(_scroll);
		Loader.DrawSettings();
		GUILayout.EndScrollView();
		GUI.DragWindow(new Rect(0f, 0f, 10000f, 22f));
	}
}
