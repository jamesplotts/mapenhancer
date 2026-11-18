using System.Collections.Generic;
using KeyValue.Runtime;

namespace MapEnhancer;

internal sealed class SwitchResetAuditState
{
	private const string KeyRequestId = "request_id";

	private const string KeyRequesterName = "requester_name";

	private const string KeyAction = "action";

	private const string KeySwitchCount = "switch_count";

	private const string KeyTimestampUtc = "timestamp_utc";

	private const string KeyHostSequence = "host_sequence";

	private const string KeyHostTotal = "host_total";

	public string RequestId { get; }

	public string RequesterName { get; }

	public string Action { get; }

	public int SwitchCount { get; }

	public string TimestampUtc { get; }

	public int HostSequence { get; }

	public int HostTotal { get; }

	public SwitchResetAuditState(string requestId, string requesterName, string action, int switchCount, string timestampUtc)
		: this(requestId, requesterName, action, switchCount, timestampUtc, 0, 0)
	{
	}

	public SwitchResetAuditState(string requestId, string requesterName, string action, int switchCount, string timestampUtc, int hostSequence, int hostTotal)
	{
		RequestId = requestId;
		RequesterName = requesterName;
		Action = action;
		SwitchCount = switchCount;
		TimestampUtc = timestampUtc;
		HostSequence = hostSequence;
		HostTotal = hostTotal;
	}

	public Value ToPropertyValue()
	{
		return Value.Dictionary(new Dictionary<string, Value>
		{
			["request_id"] = Value.String(RequestId),
			["requester_name"] = Value.String(RequesterName),
			["action"] = Value.String(Action),
			["switch_count"] = Value.Int(SwitchCount),
			["timestamp_utc"] = Value.String(TimestampUtc),
			["host_sequence"] = Value.Int(HostSequence),
			["host_total"] = Value.Int(HostTotal)
		});
	}

	public static SwitchResetAuditState? FromPropertyValue(Value value)
	{
		if (value.IsNull || value.Type != ValueType.Dictionary)
		{
			return null;
		}
		IReadOnlyDictionary<string, Value> dictionaryValue = value.DictionaryValue;
		if (!dictionaryValue.TryGetValue("request_id", out var value2) || !dictionaryValue.TryGetValue("requester_name", out var value3) || !dictionaryValue.TryGetValue("action", out var value4) || !dictionaryValue.TryGetValue("switch_count", out var value5) || !dictionaryValue.TryGetValue("timestamp_utc", out var value6))
		{
			return null;
		}
		int hostSequence = (dictionaryValue.TryGetValue("host_sequence", out var value7) ? value7.IntValue : 0);
		int hostTotal = (dictionaryValue.TryGetValue("host_total", out var value8) ? value8.IntValue : 0);
		return new SwitchResetAuditState(value2.StringValue, value3.StringValue, value4.StringValue, value5.IntValue, value6.StringValue, hostSequence, hostTotal);
	}
}
