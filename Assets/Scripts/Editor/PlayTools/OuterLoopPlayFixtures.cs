using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DefaultNamespace.Managers;
using DG.Tweening;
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
		G11_SrerollCapped,
		SelfPickG5_PendingU,
		SelfPickG7_BothPending,
		SelfPickG7_UpgradeOnlyPending,
		SelfPickG9_UR_SparseOwned,
		SelfPickGiftG5_Due,
		SelfPickGiftG7_Due,
		SelfPickGiftG9_NoGift
	}

	/// <summary>
	/// Value snapshot of the four self-pick PlayerPrefs keys. PlayerPrefs is machine-global and is
	/// not covered by the meta-progress temp-file override, so restoring it (including DeleteKey for
	/// keys that were absent) is required to leave no fixture state behind.
	/// </summary>
	public sealed class SelfPickPrefsSnapshot
	{
		public const string DefaultDeckKey = "OneDeck.SelfPick.DeckState";
		public const string DefaultUpgradeKey = "OneDeck.SelfPick.UpgradeState";
		public const string DefaultRareKey = "OneDeck.SelfPick.DeckIncludesRare";
		public const string DefaultInitializedKey = "OneDeck.SelfPick.Initialized";

		private readonly string _deckKey;
		private readonly string _upgradeKey;
		private readonly string _rareKey;
		private readonly string _initializedKey;

		public bool HadDeck { get; private set; }
		public bool HadUpgrade { get; private set; }
		public bool HadRare { get; private set; }
		public bool HadInitialized { get; private set; }
		public int Deck { get; private set; }
		public int Upgrade { get; private set; }
		public int Rare { get; private set; }
		public int Initialized { get; private set; }

		public SelfPickPrefsSnapshot(string deckKey = DefaultDeckKey, string upgradeKey = DefaultUpgradeKey,
			string rareKey = DefaultRareKey, string initializedKey = DefaultInitializedKey)
		{
			_deckKey = deckKey;
			_upgradeKey = upgradeKey;
			_rareKey = rareKey;
			_initializedKey = initializedKey;
		}

		public void Capture(Func<string, bool> hasKey, Func<string, int> getInt)
		{
			HadDeck = hasKey(_deckKey);
			Deck = HadDeck ? getInt(_deckKey) : 0;
			HadUpgrade = hasKey(_upgradeKey);
			Upgrade = HadUpgrade ? getInt(_upgradeKey) : 0;
			HadRare = hasKey(_rareKey);
			Rare = HadRare ? getInt(_rareKey) : 0;
			HadInitialized = hasKey(_initializedKey);
			Initialized = HadInitialized ? getInt(_initializedKey) : 0;
		}

		public void Apply(Action<string, int> setInt, Action<string> deleteKey, Action save)
		{
			ApplyOne(_deckKey, HadDeck, Deck, setInt, deleteKey);
			ApplyOne(_upgradeKey, HadUpgrade, Upgrade, setInt, deleteKey);
			ApplyOne(_rareKey, HadRare, Rare, setInt, deleteKey);
			ApplyOne(_initializedKey, HadInitialized, Initialized, setInt, deleteKey);
			if (save != null) save();
		}

		public void CaptureFromPlayerPrefs()
		{
			Capture(PlayerPrefs.HasKey, (key) => PlayerPrefs.GetInt(key, 0));
		}

		public void ApplyToPlayerPrefs()
		{
			Apply(PlayerPrefs.SetInt, PlayerPrefs.DeleteKey, PlayerPrefs.Save);
		}

		private static void ApplyOne(string key, bool had, int value,
			Action<string, int> setInt, Action<string> deleteKey)
		{
			if (had) setInt(key, value);
			else deleteKey(key);
		}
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
			new OuterLoopPresetInfo(OuterLoopPreset.G11_SrerollCapped, "G11_SrerollCapped", 11, 2, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.SelfPickG5_PendingU, "SelfPickG5_PendingU", 5, 0, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.SelfPickG7_BothPending, "SelfPickG7_BothPending", 7, 0, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.SelfPickG7_UpgradeOnlyPending, "SelfPickG7_UpgradeOnlyPending", 7, 0, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.SelfPickG9_UR_SparseOwned, "SelfPickG9_UR_SparseOwned", 9, 0, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.SelfPickGiftG5_Due, "SelfPickGiftG5_Due", 5, 3, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.SelfPickGiftG7_Due, "SelfPickGiftG7_Due", 7, 2, 0, false, false),
			new OuterLoopPresetInfo(OuterLoopPreset.SelfPickGiftG9_NoGift, "SelfPickGiftG9_NoGift", 9, 1, 0, false, false)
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
		private static bool _selfPickPrefsCaptured;
		private static bool _shopStateCaptured;
		private static SelfPickPrefsSnapshot _selfPickPrefsSnapshot;
		private static IntSO _savedPurse;
		private static int _savedPurseValue;
		private static IntSO _savedDeckSize;
		private static int _savedDeckSizeValue;
		private static IntSO _savedUpgradeCap;
		private static int _savedUpgradeCapValue;
		private static DeckSO _savedPlayerDeckRef;
		private static List<GameObject> _savedPlayerDeckList;
		private static List<string> _savedUnlockNoticeIds;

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
			switch (preset)
			{
				case OuterLoopPreset.G5_SettleRerollUnlock:
				case OuterLoopPreset.SelfPickGiftG5_Due:
					return 4;
				case OuterLoopPreset.SelfPickGiftG7_Due:
					return 6;
				case OuterLoopPreset.SelfPickGiftG9_NoGift:
					return 8;
				default:
					return games;
			}
		}

		public static bool IsSession0SelfPickPreset(OuterLoopPreset preset)
		{
			return preset == OuterLoopPreset.SelfPickG5_PendingU
				|| preset == OuterLoopPreset.SelfPickG7_BothPending
				|| preset == OuterLoopPreset.SelfPickG7_UpgradeOnlyPending
				|| preset == OuterLoopPreset.SelfPickG9_UR_SparseOwned;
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
			if (PhaseTransitionDriver.IsTransitioning)
			{
				reason = "PhaseTransitionDriver is transitioning";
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
			return SeedInternal(preset, seed, includeUtilityPassive, null);
		}

		private static bool SeedInternal(OuterLoopPreset preset, int seed, bool includeUtilityPassive,
			HashSet<string> extraOwnedBeforeSession)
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
				CaptureSelfPickSandboxState(shop);
				// Re-seeding from a live settle must exit through the production settle exit first so
				// its gate/chrome ownership, pending mirror and run-reset hooks are unwound cleanly.
				ForceExitForProbe();
				CleanupSelfPickTransientState();

				MetaConfigSO cfg = phase.metaConfig;
				List<MetaCardRef> pool = MetaPoolProvider.Build(shop.shopPoolRef);
				if (pool == null || pool.Count == 0)
				{
					Debug.LogWarning("[OUTERLOOP SEED FAIL] " + preset + " - MetaPoolProvider.Build returned an empty pool");
					return false;
				}

				if (includeUtilityPassive) EnsureUtilityPassive(shop);

				var progress = new MetaProgress();
				if (shop.playerDeckRef != null) shop.playerDeckRef.ResetToDefault();
				if (IsSession0SelfPickPreset(preset))
					return SeedSession0SelfPick(preset, seed, phase, shop, info, pool, cfg, includeUtilityPassive);

				if (info.allOwned)
				{
					for (int i = 0; i < pool.Count; i++) progress.owned.Add(pool[i].TypeID);
				}
				if (extraOwnedBeforeSession != null)
				{
					foreach (string id in extraOwnedBeforeSession)
						if (!string.IsNullOrEmpty(id) && !progress.owned.Contains(id)) progress.owned.Add(id);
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
					new System.Random(chosenSeed), progress.picksGranted + 1, info.granted, 0f,
					shop.shopPoolRef != null ? shop.shopPoolRef.deck : null);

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

		private static bool SeedSession0SelfPick(OuterLoopPreset preset, int seed, PhaseManager phase,
			ShopManager shop, OuterLoopPresetInfo info, List<MetaCardRef> pool, MetaConfigSO cfg,
			bool includeUtilityPassive)
		{
			if (shop.playerDeckRef != null) shop.playerDeckRef.ResetToDefault();
			if (includeUtilityPassive) EnsureUtilityPassive(shop);
			if (shop.purse != null) shop.purse.value = Mathf.Max(shop.purse.value, 20);
			if (shop.deckSize != null && _shopStateCaptured && shop.deckSize == _savedDeckSize)
				shop.deckSize.value = _savedDeckSizeValue;
			if (shop.upgradeCap != null && _shopStateCaptured && shop.upgradeCap == _savedUpgradeCap)
				shop.upgradeCap.value = _savedUpgradeCapValue;

			List<GameObject> poolDeck = shop.shopPoolRef != null ? shop.shopPoolRef.deck : null;
			List<string> aUncommon = CandidateTypeIds(poolDeck, true, false);
			List<string> aRare = CandidateTypeIds(poolDeck, false, true);
			List<string> bUncommon = UpgradeCandidateTypeIds(poolDeck);
			if (aUncommon.Count < 2)
			{
				Debug.LogWarning("[OUTERLOOP SEED FAIL] " + info.name + " - fewer than 2 A-class Uncommon passives in shopPoolRef");
				return false;
			}

			var unlocks = new List<string>();
			int preObtainRung = preset == OuterLoopPreset.SelfPickG5_PendingU ? 4 : info.games;
			List<MetaFixedUnlockDef> due = MetaFixedUnlockCatalog.Due(preObtainRung, null);
			for (int i = 0; i < due.Count; i++) unlocks.Add(due[i].Id);
			if (!unlocks.Contains(MetaFixedUnlockCatalog.SelfPickDeckG5Id))
				unlocks.Add(MetaFixedUnlockCatalog.SelfPickDeckG5Id);

			var owned = new HashSet<string>(StringComparer.Ordinal);
			int ownedUCount = preset == OuterLoopPreset.SelfPickG5_PendingU ? 3 : 3;
			for (int i = 0; i < Mathf.Min(ownedUCount, aUncommon.Count); i++) owned.Add(aUncommon[i]);

			ShopSelfPickTrack preCompleteTrack = ShopSelfPickTrack.Upgrade;
			bool preComplete = false;
			switch (preset)
			{
				case OuterLoopPreset.SelfPickG5_PendingU:
					break;
				case OuterLoopPreset.SelfPickG7_BothPending:
					if (!unlocks.Contains(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id))
						unlocks.Add(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id);
					// Leave some B-class U unowned so the Upgrade picker also shows locked shadows.
					for (int i = 0; i < Mathf.Min(2, bUncommon.Count); i++) owned.Add(bUncommon[i]);
					break;
				case OuterLoopPreset.SelfPickG7_UpgradeOnlyPending:
					if (!unlocks.Contains(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id))
						unlocks.Add(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id);
					for (int i = 0; i < bUncommon.Count; i++)
					{
						// Pre-complete Deck consumes the first owned A-class U; keep at least one
						// owned B-class U for confirmation and one unowned B-class U as a shadow.
						if (i < 2) owned.Add(bUncommon[i]);
					}
					preComplete = true;
					preCompleteTrack = ShopSelfPickTrack.Deck;
					break;
				case OuterLoopPreset.SelfPickG9_UR_SparseOwned:
					if (!unlocks.Contains(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id))
						unlocks.Add(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id);
					if (!unlocks.Contains(MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id))
						unlocks.Add(MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id);
					for (int i = 0; i < Mathf.Min(2, aRare.Count); i++) owned.Add(aRare[i]);
					for (int i = 0; i < Mathf.Min(2, bUncommon.Count); i++) owned.Add(bUncommon[i]);
					preComplete = true;
					preCompleteTrack = ShopSelfPickTrack.Upgrade;
					break;
			}

			// G9 with the G7 rung pre-obtained would leave no Upgrade lock in preset 14; presets 14/15/16
			// all intentionally hold G7, while G5 (13) must NOT hold G7 or G9.
			if (preset == OuterLoopPreset.SelfPickG5_PendingU)
			{
				unlocks.Remove(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id);
				unlocks.Remove(MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id);
			}

			var progress = new MetaProgress();
			foreach (string ownedId in owned) progress.owned.Add(ownedId);
			for (int i = 0; i < due.Count; i++)
			{
				if (!progress.fixedUnlocks.Contains(due[i].Id)) progress.fixedUnlocks.Add(due[i].Id);
				if (due[i].Id == MetaFixedUnlockCatalog.XpGainId && progress.MetaTier("xp") < 1)
					progress.AddMetaTier("xp");
			}
			for (int i = 0; i < unlocks.Count; i++)
				if (!progress.fixedUnlocks.Contains(unlocks[i])) progress.fixedUnlocks.Add(unlocks[i]);
			ApplyPresetProgress(preset, progress, cfg);
			MetaProgressStore.Replace(progress);
			MetaProgressStore.PendingSettlement = null;

			int chosenSeed = seed != 0 ? seed : info.games;
			if (phase.sessionNum != null) phase.sessionNum.value = 0;
			if (phase.concludedRuns != null) phase.concludedRuns.value = info.games;
			OuterLoopPlayReflection.SetField(phase, "_isRunEnded", true);
			if (shop.deckSlotPurchasesRef != null) shop.deckSlotPurchasesRef.value = info.purchases;
			if (shop.upgradeSlotPurchasesRef != null) shop.upgradeSlotPurchasesRef.value = info.purchases;

			// Set the Pending tracks BEFORE EnterShop so FillStarterDeckAtNewRunStart sizes the
			// ZOMBIE starter fill with StarterDeckTargetSlots (deckSize - 1 when Deck is not Inactive).
			ShopSelfPickRunState state = ShopSelfPickRunState.CreateForRun(unlocks);
			ShopSelfPickService.OverrideForTests(state);

			PhaseTransitionConfigSO transitionCfg = PhaseTransitionConfigSO.Me;
			bool prevEntry = transitionCfg != null && transitionCfg.settleEntryXpAnim;
			if (transitionCfg != null) transitionCfg.settleEntryXpAnim = false;
			try
			{
				if (shop.playerDeckRef != null) shop.playerDeckRef.ResetToDefault();
				shop.EnterShop();
			}
			finally { if (transitionCfg != null) transitionCfg.settleEntryXpAnim = prevEntry; }

			MetaProgressStore.PendingSettlement = null;
			if (ShopSettleMode.Active)
			{
				Debug.LogWarning("[OUTERLOOP SEED FAIL] " + info.name + " - Session-0 EnterShop unexpectedly activated ShopSettleMode");
				return false;
			}

			ShopUXManager ux = ShopUXManager.Instance;
			if (ux != null)
			{
				ux.InstantiatePlayerDeckPhysCards();
				ux.InstantiateShopPhysCards();
				ux.RefreshSelfPickSlotUI();
			}

			if (preComplete)
			{
				string grantedId = CompleteTrackViaSeam(preCompleteTrack);
				if (grantedId == null) return false;
				MetaProgressStore.Save();
			}
			MetaProgressStore.PendingSettlement = null;
			if (ux != null) ux.RefreshSelfPickSlotUI();

			LastPresetName = info.name;
			LastSeedUsed = chosenSeed;
			LastSummary = info.name + " G0 self-pick deck=" + ShopSelfPickService.GetState(ShopSelfPickTrack.Deck)
				+ " upgrade=" + ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade)
				+ (preComplete ? " preCompletedBySeam=" + preCompleteTrack : "")
				+ " seed=" + chosenSeed;
			Debug.Log("[OUTERLOOP SEED] " + LastSummary);
			return true;
		}

		/// <summary>
		/// Probe seam (not a preset): preset 13 base with its Deck track completed synchronously via
		/// MarkCompleted + GrantSelfPickedCardToDeck for the first Ordinal owned A-class U candidate.
		/// </summary>
		public static bool SeedSelfPickCompletedOrdinary(int seed = 0)
		{
			if (!Seed(OuterLoopPreset.SelfPickG5_PendingU, seed, false)) return false;
			string id = CompleteTrackViaSeam(ShopSelfPickTrack.Deck);
			if (id == null) return false;
			MetaProgressStore.Save();
			LastSummary += " | completedOrdinary=" + id;
			return true;
		}

		/// <summary>
		/// Probe seam (not a preset): Upgrade track Pending while MetaProgress.owned contains zero
		/// Upgrade (B-class U) candidates, so HasSelectablePool(Upgrade) is genuinely false and
		/// buy/reroll must NOT be locked. PoolOverrideForTests is left null so production reads pool.
		/// </summary>
		public static bool SeedSelfPickEmptyOwnedUpgradeFallback(int seed = 0)
		{
			if (!Seed(OuterLoopPreset.SelfPickG7_BothPending, seed, false)) return false;
			string deckId = CompleteTrackViaSeam(ShopSelfPickTrack.Deck);
			if (deckId == null) return false;
			ShopManager shop = ShopManager.me;
			MetaProgress progress = MetaProgressStore.Current;
			if (progress == null || shop == null || shop.shopPoolRef == null) return false;
			List<GameObject> poolDeck = shop.shopPoolRef.deck;
			progress.owned.RemoveWhere((id) =>
			{
				CardScript cs = FindCardScript(poolDeck, id);
				return cs != null && ShopSelfPickService.IsUpgradeCandidate(cs);
			});
			ShopSelfPickRunState state = ShopSelfPickService.State.Clone();
			state.SetState(ShopSelfPickTrack.Deck, ShopSelfPickTrackState.Completed);
			state.SetState(ShopSelfPickTrack.Upgrade, ShopSelfPickTrackState.Pending);
			ShopSelfPickService.PoolOverrideForTests = null;
			ShopSelfPickService.OverrideForTests(state);
			ShopSelfPickService.SessionNumOverrideForTests = 0;
			MetaProgressStore.Save();
			ShopUXManager ux = ShopUXManager.Instance;
			if (ux != null)
			{
				ux.InstantiatePlayerDeckPhysCards();
				ux.RefreshSelfPickSlotUI();
			}
			LastSummary += " | emptyOwnedUpgradeFallback";
			return true;
		}

		/// <summary>
		/// Probe seam (not a preset): G5 gift preset with every A-class U pool type already in owned
		/// before BeginSession, so DrawUnownedGift finds nothing and no deck gift is pre-rolled.
		/// </summary>
		public static bool SeedSelfPickGiftPoolExhaustedG5(int seed = 0)
		{
			EnsureSandbox();
			ShopManager shop = ShopManager.me;
			var exhaust = new HashSet<string>(StringComparer.Ordinal);
			if (shop != null && shop.shopPoolRef != null)
			{
				List<string> ids = CandidateTypeIds(shop.shopPoolRef.deck, true, false);
				for (int i = 0; i < ids.Count; i++) exhaust.Add(ids[i]);
			}
			if (!SeedInternal(OuterLoopPreset.SelfPickGiftG5_Due, seed, false, exhaust)) return false;
			MetaProgressStore.Save();
			LastSummary += " | giftPoolExhaustedG5";
			return true;
		}

		private static string CompleteTrackViaSeam(ShopSelfPickTrack track)
		{
			ShopManager shop = ShopManager.me;
			if (shop == null || shop.shopPoolRef == null) return null;
			bool includeRare = track == ShopSelfPickTrack.Deck && ShopSelfPickService.DeckIncludesRare;
			List<string> ids = track == ShopSelfPickTrack.Deck
				? CandidateTypeIds(shop.shopPoolRef.deck, !includeRare, includeRare)
				: UpgradeCandidateTypeIds(shop.shopPoolRef.deck);
			MetaProgress progress = MetaProgressStore.Current;
			string chosen = null;
			for (int i = 0; i < ids.Count; i++)
			{
				if (progress != null && !progress.owned.Contains(ids[i])) continue;
				chosen = ids[i];
				break;
			}
			if (chosen == null) return null;
			ShopSelfPickService.MarkCompleted(track);
			GameObject prefab = FindPoolPrefab(shop.shopPoolRef.deck, chosen);
			if (prefab == null) return null;
			if (progress != null && !progress.owned.Contains(chosen)) progress.owned.Add(chosen);
			shop.GrantSelfPickedCardToDeck(prefab);
			ShopUXManager ux = ShopUXManager.Instance;
			if (ux != null) ux.RefreshSelfPickSlotUI();
			return chosen;
		}

		private static List<string> CandidateTypeIds(List<GameObject> poolDeck, bool includeU, bool includeRare)
		{
			var result = new List<string>();
			if (poolDeck == null) return result;
			for (int i = 0; i < poolDeck.Count; i++)
			{
				CardScript cs = poolDeck[i] != null ? poolDeck[i].GetComponent<CardScript>() : null;
				if (cs == null || string.IsNullOrEmpty(cs.cardTypeID)) continue;
				bool ok = includeU && ShopSelfPickService.IsDeckCandidate(cs, false);
				if (includeRare && cs.isPassive && !cs.IsUtilityPassive && cs.rarity == EnumStorage.Rarity.Rare)
					ok = true;
				if (ok && !result.Contains(cs.cardTypeID)) result.Add(cs.cardTypeID);
			}
			result.Sort(StringComparer.Ordinal);
			return result;
		}

		private static List<string> UpgradeCandidateTypeIds(List<GameObject> poolDeck)
		{
			var result = new List<string>();
			if (poolDeck == null) return result;
			for (int i = 0; i < poolDeck.Count; i++)
			{
				CardScript cs = poolDeck[i] != null ? poolDeck[i].GetComponent<CardScript>() : null;
				if (cs == null || string.IsNullOrEmpty(cs.cardTypeID)) continue;
				if (ShopSelfPickService.IsUpgradeCandidate(cs) && !result.Contains(cs.cardTypeID))
					result.Add(cs.cardTypeID);
			}
			result.Sort(StringComparer.Ordinal);
			return result;
		}

		private static GameObject FindPoolPrefab(List<GameObject> poolDeck, string typeId)
		{
			if (poolDeck == null || string.IsNullOrEmpty(typeId)) return null;
			for (int i = 0; i < poolDeck.Count; i++)
			{
				GameObject go = poolDeck[i];
				CardScript cs = go != null ? go.GetComponent<CardScript>() : null;
				if (cs != null && cs.cardTypeID == typeId) return go;
			}
			return null;
		}

		private static CardScript FindCardScript(List<GameObject> poolDeck, string typeId)
		{
			GameObject go = FindPoolPrefab(poolDeck, typeId);
			return go != null ? go.GetComponent<CardScript>() : null;
		}

		private static void CaptureSelfPickSandboxState(ShopManager shop)
		{
			if (!_selfPickPrefsCaptured)
			{
				_selfPickPrefsSnapshot = new SelfPickPrefsSnapshot();
				_selfPickPrefsSnapshot.CaptureFromPlayerPrefs();
				_savedUnlockNoticeIds = new List<string>(CompendiumUnlockNotice.Snapshot());
				_selfPickPrefsCaptured = true;
			}
			if (_shopStateCaptured || shop == null) return;
			_savedPurse = shop.purse;
			_savedPurseValue = shop.purse != null ? shop.purse.value : 0;
			_savedDeckSize = shop.deckSize;
			_savedDeckSizeValue = shop.deckSize != null ? shop.deckSize.value : 0;
			_savedUpgradeCap = shop.upgradeCap;
			_savedUpgradeCapValue = shop.upgradeCap != null ? shop.upgradeCap.value : 0;
			_savedPlayerDeckRef = shop.playerDeckRef;
			_savedPlayerDeckList = _savedPlayerDeckRef != null && _savedPlayerDeckRef.deck != null
				? new List<GameObject>(_savedPlayerDeckRef.deck) : null;
			_shopStateCaptured = true;
		}

		public static void CleanupSelfPickTransientState()
		{
			try
			{
				PauseMenu pm = PauseMenu.Instance;
				if (pm != null && pm.IsCompendiumOpen && (pm.IsSelfPickCompendiumOpen
					|| pm.CompendiumPage != null && pm.CompendiumPage.IsSelfPickMode))
					pm.CloseCompendium();
			}
			catch (Exception e) { Debug.LogWarning("[OUTERLOOP SELF-PICK CLEANUP] close compendium: " + e.Message); }

			try
			{
				ShopUXManager ux = ShopUXManager.Instance;
				if (ux != null)
				{
					GameObject flying = OuterLoopPlayReflection.GetField<GameObject>(ux, "_selfPickFlyingCard");
					if (flying != null)
					{
						DOTween.Kill(flying.transform);
						UnityEngine.Object.Destroy(flying);
					}
					Tween move = OuterLoopPlayReflection.GetField<Tween>(ux, "_selfPickFlightMove");
					Tween scale = OuterLoopPlayReflection.GetField<Tween>(ux, "_selfPickFlightScale");
					if (move != null) move.Kill();
					if (scale != null) scale.Kill();
					OuterLoopPlayReflection.SetField(ux, "_selfPickFlightMove", null);
					OuterLoopPlayReflection.SetField(ux, "_selfPickFlightScale", null);
					OuterLoopPlayReflection.SetField(ux, "_selfPickFlyingCard", null);
					ux.RefreshSelfPickSlotUI();
				}
			}
			catch (Exception e) { Debug.LogWarning("[OUTERLOOP SELF-PICK CLEANUP] flight cleanup: " + e.Message); }

			ShopSelfPickService.PoolOverrideForTests = null;
			ShopSelfPickService.SessionNumOverrideForTests = null;
			ShopSelfPickService.UtilitySlotZeroPrefab = null;
		}

		private static void RestoreSelfPickSandboxState(ShopManager shop)
		{
			CleanupSelfPickTransientState();
			if (_selfPickPrefsCaptured && _selfPickPrefsSnapshot != null)
			{
				ShopSelfPickService.ClearForTests();
				_selfPickPrefsSnapshot.ApplyToPlayerPrefs();
				_selfPickPrefsCaptured = false;
				_selfPickPrefsSnapshot = null;
			}
			if (_shopStateCaptured)
			{
				if (_savedPurse != null) _savedPurse.value = _savedPurseValue;
				if (_savedDeckSize != null) _savedDeckSize.value = _savedDeckSizeValue;
				if (_savedUpgradeCap != null) _savedUpgradeCap.value = _savedUpgradeCapValue;
				if (_savedPlayerDeckRef != null && _savedPlayerDeckList != null && _savedPlayerDeckRef.deck != null)
				{
					_savedPlayerDeckRef.deck.Clear();
					_savedPlayerDeckRef.deck.AddRange(_savedPlayerDeckList);
					if (Application.isPlaying && ShopUXManager.Instance != null
						&& !ShopSettleMode.Active)
					{
						PhaseManager pm = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
						if (pm != null && pm.currentGamePhaseRef != null
							&& pm.currentGamePhaseRef.Value() == EnumStorage.GamePhase.Shop)
							ShopUXManager.Instance.InstantiatePlayerDeckPhysCards();
					}
				}
				_shopStateCaptured = false;
				_savedPurse = null;
				_savedDeckSize = null;
				_savedUpgradeCap = null;
				_savedPlayerDeckRef = null;
				_savedPlayerDeckList = null;
			}
			if (_savedUnlockNoticeIds != null)
			{
				CompendiumUnlockNotice.ClearForTests();
				for (int i = 0; i < _savedUnlockNoticeIds.Count; i++)
					CompendiumUnlockNotice.MarkUnlocked(_savedUnlockNoticeIds[i]);
				_savedUnlockNoticeIds = null;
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
			CaptureSelfPickSandboxState(ShopManager.me);
			Debug.Log("[OUTERLOOP SANDBOX] temp=" + _sandboxDir + " server=disabled-clone; overrides=meta,runs,opponent-cache,outbox");
		}

		public static void RestoreSandbox()
		{
			if (!_sandboxActive) return;
			MetaTestSandbox.CloseOpenRunJournalForSandboxTeardown();
			// Exit an active settle while the mirror still points at the sandbox temp file: Exit()
			// clears PendingSettlement through the saving setter, which must never reach the real
			// save. Play exit usually disposes the scene objects, so only an explicit restore hits this.
			if (ShopSettleMode.Active)
			{
				try { ForceExitForProbe(); }
				catch (Exception e) { Debug.LogWarning("[OUTERLOOP SANDBOX] settle exit during restore failed: " + e.Message); }
			}
			ServerConfig.Active = _originalServerConfig;
			RestoreMetaProgressStoreAfterSandbox(SanitizePreviousFile(_previousMetaOverride));
			RunRecorder.OverrideDirectoryForTests = SanitizePreviousDir(_previousRunOverride);
			OpponentDeckCache.OverrideDirectoryForTests = SanitizePreviousDir(_previousOpponentOverride);
			UploadOutbox.OverrideFilePathForTests = SanitizePreviousFile(_previousOutboxOverride);
			if (_sandboxServerConfig != null) UnityEngine.Object.DestroyImmediate(_sandboxServerConfig);
			RestoreSceneInt(ref _savedConcludedRuns, _savedConcludedRunsValue);
			RestoreSceneInt(ref _savedSessionNum, _savedSessionNumValue);
			RestoreSceneInt(ref _savedDeckSlotPurchases, _savedDeckSlotPurchasesValue);
			RestoreSceneInt(ref _savedUpgradeSlotPurchases, _savedUpgradeSlotPurchasesValue);
			ShopManager shop = ShopManager.me;
			RestoreSelfPickSandboxState(shop);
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
		/// tests exercise the exact production restore path. Null (a previous sandbox whose
		/// directory is already gone) restores the real mirror instead of a dangling path.
		/// </summary>
		public static void RestoreMetaProgressStoreAfterSandbox(string previousPathOverride)
		{
			MetaProgressStore.ResetForTests();
			MetaProgressStore.OverrideFilePathForTests = previousPathOverride;
			MetaProgressStore.Load();
		}

		// A nested restore may already have deleted the directory these captured paths point at;
		// restoring them verbatim would leave a dangling override that fails on the next write.
		private static string SanitizePreviousDir(string path)
		{
			return !string.IsNullOrEmpty(path) && Directory.Exists(path) ? path : null;
		}

		private static string SanitizePreviousFile(string path)
		{
			return !string.IsNullOrEmpty(path) && Directory.Exists(Path.GetDirectoryName(path)) ? path : null;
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
