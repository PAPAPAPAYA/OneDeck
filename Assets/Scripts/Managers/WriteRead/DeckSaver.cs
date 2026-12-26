using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;

// script responsible for:
// 1. snapshot the current player deck to the async-PvP server (cardTypeID-based)
// 2. populate the enemy deck: debug > server ghost > default pool
namespace TestWriteRead
{
	/// <summary>
	/// Deck save system - uses cardTypeID instead of GameObject instances to store decks, avoiding instance ID change issues
	/// </summary>
	public class DeckSaver : MonoBehaviour
	{
		#region Pool Entry
		/// <summary>
		/// A pool of enemy decks available for one session.
		/// One deck is randomly selected when populating the enemy deck.
		/// </summary>
		[System.Serializable]
		public class EnemyDeckPoolEntry
		{
			[Tooltip("Decks available for this session; one will be randomly selected")]
			public List<DeckSO> decks = new List<DeckSO>();
		}
		#endregion

		#region HP Bonus Entry
		/// <summary>
		/// Defines a card type that grants bonus HP/HPMax to the enemy when present in the enemy deck.
		/// </summary>
		[System.Serializable]
		public class EnemyDeckHpBonusEntry
		{
			[Tooltip("Card type ID to detect in the enemy deck")]
			public string cardTypeID;

			[Tooltip("HP/HPMax bonus granted for each matching card")]
			public int hpBonusPerCard = 1;
		}
		#endregion

		#region SINGLETON
		public static DeckSaver Me;

		private void Awake()
		{
			Me = this;
		}
		#endregion

		[Header("Deck Info Refs")]
		public DeckSO playerDeck;
		public IntSO winAmount;
		public IntSO heartLeft;
		public IntSO sessionNumber;
		public DeckSO enemyDeckToPopulate;

		[Header("Status Refs")]
		public PlayerStatusSO playerStatusRef;
		public PlayerStatusSO enemyStatusRef;

		[Header("Card Database")]
		[Tooltip("Shop card pool, used to build card database (automatically reads all available cards from it)")]
		public DeckSO shopPoolRef;

		[Tooltip("Additional card prefabs (optional, for cards not in shop pool)")]
		public List<GameObject> additionalCardPrefabs;

		[Header("Debug Enemy Deck")]
		[Tooltip("When enabled, enemy deck always uses Debug Enemy Deck, bypassing ghost fetch and default pool")]
		public bool useDebugEnemyDeck = false;

		[Tooltip("Fixed enemy deck used when Use Debug Enemy Deck is enabled")]
		public DeckSO debugEnemyDeck;

		[Tooltip("Test toggle (pushed by TestManager.fightOwnGhostsOnly): default pool fallback disabled - enemy deck comes only from the ghost cache. Cache-dry leaves the deck empty.")]
		public bool onlyGhostEnemyDeck = false;

		[Header("Default Enemy Deck Pools")]
		[Tooltip("Each entry corresponds to a session; one DeckSO is randomly selected from that session's pool")]
		public List<EnemyDeckPoolEntry> defaultEnemyDeckPool = new List<EnemyDeckPoolEntry>();

		[Header("Enemy Deck HP Bonus")]
		[Tooltip("Detect specific cardTypeIDs in the enemy deck and increase enemy HP/HPMax based on count")]
		public List<EnemyDeckHpBonusEntry> enemyDeckHpBonuses = new List<EnemyDeckHpBonusEntry>();

		[Header("Debug")]
		[SerializeField] private bool printOnSave = true;

	private Dictionary<string, GameObject> _cardTypeToPrefabCache;

	// Opening-deck snapshot deferred by the per-run upload gate (see UploadDeckSnapshot)
	private DeckSaveEntry gateBlockedSnapshot;

		private void Start()
		{
			BuildCardDatabaseCache();
		}

		private void BuildCardDatabaseCache()
		{
			_cardTypeToPrefabCache = new Dictionary<string, GameObject>();

			if (shopPoolRef != null && shopPoolRef.deck != null)
			{
				foreach (var cardPrefab in shopPoolRef.deck)
				{
					AddCardToCache(cardPrefab);
				}
			}
			else
			{
			}

			if (additionalCardPrefabs != null)
			{
				foreach (var cardPrefab in additionalCardPrefabs)
				{
					AddCardToCache(cardPrefab);
				}
			}

			if (printOnSave)
			{
			}
		}

		/// <summary>
		/// Add card to cache dictionary
		/// </summary>
		private void AddCardToCache(GameObject cardPrefab)
		{
			if (cardPrefab == null) return;

			var cardScript = cardPrefab.GetComponent<CardScript>();
			if (cardScript == null) return;

			string typeID = GetCardTypeID(cardScript);
			if (string.IsNullOrEmpty(typeID)) return;

			if (_cardTypeToPrefabCache.ContainsKey(typeID))
			{
				return;
			}
			_cardTypeToPrefabCache[typeID] = cardPrefab;
		}

		private string GetCardTypeID(CardScript cardScript)
		{
			if (!string.IsNullOrEmpty(cardScript.cardTypeID))
			{
				return cardScript.cardTypeID;
			}

			return cardScript.name;
		}

		private GameObject FindCardPrefabByTypeID(string cardTypeID)
		{
			if (_cardTypeToPrefabCache == null || _cardTypeToPrefabCache.Count == 0)
			{
				BuildCardDatabaseCache();
			}

			if (_cardTypeToPrefabCache.TryGetValue(cardTypeID, out var prefab))
			{
				return prefab;
			}

			return null;
		}

		public GameObject GetCardPrefabByTypeID(string cardTypeID)
		{
			return FindCardPrefabByTypeID(cardTypeID);
		}

		private int CalculateHpBonus(List<GameObject> deck)
		{
			int bonus = 0;
			if (deck == null || enemyDeckHpBonuses.Count == 0) return bonus;

			foreach (var cardPrefab in deck)
			{
				if (cardPrefab == null) continue;

				var cardScript = cardPrefab.GetComponent<CardScript>();
				if (cardScript == null) continue;

				string typeID = GetCardTypeID(cardScript);
				foreach (var entry in enemyDeckHpBonuses)
				{
					if (entry.cardTypeID == typeID)
					{
						bonus += entry.hpBonusPerCard;
					}
				}
			}
			return bonus;
		}

		private int CalculateHpBonus(List<string> cardTypeIDs)
		{
			int bonus = 0;
			if (cardTypeIDs == null || enemyDeckHpBonuses.Count == 0) return bonus;

			foreach (var typeID in cardTypeIDs)
			{
				foreach (var entry in enemyDeckHpBonuses)
				{
					if (entry.cardTypeID == typeID)
					{
						bonus += entry.hpBonusPerCard;
					}
				}
			}
			return bonus;
		}

		private void ApplyEnemyHpBonus(int bonus)
		{
			if (enemyStatusRef == null || bonus <= 0) return;

			enemyStatusRef.hpMax += bonus;
			enemyStatusRef.hp += bonus;

		}

		#region Deck Operations

		public void SavePlayerDeckSnapshot()
		{
			// Tutorial combat: never persist the tutorial deck as the player deck.
			if (TutorialManager.IsTutorialActive) return;

			// Async-PvP: ghost-deck snapshot for other players (plan §2.5); outbox-backed.
			UploadDeckSnapshot(CreateDeckSaveEntry());
		}

		public void ClearDeferredSnapshot()
		{
			gateBlockedSnapshot = null;
		}

		private void UploadDeckSnapshot(DeckSaveEntry deckEntry)
		{
			// Empty decks are never uploaded: the server rejects them (invalid_card_list)
			// and a cardless snapshot is never a fightable ghost. Dropped outright, not
			// parked in the deferred slot.
			if (deckEntry.cardTypeIDs == null || deckEntry.cardTypeIDs.Count == 0)
			{
				TestManager.Log("[DeckSaver] Empty deck snapshot skipped (no uploadable cards).");
				return;
			}

			// Upload gate (per-run): before the first completed combat only defer.
			if (!CombatCompletionGate.HasCompletedCombatThisRun)
			{
				gateBlockedSnapshot = deckEntry;
				return;
			}

			// Keep deferring when the enqueue is not possible yet (no identity): a later
			// snapshot retries the deferred one, still ahead of its own deck.
			if (gateBlockedSnapshot != null && EnqueueSnapshot(gateBlockedSnapshot))
			{
				gateBlockedSnapshot = null;
			}
			EnqueueSnapshot(deckEntry);
		}

		private bool EnqueueSnapshot(DeckSaveEntry deckEntry)
		{
			if (!PlayerIdentity.HasIdentity) return false;

			var request = new DeckUploadRequest
			{
				playerId = PlayerIdentity.PlayerId,
				gameVersion = DeckNetworkClient.GameVersion,
				sessionNum = deckEntry.sessionNum,
				hpMax = deckEntry.hpMax,
				winAmount = deckEntry.winAmount,
				heartLeft = deckEntry.heartLeft,
				cardTypeIDs = deckEntry.cardTypeIDs
			};
			UploadOutbox.Enqueue(NetUploadKind.DeckSnapshot, request);
			return true;
		}

		private DeckSaveEntry CreateDeckSaveEntry()
		{
			var cardTypeIDs = new List<string>();

			foreach (var cardPrefab in playerDeck.deck)
			{
				if (cardPrefab == null) continue;

				var cardScript = cardPrefab.GetComponent<CardScript>();
				if (cardScript == null) continue;

				string typeID = GetCardTypeID(cardScript);
				if (!string.IsNullOrEmpty(typeID))
				{
					cardTypeIDs.Add(typeID);
				}
			}

			return new DeckSaveEntry
			{
				cardTypeIDs = cardTypeIDs,
				winAmount = winAmount.value,
				heartLeft = heartLeft.value,
				sessionNum = sessionNumber.value,
				hpMax = playerStatusRef != null ? playerStatusRef.hpMax : 20
			};
		}

		public void PopulateEnemyDeckBySessionNumber()
		{
			// Tutorial combat: the enemy deck is provided by TutorialManager.
			if (TutorialManager.IsTutorialActive) return;

			// Start from asset defaults so a previous ghost's saved hpMax cannot leak
			// into debug/default-pool combats: EnteringShopPhase's ResetToDefault only
			// restores hp (hpOg), never hpMax.
			if (enemyStatusRef != null)
			{
				enemyStatusRef.ResetHpMax();
				enemyStatusRef.hp = enemyStatusRef.hpMax;
			}

			// Select-page reservation (plan-opponent-select-page-2026-10-06 §4.2): the pick
			// already happened on the select page, so populate from the reserved entry
			// without re-randomizing. An unresolvable pick (a cardTypeID that stopped
			// resolving since the peek) is discarded and the normal chain takes over.
			OpponentDeckEntry reserved = OpponentDeckCache.TakeReservedEntry(sessionNumber.value);
			if (reserved != null)
			{
				if (TryFillFromCandidate(reserved))
				{
					OpponentDeckCache.StageEnemySource(OpponentDeckCache.SourceServer);
					return;
				}
				OpponentDeckCache.DiscardCandidate(reserved.deckId);
			}
			// Idempotency guard (plan §4.2): a repeated populate for the same battle after the
			// reservation was consumed (leg2's EnterCombatPhase pass) re-fills from Current
			// instead of taking a fresh candidate — the picked opponent must never change.
			else if (TryFillFromCurrentIfSameBattle())
			{
				OpponentDeckCache.StageEnemySource(OpponentDeckCache.SourceServer);
				return;
			}

			// No ghost is fighting until the server branch actually injects one. A pick that
			// produced no fight (failed reservation / cache-dry fallback) must not pay its bounty.
			OpponentDeckCache.ClearPendingPick();
			OpponentDeckCache.SetCurrentOpponent(null);

			// Debug override: use fixed enemy deck for testing (not counted in source telemetry)
			if (useDebugEnemyDeck && debugEnemyDeck != null)
			{
				UtilityFuncManagerScript.CopyGameObjectList(debugEnemyDeck.deck, enemyDeckToPopulate.deck, true);
				ApplyEnemyHpBonus(CalculateHpBonus(enemyDeckToPopulate.deck));
				return;
			}

			// Server ghost decks first: validated candidates only (plan §2.4).
			// The source is only staged here; the PhaseManager settlement point commits it,
			// so a combat abandoned mid-fight never counts (upload gate plan).
			if (TryLoadFromOpponentCache())
			{
				OpponentDeckCache.StageEnemySource(OpponentDeckCache.SourceServer);
				return;
			}

			// Ghost-only test mode: the default pool is never used. Clear the deck so a
			// stale previous-combat deck cannot silently fight again; nothing is staged,
			// so the enemy-source counters are untouched.
			if (onlyGhostEnemyDeck)
			{
				enemyDeckToPopulate.deck.Clear();
				TestManager.Log("[DeckSaver] Session " + sessionNumber.value + ": ghost-only mode ON but no ghost available - pool skipped, enemy deck cleared.");
				return;
			}

			// No ghost available: select from the default pool
			PopulateFromDefaultDecks();
			OpponentDeckCache.StageEnemySource(OpponentDeckCache.SourcePool);
		}

		/// <summary>
		/// Try to populate from a server ghost deck candidate (plan §2.4).
		/// Any unknown cardTypeID discards the whole deck and the next candidate is tried;
		/// a dry cache returns false so the local fallback chain takes over.
		/// </summary>
		private bool TryLoadFromOpponentCache()
		{
			if (!OpponentDeckCache.FetchEnabled) return false;

			while (true)
			{
				var candidate = OpponentDeckCache.TakeCandidate(sessionNumber.value);
				if (candidate == null) return false;
				if (TryFillFromCandidate(candidate)) return true;

				// Whole-deck discard: one unknown card means an unplayable ghost (plan §2.4).
				OpponentDeckCache.DiscardCandidate(candidate.deckId);
			}
		}

		/// <summary>
		/// Populate from one resolved ghost entry: validates every cardTypeID (any unknown
		/// one fails the whole deck, plan §2.4), fills deck + hpMax + HP bonus and stashes
		/// Current. Shared by the take-loop, the select-page reservation branch and the
		/// Current-refill guard (plan §4.2).
		/// </summary>
		private bool TryFillFromCandidate(OpponentDeckEntry candidate)
		{
			// A cross-version ghost must never be fought: its result would score this version's MMR
			// pool and the other version's defense counters (server also rejects the report).
			if (candidate == null || (!string.IsNullOrEmpty(candidate.gameVersion)
				&& candidate.gameVersion != OpponentDeckCache.CurrentGameVersion))
			{
				return false;
			}
			var cardPrefabs = new List<GameObject>();
			bool allKnown = candidate.cardTypeIDs != null && candidate.cardTypeIDs.Count > 0;
			if (allKnown)
			{
				foreach (var typeID in candidate.cardTypeIDs)
				{
					var prefab = FindCardPrefabByTypeID(typeID);
					if (prefab == null)
					{
						allKnown = false;
						break;
					}
					cardPrefabs.Add(prefab);
				}
			}
			if (!allKnown) return false;

			enemyDeckToPopulate.deck.Clear();
			enemyDeckToPopulate.deck.AddRange(cardPrefabs);

			if (enemyStatusRef != null)
			{
				enemyStatusRef.hpMax = candidate.hpMax > 0 ? candidate.hpMax : 20;
				enemyStatusRef.hp = enemyStatusRef.hpMax;
			}

			ApplyEnemyHpBonus(CalculateHpBonus(candidate.cardTypeIDs));

			// Stash for the VS display and the match report (plan §2.5). The battle index is the
			// leg2 refill key; a relaxed-band pick's sessionNum differs from this battle.
			OpponentDeckCache.SetCurrentOpponent(candidate, sessionNumber.value);
			return true;
		}

		private bool TryFillFromCurrentIfSameBattle()
		{
			var current = OpponentDeckCache.Current;
			if (current == null || current.battleIndex != sessionNumber.value) return false;
			OpponentDeckEntry entry = OpponentDeckCache.FindEntry(current.deckId);
			return entry != null && TryFillFromCandidate(entry);
		}

		private void PopulateFromDefaultDecks()
		{
			if (defaultEnemyDeckPool == null || defaultEnemyDeckPool.Count == 0)
			{
				return;
			}

			int poolIndex = sessionNumber.value;
			if (poolIndex >= defaultEnemyDeckPool.Count)
			{
				poolIndex = defaultEnemyDeckPool.Count - 1;
			}
			var selectedPool = defaultEnemyDeckPool[poolIndex];

			if (selectedPool == null || selectedPool.decks == null || selectedPool.decks.Count == 0)
			{
				return;
			}

			var selectedDeck = selectedPool.decks[Rng.Next(RngChannel.Setup, selectedPool.decks.Count)];

			UtilityFuncManagerScript.CopyGameObjectList(selectedDeck.deck, enemyDeckToPopulate.deck, true);

			ApplyEnemyHpBonus(CalculateHpBonus(enemyDeckToPopulate.deck));
		}

		#endregion

		#region Debug Hotkeys

		private void Update()
		{
			if (!Input.GetKey(KeyCode.LeftControl)) return;

			if (Input.GetKeyDown(KeyCode.S) && !Input.GetKey(KeyCode.LeftShift))
			{
				SavePlayerDeckSnapshot();
			}

			if (Input.GetKeyDown(KeyCode.L))
			{
				PopulateEnemyDeckBySessionNumber();
			}
		}

		#endregion
	}
}
