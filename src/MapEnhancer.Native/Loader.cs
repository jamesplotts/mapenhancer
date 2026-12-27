using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Railroader.Modding;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace MapEnhancer.Native;

public static class Loader
{
	public class MapEnhancerSettings
	{
		public KeyBinding mapToggle = new KeyBinding
		{
			keyCode = KeyCode.Z
		};

		public KeyBinding mapFollow = new KeyBinding
		{
			modifiers = 1,
			keyCode = KeyCode.Z
		};

		public KeyBinding mapRecenter = new KeyBinding
		{
			modifiers = 2,
			keyCode = KeyCode.Z
		};

		public bool DoubleClick;

		public bool RightClickJumpCamera = true;

		public bool CtrlClickCenterMap = true;

		public float FlareScale = 0.6f;

		public float JunctionMarkerScale = 0.6f;

		public float MarkerCutoff = 0.12f;

		public float WindowSizeMin = 800f;

		public float MapZoomMin = 50f;

		public float MapZoomMax = 10000f;

		public float TrackLineThickness = 1.25f;

		public MsaaQuality MSAA = MsaaQuality._4x;

		public static readonly Color TrackColorMainlineOrig = new Color(0f, 155f / 255f, 0f, 1f);

		public static readonly Color TrackColorBranchOrig = new Color(0f, 0.572f, 0.792f, 1f);

		public static readonly Color TrackColorIndustrialOrig = new Color(0.749f, 0.749f, 0f, 1f);

		public static readonly Color TrackColorUnavailableOrig = new Color(1f, 0f, 0f, 1f);

		public static readonly Color[] TrackClassColorMap = new Color[4]
		{
			new Color(0f, 0f, 0f, 0f),
			new Color(0f, 0f, 1f, 0f),
			new Color(0f, 1f, 0f, 0f),
			new Color(1f, 0f, 0f, 0f)
		};

		public Color TrackColorMainline = TrackColorMainlineOrig;

		public Color TrackColorBranch = TrackColorBranchOrig;

		public Color TrackColorIndustrial = TrackColorIndustrialOrig;

		public Color TrackColorUnavailable = TrackColorUnavailableOrig;

		public static readonly Color TrackColorPaxOrig = new Color(0.5f, 0f, 0.5f, 1f);

		public Color TrackColorPax = TrackColorPaxOrig;

		public static readonly Color TrackColorUnreachableOrig = new Color(0.7f, 0.7f, 0.7f, 1f);

		public Color TrackColorUnreachable = TrackColorUnreachableOrig;

		public bool UseVisualOnlyTrackColors = true;

		public bool EnablePassengerStopTracking;

		public bool EnableIndustryAreaColors = true;

		public bool EnableModdedSpawnPoints;

		public bool ShowAdvancedMapWindowSettings = true;

		public bool ShowTurntableMarkers = true;

		public bool EnableTurntableControl = true;

		public Color TurntableMarkerColor = new Color(0.8f, 0.5f, 0.2f, 0.4f);

		public bool ShowRoadCrossingMarkers = true;

		public float CrossingMarkerScale = 0.3f;

		public bool ShowGradeOnHover = true;

		public bool ShowGradeMarkers;

		public float GradeMarkerMinIntensity = 1f;

		public TrackOverlayMode Overlay;

		public static readonly Color GradeColorFlatOrig = new Color(0.267f, 0.467f, 0.8f, 1f);

		public static readonly Color GradeColor0to1Orig = new Color(0.133f, 0.733f, 0.267f, 1f);

		public static readonly Color GradeColor1to2Orig = new Color(0.867f, 0.8f, 0.133f, 1f);

		public static readonly Color GradeColor2to3Orig = new Color(0.933f, 0.533f, 0.067f, 1f);

		public static readonly Color GradeColorAbove3Orig = new Color(0.8f, 0.133f, 0.133f, 1f);

		public Color GradeColorFlat = GradeColorFlatOrig;

		public Color GradeColor0to1 = GradeColor0to1Orig;

		public Color GradeColor1to2 = GradeColor1to2Orig;

		public Color GradeColor2to3 = GradeColor2to3Orig;

		public Color GradeColorAbove3 = GradeColorAbove3Orig;

		public bool ShowTrainHoverDetails = true;

		public bool ShowTrainDriver = true;

		public bool ShowTrainStats = true;

		public bool ShowFuel = true;

		public bool ShowTrainCargoSummary = true;

		public bool ShowDestinations = true;

		public bool ShowIndividualCarTooltip = true;

		public bool EnableDebugLogging;

		[JsonIgnore]
		public bool EnableGradeColorOverlay
		{
			get
			{
				return Overlay == TrackOverlayMode.Grade;
			}
			set
			{
				if (value)
				{
					Overlay = TrackOverlayMode.Grade;
				}
				else if (Overlay == TrackOverlayMode.Grade)
				{
					Overlay = TrackOverlayMode.Routes;
				}
			}
		}

		public void Save()
		{
			SaveSettings();
		}

		public void OnChange()
		{
			Instance?.OnSettingsChanged();
			Save();
		}
	}

	private sealed class ColorSettingsConverter : JsonConverter
	{
		public override bool CanConvert(Type type)
		{
			return type == typeof(Color);
		}

		public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
		{
			Color color = (Color)value;
			writer.WriteStartObject();
			writer.WritePropertyName("r");
			writer.WriteValue(color.r);
			writer.WritePropertyName("g");
			writer.WriteValue(color.g);
			writer.WritePropertyName("b");
			writer.WriteValue(color.b);
			writer.WritePropertyName("a");
			writer.WriteValue(color.a);
			writer.WriteEndObject();
		}

		public override object ReadJson(JsonReader reader, Type type, object? value, JsonSerializer serializer)
		{
			JObject jObject = JObject.Load(reader);
			return new Color(((float?)jObject["r"]).GetValueOrDefault(), ((float?)jObject["g"]).GetValueOrDefault(), ((float?)jObject["b"]).GetValueOrDefault(), ((float?)jObject["a"]) ?? 1f);
		}
	}

	public static MapEnhancerSettings Settings = new MapEnhancerSettings();

	private static GameObject? _root;

	private static bool _settingsUnreadable;

	private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
	{
		Formatting = Formatting.Indented,
		ObjectCreationHandling = ObjectCreationHandling.Replace,
		Converters = { (JsonConverter)new ColorSettingsConverter() }
	};

	public static IModContext Context { get; private set; } = null;

	public static Harmony HarmonyInstance { get; private set; } = null;

	public static MapEnhancer Instance { get; private set; } = null;

	private static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Railroader", "ModSettings", "map-enhancer.json");

	internal static void DrawSettings()
	{
		bool flag = false;
		using (new GUILayout.VerticalScope())
		{
			using (new GUILayout.HorizontalScope())
			{
				bool flag2 = GUILayout.Toggle(Settings.DoubleClick, "Require Double Click");
				if (Settings.DoubleClick != flag2)
				{
					Settings.DoubleClick = flag2;
					flag = true;
				}
			}
			using (new GUILayout.HorizontalScope())
			{
				bool rightClickJump = GUILayout.Toggle(Settings.RightClickJumpCamera, "Right-Click Map to Jump Camera");
				if (Settings.RightClickJumpCamera != rightClickJump)
				{
					Settings.RightClickJumpCamera = rightClickJump;
					flag = true;
				}
			}
			using (new GUILayout.HorizontalScope())
			{
				bool ctrlClickCenter = GUILayout.Toggle(Settings.CtrlClickCenterMap, "Ctrl+Left-Click Map to Center");
				if (Settings.CtrlClickCenterMap != ctrlClickCenter)
				{
					Settings.CtrlClickCenterMap = ctrlClickCenter;
					flag = true;
				}
			}
			using (new GUILayout.HorizontalScope())
			{
				bool flag3 = GUILayout.Toggle(Settings.EnableTurntableControl, "Enable Turntable Control from Map (network-synced)");
				if (Settings.EnableTurntableControl != flag3)
				{
					Settings.EnableTurntableControl = flag3;
					if (flag3 && !Settings.ShowTurntableMarkers)
					{
						Settings.ShowTurntableMarkers = true;
					}
					flag = true;
				}
			}
			if (Settings.EnableTurntableControl)
			{
				GUILayout.Label("  ℹ\ufe0f Turntable rotations are synchronized to all players in multiplayer.", GUILayout.ExpandWidth(expand: true));
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Space(20f);
					bool flag4 = GUILayout.Toggle(Settings.ShowTurntableMarkers, "Show Turntable Markers (Click = next track clockwise, Alt+Click = counterclockwise, Shift+Click = 180°)");
					if (Settings.ShowTurntableMarkers != flag4)
					{
						Settings.ShowTurntableMarkers = flag4;
						flag = true;
					}
				}
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Space(20f);
					bool flag5 = GUILayout.Toggle(Settings.ShowRoadCrossingMarkers, "Show Road Crossing Markers");
					if (Settings.ShowRoadCrossingMarkers != flag5)
					{
						Settings.ShowRoadCrossingMarkers = flag5;
						flag = true;
					}
				}
				if (Settings.ShowRoadCrossingMarkers)
				{
					using (new GUILayout.HorizontalScope())
					{
						GUILayout.Space(20f);
						float num = (float)Math.Round(GUILayout.HorizontalSlider(Settings.CrossingMarkerScale, 0.1f, 1f, GUILayout.Width(SettingsUi.Scale(160f))), 2, MidpointRounding.AwayFromZero);
						GUILayout.Label($"Crossing Marker Scale: {num}", GUILayout.ExpandWidth(expand: true));
						if (Math.Abs(Settings.CrossingMarkerScale - num) > 0.0001f)
						{
							Settings.CrossingMarkerScale = num;
							flag = true;
						}
					}
				}
			}
			else
			{
				GUILayout.Label("  ℹ\ufe0f Turntable control from map is disabled. Use in-game turntable UI instead.", GUILayout.ExpandWidth(expand: true));
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			GUILayout.Label("Toggle Map Size Keybind");
			SettingsUi.DrawKeybindingSmart(Settings.mapToggle, "Toggle Map Size", null, GUILayout.Width(SettingsUi.Scale(200f)));
			GUILayout.Label("Re-center Map on Player Keybind");
			SettingsUi.DrawKeybindingSmart(Settings.mapRecenter, "Re-center map to currently selected camera", null, GUILayout.Width(SettingsUi.Scale(200f)));
			GUILayout.Label("Follow Mode Keybind");
			SettingsUi.DrawKeybindingSmart(Settings.mapFollow, "Follow Mode will keep map focuesed on last selected loco", null, GUILayout.Width(SettingsUi.Scale(200f)));
			GUILayout.Label("Docked Map Window Size");
			using (new GUILayout.HorizontalScope())
			{
				float num2 = (float)Math.Round(GUILayout.HorizontalSlider(Settings.WindowSizeMin, 200f, 800f, GUILayout.Width(SettingsUi.Scale(200f))) / 200f, 0, MidpointRounding.AwayFromZero) * 200f;
				GUILayout.Label(num2.ToString(), GUILayout.ExpandWidth(expand: true));
				if (Settings.WindowSizeMin != num2)
				{
					Settings.WindowSizeMin = num2;
					flag = true;
				}
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			GUILayout.Label("Map Zoom Min (lower = more zoom)");
			using (new GUILayout.HorizontalScope())
			{
				float num3 = (float)Math.Round(GUILayout.HorizontalSlider(Settings.MapZoomMin, 50f, 100f, GUILayout.Width(SettingsUi.Scale(200f))), 0, MidpointRounding.AwayFromZero);
				GUILayout.Label(num3.ToString(), GUILayout.ExpandWidth(expand: true));
				if (Settings.MapZoomMin != num3)
				{
					Settings.MapZoomMin = num3;
					flag = true;
				}
			}
			GUILayout.Label("Map Zoom Max (higher = more zoom)");
			using (new GUILayout.HorizontalScope())
			{
				float num4 = (float)Math.Round(GUILayout.HorizontalSlider(Settings.MapZoomMax, 5000f, 15000f, GUILayout.Width(SettingsUi.Scale(200f))), 0, MidpointRounding.AwayFromZero);
				GUILayout.Label(num4.ToString(), GUILayout.ExpandWidth(expand: true));
				if (Settings.MapZoomMax != num4)
				{
					Settings.MapZoomMax = num4;
					flag = true;
				}
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			GUILayout.Label("Fusee Marker Scale");
			using (new GUILayout.HorizontalScope())
			{
				float num5 = (float)Math.Round(GUILayout.HorizontalSlider(Settings.FlareScale, 0.1f, 1f, GUILayout.Width(SettingsUi.Scale(200f))), 1, MidpointRounding.AwayFromZero);
				GUILayout.Label(num5.ToString(), GUILayout.ExpandWidth(expand: true));
				if (Settings.FlareScale != num5)
				{
					Settings.FlareScale = num5;
					flag = true;
				}
			}
			GUILayout.Label("Junction Marker Scale");
			using (new GUILayout.HorizontalScope())
			{
				float num6 = (float)Math.Round(GUILayout.HorizontalSlider(Settings.JunctionMarkerScale, 0.5f, 1f, GUILayout.Width(SettingsUi.Scale(200f))), 2, MidpointRounding.AwayFromZero);
				GUILayout.Label(num6.ToString(), GUILayout.ExpandWidth(expand: true));
				if (Settings.JunctionMarkerScale != num6)
				{
					Settings.JunctionMarkerScale = num6;
					flag = true;
				}
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			GUILayout.Label("Junction Non-Mainline Marker Cutoff");
			using (new GUILayout.HorizontalScope())
			{
				float num7 = (float)Math.Round(GUILayout.HorizontalSlider(Settings.MarkerCutoff, 0.01f, 1f, GUILayout.Width(SettingsUi.Scale(200f))), 2, MidpointRounding.AwayFromZero);
				GUILayout.Label(num7.ToString(), GUILayout.ExpandWidth(expand: true));
				if (Settings.MarkerCutoff != num7)
				{
					Settings.MarkerCutoff = num7;
					flag = true;
				}
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			GUILayout.Label("Track Line Thickness");
			using (new GUILayout.HorizontalScope())
			{
				float num8 = (float)Math.Round(GUILayout.HorizontalSlider(Settings.TrackLineThickness, 0.5f, 2f, GUILayout.Width(SettingsUi.Scale(200f))) * 4f, 0, MidpointRounding.AwayFromZero) / 4f;
				GUILayout.Label(num8.ToString(), GUILayout.ExpandWidth(expand: true));
				if (Settings.TrackLineThickness != num8)
				{
					Settings.TrackLineThickness = num8;
					flag = true;
				}
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			GUILayout.Label("Map Window Antialiasing");
			using (new GUILayout.HorizontalScope())
			{
				int[] array = (int[])Enum.GetValues(Settings.MSAA.GetType());
				int selected = Array.IndexOf(array, Settings.MSAA);
				if (SettingsUi.PopupToggleGroup(ref selected, Enum.GetNames(Settings.MSAA.GetType()), null, GUILayout.Width(SettingsUi.Scale(100f))) && array[selected] != (int)Settings.MSAA)
				{
					Settings.MSAA = (MsaaQuality)array[selected];
					flag = true;
				}
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			GUILayout.Label("Mainline Track Color (⚠\ufe0f Alpha not supported for tracks)");
			if (DrawColor(ref Settings.TrackColorMainline))
			{
				flag = true;
			}
			GUILayout.Label("Branch/Yard Track Color (⚠\ufe0f Alpha not supported for tracks)");
			if (DrawColor(ref Settings.TrackColorBranch))
			{
				flag = true;
			}
			GUILayout.Label("Industry Track Color (⚠\ufe0f Alpha not supported for tracks)");
			if (DrawColor(ref Settings.TrackColorIndustrial))
			{
				flag = true;
			}
			GUILayout.Label("Unavailable Track Color (⚠\ufe0f Alpha not supported for tracks)");
			if (DrawColor(ref Settings.TrackColorUnavailable))
			{
				flag = true;
			}
			GUILayout.Space(SettingsUi.Scale(10f));
			GUILayout.Label("--- Optional Features ---", GUILayout.ExpandWidth(expand: true));
			GUILayout.Space(SettingsUi.Scale(5f));
			GUILayout.Label("ℹ\ufe0f Visual-Only Track Coloring: ENABLED (track classes remain unchanged)", GUILayout.ExpandWidth(expand: true));
			GUILayout.Space(SettingsUi.Scale(5f));
			using (new GUILayout.HorizontalScope())
			{
				bool flag6 = GUILayout.Toggle(Settings.EnablePassengerStopTracking, "Enable Passenger Stop Tracking");
				if (Settings.EnablePassengerStopTracking != flag6)
				{
					Settings.EnablePassengerStopTracking = flag6;
					flag = true;
				}
			}
			if (Settings.EnablePassengerStopTracking)
			{
				GUILayout.Label("  ℹ\ufe0f Passenger stops will be highlighted in custom color.", GUILayout.ExpandWidth(expand: true));
				GUILayout.Label("Passenger Stop Track Color");
				if (DrawColor(ref Settings.TrackColorPax))
				{
					flag = true;
				}
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			using (new GUILayout.HorizontalScope())
			{
				bool flag7 = GUILayout.Toggle(Settings.EnableIndustryAreaColors, "Enable Industry Area Colors for Industrial Tracks");
				if (Settings.EnableIndustryAreaColors != flag7)
				{
					Settings.EnableIndustryAreaColors = flag7;
					flag = true;
				}
			}
			if (Settings.EnableIndustryAreaColors)
			{
				GUILayout.Label("  ℹ\ufe0f Industrial tracks will be colored by their area's color.", GUILayout.ExpandWidth(expand: true));
				GUILayout.Label("Unreachable Track Color (⚠\ufe0f Alpha not supported for tracks)");
				if (DrawColor(ref Settings.TrackColorUnreachable))
				{
					flag = true;
				}
			}
			else
			{
				GUILayout.Label("  ℹ\ufe0f Industrial tracks will use the default industrial color.", GUILayout.ExpandWidth(expand: true));
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			using (new GUILayout.HorizontalScope())
			{
				bool flag8 = GUILayout.Toggle(Settings.EnableModdedSpawnPoints, "Enable Additional Locations from Mods");
				if (Settings.EnableModdedSpawnPoints != flag8)
				{
					Settings.EnableModdedSpawnPoints = flag8;
					flag = true;
				}
			}
			if (Settings.EnableModdedSpawnPoints)
			{
				GUILayout.Label("  ℹ\ufe0f Additional locations will appear under '---- Other ----' separator.", GUILayout.ExpandWidth(expand: true));
			}
			else
			{
				GUILayout.Label("  ℹ\ufe0f Only vanilla locations will be shown in the teleport dropdown.", GUILayout.ExpandWidth(expand: true));
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			using (new GUILayout.HorizontalScope())
			{
				bool flag9 = GUILayout.Toggle(Settings.ShowAdvancedMapWindowSettings, "Show Advanced Controls in In-Game Map Window");
				if (Settings.ShowAdvancedMapWindowSettings != flag9)
				{
					Settings.ShowAdvancedMapWindowSettings = flag9;
					flag = true;
				}
			}
			if (Settings.ShowAdvancedMapWindowSettings)
			{
				GUILayout.Label("  ℹ\ufe0f Shows Switch Reset, Hover Grade, and Grade Markers controls on the in-game map.", GUILayout.ExpandWidth(expand: true));
			}
			else
			{
				GUILayout.Label("  ℹ\ufe0f Hides optional map controls to keep the in-game map panel minimal.", GUILayout.ExpandWidth(expand: true));
			}
			GUILayout.Space(SettingsUi.Scale(10f));
			GUILayout.Label("--- Debug Logging ---", GUILayout.ExpandWidth(expand: true));
			using (new GUILayout.HorizontalScope())
			{
				bool flag10 = GUILayout.Toggle(Settings.EnableDebugLogging, "Enable Debug Logging");
				if (Settings.EnableDebugLogging != flag10)
				{
					Settings.EnableDebugLogging = flag10;
					flag = true;
				}
			}
			GUILayout.Label("  ℹ\ufe0f Keeps verbose diagnostics out of Player.log unless you are actively debugging.", GUILayout.ExpandWidth(expand: true));
			GUILayout.Space(SettingsUi.Scale(10f));
			GUILayout.Label("--- Grade Indicators ---", GUILayout.ExpandWidth(expand: true));
			GUILayout.Space(SettingsUi.Scale(5f));
			using (new GUILayout.HorizontalScope())
			{
				bool flag11 = GUILayout.Toggle(Settings.ShowGradeOnHover, "Show Grade on Hover");
				if (Settings.ShowGradeOnHover != flag11)
				{
					Settings.ShowGradeOnHover = flag11;
					flag = true;
				}
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			using (new GUILayout.HorizontalScope())
			{
				bool flag12 = GUILayout.Toggle(Settings.ShowGradeMarkers, "Show Grade Markers");
				if (Settings.ShowGradeMarkers != flag12)
				{
					Settings.ShowGradeMarkers = flag12;
					flag = true;
				}
			}
			if (Settings.ShowGradeMarkers)
			{
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Space(20f);
					float num9 = (float)Math.Round(GUILayout.HorizontalSlider(Settings.GradeMarkerMinIntensity, 0.1f, 3f, GUILayout.Width(SettingsUi.Scale(160f))), 2, MidpointRounding.AwayFromZero);
					GUILayout.Label($"Min Grade Marker Intensity: {num9}%", GUILayout.ExpandWidth(expand: true));
					if (Math.Abs(Settings.GradeMarkerMinIntensity - num9) > 0.0001f)
					{
						Settings.GradeMarkerMinIntensity = num9;
						flag = true;
					}
				}
			}
			GUILayout.Space(SettingsUi.Scale(5f));
			using (new GUILayout.HorizontalScope())
			{
				TrackOverlayMode trackOverlayMode = (TrackOverlayMode)GUILayout.SelectionGrid((int)Settings.Overlay, new string[5] { "Off", "Grade", "Track Class", "Track Condition", "Track Cleanliness" }, 2);
				if (trackOverlayMode != Settings.Overlay)
				{
					Settings.Overlay = trackOverlayMode;
					flag = true;
				}
			}
			if (Settings.EnableGradeColorOverlay)
			{
				GUILayout.Label("Flat (< 0.1%) Grade Color");
				if (DrawColor(ref Settings.GradeColorFlat))
				{
					flag = true;
				}
				GUILayout.Label("0–1% Grade Color");
				if (DrawColor(ref Settings.GradeColor0to1))
				{
					flag = true;
				}
				GUILayout.Label("1–2% Grade Color");
				if (DrawColor(ref Settings.GradeColor1to2))
				{
					flag = true;
				}
				GUILayout.Label("2–3% Grade Color");
				if (DrawColor(ref Settings.GradeColor2to3))
				{
					flag = true;
				}
				GUILayout.Label("> 3% Grade Color");
				if (DrawColor(ref Settings.GradeColorAbove3))
				{
					flag = true;
				}
			}
			GUILayout.Space(SettingsUi.Scale(10f));
			GUILayout.Label("--- Train Hover Info ---", GUILayout.ExpandWidth(expand: true));
			GUILayout.Space(SettingsUi.Scale(5f));
			using (new GUILayout.HorizontalScope())
			{
				bool flag13 = GUILayout.Toggle(Settings.ShowTrainHoverDetails, "Show Train Hover Details");
				if (Settings.ShowTrainHoverDetails != flag13)
				{
					Settings.ShowTrainHoverDetails = flag13;
					flag = true;
				}
			}
			if (Settings.ShowTrainHoverDetails)
			{
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Space(20f);
					bool flag14 = GUILayout.Toggle(Settings.ShowTrainDriver, "Show Driver Name");
					if (Settings.ShowTrainDriver != flag14)
					{
						Settings.ShowTrainDriver = flag14;
						flag = true;
					}
				}
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Space(20f);
					bool flag15 = GUILayout.Toggle(Settings.ShowTrainStats, "Show Train Stats (speed, weight, cars, length)");
					if (Settings.ShowTrainStats != flag15)
					{
						Settings.ShowTrainStats = flag15;
						flag = true;
					}
				}
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Space(20f);
					bool flag16 = GUILayout.Toggle(Settings.ShowFuel, "Show Locomotive Fuel Levels");
					if (Settings.ShowFuel != flag16)
					{
						Settings.ShowFuel = flag16;
						flag = true;
					}
				}
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Space(20f);
					bool flag17 = GUILayout.Toggle(Settings.ShowTrainCargoSummary, "Show Cargo Summary (freight trains)");
					if (Settings.ShowTrainCargoSummary != flag17)
					{
						Settings.ShowTrainCargoSummary = flag17;
						flag = true;
					}
				}
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Space(20f);
					bool flag18 = GUILayout.Toggle(Settings.ShowDestinations, "Show Destination Summary (freight trains)");
					if (Settings.ShowDestinations != flag18)
					{
						Settings.ShowDestinations = flag18;
						flag = true;
					}
				}
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Space(20f);
					bool flag19 = GUILayout.Toggle(Settings.ShowIndividualCarTooltip, "Show Individual Freight Car Tooltip on Hover");
					if (Settings.ShowIndividualCarTooltip != flag19)
					{
						Settings.ShowIndividualCarTooltip = flag19;
						flag = true;
					}
				}
			}
			GUILayout.Space(SettingsUi.Scale(15f));
			GUILayout.Label("--- Reset Settings ---", GUILayout.ExpandWidth(expand: true));
			GUILayout.Space(SettingsUi.Scale(5f));
			if (GUILayout.Button("Reset All Settings to Default", GUILayout.Width(SettingsUi.Scale(300f))))
			{
				ResetSettingsToDefault();
				flag = true;
			}
			GUILayout.Label("  ⚠\ufe0f This will reset ALL settings including colors, scales, keybinds, and feature toggles.", GUILayout.ExpandWidth(expand: true));
		}
		if (flag)
		{
			Settings.OnChange();
		}
		static bool DrawColor(ref Color color)
		{
			bool result = false;
			using (new GUILayout.HorizontalScope())
			{
				using (new GUILayout.HorizontalScope("box"))
				{
					float num10;
					using (new GUILayout.VerticalScope())
					{
						GUILayout.Label($"R: {color.r * 255f}");
						using (new GUILayout.HorizontalScope(GUILayout.Width(SettingsUi.Scale(133f))))
						{
							num10 = (float)(int)GUILayout.HorizontalSlider(color.r * 255f, 0f, 255f, GUILayout.Width(SettingsUi.Scale(128f))) / 255f;
						}
					}
					float num11;
					using (new GUILayout.VerticalScope())
					{
						GUILayout.Label($"G: {color.g * 255f}");
						using (new GUILayout.HorizontalScope(GUILayout.Width(SettingsUi.Scale(133f))))
						{
							num11 = (float)(int)GUILayout.HorizontalSlider(color.g * 255f, 0f, 255f, GUILayout.Width(SettingsUi.Scale(128f))) / 255f;
						}
					}
					float num12;
					using (new GUILayout.VerticalScope())
					{
						GUILayout.Label($"B: {color.b * 255f}");
						using (new GUILayout.HorizontalScope(GUILayout.Width(SettingsUi.Scale(133f))))
						{
							num12 = (float)(int)GUILayout.HorizontalSlider(color.b * 255f, 0f, 255f, GUILayout.Width(SettingsUi.Scale(128f))) / 255f;
						}
					}
					float num13;
					using (new GUILayout.VerticalScope())
					{
						GUILayout.Label($"A: {color.a}");
						using (new GUILayout.HorizontalScope(GUILayout.Width(SettingsUi.Scale(133f))))
						{
							num13 = (float)Math.Round(GUILayout.HorizontalSlider(color.a, 0f, 1f, GUILayout.Width(SettingsUi.Scale(128f))), 2, MidpointRounding.AwayFromZero);
						}
					}
					if (color.r != num10 || color.g != num11 || color.b != num12 || color.a != num13)
					{
						color = new Color(num10, num11, num12, num13);
						result = true;
					}
				}
				GUILayout.FlexibleSpace();
				return result;
			}
		}
		static void ResetSettingsToDefault()
		{
			Settings.mapToggle = new KeyBinding
			{
				keyCode = KeyCode.Z
			};
			Settings.mapFollow = new KeyBinding
			{
				modifiers = 1,
				keyCode = KeyCode.Z
			};
			Settings.mapRecenter = new KeyBinding
			{
				modifiers = 2,
				keyCode = KeyCode.Z
			};
			Settings.DoubleClick = false;
			Settings.RightClickJumpCamera = true;
			Settings.CtrlClickCenterMap = true;
			Settings.ShowTurntableMarkers = true;
			Settings.EnableTurntableControl = true;
			Settings.ShowRoadCrossingMarkers = true;
			Settings.CrossingMarkerScale = 0.3f;
			Settings.FlareScale = 0.6f;
			Settings.JunctionMarkerScale = 0.6f;
			Settings.MarkerCutoff = 0.12f;
			Settings.WindowSizeMin = 800f;
			Settings.MapZoomMin = 50f;
			Settings.MapZoomMax = 10000f;
			Settings.TrackLineThickness = 1.25f;
			Settings.MSAA = MsaaQuality._4x;
			Settings.TrackColorMainline = MapEnhancerSettings.TrackColorMainlineOrig;
			Settings.TrackColorBranch = MapEnhancerSettings.TrackColorBranchOrig;
			Settings.TrackColorIndustrial = MapEnhancerSettings.TrackColorIndustrialOrig;
			Settings.TrackColorUnavailable = MapEnhancerSettings.TrackColorUnavailableOrig;
			Settings.TrackColorPax = MapEnhancerSettings.TrackColorPaxOrig;
			Settings.TrackColorUnreachable = MapEnhancerSettings.TrackColorUnreachableOrig;
			Settings.UseVisualOnlyTrackColors = true;
			Settings.EnablePassengerStopTracking = false;
			Settings.EnableIndustryAreaColors = true;
			Settings.EnableModdedSpawnPoints = false;
			Settings.ShowAdvancedMapWindowSettings = true;
			Settings.TurntableMarkerColor = new Color(0.8f, 0.5f, 0.2f, 0.4f);
			Settings.ShowGradeOnHover = true;
			Settings.ShowGradeMarkers = false;
			Settings.GradeMarkerMinIntensity = 1f;
			Settings.Overlay = TrackOverlayMode.Routes;
			Settings.GradeColorFlat = MapEnhancerSettings.GradeColorFlatOrig;
			Settings.GradeColor0to1 = MapEnhancerSettings.GradeColor0to1Orig;
			Settings.GradeColor1to2 = MapEnhancerSettings.GradeColor1to2Orig;
			Settings.GradeColor2to3 = MapEnhancerSettings.GradeColor2to3Orig;
			Settings.GradeColorAbove3 = MapEnhancerSettings.GradeColorAbove3Orig;
			Settings.ShowTrainHoverDetails = true;
			Settings.ShowTrainDriver = true;
			Settings.ShowTrainStats = true;
			Settings.ShowFuel = true;
			Settings.ShowTrainCargoSummary = true;
			Settings.ShowDestinations = true;
			Settings.ShowIndividualCarTooltip = true;
			Settings.EnableDebugLogging = false;
			Log("All settings have been reset to their default values.");
		}
	}

	public static void Log(string str)
	{
		Context?.Log.Info(str);
	}

	public static void LogDebug(string str)
	{
		MapEnhancerSettings settings = Settings;
		if (settings != null && settings.EnableDebugLogging)
		{
			Context?.Log.Info(str);
		}
	}

	public static void LoadNative(IModContext context)
	{
		if (_root != null)
		{
			throw new InvalidOperationException("Map Enhancer is already loaded.");
		}
		Context = context;
		SettingsUi.Reset();
		Settings = new MapEnhancerSettings();
		_settingsUnreadable = false;
		if (File.Exists(SettingsPath))
		{
			try
			{
				Settings = JsonConvert.DeserializeObject<MapEnhancerSettings>(File.ReadAllText(SettingsPath), JsonSettings) ?? new MapEnhancerSettings();
			}
			catch (Exception ex)
			{
				_settingsUnreadable = true;
				context.Log.Info("Could not read Map Enhancer settings; the original file will be preserved. " + ex.Message);
			}
		}
		Settings.UseVisualOnlyTrackColors = true;
		if (!Enum.IsDefined(typeof(TrackOverlayMode), Settings.Overlay))
		{
			Settings.Overlay = TrackOverlayMode.Routes;
		}
		if (float.IsNaN(Settings.MapZoomMin) || float.IsInfinity(Settings.MapZoomMin))
		{
			Settings.MapZoomMin = 50f;
		}
		if (float.IsNaN(Settings.MapZoomMax) || float.IsInfinity(Settings.MapZoomMax))
		{
			Settings.MapZoomMax = 10000f;
		}
		Settings.MapZoomMin = Mathf.Clamp(Settings.MapZoomMin, 10f, 1000f);
		Settings.MapZoomMax = Mathf.Clamp(Settings.MapZoomMax, Settings.MapZoomMin + 1f, 20000f);
		MapEnhancerSettings settings = Settings;
		if (settings.mapToggle == null)
		{
			settings.mapToggle = new KeyBinding
			{
				keyCode = KeyCode.Z
			};
		}
		settings = Settings;
		if (settings.mapFollow == null)
		{
			settings.mapFollow = new KeyBinding
			{
				keyCode = KeyCode.Z,
				modifiers = 1
			};
		}
		settings = Settings;
		if (settings.mapRecenter == null)
		{
			settings.mapRecenter = new KeyBinding
			{
				keyCode = KeyCode.Z,
				modifiers = 2
			};
		}
		HarmonyInstance = new Harmony(context.ModIdentifier);
		try
		{
			HarmonyInstance.PatchAll(Assembly.GetExecutingAssembly());
			_root = new GameObject("Map Enhancer");
			UnityEngine.Object.DontDestroyOnLoad(_root);
			Instance = _root.AddComponent<MapEnhancer>();
			Instance.Settings = Settings;
			_root.AddComponent<SettingsWindow>();
			MapToolbarIntegration.Acquire();
			context.Log.Info("Map Enhancer loaded. Press Ctrl+F8 for settings.");
		}
		catch
		{
			CleanupNative();
			throw;
		}
	}

	public static void UnloadNative()
	{
		try
		{
			if (_root != null)
			{
				SaveSettings();
			}
		}
		finally
		{
			CleanupNative();
		}
	}

	private static void CleanupNative()
	{
		NativeCleanup.Run(MapToolbarIntegration.Release, ReportCleanupFailure);
		NativeCleanup.Run(() =>
		{
			HarmonyInstance?.UnpatchAll(HarmonyInstance.Id);
		}, ReportCleanupFailure);
		NativeCleanup.Run(() =>
		{
			if (_root != null)
			{
				UnityEngine.Object.DestroyImmediate(_root);
			}
		}, ReportCleanupFailure);
		_root = null;
		Instance = null;
		SettingsUi.Reset();
		Context = null;
		HarmonyInstance = null;
	}

	private static void ReportCleanupFailure(Exception error)
	{
		Context?.Log.Info("Could not complete Map Enhancer cleanup: " + error.Message);
	}

	public static void SaveSettings()
	{
		if (_settingsUnreadable || Context == null)
		{
			return;
		}
		string settingsPath = SettingsPath;
		string text = settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
			File.WriteAllText(text, JsonConvert.SerializeObject(Settings, JsonSettings));
			if (File.Exists(settingsPath))
			{
				File.Replace(text, settingsPath, null);
			}
			else
			{
				File.Move(text, settingsPath);
			}
		}
		catch (Exception ex)
		{
			Context.Log.Info("Could not save Map Enhancer settings: " + ex.Message);
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch (IOException)
			{
			}
		}
	}
}
