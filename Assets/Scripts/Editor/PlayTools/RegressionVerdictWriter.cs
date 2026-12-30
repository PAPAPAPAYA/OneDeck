using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace OneDeckPlayTools
{
	[Serializable]
	public class PendingVerdict
	{
		public string RcId;
		public string Result;
		public string Note = "";
		public string Tier = "T1";
		public string OriginSessionId = "";
	}

	[Serializable]
	public class SavedVerdictInfo
	{
		public string RcId;
		public string Result = "";
		public string Note = "";
		public bool Saved;
		public string OriginSessionId = "";
	}

	[Serializable]
	public class MatchListWrapper
	{
		public string sessionId;
		public List<ScenarioProbeMatch> matches = new List<ScenarioProbeMatch>();
	}

	[Serializable]
	public class ReviewStateFile
	{
		public string sessionId = "";
		public bool frameStarved;
		public List<ScenarioProbeMatch> matches = new List<ScenarioProbeMatch>();
		public List<PendingVerdict> pendingQueue = new List<PendingVerdict>();
		public List<SavedVerdictInfo> verdicts = new List<SavedVerdictInfo>();
	}

	/// <summary>
	/// Holds review rows and verdict click states across domain reloads and window close.
	/// Only explicit human clicks call this store; the passive watcher only calls UpsertMatch.
	/// </summary>
	public static class RegressionReviewStore
	{
		private const string SessionStateKey = "OneDeck.RegressionReview.State.v1";
		private static bool _loaded;
		private static readonly Dictionary<string, SavedVerdictInfo> VerdictMap = new Dictionary<string, SavedVerdictInfo>(StringComparer.Ordinal);

		public static string SessionId = "";
		public static bool FrameStarved;
		public static List<ScenarioProbeMatch> Matches = new List<ScenarioProbeMatch>();
		public static List<PendingVerdict> RestoredPendingQueue = new List<PendingVerdict>();
		public static event Action Changed;

		public static string StateFilePath => Path.Combine(RegressionProbeBridge.GetLogsDirectory(), "review-state.json");

		public static string SessionMatchesFilePath(string sessionId)
		{
			string safe = RegressionProbeBridge.SanitizeSession(sessionId);
			return Path.Combine(RegressionProbeBridge.GetLogsDirectory(), safe + "-matches.json");
		}

		public static void EnsureLoaded()
		{
			if (_loaded) return;
			_loaded = true;
			ReviewStateFile file = TryReadStateFromSessionState() ?? TryReadStateFromDisk();
			if (file != null)
			{
				ApplyFile(file);
			}
		}

		private static ReviewStateFile TryReadStateFromSessionState()
		{
			try
			{
				string json = SessionState.GetString(SessionStateKey, "");
				if (string.IsNullOrEmpty(json)) return null;
				return JsonUtility.FromJson<ReviewStateFile>(json);
			}
			catch
			{
				return null;
			}
		}

		private static ReviewStateFile TryReadStateFromDisk()
		{
			try
			{
				if (!File.Exists(StateFilePath)) return null;
				return JsonUtility.FromJson<ReviewStateFile>(File.ReadAllText(StateFilePath));
			}
			catch
			{
				return null;
			}
		}

		private static void ApplyFile(ReviewStateFile file)
		{
			SessionId = file.sessionId ?? "";
			FrameStarved = file.frameStarved;
			Matches = file.matches ?? new List<ScenarioProbeMatch>();
			RestoredPendingQueue = file.pendingQueue ?? new List<PendingVerdict>();
			VerdictMap.Clear();
			if (file.verdicts != null)
			{
				foreach (SavedVerdictInfo v in file.verdicts)
				{
					if (!string.IsNullOrEmpty(v.RcId)) VerdictMap[v.RcId] = v;
				}
			}
			foreach (PendingVerdict p in RestoredPendingQueue)
			{
				if (string.IsNullOrEmpty(p.RcId)) continue;
				VerdictMap[p.RcId] = new SavedVerdictInfo
				{
					RcId = p.RcId,
					Result = p.Result,
					Note = p.Note,
					Saved = false,
					OriginSessionId = p.OriginSessionId
				};
			}
			SyncMatchVerdicts();
		}

		public static SavedVerdictInfo GetVerdict(string rcId)
		{
			EnsureLoaded();
			if (string.IsNullOrEmpty(rcId)) return null;
			return VerdictMap.TryGetValue(rcId, out SavedVerdictInfo info) ? info : null;
		}

		public static void SetVerdict(string rcId, string result, string note, bool saved, string originSessionId)
		{
			EnsureLoaded();
			if (string.IsNullOrEmpty(rcId)) return;
			if (string.IsNullOrEmpty(result))
			{
				VerdictMap.Remove(rcId);
			}
			else
			{
				VerdictMap[rcId] = new SavedVerdictInfo
				{
					RcId = rcId,
					Result = result,
					Note = note ?? "",
					Saved = saved,
					OriginSessionId = originSessionId ?? ""
				};
			}
			SyncMatchVerdicts();
		}

		public static void ClearVerdictsForSession(string sessionId)
		{
			EnsureLoaded();
			foreach (string key in VerdictMap.Where(kv => kv.Value.OriginSessionId == sessionId).Select(kv => kv.Key).ToList())
			{
				VerdictMap.Remove(key);
			}
			SyncMatchVerdicts();
		}

		private static void SyncMatchVerdicts()
		{
			foreach (ScenarioProbeMatch m in Matches)
			{
				if (m == null || string.IsNullOrEmpty(m.RcId)) continue;
				if (VerdictMap.TryGetValue(m.RcId, out SavedVerdictInfo v))
				{
					m.Verdict = v.Result ?? "";
					m.VerdictNote = v.Note ?? "";
					m.VerdictSaved = v.Saved;
				}
				else
				{
					m.Verdict = "";
					m.VerdictNote = "";
					m.VerdictSaved = false;
				}
			}
		}

		public static void UpsertMatch(ScenarioProbeMatch incoming, IEnumerable<PendingVerdict> currentQueue)
		{
			EnsureLoaded();
			if (incoming == null || string.IsNullOrEmpty(incoming.RcId)) return;
			if (string.IsNullOrEmpty(SessionId) || SessionId != incoming.SessionId)
			{
				SessionId = incoming.SessionId;
				if (Matches.Count == 0 || Matches.All(m => m.SessionId != incoming.SessionId))
				{
					Matches = new List<ScenarioProbeMatch>();
				}
			}
			ScenarioProbeMatch existing = Matches.FirstOrDefault(m => m.RcId == incoming.RcId && m.ScenarioProbeId == incoming.ScenarioProbeId);
			if (existing != null)
			{
				existing.HitCount = Math.Max(1, existing.HitCount) + 1;
				existing.Evidence = incoming.Evidence;
				existing.Advisory = incoming.Advisory;
				existing.LastMatchTime = incoming.LastMatchTime;
				existing.MatchTimeLocal = incoming.MatchTimeLocal;
				existing.Sandbox = incoming.Sandbox;
			}
			else
			{
				Matches.Add(incoming);
			}
			SyncMatchVerdicts();
			Save(currentQueue);
		}

		public static List<string> ListSavedSessions()
		{
			string dir = RegressionProbeBridge.GetLogsDirectory();
			var list = new List<string>();
			if (!Directory.Exists(dir)) return list;
			foreach (string path in Directory.GetFiles(dir, "*-matches.json"))
			{
				string name = Path.GetFileNameWithoutExtension(path);
				if (name.EndsWith("-matches", StringComparison.Ordinal)) name = name.Substring(0, name.Length - "-matches".Length);
				list.Add(name);
			}
			return list.OrderByDescending(s => s, StringComparer.Ordinal).ToList();
		}

		public static bool LoadSession(string sessionId)
		{
			EnsureLoaded();
			string path = SessionMatchesFilePath(sessionId);
			if (!File.Exists(path)) return false;
			try
			{
				MatchListWrapper wrap = JsonUtility.FromJson<MatchListWrapper>(File.ReadAllText(path));
				SessionId = sessionId;
				Matches = wrap != null && wrap.matches != null ? wrap.matches : new List<ScenarioProbeMatch>();
				SyncMatchVerdicts();
				NotifyChanged();
				return true;
			}
			catch
			{
				return false;
			}
		}

		public static void Save(IEnumerable<PendingVerdict> currentQueue)
		{
			EnsureLoaded();
			SyncMatchVerdicts();
			var file = new ReviewStateFile
			{
				sessionId = SessionId ?? "",
				frameStarved = FrameStarved,
				matches = Matches,
				pendingQueue = currentQueue != null ? currentQueue.ToList() : new List<PendingVerdict>(),
				verdicts = VerdictMap.Values.ToList()
			};
			string json = JsonUtility.ToJson(file, true);
			try
			{
				string dir = RegressionProbeBridge.GetLogsDirectory();
				Directory.CreateDirectory(dir);
				File.WriteAllText(StateFilePath, json, new UTF8Encoding(false));
				if (!string.IsNullOrEmpty(SessionId) && Matches.Count > 0)
				{
					string matchesJson = JsonUtility.ToJson(new MatchListWrapper { sessionId = SessionId, matches = Matches }, true);
					File.WriteAllText(SessionMatchesFilePath(SessionId), matchesJson, new UTF8Encoding(false));
				}
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[REGRESSION HUB] Failed to persist review-state.json: " + ex.Message);
			}
			try
			{
				SessionState.SetString(SessionStateKey, json);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[REGRESSION HUB] SessionState write failed: " + ex.Message);
			}
			NotifyChanged();
		}

		public static void NotifyChanged()
		{
			Changed?.Invoke();
		}
	}

	/// <summary>
	/// Serializes human pass/fail clicks to collect_play_evidence.py in background batches.
	/// Queue survives domain reloads; version tokens prevent a finishing batch from clearing newer clicks.
	/// </summary>
	[InitializeOnLoad]
	public static class RegressionVerdictWriter
	{
		public const string DefaultTier = "T1";
		public const string ScriptRelativePath = "tools/scripts/collect_play_evidence.py";

		private static readonly Dictionary<string, PendingVerdict> Queue = new Dictionary<string, PendingVerdict>(StringComparer.Ordinal);
		private static readonly Dictionary<string, long> VersionByRc = new Dictionary<string, long>(StringComparer.Ordinal);
		private static long _nextVersion = 1;
		private static double? _nextFlushTime;
		private static Process _activeProcess;
		private static StringBuilder _stdOut = new StringBuilder();
		private static StringBuilder _stdErr = new StringBuilder();
		private static Dictionary<string, long> _inFlightVersions = new Dictionary<string, long>(StringComparer.Ordinal);
		private static List<PendingVerdict> _inFlightItems = new List<PendingVerdict>();
		private static int _batchCounter;

		public static bool HasError { get; private set; }
		public static string LastErrorSummary = "";
		public static string LastErrorTail = "";
		public static string LastSavedTimeText = "";
		public static string LastBatchSessionTag = "";

		static RegressionVerdictWriter()
		{
			RestoreQueue();
			EditorApplication.update += Tick;
		}

		public static void RestoreQueue()
		{
			Queue.Clear();
			RegressionReviewStore.EnsureLoaded();
			foreach (PendingVerdict p in RegressionReviewStore.RestoredPendingQueue)
			{
				if (p == null || string.IsNullOrEmpty(p.RcId)) continue;
				Queue[p.RcId] = p;
				VersionByRc[p.RcId] = _nextVersion++;
			}
			_nextFlushTime = Queue.Count > 0 ? DebouncePolicy.NextDeadlineAfterClick(EditorApplication.timeSinceStartup) : (double?)null;
		}

		public static List<PendingVerdict> QueueSnapshot() => Queue.Values.ToList();

		public static int PendingCount
		{
			get
			{
				SweepFinishedProcess();
				return Queue.Count;
			}
		}

		public static bool IsRunning => _activeProcess != null;

		public static double? NextFlushTime => _nextFlushTime;

		public static string StatusText()
		{
			if (HasError) return "写入失败 — 队列已保留";
			if (_activeProcess != null) return "正在后台写入判定...";
			int n = Queue.Count;
			if (n > 0) return n + " 条待写入";
			return string.IsNullOrEmpty(LastSavedTimeText) ? "无待写入判定" : "已写入全部判定 " + LastSavedTimeText;
		}

		public static void Enqueue(string rcId, string result, string note, string tier, string originSessionId)
		{
			if (string.IsNullOrEmpty(rcId) || string.IsNullOrEmpty(result)) return;
			if (result != "pass" && result != "fail" && result != "pending") return;
			Queue[rcId] = new PendingVerdict
			{
				RcId = rcId,
				Result = result,
				Note = note ?? "",
				Tier = string.IsNullOrEmpty(tier) ? DefaultTier : tier,
				OriginSessionId = originSessionId ?? ""
			};
			VersionByRc[rcId] = _nextVersion++;
			_nextFlushTime = DebouncePolicy.NextDeadlineAfterClick(EditorApplication.timeSinceStartup);
			if (HasError)
			{
				HasError = false;
			}
			RegressionReviewStore.SetVerdict(rcId, result, note, false, originSessionId);
			RegressionReviewStore.Save(Queue.Values);
		}

		public static void CancelPending(string rcId)
		{
			Queue.Remove(rcId);
			VersionByRc[rcId] = _nextVersion++;
			RegressionReviewStore.SetVerdict(rcId, "", "", false, "");
			RegressionReviewStore.Save(Queue.Values);
		}

		public static void FlushNow()
		{
			Tick(true);
		}

		public static void Retry()
		{
			HasError = false;
			NextRetryRequested = true;
			Tick(true);
		}

		private static bool NextRetryRequested;

		private static void Tick()
		{
			Tick(false);
		}

		private static void Tick(bool forceFlush)
		{
			SweepFinishedProcess();
			if (_activeProcess != null) return;
			if (Queue.Count == 0)
			{
				_nextFlushTime = null;
				return;
			}
			double now = EditorApplication.timeSinceStartup;
			bool due = NextRetryRequested || forceFlush || DebouncePolicy.ShouldFlush(now, _nextFlushTime, false, true);
			if (!due) return;
			NextRetryRequested = false;
			// Pick one tier per process run; remaining tiers stay queued and chain right after exit.
			string tier = Queue.Values.OrderBy(v => v.Tier, StringComparer.Ordinal).First().Tier;
			StartBatch(tier, now);
		}

		private static void StartBatch(string tier, double now)
		{
			List<PendingVerdict> items = Queue.Values
				.Where(v => string.Equals(v.Tier, tier, StringComparison.Ordinal))
				.OrderBy(v => v.RcId, StringComparer.Ordinal)
				.ToList();
			if (items.Count == 0) return;

			_batchCounter++;
			string origin = items.FirstOrDefault(i => !string.IsNullOrEmpty(i.OriginSessionId))?.OriginSessionId ?? RegressionReviewStore.SessionId;
			string sessionTag = BuildBatchSessionTag(origin, _batchCounter);
			string note = BuildBatchNote(DateTime.Now, _batchCounter);
			List<string> args = BuildBatchArguments(items, sessionTag, tier, note);

			_inFlightItems = items;
			_inFlightVersions = new Dictionary<string, long>(StringComparer.Ordinal);
			foreach (PendingVerdict item in items) _inFlightVersions[item.RcId] = VersionByRc[item.RcId];

			try
			{
				string projectRoot = Directory.GetParent(Application.dataPath).FullName;
				var psi = new ProcessStartInfo
				{
					FileName = "python",
					Arguments = JoinArguments(args),
					WorkingDirectory = projectRoot,
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					StandardOutputEncoding = Encoding.UTF8,
					StandardErrorEncoding = Encoding.UTF8
				};
				var proc = new Process { StartInfo = psi, EnableRaisingEvents = false };
				_stdOut = new StringBuilder();
				_stdErr = new StringBuilder();
				object gate = new object();
				StringBuilder outBuf = _stdOut;
				StringBuilder errBuf = _stdErr;
				proc.OutputDataReceived += (_, e) => { if (e.Data != null) lock (gate) outBuf.AppendLine(e.Data); };
				proc.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (gate) errBuf.AppendLine(e.Data); };
				if (!proc.Start())
				{
					throw new InvalidOperationException("Process.Start returned false");
				}
				_activeProcess = proc;
				proc.BeginOutputReadLine();
				proc.BeginErrorReadLine();
				LastBatchSessionTag = sessionTag;
				HasError = false;
				_nextFlushTime = null;
			}
			catch (Exception ex)
			{
				_activeProcess = null;
				HasError = true;
				LastErrorSummary = "无法启动 python 进程";
				LastErrorTail = ex.Message;
				_nextFlushTime = null;
				RegressionReviewStore.NotifyChanged();
			}
		}

		private static void SweepFinishedProcess()
		{
			if (_activeProcess == null) return;
			bool exited;
			int exitCode;
			try
			{
				if (!_activeProcess.HasExited) return;
				exited = true;
				exitCode = _activeProcess.ExitCode;
			}
			catch
			{
				exited = true;
				exitCode = -1;
			}
			if (!exited) return;

			string outTail;
			string errTail;
			try
			{
				lock (_stdOut) { outTail = Tail(_stdOut.ToString(), 1200); }
				lock (_stdErr) { errTail = Tail(_stdErr.ToString(), 1200); }
			}
			catch
			{
				outTail = "";
				errTail = "";
			}

			_activeProcess.Dispose();
			_activeProcess = null;

			if (exitCode == 0)
			{
				foreach (PendingVerdict submitted in _inFlightItems)
				{
					if (!VersionByRc.TryGetValue(submitted.RcId, out long currentVer)) continue;
					if (currentVer != _inFlightVersions[submitted.RcId]) continue;
					if (Queue.TryGetValue(submitted.RcId, out PendingVerdict stillQueued) && stillQueued.Result == submitted.Result)
					{
						Queue.Remove(submitted.RcId);
						RegressionReviewStore.SetVerdict(submitted.RcId, submitted.Result, submitted.Note, true, submitted.OriginSessionId);
					}
				}
				HasError = false;
				LastErrorTail = "";
				LastSavedTimeText = DateTime.Now.ToString("HH:mm:ss");
				// Remaining queued tiers flush immediately on the next tick without an extra idle wait.
				_nextFlushTime = Queue.Count > 0 ? EditorApplication.timeSinceStartup + 0.1 : (double?)null;
			}
			else
			{
				HasError = true;
				LastErrorSummary = "collect_play_evidence.py 退出码 " + exitCode;
				LastErrorTail = string.IsNullOrWhiteSpace(errTail) ? outTail : errTail;
				_nextFlushTime = null;
			}
			RegressionReviewStore.Save(Queue.Values);
		}

		private static string Tail(string s, int max)
		{
			if (string.IsNullOrEmpty(s)) return "";
			string t = s.Trim();
			return t.Length <= max ? t : t.Substring(t.Length - max);
		}

		public static string BuildBatchSessionTag(string originSession, int batchCounter)
		{
			string raw = string.IsNullOrWhiteSpace(originSession) ? "session" : RegressionProbeBridge.SanitizeSession(originSession);
			Match m = Regex.Match(raw, @"(\d{8}-\d{6})$");
			string shortToken = m.Success ? m.Groups[1].Value : (raw.Length <= 20 ? raw : raw.Substring(raw.Length - 20));
			return "review-" + shortToken + "-" + batchCounter;
		}

		public static string BuildBatchNote(DateTime now, int batchCounter)
		{
			return $"review {now:yyyyMMdd-HHmmssfff}-{batchCounter}";
		}

		public static List<string> BuildBatchArguments(IEnumerable<PendingVerdict> items, string sessionTag, string tier, string note)
		{
			var args = new List<string>
			{
				"-X", "utf8",
				ScriptRelativePath,
				"--session", sessionTag,
				"--tier", string.IsNullOrEmpty(tier) ? DefaultTier : tier,
				"--note", string.IsNullOrEmpty(note) ? BuildBatchNote(DateTime.Now, 0) : note
			};
			foreach (PendingVerdict item in items.OrderBy(i => i.RcId, StringComparer.Ordinal))
			{
				if (string.IsNullOrEmpty(item.RcId)) continue;
				args.Add("--manual");
				args.Add(item.RcId + "=" + item.Result);
			}
			return args;
		}

		public static string QuoteArgument(string arg)
		{
			if (string.IsNullOrEmpty(arg)) return "\"\"";
			if (arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
			return "\"" + arg.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
		}

		public static string JoinArguments(IEnumerable<string> args)
		{
			return string.Join(" ", args.Select(QuoteArgument));
		}
	}
}
