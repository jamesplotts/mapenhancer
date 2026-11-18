using UI.Common;
using UI.Map;
using UI.Windows;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace MapEnhancer;

[RequireComponent(typeof(Image))]
public class MapResizer : PanelResizer, IPointerDownHandler, IEventSystemHandler, IPointerUpHandler, IDragHandler
{
	private Vector2 originalSize;

	private Vector2 restorePosition;

	private Vector2 restoreSize;

	private float aspect;

	private Window? window;

	private MapWindow? mapWindow;

	private AspectRatioFitter? aspectRatioFitter;

	private ResizeNotifier? notifier;

	private Vector2 windowMargins;

	private Camera? mapCamera;

	private Canvas? canvas;

	private Vector2 largeWindowPos;

	private Vector2 largeWindowSize;

	private bool isLarge;

	private int originalTextureWidth;

	private int originalTextureHeight;

	private int originalAntiAliasing;

	private float originalCameraAspect;

	private bool hasOriginalWindowState;

	private Vector2 defaultSize;

	public static MapResizer Create()
	{
		MapWindow instance = MapWindow.instance;
		GameObject gameObject = new GameObject("Resizer Handle");
		gameObject.SetActive(value: false);
		MapResizer result = gameObject.AddComponent<MapResizer>();
		gameObject.transform.SetParent(MapWindow.instance._window.transform, worldPositionStays: false);
		gameObject.SetActive(instance._window.IsShown);
		return result;
	}

	private void Awake()
	{
		base.Awake();
		window = GetComponentInParent<Window>();
		mapWindow = GetComponentInParent<MapWindow>();
		mapCamera = MapBuilder.Shared.mapCamera;
		Canvas componentInParent = GetComponentInParent<Canvas>();
		if (window == null || mapWindow == null || mapCamera == null || componentInParent == null)
		{
			enabled = false;
			return;
		}
		canvas = componentInParent.rootCanvas;
		if (canvas == null)
		{
			enabled = false;
			return;
		}
		restorePosition = window.RectTransform.anchoredPosition;
		restoreSize = window.RectTransform.sizeDelta;
		hasOriginalWindowState = true;
		transform.gameObject.SetActive(window.IsShown);
		originalTextureWidth = mapWindow._renderTexture.width;
		originalTextureHeight = mapWindow._renderTexture.height;
		originalAntiAliasing = mapWindow._renderTexture.antiAliasing;
		originalCameraAspect = mapCamera.aspect;
		originalSize = DefaultContentSize(window) + new Vector2(48f, 48f);
		float num = MapEnhancer.Instance.Settings.WindowSizeMin / 800f;
		defaultSize = new Vector2(originalSize.x * num, originalSize.y * num);
		minSize = defaultSize;
		aspect = originalSize.x / originalSize.y;
		windowMargins = originalSize - DefaultContentSize(window);
		base._windowRectTransform.sizeDelta = defaultSize;
		Vector2 vector = defaultSize * 0.5f;
		minSize = vector;
		largeWindowSize = base._windowRectTransform.parent.GetComponent<RectTransform>().rect.size * 0.75f;
		notifier = canvas.gameObject.AddComponent<ResizeNotifier>();
		notifier.RectTransformDimensionsChanged += OnRectCanvasTransformChanged;
		AdjustRenderTexture();
		AddAspectRatioFitter();
		CreateDragHandle();
	}

	private void OnEnable()
	{
		if (!(window == null))
		{
			RectTransform rectTransform = window._rectTransform;
			RectTransform component = base._windowRectTransform.parent.GetComponent<RectTransform>();
			if (rectTransform.sizeDelta.x > component.rect.size.x || rectTransform.sizeDelta.y > component.rect.size.y)
			{
				rectTransform.sizeDelta = component.rect.size;
			}
		}
	}

	public new void OnPointerDown(PointerEventData data)
	{
		UpdateWindowSize();
		base.OnPointerDown(data);
	}

	public new void OnDrag(PointerEventData data)
	{
		base.OnDrag(data);
		AdjustRenderTexture();
	}

	public new void OnPointerUp(PointerEventData data)
	{
		base.OnPointerUp(data);
		if (isLarge)
		{
			largeWindowSize = base._windowRectTransform.sizeDelta;
		}
		AdjustRenderTexture();
	}

	private void UpdateWindowSize()
	{
		if (!(aspectRatioFitter == null))
		{
			Rect rect = base._windowRectTransform.parent.GetComponent<RectTransform>().rect;
			maxSize = new Vector2(rect.max.x - base._windowRectTransform.localPosition.x, base._windowRectTransform.localPosition.y - rect.min.y);
			if (rect.width / rect.height < aspect)
			{
				maxSize.x = Mathf.Min(maxSize.x, maxSize.y * aspect);
				aspectRatioFitter.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
			}
			else
			{
				maxSize.y = Mathf.Min(maxSize.y, maxSize.x / aspect);
				aspectRatioFitter.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
			}
		}
	}

	private void AddAspectRatioFitter()
	{
		aspectRatioFitter = transform.parent.gameObject.AddComponent<AspectRatioFitter>();
		aspectRatioFitter.aspectRatio = aspect;
		aspectRatioFitter.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
	}

	private void AdjustRenderTexture()
	{
		if (!(mapWindow == null) && !(mapCamera == null) && !(canvas == null))
		{
			RenderTexture renderTexture = mapWindow._renderTexture;
			int num = (int)Mathf.Round(canvas.renderingDisplaySize.y - windowMargins.y);
			int num2 = (int)Mathf.Round(canvas.renderingDisplaySize.y * aspect - windowMargins.x);
			if (renderTexture.width != num2 || renderTexture.height != num)
			{
				renderTexture.Release();
				renderTexture.width = num2;
				renderTexture.height = num;
				mapCamera.aspect = (float)renderTexture.width / (float)renderTexture.height;
				renderTexture.antiAliasing = (int)(MapEnhancer.Instance?.Settings.MSAA ?? MsaaQuality._4x);
			}
		}
	}

	private void CleanupRenderTexture()
	{
		if (!(mapWindow == null) && !(mapWindow._renderTexture == null) && originalTextureWidth > 0)
		{
			RenderTexture renderTexture = mapWindow._renderTexture;
			renderTexture.Release();
			renderTexture.width = originalTextureWidth;
			renderTexture.height = originalTextureHeight;
			renderTexture.antiAliasing = originalAntiAliasing;
			renderTexture.Create();
			if (mapCamera != null)
			{
				mapCamera.aspect = originalCameraAspect;
			}
		}
	}

	private void OnRectCanvasTransformChanged(RectTransform transform)
	{
		AdjustRenderTexture();
	}

	private void CreateDragHandle()
	{
		Image component = transform.GetComponent<Image>();
		component.color = new Color(70f / 255f, 69f / 255f, 55f / 255f, 1f / 51f);
		component.sprite = Resources.Load<Sprite>("UI/ResizeWidget");
		RectTransform component2 = GetComponent<RectTransform>();
		component2.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Right, 4f, 22f);
		component2.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Bottom, 4f, 22f);
	}

	public void SetMinimumSize(float size)
	{
		if (window == null || !hasOriginalWindowState)
		{
			return;
		}
		defaultSize = originalSize * (size / 800f);
		minSize = defaultSize;
		minSize = defaultSize * 0.5f;
		if (!isLarge)
		{
			RectTransform rectTransform = window._rectTransform;
			Vector2 sizeDelta = rectTransform.sizeDelta;
			Vector2 vector = new Vector2(Mathf.Max(sizeDelta.x, minSize.x), Mathf.Max(sizeDelta.y, minSize.y));
			if ((vector - sizeDelta).sqrMagnitude > 0.01f)
			{
				rectTransform.sizeDelta = vector;
			}
		}
	}

	public void Toggle()
	{
		if (window == null)
		{
			MapWindow.Show();
		}
		else if (hasOriginalWindowState)
		{
			bool isShown = window.IsShown;
			if (!isShown)
			{
				window.ShowWindow();
				isLarge = false;
			}
			else
			{
				isLarge = !isLarge;
			}
			if (isLarge)
			{
				base._windowRectTransform.anchoredPosition = largeWindowPos;
				base._windowRectTransform.sizeDelta = largeWindowSize;
			}
			else
			{
				largeWindowPos = base._windowRectTransform.anchoredPosition;
				base._windowRectTransform.anchoredPosition = Vector2.zero;
				base._windowRectTransform.sizeDelta = defaultSize;
			}
			if (isShown)
			{
				window.ClampToParentBounds();
			}
		}
	}

	private void OnDestroy()
	{
		if ((bool)aspectRatioFitter)
		{
			Object.DestroyImmediate(aspectRatioFitter);
		}
		if (window != null && hasOriginalWindowState)
		{
			window._rectTransform.anchoredPosition = restorePosition;
			window._rectTransform.sizeDelta = restoreSize;
		}
		if (notifier != null)
		{
			notifier.RectTransformDimensionsChanged -= OnRectCanvasTransformChanged;
			Object.DestroyImmediate(notifier);
		}
		CleanupRenderTexture();
	}

	// 0.6.3 dropped Window.InitialContentSize: use the window's layout default, or its size now.
	private static Vector2 DefaultContentSize(Window window)
	{
		WindowConfig? config = window._layoutConfig;
		if (config.HasValue && !config.Value.IsAutoHeight)
		{
			return config.Value.DefaultSize;
		}
		return window.GetContentSize();
	}
}
