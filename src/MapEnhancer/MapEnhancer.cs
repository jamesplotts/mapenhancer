using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.RegularExpressions;
using Character;
using Core;
using Game;
using Game.Events;
using Game.Messages;
using Game.Mow;
using Game.State;
using HarmonyLib;
using Helpers;
using KeyValue.Runtime;
using MapEnhancer.Native;
using Model;
using Model.AI;
using Model.Definition.Data;
using Model.Ops;
using Model.Ops.Definition;
using Model.Physics;
using Network;
using RollingStock;
using TMPro;
using Track;
using Track.Signals;
using UI;
using UI.Builder;
using UI.CarInspector;
using UI.Console.Commands;
using UI.Map;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MapEnhancer;

public class MapEnhancer : MonoBehaviour
{
	public enum MapStates
	{
		MAINMENU,
		MAPLOADED,
		MAPUNLOADING
	}

	private sealed class CrossingMarkerCluster
	{
		public readonly List<TrackMarker> Members = new List<TrackMarker>();

		public Vector3 GamePositionSum;

		public Vector3 Center
		{
			get
			{
				if (Members.Count != 0)
				{
					return GamePositionSum / Members.Count;
				}
				return Vector3.zero;
			}
		}
	}

	private class Entry
	{
		public readonly SwitchDescriptor SwitchDescriptor;

		public readonly GameObject JunctionMarker;

		public Entry(SwitchDescriptor switchDescriptor, GameObject junctionMarker)
		{
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Unknown result type (might be due to invalid IL or missing references)
			SwitchDescriptor = switchDescriptor;
			JunctionMarker = junctionMarker;
		}
	}

	[HarmonyPatch(typeof(TrackObjectManager), "Rebuild")]
	private static class TrackObjectManagerRebuildPatch
	{
		private static void Postfix()
		{
			if (MapState == MapStates.MAPLOADED && !(MapBuilder.Shared == null) && !(MapWindow.instance == null))
			{
				Instance?.Rebuild();
				if (MapWindow.instance != null && MapWindow.instance._window.IsShown)
				{
					MapWindow.instance.mapBuilder.Rebuild();
				}
			}
		}
	}

	[HarmonyPatch(typeof(MapBuilder), "ColorForSegment")]
	private static class ColorForSegmentPatch
	{
		private static void Postfix(TrackSegment segment, ref Color __result)
		{
			if (!(Instance == null) && MapState == MapStates.MAPLOADED)
			{
				__result = Instance.OverlayColor(segment, __result);
			}
		}
	}

	[HarmonyPatch(typeof(MapBuilder), "Add", new Type[] { typeof(MapIcon) })]
	private static class MapBuilderAddPatch
	{
		private static void Postfix(MapIcon icon)
		{
			CTCSignal cTCSignal = icon.transform.parent?.GetComponent<CTCSignal>();
			if (!(cTCSignal == null))
			{
				Image componentInChildren = icon.GetComponentInChildren<Image>(includeInactive: true);
				if (!(componentInChildren == null) && !icon.gameObject.GetComponent<SignalIconColorizer>())
				{
					icon.gameObject.AddComponent<SignalIconColorizer>().Setup(cTCSignal, componentInChildren);
				}
			}
		}
	}

	private class TurntableIconScaleOverride : MonoBehaviour
	{
		private const float FIXED_SCALE = 0.5f;

		private Image? _image;

		private void Start()
		{
			_image = GetComponentInChildren<Image>();
		}

		private void LateUpdate()
		{
			if (_image != null)
			{
				_image.transform.localScale = Vector3.one * 0.5f;
			}
			transform.localScale = Vector3.one * 0.5f;
		}
	}

	private class CrossingIconScaleOverride : MonoBehaviour
	{
		private Image? _image;

		private void Start()
		{
			_image = GetComponentInChildren<Image>();
		}

		private void LateUpdate()
		{
			float num = Mathf.Clamp(Loader.Settings.CrossingMarkerScale, 0.1f, 1f);
			if (_image != null)
			{
				_image.transform.localScale = Vector3.one * num;
			}
			transform.localScale = Vector3.one * num;
		}
	}

	private class SignalIconColorizer : MonoBehaviour
	{
		private CTCSignal? signal;

		private Image? icon;

		private SignalAspect lastAspect;

		private Color originalColor;

		private void OnDestroy()
		{
			if (icon != null)
			{
				icon.color = originalColor;
			}
		}

		public void Setup(CTCSignal ctcSignal, Image iconImage)
		{
			signal = ctcSignal;
			icon = iconImage;
			originalColor = iconImage.color;
			lastAspect = signal.CurrentAspect;
			UpdateColor();
		}

		private void Update()
		{
			if (signal != null && signal.CurrentAspect != lastAspect)
			{
				lastAspect = signal.CurrentAspect;
				UpdateColor();
			}
		}

		private void UpdateColor()
		{
			Color color = lastAspect switch
			{
				SignalAspect.Stop => Color.red, 
				SignalAspect.Approach => Color.yellow, 
				SignalAspect.Clear => Color.green, 
				SignalAspect.DivergingApproach => Color.yellow, 
				SignalAspect.DivergingClear => Color.green, 
				SignalAspect.Restricting => new Color(1f, 0.5f, 0f), 
				_ => Color.white, 
			};
			color.a = 0.8f;
			if (icon != null)
			{
				icon.color = color;
			}
		}
	}

	[HarmonyPatch(typeof(MapBuilder), "UpdateForZoom")]
	private static class MapBuilderZoomPatch
	{
		private static void Postfix(MapBuilder __instance)
		{
			Instance?.JunctionsBranch?.SetActive(__instance.NormalizedScale <= Loader.Settings.MarkerCutoff);
			Instance?.Turntables?.SetActive(__instance.NormalizedScale <= Loader.Settings.MarkerCutoff);
			Instance?.Crossings?.SetActive(__instance.NormalizedScale <= Loader.Settings.MarkerCutoff && Loader.Settings.ShowRoadCrossingMarkers);
			Instance?.GradeMarkers?.SetActive(__instance.NormalizedScale <= Loader.Settings.MarkerCutoff && Loader.Settings.ShowGradeMarkers);
		}
	}

	[HarmonyPatch(typeof(Car), "FinishSetup")]
	private static class CarFinishSetupPatch
	{
		private static void Postfix(Car __instance)
		{
			if (Instance != null && MapState == MapStates.MAPLOADED && !__instance.CarType.IsLocomotive)
			{
				AddTraincarMarker(__instance);
			}
		}
	}

	[HarmonyPatch(typeof(BaseLocomotive), "FinishSetup")]
	private static class BaseLocomotiveFinishSetupPatch
	{
		private static void Postfix(Car __instance)
		{
			MapIcon marker = __instance.GetComponentInChildren<MapIcon>();
			if (!(marker == null))
			{
				RememberClickHandler(marker);
				marker.OnClick = OnClick;
				AttachTrainMarkerData(__instance, marker);
			}
			void OnClick()
			{
				if (Instance == null)
				{
					marker.OnClick = () =>
					{
						CarPickable.HandleShowInspector(__instance);
					};
					CarPickable.HandleShowInspector(__instance);
				}
				else
				{
					Instance.mapCameraTarget = __instance;
					if (GameInput.IsShiftDown)
					{
						TrainController.Shared.SelectedCar = __instance;
					}
					if (GameInput.IsControlDown)
					{
						CameraSelector.shared.FollowCar(__instance);
					}
					CarInspector.Show(__instance);
				}
			}
		}
	}

	[HarmonyPatch(typeof(Car), "UpdateMapIconPosition")]
	private static class CarUpdatePositionPatch
	{
		private static bool Prefix(Car __instance, Vector3 position, Quaternion rotation)
		{
			if (__instance.MapIcon == null)
			{
				return false;
			}
			if (__instance.CarType.IsLocomotive)
			{
				__instance.MapIcon.transform.SetPositionAndRotation(position + Vector3.up * 4000f, Quaternion.Euler(-90f, rotation.eulerAngles.y, 0f));
			}
			else
			{
				__instance.MapIcon.transform.SetPositionAndRotation(position + Vector3.up * 3000f, Quaternion.Euler(-90f, rotation.eulerAngles.y, 0f));
			}
			return false;
		}
	}

	[HarmonyPatch(typeof(MapBuilder), "Zoom")]
	public static class ChangeMinMaxMapZoom
	{
		private static float MinimumZoom()
		{
			return Loader.Settings.MapZoomMin;
		}

		private static float MaximumZoom()
		{
			return Loader.Settings.MapZoomMax;
		}

		private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			List<CodeInstruction> list = instructions.ToList();
			List<CodeInstruction> list2 = list.Where((CodeInstruction i) => i.opcode == OpCodes.Ldc_R4 && object.Equals(i.operand, 50f)).ToList();
			List<CodeInstruction> list3 = list.Where((CodeInstruction i) => i.opcode == OpCodes.Ldc_R4 && object.Equals(i.operand, 10000f)).ToList();
			if (list2.Count != 1 || list3.Count != 1)
			{
				throw new InvalidOperationException("Unsupported map zoom implementation.");
			}
			list2[0].opcode = OpCodes.Call;
			list2[0].operand = AccessTools.Method(typeof(ChangeMinMaxMapZoom), "MinimumZoom");
			list3[0].opcode = OpCodes.Call;
			list3[0].operand = AccessTools.Method(typeof(ChangeMinMaxMapZoom), "MaximumZoom");
			return list;
		}
	}

	[HarmonyPatch(typeof(MapBuilder), "NormalizedScale", MethodType.Getter)]
	private static class ChangeMinMaxMapZoom2
	{
		private static bool Prefix(Camera ___mapCamera, ref float __result)
		{
			__result = Mathf.InverseLerp(Loader.Settings.MapZoomMin, Loader.Settings.MapZoomMax, ___mapCamera.orthographicSize);
			return false;
		}
	}

	[HarmonyPatch(typeof(MapBuilder), "IconScale", MethodType.Getter)]
	private static class ChangeMinMaxMapZoom3
	{
		private static bool Prefix(MapBuilder __instance, ref float __result)
		{
			if (Instance == null)
			{
				return true;
			}
			float a = Mathf.LerpUnclamped(0.2f, 4f, InverseLerpUnclamped(50f, 10000f, Loader.Settings.MapZoomMin));
			float b = Mathf.LerpUnclamped(0.2f, 4f, InverseLerpUnclamped(50f, 10000f, Loader.Settings.MapZoomMax));
			__result = Mathf.Lerp(a, b, __instance.NormalizedScale);
			return false;
		}

		public static float InverseLerpUnclamped(float a, float b, float value)
		{
			if (a != b)
			{
				return (value - a) / (b - a);
			}
			return 0f;
		}
	}

	[HarmonyPatch(typeof(MapLabel), "SetZoom")]
	private static class ChangeMinMaxMapZoom4
	{
		private static bool Prefix(ref float s)
		{
			s = s / 4f * 3f;
			return true;
		}
	}

	[HarmonyPatch(typeof(FlarePickable), "Configure")]
	private static class FlareAddUpdatePatch
	{
		private static void Postfix(FlarePickable __instance)
		{
			if (Instance != null && MapState == MapStates.MAPLOADED)
			{
				AddFlareMarker(__instance);
			}
		}
	}

	[HarmonyPatch(typeof(FlareManager), "PlaceFlare", new Type[] { typeof(Camera) })]
	public static class PlaceFlareProtectionPatch
	{
		private static bool Prefix(Camera theCamera)
		{
			if (!GameInput.IsMouseOverGameWindow() || theCamera == null)
			{
				return false;
			}
			return true;
		}
	}

	[HarmonyPatch(typeof(MapDrag), "OnPointerClick")]
	private static class MapDragPointerClickPatch
	{
		private static bool Prefix(MapDrag __instance, PointerEventData data)
		{
			if (data == null || Instance == null || MapState != MapStates.MAPLOADED)
			{
				return true;
			}
			if (data.button == PointerEventData.InputButton.Left && GameInput.IsControlDown && Loader.Settings.CtrlClickCenterMap)
			{
				TrackLocationPicker shared = TrackLocationPicker.Shared;
				if (shared != null && shared.IsPicking)
				{
					return true;
				}
				if (__instance._isDragging)
				{
					return false;
				}
				MapWindow mapWindow = MapWindow.instance;
				if (mapWindow != null && mapWindow.mapBuilder != null && mapWindow.mapBuilder.mapCamera != null)
				{
					Vector2 normalized = __instance.NormalizedMousePosition();
					Vector3 origin = mapWindow.mapBuilder.mapCamera.ViewportPointToRay(new Vector3(normalized.x, normalized.y, 0f)).origin;
					Vector3 gamePoint = WorldTransformer.WorldToGame(origin);
					Instance.mapCameraTarget = null;
					mapWindow._zoomVelocity = 0f;
					mapWindow.mapBuilder.SetMapCenter(gamePoint);
					Loader.LogDebug($"Ctrl+left-click map center to {gamePoint}");
				}
				return false;
			}
			if (data.button != PointerEventData.InputButton.Right || !Loader.Settings.RightClickJumpCamera)
			{
				return true;
			}
			if (__instance._isDragging)
			{
				return false;
			}
			MapWindow mapWindow2 = MapWindow.instance;
			if (mapWindow2 != null && CameraSelector.shared != null)
			{
				Vector2 normalized2 = __instance.NormalizedMousePosition();
				if (mapWindow2.TryGetGamePointForViewportNormalizedPoint(normalized2, out Vector3 point))
				{
					Loader.LogDebug($"Right-click map jump to {point}");
					CameraSelector.shared.JumpToPoint(point, Quaternion.identity, CameraSelector.CameraIdentifier.Strategy);
				}
			}
			return false;
		}
	}

	[HarmonyPatch(typeof(MapIcon), "FixTextRotation")]
	public static class FixTextRotationPatch
	{
		private static bool Prefix(TMP_Text ____text)
		{
			if (____text != null)
			{
				float num = Mathf.DeltaAngle(____text.transform.rotation.eulerAngles.y, 180f);
				if (-90f < num && num < 90f)
				{
					____text.transform.localRotation = Quaternion.Euler(____text.transform.localRotation.eulerAngles + new Vector3(0f, 0f, 180f));
				}
			}
			return false;
		}
	}

	private class GradeInfo
	{
		public float Grade;

		public Vector3 Midpoint;

		public float Length;
	}

	private class TrainInfo
	{
		public Car LeadLoco;

		public string TrainName = "";

		public string DriveMode = "";

		public string DriverName = "";

		public float SpeedMph;

		public float LengthFt;

		public float WeightTons;

		public int CarCount;

		public int PassengerCount;

		public int PassengerCapacity;

		public string Destination = "";

		public FuelInfo? Fuel;

		public List<CargoGroupEntry> CargoSummary = new List<CargoGroupEntry>();

		public List<string> DestinationSummary = new List<string>();

		public bool HasFreightCars;

		public int LoadedCarCount;

		public int EmptyCarCount;

		public List<FreightCarInfo> FreightCars = new List<FreightCarInfo>();
	}

	private class FuelInfo
	{
		public bool IsSteam;

		public float CoalPercent;

		public float WaterPercent;

		public float DieselPercent;
	}

	private class CargoGroupEntry
	{
		public string Label = "";

		public int Count;
	}

	private class FreightCarInfo
	{
		public Car Car;

		public string CargoName = "";

		public string DestinationName = "";

		public string CarTypeName = "";

		public string CarNumber = "";

		public float LoadWeightTons;

		public float CapacityTons;

		public string Status = "Unknown";

		public bool HandBrakeApplied;

		public bool HasHotbox;

		public int JournalOilPercent;
	}

	private class TrainMarkerData : MonoBehaviour
	{
		public Car? Car;
	}

	internal Loader.MapEnhancerSettings Settings = new Loader.MapEnhancerSettings();

	public GameObject? Junctions;

	public GameObject? JunctionsBranch;

	public GameObject? JunctionsMainline;

	public GameObject? Turntables;

	public GameObject? Crossings;

	public GameObject? GradeMarkers;

	private List<Entry> junctionMarkers = new List<Entry>();

	private CullingGroup? cullingGroup;

	private BoundingSphere[] cullingSpheres = Array.Empty<BoundingSphere>();

	private MapResizer? resizer;

	private bool mapFollowMode;

	private Component? mapCameraTarget;

	public RectTransform? mapSettings;

	private TMP_Dropdown? _overlayDropdown;

	private static readonly TrackOverlayMode[] OverlayModes = new TrackOverlayMode[5]
	{
		TrackOverlayMode.Routes,
		TrackOverlayMode.Grade,
		TrackOverlayMode.TrackClass,
		TrackOverlayMode.Condition,
		TrackOverlayMode.Cleanliness
	};

	private Sprite? dropdownSprite;

	private HashSet<string> moddedSpawnPointNames = new HashSet<string>();

	private static Dictionary<string, List<string>> _spawnPointCategories = new Dictionary<string, List<string>>();

	private bool _modSpawnPointsLoaded;

	private readonly HashSet<string> _spawnPointSummaryLogKeys = new HashSet<string>();

	private static GameObject? _prefabHolder;

	private static MapIcon? _traincarPrefab;

	private static MapIcon? _flarePrefab;

	private static MapIcon? _turntablePrefab;

	private static MapIcon? _crossingPrefab;

	private Coroutine? traincarColorUpdater;

	private static List<TurntableHelper> _turntableHelpers = new List<TurntableHelper>();

	private readonly List<MapIcon> _crossingMarkers = new List<MapIcon>();

	private GameObject? _switchResetAuditStorageGo;

	private SwitchResetAuditStorage? _switchResetAuditStorage;

	private IDisposable? _switchResetAuditObserver;

	private readonly HashSet<string> _processedSwitchResetRequestIds = new HashSet<string>();

	private readonly HashSet<string> _processedSwitchResetLogIds = new HashSet<string>();

	private DateTime _sessionStartTime;

	private bool _hasLoggedOldSwitchResetReplayIgnored;

	private int _switchResetRequestSlot;

	private int _switchResetLogSlot;

	private int _hostSwitchResetActionCount;

	private int _hostSwitchesResetTotal;

	private Coroutine? _turntableMapRefreshCoroutine;

	private const string SwitchResetAuditRequestPrefix = "request:";

	private const string SwitchResetAuditLogPrefix = "log:";

	private const int MaxSwitchResetAuditEntries = 200;

	private const int MaxProcessedSwitchResetIds = 1000;

	private static HashSet<string>? _mainlineSegments;

	private static HashSet<string> _industrialSegments = new HashSet<string>();

	private static HashSet<string> _passengerStopSegments = new HashSet<string>();

	private static Dictionary<string, Color> _industrialSegmentColors = new Dictionary<string, Color>();

	private static Dictionary<string, GradeInfo> _segmentGrades = new Dictionary<string, GradeInfo>();

	private static Dictionary<string, string> _industrialSegmentNames = new Dictionary<string, string>();

	private static Dictionary<string, string> _passengerStopSegmentNames = new Dictionary<string, string>();

	private Dictionary<string, TrainInfo> _trainInfoCache = new Dictionary<string, TrainInfo>();

	private readonly Dictionary<string, string> _consistRefreshLogSignatures = new Dictionary<string, string>(StringComparer.Ordinal);

	private Coroutine? _trainInfoUpdater;

	private GameObject? _trainTooltipGo;

	private TextMeshProUGUI? _trainTooltipText;

	private RectTransform? _trainTooltipRect;

	private bool _lastShowAdvancedMapWindowSettings = true;

	private static HashSet<string>? _mainlineSwitches;

	private GameObject? _gradeTooltipGo;

	private TextMeshProUGUI? _gradeTooltipText;

	private RectTransform? _gradeTooltipRect;

	private GameObject? _gradeLegendGo;

	private float _lastMapTabsBottom = -1f;

	private readonly Vector3[] _overlayCornersA = new Vector3[4];

	private readonly Vector3[] _overlayCornersB = new Vector3[4];

	private readonly List<MapIcon> _gradeMarkers = new List<MapIcon>();

	private readonly Dictionary<FlarePickable, MapIcon> _ownedFlareIcons = new Dictionary<FlarePickable, MapIcon>();

	private readonly Dictionary<Car, MapIcon> _ownedCarIcons = new Dictionary<Car, MapIcon>();

	private readonly Dictionary<MapIcon, Action> _originalClicks = new Dictionary<MapIcon, Action>();

	private static readonly List<UnityEngine.Object> OwnedAssets = new List<UnityEngine.Object>();

	private MapBuilder? _originalBuilder;

	private float _originalLineMin;

	private float _originalLineMax;

	private bool _mapLoadPending;

	private bool _visualRefreshPending;

	private float _nextOverlayRefresh;

	private static readonly Color[] MaintenanceColors = new Color[5]
	{
		new Color(0.75f, 0.15f, 0.18f),
		new Color(0.9f, 0.4f, 0.1f),
		new Color(0.9f, 0.75f, 0.15f),
		new Color(0.35f, 0.7f, 0.3f),
		new Color(0.1f, 0.65f, 0.85f)
	};

	private static readonly Color[] ClassColors = new Color[6]
	{
		new Color(0.7f, 0.15f, 0.15f),
		new Color(0.9f, 0.4f, 0.1f),
		new Color(0.9f, 0.75f, 0.15f),
		new Color(0.35f, 0.7f, 0.3f),
		new Color(0.15f, 0.7f, 0.8f),
		new Color(0.4f, 0.4f, 0.9f)
	};

	public static MapStates MapState { get; private set; } = MapStates.MAINMENU;

	internal static GameObject prefabHolder
	{
		get
		{
			if (_prefabHolder == null)
			{
				_prefabHolder = new GameObject("Prefab Holder");
				_prefabHolder.hideFlags = HideFlags.HideAndDontSave;
				_prefabHolder.SetActive(value: false);
			}
			return _prefabHolder;
		}
	}

	public static MapIcon? traincarPrefab
	{
		get
		{
			if (_traincarPrefab == null)
			{
				CreateTraincarPrefab();
			}
			return _traincarPrefab;
		}
	}

	public static MapIcon? flarePrefab
	{
		get
		{
			if (_flarePrefab == null)
			{
				CreateFlarePrefab();
			}
			return _flarePrefab;
		}
	}

	public static MapIcon? turntablePrefab
	{
		get
		{
			if (_turntablePrefab == null)
			{
				CreateTurntablePrefab();
			}
			return _turntablePrefab;
		}
	}

	public static MapIcon? crossingPrefab
	{
		get
		{
			if (_crossingPrefab == null)
			{
				CreateCrossingPrefab();
			}
			return _crossingPrefab;
		}
	}

	public static HashSet<string> mainlineSegments
	{
		get
		{
			if (_mainlineSegments == null)
			{
				populateSegmentsAndSwitches();
			}
			return _mainlineSegments;
		}
	}

	public static HashSet<string> mainlineSwitches
	{
		get
		{
			if (_mainlineSwitches == null)
			{
				populateSegmentsAndSwitches();
			}
			return _mainlineSwitches;
		}
	}

	public static MapEnhancer Instance => Loader.Instance;

	private static void populateSegmentsAndSwitches()
	{
		_mainlineSegments = new HashSet<string>();
		_mainlineSwitches = new HashSet<string>();
		CTCBlock[] array = UnityEngine.Object.FindObjectsByType<CTCBlock>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		Loader.LogDebug($"Found {array.Length} CTC blocks for mainline identification");
		foreach (TrackSpan item in array.SelectMany((CTCBlock block) => block.Spans))
		{
			foreach (TrackSegment segment in item.GetSegments())
			{
				_mainlineSegments.Add(segment.id);
				_mainlineSwitches.Add(segment.a.id);
				_mainlineSwitches.Add(segment.b.id);
			}
		}
		Loader.LogDebug($"Identified {_mainlineSegments.Count} mainline segments and {_mainlineSwitches.Count} mainline switches");
	}

	private float ComputeSegmentGrade(TrackSegment segment)
	{
		if (segment == null || segment.a == null || segment.b == null)
		{
			return 0f;
		}
		Vector3 position = segment.a.Position;
		Vector3 position2 = segment.b.Position;
		float num = position2.y - position.y;
		float num2 = Vector3.Distance(new Vector3(position.x, 0f, position.z), new Vector3(position2.x, 0f, position2.z));
		if (num2 < 0.1f)
		{
			return 0f;
		}
		return num / num2 * 100f;
	}

	private void ComputeSegmentGrades()
	{
		_segmentGrades.Clear();
		foreach (TrackSegment segment in Graph.Shared.Segments)
		{
			if (segment != null && segment.a != null && segment.b != null)
			{
				Vector3 position = segment.a.Position;
				Vector3 position2 = segment.b.Position;
				float num = position2.y - position.y;
				float num2 = Vector2.Distance(new Vector2(position.x, position.z), new Vector2(position2.x, position2.z));
				if (!(num2 < 1f))
				{
					float grade = num / num2 * 100f;
					float length = Vector3.Distance(position, position2);
					_segmentGrades[segment.id] = new GradeInfo
					{
						Grade = grade,
						Midpoint = (position + position2) / 2f,
						Length = length
					};
				}
			}
		}
		Loader.LogDebug($"Computed grades for {_segmentGrades.Count} segments");
	}

	private float DistanceToLineSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
	{
		float num = (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);
		if (num == 0f)
		{
			return Vector2.Distance(new Vector2(p.x, p.z), new Vector2(a.x, a.z));
		}
		float value = ((p.x - a.x) * (b.x - a.x) + (p.z - a.z) * (b.z - a.z)) / num;
		value = Mathf.Clamp01(value);
		float num2 = p.x - (a.x + value * (b.x - a.x));
		float num3 = p.z - (a.z + value * (b.z - a.z));
		return Mathf.Sqrt(num2 * num2 + num3 * num3);
	}

	private float MeasureMapTabsBottomFromWindowTop()
	{
		MapWindow instance = MapWindow.instance;
		UI.Windows.Window window = ((instance != null) ? instance._window : null);
		RectTransform rectTransform = ((window != null) ? window.contentRectTransform : null);
		if (window == null || rectTransform == null)
		{
			return 0f;
		}
		Transform transform = rectTransform.Find("Map Tabs Bar");
		if (transform == null || !transform.gameObject.activeInHierarchy)
		{
			return 0f;
		}
		RectTransform rectTransform2 = transform as RectTransform;
		RectTransform rectTransform3 = window.transform as RectTransform;
		if (rectTransform2 == null || rectTransform3 == null)
		{
			return 0f;
		}
		rectTransform3.GetWorldCorners(_overlayCornersA);
		rectTransform2.GetWorldCorners(_overlayCornersB);
		float y = rectTransform3.InverseTransformPoint(_overlayCornersA[1]).y;
		float y2 = rectTransform3.InverseTransformPoint(_overlayCornersB[0]).y;
		float num = y - y2;
		return (num > 1f) ? num : 0f;
	}

	private void UpdateOverlayTopOffsets(bool force = false)
	{
		float num = MeasureMapTabsBottomFromWindowTop();
		if (!force && Mathf.Abs(num - _lastMapTabsBottom) < 0.5f)
		{
			return;
		}
		_lastMapTabsBottom = num;
		float num2 = ((num > 0f) ? Mathf.Max(40f, num + 6f) : 40f);
		float num3 = num2 + 70f;
		float inset = ((num > 0f) ? Mathf.Max(27f, num + 4f) : 27f);
		if (_gradeTooltipRect != null)
		{
			_gradeTooltipRect.anchoredPosition = new Vector2(10f, 0f - num2);
		}
		if (_trainTooltipRect != null)
		{
			_trainTooltipRect.anchoredPosition = new Vector2(10f, 0f - num3);
		}
		if (mapSettings != null)
		{
			float size = (Settings.ShowAdvancedMapWindowSettings ? 210f : 134f);
			mapSettings.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Top, inset, size);
		}
	}

	private void CreateGradeTooltip()
	{
		if (!(_gradeTooltipGo != null))
		{
			_gradeTooltipGo = new GameObject("Grade Tooltip", typeof(RectTransform));
			_gradeTooltipRect = _gradeTooltipGo.GetComponent<RectTransform>();
			_gradeTooltipRect.SetParent(MapWindow.instance._window.transform, worldPositionStays: false);
			_gradeTooltipRect.anchorMin = new Vector2(0f, 1f);
			_gradeTooltipRect.anchorMax = new Vector2(0f, 1f);
			_gradeTooltipRect.pivot = new Vector2(0f, 1f);
			_gradeTooltipRect.anchoredPosition = new Vector2(10f, -40f);
			_gradeTooltipGo.AddComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
			GameObject gameObject = new GameObject("Text", typeof(RectTransform));
			gameObject.transform.SetParent(_gradeTooltipGo.transform, worldPositionStays: false);
			_gradeTooltipText = gameObject.AddComponent<TextMeshProUGUI>();
			_gradeTooltipText.fontSize = 12f;
			_gradeTooltipText.color = Color.white;
			_gradeTooltipText.alignment = TextAlignmentOptions.Center;
			_gradeTooltipText.raycastTarget = false;
			ContentSizeFitter contentSizeFitter = gameObject.AddComponent<ContentSizeFitter>();
			contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			VerticalLayoutGroup verticalLayoutGroup = _gradeTooltipGo.AddComponent<VerticalLayoutGroup>();
			verticalLayoutGroup.childAlignment = TextAnchor.MiddleCenter;
			verticalLayoutGroup.padding = new RectOffset(10, 10, 8, 8);
			verticalLayoutGroup.childControlWidth = true;
			verticalLayoutGroup.childControlHeight = true;
			ContentSizeFitter contentSizeFitter2 = _gradeTooltipGo.AddComponent<ContentSizeFitter>();
			contentSizeFitter2.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			contentSizeFitter2.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			_gradeTooltipGo.SetActive(value: false);
			UpdateOverlayTopOffsets(force: true);
		}
	}

	private void CreateTrainTooltip()
	{
		if (!(_trainTooltipGo != null))
		{
			_trainTooltipGo = new GameObject("Train Tooltip", typeof(RectTransform));
			_trainTooltipRect = _trainTooltipGo.GetComponent<RectTransform>();
			_trainTooltipRect.SetParent(MapWindow.instance._window.transform, worldPositionStays: false);
			_trainTooltipRect.anchorMin = new Vector2(0f, 1f);
			_trainTooltipRect.anchorMax = new Vector2(0f, 1f);
			_trainTooltipRect.pivot = new Vector2(0f, 1f);
			_trainTooltipRect.anchoredPosition = new Vector2(10f, -110f);
			_trainTooltipGo.AddComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
			GameObject gameObject = new GameObject("Text", typeof(RectTransform));
			gameObject.transform.SetParent(_trainTooltipGo.transform, worldPositionStays: false);
			_trainTooltipText = gameObject.AddComponent<TextMeshProUGUI>();
			_trainTooltipText.fontSize = 12f;
			_trainTooltipText.color = Color.white;
			_trainTooltipText.alignment = TextAlignmentOptions.Left;
			_trainTooltipText.raycastTarget = false;
			ContentSizeFitter contentSizeFitter = gameObject.AddComponent<ContentSizeFitter>();
			contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			VerticalLayoutGroup verticalLayoutGroup = _trainTooltipGo.AddComponent<VerticalLayoutGroup>();
			verticalLayoutGroup.childAlignment = TextAnchor.MiddleCenter;
			verticalLayoutGroup.padding = new RectOffset(10, 10, 8, 8);
			verticalLayoutGroup.childControlWidth = true;
			verticalLayoutGroup.childControlHeight = true;
			ContentSizeFitter contentSizeFitter2 = _trainTooltipGo.AddComponent<ContentSizeFitter>();
			contentSizeFitter2.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			contentSizeFitter2.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			_trainTooltipGo.SetActive(value: false);
			UpdateOverlayTopOffsets(force: true);
		}
	}

	private void ShowTrainTooltip(TrainInfo info)
	{
		if (_trainTooltipGo == null)
		{
			CreateTrainTooltip();
		}
		if (_trainTooltipText != null)
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("<b>" + info.TrainName + "</b>");
			if (Settings.ShowTrainDriver)
			{
				if (!string.IsNullOrWhiteSpace(info.DriverName))
				{
					stringBuilder.Append("\n\n" + Header("Driver"));
					stringBuilder.Append("\n" + info.DriverName);
				}
				if (!string.IsNullOrWhiteSpace(info.DriveMode))
				{
					stringBuilder.Append("\n\n" + Header("Mode"));
					stringBuilder.Append("\n" + info.DriveMode);
				}
			}
			if (Settings.ShowFuel && info.Fuel != null)
			{
				stringBuilder.Append("\n\n" + Header("Fuel"));
				if (info.Fuel.IsSteam)
				{
					List<string> list = new List<string>();
					if (info.Fuel.CoalPercent >= 0f)
					{
						list.Add($"Coal <color={FuelColor(info.Fuel.CoalPercent)}>{info.Fuel.CoalPercent:F0}%</color>");
					}
					if (info.Fuel.WaterPercent >= 0f)
					{
						list.Add($"Water <color={FuelColor(info.Fuel.WaterPercent)}>{info.Fuel.WaterPercent:F0}%</color>");
					}
					if (list.Count > 0)
					{
						stringBuilder.Append("\n" + string.Join("  |  ", list));
					}
				}
				else if (info.Fuel.DieselPercent >= 0f)
				{
					stringBuilder.Append($"\nDiesel <color={FuelColor(info.Fuel.DieselPercent)}>{info.Fuel.DieselPercent:F0}%</color>");
				}
			}
			if (Settings.ShowTrainStats)
			{
				stringBuilder.Append("\n\n" + Header("Statistics"));
				stringBuilder.Append($"\nSpeed      {info.SpeedMph:F0} mph");
				stringBuilder.Append($"\nLength     {info.LengthFt:F0} ft");
				stringBuilder.Append($"\nWeight     {info.WeightTons:F0} T");
				stringBuilder.Append($"\nCars       {info.CarCount}");
				if (info.PassengerCapacity > 0)
				{
					float num = (float)info.PassengerCount / (float)info.PassengerCapacity * 100f;
					stringBuilder.Append($"\nPassengers {info.PassengerCount}/{info.PassengerCapacity} ({num:F0}%)");
				}
				else if (info.PassengerCount > 0)
				{
					stringBuilder.Append($"\nPassengers {info.PassengerCount}");
				}
			}
			if (Settings.ShowTrainCargoSummary && info.HasFreightCars && info.CargoSummary.Count > 0)
			{
				stringBuilder.Append("\n\n" + Header("Consist"));
				foreach (CargoGroupEntry item in info.CargoSummary)
				{
					stringBuilder.Append($"\n• {item.Count}x {item.Label}");
				}
			}
			if (Settings.ShowDestinations && info.HasFreightCars && info.DestinationSummary.Count > 0)
			{
				stringBuilder.Append("\n\n" + Header("Destinations"));
				foreach (string item2 in info.DestinationSummary)
				{
					stringBuilder.Append("\n• " + item2);
				}
			}
			_trainTooltipText.richText = true;
			_trainTooltipText.text = stringBuilder.ToString();
		}
		if (_trainTooltipGo != null && !_trainTooltipGo.activeSelf)
		{
			_trainTooltipGo.SetActive(value: true);
		}
		static string FuelColor(float pct)
		{
			if (pct >= 60f)
			{
				return "#66BB6A";
			}
			if (pct >= 30f)
			{
				return "#FFD54F";
			}
			return "#EF5350";
		}
		static string Header(string text)
		{
			return "<color=#9CDCFE>" + text + "</color>";
		}
	}

	private void HideTrainTooltip()
	{
		if (_trainTooltipGo != null && _trainTooltipGo.activeSelf)
		{
			_trainTooltipGo.SetActive(value: false);
		}
	}

	private void ShowFreightCarTooltip(FreightCarInfo fci)
	{
		if (_trainTooltipGo == null)
		{
			CreateTrainTooltip();
		}
		if (_trainTooltipText != null)
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("<b><color=#9CDCFE>" + fci.CarTypeName + "</color></b>");
			if (!string.IsNullOrWhiteSpace(fci.CarNumber))
			{
				stringBuilder.Append("\n" + fci.CarNumber);
			}
			string text = (string.IsNullOrWhiteSpace(fci.Status) ? "None" : fci.Status);
			string text2 = text switch
			{
				"Delivered" => "#4CAF50", 
				"Pending" => "#FFC107", 
				"None" => "#9E9E9E", 
				_ => "#FFFFFF", 
			};
			stringBuilder.Append("\n\n<color=#9CDCFE>Status</color>\n");
			stringBuilder.Append("<color=" + text2 + ">" + text + "</color>");
			stringBuilder.Append("\n\n<color=#9CDCFE>Destination</color>\n");
			if (!string.IsNullOrWhiteSpace(fci.DestinationName))
			{
				stringBuilder.Append(fci.DestinationName);
			}
			else
			{
				stringBuilder.Append("<color=#9E9E9E>None</color>");
			}
			stringBuilder.Append("\n\n<color=#9CDCFE>Cargo</color>\n");
			string value = (string.IsNullOrWhiteSpace(fci.CargoName) ? "<color=#9E9E9E>Empty</color>" : fci.CargoName);
			stringBuilder.Append(value);
			stringBuilder.Append("\n\n<color=#9CDCFE>Capacity</color>\n");
			if (fci.CapacityTons > 0f)
			{
				if (fci.LoadWeightTons <= 0f)
				{
					stringBuilder.Append($"Empty (0 / {fci.CapacityTons:F0} T)");
				}
				else
				{
					float num = fci.LoadWeightTons / fci.CapacityTons * 100f;
					stringBuilder.Append($"{fci.LoadWeightTons:F0} / {fci.CapacityTons:F0} T ({num:F0}%)");
				}
			}
			else
			{
				stringBuilder.Append("<color=#9E9E9E>Unknown</color>");
			}
			stringBuilder.Append("\n\n<color=#9CDCFE>Car Type</color>\n");
			if (!string.IsNullOrWhiteSpace(fci.CarTypeName))
			{
				stringBuilder.Append(fci.CarTypeName);
			}
			else
			{
				stringBuilder.Append("<color=#9E9E9E>Unknown</color>");
			}
			stringBuilder.Append("\n\n<color=#9CDCFE>Health</color>\n");
			string text3 = ((fci.JournalOilPercent >= 0) ? $"{fci.JournalOilPercent}%" : "Unknown");
			stringBuilder.Append("Journal Oil    " + text3 + "\n");
			List<string> list = new List<string>();
			if (fci.HasHotbox)
			{
				list.Add("<color=#EF5350>• Hotbox Detected</color>");
			}
			else if (fci.JournalOilPercent >= 0)
			{
				if (fci.JournalOilPercent < 10)
				{
					list.Add($"<color=#EF5350>• Hotbox Risk ({fci.JournalOilPercent}% oil)</color>");
				}
				else if (fci.JournalOilPercent < 25)
				{
					list.Add($"<color=#FF9800>• Critical Journal Oil ({fci.JournalOilPercent}%)</color>");
				}
				else if (fci.JournalOilPercent < 50)
				{
					list.Add($"<color=#FFD54F>• Low Journal Oil ({fci.JournalOilPercent}%)</color>");
				}
			}
			if (fci.HandBrakeApplied)
			{
				list.Add("<color=#FFD54F>• Hand Brake Applied</color>");
			}
			if (list.Count > 0)
			{
				stringBuilder.Append("\n\n<color=#9CDCFE>Alerts</color>");
				foreach (string item in list)
				{
					stringBuilder.Append("\n" + item);
				}
			}
			_trainTooltipText.richText = true;
			_trainTooltipText.text = stringBuilder.ToString();
		}
		if (_trainTooltipGo != null && !_trainTooltipGo.activeSelf)
		{
			_trainTooltipGo.SetActive(value: true);
		}
	}

	private void CreateGradeLegend()
	{
		if (!(_gradeLegendGo != null))
		{
			_gradeLegendGo = new GameObject("Grade Legend", typeof(RectTransform));
			RectTransform component = _gradeLegendGo.GetComponent<RectTransform>();
			component.SetParent(MapWindow.instance._window.transform, worldPositionStays: false);
			component.anchorMin = new Vector2(0f, 0f);
			component.anchorMax = new Vector2(0f, 0f);
			component.pivot = new Vector2(0f, 0f);
			component.anchoredPosition = new Vector2(10f, 10f);
			_gradeLegendGo.AddComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
			VerticalLayoutGroup verticalLayoutGroup = _gradeLegendGo.AddComponent<VerticalLayoutGroup>();
			verticalLayoutGroup.padding = new RectOffset(10, 10, 10, 10);
			verticalLayoutGroup.spacing = 6f;
			verticalLayoutGroup.childAlignment = TextAnchor.MiddleLeft;
			verticalLayoutGroup.childControlWidth = true;
			verticalLayoutGroup.childControlHeight = true;
			ContentSizeFitter contentSizeFitter = _gradeLegendGo.AddComponent<ContentSizeFitter>();
			contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			GameObject gameObject = new GameObject("Title", typeof(RectTransform));
			gameObject.transform.SetParent(_gradeLegendGo.transform, worldPositionStays: false);
			TextMeshProUGUI textMeshProUGUI = gameObject.AddComponent<TextMeshProUGUI>();
			textMeshProUGUI.text = "<b>" + ((Settings.Overlay == TrackOverlayMode.Cleanliness) ? "Vegetation clearance" : Settings.Overlay.ToString()) + "</b>";
			textMeshProUGUI.fontSize = 11f;
			textMeshProUGUI.color = Color.white;
			textMeshProUGUI.alignment = TextAlignmentOptions.Left;
			ContentSizeFitter contentSizeFitter2 = gameObject.AddComponent<ContentSizeFitter>();
			contentSizeFitter2.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			contentSizeFitter2.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			AddOverlayLegendItems();
			_gradeLegendGo.SetActive(value: false);
		}
	}

	private void AddLegendItem(string label, Color color)
	{
		if (!(_gradeLegendGo == null))
		{
			GameObject gameObject = new GameObject(label, typeof(RectTransform));
			gameObject.transform.SetParent(_gradeLegendGo.transform, worldPositionStays: false);
			HorizontalLayoutGroup horizontalLayoutGroup = gameObject.AddComponent<HorizontalLayoutGroup>();
			horizontalLayoutGroup.spacing = 8f;
			horizontalLayoutGroup.childAlignment = TextAnchor.MiddleLeft;
			horizontalLayoutGroup.childControlWidth = false;
			horizontalLayoutGroup.childControlHeight = false;
			GameObject gameObject2 = new GameObject("ColorBox", typeof(RectTransform));
			gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			gameObject2.AddComponent<Image>().color = color;
			gameObject2.GetComponent<RectTransform>().sizeDelta = new Vector2(12f, 12f);
			GameObject gameObject3 = new GameObject("Text", typeof(RectTransform));
			gameObject3.transform.SetParent(gameObject.transform, worldPositionStays: false);
			TextMeshProUGUI textMeshProUGUI = gameObject3.AddComponent<TextMeshProUGUI>();
			textMeshProUGUI.text = label;
			textMeshProUGUI.fontSize = 10f;
			textMeshProUGUI.color = Color.white;
			textMeshProUGUI.alignment = TextAlignmentOptions.Left;
			ContentSizeFitter contentSizeFitter = gameObject3.AddComponent<ContentSizeFitter>();
			contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			ContentSizeFitter contentSizeFitter2 = gameObject.AddComponent<ContentSizeFitter>();
			contentSizeFitter2.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
			contentSizeFitter2.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		}
	}

	private void UpdateGradeLegendColors()
	{
		if (_gradeLegendGo != null)
		{
			UnityEngine.Object.Destroy(_gradeLegendGo);
			_gradeLegendGo = null;
		}
		if (Settings.Overlay != TrackOverlayMode.Routes && MapWindow.instance != null && MapWindow.instance._window.IsShown)
		{
			CreateGradeLegend();
			_gradeLegendGo.SetActive(value: true);
		}
	}

	private Color GetGradeMarkerColor(float grade)
	{
		return OverlayMath.GradeBand(grade) switch
		{
			0 => Settings.GradeColorFlat, 
			1 => Settings.GradeColor0to1, 
			2 => Settings.GradeColor1to2, 
			3 => Settings.GradeColor2to3, 
			4 => Settings.GradeColorAbove3, 
			_ => Color.gray, 
		};
	}

	private void GatherGradeMarkers()
	{
		DestroyGradeMarkers();
		if (!Settings.ShowGradeMarkers || GradeMarkers == null)
		{
			return;
		}
		List<Vector3> list = new List<Vector3>();
		List<(TrackSegment, GradeInfo)> list2 = new List<(TrackSegment, GradeInfo)>();
		foreach (TrackSegment segment in Graph.Shared.Segments)
		{
			if (segment != null && segment.a != null && segment.b != null && mainlineSegments.Contains(segment.id) && _segmentGrades.TryGetValue(segment.id, out GradeInfo value) && !(Mathf.Abs(value.Grade) < Settings.GradeMarkerMinIntensity))
			{
				list2.Add((segment, value));
			}
		}
		Dictionary<string, List<TrackSegment>> dictionary = new Dictionary<string, List<TrackSegment>>();
		foreach (var item3 in list2)
		{
			TrackSegment item = item3.Item1;
			if (!dictionary.TryGetValue(item.a.id, out var value2))
			{
				value2 = new List<TrackSegment>();
				dictionary[item.a.id] = value2;
			}
			value2.Add(item);
			if (!dictionary.TryGetValue(item.b.id, out var value3))
			{
				value3 = new List<TrackSegment>();
				dictionary[item.b.id] = value3;
			}
			value3.Add(item);
		}
		HashSet<string> hashSet = new HashSet<string>();
		foreach (var item4 in list2)
		{
			TrackSegment item2 = item4.Item1;
			if (hashSet.Contains(item2.id))
			{
				continue;
			}
			List<TrackSegment> list3 = new List<TrackSegment>();
			Queue<TrackSegment> queue = new Queue<TrackSegment>();
			queue.Enqueue(item2);
			hashSet.Add(item2.id);
			while (queue.Count > 0)
			{
				TrackSegment trackSegment = queue.Dequeue();
				list3.Add(trackSegment);
				List<TrackSegment> list4 = new List<TrackSegment>();
				if (trackSegment.a != null && dictionary.TryGetValue(trackSegment.a.id, out var value4))
				{
					list4.AddRange(value4);
				}
				if (trackSegment.b != null && dictionary.TryGetValue(trackSegment.b.id, out var value5))
				{
					list4.AddRange(value5);
				}
				foreach (TrackSegment nbr in list4)
				{
					if (!hashSet.Contains(nbr.id) && list2.Any(((TrackSegment segment, GradeInfo info) q) => q.segment.id == nbr.id))
					{
						float num = Mathf.Abs(_segmentGrades[trackSegment.id].Grade);
						float num2 = Mathf.Abs(_segmentGrades[nbr.id].Grade);
						if (!(Mathf.Abs(num - num2) > 0.5f))
						{
							hashSet.Add(nbr.id);
							queue.Enqueue(nbr);
						}
					}
				}
			}
			float num3 = 0f;
			float num4 = 0f;
			float num5 = 0f;
			foreach (TrackSegment item5 in list3)
			{
				GradeInfo gradeInfo = _segmentGrades[item5.id];
				num3 += gradeInfo.Length;
				num4 += gradeInfo.Grade * gradeInfo.Length;
				num5 = Mathf.Max(num5, Mathf.Abs(gradeInfo.Grade));
			}
			float num6 = num3 / 2f;
			float num7 = 0f;
			Vector3 vector = _segmentGrades[list3[0].id].Midpoint;
			Vector3 vector2 = Vector3.zero;
			foreach (TrackSegment item6 in list3)
			{
				GradeInfo gradeInfo2 = _segmentGrades[item6.id];
				if (num7 + gradeInfo2.Length >= num6)
				{
					float t = (num6 - num7) / gradeInfo2.Length;
					Vector3 vector3 = WorldTransformer.WorldToGame(WorldTransformer.GameToWorld(item6.a.Position));
					Vector3 vector4 = WorldTransformer.WorldToGame(WorldTransformer.GameToWorld(item6.b.Position));
					vector = Vector3.Lerp(vector3, vector4, t);
					vector2 = Vector3.Cross(Vector3.up, (vector4 - vector3).normalized);
					vector2.y = 0f;
					if (vector2.sqrMagnitude > 0f)
					{
						vector2.Normalize();
					}
					break;
				}
				num7 += gradeInfo2.Length;
			}
			if (!IsTooClose(vector, list, 400f))
			{
				vector += vector2 * 25f;
				Vector3 worldPos = WorldTransformer.GameToWorld(vector);
				float f = ((num3 > 0f) ? (num4 / num3) : 0f);
				float num8 = ((Mathf.Abs(f) > 0.01f) ? Mathf.Sign(f) : Mathf.Sign(_segmentGrades[list3[0].id].Grade));
				if (num8 == 0f)
				{
					num8 = 1f;
				}
				float grade = num5 * num8;
				CreateMarkerAt(worldPos, grade);
				list.Add(vector);
			}
		}
		void CreateMarkerAt(Vector3 vector5, float grade2)
		{
			MapIcon mapIcon = UnityEngine.Object.Instantiate(TrainController.Shared.locomotiveMapIconPrefab, GradeMarkers.transform);
			mapIcon.name = $"GradeMarker_{vector5}";
			mapIcon.transform.position = vector5 + Vector3.up * 2200f;
			mapIcon.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
			Image componentInChildren = mapIcon.GetComponentInChildren<Image>();
			if (componentInChildren != null)
			{
				componentInChildren.enabled = false;
			}
			mapIcon.SetText(FormatGradeText(grade2));
			if (mapIcon.Text != null)
			{
				mapIcon.Text.color = GetGradeMarkerColor(grade2);
				mapIcon.Text.fontSize = 14f;
				mapIcon.Text.textWrappingMode = TextWrappingModes.NoWrap;
				mapIcon.Text.overflowMode = TextOverflowModes.Overflow;
				mapIcon.Text.transform.rotation = Quaternion.LookRotation(-MapBuilder.Shared.mapCamera.transform.forward, MapBuilder.Shared.mapCamera.transform.up);
				mapIcon.Text.transform.Rotate(0f, 180f, 0f);
			}
			_gradeMarkers.Add(mapIcon);
		}
		static string FormatGradeText(float num10)
		{
			float num9 = Mathf.Abs(num10);
			int count = ((num9 >= 2.5f) ? 3 : ((!(num9 >= 1.7f)) ? 1 : 2));
			string arg = new string('^', count);
			return $"{arg} {num10:+0.0;-0.0}%";
		}
		static bool IsTooClose(Vector3 candidate, List<Vector3> existing, float spacing)
		{
			foreach (Vector3 item7 in existing)
			{
				if (Vector3.Distance(candidate, item7) < spacing)
				{
					return true;
				}
			}
			return false;
		}
	}

	private void DestroyGradeMarkers()
	{
		foreach (MapIcon gradeMarker in _gradeMarkers)
		{
			if (gradeMarker != null)
			{
				UnityEngine.Object.DestroyImmediate(gradeMarker.gameObject);
			}
		}
		_gradeMarkers.Clear();
	}

	private IEnumerator UpdateTrainInfoCoroutine()
	{
		while (true)
		{
			try
			{
				RefreshTrainInfoCache();
			}
			catch (Exception arg)
			{
				Loader.Log($"Error updating train info: {arg}");
			}
			yield return new WaitForSeconds(1f);
		}
	}

	private void RefreshTrainInfoCache()
	{
		_trainInfoCache.Clear();
		HashSet<object> hashSet = new HashSet<object>();
		foreach (Car car2 in TrainController.Shared.Cars)
		{
			if (car2 == null || !car2.CarType.IsLocomotive)
			{
				continue;
			}
			IntegrationSet set = car2.set;
			if (set != null && !hashSet.Add(set))
			{
				continue;
			}
			List<Car> consistCars = GetConsistCars(car2);
			if (consistCars.Count == 0)
			{
				continue;
			}
			TrainInfo trainInfo = new TrainInfo();
			trainInfo.LeadLoco = car2;
			trainInfo.TrainName = car2.DisplayName ?? car2.Ident.RoadNumber ?? car2.id ?? "Unknown";
			trainInfo.SpeedMph = car2.VelocityMphAbs;
			float num = consistCars.Sum((Car c) => c.carLength) + 1f * (float)Mathf.Max(0, consistCars.Count - 1);
			trainInfo.LengthFt = Mathf.CeilToInt(num * 3.28084f);
			trainInfo.WeightTons = consistCars.Sum((Car c) => c.Weight) / 2000f;
			trainInfo.CarCount = Enumerable.Count(consistCars, (Car c) => !c.CarType.IsLocomotive);
			int current2 = 0;
			int capacity = 0;
			TryGetPassengerCounts(consistCars, out current2, out capacity);
			trainInfo.PassengerCount = current2;
			trainInfo.PassengerCapacity = capacity;
			trainInfo.DriverName = GetDriverName(car2);
			trainInfo.DriveMode = GetDriveMode(car2);
			trainInfo.Fuel = TryGetFuelInfo(car2);
			GatherFreightData(trainInfo, consistCars);
			LogConsistRefreshIfChanged("Consist", trainInfo, consistCars, includeFuel: true);
			foreach (Car item in consistCars)
			{
				if (item != null && item.id != null)
				{
					_trainInfoCache[item.id] = trainInfo;
				}
			}
		}
		foreach (Car car3 in TrainController.Shared.Cars)
		{
			if (car3 == null || _trainInfoCache.ContainsKey(car3.id))
			{
				continue;
			}
			IntegrationSet set2 = car3.set;
			if (set2 != null && !hashSet.Add(set2))
			{
				continue;
			}
			List<Car> list;
			if (set2 != null && set2.Cars != null)
			{
				list = new List<Car>();
				foreach (Car car4 in set2.Cars)
				{
					if (car4 != null)
					{
						list.Add(car4);
					}
				}
			}
			else
			{
				list = new List<Car> { car3 };
			}
			if (list.Count == 0)
			{
				continue;
			}
			TrainInfo trainInfo2 = new TrainInfo();
			trainInfo2.LeadLoco = null;
			Car car = list[0];
			trainInfo2.TrainName = car.DisplayName ?? car.Ident.RoadNumber ?? car.id ?? "Unknown";
			trainInfo2.SpeedMph = car.VelocityMphAbs;
			float num2 = list.Sum((Car c) => c.carLength) + 1f * (float)Mathf.Max(0, list.Count - 1);
			trainInfo2.LengthFt = Mathf.CeilToInt(num2 * 3.28084f);
			trainInfo2.WeightTons = list.Sum((Car c) => c.Weight) / 2000f;
			trainInfo2.CarCount = Enumerable.Count(list, (Car c) => !c.CarType.IsLocomotive);
			int current6 = 0;
			int capacity2 = 0;
			TryGetPassengerCounts(list, out current6, out capacity2);
			trainInfo2.PassengerCount = current6;
			trainInfo2.PassengerCapacity = capacity2;
			trainInfo2.DriverName = "";
			trainInfo2.DriveMode = "";
			trainInfo2.Fuel = null;
			GatherFreightData(trainInfo2, list);
			LogConsistRefreshIfChanged("Loose consist", trainInfo2, list, includeFuel: false);
			foreach (Car item2 in list)
			{
				if (item2 != null && item2.id != null)
				{
					_trainInfoCache[item2.id] = trainInfo2;
				}
			}
		}
	}

	private void LogConsistRefreshIfChanged(string label, TrainInfo info, List<Car> allCars, bool includeFuel)
	{
		try
		{
			List<string> list = new List<string>();
			list.Add($"[MapEnhancer] {label} cache refresh: Name={info.TrainName}, Length={info.LengthFt} ft, Cars={allCars.Count}, Weight={info.WeightTons:F1} tons");
			List<string> list2 = list;
			if (includeFuel && info.Fuel != null)
			{
				if (info.Fuel.IsSteam)
				{
					list2.Add($"[MapEnhancer]   Steam Fuel - Coal: {info.Fuel.CoalPercent:F1}%, Water: {info.Fuel.WaterPercent:F1}%");
				}
				else
				{
					list2.Add($"[MapEnhancer]   Diesel Fuel - Fuel: {info.Fuel.DieselPercent:F1}%");
				}
			}
			if (info.HasFreightCars)
			{
				foreach (FreightCarInfo freightCar in info.FreightCars)
				{
					list2.Add($"[MapEnhancer]   Car {freightCar.Car.id} ({freightCar.CarTypeName}): Cargo={freightCar.CargoName}, Load={freightCar.LoadWeightTons:F1}T/{freightCar.CapacityTons:F1}T, Status={freightCar.Status}, Handbrake={freightCar.HandBrakeApplied}, Hotbox={freightCar.HasHotbox}");
				}
			}
			string key = label + ":" + BuildConsistLogKey(allCars);
			string text = string.Join("\n", list2);
			if (_consistRefreshLogSignatures.TryGetValue(key, out string value) && value == text)
			{
				return;
			}
			_consistRefreshLogSignatures[key] = text;
			foreach (string item in list2)
			{
				Loader.LogDebug(item);
			}
		}
		catch (Exception ex)
		{
			Loader.LogDebug("[MapEnhancer]   " + label + " debug logging error: " + ex.Message);
		}
	}

	private static string BuildConsistLogKey(List<Car> allCars)
	{
		string[] array = (from car2 in allCars
			where car2 != null && !string.IsNullOrEmpty(car2.id)
			select car2.id).Distinct(StringComparer.Ordinal).OrderBy((string id) => id, StringComparer.Ordinal).ToArray();
		if (array.Length != 0)
		{
			return string.Join("|", array);
		}
		Car car = ((allCars.Count > 0) ? allCars[0] : null);
		return car?.id ?? car?.DisplayName ?? "unknown";
	}

	private List<Car> GetConsistCars(Car loco)
	{
		List<Car> list = new List<Car>();
		IntegrationSet set = loco.set;
		if (set != null && set.Cars != null)
		{
			foreach (Car car in set.Cars)
			{
				if (car != null)
				{
					list.Add(car);
				}
			}
		}
		else
		{
			list.Add(loco);
		}
		return list;
	}

	private int TryGetPassengerCount(List<Car> cars)
	{
		int num = 0;
		foreach (Car car in cars)
		{
			if (car == null)
			{
				continue;
			}
			try
			{
				if (car.IsPassengerCar())
				{
					PassengerMarker? passengerMarker = car.GetPassengerMarker();
					if (passengerMarker.HasValue)
					{
						num += passengerMarker.Value.TotalPassengers;
					}
				}
			}
			catch
			{
			}
		}
		return num;
	}

	private void TryGetPassengerCounts(List<Car> cars, out int current, out int capacity)
	{
		current = 0;
		capacity = 0;
		foreach (Car car in cars)
		{
			if (car == null)
			{
				continue;
			}
			try
			{
				if (!car.IsPassengerCar())
				{
					continue;
				}
				PassengerMarker? passengerMarker = car.GetPassengerMarker();
				if (!passengerMarker.HasValue)
				{
					continue;
				}
				current += passengerMarker.Value.TotalPassengers;
				try
				{
					string text = car.PassengerCountString(passengerMarker.Value);
					if (string.IsNullOrEmpty(text))
					{
						continue;
					}
					string[] array = text.Split('/');
					if (array.Length >= 2)
					{
						Match match = Regex.Match(array[1], "(\\d+)");
						if (match.Success)
						{
							capacity += int.Parse(match.Groups[1].Value);
						}
					}
				}
				catch
				{
				}
			}
			catch
			{
			}
		}
		if (capacity == 0 && current > 0)
		{
			capacity = current;
		}
	}

	private string GetDriverName(Car loco)
	{
		try
		{
			PlayersManager playersManager = StateManager.Shared?._playersManager;
			string text = null;
			if (TrainController.Shared != null && (TrainController.Shared.SelectedCar == loco || TrainController.Shared.SelectedLocomotive == loco) && playersManager != null)
			{
				LocalPlayer localPlayer = playersManager.LocalPlayer;
				if (!string.IsNullOrEmpty(localPlayer.Name))
				{
					return localPlayer.Name;
				}
				text = ((!string.IsNullOrEmpty(localPlayer.Name)) ? localPlayer.Name : null);
			}
			if (playersManager != null && playersManager.AllPlayers != null)
			{
				foreach (IPlayer allPlayer in playersManager.AllPlayers)
				{
					if (allPlayer == null)
					{
						continue;
					}
					try
					{
						if ((allPlayer.GetType().GetProperty("OccupiedCar", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(allPlayer) ?? allPlayer.GetType().GetProperty("occupiedCar", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(allPlayer)) is Car car && car == loco)
						{
							return allPlayer.Name ?? text ?? "Player";
						}
					}
					catch
					{
					}
					try
					{
						Vector3 gamePosition = allPlayer.GamePosition;
						Vector3 b = WorldTransformer.WorldToGame(loco.transform.position);
						if (Vector3.Distance(gamePosition, b) < 20f)
						{
							return allPlayer.Name ?? text ?? "Player";
						}
					}
					catch
					{
					}
				}
			}
		}
		catch (Exception arg)
		{
			Loader.LogDebug($"Error getting driver name: {arg}");
		}
		return "AI";
	}

	private string GetDriveMode(Car loco)
	{
		if (loco is BaseLocomotive baseLocomotive)
		{
			try
			{
				try
				{
					AutoEngineerPlanner component = baseLocomotive.GetComponent<AutoEngineerPlanner>();
					if (component != null)
					{
						PropertyInfo property = component.GetType().GetProperty("Orders", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
						FieldInfo field = component.GetType().GetField("_orders", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
						object obj;
						if (property != null)
						{
							obj = property.GetValue(component);
						}
						else
						{
							obj = ((field != null) ? field.GetValue(component) : null);
						}
						if (obj != null)
						{
							PropertyInfo property2 = obj.GetType().GetProperty("Mode", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
							FieldInfo fieldInfo = obj.GetType().GetField("Mode", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? obj.GetType().GetField("mode", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
							object obj2;
							if (property2 != null)
							{
								obj2 = property2.GetValue(obj);
							}
							else
							{
								obj2 = ((fieldInfo != null) ? fieldInfo.GetValue(obj) : null);
							}
							if (obj2 != null)
							{
								return MapDriveMode(obj2.ToString() ?? "");
							}
						}
					}
				}
				catch
				{
				}
				string text = null;
				Type type = baseLocomotive.GetType();
				string[] array = new string[6] { "autoEngineerMode", "AutoEngineerMode", "driveMode", "DriveMode", "mode", "Mode" };
				foreach (string text2 in array)
				{
					FieldInfo field2 = type.GetField(text2, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					if (field2 != null)
					{
						text = field2.GetValue(baseLocomotive)?.ToString();
						break;
					}
					PropertyInfo property3 = type.GetProperty(text2, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					if (property3 != null)
					{
						text = property3.GetValue(baseLocomotive)?.ToString();
						break;
					}
				}
				if (string.IsNullOrEmpty(text))
				{
					FieldInfo fieldInfo2 = type.GetField("autoEngineer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? type.GetField("AutoEngineer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					if (fieldInfo2 != null)
					{
						object value = fieldInfo2.GetValue(baseLocomotive);
						if (value != null)
						{
							Type type2 = value.GetType();
							array = new string[3] { "mode", "Mode", "currentMode" };
							foreach (string text3 in array)
							{
								FieldInfo field3 = type2.GetField(text3, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
								if (field3 != null)
								{
									text = field3.GetValue(value)?.ToString();
									break;
								}
								PropertyInfo property4 = type2.GetProperty(text3, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
								if (property4 != null)
								{
									text = property4.GetValue(value)?.ToString();
									break;
								}
							}
						}
					}
				}
				if (!string.IsNullOrEmpty(text))
				{
					return MapDriveMode(text ?? "");
				}
			}
			catch (Exception arg)
			{
				Loader.LogDebug($"Error getting drive mode: {arg}");
			}
		}
		return "Manual";
	}

	private string MapDriveMode(string rawMode)
	{
		if (string.IsNullOrEmpty(rawMode))
		{
			return "Manual";
		}
		if (rawMode.Equals("Road", StringComparison.OrdinalIgnoreCase))
		{
			return "AE Road";
		}
		if (rawMode.Equals("Yard", StringComparison.OrdinalIgnoreCase))
		{
			return "AE Yard";
		}
		if (rawMode.Equals("Off", StringComparison.OrdinalIgnoreCase) || rawMode.Equals("None", StringComparison.OrdinalIgnoreCase))
		{
			return "Manual";
		}
		return rawMode;
	}

	private FuelInfo? TryGetFuelInfo(Car loco)
	{
		if (loco == null)
		{
			return null;
		}
		try
		{
			if (loco is SteamLocomotive steamLocomotive)
			{
				FuelInfo fuelInfo = new FuelInfo
				{
					IsSteam = true
				};
				Car car = steamLocomotive.FuelCar();
				if (car != null && car.Definition != null)
				{
					int num = car.Definition.LoadSlots.FindIndex((LoadSlot s) => s.RequiredLoadIdentifier == "rr/coal");
					if (num >= 0)
					{
						CarLoadInfo? loadInfo = car.GetLoadInfo(num);
						float num2 = (loadInfo.HasValue ? loadInfo.Value.Quantity : 0f);
						float maximumCapacity = car.Definition.LoadSlots[num].MaximumCapacity;
						fuelInfo.CoalPercent = ((maximumCapacity > 0f) ? (num2 / maximumCapacity * 100f) : 0f);
					}
					else
					{
						fuelInfo.CoalPercent = -1f;
					}
					int num3 = car.Definition.LoadSlots.FindIndex((LoadSlot s) => s.RequiredLoadIdentifier == "rr/water");
					if (num3 >= 0)
					{
						CarLoadInfo? loadInfo2 = car.GetLoadInfo(num3);
						float num4 = (loadInfo2.HasValue ? loadInfo2.Value.Quantity : 0f);
						float maximumCapacity2 = car.Definition.LoadSlots[num3].MaximumCapacity;
						fuelInfo.WaterPercent = ((maximumCapacity2 > 0f) ? (num4 / maximumCapacity2 * 100f) : 0f);
					}
					else
					{
						fuelInfo.WaterPercent = -1f;
					}
					return fuelInfo;
				}
			}
			else if (loco is DieselLocomotive dieselLocomotive)
			{
				FuelInfo fuelInfo2 = new FuelInfo
				{
					IsSteam = false
				};
				if (dieselLocomotive.Definition != null)
				{
					int num5 = dieselLocomotive.Definition.LoadSlots.FindIndex((LoadSlot s) => s.RequiredLoadIdentifier == "rr/diesel-fuel");
					if (num5 >= 0)
					{
						CarLoadInfo? loadInfo3 = dieselLocomotive.GetLoadInfo(num5);
						float num6 = (loadInfo3.HasValue ? loadInfo3.Value.Quantity : 0f);
						float maximumCapacity3 = dieselLocomotive.Definition.LoadSlots[num5].MaximumCapacity;
						fuelInfo2.DieselPercent = ((maximumCapacity3 > 0f) ? (num6 / maximumCapacity3 * 100f) : 0f);
						return fuelInfo2;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Loader.LogDebug("TryGetFuelInfo error: " + ex.Message);
		}
		return null;
	}

	private static string GetAreaDisplayName(Area area)
	{
		if (area == null || string.IsNullOrEmpty(area.identifier))
		{
			return "";
		}
		switch (area.identifier.ToLowerInvariant())
		{
		case "sylva":
			return "Sylva";
		case "whittier":
			return "Whittier";
		case "bryson":
			return "Bryson";
		case "dillsboro":
			return "Dillsboro";
		case "ela":
			return "Ela";
		case "murphy":
			return "Murphy";
		case "andrews":
			return "Andrews";
		case "barkers-creek":
		case "barkerscreek":
			return "Barkers Creek";
		default:
		{
			string[] array = area.identifier.Split(new char[3] { '-', '_', ' ' }, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i].Length > 0)
				{
					array[i] = char.ToUpper(array[i][0]) + array[i].Substring(1);
				}
			}
			return string.Join(" ", array);
		}
		}
	}

	private void GatherFreightData(TrainInfo info, List<Car> allCars)
	{
		info.HasFreightCars = false;
		info.LoadedCarCount = 0;
		info.EmptyCarCount = 0;
		info.CargoSummary.Clear();
		info.DestinationSummary.Clear();
		info.FreightCars.Clear();
		List<string> list = new List<string>();
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		OpsController shared = OpsController.Shared;
		foreach (Car allCar in allCars)
		{
			if (allCar == null || !allCar.CarType.IsFreight)
			{
				continue;
			}
			info.HasFreightCars = true;
			FreightCarInfo freightCarInfo = new FreightCarInfo();
			freightCarInfo.Car = allCar;
			freightCarInfo.CarTypeName = GetCarTypeName(allCar);
			freightCarInfo.CarNumber = allCar.DisplayName ?? (allCar.Ident.ReportingMark + " " + allCar.Ident.RoadNumber);
			try
			{
				if (shared != null && CanQueryDestinationInfo(shared, allCar) && shared.TryGetDestinationInfo(allCar, out var destinationName, out var isAtDestination, out var _, out var destination))
				{
					if (!string.IsNullOrEmpty(destinationName))
					{
						freightCarInfo.DestinationName = destinationName;
						string text = GetAreaDisplayName(shared.AreaForCarPosition(destination));
						if (string.IsNullOrEmpty(text))
						{
							text = destinationName;
							int num = text.IndexOf(' ');
							if (num > 0)
							{
								text = ((!text.StartsWith("Barkers Creek", StringComparison.OrdinalIgnoreCase)) ? text.Substring(0, num) : "Barkers Creek");
							}
						}
						if (!string.IsNullOrEmpty(text) && hashSet.Add(text))
						{
							info.DestinationSummary.Add(text);
						}
					}
					freightCarInfo.Status = (isAtDestination ? "Delivered" : "Pending");
				}
			}
			catch (Exception ex)
			{
				Loader.LogDebug("GatherFreightData DestinationInfo error for " + allCar.id + ": " + ex.Message);
			}
			try
			{
				freightCarInfo.CargoName = TryGetCargoName(allCar);
			}
			catch (Exception ex2)
			{
				Loader.LogDebug("GatherFreightData CargoName error for " + allCar.id + ": " + ex2.Message);
			}
			try
			{
				(freightCarInfo.LoadWeightTons, freightCarInfo.CapacityTons) = TryGetCargoWeight(allCar);
			}
			catch (Exception ex3)
			{
				Loader.LogDebug("GatherFreightData Weight error for " + allCar.id + ": " + ex3.Message);
			}
			try
			{
				freightCarInfo.HandBrakeApplied = TryGetHandbrake(allCar);
			}
			catch
			{
			}
			try
			{
				freightCarInfo.HasHotbox = allCar.HasHotbox;
			}
			catch
			{
			}
			try
			{
				freightCarInfo.JournalOilPercent = (allCar.EnableOiling ? Mathf.RoundToInt(allCar.Oiled * 100f) : (-1));
			}
			catch
			{
				freightCarInfo.JournalOilPercent = -1;
			}
			bool flag = freightCarInfo.LoadWeightTons > 0.01f || freightCarInfo.Status == "Pending";
			if (flag)
			{
				info.LoadedCarCount++;
			}
			else
			{
				info.EmptyCarCount++;
			}
			string text2 = BuildCargoGroupLabel(allCar, freightCarInfo.CargoName, flag);
			if (!dictionary.ContainsKey(text2))
			{
				dictionary[text2] = 0;
				list.Add(text2);
			}
			dictionary[text2]++;
			info.FreightCars.Add(freightCarInfo);
		}
		foreach (string item in list)
		{
			info.CargoSummary.Add(new CargoGroupEntry
			{
				Label = item,
				Count = dictionary[item]
			});
		}
	}

	private static string GetCarTypeName(Car car)
	{
		if (car == null)
		{
			return "Freight Car";
		}
		try
		{
			if (car.Definition != null && !string.IsNullOrEmpty(car.Definition.CarType))
			{
				string text = car.Definition.CarType;
				if (text.Length > 0)
				{
					return char.ToUpper(text[0]) + text.Substring(1);
				}
				return text;
			}
			string text2 = car.CarType.ToString();
			if (text2.StartsWith("Freight", StringComparison.OrdinalIgnoreCase))
			{
				text2 = text2.Substring(7);
			}
			return string.IsNullOrEmpty(text2) ? "Freight Car" : text2;
		}
		catch
		{
			return "Freight Car";
		}
	}

	private static string TryGetCargoName(Car car)
	{
		if (car == null || car.Definition == null)
		{
			return "";
		}
		try
		{
			for (int i = 0; i < car.Definition.LoadSlots.Count; i++)
			{
				CarLoadInfo? loadInfo = car.GetLoadInfo(i);
				if (!loadInfo.HasValue)
				{
					continue;
				}
				string loadId = loadInfo.Value.LoadId;
				if (!string.IsNullOrEmpty(loadId))
				{
					Load load = CarLoadLibrary.GetLoad(loadId);
					if (load != null && load != null && !string.IsNullOrEmpty(load.description))
					{
						return load.description;
					}
					return loadId;
				}
			}
		}
		catch (Exception ex)
		{
			Loader.LogDebug("TryGetCargoName error: " + ex.Message);
		}
		return "";
	}

	private static (float loadWeight, float capacity) TryGetCargoWeight(Car car)
	{
		if (car == null || car.Definition == null)
		{
			return (loadWeight: 0f, capacity: 0f);
		}
		try
		{
			float num = 0f;
			float num2 = 0f;
			for (int i = 0; i < car.Definition.LoadSlots.Count; i++)
			{
				CarLoadInfo? loadInfo = car.GetLoadInfo(i);
				if (!loadInfo.HasValue)
				{
					continue;
				}
				string loadId = loadInfo.Value.LoadId;
				if (!string.IsNullOrEmpty(loadId))
				{
					Load load = CarLoadLibrary.GetLoad(loadId);
					if (load != null && load != null)
					{
						(float, float) tuple = car.QuantityCapacityOfLoad(load);
						float num3 = load.Pounds(tuple.Item1);
						float num4 = load.Pounds(tuple.Item2);
						num += num3 / 2000f;
						num2 += num4 / 2000f;
					}
				}
			}
			if (num > 0f || num2 > 0f)
			{
				return (loadWeight: num, capacity: num2);
			}
		}
		catch (Exception ex)
		{
			Loader.LogDebug("TryGetCargoWeight error: " + ex.Message);
		}
		try
		{
			float weight = car.Weight;
			float num5 = car.Definition.WeightEmpty;
			return (loadWeight: Mathf.Max(0f, weight - num5) / 2000f, capacity: 0f);
		}
		catch
		{
			return (loadWeight: 0f, capacity: 0f);
		}
	}

	private static bool TryGetHandbrake(Car car)
	{
		if (car == null || car.air == null)
		{
			return false;
		}
		return car.air.handbrakeApplied;
	}

	private static bool TryGetHotbox(Car car)
	{
		if (car == null)
		{
			return false;
		}
		return car.HasHotbox;
	}

	private static string BuildCargoGroupLabel(Car car, string cargoName, bool isLoaded)
	{
		string carTypeName = GetCarTypeName(car);
		string text = (carTypeName.EndsWith("s", StringComparison.OrdinalIgnoreCase) ? carTypeName : (carTypeName + "s"));
		if (isLoaded)
		{
			string text2 = ((!string.IsNullOrEmpty(cargoName)) ? cargoName : "Cargo");
			return "Loaded " + text2 + " " + text;
		}
		return "Empty " + text;
	}

	private static void AttachTrainMarkerData(Car car, MapIcon marker)
	{
		if (!(marker == null) && !(car == null))
		{
			TrainMarkerData trainMarkerData = marker.gameObject.GetComponent<TrainMarkerData>();
			if (trainMarkerData == null)
			{
				trainMarkerData = marker.gameObject.AddComponent<TrainMarkerData>();
			}
			trainMarkerData.Car = car;
		}
	}

	private void Start()
	{
		EventBus.Subscribe<MapDidLoadEvent>(this, OnMapDidLoad);
		EventBus.Subscribe<MapWillUnloadEvent>(this, OnMapWillUnload);
		EventBus.Subscribe(this, (GraphDidRebuildCollections _) =>
		{
			_visualRefreshPending = true;
		});
		EventBus.Subscribe(this, (IndustriesDidChange _) =>
		{
			_visualRefreshPending = true;
		});
		if (StateManager.Shared != null && StateManager.Shared.Storage != null)
		{
			OnMapDidLoad(default);
		}
	}

	private void Update()
	{
		UpdateVisualData();
		if (MapState != MapStates.MAPLOADED || !(Junctions != null) || !(MapWindow.instance != null))
		{
			return;
		}
		bool isShown = MapWindow.instance._window.IsShown;
		if (Junctions.activeSelf != isShown)
		{
			Junctions.SetActive(isShown);
		}
		if (isShown)
		{
			if (mapSettings == null)
			{
				CreateMapSettings();
			}
			RefreshOverlayDropdown();
		}
	}

	private void OnDestroy()
	{
		Loader.LogDebug("OnDestroy");
		_overlayDropdown = null;
		if (JunctionMarker.matJunctionGreen != null)
		{
			UnityEngine.Object.Destroy(JunctionMarker.matJunctionGreen);
		}
		if (JunctionMarker.matJunctionRed != null)
		{
			UnityEngine.Object.Destroy(JunctionMarker.matJunctionRed);
		}
		if (_prefabHolder != null)
		{
			UnityEngine.Object.DestroyImmediate(_prefabHolder);
		}
		EventBus.Unsubscribe<MapDidLoadEvent>(this);
		EventBus.Unsubscribe<MapWillUnloadEvent>(this);
		EventBus.Unsubscribe<GraphDidRebuildCollections>(this);
		EventBus.Unsubscribe<IndustriesDidChange>(this);
		if (MapState == MapStates.MAPLOADED)
		{
			OnMapWillUnload(default);
			if (MapWindow.instance != null && MapWindow.instance._window.IsShown)
			{
				MapWindow.instance.mapBuilder.Rebuild();
			}
			if (_traincarPrefab != null)
			{
				UnityEngine.Object.Destroy(_traincarPrefab);
			}
			_traincarPrefab = null;
			if (_turntablePrefab != null)
			{
				UnityEngine.Object.Destroy(_turntablePrefab);
			}
			_turntablePrefab = null;
			if (_crossingPrefab != null)
			{
				UnityEngine.Object.Destroy(_crossingPrefab);
			}
			_crossingPrefab = null;
			DestroyTraincarMarkers();
			DestroyFlareMarkers();
			DestroyTurntableMarkers();
		}
		ResetStaticState();
		MapState = MapStates.MAINMENU;
	}

	private void OnMapDidLoad(MapDidLoadEvent evt)
	{
		Loader.LogDebug("OnMapDidLoad");
		if (MapWindow.instance == null || Graph.Shared == null || !Graph.Shared.HasPopulatedCollections)
		{
			_mapLoadPending = true;
			return;
		}
		_mapLoadPending = false;
		_sessionStartTime = DateTime.UtcNow;
		if (MapState != MapStates.MAPLOADED)
		{
			MapState = MapStates.MAPLOADED;
			CleanupIconsAndLabels();
			CaptureNativeMapSettings();
			JunctionMarker.CreatePrefab();
			GameObject gameObject = (Junctions = new GameObject("Junctions"));
			gameObject.SetActive(MapWindow.instance._window.IsShown);
			JunctionsMainline = new GameObject("Mainline Junctions");
			JunctionsMainline.transform.SetParent(gameObject.transform, worldPositionStays: false);
			JunctionsBranch = new GameObject("Branch Junctions");
			JunctionsBranch.transform.SetParent(gameObject.transform, worldPositionStays: false);
			Turntables = new GameObject("Turntables");
			Turntables.transform.SetParent(gameObject.transform, worldPositionStays: false);
			Crossings = new GameObject("Road Crossings");
			Crossings.transform.SetParent(gameObject.transform, worldPositionStays: false);
			gameObject.SetActive(MapWindow.instance._window.IsShown);
			MapWindow.instance._window.OnShownDidChange += OnMapWindowShown;
			if (MapWindow.instance._window.IsShown)
			{
				gameObject.SetActive(value: true);
			}
			GatherTraincarMarkers();
			traincarColorUpdater = StartCoroutine(TraincarColorUpdater());
			_trainInfoUpdater = StartCoroutine(UpdateTrainInfoCoroutine());
			GatherFlareMarkers();
			InitializeSwitchResetAuditStorage();
			GatherTurntables();
			GatherCrossingMarkers();
			EventBus.Subscribe<WorldDidMoveEvent>(this, WorldDidMove);
			Vector3 position = WorldTransformer.GameToWorld(new Vector3(0f, 0f, 0f));
			gameObject.transform.position = position;
			_mainlineSegments = null;
			_mainlineSwitches = null;
			GradeMarkers = new GameObject("Grade Markers");
			GradeMarkers.transform.SetParent(gameObject.transform, worldPositionStays: false);
			RefreshTrackCategories();
			ComputeSegmentGrades();
			GatherGradeMarkers();
			Rebuild();
			WatchTrackGroups();
			resizer = MapResizer.Create();
			OnSettingsChanged();
			if (MapWindow.instance._window.IsShown)
			{
				MapBuilder.Shared.Rebuild();
				OnMapWindowShown(shown: true);
			}
		}
	}

	private void CleanupIconsAndLabels()
	{
	}

	private void OnMapWillUnload(MapWillUnloadEvent evt)
	{
		Loader.LogDebug("OnMapWillUnload");
		UnwatchTrackGroups();
		MapState = MapStates.MAPUNLOADING;
		_mapLoadPending = false;
		_visualRefreshPending = false;
		StopAllCoroutines();
		ReleaseMapOwnership();
		_passengerStopSegments.Clear();
		_industrialSegments.Clear();
		_industrialSegmentColors.Clear();
		_segmentGrades.Clear();
		_industrialSegmentNames.Clear();
		_passengerStopSegmentNames.Clear();
		_spawnPointCategories.Clear();
		EventBus.Unsubscribe<WorldDidMoveEvent>(this);
		if (cullingGroup != null)
		{
			cullingGroup.Dispose();
		}
		cullingGroup = null;
		if (Junctions != null)
		{
			UnityEngine.Object.Destroy(Junctions);
		}
		junctionMarkers.Clear();
		if (traincarColorUpdater != null)
		{
			StopCoroutine(traincarColorUpdater);
		}
		if (_trainInfoUpdater != null)
		{
			StopCoroutine(_trainInfoUpdater);
		}
		_trainInfoCache.Clear();
		_consistRefreshLogSignatures.Clear();
		if (MapWindow.instance != null)
		{
			MapWindow.instance._window.OnShownDidChange -= OnMapWindowShown;
		}
		if (resizer != null)
		{
			UnityEngine.Object.DestroyImmediate(resizer.gameObject);
		}
		DestroySwitchResetAuditStorage();
		DestroyCrossingMarkers();
		DestroyGradeMarkers();
		if (_gradeTooltipGo != null)
		{
			UnityEngine.Object.Destroy(_gradeTooltipGo);
		}
		_gradeTooltipGo = null;
		_gradeTooltipText = null;
		_gradeTooltipRect = null;
		if (_trainTooltipGo != null)
		{
			UnityEngine.Object.Destroy(_trainTooltipGo);
		}
		_trainTooltipGo = null;
		_trainTooltipText = null;
		_trainTooltipRect = null;
		if (_gradeLegendGo != null)
		{
			UnityEngine.Object.Destroy(_gradeLegendGo);
		}
		_gradeLegendGo = null;
		DestroyMapSettings();
		if (dropdownSprite != null)
		{
			UnityEngine.Object.Destroy(dropdownSprite.texture);
			UnityEngine.Object.Destroy(dropdownSprite);
		}
	}

	private void WorldDidMove(WorldDidMoveEvent evt)
	{
		Loader.LogDebug("WorldDidMove");
		Vector3 position = WorldTransformer.GameToWorld(new Vector3(0f, 0f, 0f));
		if (Junctions != null)
		{
			Junctions.transform.position = position;
		}
		UpdateCullingSpheres();
	}

	private void OnMapWindowShown(bool shown)
	{
		Junctions?.SetActive(shown);
		if (shown)
		{
			EnsureTurntableMarkers();
			if (mapSettings == null)
			{
				CreateMapSettings();
			}
			RefreshOverlayDropdown();
			UpdateGradeLegendColors();
			UpdateOverlayTopOffsets(force: true);
			return;
		}
		if (_gradeLegendGo != null)
		{
			_gradeLegendGo.SetActive(value: false);
		}
		if (_gradeTooltipGo != null)
		{
			_gradeTooltipGo.SetActive(value: false);
		}
		if (_trainTooltipGo != null)
		{
			_trainTooltipGo.SetActive(value: false);
		}
	}

	private static bool IsCrossingMarkerName(string name)
	{
		return name.IndexOf("crossing", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private void GatherCrossingMarkers()
	{
		_crossingMarkers.Clear();
		if (!Settings.ShowRoadCrossingMarkers || Crossings == null)
		{
			return;
		}
		TrackMarker[] array = UnityEngine.Object.FindObjectsByType<TrackMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		Loader.Log($"Found {array.Length} track marker(s) while searching for road crossings");
		List<CrossingMarkerCluster> list = new List<CrossingMarkerCluster>();
		TrackMarker[] array2 = array;
		foreach (TrackMarker trackMarker in array2)
		{
			if (trackMarker == null || !IsCrossingMarkerName(trackMarker.gameObject.name))
			{
				continue;
			}
			Graph.PositionRotation? positionRotation = trackMarker.PositionRotation;
			if (positionRotation.HasValue)
			{
				Vector3 gamePosition = positionRotation.Value.Position;
				CrossingMarkerCluster crossingMarkerCluster = list.FirstOrDefault((CrossingMarkerCluster candidate) => Vector3.Distance(candidate.Center, gamePosition) <= 25f);
				if (crossingMarkerCluster == null)
				{
					crossingMarkerCluster = new CrossingMarkerCluster();
					list.Add(crossingMarkerCluster);
				}
				crossingMarkerCluster.Members.Add(trackMarker);
				crossingMarkerCluster.GamePositionSum += gamePosition;
			}
		}
		foreach (CrossingMarkerCluster item in list)
		{
			MapIcon mapIcon = AddCrossingMarker(item);
			if (mapIcon != null)
			{
				_crossingMarkers.Add(mapIcon);
			}
		}
		Loader.Log($"Created {_crossingMarkers.Count} road crossing marker(s) from {list.Count} clustered location(s)");
	}

	private void DestroyCrossingMarkers()
	{
		foreach (MapIcon crossingMarker in _crossingMarkers)
		{
			if (!(crossingMarker == null))
			{
				UnityEngine.Object.DestroyImmediate(crossingMarker.gameObject);
			}
		}
		_crossingMarkers.Clear();
	}

	private static MapIcon? AddCrossingMarker(CrossingMarkerCluster cluster)
	{
		if (cluster == null || cluster.Members.Count == 0 || Instance == null || Instance.Crossings == null)
		{
			return null;
		}
		MapIcon mapIcon = crossingPrefab;
		if (mapIcon == null)
		{
			return null;
		}
		MapIcon mapIcon2 = UnityEngine.Object.Instantiate(mapIcon, Instance.Crossings.transform);
		Vector3 center = cluster.Center;
		mapIcon2.transform.position = WorldTransformer.GameToWorld(center) + Vector3.up * 1200f;
		mapIcon2.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
		mapIcon2.SetText("");
		CrossingIconScaleOverride crossingIconScaleOverride = mapIcon2.gameObject.AddComponent<CrossingIconScaleOverride>();
		Image componentInChildren = mapIcon2.GetComponentInChildren<Image>();
		if (componentInChildren != null)
		{
			componentInChildren.enabled = Loader.Settings.ShowRoadCrossingMarkers;
		}
		RectTransform component = mapIcon2.GetComponent<RectTransform>();
		if (component != null)
		{
			component.sizeDelta = new Vector2(220f, 220f);
		}
		if (!(crossingIconScaleOverride != null))
		{
			return null;
		}
		return mapIcon2;
	}

	private static Sprite? LoadCrossingSprite()
	{
		return LoadTexture("level-crossing.png", "MapCrossingIcon");
	}

	private void InitializeSwitchResetAuditStorage()
	{
		if (_switchResetAuditStorage == null)
		{
			_switchResetAuditStorageGo = new GameObject("MapEnhancer_SwitchResetAuditStorage");
			_switchResetAuditStorageGo.hideFlags = HideFlags.HideAndDontSave;
			_switchResetAuditStorageGo.transform.SetParent(transform, worldPositionStays: false);
			KeyValueObject keyValueObject = _switchResetAuditStorageGo.AddComponent<KeyValueObject>();
			_switchResetAuditStorage = new SwitchResetAuditStorage(keyValueObject);
			_switchResetAuditObserver = _switchResetAuditStorage.ObserveRequests(OnSwitchResetAuditRequest);
			_processedSwitchResetRequestIds.Clear();
			_processedSwitchResetLogIds.Clear();
			_hasLoggedOldSwitchResetReplayIgnored = false;
			_switchResetRequestSlot = 0;
			_switchResetLogSlot = 0;
			_hostSwitchResetActionCount = 0;
			_hostSwitchesResetTotal = 0;
			Loader.LogDebug($"Initialized switch reset audit storage. Ignoring entries older than {_sessionStartTime:yyyy-MM-dd HH:mm:ss} UTC");
		}
	}

	private void DestroySwitchResetAuditStorage()
	{
		_switchResetAuditObserver?.Dispose();
		_switchResetAuditObserver = null;
		_switchResetAuditStorage?.Dispose();
		_switchResetAuditStorage = null;
		if (_switchResetAuditStorageGo != null)
		{
			UnityEngine.Object.DestroyImmediate(_switchResetAuditStorageGo);
			_switchResetAuditStorageGo = null;
		}
		_processedSwitchResetRequestIds.Clear();
		_processedSwitchResetLogIds.Clear();
		_switchResetRequestSlot = 0;
		_switchResetLogSlot = 0;
	}

	internal void RefreshMapAfterTurntableRotation()
	{
		if (_turntableMapRefreshCoroutine != null)
		{
			StopCoroutine(_turntableMapRefreshCoroutine);
		}
		_turntableMapRefreshCoroutine = StartCoroutine(RefreshMapAfterTurntableRotationCoroutine());
	}

	private IEnumerator RefreshMapAfterTurntableRotationCoroutine()
	{
		yield return null;
		if (MapState != MapStates.MAPLOADED)
		{
			_turntableMapRefreshCoroutine = null;
			yield break;
		}
		Loader.LogDebug("Refreshing map after turntable rotation");
		Rebuild();
		if (MapWindow.instance != null && MapWindow.instance._window.IsShown)
		{
			MapBuilder.Shared.Rebuild();
		}
		yield return null;
		if (MapState == MapStates.MAPLOADED && MapWindow.instance != null && MapWindow.instance._window.IsShown)
		{
			MapBuilder.Shared.Rebuild();
		}
		_turntableMapRefreshCoroutine = null;
	}

	private int GetOverlayDropdownIndex()
	{
		int num = Array.IndexOf(OverlayModes, Settings.Overlay);
		if (num < 0)
		{
			return 0;
		}
		return num;
	}

	private void SelectOverlay(int index)
	{
		if (index < 0 || index >= OverlayModes.Length)
		{
			return;
		}
		Settings.Overlay = OverlayModes[index];
		Settings.Save();
		RefreshOverlayDropdown();
		MapBuilder shared = MapBuilder.Shared;
		if (MapState == MapStates.MAPLOADED && !(shared == null))
		{
			UpdateGradeLegendColors();
			MapTrackMeshRenderer meshRenderer = shared._meshRenderer;
			Dictionary<TrackSegment, int> segmentIndexMap = shared._segmentIndexMap;
			if (meshRenderer != null && meshRenderer._mesh != null && segmentIndexMap != null && segmentIndexMap.Count == meshRenderer.SegmentCount)
			{
				shared.RefreshSegmentColors();
			}
			else
			{
				shared.Rebuild();
			}
		}
	}

	private void RefreshOverlayDropdown()
	{
		if (mapSettings == null || _overlayDropdown == null)
		{
			_overlayDropdown = null;
			return;
		}
		int overlayDropdownIndex = GetOverlayDropdownIndex();
		if (_overlayDropdown.value != overlayDropdownIndex)
		{
			_overlayDropdown.SetValueWithoutNotify(overlayDropdownIndex);
		}
	}

	private void DestroyMapSettings()
	{
		_overlayDropdown = null;
		if (mapSettings != null)
		{
			UnityEngine.Object.Destroy(mapSettings.gameObject);
		}
		mapSettings = null;
	}

	private void CreateMapSettings()
	{
		GameObject gameObject = new GameObject("Map Settings", typeof(RectTransform));
		mapSettings = gameObject.GetComponent<RectTransform>();
		mapSettings.SetParent(MapWindow.instance._window.transform, worldPositionStays: false);
		float size = (Settings.ShowAdvancedMapWindowSettings ? 210f : 134f);
		mapSettings.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Top, 27f, size);
		mapSettings.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Right, 4f, 145f);
		UpdateOverlayTopOffsets(force: true);
		gameObject.AddComponent<GraphicRaycaster>();
		UIPanel.Create(mapSettings, UIBuilderAssets.Shared, (UIPanelBuilder builder) =>
		{
			builder.FieldLabelWidth = 105f;
			builder.AddField("Follow Mode", builder.AddToggle(() => mapFollowMode, (bool x) =>
			{
				mapFollowMode = x;
			}));
			if (Settings.ShowAdvancedMapWindowSettings)
			{
				builder.AddField("Hover Grade", builder.AddToggle(() => Settings.ShowGradeOnHover, (bool x) =>
				{
					Settings.ShowGradeOnHover = x;
					Settings.Save();
				}));
				builder.AddField("Grade Markers", builder.AddToggle(() => Settings.ShowGradeMarkers, (bool x) =>
				{
					Settings.ShowGradeMarkers = x;
					Settings.Save();
					OnSettingsChanged();
				}));
			}
			_overlayDropdown = builder.AddDropdown(new List<string> { "Overlay: Off", "Grade", "Track Class", "Track Condition", "Track Cleanliness" }, GetOverlayDropdownIndex(), SelectOverlay).GetComponent<TMP_Dropdown>();
			TMP_Dropdown dropdown = null;
			List<TMP_Dropdown.OptionData> teleportLocations = GetTeleportLocations();
			dropdown = builder.AddDropdown(teleportLocations, 0, (int index) =>
			{
				if (index == 0 || teleportLocations[index].text.StartsWith("---"))
				{
					dropdown.SetValueWithoutNotify(0);
				}
				else
				{
					SpawnPoint spawnPoint = TeleportCommand.SpawnPointFor(teleportLocations[index].text);
					if (spawnPoint != null)
					{
						Transform transform = MapBuilder.Shared.mapCamera.transform;
						Vector3 item = spawnPoint.GamePositionRotation.Item1;
						item.y = transform.position.y;
						transform.position = WorldTransformer.GameToWorld(item);
						dropdown.SetValueWithoutNotify(0);
					}
				}
			}).GetComponent<TMP_Dropdown>();
			AddLocoSelectorDropdown(builder);
			if (Settings.ShowAdvancedMapWindowSettings)
			{
				AddResetSwitchesDropdown(builder);
			}
		});
		gameObject.AddComponent<Image>().color = new Color(0.1098f, 0.1098f, 0.1098f, 1f);
		_lastShowAdvancedMapWindowSettings = Settings.ShowAdvancedMapWindowSettings;
		void AddLocoSelectorDropdown(UIPanelBuilder builder)
		{
			builder.CreateRectView("DropDown", 0, 0);
			TMP_Dropdown dropdown = null;
			Transform mapCamera = MapBuilder.Shared.mapCamera.transform;
			(from car in TrainController.Shared.Cars
				where car.IsLocomotive
				orderby car.SortName
				select car).ToList();
			dropdown = builder.AddDropdown(new List<string> { "Locomotive..." }, 0, (int index) =>
			{
				if (index != 0)
				{
					Car car = dropdown.GetComponent<DropdownClickHandler>().cars[index - 1];
					if (!(car == null))
					{
						Vector3 position = WorldTransformer.GameToWorld(car.GetCenterPosition(Graph.Shared));
						position.y = mapCamera.position.y;
						mapCamera.position = position;
						dropdown.SetValueWithoutNotify(0);
						mapCameraTarget = car;
						MapWindow.instance.mapDrag._isDragging = false;
					}
				}
			}).GetComponent<TMP_Dropdown>();
			dropdown.gameObject.AddComponent<DropdownClickHandler>();
			UnityEngine.Object.DestroyImmediate(dropdown.template.transform.Find("Viewport/Content/Item/Item Checkmark").gameObject);
			dropdown.template.transform.Find("Viewport/Content/Item/Item Label").GetComponent<RectTransform>().offsetMin = new Vector2(10f, 1f);
			dropdown.template.sizeDelta = new Vector2(0f, 308f);
		}
		void AddResetSwitchesDropdown(UIPanelBuilder builder)
		{
			TMP_Dropdown resetDropdown = null;
			List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>
			{
				new TMP_Dropdown.OptionData("Switch Reset..."),
				new TMP_Dropdown.OptionData("All to Normal"),
				new TMP_Dropdown.OptionData("All to Thrown")
			};
			resetDropdown = builder.AddDropdown(options, 0, (int index) =>
			{
				switch (index)
				{
				case 0:
					return;
				case 1:
					ResetAllSwitchesToNormal();
					break;
				case 2:
					ResetAllSwitchesToThrown();
					break;
				}
				resetDropdown.SetValueWithoutNotify(0);
			}).GetComponent<TMP_Dropdown>();
		}
		List<TMP_Dropdown.OptionData> GetTeleportLocations()
		{
			Transform transform = GameObject.Find("World/POIs").transform;
			LoadModSpawnPoints();
			if (!transform.Find("Connelly"))
			{
				Transform transform2 = new GameObject("Connelly", typeof(SpawnPoint)).transform;
				transform2.SetParent(transform, worldPositionStays: false);
				transform2.position = WorldTransformer.GameToWorld(new Vector3(11896.6f, 608.67f, 2875.93f));
				transform2.eulerAngles = new Vector3(0f, 255f, 0f);
			}
			Transform transform3 = transform.Find("LogCamp1");
			if ((bool)transform3)
			{
				transform3.name = "Walker";
			}
			List<TMP_Dropdown.OptionData> list = new List<TMP_Dropdown.OptionData>
			{
				new TMP_Dropdown.OptionData("Location...")
			};
			_ = OpsController.Shared.Areas;
			Dictionary<string, Color> locationColorLookup = new Dictionary<string, Color>();
			locationColorLookup = SpawnPoint.All.Where((SpawnPoint sp) => sp.name.ToLower() != "ds").Select((SpawnPoint sp) =>
			{
				Color color = OpsController.Shared.ClosestAreaForGamePosition(sp.GamePositionRotation.Item1)?.tagColor ?? Color.grey;
				return new { sp.name, color };
			}).ToDictionary(kvp => kvp.name, kvp => kvp.color);
			Texture2D texture2D = new Texture2D(20, 20);
			dropdownSprite = Sprite.Create(texture2D, new Rect(0f, 0f, texture2D.width, texture2D.height), Vector3.zero);
			List<SpawnPoint> source = SpawnPoint.All.Where((SpawnPoint sp) => sp.name.ToLower() != "ds").ToList();
			List<SpawnPoint> source2 = source.Where((SpawnPoint sp) => !moddedSpawnPointNames.Contains(sp.name)).ToList();
			List<SpawnPoint> list2 = source.Where((SpawnPoint sp) => moddedSpawnPointNames.Contains(sp.name)).ToList();
			list.AddRange(source2.Select((SpawnPoint sp) => new TMP_Dropdown.OptionData(sp.name, dropdownSprite, locationColorLookup[sp.name])).OrderBy((TMP_Dropdown.OptionData sp) =>
			{
				Color.RGBToHSV(sp.color, out var H, out var _, out var _);
				return H;
			}));
			if (Settings.EnableModdedSpawnPoints && list2.Count > 0)
			{
				foreach (string item2 in _spawnPointCategories.Keys.OrderBy((string k) => k).ToList())
				{
					List<string> categorySpawnPoints = _spawnPointCategories[item2];
					List<SpawnPoint> list3 = list2.Where((SpawnPoint sp) => categorySpawnPoints.Contains(sp.name)).ToList();
					if (list3.Count > 0)
					{
						list.Add(new TMP_Dropdown.OptionData("--- " + item2 + " ---"));
						list.AddRange(from sp in list3
							select new TMP_Dropdown.OptionData(sp.name, dropdownSprite, locationColorLookup[sp.name]) into sp
							orderby sp.text
							select sp);
					}
				}
			}
			return list;
		}
	}

	private void LoadModSpawnPoints()
	{
		if (_modSpawnPointsLoaded)
		{
			return;
		}
		moddedSpawnPointNames.Clear();
		_spawnPointCategories.Clear();
		if (!Settings.EnableModdedSpawnPoints)
		{
			Loader.LogDebug("Additional locations from mods disabled in settings");
			return;
		}
		string text = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Mods");
		if (!Directory.Exists(text))
		{
			Loader.Log("Mods directory not found at: " + text);
			return;
		}
		Transform transform = GameObject.Find("World/POIs").transform;
		int num = 0;
		string[] directories = Directory.GetDirectories(text);
		Loader.LogDebug($"Scanning {directories.Length} mod folders for spawn-points.json files");
		string[] array = directories;
		foreach (string obj in array)
		{
			string fileName = Path.GetFileName(obj);
			string path = Path.Combine(obj, "spawn-points.json");
			if (!File.Exists(path))
			{
				Loader.LogDebug("No spawn-points.json found in " + fileName);
				continue;
			}
			try
			{
				string input = File.ReadAllText(path);
				string key = fileName;
				Match match = Regex.Match(input, "\"title\"\\s*:\\s*\"([^\"]+)\"");
				if (match.Success)
				{
					key = match.Groups[1].Value;
				}
				MatchCollection matchCollection = Regex.Matches(input, "\"name\"\\s*:\\s*\"([^\"]+)\"");
				MatchCollection matchCollection2 = Regex.Matches(input, "\"position\"\\s*:\\s*\\{\\s*\"x\"\\s*:\\s*([-+]?[0-9]*\\.?[0-9]+(?:[eE][-+]?[0-9]+)?)\\s*,\\s*\"y\"\\s*:\\s*([-+]?[0-9]*\\.?[0-9]+(?:[eE][-+]?[0-9]+)?)\\s*,\\s*\"z\"\\s*:\\s*([-+]?[0-9]*\\.?[0-9]+(?:[eE][-+]?[0-9]+)?)");
				if (matchCollection.Count == 0 || matchCollection2.Count == 0)
				{
					Loader.Log("Invalid spawn-points.json format in " + fileName + ": no spawn points found");
					continue;
				}
				int num2 = Math.Min(matchCollection.Count, matchCollection2.Count);
				for (int j = 0; j < num2; j++)
				{
					string value = matchCollection[j].Groups[1].Value;
					if (string.IsNullOrEmpty(value))
					{
						Loader.Log("Invalid spawn point data in " + fileName + ": missing name");
						continue;
					}
					if (!float.TryParse(matchCollection2[j].Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !float.TryParse(matchCollection2[j].Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2) || !float.TryParse(matchCollection2[j].Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result3))
					{
						Loader.Log("Invalid position data for spawn point '" + value + "' in " + fileName + ": could not parse coordinates");
						continue;
					}
					if ((bool)transform.Find(value))
					{
						Loader.LogDebug("Spawn point '" + value + "' already exists, skipping");
						continue;
					}
					Transform transform2 = new GameObject(value, typeof(SpawnPoint)).transform;
					transform2.SetParent(transform, worldPositionStays: false);
					transform2.position = WorldTransformer.GameToWorld(new Vector3(result, result2, result3));
					transform2.eulerAngles = Vector3.zero;
					moddedSpawnPointNames.Add(value);
					if (!_spawnPointCategories.ContainsKey(key))
					{
						_spawnPointCategories[key] = new List<string>();
					}
					_spawnPointCategories[key].Add(value);
					num++;
					Loader.LogDebug($"Loaded spawn point '{value}' from {fileName} at ({result}, {result2}, {result3})");
				}
				string item = $"{fileName}:{num2}";
				if (_spawnPointSummaryLogKeys.Add(item))
				{
					Loader.Log($"Loaded {num2} spawn point(s) from {fileName}");
				}
			}
			catch (Exception ex)
			{
				Loader.Log("Error loading spawn points from " + fileName + ": " + ex.Message);
			}
		}
		_modSpawnPointsLoaded = true;
		if (num > 0)
		{
			string item2 = $"total:{num}";
			if (_spawnPointSummaryLogKeys.Add(item2))
			{
				Loader.Log($"Total spawn points loaded from mods: {num}");
			}
		}
	}

	private void ResetAllSwitchesToNormal()
	{
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		int num = 0;
		foreach (KeyValuePair<string, SwitchDescriptor> @switch in TrackObjectManager.Instance._descriptors.Switches)
		{
			TrackNode node = @switch.Value.node;
			if (node.isThrown)
			{
				StateManager.ApplyLocal(new RequestSetSwitch(node.id, thrown: false));
				num++;
			}
		}
		LogSwitchResetAction("Normal", num);
	}

	private void ResetAllSwitchesToThrown()
	{
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		int num = 0;
		foreach (KeyValuePair<string, SwitchDescriptor> @switch in TrackObjectManager.Instance._descriptors.Switches)
		{
			TrackNode node = @switch.Value.node;
			if (!node.isThrown)
			{
				StateManager.ApplyLocal(new RequestSetSwitch(node.id, thrown: true));
				num++;
			}
		}
		LogSwitchResetAction("Thrown", num);
	}

	private void LogSwitchResetAction(string action, int switchCount)
	{
		string currentPlayerName = GetCurrentPlayerName();
		string text = (action.Equals("Normal", StringComparison.OrdinalIgnoreCase) ? "Normal" : "Reversed");
		if (IsHostMultiplayer() || !IsClientMultiplayer())
		{
			if (!IsHostMultiplayer() || !PublishSwitchResetAuditLog(currentPlayerName, text, switchCount, "host-local"))
			{
				WriteSwitchResetAuditLocal(currentPlayerName, text, switchCount, "singleplayer", 0, 0);
			}
		}
		else if (TrySendSwitchResetAuditRequest(currentPlayerName, text, switchCount))
		{
			Loader.Log($"Switch reset request sent to host by '{currentPlayerName}' for action '{text}' ({switchCount} switch(es))");
		}
		else
		{
			Loader.Log("Switch reset host-sync unavailable, falling back to local audit log");
			WriteSwitchResetAuditLocal(currentPlayerName, text, switchCount, "local-fallback", 0, 0);
		}
	}

	private string GetCurrentPlayerName()
	{
		string result = Environment.UserName.ToLower();
		try
		{
			PlayersManager playersManager = StateManager.Shared?._playersManager;
			if (playersManager != null)
			{
				LocalPlayer localPlayer = playersManager.LocalPlayer;
				if (!string.IsNullOrEmpty(localPlayer.Name))
				{
					result = localPlayer.Name.ToLower();
				}
			}
		}
		catch (Exception ex)
		{
			Loader.Log("Could not get Steam player name: " + ex.Message);
		}
		return result;
	}

	private void OnSwitchResetAuditRequest(string key, SwitchResetAuditState? request)
	{
		if (request == null)
		{
			return;
		}
		if (DateTime.TryParse(request.TimestampUtc, out var result) && result < _sessionStartTime)
		{
			if (!_hasLoggedOldSwitchResetReplayIgnored)
			{
				Loader.LogDebug($"Ignoring restored switch reset entries from before session start ({_sessionStartTime:yyyy-MM-dd HH:mm:ss} UTC)");
				_hasLoggedOldSwitchResetReplayIgnored = true;
			}
		}
		else if (key.StartsWith("log:", StringComparison.Ordinal))
		{
			if (!string.IsNullOrWhiteSpace(request.RequestId) && _processedSwitchResetLogIds.Add(request.RequestId))
			{
				MaybeTrimProcessedSwitchResetIds();
				WriteSwitchResetAuditLocal(request.RequesterName, request.Action, request.SwitchCount, "host-sync", request.HostSequence, request.HostTotal);
			}
		}
		else if (key.StartsWith("request:", StringComparison.Ordinal) && IsHostMultiplayer() && !string.IsNullOrWhiteSpace(request.RequestId) && _processedSwitchResetRequestIds.Add(request.RequestId))
		{
			MaybeTrimProcessedSwitchResetIds();
			PublishSwitchResetAuditLog(request.RequesterName, request.Action, request.SwitchCount, "client-request");
		}
	}

	private bool TrySendSwitchResetAuditRequest(string userName, string actionText, int switchCount)
	{
		if (_switchResetAuditStorage == null)
		{
			return false;
		}
		SwitchResetAuditState switchResetAuditState = new SwitchResetAuditState("request:" + Guid.NewGuid().ToString("N"), userName, actionText, switchCount, DateTime.UtcNow.ToString("O"));
		string nextSwitchResetAuditKey = GetNextSwitchResetAuditKey("request:", isLogKey: false);
		StateManager.ApplyLocal(new PropertyChange("_mapEnhancer.switchResetAudit", nextSwitchResetAuditKey, PropertyValueConverter.RuntimeToSnapshot(switchResetAuditState.ToPropertyValue())));
		return true;
	}

	private bool PublishSwitchResetAuditLog(string userName, string actionText, int switchCount, string source)
	{
		if (_switchResetAuditStorage == null)
		{
			return false;
		}
		_hostSwitchResetActionCount++;
		_hostSwitchesResetTotal += Mathf.Max(0, switchCount);
		string nextSwitchResetAuditKey = GetNextSwitchResetAuditKey("log:", isLogKey: true);
		SwitchResetAuditState state = new SwitchResetAuditState("log:" + Guid.NewGuid().ToString("N"), userName, actionText, switchCount, DateTime.UtcNow.ToString("O"), _hostSwitchResetActionCount, _hostSwitchesResetTotal);
		_switchResetAuditStorage.Write(nextSwitchResetAuditKey, state);
		return true;
	}

	private string GetNextSwitchResetAuditKey(string prefix, bool isLogKey)
	{
		if (isLogKey)
		{
			_switchResetLogSlot = _switchResetLogSlot % 200 + 1;
			return prefix + _switchResetLogSlot.ToString("D4");
		}
		_switchResetRequestSlot = _switchResetRequestSlot % 200 + 1;
		return prefix + _switchResetRequestSlot.ToString("D4");
	}

	private void MaybeTrimProcessedSwitchResetIds()
	{
		if (_processedSwitchResetRequestIds.Count > 2000)
		{
			_processedSwitchResetRequestIds.Clear();
		}
		if (_processedSwitchResetLogIds.Count > 2000)
		{
			_processedSwitchResetLogIds.Clear();
		}
	}

	private void WriteSwitchResetAuditLocal(string userName, string actionText, int switchCount, string source, int hostSequence, int hostTotal)
	{
		string text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
		int num = ((hostSequence > 0) ? hostSequence : (++_hostSwitchResetActionCount));
		if (hostTotal > 0)
		{
			_hostSwitchesResetTotal = Math.Max(_hostSwitchesResetTotal, hostTotal);
		}
		else
		{
			_hostSwitchesResetTotal += Mathf.Max(0, switchCount);
			hostTotal = _hostSwitchesResetTotal;
		}
		string text2 = $"[SwitchReset#{num}] {userName} reset switches to {actionText} " + $"(count: {switchCount}, host total: {hostTotal})";
		Console.Log(text2);
		Loader.Log(text2);
		try
		{
			string path = Path.Combine(Loader.Context.ModDirectory, "MapEnhancer_SwitchResets.log");
			string text3 = "[" + text + "] [source:" + source + "] " + text2;
			File.AppendAllText(path, text3 + Environment.NewLine);
		}
		catch (Exception ex)
		{
			Loader.Log("Failed to write switch reset log to file: " + ex.Message);
		}
	}

	private static bool IsHostMultiplayer()
	{
		return GetMultiplayerFlag("IsHost");
	}

	private static bool IsClientMultiplayer()
	{
		return GetMultiplayerFlag("IsClient");
	}

	private static bool GetMultiplayerFlag(string memberName)
	{
		Type typeFromHandle = typeof(Multiplayer);
		PropertyInfo property = typeFromHandle.GetProperty(memberName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		if (property != null && property.PropertyType == typeof(bool))
		{
			return (bool)(property.GetValue(null) ?? ((object)false));
		}
		FieldInfo field = typeFromHandle.GetField(memberName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		if (field != null && field.FieldType == typeof(bool))
		{
			return (bool)(field.GetValue(null) ?? ((object)false));
		}
		return false;
	}

	private static bool CanQueryDestinationInfo(OpsController opsController, Car car)
	{
		if (car.set != null)
		{
			return true;
		}
		try
		{
			OpsCarPosition opsCarPosition;
			if (car.TryGetOverrideDestination(OverrideDestination.Repair, opsController, out (OpsCarPosition, string)? result) && result.HasValue)
			{
				opsCarPosition = result.Value.Item1;
			}
			else
			{
				Waybill? waybill = car.GetWaybill(opsController);
				if (!waybill.HasValue)
				{
					return false;
				}
				opsCarPosition = waybill.Value.Destination;
			}
			return !CoupledToDestination.IsCoupledToDestination(opsCarPosition.Identifier);
		}
		catch (Exception ex)
		{
			Loader.LogDebug("Unable to resolve map destination for " + car.id + ": " + ex.Message);
			return false;
		}
	}

	private IEnumerator TraincarColorUpdater()
	{
		while (true)
		{
			MapIcon[] array = MapBuilder.Shared._mapIcons.ToArray();
			foreach (MapIcon mapIcon in array)
			{
				if (mapIcon == null || mapIcon.transform == null || mapIcon.transform.parent == null)
				{
					continue;
				}
				Car component = mapIcon.transform.parent.GetComponent<Car>();
				if (component == null)
				{
					continue;
				}
				Image componentInChildren = mapIcon.GetComponentInChildren<Image>(includeInactive: true);
				if (componentInChildren == null || mapIcon.Text == null)
				{
					continue;
				}
				bool flag = !component.IsInBardo;
				mapIcon.Text.gameObject.SetActive(flag);
				componentInChildren.gameObject.SetActive(flag);
				if (!flag || !component.CarType.IsFreight)
				{
					continue;
				}
				OpsController shared = OpsController.Shared;
				Color color = Color.white;
				if (shared != null && CanQueryDestinationInfo(shared, component) && shared.TryGetDestinationInfo(component, out var _, out var isAtDestination, out var _, out var destination))
				{
					Area area = shared.AreaForCarPosition(destination);
					if (area != null)
					{
						color = area.tagColor;
					}
					float maxColorComponent = color.maxColorComponent;
					if ((maxColorComponent >= 0.99f) ? isAtDestination : (!isAtDestination))
					{
						if (maxColorComponent < 0.99f)
						{
							float num = 1f / Mathf.Max(maxColorComponent, 0.0001f);
							color *= num;
						}
						else
						{
							Color.RGBToHSV(color, out var H, out var S, out var V);
							V *= 0.6f;
							color = Color.HSVToRGB(H, S, V);
							color.a = 1f;
						}
					}
				}
				componentInChildren.color = color;
				yield return null;
			}
			yield return null;
		}
	}

	public void Rebuild()
	{
		Loader.LogDebug("Rebuild");
		if (cullingGroup != null)
		{
			cullingGroup.Dispose();
		}
		CreateSwitches();
		Camera mapCamera = MapBuilder.Shared.mapCamera;
		cullingGroup = new CullingGroup();
		cullingGroup.targetCamera = mapCamera;
		cullingGroup.onStateChanged = CullingGroupStateChanged;
		cullingGroup.SetBoundingDistances(new float[1] { float.PositiveInfinity });
		cullingGroup.SetDistanceReferencePoint(mapCamera.transform);
		cullingSpheres = new BoundingSphere[junctionMarkers.Count];
		UpdateCullingSpheres();
		cullingGroup.SetBoundingSpheres(cullingSpheres);
		cullingGroup.SetBoundingSphereCount(cullingSpheres.Length);
	}

	private void CullingGroupStateChanged(CullingGroupEvent sphere)
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		int index = sphere.index;
		if (index >= 0 && index < junctionMarkers.Count)
		{
			_ = junctionMarkers[index].SwitchDescriptor;
			if (sphere.isVisible && !sphere.wasVisible)
			{
				junctionMarkers[index].JunctionMarker.SetActive(value: true);
			}
			else if (!sphere.isVisible && sphere.wasVisible)
			{
				junctionMarkers[index].JunctionMarker.SetActive(value: false);
			}
		}
	}

	private void UpdateCullingSpheres()
	{
		for (int i = 0; i < junctionMarkers.Count && i < cullingSpheres.Length; i++)
		{
			Vector3 pos = WorldTransformer.GameToWorld(junctionMarkers[i].SwitchDescriptor.geometry.switchHome);
			cullingSpheres[i] = new BoundingSphere(pos, 1f);
		}
	}

	// 0.6.3 builds switch descriptors for track in disabled groups too (areas not opened yet),
	// which the map doesn't draw. Mark a switch only when its three legs are in enabled groups.
	private static bool SwitchIsOnMap(TrackNode node)
	{
		Graph shared = Graph.Shared;
		if (shared == null)
		{
			return true;
		}
		return shared.SegmentsConnectedTo(node).Count((TrackSegment segment) => segment.GroupEnabled) >= 3;
	}

	// Redraw the markers when an area opens or closes.
	private Graph? _groupGraph;

	private void WatchTrackGroups()
	{
		UnwatchTrackGroups();
		_groupGraph = Graph.Shared;
		if (_groupGraph != null)
		{
			_groupGraph.GroupEnabledDidChange += OnGroupEnabledDidChange;
		}
	}

	private void UnwatchTrackGroups()
	{
		if (_groupGraph != null)
		{
			_groupGraph.GroupEnabledDidChange -= OnGroupEnabledDidChange;
		}
		_groupGraph = null;
	}

	private void OnGroupEnabledDidChange(string groupId, bool enabled)
	{
		if (MapState == MapStates.MAPLOADED)
		{
			CreateSwitches();
		}
	}

	private void CreateSwitches()
	{
		//IL_0130: Unknown result type (might be due to invalid IL or missing references)
		//IL_0135: Unknown result type (might be due to invalid IL or missing references)
		//IL_0137: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0211: Unknown result type (might be due to invalid IL or missing references)
		Loader.LogDebug("CreateSwitches");
		if (JunctionsMainline == null || JunctionsBranch == null || JunctionMarker.junctionMarkerPrefabL == null || JunctionMarker.junctionMarkerPrefabR == null || TrackObjectManager.Instance == null || TrackObjectManager.Instance._descriptors.Switches == null)
		{
			return;
		}
		foreach (Entry junctionMarker in junctionMarkers)
		{
			if (junctionMarker.JunctionMarker != null)
			{
				UnityEngine.Object.Destroy(junctionMarker.JunctionMarker);
			}
		}
		junctionMarkers.Clear();
		if (TrackObjectManager.Instance._descriptors.Switches.Count == 0)
		{
			return;
		}
		foreach (Entry junctionMarker2 in junctionMarkers)
		{
			UnityEngine.Object.Destroy(junctionMarker2.JunctionMarker);
		}
		junctionMarkers.Clear();
		foreach (KeyValuePair<string, SwitchDescriptor> @switch in TrackObjectManager.Instance._descriptors.Switches)
		{
			SwitchDescriptor value = @switch.Value;
			TrackNode node = value.node;
			if (!SwitchIsOnMap(node))
			{
				continue;
			}
			GameObject gameObject = new GameObject("JunctionMarker (" + node.id + ")");
			gameObject.SetActive(value: false);
			if (mainlineSwitches.Contains(node.id))
			{
				gameObject.transform.SetParent(JunctionsMainline.transform, worldPositionStays: false);
			}
			else
			{
				gameObject.transform.SetParent(JunctionsBranch.transform, worldPositionStays: false);
			}
			junctionMarkers.Add(new Entry(value, gameObject));
			gameObject.transform.localPosition = value.geometry.switchHome + Vector3.up * 2000f;
			gameObject.transform.localRotation = value.geometry.aPointRail.Points.First().Rotation;
			UnityEngine.Object.Instantiate((value.geometry.aPointRail.hand == Hand.Right) ? JunctionMarker.junctionMarkerPrefabL : JunctionMarker.junctionMarkerPrefabR, gameObject.transform).junction = node;
		}
	}

	public void OnSettingsChanged()
	{
		RefreshOverlayDropdown();
		if (Junctions == null || JunctionMarker.junctionMarkerPrefabL == null || JunctionMarker.junctionMarkerPrefabR == null || MapState != MapStates.MAPLOADED || MapBuilder.Shared == null || MapWindow.instance == null)
		{
			return;
		}
		if (_lastShowAdvancedMapWindowSettings != Settings.ShowAdvancedMapWindowSettings)
		{
			DestroyMapSettings();
			if (MapWindow.instance != null && MapWindow.instance._window.IsShown)
			{
				CreateMapSettings();
			}
		}
		CanvasRenderer[] componentsInChildren = JunctionMarker.junctionMarkerPrefabL.GetComponentsInChildren<CanvasRenderer>(includeInactive: true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			componentsInChildren[i].transform.localScale = Vector3.one * Settings.JunctionMarkerScale;
		}
		componentsInChildren = JunctionMarker.junctionMarkerPrefabR.GetComponentsInChildren<CanvasRenderer>(includeInactive: true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			componentsInChildren[i].transform.localScale = Vector3.one * Settings.JunctionMarkerScale;
		}
		componentsInChildren = Junctions.GetComponentsInChildren<CanvasRenderer>(includeInactive: true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			componentsInChildren[i].transform.localScale = Vector3.one * Settings.JunctionMarkerScale;
		}
		if (_flarePrefab != null)
		{
			_flarePrefab.GetComponentInChildren<Image>(includeInactive: true).transform.localScale = Vector3.one * Settings.FlareScale;
		}
		foreach (GameObject value in FlareManager.Shared._instances.Values)
		{
			Image componentInChildren = value.GetComponentInChildren<Image>(includeInactive: true);
			if (componentInChildren != null)
			{
				componentInChildren.transform.localScale = Vector3.one * Settings.FlareScale;
			}
		}
		MapBuilder shared = MapBuilder.Shared;
		shared.segmentLineWidthMin = Settings.TrackLineThickness;
		shared.segmentLineWidthMax = Settings.MapZoomMax / 5000f * 20f;
		RenderTexture targetTexture = shared.mapCamera.targetTexture;
		if ((bool)targetTexture && targetTexture.antiAliasing != (int)Settings.MSAA)
		{
			targetTexture.Release();
			targetTexture.antiAliasing = (int)Settings.MSAA;
		}
		MapWindow instance = MapWindow.instance;
		if (instance != null && instance._window.IsShown)
		{
			shared.mapCamera.orthographicSize = Mathf.Clamp(MapBuilder.Shared.mapCamera.orthographicSize, Settings.MapZoomMin, Settings.MapZoomMax);
			shared.UpdateForZoom();
		}
		if (Crossings != null)
		{
			Crossings.SetActive(Settings.ShowRoadCrossingMarkers && shared.NormalizedScale <= Loader.Settings.MarkerCutoff);
			if (Settings.ShowRoadCrossingMarkers && _crossingMarkers.Count == 0)
			{
				GatherCrossingMarkers();
			}
		}
		if (GradeMarkers != null)
		{
			GradeMarkers.SetActive(Settings.ShowGradeMarkers && shared.NormalizedScale <= Loader.Settings.MarkerCutoff);
			GatherGradeMarkers();
		}
		UpdateGradeLegendColors();
		if (MapWindow.instance != null && MapWindow.instance._window.IsShown)
		{
			MapBuilder.Shared.Rebuild();
		}
		if (resizer != null)
		{
			resizer.SetMinimumSize(Settings.WindowSizeMin);
		}
	}

	private static void CreateTraincarPrefab()
	{
		Sprite sprite = LoadTexture("traincar.png", "MapTraincarIcon");
		_traincarPrefab = UnityEngine.Object.Instantiate(TrainController.Shared.locomotiveMapIconPrefab, prefabHolder.transform);
		GameObject gameObject = _traincarPrefab.gameObject;
		gameObject.hideFlags = HideFlags.HideAndDontSave;
		gameObject.name = "Map Icon Traincar";
		_traincarPrefab.GetComponentInChildren<Image>().sprite = sprite;
		gameObject.AddComponent<CanvasCuller>();
	}

	private static void CreateFlarePrefab()
	{
		float num = Instance?.Settings.FlareScale ?? 0.6f;
		Sprite sprite = LoadTexture("flare.png", "MapFlareIcon");
		_flarePrefab = UnityEngine.Object.Instantiate(TrainController.Shared.locomotiveMapIconPrefab, prefabHolder.transform);
		GameObject gameObject = _flarePrefab.gameObject;
		gameObject.hideFlags = HideFlags.HideAndDontSave;
		gameObject.name = "Map Icon Flare";
		if ((bool)_flarePrefab.Text)
		{
			UnityEngine.Object.DestroyImmediate(_flarePrefab.Text.gameObject);
		}
		Image componentInChildren = _flarePrefab.GetComponentInChildren<Image>();
		componentInChildren.sprite = sprite;
		componentInChildren.transform.localScale = Vector3.one * num;
	}

	private static void CreateTurntablePrefab()
	{
		float num = 2f;
		Texture2D texture2D = new Texture2D(256, 256, TextureFormat.RGBA32, mipChain: false);
		Color[] array = new Color[65536];
		Color turntableMarkerColor = Loader.Settings.TurntableMarkerColor;
		if (turntableMarkerColor.a < 0.2f)
		{
			turntableMarkerColor.a = 1f;
		}
		for (int i = 0; i < 256; i++)
		{
			for (int j = 0; j < 256; j++)
			{
				float num2 = ((float)j - 128f) / 128f;
				float num3 = ((float)i - 128f) / 128f;
				float num4 = Mathf.Sqrt(num2 * num2 + num3 * num3);
				// The pit: a light fill inside a solid rim.
				if (num4 < 0.96f)
				{
					array[i * 256 + j] = new Color(turntableMarkerColor.r, turntableMarkerColor.g, turntableMarkerColor.b, turntableMarkerColor.a * 0.35f);
				}
				else if (num4 < 1f)
				{
					array[i * 256 + j] = new Color(turntableMarkerColor.r * 0.75f, turntableMarkerColor.g * 0.75f, turntableMarkerColor.b * 0.75f, 1f);
				}
				else
				{
					array[i * 256 + j] = Color.clear;
				}
			}
		}
		texture2D.SetPixels(array);
		texture2D.Apply();
		texture2D.name = "MapTurntableIcon";
		texture2D.wrapMode = TextureWrapMode.Clamp;
		Sprite sprite = Sprite.Create(texture2D, new Rect(0f, 0f, texture2D.width, texture2D.height), new Vector2(0.5f, 0.5f));
		sprite.name = "MapTurntableIcon";
		_turntablePrefab = UnityEngine.Object.Instantiate(TrainController.Shared.locomotiveMapIconPrefab, prefabHolder.transform);
		GameObject gameObject = _turntablePrefab.gameObject;
		gameObject.hideFlags = HideFlags.HideAndDontSave;
		gameObject.name = "Map Icon Turntable";
		Image componentInChildren = _turntablePrefab.GetComponentInChildren<Image>();
		componentInChildren.sprite = sprite;
		componentInChildren.transform.localScale = Vector3.one * num;
	}

	private static void CreateCrossingPrefab()
	{
		float num = 0.5f;
		Sprite sprite = LoadCrossingSprite();
		if (sprite == null)
		{
			Texture2D texture2D = new Texture2D(128, 128, TextureFormat.RGBA32, mipChain: false);
			Color[] array = new Color[16384];
			Color color = new Color(0.12f, 0.1f, 0.06f, 0.9f);
			Color color2 = new Color(0.95f, 0.8f, 0.15f, 1f);
			Color color3 = new Color(0.98f, 0.96f, 0.9f, 1f);
			for (int i = 0; i < 128; i++)
			{
				for (int j = 0; j < 128; j++)
				{
					bool flag = j < 10 || j >= 118 || i < 10 || i >= 118;
					bool flag2 = Math.Abs(j - i) <= 10;
					bool flag3 = Math.Abs(127 - j - i) <= 10;
					ref Color reference = ref array[i * 128 + j];
					Color color4;
					if (flag)
					{
						color4 = color2;
					}
					else
					{
						color4 = ((flag2 | flag3) ? color3 : color);
					}
					reference = color4;
				}
			}
			texture2D.SetPixels(array);
			texture2D.Apply();
			texture2D.name = "MapCrossingIconFallback";
			texture2D.wrapMode = TextureWrapMode.Clamp;
			sprite = Sprite.Create(texture2D, new Rect(0f, 0f, texture2D.width, texture2D.height), new Vector2(0.5f, 0.5f));
			sprite.name = "MapCrossingIconFallback";
		}
		_crossingPrefab = UnityEngine.Object.Instantiate(TrainController.Shared.locomotiveMapIconPrefab, prefabHolder.transform);
		GameObject gameObject = _crossingPrefab.gameObject;
		gameObject.hideFlags = HideFlags.HideAndDontSave;
		gameObject.name = "Map Icon Crossing";
		if (_crossingPrefab.Text != null)
		{
			UnityEngine.Object.DestroyImmediate(_crossingPrefab.Text.gameObject);
		}
		Image componentInChildren = _crossingPrefab.GetComponentInChildren<Image>();
		componentInChildren.sprite = sprite;
		componentInChildren.color = Color.white;
		componentInChildren.preserveAspect = true;
		componentInChildren.transform.localScale = Vector3.one * num;
	}

	public static Sprite? LoadTexture(string fileName, string name)
	{
		string text = Path.Combine(Loader.Context.ModDirectory, fileName);
		if (!File.Exists(text))
		{
			Loader.Log("Icon file not found: " + text);
			return null;
		}
		Texture2D texture2D = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false);
		texture2D.name = name;
		texture2D.wrapMode = TextureWrapMode.Clamp;
		byte[] data;
		try
		{
			data = File.ReadAllBytes(text);
		}
		catch (Exception ex)
		{
			Loader.Log("Failed reading icon '" + fileName + "': " + ex.Message);
			return null;
		}
		if (!LoadImage(texture2D, data))
		{
			Loader.Log("Unable to decode icon PNG '" + fileName + "'");
			return null;
		}
		texture2D.filterMode = FilterMode.Bilinear;
		Sprite sprite = Sprite.Create(texture2D, new Rect(0f, 0f, texture2D.width, texture2D.height), new Vector2(0.5f, 0.5f));
		sprite.name = name;
		OwnedAssets.Add(texture2D);
		OwnedAssets.Add(sprite);
		return sprite;
	}

	// Texture2D.LoadImage by reflection: the build's reference libraries can't resolve the
	// game's Unity overloads of it.
	private static readonly System.Reflection.MethodInfo LoadImageMethod = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule")?.GetMethod("LoadImage", new Type[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });

	private static bool LoadImage(Texture2D texture, byte[] data)
	{
		return LoadImageMethod != null && (bool)LoadImageMethod.Invoke(null, new object[] { texture, data, false });
	}

	private void GatherTraincarMarkers()
	{
		foreach (Car car2 in TrainController.Shared.Cars)
		{
			Car car = car2;
			MapIcon marker = car.GetComponentInChildren<MapIcon>(includeInactive: true);
			if (!car.CarType.IsLocomotive || !(marker == null))
			{
				if (car.CarType.IsLocomotive)
				{
					RememberClickHandler(marker);
					marker.OnClick = OnClick;
				}
				else if (!marker)
				{
					AddTraincarMarker(car);
				}
				MapIcon componentInChildren = car.GetComponentInChildren<MapIcon>(includeInactive: true);
				if (componentInChildren != null)
				{
					AttachTrainMarkerData(car, componentInChildren);
				}
			}
			void OnClick()
			{
				if (Instance == null)
				{
					marker.OnClick = () =>
					{
						CarPickable.HandleShowInspector(car);
					};
					CarPickable.HandleShowInspector(car);
				}
				else
				{
					Instance.mapCameraTarget = car;
					MapWindow.instance.mapDrag._isDragging = false;
					if (GameInput.IsShiftDown)
					{
						TrainController.Shared.SelectedCar = car;
					}
					if (GameInput.IsControlDown)
					{
						CameraSelector.shared.FollowCar(car);
					}
					CarInspector.Show(car);
				}
			}
		}
	}

	private void DestroyTraincarMarkers()
	{
		foreach (KeyValuePair<Car, MapIcon> ownedCarIcon in _ownedCarIcons)
		{
			if (ownedCarIcon.Key != null && ownedCarIcon.Key.MapIcon == ownedCarIcon.Value)
			{
				ownedCarIcon.Key.MapIcon = null;
			}
			if (ownedCarIcon.Value != null)
			{
				UnityEngine.Object.DestroyImmediate(ownedCarIcon.Value.gameObject);
			}
		}
		_ownedCarIcons.Clear();
	}

	internal static void AddTraincarMarker(Car car)
	{
		if (Instance == null || car == null || car.CarType.IsLocomotive || car.MapIcon != null)
		{
			return;
		}
		car.MapIcon = UnityEngine.Object.Instantiate(traincarPrefab, car.transform);
		Instance._ownedCarIcons[car] = car.MapIcon;
		if (car.CarType.IsTender)
		{
			car.MapIcon.SetText(car.Ident.RoadNumber);
		}
		else
		{
			car.MapIcon.SetText("<line-height=70%>" + car.Ident.ReportingMark + "\n" + car.Ident.RoadNumber);
		}
		Image componentInChildren = car.MapIcon.GetComponentInChildren<Image>();
		Vector3 localScale = componentInChildren.transform.localScale;
		localScale.y = car.carLength / 11f * localScale.y;
		componentInChildren.transform.localScale = localScale;
		TMP_Text componentInChildren2 = car.MapIcon.GetComponentInChildren<TMP_Text>();
		componentInChildren2.horizontalAlignment = HorizontalAlignmentOptions.Left;
		componentInChildren2.enableAutoSizing = false;
		componentInChildren2.fontSizeMin = 19f;
		componentInChildren2.fontSize = 19f;
		componentInChildren2.autoSizeTextContainer = true;
		componentInChildren2.transform.localPosition = Vector3.zero;
		car.MapIcon.OnClick = () =>
		{
			if ((bool)Instance)
			{
				Instance.mapCameraTarget = car;
			}
			MapWindow.instance.mapDrag._isDragging = false;
			if (GameInput.IsShiftDown)
			{
				TrainController.Shared.SelectedCar = car;
			}
			if (GameInput.IsControlDown)
			{
				CameraSelector.shared.FollowCar(car);
			}
			CarInspector.Show(car);
		};
		car.UpdateMapIconPosition(car._mover.Position, car._mover.Rotation);
		AttachTrainMarkerData(car, car.MapIcon);
	}

	private void GatherFlareMarkers()
	{
		foreach (GameObject value in FlareManager.Shared._instances.Values)
		{
			FlarePickable componentInChildren = value.GetComponentInChildren<FlarePickable>();
			if (!componentInChildren.GetComponentInChildren<MapIcon>())
			{
				AddFlareMarker(componentInChildren);
			}
		}
	}

	private void DestroyFlareMarkers()
	{
		foreach (MapIcon value in _ownedFlareIcons.Values)
		{
			if (value != null)
			{
				UnityEngine.Object.DestroyImmediate(value.gameObject);
			}
		}
		_ownedFlareIcons.Clear();
	}

	internal static void AddFlareMarker(FlarePickable flare)
	{
		if (Instance == null || flare == null || MapState != MapStates.MAPLOADED || (Instance._ownedFlareIcons.TryGetValue(flare, out MapIcon value) && value != null) || flare.GetComponentInChildren<MapIcon>(includeInactive: true) != null)
		{
			return;
		}
		MapIcon mapIcon = UnityEngine.Object.Instantiate(flarePrefab, flare.transform);
		mapIcon.transform.position = flare.transform.position + Vector3.up * 1000f;
		mapIcon.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
		mapIcon.OnClick = () =>
		{
			if (flare != null)
			{
				flare.Activate(ObjectPicker.CreateEvent(PickableActivation.Primary));
			}
		};
		Instance._ownedFlareIcons[flare] = mapIcon;
	}

	// Markers by turntable, from the track itself (Graph.Turntables), so a turntable gets its circle
	// whether or not its model and controls are built yet. Runs whenever the map opens too, as
	// turntables can come and go with track groups.
	private static readonly Dictionary<Turntable, MapIcon> _turntableMarkers = new Dictionary<Turntable, MapIcon>();

	private static int _loggedTurntables = -1;

	private void GatherTurntables()
	{
		DestroyTurntableMarkers();
		EnsureTurntableMarkers();
	}

	private void EnsureTurntableMarkers()
	{
		Graph graph = Graph.Shared;
		if (Turntables == null || graph == null)
		{
			return;
		}
		List<Turntable> all = graph.Turntables.Where((Turntable t) => t != null).ToList();
		foreach (Turntable gone in _turntableMarkers.Keys.Where((Turntable t) => !all.Contains(t) || _turntableMarkers[t] == null).ToList())
		{
			if (_turntableMarkers[gone] != null)
			{
				UnityEngine.Object.Destroy(_turntableMarkers[gone].gameObject);
			}
			_turntableMarkers.Remove(gone);
		}
		foreach (Turntable turntable in all)
		{
			if (!_turntableMarkers.ContainsKey(turntable))
			{
				MapIcon icon = AddTurntableMarker(turntable);
				if (icon != null)
				{
					_turntableMarkers[turntable] = icon;
				}
			}
		}
		if (_loggedTurntables != all.Count)
		{
			_loggedTurntables = all.Count;
			int controllers = UnityEngine.Object.FindObjectsByType<TurntableController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
			Loader.Log($"Turntables on the track: {all.Count} ({string.Join(", ", all.Select((Turntable t) => t.id))}); {_turntableMarkers.Count} marked; {controllers} turntable control(s) built");
		}
	}

	// The helper that turns a turntable, on its controller, once the game has built one.
	private static TurntableHelper? HelperFor(Turntable turntable)
	{
		TurntableController controller = Graph.Shared?.TurntableControllerForId(turntable.id);
		if (controller == null)
		{
			controller = UnityEngine.Object.FindObjectsByType<TurntableController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
				.FirstOrDefault((TurntableController c) => c != null && (c.turntable == turntable || c.turntableId == turntable.id));
		}
		if (controller == null)
		{
			Loader.Log("Turntable " + turntable.id + " has no controls built in the game, so it can't be turned from the map.");
			return null;
		}
		TurntableHelper helper = controller.GetComponent<TurntableHelper>();
		if (helper == null)
		{
			helper = controller.gameObject.AddComponent<TurntableHelper>();
			helper.OnRotationComplete = () =>
			{
				Instance?.RefreshMapAfterTurntableRotation();
			};
			_turntableHelpers.Add(helper);
		}
		helper.EnsureInitialized();
		return helper;
	}

	private void DestroyTurntableMarkers()
	{
		foreach (MapIcon icon in _turntableMarkers.Values)
		{
			if (icon != null)
			{
				UnityEngine.Object.Destroy(icon.gameObject);
			}
		}
		_turntableMarkers.Clear();
		_turntableHelpers.Clear();
	}

	internal static MapIcon? AddTurntableMarker(Turntable turntable)
	{
		if (turntable == null)
		{
			return null;
		}
		MapIcon mapIcon = turntablePrefab;
		if (mapIcon == null || Instance == null || Instance.Turntables == null)
		{
			return null;
		}
		MapIcon mapIcon2 = UnityEngine.Object.Instantiate(mapIcon, Instance.Turntables.transform);
		mapIcon2.transform.position = WorldTransformer.GameToWorld(turntable.Position) + Vector3.up * 2500f;
		mapIcon2.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
		mapIcon2.SetText("");
		mapIcon2.gameObject.AddComponent<TurntableIconScaleOverride>();
		RectTransform component = mapIcon2.GetComponent<RectTransform>();
		if (component != null)
		{
			component.sizeDelta = new Vector2(300f, 300f);
		}
		Image ring = mapIcon2.GetComponentInChildren<Image>();
		if (ring != null)
		{
			// The pit, to scale: the icon is held at half size and the image at twice that, so a
			// canvas unit is a meter. As wide as the bridge, which the map draws across it.
			float diameter = turntable.radius * 2f;
			RectTransform ringRect = ring.rectTransform;
			ringRect.anchorMin = ringRect.anchorMax = ringRect.pivot = new Vector2(0.5f, 0.5f);
			ringRect.sizeDelta = new Vector2(diameter, diameter);
			ring.enabled = Loader.Settings.ShowTurntableMarkers;
			mapIcon2.gameObject.AddComponent<TurntableBridgeMarker>().Init(turntable, ring);
		}
		mapIcon2.OnClick = () =>
		{
			TurntableHelper? helper = HelperFor(turntable);
			if (helper == null)
			{
				return;
			}
			if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
			{
				ShowTurntable180Control(helper);
			}
			else
			{
				bool clockwise = !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt);
				ShowTurntableControl(helper, clockwise);
			}
		};
		return mapIcon2;
	}

	// Keeps the map's own drawing of the bridge (the track across the circle) turned the way the
	// turntable is: redraws the map every half second while it turns, and once more when it stops,
	// however it was turned (from the map or by the lever). Hides the circle with the setting.
	private sealed class TurntableBridgeMarker : MonoBehaviour
	{
		private const float RedrawEvery = 0.5f;

		private Turntable? _turntable;
		private Image? _ring;
		private float _drawnAngle;
		private float _nextRedraw;
		private bool _turning;

		// Sizes the circle to the bridge's length as it comes out on the map, measured in the world
		// (the icon's scaling isn't a fixed number of meters per unit), and keeps it so.
		private readonly Vector3[] _corners = new Vector3[4];

		private void FitRing()
		{
			if (_ring == null || _turntable == null)
			{
				return;
			}
			RectTransform rect = _ring.rectTransform;
			rect.GetWorldCorners(_corners);
			Vector3 across = _corners[3] - _corners[0];
			across.y = 0f;
			float width = across.magnitude;
			float want = _turntable.radius * 2f;
			if (width < 0.001f || Mathf.Abs(width - want) < want * 0.01f)
			{
				return;
			}
			rect.sizeDelta *= want / width;
		}

		public void Init(Turntable turntable, Image ring)
		{
			_turntable = turntable;
			_ring = ring;
			_drawnAngle = turntable.Angle;
		}

		private void LateUpdate()
		{
			if (_turntable == null)
			{
				return;
			}
			bool show = Loader.Settings.ShowTurntableMarkers;
			if (_ring != null && _ring.enabled != show)
			{
				_ring.enabled = show;
			}
			FitRing();
			// With the map closed, leave it: the angle still differs when it opens, and it's redrawn then.
			if (Mathf.Abs(Mathf.DeltaAngle(_turntable.Angle, _drawnAngle)) < 0.05f || MapWindow.instance == null || !MapWindow.instance._window.IsShown)
			{
				return;
			}
			bool stopped = _turntable.StopIndex.HasValue;
			if (!stopped)
			{
				_turning = true;
			}
			if ((stopped && _turning) || Time.unscaledTime >= _nextRedraw)
			{
				_nextRedraw = Time.unscaledTime + RedrawEvery;
				_drawnAngle = _turntable.Angle;
				if (stopped)
				{
					_turning = false;
				}
				Instance?.RefreshMapAfterTurntableRotation();
			}
		}
	}

	private static void ShowTurntableControl(TurntableHelper helper, bool clockwise)
	{
		if (!(helper == null) && !(helper.Controller == null))
		{
			if (IsClientMultiplayer() && !IsHostMultiplayer())
			{
				Loader.LogDebug("Turntable map controls are host-only in multiplayer.");
			}
			else if (!Loader.Settings.EnableTurntableControl)
			{
				Loader.LogDebug("Turntable control is disabled in settings. Enable it in the mod settings to rotate turntables.");
			}
			else if (helper.ActiveTrackIndexes.Count == 0)
			{
				Loader.LogDebug("No active tracks connected to turntable");
			}
			else if (clockwise ? helper.RotateClockwise() : helper.RotateCounterClockwise())
			{
				string text = (clockwise ? "clockwise" : "counterclockwise");
				Loader.LogDebug("Rotating turntable " + text + " to the next track. Click = clockwise, Alt+Click = counterclockwise, Shift+Click = 180°");
			}
		}
	}

	private static void ShowTurntable180Control(TurntableHelper helper)
	{
		if (!(helper == null) && !(helper.Controller == null))
		{
			if (IsClientMultiplayer() && !IsHostMultiplayer())
			{
				Loader.LogDebug("Turntable map controls are host-only in multiplayer.");
			}
			else if (!Loader.Settings.EnableTurntableControl)
			{
				Loader.LogDebug("Turntable control is disabled in settings. Enable it in the mod settings to rotate turntables.");
			}
			else if (helper.Rotate180())
			{
				Loader.LogDebug("Rotating turntable 180 degrees to reverse engine");
			}
		}
	}

	private void LateUpdate()
	{
		if (MapState != MapStates.MAPLOADED || MapBuilder.Shared == null || MapWindow.instance == null)
		{
			return;
		}
		Camera mapCamera = MapBuilder.Shared.mapCamera;
		if (!SettingsWindow.IsOpen && GameInput.Shared._gameActionMap.enabled)
		{
			if (Settings.mapToggle.Down())
			{
				if (resizer != null)
				{
					resizer.Toggle();
				}
				return;
			}
			if (Settings.mapFollow.Down())
			{
				mapFollowMode = !mapFollowMode;
			}
			else if (Settings.mapRecenter.Down())
			{
				mapCameraTarget = (mapFollowMode ? Camera.main : null);
				MapWindow.instance.mapDrag._isDragging = false;
				Vector3 currentCameraPosition = CameraSelector.shared.CurrentCameraPosition;
				currentCameraPosition.y = 5000f;
				mapCamera.transform.localPosition = currentCameraPosition;
			}
		}
		if (mapFollowMode && mapCameraTarget != null)
		{
			if (mapCameraTarget is Car car)
			{
				Vector3 position = WorldTransformer.GameToWorld(Vector3.Lerp(car.LastBodyPosition[0], car.LastBodyPosition[1], 0.5f));
				position.y = mapCamera.transform.position.y;
				mapCamera.transform.position = position;
			}
			else if (mapCameraTarget is Camera)
			{
				Vector3 position2 = Camera.main.transform.position;
				position2.y = mapCamera.transform.position.y;
				mapCamera.transform.position = position2;
			}
		}
		MapWindow instance = MapWindow.instance;
		if (instance._window != null && instance._window.IsShown)
		{
			UpdateOverlayTopOffsets();
		}
		MapDrag mapDrag = MapWindow.instance.mapDrag;
		if (mapDrag._isDragging)
		{
			mapCameraTarget = null;
		}
		if (!mapDrag._pointerOver || !GameInput.IsMouseOverGameWindow(instance._window))
		{
			if (_gradeTooltipGo != null && _gradeTooltipGo.activeSelf)
			{
				_gradeTooltipGo.SetActive(value: false);
			}
			if (_trainTooltipGo != null && _trainTooltipGo.activeSelf)
			{
				_trainTooltipGo.SetActive(value: false);
			}
			return;
		}
		if (Settings.ShowGradeOnHover)
		{
			Vector2 vector = mapDrag.NormalizedMousePosition();
			Vector3 origin = instance.mapBuilder.mapCamera.ViewportPointToRay(vector).origin;
			float num = ((mapCamera.targetTexture != null) ? mapCamera.targetTexture.height : Screen.height);
			float num2 = 20f * (2f * mapCamera.orthographicSize) / num;
			TrackSegment trackSegment = null;
			float num3 = float.MaxValue;
			foreach (TrackSegment segment in Graph.Shared.Segments)
			{
				if (segment != null && segment.a != null && segment.b != null)
				{
					float num4 = DistanceToLineSegmentXZ(origin, WorldTransformer.GameToWorld(segment.a.Position), WorldTransformer.GameToWorld(segment.b.Position));
					if (num4 < num3)
					{
						num3 = num4;
						trackSegment = segment;
					}
				}
			}
			if (trackSegment != null && num3 <= num2)
			{
				if (_gradeTooltipGo == null)
				{
					CreateGradeTooltip();
				}
				float num5 = 0f;
				num5 = ((!_segmentGrades.TryGetValue(trackSegment.id, out GradeInfo value)) ? ComputeSegmentGrade(trackSegment) : value.Grade);
				string text = "Branch Line";
				string value2;
				string value3;
				if (mainlineSegments.Contains(trackSegment.id))
				{
					text = "Main Line";
				}
				else if (_passengerStopSegments.Contains(trackSegment.id) && _passengerStopSegmentNames.TryGetValue(trackSegment.id, out value2))
				{
					text = value2;
				}
				else if (_industrialSegments.Contains(trackSegment.id) && _industrialSegmentNames.TryGetValue(trackSegment.id, out value3))
				{
					text = value3;
				}
				string text2 = "";
				string text3 = " ≈";
				if (num5 > 0.05f)
				{
					text2 = "+";
					text3 = " ▲";
				}
				else if (num5 < -0.05f)
				{
					text2 = "-";
					text3 = " ▼";
				}
				if (_gradeTooltipText != null)
				{
					float num6 = Mathf.Abs(num5);
					string text4;
					if (num6 < 0.1f)
					{
						text4 = "#66BB6A";
					}
					else if (num6 < 1f)
					{
						text4 = "#8BC34A";
					}
					else if (num6 < 2f)
					{
						text4 = "#FFD54F";
					}
					else
					{
						text4 = ((!(num6 < 3f)) ? "#EF5350" : "#FF9800");
					}
					Color white = Color.white;
					if (Settings != null)
					{
						white = Settings.TrackColorBranch;
						if (mainlineSegments.Contains(trackSegment.id))
						{
							white = Settings.TrackColorMainline;
						}
						if (_industrialSegments.Contains(trackSegment.id) && !mainlineSegments.Contains(trackSegment.id) && !_passengerStopSegments.Contains(trackSegment.id))
						{
							white = ((!Settings.EnableIndustryAreaColors || !_industrialSegmentColors.TryGetValue(trackSegment.id, out var value4)) ? Settings.TrackColorIndustrial : value4);
						}
						if (Settings.EnablePassengerStopTracking && _passengerStopSegments.Contains(trackSegment.id))
						{
							white = Settings.TrackColorPax;
						}
					}
					else
					{
						white = new Color(0.74f, 0.74f, 0.74f);
						if (mainlineSegments.Contains(trackSegment.id))
						{
							white = new Color(0.31f, 0.76f, 0.97f);
						}
						if (_industrialSegments.Contains(trackSegment.id) && !mainlineSegments.Contains(trackSegment.id) && !_passengerStopSegments.Contains(trackSegment.id))
						{
							white = ((!_industrialSegmentColors.TryGetValue(trackSegment.id, out var value5)) ? new Color(0.51f, 0.78f, 0.52f) : value5);
						}
						if (_passengerStopSegments.Contains(trackSegment.id))
						{
							white = new Color(0.73f, 0.41f, 0.78f);
						}
					}
					string text5 = "#" + ColorUtility.ToHtmlStringRGB(white);
					_gradeTooltipText.richText = true;
					_gradeTooltipText.text = "<b><color=" + text5 + ">" + text + "</color></b> • " + $"<color={text4}>{text2}{Mathf.Abs(num5):F1}%{text3}</color>";
				}
				if (_gradeTooltipGo != null && !_gradeTooltipGo.activeSelf)
				{
					_gradeTooltipGo.SetActive(value: true);
				}
			}
			else if (_gradeTooltipGo != null && _gradeTooltipGo.activeSelf)
			{
				_gradeTooltipGo.SetActive(value: false);
			}
		}
		else if (_gradeTooltipGo != null && _gradeTooltipGo.activeSelf)
		{
			_gradeTooltipGo.SetActive(value: false);
		}
		if (Settings.ShowTrainHoverDetails)
		{
			Vector2 vector2 = mapDrag.NormalizedMousePosition();
			if (Physics.Raycast(instance.mapBuilder.mapCamera.ViewportPointToRay(vector2), out var hitInfo, 10000f))
			{
				TrainMarkerData tmd = hitInfo.collider.GetComponentInParent<TrainMarkerData>();
				if (tmd != null && tmd.Car != null && _trainInfoCache.TryGetValue(tmd.Car.id, out TrainInfo value6))
				{
					if (tmd.Car.CarType.IsLocomotive || !Settings.ShowIndividualCarTooltip)
					{
						ShowTrainTooltip(value6);
					}
					else
					{
						FreightCarInfo freightCarInfo = value6.FreightCars.FirstOrDefault((FreightCarInfo f) => f.Car == tmd.Car);
						if (freightCarInfo != null)
						{
							ShowFreightCarTooltip(freightCarInfo);
						}
						else
						{
							ShowTrainTooltip(value6);
						}
					}
				}
				else
				{
					HideTrainTooltip();
				}
			}
			else
			{
				HideTrainTooltip();
			}
		}
		else
		{
			HideTrainTooltip();
		}
		if (!GameInput.Shared.PlaceFlare)
		{
			return;
		}
		Vector2 vector3 = mapDrag.NormalizedMousePosition();
		instance.mapBuilder.mapCamera.ViewportPointToRay(vector3);
		if (instance.TryGetGamePointForViewportNormalizedPoint(vector3, out Vector3 point))
		{
			Location? location = LocationFromGamePoint(point, 50f);
			if (location.HasValue)
			{
				FlareManager.Shared.PlaceFlare(location.Value);
			}
		}
	}

	public Location? LocationFromGamePoint(Vector3 gamePosition, float radius)
	{
		List<Location> list = new List<Location>();
		foreach (TrackSegment segment in Graph.Shared.Segments)
		{
			if (Graph.Shared.TryGetLocationFromPoint(segment, gamePosition, radius, out var output) && output.IsValid)
			{
				list.Add(output);
			}
		}
		if (list.Count > 0)
		{
			return list.OrderBy((Location a) => Vector3.Magnitude(a.GetPosition() - gamePosition)).First();
		}
		return null;
	}

	private static void RememberClickHandler(MapIcon icon)
	{
		if (Instance != null && icon != null && !Instance._originalClicks.ContainsKey(icon))
		{
			Instance._originalClicks.Add(icon, icon.OnClick);
		}
	}

	private void CaptureNativeMapSettings()
	{
		_originalBuilder = MapBuilder.Shared;
		if (!(_originalBuilder == null))
		{
			_originalLineMin = _originalBuilder.segmentLineWidthMin;
			_originalLineMax = _originalBuilder.segmentLineWidthMax;
		}
	}

	private void ReleaseMapOwnership()
	{
		DestroyTraincarMarkers();
		DestroyFlareMarkers();
		foreach (KeyValuePair<MapIcon, Action> originalClick in _originalClicks)
		{
			if (originalClick.Key != null)
			{
				originalClick.Key.OnClick = originalClick.Value;
			}
		}
		_originalClicks.Clear();
		foreach (TurntableHelper turntableHelper in _turntableHelpers)
		{
			if (turntableHelper != null)
			{
				UnityEngine.Object.DestroyImmediate(turntableHelper);
			}
		}
		_turntableHelpers.Clear();
		TrainMarkerData[] array = UnityEngine.Object.FindObjectsByType<TrainMarkerData>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < array.Length; i++)
		{
			UnityEngine.Object.DestroyImmediate(array[i]);
		}
		SignalIconColorizer[] array2 = UnityEngine.Object.FindObjectsByType<SignalIconColorizer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < array2.Length; i++)
		{
			UnityEngine.Object.DestroyImmediate(array2[i]);
		}
		if (_originalBuilder != null)
		{
			_originalBuilder.segmentLineWidthMin = _originalLineMin;
			_originalBuilder.segmentLineWidthMax = _originalLineMax;
			_originalBuilder.UpdateForZoom();
		}
		_originalBuilder = null;
	}

	private static void ResetStaticState()
	{
		foreach (UnityEngine.Object ownedAsset in OwnedAssets)
		{
			if (ownedAsset != null)
			{
				UnityEngine.Object.Destroy(ownedAsset);
			}
		}
		OwnedAssets.Clear();
		_mainlineSegments = null;
		_mainlineSwitches = null;
		_industrialSegments.Clear();
		_industrialSegmentColors.Clear();
		_industrialSegmentNames.Clear();
		_passengerStopSegments.Clear();
		_passengerStopSegmentNames.Clear();
		_segmentGrades.Clear();
		_spawnPointCategories.Clear();
		_prefabHolder = null;
		_traincarPrefab = null;
		_flarePrefab = null;
		_turntablePrefab = null;
		_crossingPrefab = null;
		JunctionMarker.junctionMarkerPrefabL = null;
		JunctionMarker.junctionMarkerPrefabR = null;
		JunctionMarker.matJunctionGreen = null;
		JunctionMarker.matJunctionRed = null;
	}

	private void RefreshTrackCategories()
	{
		_industrialSegments.Clear();
		_industrialSegmentColors.Clear();
		_industrialSegmentNames.Clear();
		_passengerStopSegments.Clear();
		_passengerStopSegmentNames.Clear();
		_mainlineSegments = null;
		_mainlineSwitches = null;
		populateSegmentsAndSwitches();
		OpsController shared = OpsController.Shared;
		if (shared == null)
		{
			return;
		}
		HashSet<string> hashSet = new HashSet<string>(Graph.Shared.Segments.Select((TrackSegment s) => s.id));
		foreach (Area area in shared.Areas)
		{
			foreach (Industry industry in area.Industries)
			{
				foreach (IndustryComponent component in industry.Components)
				{
					if (!component.IsProgressionEnabled || component is ProgressionIndustryComponent)
					{
						continue;
					}
					Color value = ((area.tagColor == default(Color)) ? Settings.TrackColorIndustrial : area.tagColor);
					foreach (TrackSpan trackSpan in component.TrackSpans)
					{
						if (trackSpan == null)
						{
							continue;
						}
						foreach (TrackSegment segment in trackSpan.GetSegments())
						{
							if (hashSet.Contains(segment.id))
							{
								_industrialSegments.Add(segment.id);
								_industrialSegmentColors[segment.id] = value;
								_industrialSegmentNames[segment.id] = component.DisplayName;
							}
						}
					}
				}
			}
		}
		PassengerStop[] allPassengerStops = shared.AllPassengerStops;
		foreach (PassengerStop passengerStop in allPassengerStops)
		{
			if (!passengerStop.IsProgressionEnabled)
			{
				continue;
			}
			foreach (TrackSpan trackSpan2 in passengerStop.TrackSpans)
			{
				if (trackSpan2 == null)
				{
					continue;
				}
				foreach (TrackSegment segment2 in trackSpan2.GetSegments())
				{
					if (hashSet.Contains(segment2.id))
					{
						_passengerStopSegments.Add(segment2.id);
						_passengerStopSegmentNames[segment2.id] = passengerStop.DisplayName;
					}
				}
			}
		}
	}

	private void UpdateVisualData()
	{
		if (_mapLoadPending)
		{
			OnMapDidLoad(default);
		}
		if (MapState == MapStates.MAPLOADED)
		{
			if (_visualRefreshPending)
			{
				_visualRefreshPending = false;
				RefreshTrackCategories();
				ComputeSegmentGrades();
				Rebuild();
				GatherGradeMarkers();
				MapBuilder.Shared?.Rebuild();
			}
			if (Settings.Overlay >= TrackOverlayMode.TrackClass && MapWindow.instance != null && MapWindow.instance._window.IsShown && Time.unscaledTime >= _nextOverlayRefresh)
			{
				_nextOverlayRefresh = Time.unscaledTime + 1f;
				MapBuilder.Shared?.RefreshSegmentColors();
			}
		}
	}

	private Color OverlayColor(TrackSegment segment, Color nativeColor)
	{
		if (!segment.Available)
		{
			if (Settings.Overlay != TrackOverlayMode.Routes)
			{
				return nativeColor;
			}
			if (!Settings.EnableIndustryAreaColors)
			{
				return Settings.TrackColorUnavailable;
			}
			return Settings.TrackColorUnreachable;
		}
		if (segment.ConstructionState != TrackConstructionState.Complete)
		{
			return nativeColor;
		}
		switch (Settings.Overlay)
		{
		case TrackOverlayMode.Grade:
			return GetGradeMarkerColor(ComputeSegmentGrade(segment));
		case TrackOverlayMode.TrackClass:
		{
			int num = OverlayMath.ClassBand(segment.PostedTrackClass);
			if (num >= 0)
			{
				return ClassColors[num];
			}
			return Color.gray;
		}
		case TrackOverlayMode.Condition:
		case TrackOverlayMode.Cleanliness:
		{
			TrackConditionController shared = TrackConditionController.Shared;
			if (shared == null)
			{
				return Color.gray;
			}
			int num2 = OverlayMath.UnitBand((Settings.Overlay == TrackOverlayMode.Condition) ? shared.GetCondition(segment) : shared.GetRightOfWayClearing(segment));
			if (num2 >= 0)
			{
				return MaintenanceColors[num2];
			}
			return Color.gray;
		}
		default:
			if (Settings.EnablePassengerStopTracking && _passengerStopSegments.Contains(segment.id))
			{
				return Settings.TrackColorPax;
			}
			if (mainlineSegments.Contains(segment.id))
			{
				return Settings.TrackColorMainline;
			}
			if (_industrialSegments.Contains(segment.id) && !_passengerStopSegments.Contains(segment.id))
			{
				if (!Settings.EnableIndustryAreaColors || !_industrialSegmentColors.TryGetValue(segment.id, out var value))
				{
					return Settings.TrackColorIndustrial;
				}
				return value;
			}
			return Settings.TrackColorBranch;
		}
	}

	private void AddOverlayLegendItems()
	{
		if (Settings.Overlay == TrackOverlayMode.Grade)
		{
			AddLegendItem("Flat (< 0.1%)", Settings.GradeColorFlat);
			AddLegendItem("0.1 - 1%", Settings.GradeColor0to1);
			AddLegendItem("1 - 2%", Settings.GradeColor1to2);
			AddLegendItem("2 - 3%", Settings.GradeColor2to3);
			AddLegendItem("3% +", Settings.GradeColorAbove3);
		}
		else if (Settings.Overlay == TrackOverlayMode.TrackClass)
		{
			for (int i = 0; i < ClassColors.Length; i++)
			{
				AddLegendItem("Class " + i, ClassColors[i]);
			}
			AddLegendItem("Unknown", Color.gray);
		}
		else
		{
			string text = ((Settings.Overlay == TrackOverlayMode.Condition) ? "condition" : "cleared");
			AddLegendItem("0% " + text, MaintenanceColors[0]);
			AddLegendItem("1 - 24%", MaintenanceColors[1]);
			AddLegendItem("25 - 49%", MaintenanceColors[2]);
			AddLegendItem("50 - 74%", MaintenanceColors[3]);
			AddLegendItem("75 - 100%", MaintenanceColors[4]);
			AddLegendItem("Unavailable data", Color.gray);
		}
	}
}
