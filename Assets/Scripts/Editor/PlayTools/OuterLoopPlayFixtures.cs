using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DefaultNamespace.Managers;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	public enum OuterLoopPreset
	{
		G1_ThreePicks,
		G1_LastPick,
		G1_ZeroPacks,
		G4_Exit,
		G8_WideRow,
		G10_FixedXp5,
		Graduated_WithPicks,
		G21_MaxSlots,
		G5_SettleRerollUnlock,
		G5_SettleRerollReady,
		G5_SettleRerollLockedG4,
		G11_SrerollUpgradePack,
		G11_SrerollCapped
	}

	public sealed class OuterLoopPresetInfo
	{
		public readonly OuterLoopPreset preset;
		public readonly string name;
		public readonly int games;
		public readonly int granted;
		public readonly int purchases;
		public readonly bool allOwned;
		public readonly bool searchLongLabel;

		public OuterLoopPresetInfo(OuterLoopPreset preset, string name, int games, int granted, int purchases, bool allOwned, bool searchLongLabel)
		{
			this.preset = preset;
			this.name = name;
			this.games = games;
			this.granted = granted;
			this.purchases = purchases;
			this.allOwned = allOwned;
			this.searchLongLabel = searchLongLabel;
		}
	}

	/// <summary>
	/// Editor-only Play fixtures for the outer-loop settle matrix (plan
	/// plans/plan-outer-loop-play-matrix-tooling-2026-12-15.md). Seeds are T3/T2: they build a real
	/// session through MetaSettleService.BeginSession and re-enter through ShopManager.EnterShop,
	/// then call the same physical-spawn methods the shop-entry listener calls. They never prove
	/// the real run-end landing; that stays a T1 Play check.
	///
	/// The sandbox swaps ServerConfig.Active to an in-memory disabled clone and points every touched
	/// file seam at a temp folder before any progress/session mutation. No real mirror, outbox or
	/// run journal is written. A fresh Play session is the clean reset; End Sandbox restores the statics.
	/// </summary>
	public static class OuterLoopPlayFixtures
	{
		private static readonly OuterLoopPresetInfo[] PresetInfos =
		{
			new OuterLoopPresetInfo(OuterLoopPreset.G1_ThreePicks, "G1_ThreePicks", 1, 3, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G1_LastPick, "G1_LastPick", 1, 1, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G1_ZeroPacks, "G1_ZeroPacks", 1, 0, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G4_Exit, "G4_Exit", 4, 1, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G8_WideRow, "G8_WideRow", 8, 1, 0, false, true),
			new OuterLoopPresetInfo(OuterLoopPreset.G10_FixedXp5, "G10_FixedXp5", 10, 1, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.Graduated_WithPicks, "Graduated_WithPicks", 10, 2, 0, true, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G21_MaxSlots, "G21_MaxSlots", 21, 0, 10, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G5_SettleRerollUnlock, "G5_SettleRerollUnlock", 5, 3, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G5_SettleRerollReady, "G5_SettleRerollReady", 5, 3, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G5_SettleRerollLockedG4, "G5_SettleRerollLockedG4", 4, 3, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G11_SrerollUpgradePack, "G11_SrerollUpgradePack", 11, 2, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.G11_SrerollCapped, "G11_SrerollCapped", 11, 2, 0, false, false)
		};

		private static bool _sandboxActive;
		private static string _sandboxDir;
		private static ServerConfig _originalServerConfig;
		private static ServerConfig _sandboxServerConfig;
		private static string _previousMetaOverride;
		private static string _previousRunOverride;
		private static string _previousOpponentOverride;
		private static string _previousOutboxOverride;
		// Seeding writes live scene SOs (G and both meter counters); exiting Play does not revert
		// runtime asset edits, so keep their pre-seed values until the sandbox is restored.
		private static bool _sceneIntsCaptured;
		private static IntSO _savedConcludedRuns;
		private static int _savedConcludedRunsValue;
		private static IntSO _savedSessionNum;
		private static int _savedSessionNumValue;
		private static IntSO _savedDeckSlotPurchases;
		private static int _savedDeckSlotPurchasesValue;
		private static IntSO _savedUpgradeSlotPurchases;
		private static int _savedUpgradeSlotPurchasesValue;

		public static bool SandboxActive { get { return _sandboxActive; } }
		public static string SandboxDir { get { return _sandboxDir; } }
		public static string LastPresetName { get; private set; } = "";
		public static int LastSeedUsed { get; private set; }
		public static string LastSummary { get; private set; } = "";
		public static OuterLoopPresetInfo[] Presets { get { return PresetInfos; } }

		[InitializeOnLoadMethod]
		private static void InstallPlayModeHook()
		{
			EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
			EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
		}

		private static void OnPlayModeStateChanged(PlayModeStateChange change)
		{
			if (change == PlayModeStateChange.ExitingPlayMode) RestoreSandbox();
		}

		public static OuterLoopPresetInfo Info(OuterLoopPreset preset)
		{
			for (int i = 0; i < PresetInfos.Length; i++)
				if (PresetInfos[i].preset == preset) return PresetInfos[i];
			throw new ArgumentOutOfRangeException("preset");
		}

		/// <summary>
		/// Highest games rung whose fixed unlocks the preset pre-obtains as its baseline. Every preset
		/// pre-obtains Due(games) except G5_SettleRerollUnlock, which stops at G4 so fixed_g5_settle_reroll
		/// stays due and unpresented tiles ride the first reveal (the button appears only after flipping it).
		/// </summary>
		public static int PreobtainThroughGame(OuterLoopPreset preset, int games)
		{
			return preset == OuterLoopPreset.G5_SettleRerollUnlock ? 4 : games;
		}

		/// <summary>
		/// Preset-specific starting progress applied before Replace/BeginSession. G11_SrerollCapped
		/// fills sreroll to its roster cap so the capped-drop rule (no 转运 pack, claim-time guard) is
		/// exercised live.
		/// </summary>
		public static void ApplyPresetProgress(OuterLoopPreset preset, MetaProgress progress, MetaConfigSO cfg)
		{
			if (preset != OuterLoopPreset.G11_SrerollCapped || progress == null) return;
			int cap = cfg != null ? cfg.RosterCap("sreroll") : 0;
			if (cap <= 0) return;
			while (progress.MetaTier("sreroll") < cap) progress.AddMetaTier("sreroll");
		}

		/// <summary>
		/// Deterministic roster ids (roster order) that are neither "sreroll" nor already at cap.
		/// Used to build upgrade-pack rows that survive claim-time cap guards.
		/// </summary>
		public static List<string> UncappedNonSrerollIds(MetaProgress progress, MetaConfigSO cfg, int count)
		{
			var ids = new List<string>();
			if (progress == null || cfg == null || cfg.roster == null || count <= 0) return ids;
			for (int i = 0; i < cfg.roster.Length && ids.Count < count; i++)
			{
				MetaRosterEntry entry = cfg.roster[i];
				if (entry == null || string.IsNullOrEmpty(entry.id) || entry.id == "sreroll") continue;
				if (progress.MetaTier(entry.id) >= entry.cap) continue;
				ids.Add(entry.id);
			}
			return ids;
		}

		/// <summary>
		/// Overwrites a session row with deterministic offers (sandbox only). Returns true when the
		/// session was mutated and the caller must persist it so the sandbox mirror matches memory.
		/// </summary>
		public static bool ApplyPresetSessionCustomization(OuterLoopPreset preset, MetaProgress progress,
			MetaSettleSession session, MetaConfigSO cfg)
		{
			if (session == null || session.Picks.Count == 0) return false;
			switch (preset)
			{
				case OuterLoopPreset.G10_FixedXp5:
					// Row width at G10 is rowWidthWide (4) once fixed_g8_row_width is obtained; the old
					// 5th slot was the fixed xp pack, which is now a fixed tile (pre-obtained above).
					// Seed one deterministic single-card 升级 pack in the 4-wide row for OLM-6b/OLR-2d.
					FillRow(session.Picks[0].Row,
						new MetaOffer { Kind = MetaOfferKind.Meta, MetaIds = new List<string> { "dir" } },
						new MetaOffer { Kind = MetaOfferKind.Mixed },
						new MetaOffer { Kind = MetaOfferKind.Mixed },
						new MetaOffer { Kind = MetaOfferKind.Mixed });
					return true;
				case OuterLoopPreset.G11_SrerollUpgradePack:
					// Pick 1: two 升级 packs pre-rolled with 转运; the second pack tests the live ClaimPick
					// roster-cap guard (sreroll is already at cap 1 after the first claim, so it grants
					// only the partner id and the tier must not exceed cap).
					FillRow(session.Picks[0].Row,
						new MetaOffer { Kind = MetaOfferKind.Meta, MetaIds = new List<string> { "sreroll", "xp" } },
						new MetaOffer { Kind = MetaOfferKind.Meta, MetaIds = new List<string> { "sreroll", "hp" } },
						new MetaOffer { Kind = MetaOfferKind.Mixed },
						new MetaOffer { Kind = MetaOfferKind.Mixed });
					if (session.Picks.Count > 1)
					{
						// Literal "funds" (tier 0) rather than a roster-derived partner: the first pack
						// already pushes xp to its cap, so the second claim must still grant its partner
						// while sreroll (at cap 1) is refused by the live ClaimPick guard.
						FillRow(session.Picks[1].Row,
							new MetaOffer
							{
								Kind = MetaOfferKind.Meta,
								MetaIds = new List<string> { "sreroll", "funds" }
							},
							new MetaOffer { Kind = MetaOfferKind.Mixed },
							new MetaOffer { Kind = MetaOfferKind.Mixed },
							new MetaOffer { Kind = MetaOfferKind.Mixed });
					}
					return true;
				case OuterLoopPreset.G11_SrerollCapped:
					// sreroll is already at cap before the session rolls, so it can never be drawn into
					// a pack. Seed one deterministic 升级 pack from uncapped non-sreroll roster ids.
					var ids = UncappedNonSrerollIds(progress, cfg, 2);
					session.Picks[0].Row.Clear();
					if (ids.Count > 0)
						session.Picks[0].Row.Add(new MetaOffer { Kind = MetaOfferKind.Meta, MetaIds = ids });
					session.Picks[0].Row.Add(new MetaOffer { Kind = MetaOfferKind.Mixed });
					session.Picks[0].Row.Add(new MetaOffer { Kind = MetaOfferKind.Mixed });
					session.Picks[0].Row.Add(new MetaOffer { Kind = MetaOfferKind.Mixed });
					return true;
				default:
					return false;
			}
		}

		private static void FillRow(List<MetaOffer> row, params MetaOffer[] offers)
		{
			row.Clear();
			for (int i = 0; i < offers.Length; i++) row.Add(offers[i]);
		}

		public static bool CanSeed(out string reason)
		{
			if (!EditorApplication.isPlaying)
			{
				reason = "not in Play Mode";
				return false;
			}
			if (ShopSettleMode.Active)
			{
				reason = "ShopSettleMode is already active";
				return false;
			}
			PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
			ShopManager shop = ShopManager.me;
			if (phase == null || shop == null || ShopUXManager.Instance == null)
			{
				reason = "missing PhaseManager / ShopManager / ShopUXManager";
				return false;
			}
			if (phase.currentGamePhaseRef == null || phase.currentGamePhaseRef.Value() != EnumStorage.GamePhase.Shop)
			{
				reason = "not in the Shop phase";
				return false;
			}
			if (phase.metaConfig == null)
			{
				reason = "PhaseManager.metaConfig is null";
				return false;
			}
			PhaseTransitionConfigSO cfg = PhaseTransitionConfigSO.Me;
			if (cfg == null || !cfg.settleModeEnabled)
			{
				reason = "PhaseTransitionConfigSO.settleModeEnabled is off";
				return false;
			}
			if (!PhaseTransitionDriver.Available)
			{
				reason = "PhaseTransitionDriver.Available is false (transition bypass: disabled/batch/seed/null visuals)";
				return false;
			}
			reason = "";
			return true;
		}

		/// <summary>
		/// Builds a fresh progress/session for the preset and enters the settle visit. seed = 0 picks
		/// a default seed (G8_WideRow searches 1..64 for the longest rolled kind label and records it).
		/// includeUtilityPassive adds one slot-free utility passive to the live deck so the row-9
		/// Upgrades-panel sell lock has a target; ResetRun restores the default deck on exit.
		/// </summary>
		public static bool Seed(OuterLoopPreset preset, int seed = 0, bool includeUtilityPassive = false)
		{
			string reason;
			if (!CanSeed(out reason))
			{
				Debug.LogWarning("[OUTERLOOP SEED FAIL] " + preset + " - " + reason);
				return false;
			}

			try
			{
				EnsureSandbox();
				PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
				ShopManager shop = ShopManager.me;
				OuterLoopPresetInfo info = Info(preset);
				CaptureSceneInts(phase, shop);
				MetaConfigSO cfg = phase.metaConfig;
				List<MetaCardRef> pool = MetaPoolProvider.Build(shop.shopPoolRef);
				if (pool == null || pool.Count == 0)
				{
					Debug.LogWarning("[OUTERLOOP SEED FAIL] " + preset + " - MetaPoolProvider.Build returned an empty pool");
					return false;
				}

				if (includeUtilityPassive) EnsureUtilityPassive(shop);

				var progress = new MetaProgress();
				if (info.allOwned)
				{
					for (int i = 0; i < pool.Count; i++) progress.owned.Add(pool[i].TypeID);
				}
				// Slot grants, ceilings and row width read OBTAINED fixedUnlocks, never numeric G.
				// Pre-obtaining the tiles already due at G gives the preset's intended baseline
				// (and leaves FixedUnlockIds empty so pack-only cases don't gain extra fixed tiles).
				List<MetaFixedUnlockDef> dueAtSeed = MetaFixedUnlockCatalog.Due(PreobtainThroughGame(preset, info.games), progress.fixedUnlocks);
				for (int i = 0; i < dueAtSeed.Count; i++)
				{
					// Same application as MetaSettleService's obtain seam (which is internal to Assembly-CSharp).
					progress.fixedUnlocks.Add(dueAtSeed[i].Id);
					if (dueAtSeed[i].Id == MetaFixedUnlockCatalog.XpGainId && progress.MetaTier("xp") < 1)
						progress.AddMetaTier("xp");
				}
				ApplyPresetProgress(preset, progress, cfg);
				MetaProgressStore.Replace(progress);

				int chosenSeed = ChooseSeed(info, progress, pool, cfg, seed);
				MetaSettleSession session = MetaSettleService.BeginSession(progress, pool, cfg, info.games,
					new System.Random(chosenSeed), progress.picksGranted + 1, info.granted, 0f);

				if (ApplyPresetSessionCustomization(preset, progress, session, cfg)) MetaProgressStore.Save();

				if (phase.concludedRuns != null) phase.concludedRuns.value = info.games;
				if (phase.sessionNum != null) phase.sessionNum.value = 0;
				OuterLoopPlayReflection.SetField(phase, "_isRunEnded", true);
				if (shop.deckSlotPurchasesRef != null) shop.deckSlotPurchasesRef.value = info.purchases;
				if (shop.upgradeSlotPurchasesRef != null) shop.upgradeSlotPurchasesRef.value = info.purchases;

				// Probes capture synchronously at rest, so the fixture's settle visit skips the entry
				// animation for exactly this EnterShop call without leaking the shared SO edit.
				PhaseTransitionConfigSO transitionCfg = PhaseTransitionConfigSO.Me;
				bool entryXpAnimWas = transitionCfg.settleEntryXpAnim;
				transitionCfg.settleEntryXpAnim = false;
				try { shop.EnterShop(); }
				finally { transitionCfg.settleEntryXpAnim = entryXpAnimWas; }
				ShopUXManager ux = ShopUXManager.Instance;
				ux.InstantiatePlayerDeckPhysCards();
				ux.InstantiateShopPhysCards();

				if (!ShopSettleMode.Active)
				{
					Debug.LogWarning("[OUTERLOOP SEED FAIL] " + info.name + " - EnterShop did not activate ShopSettleMode");
					return false;
				}

				string row0 = RowSummary(session);
				LastPresetName = info.name;
				LastSeedUsed = chosenSeed;
				LastSummary = info.name + " G=" + info.games + " granted=" + info.granted + " seed=" + chosenSeed
					+ " purchases=" + info.purchases + " firstRow=" + row0 + " tier=T3(progress/session/phase)";
				Debug.Log("[OUTERLOOP SEED] " + LastSummary);
				return true;
			}
			catch (Exception e)
			{
				Debug.LogError("[OUTERLOOP SEED FAIL] " + preset + " - " + e.GetType().Name + ": " + e.Message);
				Debug.LogException(e);
				return false;
			}
		}

		/// <summary>Leaves an active seeded settle via the production exit and waits for a fresh seed.</summary>
		public static void ForceExitForProbe()
		{
			if (ShopSettleMode.Active && ShopSettleMode.Me != null) ShopSettleMode.Me.Exit();
		}

		public static void EnsureSandbox()
		{
			if (_sandboxActive) return;
			_sandboxDir = Path.Combine(Path.GetTempPath(), "OneDeck_OuterLoopPlayTools",
				"session-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
			Directory.CreateDirectory(_sandboxDir);

			_originalServerConfig = ServerConfig.Active;
			_sandboxServerConfig = UnityEngine.Object.Instantiate(_originalServerConfig);
			_sandboxServerConfig.name = "OuterLoopPlayToolServerConfig";
			_sandboxServerConfig.hideFlags = HideFlags.DontSave;
			_sandboxServerConfig.enabled = false;
			_sandboxServerConfig.uploadMetaCommits = false;
			ServerConfig.Active = _sandboxServerConfig;

			_previousMetaOverride = MetaProgressStore.OverrideFilePathForTests;
			_previousRunOverride = RunRecorder.OverrideDirectoryForTests;
			_previousOpponentOverride = OpponentDeckCache.OverrideDirectoryForTests;
			_previousOutboxOverride = UploadOutbox.OverrideFilePathForTests;

			MetaProgressStore.OverrideFilePathForTests = Path.Combine(_sandboxDir, "meta_progress.json");
			RunRecorder.OverrideDirectoryForTests = _sandboxDir;
			OpponentDeckCache.OverrideDirectoryForTests = _sandboxDir;
			UploadOutbox.OverrideFilePathForTests = Path.Combine(_sandboxDir, "outbox.json");
			_sandboxActive = true;
			Debug.Log("[OUTERLOOP SANDBOX] temp=" + _sandboxDir + " server=disabled-clone; overrides=meta,runs,opponent-cache,outbox");
		}

		public static void RestoreSandbox()
		{
			if (!_sandboxActive) return;
			// Exit an active settle while the mirror still points at the sandbox temp file: Exit()
			// clears PendingSettlement through the saving setter, which must never reach the real
			// save. Play exit usually disposes the scene objects, so only an explicit restore hits this.
			if (ShopSettleMode.Active)
			{
				try { ForceExitForProbe(); }
				catch (Exception e) { Debug.LogWarning("[OUTERLOOP SANDBOX] settle exit during restore failed: " + e.Message); }
			}
			ServerConfig.Active = _originalServerConfig;
			RestoreMetaProgressStoreAfterSandbox(_previousMetaOverride);
			RunRecorder.OverrideDirectoryForTests = _previousRunOverride;
			OpponentDeckCache.OverrideDirectoryForTests = _previousOpponentOverride;
			UploadOutbox.OverrideFilePathForTests = _previousOutboxOverride;
			if (_sandboxServerConfig != null) UnityEngine.Object.DestroyImmediate(_sandboxServerConfig);
			RestoreSceneInt(ref _savedConcludedRuns, _savedConcludedRunsValue);
			RestoreSceneInt(ref _savedSessionNum, _savedSessionNumValue);
			RestoreSceneInt(ref _savedDeckSlotPurchases, _savedDeckSlotPurchasesValue);
			RestoreSceneInt(ref _savedUpgradeSlotPurchases, _savedUpgradeSlotPurchasesValue);
			_savedConcludedRunsValue = 0;
			_savedSessionNumValue = 0;
			_savedDeckSlotPurchasesValue = 0;
			_savedUpgradeSlotPurchasesValue = 0;
			_sceneIntsCaptured = false;
			_sandboxServerConfig = null;
			_originalServerConfig = null;
			_sandboxActive = false;
			Debug.Log("[OUTERLOOP SANDBOX] restored");
		}

		/// <summary>
		/// Restores the meta mirror after a sandbox: clears the in-memory progress/session while
		/// OverrideFilePathForTests still points at the temp file (ResetForTests never writes disk),
		/// then swaps the override back to the real path and reloads from disk. The reload is
		/// essential: leaving the sandbox MetaProgress in memory would let the next real Save()
		/// overwrite the player's mirror with fixture progress. Static and scene-free so EditMode
		/// tests exercise the exact production restore path.
		/// </summary>
		public static void RestoreMetaProgressStoreAfterSandbox(string previousPathOverride)
		{
			MetaProgressStore.ResetForTests();
			MetaProgressStore.OverrideFilePathForTests = previousPathOverride;
			MetaProgressStore.Load();
		}

		internal static void CaptureSceneInts(PhaseManager phase, ShopManager shop)
		{
			if (_sceneIntsCaptured) return;
			_sceneIntsCaptured = true;
			_savedConcludedRuns = phase != null ? phase.concludedRuns : null;
			_savedConcludedRunsValue = _savedConcludedRuns != null ? _savedConcludedRuns.value : 0;
			_savedSessionNum = phase != null ? phase.sessionNum : null;
			_savedSessionNumValue = _savedSessionNum != null ? _savedSessionNum.value : 0;
			_savedDeckSlotPurchases = shop != null ? shop.deckSlotPurchasesRef : null;
			_savedDeckSlotPurchasesValue = _savedDeckSlotPurchases != null ? _savedDeckSlotPurchases.value : 0;
			_savedUpgradeSlotPurchases = shop != null ? shop.upgradeSlotPurchasesRef : null;
			_savedUpgradeSlotPurchasesValue = _savedUpgradeSlotPurchases != null ? _savedUpgradeSlotPurchases.value : 0;
		}

		private static void RestoreSceneInt(ref IntSO saved, int originalValue)
		{
			if (saved != null) saved.value = originalValue;
			saved = null;
		}

		private static int ChooseSeed(OuterLoopPresetInfo info, MetaProgress progress, List<MetaCardRef> pool, MetaConfigSO cfg, int requested)
		{
			if (requested > 0 || !info.searchLongLabel) return requested > 0 ? requested : 1;
			int bestSeed = 1;
			int bestLength = -1;
			for (int candidate = 1; candidate <= 64; candidate++)
			{
				MetaSettleSession trial = MetaSettleService.BeginSession(progress, pool, cfg, info.games,
					new System.Random(candidate), progress.picksGranted + 1, info.granted, 0f);
				int longest = 0;
				if (trial.Picks.Count > 0)
				{
					for (int i = 0; i < trial.Picks[0].Row.Count; i++)
						longest = Math.Max(longest, ShopSettleMode.OfferLabel(trial.Picks[0].Row[i]).Length);
				}
				if (longest > bestLength)
				{
					bestLength = longest;
					bestSeed = candidate;
				}
				if (bestLength >= 4) break;
			}
			return bestSeed;
		}

		private static string RowSummary(MetaSettleSession session)
		{
			if (session == null || session.Picks.Count == 0) return "(no picks)";
			var sb = new StringBuilder();
			var row = session.Picks[0].Row;
			for (int i = 0; i < row.Count; i++)
			{
				if (i > 0) sb.Append('|');
				sb.Append(ShopSettleMode.OfferLabel(row[i]));
			}
			return sb.ToString();
		}

		private static void EnsureUtilityPassive(ShopManager shop)
		{
			DeckSO deck = shop.playerDeckRef;
			if (deck == null || deck.deck == null) return;
			for (int i = 0; i < deck.deck.Count; i++)
			{
				GameObject go = deck.deck[i];
				CardScript script = go != null ? go.GetComponent<CardScript>() : null;
				if (script != null && script.IsUtilityPassive) return;
			}
			DeckSO pool = shop.shopPoolRef;
			if (pool == null || pool.deck == null) return;
			for (int i = 0; i < pool.deck.Count; i++)
			{
				GameObject go = pool.deck[i];
				CardScript script = go != null ? go.GetComponent<CardScript>() : null;
				if (script != null && script.IsUtilityPassive)
				{
					deck.deck.Add(go);
					return;
				}
			}
		}
	}
}
