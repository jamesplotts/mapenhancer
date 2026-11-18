using System.Collections.Generic;
using KeyValue.Runtime;

namespace MapEnhancer;

internal sealed class TurntableRequestState
{
	private const string KeyTurntableId = "turntable_id";

	private const string KeyTrackNodeIndex = "track_node_index";

	private const string KeySequence = "sequence";

	public string TurntableId { get; }

	public int TrackNodeIndex { get; }

	public int Sequence { get; }

	public TurntableRequestState(string turntableId, int trackNodeIndex, int sequence)
	{
		TurntableId = turntableId;
		TrackNodeIndex = trackNodeIndex;
		Sequence = sequence;
	}

	public Value ToPropertyValue()
	{
		return Value.Dictionary(new Dictionary<string, Value>
		{
			["turntable_id"] = Value.String(TurntableId),
			["track_node_index"] = Value.Int(TrackNodeIndex),
			["sequence"] = Value.Int(Sequence)
		});
	}

	public static TurntableRequestState? FromPropertyValue(Value value)
	{
		if (value.IsNull || value.Type != ValueType.Dictionary)
		{
			return null;
		}
		IReadOnlyDictionary<string, Value> dictionaryValue = value.DictionaryValue;
		if (!dictionaryValue.TryGetValue("turntable_id", out var value2) || !dictionaryValue.TryGetValue("track_node_index", out var value3) || !dictionaryValue.TryGetValue("sequence", out var value4))
		{
			return null;
		}
		return new TurntableRequestState(value2.StringValue, value3.IntValue, value4.IntValue);
	}
}
