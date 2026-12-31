using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>Which self-pick slot is being addressed: the deck panel (G5/G9) or the upgrade panel (G7).</summary>
public enum ShopSelfPickTrack
{
	Deck,
	Upgrade
}

/// <summary>Per-run lifecycle of one self-pick slot. Pending only during session 0 of a run.</summary>
public enum ShopSelfPickTrackState
{
	Inactive,
	Pending,
	Completed,
	Expired
}

/// <summary>
/// Pure per-run self-pick state: which tracks opened at run start, whether the G9 pool upgrade
/// applies, and the one-time selection state. Kept free of scene objects so EditMode tests drive it.
/// </summary>
[Serializable]
public sealed class ShopSelfPickRunState
{
	public ShopSelfPickTrackState DeckState;
	public ShopSelfPickTrackState UpgradeState;
	public bool DeckIncludesRare;

	public static ShopSelfPickRunState CreateForRun(IEnumerable<string> fixedUnlocks)
	{
		var unlocks = new HashSet<string>();
		if (fixedUnlocks != null)
		{
			foreach (string id in fixedUnlocks)
			{
				if (!string.IsNullOrEmpty(id)) unlocks.Add(id);
			}
		}
		bool g9 = unlocks.Contains(MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id);
		bool deckUnlocked = unlocks.Contains(MetaFixedUnlockCatalog.SelfPickDeckG5Id) || g9;
		var state = new ShopSelfPickRunState();
		state.DeckState = deckUnlocked ? ShopSelfPickTrackState.Pending : ShopSelfPickTrackState.Inactive;
		state.UpgradeState = unlocks.Contains(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id)
			? ShopSelfPickTrackState.Pending
			: ShopSelfPickTrackState.Inactive;
		state.DeckIncludesRare = g9;
		return state;
	}

	public ShopSelfPickTrackState GetState(ShopSelfPickTrack track)
	{
		return track == ShopSelfPickTrack.Deck ? DeckState : UpgradeState;
	}

	public void SetState(ShopSelfPickTrack track, ShopSelfPickTrackState state)
	{
		if (track == ShopSelfPickTrack.Deck) DeckState = state;
		else UpgradeState = state;
	}

	/// <summary>
	/// A pending slot only exists in session 0: walking into battle forfeits it for the run, with no
	/// make-up ZOMBIE or re-opened entry. Already completed/inactive slots are untouched.
	/// </summary>
	public void ExpirePendingPastSessionZero(int sessionNum)
	{
		if (sessionNum == 0) return;
		if (DeckState == ShopSelfPickTrackState.Pending) DeckState = ShopSelfPickTrackState.Expired;
		if (UpgradeState == ShopSelfPickTrackState.Pending) UpgradeState = ShopSelfPickTrackState.Expired;
	}

	public ShopSelfPickRunState Clone()
	{
		return new ShopSelfPickRunState
		{
			DeckState = DeckState,
			UpgradeState = UpgradeState,
			DeckIncludesRare = DeckIncludesRare
		};
	}
}

/// <summary>One unflipped self-pick gift belonging to a stored settlement session.</summary>
public struct ShopSelfPickPendingGift
{
	public string TypeID;
	public ShopSelfPickTrack Track;
}

/// <summary>
/// Self-pick passives (G5/G7/G9): pool classification, deterministic gift draw, run-scoped track
/// facade (PlayerPrefs-backed so a scene/shop reload inside the same run cannot re-open a slot).
/// Pools are read from prefabs (not MetaCardRef booleans): class-A combat passives have
/// IsUtility == false / IsCombat == true, indistinguishable from ordinary combat cards there.
/// </summary>
public static class ShopSelfPickService
{
	public const string DeckStarText = "✦✦";
	public const string DeckRareStarText = "✦✦✦";
	public const string UpgradeStarText = "✦✦";

	private const string PrefDeckStateKey = "OneDeck.SelfPick.DeckState";
	private const string PrefUpgradeStateKey = "OneDeck.SelfPick.UpgradeState";
	private const string PrefDeckRareKey = "OneDeck.SelfPick.DeckIncludesRare";
	private const string PrefInitializedKey = "OneDeck.SelfPick.Initialized";

	private static ShopSelfPickRunState _state;
	private static bool _hasState;
	private static IList<GameObject> _poolOverrideForTests;

	/// <summary>Test seam: pool prefabs used when no ShopManager scene instance exists.</summary>
	public static IList<GameObject> PoolOverrideForTests
	{
		get { return _poolOverrideForTests; }
		set { _poolOverrideForTests = value; }
	}

	/// <summary>Test seam: replaces ShopManager.GetSessionNum when no scene instance exists.</summary>
	public static int? SessionNumOverrideForTests { get; set; }

	/// <summary>
	/// Set only for the duration of InstantiatePlayerDeckPhysCards after a self-picked upgrade card
	/// lands: the spawn ordering pins this prefab at the head of the utility track so it stays in
	/// logical slot 0 instead of sorting behind roll-feedback passives.
	/// </summary>
	public static GameObject UtilitySlotZeroPrefab { get; set; }

	public static bool IsCombatPassive(CardScript script)
	{
		return script != null && script.isPassive && script.utilityKind == EnumStorage.UtilityKind.None;
	}

	public static bool IsDeckCandidate(CardScript script, bool includeRare)
	{
		if (!IsCombatPassive(script) || string.IsNullOrEmpty(script.cardTypeID)) return false;
		if (script.rarity == EnumStorage.Rarity.Uncommon) return true;
		return includeRare && script.rarity == EnumStorage.Rarity.Rare;
	}

	public static bool IsUpgradeCandidate(CardScript script)
	{
		return script != null && script.IsUtilityPassive && script.rarity == EnumStorage.Rarity.Uncommon
			&& !string.IsNullOrEmpty(script.cardTypeID);
	}

	public static bool IsCandidateFor(CardScript script, ShopSelfPickTrack track, bool deckIncludesRare)
	{
		return track == ShopSelfPickTrack.Deck
			? IsDeckCandidate(script, deckIncludesRare)
			: IsUpgradeCandidate(script);
	}

	/// <summary>Candidate prefabs ordered by cardTypeID Ordinal, deduplicated on cardTypeID.</summary>
	public static List<GameObject> CollectPool(IList<GameObject> cardPrefabs, ShopSelfPickTrack track, bool deckIncludesRare)
	{
		var result = new List<GameObject>();
		if (cardPrefabs == null) return result;
		var seen = new HashSet<string>(StringComparer.Ordinal);
		for (int i = 0; i < cardPrefabs.Count; i++)
		{
			GameObject prefab = cardPrefabs[i];
			if (prefab == null) continue;
			CardScript script = prefab.GetComponent<CardScript>();
			if (!IsCandidateFor(script, track, deckIncludesRare)) continue;
			if (!seen.Add(script.cardTypeID)) continue;
			result.Add(prefab);
		}
		result.Sort((a, b) => string.CompareOrdinal(
			a.GetComponent<CardScript>().cardTypeID,
			b.GetComponent<CardScript>().cardTypeID));
		return result;
	}

	public static List<string> CollectTypeIDs(IList<GameObject> cardPrefabs, ShopSelfPickTrack track, bool deckIncludesRare)
	{
		List<GameObject> pool = CollectPool(cardPrefabs, track, deckIncludesRare);
		var ids = new List<string>(pool.Count);
		for (int i = 0; i < pool.Count; i++) ids.Add(pool[i].GetComponent<CardScript>().cardTypeID);
		return ids;
	}

	public static bool HasSelectableCard(IList<GameObject> cardPrefabs, ShopSelfPickTrack track, bool deckIncludesRare, IEnumerable<string> owned)
	{
		var ownedSet = owned != null ? new HashSet<string>(owned) : new HashSet<string>();
		List<GameObject> pool = CollectPool(cardPrefabs, track, deckIncludesRare);
		for (int i = 0; i < pool.Count; i++)
		{
			if (ownedSet.Contains(pool[i].GetComponent<CardScript>().cardTypeID)) return true;
		}
		return false;
	}

	/// <summary>
	/// Draws one unowned card typeID from the track's Uncommon pool; the candidate set is ordered by
	/// cardTypeID Ordinal BEFORE rng.Next so the result is deterministic for a given pool+rng state.
	/// Gifts never include Rare (G9's range covers the shop pick only), and an exhausted pool returns
	/// null instead of duplicating a card.
	/// </summary>
	public static string DrawUnownedGift(IList<GameObject> cardPrefabs, MetaProgress progress, ShopSelfPickTrack track, System.Random rng)
	{
		if (progress == null || rng == null) return null;
		List<GameObject> pool = CollectPool(cardPrefabs, track, false);
		var candidates = new List<string>();
		for (int i = 0; i < pool.Count; i++)
		{
			string id = pool[i].GetComponent<CardScript>().cardTypeID;
			if (!progress.owned.Contains(id)) candidates.Add(id);
		}
		if (candidates.Count == 0) return null;
		return candidates[rng.Next(candidates.Count)];
	}

	/// <summary>
	/// Gifts still owed by a stored session: only while the session is uncommitted, the owning G5/G7
	/// id is among this session's offered fixed unlocks, and the gift has not been granted yet. Keyed
	/// on the session's own FixedUnlockIds (not PendingFixedUnlockIds) so quitting after flipping the
	/// tile but before flipping the gift still re-mounts the gift on resume.
	/// </summary>
	public static List<ShopSelfPickPendingGift> PendingGifts(MetaSettleSession session)
	{
		var gifts = new List<ShopSelfPickPendingGift>();
		if (session == null || session.Committed || session.FixedUnlockIds == null) return gifts;
		if (!session.SelfPickDeckGiftGranted && !string.IsNullOrEmpty(session.SelfPickDeckGiftId)
			&& session.FixedUnlockIds.Contains(MetaFixedUnlockCatalog.SelfPickDeckG5Id))
		{
			gifts.Add(new ShopSelfPickPendingGift { TypeID = session.SelfPickDeckGiftId, Track = ShopSelfPickTrack.Deck });
		}
		if (!session.SelfPickUpgradeGiftGranted && !string.IsNullOrEmpty(session.SelfPickUpgradeGiftId)
			&& session.FixedUnlockIds.Contains(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id))
		{
			gifts.Add(new ShopSelfPickPendingGift { TypeID = session.SelfPickUpgradeGiftId, Track = ShopSelfPickTrack.Upgrade });
		}
		return gifts;
	}

	/// <summary>
	/// Idempotent grant from a flipped gift card: adds the passive to owned (marking the compendium
	/// notice exactly like a claimed pack card), flags the gift granted and persists immediately.
	/// Fixed unlocks are never touched here; a gift already owned via a pack adds nothing twice.
	/// </summary>
	public static bool GrantSelfPickGift(MetaSettleSession session, MetaProgress progress, string typeID, ShopSelfPickTrack track)
	{
		if (session == null || progress == null) return false;
		if (track == ShopSelfPickTrack.Deck)
		{
			if (session.SelfPickDeckGiftGranted) return false;
			if (!string.IsNullOrEmpty(typeID) && progress.owned.Add(typeID)) CompendiumUnlockNotice.MarkUnlocked(typeID);
			session.SelfPickDeckGiftGranted = true;
		}
		else
		{
			if (session.SelfPickUpgradeGiftGranted) return false;
			if (!string.IsNullOrEmpty(typeID) && progress.owned.Add(typeID)) CompendiumUnlockNotice.MarkUnlocked(typeID);
			session.SelfPickUpgradeGiftGranted = true;
		}
		MetaProgressStore.Save();
		return true;
	}

	public static ShopSelfPickRunState State
	{
		get { return EnsureState(); }
	}

	public static ShopSelfPickTrackState GetState(ShopSelfPickTrack track)
	{
		return EnsureState().GetState(track);
	}

	public static bool DeckIncludesRare
	{
		get { return EnsureState().DeckIncludesRare; }
	}

	public static string StarTextFor(ShopSelfPickTrack track)
	{
		if (track == ShopSelfPickTrack.Deck)
			return EnsureState().DeckIncludesRare ? DeckRareStarText : DeckStarText;
		return UpgradeStarText;
	}

	/// <summary>True while the slot UI should be shown (session 0, unlocked, not yet chosen/expired).</summary>
	public static bool IsSlotPending(ShopSelfPickTrack track)
	{
		return GetState(track) == ShopSelfPickTrackState.Pending;
	}

	/// <summary>New run: derive both tracks from the current fixed unlocks and overwrite the saved state.</summary>
	public static void InitializeNewRun()
	{
		MetaProgress progress = MetaProgressStore.Current;
		_state = ShopSelfPickRunState.CreateForRun(progress != null ? progress.fixedUnlocks : null);
		_hasState = true;
		WritePersistedState();
	}

	public static void OverrideForTests(ShopSelfPickRunState state)
	{
		_state = state ?? new ShopSelfPickRunState();
		_hasState = true;
		WritePersistedState();
	}

	public static void ClearForTests()
	{
		_state = null;
		_hasState = false;
		_poolOverrideForTests = null;
		SessionNumOverrideForTests = null;
		PlayerPrefs.DeleteKey(PrefDeckStateKey);
		PlayerPrefs.DeleteKey(PrefUpgradeStateKey);
		PlayerPrefs.DeleteKey(PrefDeckRareKey);
		PlayerPrefs.DeleteKey(PrefInitializedKey);
	}

	/// <summary>Any session past 0 expires still-pending slots; never re-fills or re-opens them.</summary>
	public static void EnsureSynced(int sessionNum)
	{
		ShopSelfPickRunState state = EnsureState();
		if (sessionNum == 0) return;
		if (state.DeckState == ShopSelfPickTrackState.Pending || state.UpgradeState == ShopSelfPickTrackState.Pending)
		{
			state.ExpirePendingPastSessionZero(sessionNum);
			WritePersistedState();
		}
	}

	public static bool MarkCompleted(ShopSelfPickTrack track)
	{
		ShopSelfPickRunState state = EnsureState();
		if (state.GetState(track) != ShopSelfPickTrackState.Pending) return false;
		state.SetState(track, ShopSelfPickTrackState.Completed);
		WritePersistedState();
		return true;
	}

	public static IList<GameObject> ResolvePoolPrefabs()
	{
		if (_poolOverrideForTests != null) return _poolOverrideForTests;
		ShopManager shop = ShopManager.me;
		if (shop != null && shop.shopPoolRef != null) return shop.shopPoolRef.deck;
		return null;
	}

	public static bool HasSelectablePool(ShopSelfPickTrack track)
	{
		MetaProgress progress = MetaProgressStore.Current;
		if (progress == null) return false;
		bool includeRare = track == ShopSelfPickTrack.Deck && DeckIncludesRare;
		return HasSelectableCard(ResolvePoolPrefabs(), track, includeRare, progress.owned);
	}

	/// <summary>
	/// Buying shelf cards and rerolling are locked in session 0 while any pending track still has a
	/// selectable card (defensive empty-pool fallback prevents a soft lock on an exhausted old save).
	/// Selling is intentionally untouched; entering battle is never gated here.
	/// </summary>
	public static bool IsBuyOrRerollBlocked
	{
		get
		{
			int sessionNum = ResolveSessionNum();
			EnsureSynced(sessionNum);
			if (sessionNum != 0) return false;
			ShopSelfPickRunState state = EnsureState();
			if (state.DeckState == ShopSelfPickTrackState.Pending && HasSelectablePool(ShopSelfPickTrack.Deck)) return true;
			if (state.UpgradeState == ShopSelfPickTrackState.Pending && HasSelectablePool(ShopSelfPickTrack.Upgrade)) return true;
			return false;
		}
	}

	/// <summary>
	/// Starting ZOMBIE fill target: runs with the deck self-pick unlocked always start one slot short
	/// (pending, completed or expired) so no path - including a later-session rebuild - tops the
	/// missing ZOMBIE back up.
	/// </summary>
	public static int StarterDeckTargetSlots(int deckSizeValue)
	{
		ShopSelfPickRunState state = EnsureState();
		return state.DeckState == ShopSelfPickTrackState.Inactive ? deckSizeValue : Mathf.Max(0, deckSizeValue - 1);
	}

	private static int ResolveSessionNum()
	{
		if (SessionNumOverrideForTests.HasValue) return SessionNumOverrideForTests.Value;
		ShopManager shop = ShopManager.me;
		return shop != null ? shop.GetSessionNum() : 0;
	}

	private static ShopSelfPickRunState EnsureState()
	{
		if (_hasState && _state != null) return _state;
		if (PlayerPrefs.HasKey(PrefInitializedKey))
		{
			var loaded = new ShopSelfPickRunState();
			loaded.DeckState = (ShopSelfPickTrackState)PlayerPrefs.GetInt(PrefDeckStateKey, 0);
			loaded.UpgradeState = (ShopSelfPickTrackState)PlayerPrefs.GetInt(PrefUpgradeStateKey, 0);
			loaded.DeckIncludesRare = PlayerPrefs.GetInt(PrefDeckRareKey, 0) != 0;
			_state = loaded;
			_hasState = true;
			return _state;
		}
		InitializeNewRun();
		return _state;
	}

	private static void WritePersistedState()
	{
		if (_state == null) return;
		PlayerPrefs.SetInt(PrefDeckStateKey, (int)_state.DeckState);
		PlayerPrefs.SetInt(PrefUpgradeStateKey, (int)_state.UpgradeState);
		PlayerPrefs.SetInt(PrefDeckRareKey, _state.DeckIncludesRare ? 1 : 0);
		PlayerPrefs.SetInt(PrefInitializedKey, 1);
		PlayerPrefs.Save();
	}
}
