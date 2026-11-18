using System;
using MapEnhancer.Native;
using UnityEngine;

namespace MapEnhancer;

public class ResizeNotifier : MonoBehaviour
{
	private RectTransform? _rectTransform;

	public event Action<RectTransform>? RectTransformDimensionsChanged;

	private void Awake()
	{
		_rectTransform = GetComponent<RectTransform>();
	}

	private void OnRectTransformDimensionsChange()
	{
		Loader.LogDebug("RectTransformDimensionsChange fired on " + name);
		if (_rectTransform != null && RectTransformDimensionsChanged != null)
		{
			RectTransformDimensionsChanged(_rectTransform);
		}
	}
}
