using System;
using System.Collections.Generic;
using TestWriteRead;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// Central panel of independent test toggles.
	/// Each toggle pushes its own flag to the target system: shuffle order override,
	/// debug enemy deck loader, combat auto-reveal, and the data recording/upload masters.
	/// </summary>
	[DefaultExecutionOrder(-10000)]
	public class TestManager : MonoBehaviour
	{
		#region SINGLETON

		public static TestManager Me;

		// Master mute for the whole duration of an editor test run, set by
		// TestManagerLogSilencer. Checked first in LogInternal so it also covers
		// fixture/rig-created instances and the Me == null ungated fallback; resets
		// on domain reload. Run-lifecycle state; do not set by hand.
		public static bool TestRunSilence;

		private void Awake()
		{
			Me = this;
			// MetaStateClient.FetchAndMerge runs from PhaseManager.OnEnable. Install a requested
			// profile here, before that fetch, or the real server state can merge over it.
			if (metaTestProfile != MetaTestProfile.Off) ApplyMetaTestProfileNow();
		}

		private void OnDestroy()
		{
			MetaTestSandbox.Restore(this);
		}

		#endregion

		[Header("Test Toggles (independent)")]
		[Tooltip("Start-card shuffle uses ShuffleOrderOverride.customOrderPrefabs instead of real shuffle.")]
		public bool overrideShuffleOrder;

		[Tooltip("Enemy deck always uses DeckSaver.debugEnemyDeck (bypasses ghost fetch and default pool).")]
		public bool useTestEnemyDeck;

		[Tooltip("Opponent ghost fetch may also return decks recorded under this player's own username. Pushed to ServerConfig.opponentsIncludeSelf.")]
		public bool includeSelfOpponentDecks;

		[Tooltip("Test mode: only fight own ghost decks. Forces ServerConfig.opponentsIncludeSelf ON (the server otherwise excludes your own decks, so no fresh ghosts would arrive) and disables the default pool fallback in DeckSaver (cache-dry = empty enemy deck). Match reports vs own decks are skipped by design (the server rejects them).")]
		public bool fightOwnGhostsOnly;

		[Tooltip("Combat auto-reveal. Uncheck to reveal cards by manual click only.")]
		public bool autoReveal;

		[Tooltip("Full-run automation: shop auto-exits into combat and the Result page auto-advances. Pushed to DeckTester.autoSpace; leave OFF for normal play.")]
		public bool autoSpace;

		[Tooltip("Combat animation speed scale pushed to CombatManager (1 = normal, 2 = double). Release default 1.")]
		[Min(0.1f)]
		public float combatAnimationSpeedScale = 1f;

		[Tooltip("Deterministic combat RNG: non-zero = every combat re-seeds RngService with this seed (bug reproduction — same seed + same decks = same combat). 0 = normal per-run random. Also settable via command line '-odseed N'.")]
		public int overrideCombatSeed;

		[Header("Outer Loop Test Helpers")]
		[Tooltip("Play-start meta progression preset. Any non-Off choice redirects the local mirror, run journal, opponent cache and upload outbox to a temp sandbox and disables server traffic for the session. Off = normal game. To reapply mid-Play, use the component context menu.")]
		public MetaTestProfile metaTestProfile = MetaTestProfile.Off;

		[Tooltip("Queue newly granted non-Common cards for the compendium unlock reveal. Only meaningful with AllCards / AllCardsAndTiers; off = silent unlocks. Leave OFF for normal play.")]
		public bool metaTestQueueUnlockReveals;

		[Tooltip("Outer-loop settle automation: auto-picks the first offer in every pick row, reveals every spread card, presses forward through the whole settlement and starts the new run. Complements autoSpace, which stops at the settle UI. Leave OFF for normal play.")]
		public bool autoSettle;

		[Header("Data Recording (local files)")]
		[Tooltip("Shop stats recording (shop_stats.json/CSV). Pushed to ShopStatsManager.enableStats.")]
		public bool recordShopStats = true;

		[Tooltip("Card win rate tracking (card_winrate.json/CSV). Pushed to CardWinRateTracker.switchOnTracking.")]
		public bool recordWinRate = true;

		[Header("Data Upload (server)")]
		[Tooltip("Master upload switch. Pushed to ServerConfig.enabled; OFF = fully offline (no uploads, no opponent ghost fetch, no registration prompt). Fine-grained per-kind switches stay on ServerConfig.asset.")]
		public bool uploadServerData = true;

		[Header("Targets")]
		[Tooltip("Optional ShuffleOrderOverride reference. Auto-resolves from CombatManager if null.")]
		[SerializeField] private ShuffleOrderOverride shuffleOrderOverride;

		[Tooltip("Optional DeckSaver reference. Auto-resolves from DeckSaver.Me if null.")]
		[SerializeField] private DeckSaver deckSaver;

		[Tooltip("Optional CombatManager reference. Auto-resolves from CombatManager.Me if null.")]
		[SerializeField] private CombatManager combatManager;

		[Tooltip("Optional DeckTester reference. Auto-resolves from DeckTester.me if null.")]
		[SerializeField] private DeckTester deckTester;

		[Tooltip("Optional ShopStatsManager reference. Auto-resolves from ShopStatsManager.Me if null.")]
		[SerializeField] private ShopStatsManager shopStatsManager;

		[Tooltip("Optional CardWinRateTracker reference. Auto-resolves from CardWinRateTracker.Me if null.")]
		[SerializeField] private CardWinRateTracker cardWinRateTracker;

		#region Log Switches

		public enum LogCategory
		{
			CombatFlow,
			InfinityDetection,
			EffectChains,
			AnimationPlayback,
			VisualSync,
			EditorTools,
			TestManager,
		DynamicDamageDisplay,
		StatusEffectDisplay,
		DamageFloater,
			ShopFlow,
			Uncategorized,
			HpDisplayDiag,
			MetaSettle,
			AbandonRun
		}

		// Defaults are all false (2026-10-02): these are Play-mode debugging state, and every
		// TestManager created by test rigs/fixtures inherits the C# defaults; with true the
		// EditMode suite flooded ~90k EffectChains console entries per run. Enable switches
		// in the Inspector when debugging; TestManagerLogSilencer mutes them for the
		// duration of every test run via TestRunSilence.
		[Header("Log Switches")]
		[Tooltip("Log combat flow messages from CombatManager and PhaseManager.")]
		public bool logCombatFlow = false;

		[Tooltip("Log infinity-defense detection messages (CombatArrangementCycleDetector arrangement-cycle trips). Kept separate from CombatFlow because a trip is rare and must be observable without opening the noisy combat-flow bucket.")]
		public bool logInfinityDetection = false;

		[Tooltip("Log effect chain messages from EffectChainManager, BuryEffect, StageEffect, ApplyStatusEffectCore, ReviveEffect, and EffectScript (attack-attribute invariant).")]
		public bool logEffectChains = false;

		[Tooltip("Log animation playback messages from RecorderAnimationPlayer and AnimationStateTracker.")]
		public bool logAnimationPlayback = false;

		[Tooltip("Log visual/deck sync messages from CombatUXManager and CardPhysObjScript.")]
		public bool logVisualSync = false;

		[Tooltip("Log editor tool messages from EnemyDeckRecorder. CardTypeIDValidator's validation output always logs directly.")]
		public bool logEditorTools = false;

		[Tooltip("Log TestManager internal messages.")]
		public bool logTestManager = false;

		[Tooltip("Log dynamic damage display messages from CardScript, HPAlterEffect, and CardPhysObjScript.")]
		public bool logDynamicDamageDisplay = false;

		[Tooltip("Log status effect display messages from CardPhysObjScript and CardScript display state.")]
		public bool logStatusEffectDisplay = false;

		[Tooltip("Log damage floater messages from DamageFloaterPresenter.")]
		public bool logDamageFloater = false;

		[Tooltip("Log shop flow messages from ShopManager, ShopUXManager, and PhaseManager shop transitions.")]
		public bool logShopFlow = false;

		[Tooltip("Log HP display diagnostics ([HpDisplayDiag]: snapshot/commit pairs, freeze watchdog, numeric display HP source changes, and attacks skipped before onHit) from CombatInfoDisplayer, HPNumericDisplayHorizontal, and AttackAnimationManager.")]
		public bool logHpDisplayDiag = false;

		[Tooltip("Log outer-loop settle messages ([MetaSettle]: run-end XP/package settle results from PhaseManager).")]
		public bool logMetaSettle = false;

		[Tooltip("Log pause-menu abandon messages ([AbandonRun]: confirmed abandon dispatch results from PhaseManager).")]
		public bool logAbandonRun = false;

		[Tooltip("Log messages whose tag is not recognized by InferCategory (new or untagged logs).")]
		public bool logUncategorized = false;

		#endregion

		private void Start()
		{
			ParseCommandLineSeed();
			ResolveReferences();
			ApplyTestToggles();
			PlayModeTrace.TestSettings(this);
		}

		[ContextMenu("Apply Meta Test Profile Now (Play Mode)")]
		private void ApplyMetaTestProfileNow()
		{
			if (!Application.isPlaying) return;
			if (metaTestProfile == MetaTestProfile.Off) MetaTestSandbox.Restore(this);
			else MetaTestSandbox.TryApply(metaTestProfile, metaTestQueueUnlockReveals, this);
		}

		/// <summary>
		/// Standalone builds: '-odseed N' sets overrideCombatSeed so bug reproduction works
		/// without the Inspector.
		/// </summary>
		private void ParseCommandLineSeed()
		{
			string[] args = Environment.GetCommandLineArgs();
			for (int i = 0; i < args.Length - 1; i++)
			{
				if (string.Equals(args[i], "-odseed", StringComparison.Ordinal) && int.TryParse(args[i + 1], out int parsed))
				{
					overrideCombatSeed = parsed;
					break;
				}
			}
		}

		private void OnValidate()
		{
			// Sync target flags immediately whenever a toggle changes in the Inspector.
			ResolveReferences();
			ApplyTestToggles();

#if UNITY_EDITOR
			if (!Application.isPlaying)
			{
				UnityEditor.EditorUtility.SetDirty(this);
				if (shuffleOrderOverride != null) UnityEditor.EditorUtility.SetDirty(shuffleOrderOverride);
				if (deckSaver != null) UnityEditor.EditorUtility.SetDirty(deckSaver);
				if (combatManager != null) UnityEditor.EditorUtility.SetDirty(combatManager);
				if (deckTester != null) UnityEditor.EditorUtility.SetDirty(deckTester);
				if (shopStatsManager != null) UnityEditor.EditorUtility.SetDirty(shopStatsManager);
				if (cardWinRateTracker != null) UnityEditor.EditorUtility.SetDirty(cardWinRateTracker);
				// Only mark the asset dirty when Active is the loaded Resources asset;
				// the in-memory fallback instance (no asset present) has nothing to persist.
				ServerConfig config = ServerConfig.Active;
				if (config != null && UnityEditor.EditorUtility.IsPersistent(config)) UnityEditor.EditorUtility.SetDirty(config);
			}
#endif
		}

		/// <summary>
		/// Push each independent test toggle to its registered target system.
		/// </summary>
		private void ApplyTestToggles()
		{
			if (shuffleOrderOverride != null)
			{
				shuffleOrderOverride.useCustomOrder = overrideShuffleOrder;
			}

			if (deckSaver != null)
			{
				deckSaver.useDebugEnemyDeck = useTestEnemyDeck;
				deckSaver.onlyGhostEnemyDeck = fightOwnGhostsOnly;
			}

			if (deckTester != null)
			{
				deckTester.autoSpace = autoSpace;
			}

			if (combatManager != null)
			{
				combatManager.autoReveal = autoReveal;
				combatManager.CombatAnimationSpeedScale = combatAnimationSpeedScale;
			}

			if (shopStatsManager != null)
			{
				shopStatsManager.enableStats = recordShopStats;
			}

			if (cardWinRateTracker != null)
			{
				cardWinRateTracker.switchOnTracking = recordWinRate;
			}

			ServerConfig serverConfig = ServerConfig.Active;
			if (serverConfig != null)
			{
				serverConfig.enabled = MetaTestSandbox.BlocksServerTraffic ? false : uploadServerData;
				serverConfig.opponentsIncludeSelf = fightOwnGhostsOnly || includeSelfOpponentDecks;
			}

			// fightOwnGhostsOnly: with randomized ghost selection, takes must be restricted to
			// own decks so foreign cache entries can never win (own pool dry = null = deck cleared).
			OpponentDeckCache.OnlyOwnDecks = fightOwnGhostsOnly;

			TestManager.Log("[TestManager] Toggles - shuffleOverride=" + (overrideShuffleOrder ? "ON" : "OFF")
				+ " testEnemyDeck=" + (useTestEnemyDeck ? "ON" : "OFF")
				+ " autoReveal=" + (autoReveal ? "ON" : "OFF")
				+ " autoSpace=" + (autoSpace ? "ON" : "OFF")
				+ " animSpeed=" + combatAnimationSpeedScale
				+ " recordData=[shop=" + (recordShopStats ? "ON" : "OFF")
				+ " winRate=" + (recordWinRate ? "ON" : "OFF") + "]"
				+ " uploadServerData=" + (uploadServerData ? "ON" : "OFF")
				+ " includeSelfOpponentDecks=" + (includeSelfOpponentDecks ? "ON" : "OFF")
				+ " fightOwnGhostsOnly=" + (fightOwnGhostsOnly ? "ON" : "OFF")
				+ " overrideCombatSeed=" + overrideCombatSeed
				+ " metaTestProfile=" + metaTestProfile
				+ " metaTestQueueUnlockReveals=" + (metaTestQueueUnlockReveals ? "ON" : "OFF")
				+ " autoSettle=" + (autoSettle ? "ON" : "OFF"));
		}

		/// <summary>
		/// Resolve target references from singletons when not assigned in the Inspector.
		/// </summary>
		private void ResolveReferences()
		{
			if (shuffleOrderOverride == null && CombatManager.Me != null)
			{
				shuffleOrderOverride = CombatManager.Me.GetComponent<ShuffleOrderOverride>();
			}

			if (deckSaver == null)
			{
				deckSaver = DeckSaver.Me;
			}

			if (combatManager == null)
			{
				combatManager = CombatManager.Me;
			}

			if (deckTester == null)
			{
				deckTester = DeckTester.me;
			}

			if (shopStatsManager == null)
			{
				shopStatsManager = ShopStatsManager.Me;
			}

			if (cardWinRateTracker == null)
			{
				cardWinRateTracker = CardWinRateTracker.Me;
			}
		}

		#region Logging API

		public static void Log(object message)
		{
			LogInternal(message, null, LogType.Log);
		}

		public static void Log(object message, UnityEngine.Object context)
		{
			LogInternal(message, context, LogType.Log);
		}

		public static void LogWarning(object message)
		{
			LogInternal(message, null, LogType.Warning);
		}

		public static void LogWarning(object message, UnityEngine.Object context)
		{
			LogInternal(message, context, LogType.Warning);
		}

		public static void LogError(object message)
		{
			LogInternal(message, null, LogType.Error);
		}

		public static void LogError(object message, UnityEngine.Object context)
		{
			LogInternal(message, context, LogType.Error);
		}

		private static void LogInternal(object message, UnityEngine.Object context, LogType logType)
		{
			// Errors and exceptions stay visible during test runs: an unexpected one must
			// still fail its test, and tests assert on load-bearing errors (e.g. the
			// chain-depth limit) via LogAssert. The flood is Log/Warning volume.
			if (TestRunSilence && logType != LogType.Error && logType != LogType.Exception)
			{
				return;
			}

			if (Me == null)
			{
				// Edit-mode / pre-Awake logs: resolve the scene instance so the switches still apply.
				Me = UnityEngine.Object.FindFirstObjectByType<TestManager>();
				if (Me == null)
				{
					ForwardToUnity(message, context, logType);
					return;
				}
			}

			LogCategory category = InferCategory(message?.ToString() ?? string.Empty);
			if (!IsEnabled(category))
			{
				return;
			}

			ForwardToUnity(message, context, logType);
		}

		private static void ForwardToUnity(object message, UnityEngine.Object context, LogType logType)
		{
			bool hasContext = context != null;
			switch (logType)
			{
				case LogType.Warning:
					if (hasContext) Debug.LogWarning(message, context);
					else Debug.LogWarning(message);
					break;
				case LogType.Error:
					if (hasContext) Debug.LogError(message, context);
					else Debug.LogError(message);
					break;
				default:
					if (hasContext) Debug.Log(message, context);
					else Debug.Log(message);
					break;
			}
		}

#if UNITY_EDITOR
		private static readonly HashSet<string> _warnedUnrecognizedTags = new HashSet<string>();
#endif

		private static LogCategory InferCategory(string message)
		{
			// [RevealZDiag] temporary reproduction instrumentation (docs/RevealZCover_Handoff.md §6).
			// Checked FIRST so every probe routes to one switch regardless of its source prefix:
			// previously the [RecorderAnimationPlayer]-prefixed probes (ZTRACE, emphasize) landed in
			// AnimationPlayback, which the scene ships OFF, so that instrumentation produced zero
			// visible lines and the emphasize path was reported as unidentified.
			if (message.Contains("[RevealZDiag]"))
			{
				return LogCategory.VisualSync;
			}
			if (message.Contains("[CombatManager]") || message.Contains("[PhaseManager]") || message.Contains("[CombatBudgetGuard]"))
			{
				return LogCategory.CombatFlow;
			}
			// Infinity-defense detection gets its own switch (plan-infinity-detection §18): a
			// detected unbounded recursion is rare and load-bearing, so it must not require
			// enabling the whole CombatFlow bucket just to be visible.
			if (message.Contains("[CombatArrangementCycleDetector]"))
			{
				return LogCategory.InfinityDetection;
			}
			// Deterministic-RNG seed / digest logs are combat flow information
			// (plans/plan-deterministic-rng-seed-2026-09-12.md).
			if (message.Contains("[Seed]"))
			{
				return LogCategory.CombatFlow;
			}
			// Phase-transition entrance instrumentation (plan-transition-entrance-and-shadow-audit
			// 2026-10-04 Part D verification round): spawn/target/viewport probes for the
			// enemy/Start-Card fly-in. Routes to VisualSync so one toggle shows all transition
			// probes (the driver itself logs nothing by default).
			if (message.Contains("[PhaseTransition]"))
			{
				return LogCategory.VisualSync;
			}
			if (message.Contains("[ShopButton]") || message.Contains("[ShopBoard]") ||
			    message.Contains("[ShopChrome]"))
			{
				return LogCategory.ShopFlow;
			}
			if (message.Contains("[EffectChainManager]") || message.Contains("[BuryEffect]") ||
			    message.Contains("[StageEffect]") || message.Contains("[ApplyStatusEffectCore]") ||
			    message.Contains("[ReviveEffect]") || message.Contains("[AttackAttribute]"))
			{
				return LogCategory.EffectChains;
			}
			if (message.Contains("[RecorderAnimationPlayer]") || message.Contains("[AnimationStateTracker]"))
			{
				return LogCategory.AnimationPlayback;
			}
			if (message.Contains("[CombatUXManager]") || message.Contains("[CardPhysObjScript]") ||
			    message.Contains("[Hover]"))
			{
				return LogCategory.VisualSync;
			}
			if (message.Contains("[EnemyDeckRecorder]") || message.Contains("[CardTypeIDValidator]"))
			{
				return LogCategory.EditorTools;
			}
			if (message.Contains("[TestManager]"))
			{
				return LogCategory.TestManager;
			}
			if (message.Contains("[DynamicDamageDisplay]"))
			{
				return LogCategory.DynamicDamageDisplay;
			}
			if (message.Contains("[StatusEffectDisplay]") || message.Contains("[TagDisplay]"))
			{
				return LogCategory.StatusEffectDisplay;
			}
			if (message.Contains("[DamageFloater]"))
			{
				return LogCategory.DamageFloater;
			}
			if (message.Contains("[HpDisplayDiag]"))
			{
				return LogCategory.HpDisplayDiag;
			}
			if (message.Contains("[MetaSettle]"))
			{
				return LogCategory.MetaSettle;
			}
			if (message.Contains("[AbandonRun]"))
			{
				return LogCategory.AbandonRun;
			}
			WarnUnrecognizedTag(message);
			return LogCategory.Uncategorized;
		}

		/// <summary>
		/// Editor-only tripwire: warn once per unrecognized [Tag] prefix so new logs
		/// cannot silently fall into the Uncategorized bucket.
		/// </summary>
		private static void WarnUnrecognizedTag(string message)
		{
#if UNITY_EDITOR
			int open = message.IndexOf('[');
			if (open < 0) return;
			int close = message.IndexOf(']', open + 1);
			if (close < 0) return;
			string tag = message.Substring(open + 1, close - open - 1);
			if (!_warnedUnrecognizedTags.Add(tag)) return;
			Debug.LogWarning("TestManager: unrecognized log tag '[" + tag + "]' routed to Uncategorized — add it to InferCategory if it should have its own switch.");
#endif
		}

		private static bool IsEnabled(LogCategory category)
		{
			switch (category)
			{
				case LogCategory.CombatFlow: return Me.logCombatFlow;
				case LogCategory.InfinityDetection: return Me.logInfinityDetection;
				case LogCategory.EffectChains: return Me.logEffectChains;
				case LogCategory.AnimationPlayback: return Me.logAnimationPlayback;
				case LogCategory.VisualSync: return Me.logVisualSync;
				case LogCategory.EditorTools: return Me.logEditorTools;
				case LogCategory.TestManager: return Me.logTestManager;
				case LogCategory.DynamicDamageDisplay: return Me.logDynamicDamageDisplay;
				case LogCategory.StatusEffectDisplay: return Me.logStatusEffectDisplay;
				case LogCategory.DamageFloater: return Me.logDamageFloater;
				case LogCategory.ShopFlow: return Me.logShopFlow;
				case LogCategory.Uncategorized: return Me.logUncategorized;
				case LogCategory.HpDisplayDiag: return Me.logHpDisplayDiag;
				case LogCategory.MetaSettle: return Me.logMetaSettle;
				case LogCategory.AbandonRun: return Me.logAbandonRun;
				default: return true;
			}
		}

		#endregion
	}
}
