using System;
using Game.Messages;
using Game.State;
using MapEnhancer.Native;
using Track;
using UI;
using UI.ContextMenu;
using UI.Map;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MapEnhancer;

public class JunctionMarker : MonoBehaviour
{
	public static Material? matJunctionGreen;

	public static Material? matJunctionRed;

	public static JunctionMarker? junctionMarkerPrefabL;

	public static JunctionMarker? junctionMarkerPrefabR;

	public Image? left;

	public Image? right;

	public TrackNode? junction;

	private float lastClick;

	public int id { get; private set; }

	public void Start()
	{
		if (junction == null || left == null || right == null)
		{
			enabled = false;
			return;
		}
		SetColors();
		MapIcon[] componentsInChildren = GetComponentsInChildren<MapIcon>();
		foreach (MapIcon obj in componentsInChildren)
		{
			obj.OnClick = (Action)Delegate.Combine(obj.OnClick, new Action(OnMapMarkerPressed));
		}
		TrackNode? trackNode = junction;
		trackNode.OnDidChangeThrown = (Action)Delegate.Combine(trackNode.OnDidChangeThrown, new Action(SetColors));
	}

	private void OnMapMarkerPressed()
	{
		if (junction == null)
		{
			return;
		}
		if (Mouse.current.rightButton.wasReleasedThisFrame)
		{
			RequestSetSwitchUnlocked toggleLocked = new RequestSetSwitchUnlocked(junction.id, !junction.IsCTCSwitchUnlocked);
			if (StateManager.CheckAuthorizedToSendMessage(toggleLocked) && junction.IsCTCSwitch)
			{
				UI.ContextMenu.ContextMenu shared = UI.ContextMenu.ContextMenu.Shared;
				if (UI.ContextMenu.ContextMenu.IsShown)
				{
					shared.Hide();
				}
				shared.Clear();
				shared.AddButton(ContextMenuQuadrant.Brakes, junction.IsCTCSwitchUnlocked ? "Lock Switch" : "Unlock Switch", SpriteName.Select, () =>
				{
					StateManager.ApplyLocal(toggleLocked);
				});
				shared.Show("CTC Switch");
			}
		}
		else if (Loader.Settings.DoubleClick && !(Time.unscaledTime - lastClick < 0.3f))
		{
			lastClick = Time.unscaledTime;
		}
		else
		{
			StateManager.ApplyLocal(new RequestSetSwitch(junction.id, !junction.isThrown));
		}
	}

	private void SetColors()
	{
		if (junction != null && !(left == null) && !(right == null))
		{
			if (!junction.isThrown)
			{
				left.color = new Color(0f, 1f, 0f, 0.8f);
				right.color = new Color(1f, 1f, 1f, 0.5f);
			}
			else
			{
				left.color = new Color(1f, 1f, 1f, 0.5f);
				right.color = new Color(1f, 0f, 0f, 0.8f);
			}
		}
	}

	private void OnDestroy()
	{
		MapIcon[] componentsInChildren = GetComponentsInChildren<MapIcon>();
		foreach (MapIcon obj in componentsInChildren)
		{
			obj.OnClick = (Action)Delegate.Remove(obj.OnClick, new Action(OnMapMarkerPressed));
		}
		if (junction != null)
		{
			TrackNode? trackNode = junction;
			trackNode.OnDidChangeThrown = (Action)Delegate.Remove(trackNode.OnDidChangeThrown, new Action(SetColors));
		}
	}

	public static void CreatePrefab()
	{
		if (junctionMarkerPrefabL != null)
		{
			Loader.LogDebug("Tried to make junctionMarker prefab more than once.");
			return;
		}
		Sprite sprite = MapEnhancer.LoadTexture("arrow.png", "JunctionArrowIcon");
		MapIcon mapIcon = UnityEngine.Object.Instantiate(TrainController.Shared.locomotiveMapIconPrefab, MapEnhancer.prefabHolder.transform);
		if (mapIcon.Text != null)
		{
			UnityEngine.Object.DestroyImmediate(mapIcon.Text.gameObject);
		}
		Image componentInChildren = mapIcon.GetComponentInChildren<Image>();
		componentInChildren.sprite = sprite;
		GameObject gameObject = mapIcon.gameObject;
		gameObject.hideFlags = HideFlags.HideAndDontSave;
		gameObject.name = "Indicators (L)";
		JunctionMarker junctionMarker = gameObject.AddComponent<JunctionMarker>();
		RectTransform component = componentInChildren.GetComponent<RectTransform>();
		component.gameObject.name = "Indicator";
		component.pivot = new Vector2(0.5f, 1f);
		component.sizeDelta = new Vector2(50f, 50f);
		component.localScale = Vector3.one * (MapEnhancer.Instance?.Settings.JunctionMarkerScale ?? 0.6f);
		RectTransform rectTransform = UnityEngine.Object.Instantiate(component, gameObject.transform);
		rectTransform.gameObject.name = "Indicator";
		junctionMarker.left = component.GetComponentInChildren<Image>(includeInactive: true);
		junctionMarker.right = rectTransform.GetComponentInChildren<Image>(includeInactive: true);
		component.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
		rectTransform.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
		junctionMarkerPrefabR = UnityEngine.Object.Instantiate(junctionMarker, MapEnhancer.prefabHolder.transform);
		junctionMarkerPrefabR.gameObject.hideFlags = HideFlags.HideAndDontSave;
		component.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
		rectTransform.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
		junctionMarkerPrefabR.name = "Indicators (R)";
		junctionMarkerPrefabL = junctionMarker;
	}
}
