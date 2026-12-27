using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	/// <summary>
	/// Bridges Play probes to the regression entry tracker: writes one JSON object per line
	/// into RegressionLogs/*.jsonl (gitignored) that tools/scripts/collect_play_evidence.py
	/// ingests into docs/regression/RC-*.md '## Play Evidence'. Probes run in Play Mode and log
	/// asynchronously, so an explicit session object or the console bridge captures results
	/// that execute_code callers would otherwise have to transcribe by hand. Skips never
	/// write pass/fail records because an unmet precondition says nothing about the regression.
	/// </summary>
	public static class RegressionProbeBridge
	{
		public const string LogTag = "[REGRESSION EVIDENCE]";
		private const string DoneTag = "[REGRESSION EVIDENCE DONE]";

		private static readonly Regex RcIdPattern = new Regex(@"RC-\d{8}-[a-z0-9][a-z0-9-]*", RegexOptions.Compiled);
		private static readonly Regex RcIdFullPattern = new Regex(@"^RC-\d{8}-[a-z0-9][a-z0-9-]*$", RegexOptions.Compiled);
		private static readonly Regex TierPattern = new Regex(@"tier\s*=\s*(T[123])", RegexOptions.Compiled);
		private static readonly Regex SessionInvalidChars = new Regex(@"[^A-Za-z0-9._-]+", RegexOptions.Compiled);

		private static RegressionEvidenceRun _consoleRun;
		private static bool _handlingLog;

		public static string GetLogsDirectory()
		{
			string projectRoot = Directory.GetParent(Application.dataPath).FullName;
			return Path.Combine(projectRoot, "RegressionLogs");
		}

		public static string SanitizeSession(string session)
		{
			if (string.IsNullOrWhiteSpace(session)) return "session";
			string cleaned = SessionInvalidChars.Replace(session.Trim(), "-").Trim('-');
			return cleaned.Length == 0 ? "session" : cleaned;
		}

		public static bool IsValidRcId(string rcId)
		{
			return !string.IsNullOrEmpty(rcId) && RcIdFullPattern.IsMatch(rcId);
		}

		public static bool IsValidTier(string tier)
		{
			return tier == "T1" || tier == "T2" || tier == "T3";
		}

		public static string ExtractTier(string text, string fallback)
		{
			if (!string.IsNullOrEmpty(text))
			{
				Match m = TierPattern.Match(text);
				if (m.Success) return m.Groups[1].Value;
			}
			return fallback;
		}

		public static string EscapeJsonString(string value)
		{
			if (value == null) return "\"\"";
			var sb = new StringBuilder(value.Length + 2);
			sb.Append('"');
			for (int i = 0; i < value.Length; i++)
			{
				char c = value[i];
				switch (c)
				{
					case '\\': sb.Append("\\\\"); break;
					case '"': sb.Append("\\\""); break;
					case '\n': sb.Append("\\n"); break;
					case '\r': sb.Append("\\r"); break;
					case '\t': sb.Append("\\t"); break;
					default:
						if (c < 0x20)
							sb.Append("\\u").Append(((int)c).ToString("x4"));
						else
							sb.Append(c);
						break;
				}
			}
			sb.Append('"');
			return sb.ToString();
		}

		public static string CollapseLine(string text)
		{
			if (string.IsNullOrEmpty(text)) return "recorded";
			string collapsed = Regex.Replace(text, @"\s+", " ").Trim();
			if (collapsed.Length == 0) return "recorded";
			return collapsed.Length > 360 ? collapsed.Substring(0, 360) : collapsed;
		}

		public static string BuildJsonlLine(string rcId, string session, string kind, string tier, string result, string detail, string date)
		{
			return "{" +
				"\"rc\":" + EscapeJsonString(rcId) +
				",\"session\":" + EscapeJsonString(session) +
				",\"kind\":" + EscapeJsonString(kind) +
				",\"tier\":" + EscapeJsonString(tier) +
				",\"result\":" + EscapeJsonString(result) +
				",\"detail\":" + EscapeJsonString(CollapseLine(detail)) +
				",\"date\":" + EscapeJsonString(date) +
				"}";
		}

		public static string BuildIngestCommand(string relativeJsonlPath)
		{
			return "python -X utf8 tools/scripts/collect_play_evidence.py --log \"" + relativeJsonlPath.Replace('\\', '/') + "\"";
		}

		public static List<string> FindRcIds(string text)
		{
			var ids = new List<string>();
			if (string.IsNullOrEmpty(text)) return ids;
			foreach (Match m in RcIdPattern.Matches(text))
			{
				string id = m.Value;
				if (!ids.Contains(id)) ids.Add(id);
			}
			return ids;
		}

		public static bool TryParseProbeConsoleLine(string message, out string verdict, out string idToken, out string tier, out string detail)
		{
			verdict = "";
			idToken = "";
			tier = "";
			detail = "";
			if (string.IsNullOrEmpty(message)) return false;
			string tag = null;
			if (message.Contains("[PROBE PASS]")) tag = "[PROBE PASS]";
			else if (message.Contains("[PROBE FAIL]")) tag = "[PROBE FAIL]";
			else if (message.Contains("[PROBE SKIP]")) tag = "[PROBE SKIP]";
			if (tag == null) return false;

			int start = message.IndexOf(tag, StringComparison.Ordinal) + tag.Length;
			string rest = message.Substring(start).Trim();
			if (rest.Length == 0) return false;
			int space = rest.IndexOfAny(new[] { ' ', '\t', '|' });
			idToken = space < 0 ? rest : rest.Substring(0, space).Trim();
			tier = ExtractTier(rest, "");
			detail = CollapseLine(rest);
			verdict = tag == "[PROBE PASS]" ? "pass" : (tag == "[PROBE FAIL]" ? "fail" : "skip");
			return true;
		}

		/// <summary>
		/// Starts auto-capture of '[PROBE PASS|FAIL]' console lines that mention explicit RC-... ids.
		/// Lines without an RC id are ignored so unrelated ad-hoc probes never pollute entries.
		/// Auto-detaches and finalizes on ExitingPlayMode.
		/// </summary>
		public static string StartConsoleBridge(string session)
		{
			StopConsoleBridge();
			_consoleRun = new RegressionEvidenceRun(session);
			Application.logMessageReceived += OnLogMessage;
			EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
			Debug.Log(LogTag + " console bridge started file=" + _consoleRun.RelativePath);
			return _consoleRun.RelativePath;
		}

		public static void StopConsoleBridge()
		{
			Application.logMessageReceived -= OnLogMessage;
			EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
			if (_consoleRun != null)
			{
				_consoleRun.Finish();
				_consoleRun.Dispose();
				_consoleRun = null;
			}
		}

		public static bool ConsoleBridgeActive => _consoleRun != null;

		private static void OnPlayModeStateChanged(PlayModeStateChange state)
		{
			if (state == PlayModeStateChange.ExitingPlayMode) StopConsoleBridge();
		}

		private static void OnLogMessage(string condition, string stackTrace, LogType type)
		{
			if (_handlingLog || _consoleRun == null || string.IsNullOrEmpty(condition)) return;
			if (condition.Contains(LogTag) || condition.Contains(DoneTag)) return;
			_handlingLog = true;
			try
			{
				string verdict, idToken, tier, detail;
				if (!TryParseProbeConsoleLine(condition, out verdict, out idToken, out tier, out detail)) return;
				List<string> ids = FindRcIds(condition);
				if (ids.Count == 0) return;
				string effectiveTier = string.IsNullOrEmpty(tier) ? "T2" : tier;
				for (int i = 0; i < ids.Count; i++)
				{
					if (verdict == "skip")
						_consoleRun.Skip(ids[i], detail);
					else
						_consoleRun.Record(ids[i], "auto", effectiveTier, verdict, detail, false);
				}
			}
			finally
			{
				_handlingLog = false;
			}
		}
	}

	/// <summary>One append-only JSONL evidence file for a single probe session.</summary>
	public sealed class RegressionEvidenceRun : IDisposable
	{
		private bool _disposed;
		private bool _finished;

		public string Session { get; private set; }
		public string FilePath { get; private set; }
		public string RelativePath { get; private set; }
		public int RecordCount { get; private set; }

		public RegressionEvidenceRun(string session)
			: this(session, Path.Combine(RegressionProbeBridge.GetLogsDirectory(), RegressionProbeBridge.SanitizeSession(session) + ".jsonl"), true)
		{
		}

		internal RegressionEvidenceRun(string session, string filePathOverride, bool ensureDirectory)
		{
			Session = RegressionProbeBridge.SanitizeSession(session);
			FilePath = filePathOverride;
			RelativePath = "RegressionLogs/" + Path.GetFileName(filePathOverride);
			if (ensureDirectory)
			{
				string dir = Path.GetDirectoryName(FilePath);
				if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
			}
		}

		public void Record(string rcId, string kind, string tier, string result, string detail, bool emitConsoleLine = true)
		{
			if (_disposed) throw new ObjectDisposedException(nameof(RegressionEvidenceRun));
			if (!RegressionProbeBridge.IsValidRcId(rcId)) throw new ArgumentException("Invalid RC id: " + rcId, nameof(rcId));
			if (!RegressionProbeBridge.IsValidTier(tier)) throw new ArgumentException("Invalid tier: " + tier, nameof(tier));
			if (kind != "auto" && kind != "manual") throw new ArgumentException("kind must be auto or manual: " + kind, nameof(kind));
			bool allowed = kind == "auto"
				? (result == "pass" || result == "fail")
				: (result == "pass" || result == "fail" || result == "pending");
			if (!allowed) throw new ArgumentException("Invalid result '" + result + "' for kind '" + kind + "'", nameof(result));

			string date = DateTime.Now.ToString("yyyy-MM-dd");
			string line = RegressionProbeBridge.BuildJsonlLine(rcId, Session, kind, tier, result, detail, date);
			File.AppendAllText(FilePath, line + "\n", new UTF8Encoding(false));
			RecordCount++;
			if (emitConsoleLine)
				Debug.Log(RegressionProbeBridge.LogTag + " recorded " + rcId + " " + result + " tier=" + tier + " file=" + RelativePath);
		}

		public void Pass(string rcId, string tier, string detail)
		{
			Debug.Log("[PROBE PASS] " + rcId + " | tier=" + tier + " " + RegressionProbeBridge.CollapseLine(detail));
			Record(rcId, "auto", tier, "pass", detail);
		}

		public void Fail(string rcId, string tier, string detail)
		{
			Debug.Log("[PROBE FAIL] " + rcId + " | tier=" + tier + " " + RegressionProbeBridge.CollapseLine(detail));
			Record(rcId, "auto", tier, "fail", detail);
		}

		/// <summary>Skip logs a sentinel for operators but never records pass/fail evidence.</summary>
		public void Skip(string rcId, string reason)
		{
			Debug.Log("[PROBE SKIP] " + rcId + " | " + RegressionProbeBridge.CollapseLine(reason) + " (no Play state change)");
		}

		public void Finish()
		{
			if (_finished) return;
			_finished = true;
			Debug.Log("[REGRESSION EVIDENCE DONE] file=" + RelativePath + " records=" + RecordCount +
				" next=\"" + RegressionProbeBridge.BuildIngestCommand(RelativePath) + "\"");
		}

		public void Dispose()
		{
			if (_disposed) return;
			Finish();
			_disposed = true;
		}
	}
}
