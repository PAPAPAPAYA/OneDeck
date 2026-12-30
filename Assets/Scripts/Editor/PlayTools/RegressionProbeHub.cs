using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DefaultNamespace;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	/// <summary>
	/// Passive, read-only Play watcher. Never enters Play, injects stimuli, mutates runInBackground,
	/// or writes RC markdown files from C# (only user clicks via RegressionVerdictWriter do).
	/// </summary>
	[InitializeOnLoad]
	public static class RegressionProbeHub
	{
		public const string MenuPath = "Tools/Play/Regression Probe Hub";
		public const string ReviewMenuPath = "Tools/Play/Regression Review";
		public const string PrefKey = "OneDeck.RegressionProbeHub.Enabled";
		public const string SessionStateSessionIdKey = "OneDeck.RegressionProbeHub.SessionId";

		private static bool _wasInPlay;
		private static double _exitEditModeFrameCount;
		private static string _activeSessionId = "";
		private static double _nextScanTime;
		private static double _lastFrameCount = -1;
		private static double _lastFrameAdvanceTime;
		private static readonly HashSet<int> ProcessedRecorders = new HashSet<int>();
		private static readonly Dictionary<string, HashSet<int>> ConsumedPerSpec = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
		private static readonly Dictionary<string, SequenceProbeTracker> SequenceTrackers = new Dictionary<string, SequenceProbeTracker>(StringComparer.Ordinal);
		private static readonly Dictionary<string, PhaseEdgeTracker> PhaseEdgeTrackers = new Dictionary<string, PhaseEdgeTracker>(StringComparer.Ordinal);
		private static readonly CooldownTracker Cooldowns = new CooldownTracker();
		private static ShopSnapshot _lastShopSnapshot;
		private static readonly Queue<double> ErrorTimestamps = new Queue<double>();
		private static bool _logHandlerAttached;

		static RegressionProbeHub()
		{
			EditorApplication.update += OnUpdate;
			EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
			string persisted = SessionState.GetString(SessionStateSessionIdKey, "");
			if (!string.IsNullOrEmpty(persisted)) _activeSessionId = persisted;
			_wasInPlay = EditorApplication.isPlaying || SessionState.GetBool("OneDeck.RegressionProbeHub.WasInPlay", false);
		}

		public static bool Enabled
		{
			get => EditorPrefs.GetBool(PrefKey, true);
			set => EditorPrefs.SetBool(PrefKey, value);
		}

		[MenuItem(MenuPath, false, 100)]
		public static void ToggleMenu()
		{
			Enabled = !Enabled;
			if (!Enabled) DetachLogHandler();
			Menu.SetChecked(MenuPath, Enabled);
		}

		[MenuItem(MenuPath, true)]
		public static bool ToggleMenuValidate()
		{
			Menu.SetChecked(MenuPath, Enabled);
			return true;
		}

		[MenuItem(ReviewMenuPath, false, 101)]
		public static void OpenReviewWindow()
		{
			RegressionReviewWindow.OpenAndFocus();
		}

		private static void OnPlayModeStateChanged(PlayModeStateChange state)
		{
			if (state == PlayModeStateChange.EnteredPlayMode)
			{
				_activeSessionId = "";
				ProcessedRecorders.Clear();
				ConsumedPerSpec.Clear();
				SequenceTrackers.Clear();
				PhaseEdgeTrackers.Clear();
				Cooldowns.Clear();
				ErrorTimestamps.Clear();
				_lastShopSnapshot = null;
			}
			if (state == PlayModeStateChange.ExitingPlayMode)
			{
				// Never run Python here; just stop observing and flush local JSON caches.
				DetachLogHandler();
				RegressionReviewStore.Save(RegressionVerdictWriter.QueueSnapshot());
			}
			if (state == PlayModeStateChange.EnteredEditMode)
			{
				_wasInPlay = true;
				_exitEditModeFrameCount = 0;
			}
		}

		private static void OnUpdate()
		{
			double now = EditorApplication.timeSinceStartup;
			if (EditorApplication.isPlaying && !EditorApplication.isCompiling && Enabled)
			{
				_wasInPlay = true;
				SessionState.SetBool("OneDeck.RegressionProbeHub.WasInPlay", true);
				if (string.IsNullOrEmpty(_activeSessionId))
				{
					_activeSessionId = "play-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
					SessionState.SetString(SessionStateSessionIdKey, _activeSessionId);
					RegressionReviewStore.SessionId = _activeSessionId;
				}
				AttachLogHandler();
				if (now >= _nextScanTime)
				{
					_nextScanTime = now + 0.15;
					ObserveFrameHealth(now);
					RunObservationTick(now);
				}
			}
			else if (!EditorApplication.isPlaying && !EditorApplication.isCompiling && _wasInPlay)
			{
				DetachLogHandler();
				_exitEditModeFrameCount++;
				if (_exitEditModeFrameCount >= 3)
				{
					_wasInPlay = false;
					SessionState.SetBool("OneDeck.RegressionProbeHub.WasInPlay", false);
					ExitPostPlayCleanup();
				}
			}
		}

		private static void ExitPostPlayCleanup()
		{
			RegressionReviewStore.EnsureLoaded();
			string finishedSession = string.IsNullOrEmpty(_activeSessionId) ? RegressionReviewStore.SessionId : _activeSessionId;
			RegressionReviewStore.Save(RegressionVerdictWriter.QueueSnapshot());
			int matchCount = RegressionReviewStore.Matches.Count(m => m.SessionId == finishedSession || string.IsNullOrEmpty(m.SessionId));
			int unsavedCount = RegressionVerdictWriter.PendingCount;
			if (Enabled && (matchCount > 0 || unsavedCount > 0))
			{
				RegressionReviewWindow.OpenAndFocus(finishedSession);
			}
			else
			{
				Debug.Log($"[REGRESSION HUB] session={finishedSession} exact_matches={matchCount}");
			}
			_activeSessionId = "";
			_lastShopSnapshot = null;
		}

		private static void AttachLogHandler()
		{
			if (_logHandlerAttached) return;
			Application.logMessageReceived += OnLogMessage;
			_logHandlerAttached = true;
		}

		private static void DetachLogHandler()
		{
			if (!_logHandlerAttached) return;
			Application.logMessageReceived -= OnLogMessage;
			_logHandlerAttached = false;
		}

		private static void OnLogMessage(string condition, string stackTrace, LogType type)
		{
			if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
			lock (ErrorTimestamps)
			{
				ErrorTimestamps.Enqueue(EditorApplication.timeSinceStartup);
				while (ErrorTimestamps.Count > 500) ErrorTimestamps.Dequeue();
			}
		}

		private static void ObserveFrameHealth(double now)
		{
			if (Time.frameCount != (int)_lastFrameCount)
			{
				_lastFrameCount = Time.frameCount;
				_lastFrameAdvanceTime = now;
			}
			else if (now - _lastFrameAdvanceTime > 3.0)
			{
				if (!RegressionReviewStore.FrameStarved)
				{
					RegressionReviewStore.FrameStarved = true;
					RegressionReviewStore.Save(RegressionVerdictWriter.QueueSnapshot());
				}
			}
		}

		private static void RunObservationTick(double now)
		{
			ShopSnapshot shop = CaptureShopSnapshot(now);
			List<EffectRecorder> live = UnityEngine.Object.FindObjectsByType<EffectRecorder>(FindObjectsSortMode.None).ToList();
			var pool = new List<RecorderSnapshot>(live.Count);
			var newlySeen = new List<RecorderSnapshot>();
			foreach (EffectRecorder rec in live)
			{
				if (rec == null) continue;
				RecorderSnapshot snap = ToSnapshot(rec, now);
				pool.Add(snap);
				if (ProcessedRecorders.Add(snap.InstanceId)) newlySeen.Add(snap);
			}
			if (ProcessedRecorders.Count > 16384) ProcessedRecorders.Clear();

			// Keep batch-sized candidate scan bounded per tick while staying well under 1 ms.
			int budget = 1200;
			foreach (ScenarioProbeSpec spec in ScenarioProbeCatalog.All)
			{
				if (--budget <= 0) break;
				try
				{
					switch (spec.Domain)
					{
						case ScenarioProbeDomain.CombatRecorder:
							ObserveRecorderSpec(spec, pool, now);
							break;
						case ScenarioProbeDomain.CombatSequence:
							ObserveSequenceSpec(spec, newlySeen, now);
							break;
						case ScenarioProbeDomain.ShopState:
							ObserveShopSpec(spec, shop, now);
							break;
						case ScenarioProbeDomain.PhaseEdge:
							ObservePhaseEdgeSpec(spec, shop, now);
							break;
					}
				}
				catch (Exception ex)
				{
					// A probe evaluation must never break Play loop or editor update.
					Debug.LogWarning($"[REGRESSION HUB] probe '{spec.Id}' tick error: {ex.Message}");
				}
			}
			_lastShopSnapshot = shop;
		}

		private static void ObserveRecorderSpec(ScenarioProbeSpec spec, List<RecorderSnapshot> pool, double now)
		{
			if (spec.Recorder == null) return;
			if (!ConsumedPerSpec.TryGetValue(spec.Id, out HashSet<int> consumed))
			{
				consumed = new HashSet<int>();
				ConsumedPerSpec[spec.Id] = consumed;
			}
			foreach (RecorderSnapshot candidate in pool)
			{
				if (consumed.Contains(candidate.InstanceId)) continue;
				if (now - candidate.FirstObservedTime > spec.WindowSeconds && candidate.FirstObservedTime > 0)
				{
					// Primary window elapsed: if no linked child ever appeared, stop holding the parent.
					if (now - candidate.FirstObservedTime > spec.WindowSeconds + 10.0) consumed.Add(candidate.InstanceId);
					continue;
				}
				if (!spec.Recorder.Matches(candidate)) continue;
				RecorderSnapshot child = RecorderMatcher.FindLinkedChild(spec, candidate, pool);
				if (spec.LinkedChildRecorder != null && child == null)
				{
					// Allow a linked child from a slightly earlier tick in the same cascade only via explicit parent link;
					// keep checking on later ticks until WindowSeconds elapses.
					if (now - candidate.FirstObservedTime <= spec.WindowSeconds) continue;
				}
				if (!Cooldowns.TryAcquire(spec.Id, now, spec.CooldownSeconds))
				{
					consumed.Add(candidate.InstanceId);
					continue;
				}
				consumed.Add(candidate.InstanceId);
				RecordMatch(spec, RecorderMatcher.BuildRecorderEvidence(spec, candidate, child), now, SpecAdvisorySuffix(spec));
			}
		}

		private static void ObserveSequenceSpec(ScenarioProbeSpec spec, List<RecorderSnapshot> newlySeen, double now)
		{
			if (spec.Sequence == null || newlySeen.Count == 0) return;
			if (!SequenceTrackers.TryGetValue(spec.Id, out SequenceProbeTracker tracker))
			{
				tracker = new SequenceProbeTracker(spec.Sequence);
				SequenceTrackers[spec.Id] = tracker;
			}
			List<RecorderSnapshot> hits = tracker.Update(newlySeen, now);
			if (hits.Count == 0) return;
			if (!Cooldowns.TryAcquire(spec.Id, now, spec.CooldownSeconds)) return;
			RecorderSnapshot h = hits[0];
			RecordMatch(spec, $"Shuffle -> {h.SourceCardTypeId} '{h.EffectObjectName}' staged [{string.Join(",", h.Requests.Select(r => r.Type.ToString()).Distinct())}] within window", now, SpecAdvisorySuffix(spec));
		}

		private static void ObserveShopSpec(ScenarioProbeSpec spec, ShopSnapshot shop, double now)
		{
			if (ShopProbeEvaluator.TryMatch(spec, _lastShopSnapshot, shop, out string evidence, out string dedupeKey))
			{
				if (!Cooldowns.TryAcquire(dedupeKey, now, spec.CooldownSeconds)) return;
				RecordMatch(spec, evidence, now, SpecAdvisorySuffix(spec, shop));
			}
		}

		private static void ObservePhaseEdgeSpec(ScenarioProbeSpec spec, ShopSnapshot shop, double now)
		{
			if (!PhaseEdgeTrackers.TryGetValue(spec.Id, out PhaseEdgeTracker tracker))
			{
				tracker = new PhaseEdgeTracker();
				PhaseEdgeTrackers[spec.Id] = tracker;
			}
			if (tracker.Update(spec, shop, out string evidence) && Cooldowns.TryAcquire(spec.Id, now, spec.CooldownSeconds))
			{
				RecordMatch(spec, evidence, now, SpecAdvisorySuffix(spec));
			}
		}

		private static string SpecAdvisorySuffix(ScenarioProbeSpec spec, ShopSnapshot shop = null)
		{
			int errs;
			lock (ErrorTimestamps)
			{
				double cutoff = EditorApplication.timeSinceStartup - spec.WindowSeconds;
				while (ErrorTimestamps.Count > 0 && ErrorTimestamps.Peek() < cutoff) ErrorTimestamps.Dequeue();
				errs = ErrorTimestamps.Count;
			}
			var sb = new StringBuilder();
			sb.Append("参考(非自动判定): Window=").Append(spec.WindowSeconds).Append("s, 窗口Error/Exception=").Append(errs).Append(", frame=").Append(Time.frameCount);
			if (spec.AdvisoryKind == ProbeAdvisoryKind.ShelfDamagePlaceholder && shop != null)
			{
				int rawCount = shop.Shelf.Count(c => !string.IsNullOrEmpty(c.CardDesc) && c.CardDesc.Contains("<dmg"));
				sb.Append(", 货架残留<dmg卡数=").Append(rawCount);
			}
			return sb.ToString();
		}

		private static void RecordMatch(ScenarioProbeSpec spec, string evidence, double now, string advisory)
		{
			RegressionReviewStore.EnsureLoaded();
			RcCatalogEntry rc = RcMarkdownParser.Parse(spec.SourceRcId, ReadRcText(spec.SourceRcId), RcAssetPath(spec.SourceRcId));
			bool sandbox = OuterLoopPlayFixtures.SandboxActive;
			string origin = string.IsNullOrEmpty(_activeSessionId) ? RegressionReviewStore.SessionId : _activeSessionId;
			string sessionId = RegressionReviewStore.SessionId;
			if (MatchesEmptyOrOtherSession(RegressionReviewStore.Matches, origin)) sessionId = origin;
			string group = !string.IsNullOrEmpty(spec.Group) ? spec.Group : (string.IsNullOrEmpty(rc.Category) ? "其他" : rc.Category);
			var match = new ScenarioProbeMatch
			{
				RcId = spec.SourceRcId,
				ScenarioProbeId = spec.Id,
				Title = string.IsNullOrEmpty(rc.Title) ? spec.SourceRcId : rc.Title,
				Category = rc.Category,
				EditMode = rc.EditMode,
				Play = rc.Play,
				Group = group,
				CheckText = rc.CheckText,
				Evidence = evidence,
				Advisory = advisory + (sandbox ? " · Sandbox preset" : ""),
				SessionId = sessionId,
				OriginSessionId = origin,
				MatchTimeLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
				LastMatchTime = now,
				HitCount = 1,
				Sandbox = sandbox
			};
			RegressionReviewStore.UpsertMatch(match, RegressionVerdictWriter.QueueSnapshot());
		}

		private static bool MatchesEmptyOrOtherSession(List<ScenarioProbeMatch> matches, string origin)
		{
			return matches.Count == 0 || matches.All(m => m.SessionId != origin);
		}

		private static string RcAssetPath(string rcId)
		{
			string[] guids = AssetDatabase.FindAssets(rcId + " t:TextAsset");
			foreach (string guid in guids)
			{
				string p = AssetDatabase.GUIDToAssetPath(guid);
				if (p.EndsWith("/" + rcId + ".md", StringComparison.Ordinal)) return p;
			}
			return "Assets";
		}

		private static string ReadRcText(string rcId)
		{
			string assetPath = RcAssetPath(rcId);
			if (!assetPath.EndsWith(".md", StringComparison.Ordinal)) return "";
			try
			{
				UnityEngine.TextAsset ta = AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(assetPath);
				return ta != null ? ta.text : System.IO.File.ReadAllText(assetPath);
			}
			catch
			{
				return "";
			}
		}

		private static RecorderSnapshot ToSnapshot(EffectRecorder rec, double now)
		{
			var snap = new RecorderSnapshot
			{
				InstanceId = rec.gameObject.GetInstanceID(),
				ChainId = rec.chainID,
				SourceCardTypeId = rec.cardObject != null && rec.cardObject.GetComponent<CardScript>() != null ? rec.cardObject.GetComponent<CardScript>().cardTypeID : null,
				EffectObjectName = rec.effectObject != null ? rec.effectObject.name : "",
				SourceWasInRevealZone = rec.sourceWasInRevealZone,
				IsCostFailRecorder = rec.isCostFailRecorder,
				AnimationPlayed = rec.animationPlayed,
				FirstObservedTime = now
			};
			if (rec.effectObject != null)
			{
				foreach (EffectScript es in rec.effectObject.GetComponents<EffectScript>())
				{
					if (es != null) snap.EffectTypeNames.Add(es.GetType().Name);
				}
			}
			Transform p = rec.transform.parent;
			int guard = 0;
			while (p != null && guard++ < 32)
			{
				EffectRecorder parentRec = p.GetComponent<EffectRecorder>();
				if (parentRec != null) snap.AncestorInstanceIds.Add(parentRec.gameObject.GetInstanceID());
				p = p.parent;
			}
			foreach (AnimationRequest req in rec.animationRequests)
			{
				if (req != null) snap.Requests.Add(RequestSnapshot.FromRequest(req));
			}
			return snap;
		}

		private static ShopSnapshot CaptureShopSnapshot(double now)
		{
			var snap = new ShopSnapshot { Time = now };
			ShopManager sm = ShopManager.me;
			PhaseManager pm = sm != null && sm.phaseManager != null ? sm.phaseManager : UnityEngine.Object.FindFirstObjectByType<PhaseManager>();
			EnumStorage.GamePhase phase = EnumStorage.GamePhase.Shop;
			if (sm != null && sm.gamePhaseRef != null) phase = sm.gamePhaseRef.currentGamePhase;
			else if (pm != null && pm.currentGamePhaseRef != null) phase = pm.currentGamePhaseRef.currentGamePhase;
			snap.Phase = phase;
			snap.IsPlayingEffectAnimations = CombatManager.Me != null && CombatManager.Me.isPlayingEffectAnimations;
			if (sm != null)
			{
				snap.FreeRerollsLeft = sm.FreeRerollsLeft;
				snap.PaidRerollsThisVisit = sm.PaidRerollsThisVisit;
				snap.DeckSlotPurchases = sm.deckSlotPurchasesRef != null ? sm.deckSlotPurchasesRef.value : 0;
				snap.DeckSize = sm.deckSize != null ? sm.deckSize.value : 0;
				snap.MaxDeckSize = sm.maxDeckSize != null ? sm.maxDeckSize.value : 0;
				snap.Shelf = ToCardStates(sm.currentShopItemDeckRef != null ? sm.currentShopItemDeckRef.deck : null);
				snap.PlayerDeck = ToCardStates(sm.playerDeckRef != null ? sm.playerDeckRef.deck : null);
			}
			return snap;
		}

		private static List<ShopCardState> ToCardStates(List<GameObject> list)
		{
			var states = new List<ShopCardState>();
			if (list == null) return states;
			foreach (GameObject go in list)
			{
				if (go == null) continue;
				CardScript cs = go.GetComponent<CardScript>();
				if (cs == null) continue;
				states.Add(new ShopCardState
				{
					InstanceId = go.GetInstanceID(),
					CardTypeId = cs.cardTypeID,
					UtilityKind = cs.utilityKind.ToString(),
					IsUtilityPassive = cs.IsUtilityPassive,
					OccupiesDeckSlot = cs.occupiesDeckSlot,
					IsDeckSizeMeter = go.GetComponent<DeckSizeIncreaseEffect>() != null,
					CardDesc = cs.cardDesc ?? "",
					DisplayName = cs.GetDisplayName()
				});
			}
			return states;
		}
	}
}
