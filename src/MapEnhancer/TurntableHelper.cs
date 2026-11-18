using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using Track;
using UnityEngine;

namespace MapEnhancer;

public sealed class TurntableHelper : MonoBehaviour
{
	private TurntableController? controller;

	private int? previousStop;

	public Action? OnRotationComplete;

	public TurntableController? Controller => controller;

	public bool IsInitialized
	{
		get
		{
			if (controller != null)
			{
				return controller.turntable != null;
			}
			return false;
		}
	}

	public List<int> ActiveTrackIndexes
	{
		get
		{
			List<int> list = new List<int>();
			if (!EnsureInitialized())
			{
				return list;
			}
			Turntable turntable = controller.turntable;
			for (int i = 0; i < turntable.nodes.Count; i++)
			{
				int index = (i + turntable.nodes.Count / 2) % turntable.nodes.Count;
				if (Graph.Shared.SegmentsConnectedTo(turntable.nodes[i]).Any((TrackSegment s) => !s.Ephemeral && s.Available) || Graph.Shared.SegmentsConnectedTo(turntable.nodes[index]).Any((TrackSegment s) => !s.Ephemeral && s.Available))
				{
					list.Add(i);
				}
			}
			return list;
		}
	}

	public bool EnsureInitialized(bool logFailures = false)
	{
		if (controller == null)
		{
			controller = GetComponent<TurntableController>();
		}
		if (IsInitialized && controller.isActiveAndEnabled)
		{
			return controller.turntable.IsInitialized;
		}
		return false;
	}

	private void LateUpdate()
	{
		if (!EnsureInitialized())
		{
			return;
		}
		int? stopIndex = controller.turntable.StopIndex;
		if (stopIndex != previousStop)
		{
			previousStop = stopIndex;
			if (stopIndex.HasValue)
			{
				OnRotationComplete?.Invoke();
			}
		}
	}

	public bool MoveToIndex(int index)
	{
		if (!EnsureInitialized() || !ActiveTrackIndexes.Contains(index))
		{
			return false;
		}
		controller.TargetAngle = controller.turntable.AngleForIndex(index);
		return true;
	}

	public int GetCurrentIndex()
	{
		if (!EnsureInitialized())
		{
			return -1;
		}
		return controller.turntable.StopIndex ?? (-1);
	}

	public int GetNextTrackIndex(bool clockwise = true)
	{
		if (!EnsureInitialized())
		{
			return -1;
		}
		Turntable table = controller.turntable;
		float angle = table.Angle;
		return (from i in ActiveTrackIndexes
			select new
			{
				Index = i,
				Distance = Mathf.Repeat(clockwise ? (table.AngleForIndex(i) - angle) : (angle - table.AngleForIndex(i)), 360f)
			} into x
			where x.Distance > 0.1f
			orderby x.Distance
			select x.Index).DefaultIfEmpty(-1).First();
	}

	public bool RotateClockwise()
	{
		return MoveToIndex(GetNextTrackIndex());
	}

	public bool RotateCounterClockwise()
	{
		return MoveToIndex(GetNextTrackIndex(clockwise: false));
	}

	public bool Rotate180()
	{
		if (!EnsureInitialized())
		{
			return false;
		}
		controller.TargetAngle = Mathf.Repeat(controller.turntable.Angle + 180f, 360f);
		return true;
	}

	public Vector3 GetTrackNodePosition(int index)
	{
		if (!EnsureInitialized() || index < 0 || index >= controller.turntable.nodes.Count)
		{
			return transform.position;
		}
		return WorldTransformer.GameToWorld(controller.turntable.nodes[index].Position);
	}

	public string GetTrackIndexLabel(int index)
	{
		return (index + 1).ToString();
	}
}
