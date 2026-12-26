using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// Always-on Play Mode flight recorder. Its output is independent of TestManager log
	/// switches and TestRunSilence so a failed run still leaves a small timeline on disk.
	/// Event arguments are only built after the cheap IsActive check.
	/// </summary>
	public static class PlayModeTrace
	{
		public const int Version = 1;
		private const int MaxSessions = 20;
		private const int MaxTraceErrorMessageChars = 1000;
		private const int MaxStackTopChars = 240;

		private static readonly object Gate = new object();
		private static PlayModeTraceWriter _writer;
		private static Stopwatch _stopwatch;
		private static int _mainThreadId;
		private static string _sessionDirectory;
		private static string _currentPhase = "Boot";
		private static int _currentCombat = -1;
		private static string _testName = string.Empty;
		private static bool _ioFailureReported;
		private static bool _callbackFailureReported;
		private static volatile int _lastFrame;

		public static bool IsActive
		{
			get
			{
				PlayModeTraceWriter writer = _writer;
				return writer != null && writer.IsOpen;
			}
		}

		public static string SessionDirectory
		{
			get { return _sessionDirectory; }
		}

		public static string CurrentPhase
		{
			get { return _currentPhase; }
		}

		public static int CurrentCombat
		{
			get { return _currentCombat; }
		}

		public static double SessionElapsedSeconds
		{
			get
			{
				Stopwatch stopwatch = _stopwatch;
				return stopwatch != null ? stopwatch.Elapsed.TotalSeconds : 0d;
			}
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			Shutdown("subsystem-reset");
			lock (Gate)
			{
				_sessionDirectory = null;
				_currentPhase = "Boot";
				_currentCombat = -1;
				_testName = string.Empty;
				_mainThreadId = 0;
				_lastFrame = 0;
				_ioFailureReported = false;
				_callbackFailureReported = false;
			}
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void StartSession()
		{
			if (!Application.isPlaying) return;
			lock (Gate)
			{
				if (_writer != null) return;
			}

			PlayModeTraceWriter writer = null;
			try
			{
				string projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
				string baseDirectory = Path.Combine(projectRoot, "CombatLogs", "PlayMode");
				PlayModeTraceWriter.PruneOldSessions(baseDirectory, MaxSessions);

				DateTimeOffset startedAt = DateTimeOffset.Now;
				string baseSessionId = "Play_" + startedAt.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
				string sessionId = baseSessionId;
				string directory = Path.Combine(baseDirectory, sessionId);
				int suffix = 2;
				while (Directory.Exists(directory))
				{
					sessionId = baseSessionId + "_" + suffix.ToString(CultureInfo.InvariantCulture);
					directory = Path.Combine(baseDirectory, sessionId);
					suffix++;
				}

				string mode = TestManager.TestRunSilence ? "test-runner" : (Application.isEditor ? "editor" : "player");
				string header = "# OneDeck PlayModeTrace v" + Version.ToString(CultureInfo.InvariantCulture)
					+ " | session=" + sessionId
					+ " | started=" + startedAt.ToString("o", CultureInfo.InvariantCulture)
					+ " | unity=" + Quote(Application.unityVersion)
					+ " | platform=" + Application.platform
					+ " | isEditor=" + B(Application.isEditor)
					+ " | batch=" + B(Application.isBatchMode)
					+ " | mode=" + mode
					+ " | runSeed=" + I(Rng.RunSeed);
				writer = new PlayModeTraceWriter(directory, header);

				lock (Gate)
				{
					_writer = writer;
					_stopwatch = Stopwatch.StartNew();
					_mainThreadId = Thread.CurrentThread.ManagedThreadId;
					_sessionDirectory = writer.DirectoryPath;
					_currentPhase = "Boot";
					_currentCombat = -1;
					_testName = string.Empty;
					_ioFailureReported = false;
					_callbackFailureReported = false;
					_lastFrame = Time.frameCount;
				}
			}
			catch (Exception ex)
			{
				if (writer != null) writer.Dispose();
				Debug.LogWarning("[PlayModeTrace] File trace disabled: " + ex.GetType().Name + ": " + ex.Message);
				return;
			}

			Application.logMessageReceivedThreaded += OnUnityLog;
			Application.quitting += OnApplicationQuitting;
			Event("session-start", "started=" + Quote(DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture))
				+ " unity=" + Quote(Application.unityVersion)
				+ " platform=" + Application.platform
				+ " isEditor=" + B(Application.isEditor)
				+ " batch=" + B(Application.isBatchMode)
				+ " mode=" + (TestManager.TestRunSilence ? "test-runner" : (Application.isEditor ? "editor" : "player"))
				+ " runSeed=" + I(Rng.RunSeed)
				+ " test=" + Quote(_testName));
		}

		/// <summary>
		/// Flushes the footer and releases both files. Safe to call more than once and from
		/// either Application.quitting or the editor's ExitingPlayMode bridge.
		/// </summary>
		public static void Shutdown(string reason)
		{
			PlayModeTraceWriter writer;
			Stopwatch stopwatch;
			lock (Gate)
			{
				writer = _writer;
				if (writer == null) return;
				_writer = null;
				stopwatch = _stopwatch;
				_stopwatch = null;
			}

			Application.quitting -= OnApplicationQuitting;
			Application.logMessageReceivedThreaded -= OnUnityLog;
			if (writer.IsOpen)
			{
				double elapsed = stopwatch != null ? stopwatch.Elapsed.TotalSeconds : 0d;
				int frame = GetFrameSafe();
				string prefix = BuildPrefix(frame, elapsed);
				writer.WriteEvent(prefix, "session-end",
					"reason=" + Quote(reason)
					+ " elapsed=" + elapsed.ToString("0.000", CultureInfo.InvariantCulture)
					+ " errors=" + writer.ErrorCount.ToString(CultureInfo.InvariantCulture));
			}
			writer.Dispose();
		}

		private static void OnApplicationQuitting()
		{
			Shutdown("application-quitting");
		}

		private static void OnUnityLog(string condition, string stackTrace, LogType type)
		{
			if (type != LogType.Error && type != LogType.Assert && type != LogType.Exception) return;
			try
			{
				PlayModeTraceWriter writer = _writer;
				if (writer == null || !writer.IsOpen) return;

				int frame = GetFrameSafe();
				_lastFrame = frame;
				int index = writer.WriteError(DateTimeOffset.Now, frame, type.ToString(), condition ?? string.Empty, stackTrace ?? string.Empty);
				if (!writer.IsOpen)
				{
					ReportIoFailure(writer);
					return;
				}
				if (index <= 0) return;

				string fields = "type=" + type
					+ " index=" + I(index)
					+ " message=" + Quote(Truncate(condition ?? string.Empty, MaxTraceErrorMessageChars))
					+ " stackTop=" + Quote(FirstStackLine(stackTrace))
					+ " details=" + Quote("errors.txt#" + I(index));
				AppendAt(frame, "error", fields);
			}
			catch (Exception ex)
			{
				ReportCallbackFailure(ex);
			}
		}

		private static string BuildPrefix(int frame, double elapsedSeconds)
		{
			return "t=+" + elapsedSeconds.ToString("0.000", CultureInfo.InvariantCulture)
				+ "s f=" + I(frame)
				+ " phase=" + _currentPhase
				+ " combat=" + (_currentCombat < 0 ? "-" : I(_currentCombat))
				+ " | ";
		}

		private static void AppendAt(int frame, string eventName, string fields)
		{
			PlayModeTraceWriter writer = _writer;
			Stopwatch stopwatch = _stopwatch;
			if (writer == null || !writer.IsOpen) return;
			_lastFrame = frame;
			double elapsed = stopwatch != null ? stopwatch.Elapsed.TotalSeconds : 0d;
			writer.WriteEvent(BuildPrefix(frame, elapsed), eventName, fields);
			if (!writer.IsOpen) ReportIoFailure(writer);
		}

		private static int GetFrameSafe()
		{
			if (_mainThreadId == 0) return _lastFrame;
			return Thread.CurrentThread.ManagedThreadId == _mainThreadId ? Time.frameCount : _lastFrame;
		}

		private static void ReportIoFailure(PlayModeTraceWriter writer)
		{
			if (writer == null || writer.LastError == null) return;
			bool report = false;
			lock (Gate)
			{
				if (!_ioFailureReported)
				{
					_ioFailureReported = true;
					report = true;
				}
			}
			if (report) Debug.LogWarning("[PlayModeTrace] File trace stopped after write failure: " + writer.LastError.GetType().Name + ": " + writer.LastError.Message);
		}

		private static void ReportCallbackFailure(Exception ex)
		{
			bool report = false;
			lock (Gate)
			{
				if (!_callbackFailureReported)
				{
					_callbackFailureReported = true;
					report = true;
				}
			}
			if (report) Debug.LogWarning("[PlayModeTrace] Log callback failed: " + ex.GetType().Name + ": " + ex.Message);
		}

		/// <summary>Generic event hook for fixed-name lifecycle markers.</summary>
		public static void Event(string eventName, string fields = null)
		{
			if (!IsActive) return;
			AppendAt(GetFrameSafe(), eventName, fields);
		}

		public static void PhaseEntered(EnumStorage.GamePhase phase, int session)
		{
			if (!IsActive) return;
			_currentPhase = phase.ToString();
			AppendAt(GetFrameSafe(), "phase-enter", "phase=" + _currentPhase + " session=" + I(session));
		}

		public static void RunSeedChanged(int runSeed)
		{
			if (!IsActive) return;
			AppendAt(GetFrameSafe(), "run-seed", "runSeed=" + I(runSeed));
		}

		public static void CombatStarted(int session, int seed, bool overrideSeed, string playerDeckName, int playerCards, string enemyDeckName, int enemyCards, int runSeed)
		{
			if (!IsActive) return;
			_currentCombat = session;
			AppendAt(GetFrameSafe(), "combat-start",
				"session=" + I(session)
				+ " seed=" + I(seed)
				+ " override=" + B(overrideSeed)
				+ " playerDeck=" + Quote(playerDeckName)
				+ " playerCards=" + I(playerCards)
				+ " enemyDeck=" + Quote(enemyDeckName)
				+ " enemyCards=" + I(enemyCards)
				+ " runSeed=" + I(runSeed));
		}

		public static void Reveal(string instanceName, int instanceId, string cardTypeId, bool isOwner, bool isEnemy, int round, int roundReveals, int totalReveals, int deckRemaining)
		{
			if (!IsActive) return;
			string side = isOwner ? "owner" : (isEnemy ? "enemy" : "neutral");
			AppendAt(GetFrameSafe(), "reveal",
				"card=" + Quote(instanceName)
				+ " inst=" + I(instanceId)
				+ " id=" + Quote(cardTypeId)
				+ " side=" + side
				+ " round=" + I(round)
				+ " roundReveals=" + I(roundReveals)
				+ " totalReveals=" + I(totalReveals)
				+ " deckRemaining=" + I(deckRemaining));
		}

		public static void CombatFinished(bool forced, int round, int totalReveals)
		{
			if (!IsActive) return;
			AppendAt(GetFrameSafe(), "combat-finished", "forced=" + B(forced) + " round=" + I(round) + " totalReveals=" + I(totalReveals));
		}

		public static void CombatResult(CombatOutcome outcome, string resultText)
		{
			if (!IsActive) return;
			AppendAt(GetFrameSafe(), "combat-result", "outcome=" + outcome + " result=" + Quote(resultText));
		}

		public static void ForceConclude(string reason)
		{
			if (!IsActive) return;
			AppendAt(GetFrameSafe(), "force-conclude", "reason=" + Quote(reason));
		}

		public static void EffectTrigger(GameObject card, GameObject effect, string effectId, bool allowed, string reason, int chainId, int chainDepth, int openChains)
		{
			if (!IsActive) return;
			string fields = "result=" + (allowed ? "executed" : "blocked");
			if (!allowed) fields += " reason=" + Quote(reason);
			fields += " card=" + Quote(ObjectName(card))
				+ " cardInst=" + I(ObjectId(card))
				+ " effect=" + Quote(ObjectName(effect))
				+ " effectInst=" + I(ObjectId(effect))
				+ " effectID=" + Quote(effectId)
				+ " chain=" + OptionalId(chainId)
				+ " depth=" + I(chainDepth)
				+ " openChains=" + I(openChains);
			AppendAt(GetFrameSafe(), "effect-trigger", fields);
		}

		public static void EffectSkipped(GameObject card, GameObject effect, string reason, int chainId, int chainDepth)
		{
			if (!IsActive) return;
			AppendAt(GetFrameSafe(), "effect-skipped",
				"reason=" + Quote(reason)
				+ " card=" + Quote(ObjectName(card))
				+ " cardInst=" + I(ObjectId(card))
				+ " effect=" + Quote(ObjectName(effect))
				+ " effectInst=" + I(ObjectId(effect))
				+ " chain=" + OptionalId(chainId)
				+ " depth=" + OptionalId(chainDepth));
		}

		/// <summary>Extra fields are caller-built invariant numeric tokens; reason is escaped here.</summary>
		public static void Anomaly(string kind, string reason, string extraFields = null)
		{
			if (!IsActive) return;
			string fields = "kind=" + kind;
			if (!string.IsNullOrEmpty(reason)) fields += " reason=" + Quote(reason);
			if (!string.IsNullOrEmpty(extraFields)) fields += " " + extraFields;
			AppendAt(GetFrameSafe(), "anomaly", fields);
		}

		public static void TestSettings(TestManager tm)
		{
			if (!IsActive || tm == null) return;
			AppendAt(GetFrameSafe(), "test-settings",
				"autoReveal=" + B(tm.autoReveal)
				+ " autoSpace=" + B(tm.autoSpace)
				+ " overrideCombatSeed=" + I(tm.overrideCombatSeed)
				+ " animSpeed=" + tm.combatAnimationSpeedScale.ToString("0.###", CultureInfo.InvariantCulture)
				+ " useTestEnemyDeck=" + B(tm.useTestEnemyDeck)
				+ " metaProfile=" + tm.metaTestProfile
				+ " metaQueueUnlockReveals=" + B(tm.metaTestQueueUnlockReveals)
				+ " autoSettle=" + B(tm.autoSettle)
				+ " recordShopStats=" + B(tm.recordShopStats)
				+ " recordWinRate=" + B(tm.recordWinRate)
				+ " uploadServerData=" + B(tm.uploadServerData)
				+ " fightOwnGhostsOnly=" + B(tm.fightOwnGhostsOnly));
		}

		public static void SetTestName(string testName)
		{
			if (!IsActive) return;
			string normalized = testName ?? string.Empty;
			if (string.Equals(_testName, normalized, StringComparison.Ordinal)) return;
			_testName = normalized;
			AppendAt(GetFrameSafe(), "test-context", "test=" + Quote(normalized));
		}

		private static string ObjectName(UnityEngine.Object obj)
		{
			return obj != null ? obj.name : "<null>";
		}

		private static int ObjectId(UnityEngine.Object obj)
		{
			return obj != null ? obj.GetInstanceID() : 0;
		}

		private static string OptionalId(int value)
		{
			return value < 0 ? "-" : I(value);
		}

		private static string B(bool value)
		{
			return value ? "true" : "false";
		}

		private static string I(int value)
		{
			return value.ToString(CultureInfo.InvariantCulture);
		}

		private static string Quote(string value)
		{
			if (value == null) return "\"\"";
			var sb = new StringBuilder(value.Length + 2);
			sb.Append('"');
			foreach (char c in value)
			{
				switch (c)
				{
					case '\\': sb.Append("\\\\"); break;
					case '"': sb.Append("\\\""); break;
					case '\r': sb.Append("\\r"); break;
					case '\n': sb.Append("\\n"); break;
					case '\t': sb.Append("\\t"); break;
					default:
						if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
						else sb.Append(c);
						break;
				}
			}
			sb.Append('"');
			return sb.ToString();
		}

		private static string Truncate(string value, int maxChars)
		{
			if (string.IsNullOrEmpty(value) || value.Length <= maxChars) return value ?? string.Empty;
			if (maxChars <= 3) return value.Substring(0, maxChars);
			return value.Substring(0, maxChars - 3) + "...";
		}

		private static string FirstStackLine(string stackTrace)
		{
			if (string.IsNullOrEmpty(stackTrace)) return string.Empty;
			string[] lines = stackTrace.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
			if (lines.Length == 0) return string.Empty;
			return Truncate(lines[0].Trim(), MaxStackTopChars);
		}
	}
}
