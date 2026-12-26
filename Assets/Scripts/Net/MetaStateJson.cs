using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// The meta state's wire format (plan E5): `GET /api/meta/state` returns
	/// `{ playerId, xp, picksGranted, legacyMigrated, concludedRuns, meta: {key: tier},
	/// unlocks: [cardTypeId], fixedUnlocks: [catalogId] }`, and `POST /api/meta/commit` takes the
	/// same numbers plus `openId` / `gameVersion` / `source`. JsonUtility cannot map the `meta`
	/// OBJECT into a Dictionary, and the commit must WRITE that object, so both directions live
	/// here as a tiny hand-rolled reader/writer. Pure: no Unity objects, fully unit-testable
	/// against the server's exact payload shape.
	/// </summary>
	public static class MetaStateJson
	{
		public sealed class State
		{
			public double xp;
			public int picksGranted;
			public bool legacyMigrated;
			/// <summary>Server's high-water concluded-run count (G); absent on old servers -> 0.</summary>
			public int concludedRuns;
			public readonly Dictionary<string, int> meta = new Dictionary<string, int>();
			/// <summary>Card typeIDs (the pull pool) - the compendium set.</summary>
			public readonly List<string> unlocks = new List<string>();
			/// <summary>Fixed unlock catalog ids - a SEPARATE axis from `unlocks` (plan §4.5.4).</summary>
			public readonly List<string> fixedUnlocks = new List<string>();
		}

		public static State ParseState(string json)
		{
			var state = new State();
			if (string.IsNullOrEmpty(json)) return state;
			string raw = Member(json, "xp");
			if (raw != null) double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out state.xp);
			raw = Member(json, "picksGranted");
			if (raw != null) int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out state.picksGranted);
			raw = Member(json, "legacyMigrated");
			state.legacyMigrated = raw == "true";
			raw = Member(json, "concludedRuns");
			if (raw != null) int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out state.concludedRuns);
			raw = Member(json, "meta");
			if (raw != null) ParseIntMap(raw, state.meta);
			raw = Member(json, "unlocks");
			if (raw != null) ParseStringArray(raw, state.unlocks);
			raw = Member(json, "fixedUnlocks");
			if (raw != null) ParseStringArray(raw, state.fixedUnlocks);
			return state;
		}

		/// <summary>
		/// Full cumulative commit body - the server merges monotonically (xp / picks / tiers /
		/// concludedRuns MAX, unlocks and fixedUnlocks INSERT OR IGNORE), so a snapshot is the safe
		/// payload for an at-least-once outbox.
		/// </summary>
		public static string BuildCommitPayload(string playerId, string openId, double xp, int picksGranted,
			int concludedRuns, IEnumerable<string> unlocks, IEnumerable<string> fixedUnlocks,
			IDictionary<string, int> meta, string gameVersion, string source)
		{
			var sb = new StringBuilder(256);
			sb.Append('{');
			AppendField(sb, "playerId", playerId);
			sb.Append(',');
			AppendField(sb, "openId", openId);
			sb.Append(",\"xp\":").Append(FormatNumber(xp));
			sb.Append(",\"picksGranted\":").Append(picksGranted);
			sb.Append(",\"concludedRuns\":").Append(System.Math.Max(0, concludedRuns));
			sb.Append(",\"unlocks\":[");
			bool first = true;
			if (unlocks != null)
			{
				foreach (string id in unlocks)
				{
					if (string.IsNullOrEmpty(id)) continue;
					if (!first) sb.Append(',');
					first = false;
					AppendString(sb, id);
				}
			}
			sb.Append("],\"fixedUnlocks\":[");
			bool fixedFirst = true;
			if (fixedUnlocks != null)
			{
				foreach (string id in fixedUnlocks)
				{
					if (string.IsNullOrEmpty(id)) continue;
					if (!fixedFirst) sb.Append(',');
					fixedFirst = false;
					AppendString(sb, id);
				}
			}
			sb.Append("],\"meta\":{");
			first = true;
			if (meta != null)
			{
				foreach (var pair in meta)
				{
					if (string.IsNullOrEmpty(pair.Key)) continue;
					if (!first) sb.Append(',');
					first = false;
					AppendString(sb, pair.Key);
					sb.Append(':').Append(pair.Value);
				}
			}
			sb.Append("},");
			AppendField(sb, "gameVersion", gameVersion);
			sb.Append(',');
			AppendField(sb, "source", source);
			sb.Append('}');
			return sb.ToString();
		}

		private static string FormatNumber(double value)
		{
			return System.Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);
		}

		private static void AppendField(StringBuilder sb, string key, string value)
		{
			AppendString(sb, key);
			sb.Append(':');
			AppendString(sb, value ?? string.Empty);
		}

		private static void AppendString(StringBuilder sb, string value)
		{
			sb.Append('"');
			for (int i = 0; i < value.Length; i++)
			{
				char c = value[i];
				if (c == '"' || c == '\\') sb.Append('\\').Append(c);
				else if (c == '\n') sb.Append("\\n");
				else if (c == '\r') sb.Append("\\r");
				else if (c == '\t') sb.Append("\\t");
				else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
				else sb.Append(c);
			}
			sb.Append('"');
		}

		// ------------------------------------------------------------------ reading

		/// <summary>Raw JSON text of a TOP-LEVEL member's value, or null when absent.</summary>
		public static string Member(string json, string key)
		{
			if (string.IsNullOrEmpty(json)) return null;
			int i = SkipWhitespace(json, 0);
			if (i >= json.Length || json[i] != '{') return null;
			i = SkipWhitespace(json, i + 1);
			while (i < json.Length && json[i] != '}')
			{
				if (json[i] != '"') return null;
				string name = ReadString(json, ref i);
				i = SkipWhitespace(json, i);
				if (i >= json.Length || json[i] != ':') return null;
				i = SkipWhitespace(json, i + 1);
				int end = SkipValue(json, i);
				if (end < 0) return null;
				if (name == key) return json.Substring(i, end - i);
				i = SkipWhitespace(json, end);
				if (i < json.Length && json[i] == ',') i = SkipWhitespace(json, i + 1);
			}
			return null;
		}

		public static bool ParseIntMap(string raw, Dictionary<string, int> target)
		{
			if (target == null || string.IsNullOrEmpty(raw)) return false;
			int i = SkipWhitespace(raw, 0);
			if (i >= raw.Length || raw[i] != '{') return false;
			i = SkipWhitespace(raw, i + 1);
			while (i < raw.Length && raw[i] != '}')
			{
				if (raw[i] != '"') return false;
				string key = ReadString(raw, ref i);
				i = SkipWhitespace(raw, i);
				if (i >= raw.Length || raw[i] != ':') return false;
				i = SkipWhitespace(raw, i + 1);
				int end = SkipValue(raw, i);
				if (end < 0) return false;
				int tier;
				if (int.TryParse(raw.Substring(i, end - i).Trim(), NumberStyles.Integer,
					CultureInfo.InvariantCulture, out tier))
					target[key] = tier;
				i = SkipWhitespace(raw, end);
				if (i < raw.Length && raw[i] == ',') i = SkipWhitespace(raw, i + 1);
			}
			return true;
		}

		public static bool ParseStringArray(string raw, List<string> target)
		{
			if (target == null || string.IsNullOrEmpty(raw)) return false;
			int i = SkipWhitespace(raw, 0);
			if (i >= raw.Length || raw[i] != '[') return false;
			i = SkipWhitespace(raw, i + 1);
			while (i < raw.Length && raw[i] != ']')
			{
				if (raw[i] != '"') return false;
				target.Add(ReadString(raw, ref i));
				i = SkipWhitespace(raw, i);
				if (i < raw.Length && raw[i] == ',') i = SkipWhitespace(raw, i + 1);
			}
			return true;
		}

		private static int SkipWhitespace(string s, int i)
		{
			while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
			return i;
		}

		/// <summary>Index just past the value starting at i (-1 on malformed input).</summary>
		private static int SkipValue(string s, int i)
		{
			if (i >= s.Length) return -1;
			if (s[i] == '"')
			{
				ReadString(s, ref i);
				return i;
			}
			if (s[i] == '{' || s[i] == '[')
			{
				char open = s[i];
				char close = open == '{' ? '}' : ']';
				int depth = 0;
				while (i < s.Length)
				{
					char c = s[i];
					if (c == '"')
					{
						ReadString(s, ref i);
						continue;
					}
					if (c == open) depth++;
					else if (c == close)
					{
						depth--;
						if (depth == 0) return i + 1;
					}
					i++;
				}
				return -1;
			}
			while (i < s.Length && s[i] != ',' && s[i] != '}' && s[i] != ']') i++;
			return i;
		}

		private static string ReadString(string s, ref int i)
		{
			var sb = new StringBuilder();
			i++; // opening quote
			while (i < s.Length)
			{
				char c = s[i++];
				if (c == '"') break;
				if (c != '\\')
				{
					sb.Append(c);
					continue;
				}
				if (i >= s.Length) break;
				char esc = s[i++];
				switch (esc)
				{
					case 'n': sb.Append('\n'); break;
					case 'r': sb.Append('\r'); break;
					case 't': sb.Append('\t'); break;
					case 'u':
						if (i + 4 <= s.Length)
						{
							int code;
							if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber,
								CultureInfo.InvariantCulture, out code))
								sb.Append((char)code);
							i += 4;
						}
						break;
					default: sb.Append(esc); break;
				}
			}
			return sb.ToString();
		}
	}
}
